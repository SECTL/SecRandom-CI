// Adapted from SECTL/SecRandom RollCallListImportView (GPL-3.0).
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Styling;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using ClassIsland.Core.Icons;
using FluentAvalonia.UI.Controls;
using SecRandom4Ci.Rosters;
using SecRandom4Ci.Transfer;
using static SecRandom4Ci.Settings.Ui;

namespace SecRandom4Ci.Settings;

internal sealed partial class ImportView : UserControl
{
    private readonly MemberList _target;
    private readonly Action<ImportPlan?> _finish;
    private readonly TextBlock _message = Secondary("");
    private TextBlock _fileName = Secondary("尚未选择文件");
    private readonly ContentControl _source = new();
    private readonly RosterImportRegionSelector _region;
    private readonly DataGrid _preview = new()
    {
        Height = 150, AutoGenerateColumns = false, IsReadOnly = true, CanUserSortColumns = false,
        GridLinesVisibility = DataGridGridLinesVisibility.Horizontal
    };
    private readonly Button _submit;
    private readonly Control _results;
    private CancellationTokenSource _operation = new();
    private List<Member>? _incoming;
    private enum SourceMode { File, QuickQr, OfflineQr, Session, Paste }

    public ImportView(MemberList target, Action<ImportPlan?> finish)
    {
        _target = target;
        _finish = finish;
        _region = new RosterImportRegionSelector(Preview);
        var modes = Options(["Excel/CSV", "扫码快速导入", "无网扫码导入", "会话码导入", "粘贴导入"], 0,
            i => SelectMode((SourceMode)i), double.NaN);
        AutomationProperties.SetName(modes, "选择导入方式");
        _submit = ActionButton("导入", Submit, true);
        var actions = Inline(ActionButton("取消", () => finish(null)), _submit);
        actions.Spacing = 4;
        var footer = Columns("*,Auto", _message, actions);
        _message.Margin = new(0, 0, 6, 0);
        var info = new InfoBar { Title = "成员名单导入", Message = "从 Excel 或 CSV 文件导入编号、名称、性别、分组、标签和启用状态",
            Severity = InfoBarSeverity.Informational, IsClosable = false, IsOpen = true };
        _results = Results();
        Content = TransferDrawer("导入成员名单", target.Name, 8, footer, info, Group("选择导入方式", modes), _source, _region, _results);
        SelectMode(SourceMode.File);
        DetachedFromVisualTree += (_, _) => _operation.Cancel();
    }

    private Control Results()
    {
        // Avalonia 11 reserves space for a sort arrow even on read-only preview headers.
        _preview.Styles.Add(new Style(selector => selector.OfType<DataGridColumnHeader>())
        {
            Setters = { new Setter(TemplatedControl.TemplateProperty, new FuncControlTemplate<DataGridColumnHeader>((header, _) =>
            {
                var label = Hint("");
                label.Margin = new(8, 0);
                label.Bind(TextBlock.TextProperty, new Binding(nameof(header.Content)) { Source = header });
                var cell = new Border { Child = label, BorderThickness = new(0, 0, 1, 1), MinHeight = 32 };
                cell.Bind(Border.BorderBrushProperty, cell.GetResourceObservable("ControlStrokeColorDefaultBrush"));
                cell.Bind(Border.BackgroundProperty, cell.GetResourceObservable("CardBackgroundFillColorDefaultBrush"));
                return cell;
            })) }
        });
        void ColumnFor(string header, string path, int width = 50, int ratio = 1) => _preview.Columns.Add(new DataGridTextColumn
        {
            Header = header, Binding = new Binding(path), Width = new(ratio, DataGridLengthUnitType.Star), MinWidth = width
        });
        ColumnFor("序号/编号", nameof(Member.Number), 76);
        ColumnFor("名称", nameof(Member.Name), 78, 2);
        ColumnFor("性别", nameof(Member.Gender));
        ColumnFor("分组", nameof(Member.Group));
        ColumnFor("标签", nameof(Member.Tags));
        _preview.Columns.Add(new DataGridCheckBoxColumn { Header = "启用", Width = new(52), Binding = new Binding(nameof(Member.Enabled)) { Mode = BindingMode.OneWay } });
        var border = Frame(_preview);
        border.CornerRadius = new(4, 4, 0, 0);
        return border;
    }

