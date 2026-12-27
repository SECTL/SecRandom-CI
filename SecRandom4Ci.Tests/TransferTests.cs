using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using QRCoder;
using SecRandom4Ci.Transfer;
using SecRandom4Ci.Rosters;
using Xunit;

namespace SecRandom4Ci.Tests;

public sealed class TransferTests
{
    private static RosterTransferDocument Sample() => new(1, RosterTransferKind.Students, "一班",
        Enumerable.Range(1, 20).Select(i => new RosterTransferRow(i > 1, $"{i:D3}", $"同学{i}", "女", "B", "组长")).ToList());
    private static string Url(byte[] value) => Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task OfflineQrReadsPaddedFramesInReverseOrderAndIgnoresDuplicates()
    {
        var sample = Sample();
        var key = Url(RandomNumberGenerator.GetBytes(32));
        var session = Guid.NewGuid().ToString("N");
        using var stream = new MemoryStream();
        using (var compressor = new BrotliStream(stream, CompressionLevel.Optimal, leaveOpen: true))
            JsonSerializer.Serialize(compressor, sample, Options);
        var payload = stream.ToArray();
        var chunks = payload.Chunk(128).ToArray();
        Assert.True(chunks.Length > 1);
        var checksum = Convert.ToHexString(SHA256.HashData(payload));
        var fields = $"{session}|{Url(Encoding.UTF8.GetBytes(sample.FileName))}|{payload.Length}|{chunks.Length}|{checksum}";
        var signature = HMACSHA256.HashData(Encoding.ASCII.GetBytes(key), Encoding.UTF8.GetBytes(
            "secrandom-roster-offline-qr/v2\n" + fields.Replace('|', '\n')));
        var manifest = $"SRQR2M|{fields}|{Url(signature)}";
        var qr = new RosterTransferService(key);
        var frames = qr.CreateImportAccumulator();
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(manifest, QRCodeGenerator.ECCLevel.M);
        using var png = new MemoryStream(new PngByteQRCode(data).GetGraphic(6));
        Assert.Equal(manifest, await qr.DecodeQrTextAsync(png));
        Assert.Equal(RosterQrFrameImportResult.Rejected, frames.Add(manifest.Replace(session, Guid.NewGuid().ToString("N"))));
        Assert.Equal(RosterQrFrameImportResult.Accepted, frames.Add(manifest));
        for (var i = chunks.Length - 1; i >= 0; i--)
        {
            var padded = new byte[128];
            chunks[i].CopyTo(padded, 0);
            var frame = $"SRQR2D|{session}|{i:D4}|{i * 128:D7}|{payload.Length}|{checksum}|{Convert.ToBase64String(padded)}";
            Assert.Equal(RosterQrFrameImportResult.Accepted, frames.Add(frame));
            Assert.Equal(RosterQrFrameImportResult.Duplicate, frames.Add(frame));
        }
        Assert.True(frames.IsComplete);
        Assert.Equal(sample.Rows, frames.GetCompletedDocument().Rows);
    }

    [Fact]
    public async Task ExportedOfflineImagesCanBeReadAsOneRoster()
    {
        var service = new RosterTransferService(Url(RandomNumberGenerator.GetBytes(32)));
        var list = Sample();
        var session = await service.CreateExportSessionAsync(list);
        Assert.True(session.DataFrameCount > 1);
        var reader = service.CreateImportAccumulator();
        foreach (var png in session.Frames)
        {
            using var image = new MemoryStream(png, false);
            var value = await service.DecodeQrTextAsync(image);
            Assert.NotNull(value);
            Assert.Equal(RosterQrFrameImportResult.Accepted, reader.Add(value));
        }
        Assert.Equal(list.Rows, reader.GetCompletedDocument().Rows);
    }

