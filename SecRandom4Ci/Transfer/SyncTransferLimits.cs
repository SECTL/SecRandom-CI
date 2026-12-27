namespace SecRandom4Ci.Transfer;

/// <summary>
/// Shared limits for encrypted device-sync payloads. The Sync API enforces the same 1 MiB cloud limit.
/// </summary>
public static class SyncTransferLimits
{
    public const long MaxPayloadBytes = 1L * 1024 * 1024;
    public const int MaxOfflineQrPayloadBytes = 300 * 1024;

    public static void EnsurePayloadSize(long length, string parameterName = "payload")
    {
        if (length < 0 || length > MaxPayloadBytes)
            throw new InvalidDataException($"传输内容（{parameterName}）超过 1 MiB 限制。");
    }

    public static void EnsureOfflineQrPayloadSize(long length, string parameterName = "offline QR payload")
    {
        if (length < 0 || length > MaxOfflineQrPayloadBytes)
            throw new InvalidDataException($"离线二维码内容（{parameterName}）超过 300 KiB 限制。");
    }
}