    private void SelectMode(SourceMode mode)
    {
        CancelOperation();
        _region.Clear();
        _region.IsVisible = mode == SourceMode.File;
        Preview(null, "");
        switch (mode)
        {
            case SourceMode.File:
                _message.Text = "请选择文件后确认列映射";
                _fileName = Secondary("尚未选择文件");
                _source.Content = Group("选择文件", Stack(4, AccentButton(FluentIcons.FolderOpenFilled, "选择 Excel/CSV 文件",
                    () => Run(PickWorkbook)), _fileName, Secondary("支持 .xlsx、.xls、.csv；导入区域可自行选择", true)));
                break;
            case SourceMode.Paste:
                var input = new TextBox { AcceptsReturn = true, Height = 108, TextWrapping = TextWrapping.Wrap,
                    Watermark = "每行一个名字，或粘贴从 Excel 复制的多列表格" };
                input.TextChanging += (_, _) => { _region.IsVisible = false; Preview(null, ""); };
                _source.Content = Group("粘贴导入", Column(input, AccentButton(FluentIcons.ClipboardFilled, "预览表格", () =>
                {
                    try { OpenSheets([Spreadsheet.ParseText(input.Text ?? "")]); }
                    catch (Exception ex) { Preview(null, ex.Message); }
                })));
                break;
            case SourceMode.Session:
                _source.Content = SessionInput();
                break;
            default:
                _source.Content = Scanner(mode == SourceMode.OfflineQr);
                break;
        }
    }

