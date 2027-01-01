using System.Globalization;
using System.Text;
using ExcelDataReader;
using Microsoft.VisualBasic.FileIO;
using MiniExcelLibs;

namespace SecRandom4Ci.Rosters;


internal sealed record ImportPlan(List<Member> Rows, int Added, int Updated, int Skipped, int DuplicateNames)
{
    public static ImportPlan Prepare(List<Member> original, List<Member> incoming, bool replace, Conflict conflict, Duplicate duplicates)
    {
        var rows = replace ? [] : original.Select(m => m.Clean()).ToList();
        var byNumber = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var names = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < rows.Count; i++)
        {
            var m = rows[i];
            if (m.Number != "" && !byNumber.TryAdd(m.Number, i)) throw new InvalidDataException($"请先处理重复编号 {m.Number}。");
            names[m.Name] = names.GetValueOrDefault(m.Name) + 1;
        }
        // Match only unambiguous existing identities on replacement. A name alone must never merge two classmates.
        var previous = original.GroupBy(m => (m.Number.Trim(), m.Name.Trim())).Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key, g => g.Single().RecordId);
        var added = 0;
        var updated = 0;
        var skipped = 0;
        var repeated = 0;
        foreach (var source in incoming)
        {
            var m = source.Clean();
            var index = -1;
            if (m.Number != "" && byNumber.TryGetValue(m.Number, out var existing))
            {
                if (conflict == Conflict.Reject) throw new InvalidDataException($"编号 {m.Number} 重复，请选择编号冲突处理方式。");
                if (conflict == Conflict.Skip) { skipped++; continue; }
                if (conflict == Conflict.Clear)
                {
                    if (m.Name == "") throw new InvalidDataException($"编号 {m.Number} 没有姓名，不能清空编号。");
                    m.Number = "";
                }
                else index = existing;
            }
            var count = names.GetValueOrDefault(m.Name) - (index >= 0 && rows[index].Name == m.Name ? 1 : 0);
            if (m.Name.Length > 0 && count > 0)
            {
                repeated++;
                if (duplicates == Duplicate.Skip) { skipped++; continue; }
                if (duplicates == Duplicate.Rename)
                {
                    var n = 2;
                    while (names.ContainsKey($"{m.Name} ({n})")) n++;
                    m.Name += $" ({n})";
                }
            }
            if (index >= 0)
            {
                names[rows[index].Name]--;
                rows[index] = m with { RecordId = rows[index].RecordId };
                updated++;
            }
            else
            {
                if (replace && previous.Remove((m.Number, m.Name), out var id)) m = m with { RecordId = id };
                if (m.Number.Length > 0) byNumber[m.Number] = rows.Count;
                rows.Add(m);
                added++;
            }
            names[m.Name] = names.GetValueOrDefault(m.Name) + 1;
        }
        if (added + updated == 0) throw new InvalidDataException("没有可导入的成员，请检查范围或冲突处理方式。");
        return new(rows, added, updated, skipped, repeated);
    }
}
