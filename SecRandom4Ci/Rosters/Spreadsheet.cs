using System.Globalization;
using System.Text;
using ExcelDataReader;
using Microsoft.VisualBasic.FileIO;
using MiniExcelLibs;

namespace SecRandom4Ci.Rosters;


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