    private async Task PickWorkbook(CancellationToken token)
    {
        var provider = TopLevel.GetTopLevel(this)!.StorageProvider;
        var files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择成员名单文件", FileTypeFilter = [new FilePickerFileType("Excel 或 CSV") { Patterns = ["*.xlsx", "*.xls", "*.csv"] }]
        });
        token.ThrowIfCancellationRequested();
        if (files.Count == 0) return;
        _fileName.Text = files[0].Name;
        _region.Clear();
        Preview(null, "正在读取…");
        await using var stream = await files[0].OpenReadAsync();
        if (stream.CanSeek && stream.Length > 32 * 1024 * 1024) throw new InvalidDataException("名单文件不能超过 32 MB");
        var sheets = await Task.Run(() => Spreadsheet.Read(stream, files[0].Name), token);
        token.ThrowIfCancellationRequested();
        OpenSheets(sheets);
    }

    private void OpenSheets(List<Sheet> sheets)
    {
        var available = sheets.Where(s => s.Rows.Count > 0).ToList();
        if (available.Count == 0) throw new InvalidDataException("请先选择或粘贴名单");
        _region.IsVisible = true;
        _region.Load(available);
    }

    private void Preview(List<Member>? rows, string status)
    {
        _incoming = rows;
        _results.IsVisible = rows != null;
        _preview.ItemsSource = rows?.Take(3).ToArray();
        _submit.IsEnabled = rows is { Count: > 0 };
        _message.Text = rows == null ? status : _region.IsVisible
            ? $"已读取 {rows.Count} 行，标签自动按逗号、顿号、分号、空白、竖线或斜杠等拆分并去重"
            : $"已接收 {rows.Count} 条名单记录，可以导入";
    }

    private async void Submit()
    {
        if (_incoming is not { Count: > 0 } rows || TopLevel.GetTopLevel(this) is not { } owner) return;
        var token = _operation.Token;
        _submit.IsEnabled = false;
        try
        {
            var duplicates = Duplicate.Keep;
            var names = rows.Where(m => m.Name.Length > 0).GroupBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1).Select(g => g.Key).Order().ToArray();
            if (names.Length > 0)
            {
                var dialog = Dialog("发现重复名称", Text($"以下 {names.Length} 个名称重复：\n{string.Join('\n', names.Take(10))}\n\n" +
                    "可以保留重名并继续导入，系统会用内部标识区分记录"), "保留重名导入");
                dialog.SecondaryButtonText = "自动重命名";
                dialog.CloseButtonText = "返回修改";
                var result = await dialog.ShowAsync(owner);
                if (result == ContentDialogResult.None || token.IsCancellationRequested) return;
                if (result == ContentDialogResult.Secondary) duplicates = Duplicate.Rename;
            }

            var replace = true;
            if (_target.Rows.Count > 0)
            {
                var dialog = Dialog("覆盖当前名单", Text($"当前名单已有 {_target.Rows.Count} 名成员，本次将导入 {rows.Count} 名成员\n" +
                    "覆盖导入会替换当前名单内容，追加导入会保留原有成员"), "覆盖导入");
                dialog.SecondaryButtonText = "追加导入";
                dialog.DefaultButton = ContentDialogButton.Close;
                var result = await dialog.ShowAsync(owner);
                if (result == ContentDialogResult.None || token.IsCancellationRequested) return;
                replace = result == ContentDialogResult.Primary;
            }

            var conflict = Conflict.Reject;
            var existing = replace ? Array.Empty<Member>() : _target.Rows.ToArray();
            var numbers = existing.Concat(rows).Select(m => m.Number.Trim()).Where(n => n.Length > 0)
                .GroupBy(n => n, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToArray();
            var overlap = names.Length == 0 && existing.Select(m => m.Name.Trim()).Where(n => n.Length > 0)
                .Intersect(rows.Select(m => m.Name), StringComparer.OrdinalIgnoreCase).Any();
            if (numbers.Length > 0 || overlap)
            {
                var byNumber = Options(["跳过冲突行", "清空重复编号", "按编号更新"], 0, width: double.NaN);
                var byName = Options(["保留同名成员", "自动添加序号", "跳过同名成员"], 0, width: double.NaN);
                var body = Column();
                if (numbers.Length > 0)
                {
                    body.Children.Add(Secondary($"重复编号：{string.Join("、", numbers.Take(10))}"));
                    body.Children.Add(Field("编号冲突", byNumber));
                }
                if (overlap) body.Children.Add(Field("重名处理", byName));
                var dialog = Dialog("处理名单冲突", body, "导入");
                dialog.DefaultButton = ContentDialogButton.Close;
                if (await dialog.ShowAsync(owner) != ContentDialogResult.Primary || token.IsCancellationRequested) return;
                if (numbers.Length > 0) conflict = byNumber.SelectedIndex switch { 1 => Conflict.Clear, 2 => Conflict.Update, _ => Conflict.Skip };
                if (overlap) duplicates = (Duplicate)byName.SelectedIndex;
            }
            if (ReferenceEquals(_incoming, rows) && !token.IsCancellationRequested)
                _finish(ImportPlan.Prepare(_target.Rows, rows, replace, conflict, duplicates));
        }
        catch (InvalidDataException ex) { _message.Text = ex.Message; }
        finally { _submit.IsEnabled = _incoming is { Count: > 0 }; }
    }

    private void CancelOperation()
    {
        _operation.Cancel();
        _operation.Dispose();
        _operation = new CancellationTokenSource();
    }

    private async void Run(Func<CancellationToken, Task> action)
    {
        CancelOperation();
        var token = _operation.Token;
        try { await action(token); }
        catch (Exception) when (token.IsCancellationRequested) { }
        catch (OperationCanceledException) { Preview(null, "接收已取消或超时"); }
        catch (Exception ex) { Preview(null, $"导入失败\n{ex.Message}"); }
    }
}
