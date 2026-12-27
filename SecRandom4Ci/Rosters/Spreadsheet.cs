using System.Globalization;
using System.Text;
using ExcelDataReader;
using Microsoft.VisualBasic.FileIO;
using MiniExcelLibs;

namespace SecRandom4Ci.Rosters;

internal sealed record Sheet(string Name, List<string[]> Rows)
{
    public static readonly string[] Fields = ["编号", "名称", "性别", "分组", "标签", "启用"];
    private static readonly string[][] Keywords =
    [
        ["编号", "学号", "序号", "id", "number", "no.", "studentid"],
        ["姓名", "名称", "名字", "学生姓名", "name", "student name"],
        ["性别", "gender", "sex"], ["分组", "组别", "小组", "组名", "group", "班级"],
        ["标签", "tags", "tag"], ["启用", "是否启用", "状态", "enabled", "exists"]
    ];
    public int Width { get; } = Rows.Count == 0 ? 0 : Rows.Max(row => row.Length);
    public string Cell(int row, int col) => row >= 0 && row < Rows.Count && col >= 0 && col < Rows[row].Length
        ? Rows[row][col].Trim() : "";

    public int DetectHeader()
    {
        var best = 0;
        var header = 0;
        for (var row = 0; row < Math.Min(Rows.Count, 30); row++)
        {
            var score = Keywords.Count(keys => Rows[row].Any(c => keys.Contains(c.Trim(), StringComparer.OrdinalIgnoreCase)));
            if (score <= best) continue;
            best = score;
            header = row + 1;
        }
        return header;
    }

    public int[] Map(int header)
    {
        if (header == 0) return Width == 1 ? [-1, 0, -1, -1, -1, -1] :
            Enumerable.Range(0, Fields.Length).Select(i => i < Width ? i : -1).ToArray();
        var used = new HashSet<int>();
        return Keywords.Select(keys =>
        {
            var best = 0;
            var column = -1;
            for (var col = 0; col < Width; col++)
            {
                if (used.Contains(col)) continue;
                var label = Cell(header - 1, col);
                for (var k = 0; k < keys.Length; k++)
                {
                    var score = label.Equals(keys[k], StringComparison.OrdinalIgnoreCase) ? 100 - k :
                        label.Contains(keys[k], StringComparison.OrdinalIgnoreCase) ? 50 - k : 0;
                    if (score <= best) continue;
                    best = score;
                    column = col;
                }
            }
            used.Add(column);
            return column;
        }).ToArray();
    }

    public List<Member> Parse(int first, int last, int[] columns)
    {
        if (first < 1 || last < first || last > Rows.Count) throw new InvalidDataException("请检查数据起止行。");
        if (columns[0] < 0 && columns[1] < 0) throw new InvalidDataException("请至少映射编号或名称列。");
        if (columns.Where(i => i >= 0).GroupBy(i => i).Any(g => g.Count() > 1))
            throw new InvalidDataException("同一列不能映射到多个字段。");
        var rows = new List<Member>();
        for (var row = first - 1; row < last; row++)
        {
            string Get(int field) => Cell(row, columns[field]);
            if (Get(0).Length + Get(1).Length == 0) continue;
            rows.Add(new Member
            {
                Number = Get(0), Name = Get(1), Gender = Get(2), Group = Get(3), Tags = Get(4),
                Enabled = Get(5).ToLowerInvariant() is not ("false" or "0" or "no" or "off" or "disabled" or "否"
                    or "停用" or "禁用" or "未启用" or "无效" or "無効" or "いいえ")
            }.Clean());
        }
        return rows;
    }
}

internal enum Conflict { Reject, Skip, Clear, Update }
internal enum Duplicate { Keep, Rename, Skip }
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

internal static class Spreadsheet
{
    private const int MaxCells = 1_000_000;
    private static void CheckSize(int rows, int cols, int cells)
    {
        if (rows > 50000 || cols > 512 || cells > MaxCells)
            throw new InvalidDataException("表格过大，请只保留名单数据后重试。");
    }

    public static Sheet ParseText(string text)
    {
        text = text.TrimStart('\uFEFF');
        // A merged class title can precede the actual header in a pasted worksheet.
        using var sample = new StringReader(text);
        var separator = ",";
        for (var i = 0; i < 30 && sample.ReadLine() is { } line; i++)
        {
            if (line.Contains('\t')) { separator = "\t"; break; }
            if (line.Contains(',')) break;
            if (line.Contains(';')) { separator = ";"; break; }
        }
        using var parser = new TextFieldParser(new StringReader(text)) { HasFieldsEnclosedInQuotes = true };
        parser.SetDelimiters(separator);
        var rows = new List<string[]>();
        var cells = 0;
        while (!parser.EndOfData)
        {
            var fields = parser.ReadFields() ?? [];
            rows.Add(fields);
            CheckSize(rows.Count, fields.Length, cells += fields.Length);
        }
        return new("文本", rows);
    }

    public static List<Sheet> Read(Stream input, string file)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        if (file.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
        {
            using var bytes = new MemoryStream();
            input.CopyTo(bytes);
            string text;
            try { text = new UTF8Encoding(false, true).GetString(bytes.ToArray()); }
            catch (DecoderFallbackException) { text = Encoding.GetEncoding(54936).GetString(bytes.ToArray()); }
            return [ParseText(text)];
        }
        using var workbook = ExcelReaderFactory.CreateReader(input, new ExcelReaderConfiguration { LeaveOpen = true });
        var sheets = new List<Sheet>();
        var cells = 0;
        do
        {
            var rows = new List<string[]>();
            while (workbook.Read())
            {
                CheckSize(rows.Count + 1, workbook.FieldCount, cells += workbook.FieldCount);
                var row = new string[workbook.FieldCount];
                for (var i = 0; i < row.Length; i++)
                {
                    var value = workbook.GetValue(i);
                    var format = workbook.GetNumberFormatString(i);
                    row[i] = value is double number && format is { Length: > 1 and <= 32 } && format.All(c => c == '0')
                        ? number.ToString(format, CultureInfo.InvariantCulture) : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
                }
                rows.Add(row);
            }
            if (rows.Count > 0) sheets.Add(new Sheet(workbook.Name, rows));
        } while (workbook.NextResult());
        if (sheets.Count == 0) throw new InvalidDataException("工作簿中没有可导入的表格。");
        return sheets;
    }

    public static string[] Values(Member m) => [m.Number, m.Name, m.Gender, m.Group,
        string.Join(',', Member.SplitTags(m.Tags)), m.Enabled ? "是" : "否"];

    public static void Write(Stream output, MemberList list, bool csv)
    {
        list.Validate();
        if (!csv)
        {
            var rows = list.Rows.Select(m => Sheet.Fields.Zip(Values(m)).ToDictionary(pair => pair.First, pair => (object)pair.Second)).ToList();
            MiniExcel.SaveAs(output, rows, excelType: ExcelType.XLSX, sheetName: "成员名单");
            return;
        }
        using var writer = new StreamWriter(output, new UTF8Encoding(true), leaveOpen: true);
        static string Quote(string value)
        {
            if (value.Length > 0 && "=+-@\t\r".Contains(value[0])) value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        writer.WriteLine(string.Join(',', Sheet.Fields));
        foreach (var row in list.Rows) writer.WriteLine(string.Join(',', Values(row).Select(Quote)));
    }
}
