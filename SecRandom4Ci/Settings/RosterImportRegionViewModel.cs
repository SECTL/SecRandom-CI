using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using SecRandom4Ci.Rosters;

namespace SecRandom4Ci.Settings;

internal sealed partial class RosterImportRegionViewModel : ObservableObject
{
    private static readonly string[] Labels = ["序号/编号列", "名称列", "性别列", "分组列", "标签列", "启用"];
    private readonly Action<List<Member>?, string> _preview;
    private List<Sheet> _sheets = [];
    private Sheet? _sheet;
    private int _header;
    private int[] _map = [];
    private bool _updating;
    private bool _hasRegion;
    private bool _hasMultipleSheets;
    private string[] _sheetNames = [];
    private int _selectedSheetIndex = -1;
    private string[] _headingOptions = [];
    private int _headingSelectedIndex = -1;
    private bool _warningVisible;
    private decimal? _firstRow;
    private decimal? _lastRow;
    private decimal _maxRow = 1;
    private RosterImportRowViewModel[] _rawRows = [];
    private int _rawSelectedIndex = -1;

    public RosterImportRegionViewModel(Action<List<Member>?, string> preview)
    {
        _preview = preview;
        Clear();
    }

    public ObservableCollection<RosterImportFieldViewModel> Fields { get; } = new();
    public bool HasRegion { get => _hasRegion; set => SetProperty(ref _hasRegion, value); }
    public bool HasMultipleSheets { get => _hasMultipleSheets; set => SetProperty(ref _hasMultipleSheets, value); }
    public string[] SheetNames { get => _sheetNames; set => SetProperty(ref _sheetNames, value); }
    public bool WarningVisible { get => _warningVisible; set => SetProperty(ref _warningVisible, value); }
    public decimal MaxRow { get => _maxRow; set => SetProperty(ref _maxRow, value); }
    public RosterImportRowViewModel[] RawRows { get => _rawRows; set => SetProperty(ref _rawRows, value); }
    public string[] HeadingOptions { get => _headingOptions; set => SetProperty(ref _headingOptions, value); }

    public int SelectedSheetIndex
    {
        get => _selectedSheetIndex;
        set
        {
            if (!SetProperty(ref _selectedSheetIndex, value)) return;
            if (!_updating && value >= 0 && value < _sheets.Count) SelectSheet(_sheets[value]);
        }
    }

    public int HeadingSelectedIndex
    {
        get => _headingSelectedIndex;
        set
        {
            if (!SetProperty(ref _headingSelectedIndex, value)) return;
            if (!_updating && value >= 0) SelectHeader(value);
        }
    }

    public decimal? FirstRow
    {
        get => _firstRow;
        set
        {
            if (!SetProperty(ref _firstRow, value)) return;
            Update();
        }
    }

    public decimal? LastRow
    {
        get => _lastRow;
        set
        {
            if (!SetProperty(ref _lastRow, value)) return;
            Update();
        }
    }

    public int RawSelectedIndex
    {
        get => _rawSelectedIndex;
        set
        {
            if (!SetProperty(ref _rawSelectedIndex, value)) return;
            if (!_updating && value >= 0 && value < RawRows.Length) HeadingSelectedIndex = RawRows[value].Row;
        }
    }

    public void Clear()
    {
        _updating = true;
        try
        {
            _sheet = null;
            HasRegion = false;
            MapFields();
        }
        finally { _updating = false; }
    }

    public void Load(List<Sheet> sheets)
    {
        _updating = true;
        try
        {
            _sheets = sheets;
            SheetNames = sheets.Select(s => s.Name).ToArray();
            HasMultipleSheets = sheets.Count > 1;
            HasRegion = true;
            _selectedSheetIndex = 0;
            OnPropertyChanged(nameof(SelectedSheetIndex));
        }
        finally { _updating = false; }
        SelectSheet(sheets[0]);
    }

    private void SelectSheet(Sheet selected)
    {
        _updating = true;
        try
        {
            _sheet = selected;
            var last = selected.Rows.Count;
            while (last > 1 && selected.Rows[last - 1].All(string.IsNullOrWhiteSpace)) last--;
            MaxRow = last;
            LastRow = last;
            var options = Enumerable.Range(1, last).Select(row => $"第 {row} 行")
                .Prepend("无表头（用 A、B、C 作为列名）").ToArray();
            HeadingOptions = options;
            var header = selected.DetectHeader();
            HeadingSelectedIndex = header;
            WarningVisible = last > 1 && header == 0;
        }
        finally { _updating = false; }
        SelectHeader(HeadingSelectedIndex);
    }

    private void SelectHeader(int header)
    {
        if (_sheet == null) return;
        _updating = true;
        try
        {
            _header = header;
            if (header > 0) WarningVisible = false;
            var last = (int)MaxRow;
            FirstRow = Math.Min(header + 1, last);
            if (LastRow < FirstRow) LastRow = last;
            var size = Math.Min(5, last);
            var start = Math.Clamp(header - (size - 1) / 2, 1, last - size + 1);
            var rows = new List<RosterImportRowViewModel>();
            for (var row = start; row < start + size; row++)
            {
                var line = string.Join("  |  ", _sheet.Rows[row - 1].Where(v => !string.IsNullOrWhiteSpace(v)));
                rows.Add(new RosterImportRowViewModel(row, line));
            }
            RawRows = rows.ToArray();
            RawSelectedIndex = header > 0 ? header - start : -1;
            MapFields();
        }
        finally { _updating = false; }
        Update();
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
        Fields.Clear();
        for (var i = 0; i < Labels.Length; i++)
        {
            var index = i;
            Fields.Add(new RosterImportFieldViewModel(Labels[i], columns.ToArray(), _map[i] + 1, value =>
            {
                _map[index] = value - 1;
                Update();
            }));
        }
    }

    private void Update()
    {
        if (_updating || _sheet == null) return;
        try
        {
            var first = (int)(FirstRow ?? 0);
            if (first <= _header) throw new InvalidDataException("数据起始行应在表头之后");
            var rows = _sheet.Parse(first, (int)(LastRow ?? 0), _map);
            if (rows.Count == 0) throw new InvalidDataException("所选范围内没有可导入的成员");
            _preview(rows, "");
        }
        catch (InvalidDataException ex) { _preview(null, ex.Message); }
    }
}
