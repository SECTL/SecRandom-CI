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
