// Adapted from SECTL/SecRandom RosterImportRegionSelector (GPL-3.0).
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using SecRandom4Ci.Rosters;
using static SecRandom4Ci.Settings.Ui;

namespace SecRandom4Ci.Settings;

internal sealed class RosterImportRegionSelector : UserControl
{
    private readonly ContentControl _region = new();
    private readonly StackPanel _fields = new() { Spacing = 4 };
    private readonly Action<List<Member>?, string> _preview;
    private Sheet? _sheet;
    private int _header;
    private int[] _map = [];
    private NumericUpDown _first = null!, _last = null!;
    private bool _updating;
    private static readonly string[] Labels = ["序号/编号列", "名称列", "性别列", "分组列", "标签列", "启用"];

    public RosterImportRegionSelector(Action<List<Member>?, string> preview)
    {
        _preview = preview;
        var mapping = Group("列映射", Stack(4,
            Secondary("编号和名称至少选择一列，两者都为空的行会跳过\n未选择「启用」列时，默认启用所有条目"), _fields));
        Content = Column(_region, mapping);
        Clear();
    }

    public void Clear()
    {
        _sheet = null;
        _region.Content = null;
        _region.IsVisible = false;
        MapFields();
    }

    public void Load(List<Sheet> sheets)
    {
        var sheet = Options(sheets.Select(s => s.Name), 0, width: double.NaN);
        var choose = TransferField("工作表", sheet);
        choose.IsVisible = sheets.Count > 1;
        var area = new ContentControl();
        _region.Content = Group("导入区域", Stack(4, Secondary("选择工作表、表头行和数据行范围，区域以外的内容不会被导入"), choose, area));
        _region.IsVisible = true;
        _first = RowNumber("起始行");
        _last = RowNumber("结束行");
        _first.ValueChanged += (_, _) => Update();
        _last.ValueChanged += (_, _) => Update();
        var range = Inline(_first, Text("至"), _last);
        range.Spacing = 6;
        var heading = new ComboBox { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
        var warning = Text("未能自动识别表头行，已按无表头处理，请手动确认");
        warning.Bind(TextBlock.ForegroundProperty, warning.GetResourceObservable("SystemFillColorCautionBrush"));
        var hint = Secondary("点击下面任意一行，可将其设为表头行");
        hint.Margin = new(0, 4, 0, 0);
        var raw = new ListBox { MaxHeight = 200, Padding = default };
        area.Content = Stack(4, TransferField("表头行", heading), warning, TransferField("数据行范围", range), hint, raw,
            Secondary("这里只显示表头行附近的 5 行，更靠后的行请在上方「表头行」里选择", true));
        sheet.SelectionChanged += (_, _) => { if (sheet.SelectedIndex >= 0) SelectSheet(sheets[sheet.SelectedIndex]); };
        heading.SelectionChanged += (_, _) => { if (!_updating && heading.SelectedIndex >= 0) SelectHeader(heading.SelectedIndex); };
        raw.SelectionChanged += (_, _) =>
        {
            if (!_updating && raw.SelectedItem is Control { Tag: int row }) heading.SelectedIndex = row;
        };
        SelectSheet(sheets[0]);

        void SelectSheet(Sheet selected)
        {
            _updating = true;
            _sheet = selected;
            var last = selected.Rows.Count;
            while (last > 1 && selected.Rows[last - 1].All(string.IsNullOrWhiteSpace)) last--;
            _first.Maximum = _last.Maximum = last;
            _last.Value = last;
            heading.ItemsSource = Enumerable.Range(1, last).Select(row => $"第 {row} 行")
                .Prepend("无表头（用 A、B、C 作为列名）").ToArray();
            heading.SelectedIndex = selected.DetectHeader();
            warning.IsVisible = last > 1 && heading.SelectedIndex == 0;
            SelectHeader(heading.SelectedIndex);
        }
        void SelectHeader(int header)
        {
            if (_sheet == null) return;
            _updating = true;
            _header = header;
            if (header > 0) warning.IsVisible = false;
            var last = (int)_last.Maximum;
            _first.Value = Math.Min(header + 1, last);
            if (_last.Value < _first.Value) _last.Value = last;
            var size = Math.Min(5, last);
            var start = Math.Clamp(header - (size - 1) / 2, 1, last - size + 1);
            var rows = new List<Control>();
            for (var row = start; row < start + size; row++)
            {
                var number = Secondary($"第 {row} 行");
                number.MinWidth = 52;
                var line = string.Join("  |  ", _sheet.Rows[row - 1].Where(v => !string.IsNullOrWhiteSpace(v)));
                var value = Text(line.Length > 0 ? line : "（空行）");
                value.TextTrimming = TextTrimming.CharacterEllipsis;
                value.MaxLines = 2;
                var entry = Columns("Auto,8,*", number, new Panel(), value);
                entry.Tag = row;
                rows.Add(entry);
            }
            raw.ItemsSource = rows;
            raw.SelectedIndex = header > 0 ? header - start : -1;
            MapFields();
            _updating = false;
            Update();
        }
    }

    private static NumericUpDown RowNumber(string label)
    {
        var input = new NumericUpDown { Minimum = 1, Increment = 1, Width = 120, FormatString = "0", ClipValueToMinMax = true };
        AutomationProperties.SetName(input, label);
        return input;
    }

    private static string ColumnName(int column)
    {
        var name = "";
        for (var n = column + 1; n > 0; n = (n - 1) / 26) name = (char)('A' + (n - 1) % 26) + name;
        return name;
    }

    private void MapFields()
    {
        _map = _sheet?.Map(_header) ?? Enumerable.Repeat(-1, Labels.Length).ToArray();
        var columns = new List<string> { "无" };
        for (var i = 0; i < (_sheet?.Width ?? 0); i++)
        {
            var name = _sheet!.Cell(_header - 1, i);
            columns.Add(name.Length == 0 ? ColumnName(i) : columns.Contains(name) ? $"{name} ({ColumnName(i)})" : name);
        }
        _fields.Children.Clear();
        for (var i = 0; i < Labels.Length; i++)
        {
            var index = i;
            var box = Options(columns, _map[i] + 1, n => { _map[index] = n - 1; Update(); }, double.NaN);
            _fields.Children.Add(TransferField(Labels[i], box));
        }
    }

    private void Update()
    {
        if (_updating || _sheet == null) return;
        try
        {
            var first = (int)(_first.Value ?? 0);
            if (first <= _header) throw new InvalidDataException("数据起始行应在表头之后");
            var rows = _sheet.Parse(first, (int)(_last.Value ?? 0), _map);
            if (rows.Count == 0) throw new InvalidDataException("所选范围内没有可导入的成员");
            _preview(rows, "");
        }
        catch (InvalidDataException ex) { _preview(null, ex.Message); }
    }
}
