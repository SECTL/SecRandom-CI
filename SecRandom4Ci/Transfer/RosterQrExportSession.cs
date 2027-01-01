// Adapted from SECTL/SecRandom RosterTransferService (GPL-3.0).
using System.Collections.Generic;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using QRCoder;
using SecRandom4Ci.Rosters;
using SkiaSharp;
using ZXing;
using ZXing.Common;

namespace SecRandom4Ci.Transfer;


public sealed record RosterQrExportSession(
    string SessionId,
    IReadOnlyList<byte[]> Frames,
    int DataFrameCount,
    int PayloadBytes,
    int RecordCount);
