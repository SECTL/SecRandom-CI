// Adapted from SECTL/SecRandom RosterSyncTransferService (GPL-3.0).
using System.IO.Compression;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SecRandom4Ci.Rosters;

namespace SecRandom4Ci.Transfer;

public enum RosterCloudTransferMode
{
    QuickQr,
    OfflineQr,
    SessionCode
}

public sealed record RosterCloudTransferInfo(
    RosterCloudTransferMode Mode,
    string? TransferId,
    string? UploadToken,
    string? PairingUrl,
    string? SessionCode,
    DateTimeOffset ExpiresAt,
    long PayloadBytes,
    int RecordCount);

public sealed record RosterSyncImportResult(RosterTransferDocument Document, string FileName);

internal sealed class RosterSyncTransferService(HttpClient httpClient)
{
    public const string PublicUrl = "https://secrandom-sync.sectl.cn";
    private const int SessionCodeLength = 12;
    private const int Pbkdf2Iterations = 600_000;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private const string SessionAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public async Task<RosterCloudTransferInfo> CreateAsync(MemberList list, RosterCloudTransferMode mode, CancellationToken cancellationToken)
    {
        if (mode is not (RosterCloudTransferMode.QuickQr or RosterCloudTransferMode.SessionCode))
            throw new ArgumentOutOfRangeException(nameof(mode));
        var archive = await Task.Run(() => CreateRosterArchive(list), cancellationToken).ConfigureAwait(false);
        var recordCount = list.Rows.Count;
        SyncTransferLimits.EnsurePayloadSize(archive.LongLength, "transfer archive");
        var salt = RandomNumberGenerator.GetBytes(16);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var keyMaterial = mode == RosterCloudTransferMode.QuickQr
            ? RandomNumberGenerator.GetBytes(32)
            : Encoding.UTF8.GetBytes(CreateSessionCode());
        var normalizedSessionCode = mode == RosterCloudTransferMode.SessionCode
            ? Encoding.UTF8.GetString(keyMaterial)
            : null;
        var key = mode == RosterCloudTransferMode.QuickQr
            ? keyMaterial
            : Rfc2898DeriveBytes.Pbkdf2(keyMaterial, salt, Pbkdf2Iterations, HashAlgorithmName.SHA256, 32);
        var ciphertext = new byte[archive.Length];
        var tag = new byte[16];
        using (var aes = new AesGcm(key, tag.Length))
            aes.Encrypt(nonce, archive, ciphertext, tag);

        var envelope = new RosterSyncEnvelope(
            "secrandom-sync-envelope/v1",
            "aes-256-gcm",
            mode == RosterCloudTransferMode.QuickQr ? "raw" : "pbkdf2-sha256",
            mode == RosterCloudTransferMode.QuickQr ? null : Pbkdf2Iterations,
            Base64Url(salt),
            Base64Url(nonce),
            Base64Url(tag),
            Base64Url(ciphertext));
        var payload = JsonSerializer.SerializeToUtf8Bytes(envelope, JsonOptions);
        SyncTransferLimits.EnsurePayloadSize(payload.LongLength, "encrypted transfer");
        var sessionCodeHash = normalizedSessionCode is null ? null : Sha256Hex(normalizedSessionCode);
        var createRequest = new RosterSyncCreateRequest(
            mode == RosterCloudTransferMode.QuickQr ? "quick" : "session",
            payload.LongLength,
            Convert.ToHexString(SHA256.HashData(payload)),
            sessionCodeHash,
            "roster");
        using var createResponse = await httpClient.PostAsJsonAsync("v1/transfers", createRequest, JsonOptions, cancellationToken);
        EnsureSuccess(createResponse);
        var created = await createResponse.Content.ReadFromJsonAsync<RosterSyncCreateResponse>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("Sync service returned an empty transfer response");

        try
        {
            using var payloadContent = new ByteArrayContent(payload);
            payloadContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
            payloadContent.Headers.ContentLength = payload.LongLength;
            using var uploadRequest = new HttpRequestMessage(HttpMethod.Put, $"v1/transfers/{Uri.EscapeDataString(created.Id)}/payload")
            {
                Content = payloadContent
            };
            uploadRequest.Headers.Add("X-SecRandom-Upload-Token", created.UploadToken);
            using var uploadResponse = await httpClient.SendAsync(uploadRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            EnsureSuccess(uploadResponse);
        }
        catch
        {
            var incompleteTransfer = new RosterCloudTransferInfo(mode, created.Id, created.UploadToken, null, null,
                created.ExpiresAt, payload.LongLength, recordCount);
            try
            {
                await RevokeAsync(incompleteTransfer, CancellationToken.None);
            }
            catch
            {
                // The service retains its short expiry as the last-resort cleanup path.
            }
            throw;
        }

        var pairingUrl = mode == RosterCloudTransferMode.QuickQr
            ? $"{PublicUrl}/#t={Uri.EscapeDataString(created.Id)}&k={Uri.EscapeDataString(Base64Url(keyMaterial))}"
            : null;
        return new RosterCloudTransferInfo(mode, created.Id, created.UploadToken, pairingUrl, normalizedSessionCode,
            created.ExpiresAt, payload.LongLength, recordCount);
    }

    public async Task RevokeAsync(RosterCloudTransferInfo transfer, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(transfer.TransferId) || string.IsNullOrWhiteSpace(transfer.UploadToken))
            return;
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"v1/transfers/{Uri.EscapeDataString(transfer.TransferId)}");
        request.Headers.Add("X-SecRandom-Upload-Token", transfer.UploadToken);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode && response.StatusCode != System.Net.HttpStatusCode.NotFound)
            EnsureSuccess(response);
    }

    private static string CreateSessionCode()
    {
        Span<byte> random = stackalloc byte[SessionCodeLength];
        RandomNumberGenerator.Fill(random);
        Span<char> code = stackalloc char[SessionCodeLength];
        for (var index = 0; index < code.Length; index++)
            code[index] = SessionAlphabet[random[index] % SessionAlphabet.Length];
        return new string(code);
    }

    private static byte[] CreateRosterArchive(MemberList list)
    {
        var name = string.Concat(list.Name.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var csv in new[] { false, true })
            {
                using var data = new MemoryStream();
                Spreadsheet.Write(data, list, csv);
                SyncTransferLimits.EnsurePayloadSize(data.Length, "roster spreadsheet");
                var path = name + (csv ? ".csv" : ".xlsx");
                using var file = archive.CreateEntry(path, CompressionLevel.Fastest).Open();
                data.WriteTo(file);
            }
            using var entry = archive.CreateEntry("secrandom-roster-transfer.json", CompressionLevel.Fastest).Open();
            var json = JsonSerializer.SerializeToUtf8Bytes(RosterTransferDocument.FromList(list), JsonOptions);
            SyncTransferLimits.EnsurePayloadSize(json.LongLength, "roster document");
            entry.Write(json);
        }
        return output.ToArray();
    }

    private static string Base64Url(byte[] value) => Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private sealed record RosterSyncCreateRequest(string Mode, long PayloadLength, string PayloadSha256,
        string? SessionCodeHash, string? ContentType);
    private sealed record RosterSyncCreateResponse(string Id, string UploadToken, DateTimeOffset ExpiresAt);

    public async Task<RosterSyncImportResult> ImportQuickAsync(string pairingUrl, CancellationToken cancellationToken = default)
    {
        if (!TryParseQuickPairing(pairingUrl, out var transferId, out var key))
            throw new InvalidDataException("请使用 SecRandom 快捷传输链接。");

        return DecryptRosterArchive(await DownloadEnvelopeAsync(transferId, cancellationToken), key);
    }

    public async Task<RosterSyncImportResult> ImportSessionAsync(string sessionCode, CancellationToken cancellationToken = default)
    {
        var normalizedCode = NormalizeSessionCode(sessionCode);
        if (normalizedCode.Length != SessionCodeLength)
            throw new InvalidDataException("会话码应为 12 位字母或数字。");

        using var response = await httpClient.PostAsJsonAsync("v1/sessions/resolve",
            new RosterSyncResolveSessionRequest(Sha256Hex(normalizedCode)), JsonOptions, cancellationToken);
        EnsureSuccess(response);
        return DecryptRosterArchive(await ReadEnvelopeAsync(response.Content, cancellationToken),
            Encoding.UTF8.GetBytes(normalizedCode));
    }

    public static string NormalizeSessionCode(string? code) => new(code?.Where(char.IsLetterOrDigit)
        .Select(char.ToUpperInvariant).ToArray() ?? []);

    private static RosterSyncImportResult DecryptRosterArchive(RosterSyncEnvelope envelope, byte[] keyMaterial)
    {
        var plaintext = DecryptArchivePayload(envelope, keyMaterial);
        using var input = new MemoryStream(plaintext, writable: false);
        using var archive = new ZipArchive(input, ZipArchiveMode.Read);
        var documentEntry = archive.GetEntry("secrandom-roster-transfer.json")
            ?? throw new InvalidDataException("传输文件中没有成员名单。");
        using var documentStream = documentEntry.Open();
        SyncTransferLimits.EnsurePayloadSize(documentEntry.Length, "roster document");
        var document = JsonSerializer.Deserialize<RosterTransferDocument>(documentStream, JsonOptions)
            ?? throw new InvalidDataException("传输的名单数据无效。");
        if (document.Version != 1)
            throw new InvalidDataException("不支持此名单版本。");
        return new RosterSyncImportResult(document, document.FileName);
    }

    private static byte[] DecryptArchivePayload(RosterSyncEnvelope envelope, byte[] keyMaterial)
    {
        if (envelope.Format != "secrandom-sync-envelope/v1" || envelope.Encryption != "aes-256-gcm")
            throw new InvalidDataException("不支持此传输格式。");

        var salt = FromBase64Url(envelope.Salt);
        var key = envelope.KeyDerivation switch
        {
            "raw" when keyMaterial.Length == 32 => keyMaterial,
            "pbkdf2-sha256" when envelope.Iterations == Pbkdf2Iterations => Rfc2898DeriveBytes.Pbkdf2(
                keyMaterial, salt, envelope.Iterations.Value, HashAlgorithmName.SHA256, 32),
            _ => throw new InvalidDataException("传输密钥与数据不匹配。")
        };
        var ciphertext = FromBase64Url(envelope.Ciphertext);
        SyncTransferLimits.EnsurePayloadSize(ciphertext.LongLength, "encrypted transfer");
        var plaintext = new byte[ciphertext.Length];
        using (var aes = new AesGcm(key, 16))
            aes.Decrypt(FromBase64Url(envelope.Nonce), ciphertext, FromBase64Url(envelope.Tag), plaintext);
        SyncTransferLimits.EnsurePayloadSize(plaintext.LongLength, "decrypted transfer");
        return plaintext;
    }

    internal static bool IsQuickPairing(string value) => TryParseQuickPairing(value, out _, out _);

    private static bool TryParseQuickPairing(string value, out string transferId, out byte[] key)
    {
        transferId = string.Empty;
        key = [];
        if (!Uri.TryCreate(value, UriKind.Absolute, out var pairing) || string.IsNullOrWhiteSpace(pairing.Fragment)
            || pairing.GetLeftPart(UriPartial.Authority) != PublicUrl)
            return false;
        var values = System.Web.HttpUtility.ParseQueryString(pairing.Fragment.TrimStart('#'));
        transferId = values["t"] ?? string.Empty;
        try
        {
            key = FromBase64Url(values["k"] ?? string.Empty);
            return transferId.Length == 24 && key.Length == 32;
        }
        catch (FormatException)
        {
            transferId = string.Empty;
            key = [];
            return false;
        }
    }

    private async Task<RosterSyncEnvelope> DownloadEnvelopeAsync(string transferId, CancellationToken cancellationToken)
    {
        using var response = await httpClient.GetAsync($"v1/transfers/{Uri.EscapeDataString(transferId)}",
            HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        EnsureSuccess(response);
        return await ReadEnvelopeAsync(response.Content, cancellationToken);
    }

    private static async Task<RosterSyncEnvelope> ReadEnvelopeAsync(HttpContent content, CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength is { } length)
            SyncTransferLimits.EnsurePayloadSize(length, "sync response");

        var bytes = await ReadWithLimitAsync(content, SyncTransferLimits.MaxPayloadBytes, cancellationToken);
        return JsonSerializer.Deserialize<RosterSyncEnvelope>(bytes, JsonOptions)
               ?? throw new InvalidDataException("未收到名单数据。");
    }

    private static async Task<byte[]> ReadWithLimitAsync(HttpContent content, long maximumLength,
        CancellationToken cancellationToken)
    {
        await using var input = await content.ReadAsStreamAsync(cancellationToken);
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (output.Length > maximumLength - read)
                throw new InvalidDataException("传输数据超过 1 MiB 限制。");
            output.Write(buffer, 0, read);
        }
        return output.ToArray();
    }

    private static byte[] FromBase64Url(string value) => Convert.FromBase64String(value.Replace('-', '+').Replace('_', '/')
        .PadRight(value.Length + (4 - value.Length % 4) % 4, '='));
    private static string Sha256Hex(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static void EnsureSuccess(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;
        throw new HttpRequestException($"传输服务返回 {(int)response.StatusCode}，请检查传输码是否有效或已过期。");
    }

    private sealed record RosterSyncEnvelope(string Format, string Encryption, string KeyDerivation, int? Iterations, string Salt, string Nonce, string Tag, string Ciphertext);
    private sealed record RosterSyncResolveSessionRequest(string SessionCodeHash);
}
