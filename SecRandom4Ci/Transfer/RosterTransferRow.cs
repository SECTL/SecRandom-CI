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


public sealed record RosterTransferRow(
    bool Exists,
    string Id,
    string Name,
    string? DetailOne = null,
    string? DetailTwo = null,
    string? Tags = null);