    private sealed class TransferServer(bool failUpload) : HttpMessageHandler
    {
        public bool Revoked;
        public string? Upload, SessionHash;
        public const string Id = "012345678901234567890123";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/v1/transfers" && request.Method == HttpMethod.Post)
            {
                var data = await request.Content!.ReadFromJsonAsync<JsonElement>(token);
                Assert.Equal("roster", data.GetProperty("contentType").GetString());
                SessionHash = data.GetProperty("sessionCodeHash").GetString();
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { id = Id, uploadToken = "test", expiresAt = DateTimeOffset.UtcNow.AddMinutes(2) }) };
            }
            if (request.Method == HttpMethod.Put || request.Method == HttpMethod.Delete)
            {
                Assert.Equal("test", request.Headers.GetValues("X-SecRandom-Upload-Token").Single());
                if (request.Method == HttpMethod.Delete)
                {
                    Assert.Equal($"/v1/transfers/{Id}", path);
                    Revoked = true;
                    return new(HttpStatusCode.NoContent);
                }
                Assert.Equal($"/v1/transfers/{Id}/payload", path);
                Upload = await request.Content!.ReadAsStringAsync(token);
                return new(failUpload ? HttpStatusCode.BadRequest : HttpStatusCode.OK);
            }
            if (path == "/v1/sessions/resolve")
            {
                var data = await request.Content!.ReadFromJsonAsync<JsonElement>(token);
                Assert.Equal(SessionHash, data.GetProperty("sessionCodeHash").GetString());
            }
            else Assert.Equal($"/v1/transfers/{Id}", path);
            return new(HttpStatusCode.OK) { Content = new StringContent(Upload!, Encoding.UTF8, "application/json") };
        }
    }

    [Theory]
    [InlineData(RosterCloudTransferMode.QuickQr)]
    [InlineData(RosterCloudTransferMode.SessionCode)]
    public async Task EncryptedExportRoundTripsAndRevokes(RosterCloudTransferMode mode)
    {
        var handler = new TransferServer(false);
        using var client = new HttpClient(handler) { BaseAddress = new Uri(RosterSyncTransferService.PublicUrl) };
        var service = new RosterSyncTransferService(client);
        var list = new MemberList { Rows = [new Member { Number = "01", Name = "甲", Group = "一组", Tags = "值日", Enabled = false }] };
        var transfer = await service.CreateAsync(list, mode, default);
        Assert.DoesNotContain("一组", handler.Upload);
        var result = mode == RosterCloudTransferMode.QuickQr
            ? await service.ImportQuickAsync(transfer.PairingUrl!) : await service.ImportSessionAsync(transfer.SessionCode!);
        Assert.Equal(RosterTransferDocument.FromList(list).Rows, result.Document.Rows);
        await service.RevokeAsync(transfer);
        Assert.True(handler.Revoked);
    }

    [Fact]
    public async Task FailedUploadRevokesIncompleteTransfer()
    {
        var handler = new TransferServer(true);
        using var client = new HttpClient(handler) { BaseAddress = new Uri(RosterSyncTransferService.PublicUrl) };
        var service = new RosterSyncTransferService(client);
        var list = new MemberList { Rows = [new Member { Name = "示例" }] };
        await Assert.ThrowsAsync<HttpRequestException>(() => service.CreateAsync(list, RosterCloudTransferMode.QuickQr, default));
        Assert.True(handler.Revoked);
    }

    private sealed class SyncHandler(object envelope) : HttpMessageHandler
    {
        public string? Path;
        public string? Body;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Path = request.RequestUri!.PathAndQuery;
            Body = request.Content == null ? null : await request.Content.ReadAsStringAsync(token);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(envelope) };
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SyncReceivesEncryptedRosterWithoutSendingDecryptionKey(bool quick)
    {
        var sample = Sample();
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        using (var entry = archive.CreateEntry("secrandom-roster-transfer.json").Open())
            JsonSerializer.Serialize(entry, sample, Options);
        const string code = "AA11BB22CC33";
        var salt = RandomNumberGenerator.GetBytes(16);
        var key = quick ? RandomNumberGenerator.GetBytes(32) : Rfc2898DeriveBytes.Pbkdf2(code, salt, 600000, HashAlgorithmName.SHA256, 32);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var bytes = new byte[stream.Length];
        var tag = new byte[16];
        using (var aes = new AesGcm(key, 16)) aes.Encrypt(nonce, stream.ToArray(), bytes, tag);
        var handler = new SyncHandler(new { format = "secrandom-sync-envelope/v1", encryption = "aes-256-gcm",
            keyDerivation = quick ? "raw" : "pbkdf2-sha256", iterations = 600000, salt = Url(salt), nonce = Url(nonce),
            tag = Url(tag), ciphertext = Url(bytes) });
        using var client = new HttpClient(handler) { BaseAddress = new Uri(RosterSyncTransferService.PublicUrl) };
        var service = new RosterSyncTransferService(client);
        const string id = "012345678901234567890123";
        var result = quick ? await service.ImportQuickAsync($"{client.BaseAddress}#t={id}&k={Url(key)}")
            : await service.ImportSessionAsync("aa11-bb22-cc33");
        Assert.Equal(quick ? $"/v1/transfers/{id}" : "/v1/sessions/resolve", handler.Path);
        Assert.DoesNotContain(code, handler.Body ?? "");
        Assert.DoesNotContain(Url(key), handler.Body ?? "");
        Assert.Equal(sample.Rows, result.Document.Rows);
    }
}
