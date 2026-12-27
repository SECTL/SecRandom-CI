using System.Reflection;

namespace SecRandom4Ci.Transfer;

internal static class TransferKeys
{
    public static string? OfflineQr => Read("SECRANDOM_OFFLINE_QR_API_KEY");
    private static string? Read(string name) => typeof(TransferKeys).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(a => a.Key == name)?.Value ?? Environment.GetEnvironmentVariable(name);

    public static HttpClient CreateClient()
    {
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = new Uri(RosterSyncTransferService.PublicUrl),
            Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = SyncTransferLimits.MaxPayloadBytes
        };
        if (Read("SECRANDOM_SYNC_API_KEY") is { Length: > 0 } key)
            client.DefaultRequestHeaders.Add("X-SecRandom-Api-Key", key);
        return client;
    }
}
