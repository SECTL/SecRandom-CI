// Adapted from SECTL/SecRandom RosterSyncTransferService (GPL-3.0).
using System.IO.Compression;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SecRandom4Ci.Rosters;

namespace SecRandom4Ci.Transfer;


public sealed record RosterCloudTransferInfo(
    RosterCloudTransferMode Mode,
    string? TransferId,
    string? UploadToken,
    string? PairingUrl,
    string? SessionCode,
    DateTimeOffset ExpiresAt,
    long PayloadBytes,
    int RecordCount);
