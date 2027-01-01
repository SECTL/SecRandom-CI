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


public sealed record RosterTransferDocument(
    int Version,
    RosterTransferKind Kind,
    string FileName,
    IReadOnlyList<RosterTransferRow> Rows)
{
    internal static RosterTransferDocument FromList(MemberList list) => new(1, RosterTransferKind.Students,
        list.Name + ".secrandom-roster.json", list.Rows.Select(m => new RosterTransferRow(
            m.Enabled, m.Number, m.Name, m.Gender, m.Group, m.Tags)).ToList());
}
