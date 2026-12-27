// Adapted from SecRandom's RollCallListSettingsPage (GPL-3.0).
using Avalonia;
using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Input;
using Avalonia.Media;
using ClassIsland.Core.Controls;
using ClassIsland.Core.Icons;
using FluentAvalonia.UI.Controls;
using SecRandom4Ci.Rosters;
using static SecRandom4Ci.Settings.Ui;

namespace SecRandom4Ci.Settings;

internal sealed class RosterEditor : UserControl
{
    private readonly FlashController _controller;
    private readonly Action _back;
    private readonly List<MemberList> _lists;
    private MemberList _current;
    private readonly DrawerHost _host = new() { DrawerPlacement = DrawerHost.DrawerPlacementEnum.Right };
    private readonly DataGrid _table = new()
    {
        AutoGenerateColumns = false, CanUserSortColumns = true, CanUserResizeColumns = true,
        GridLinesVisibility = DataGridGridLinesVisibility.Horizontal, SelectionMode = DataGridSelectionMode.Single
    };
    private readonly TextBlock _duplicateHint = Hint(""), _message = Text("", 13), _empty = Text("");
    private readonly TextBox _search = new() { Watermark = "搜索编号、名称、分组或标签", MaxWidth = 245 };
    private readonly CommandBarButton _listButton;
    private double _drawerWidth;

    public RosterEditor(FlashController controller, Action back)
    {
        _controller = controller;
        _back = back;
        _lists = controller.Store.Lists.Select(l => l.Copy()).ToList();
        _current = _lists.Single(l => l.Id == controller.Store.Active.Id);
        var bar = new CommandBar { DefaultLabelPosition = CommandBarDefaultLabelPosition.Right };
        CommandBarButton Command(string glyph, string label, Action action)
        {
            var button = new CommandBarButton { IconSource = new FluentIconSource(glyph), Label = label };
            button.Click += (_, _) => { if (_table.CommitEdit()) action(); };
            bar.PrimaryCommands.Add(button);
            return button;
        }
        _listButton = Command(FluentIcons.PeopleListFilled, _current.Name, Lists);
        Command(FluentIcons.ArrowClockwiseFilled, "刷新", () => Reload());
        Command(FluentIcons.SettingsFilled, "编辑名单", () => EditList(_current));
        bar.PrimaryCommands.Add(new CommandBarSeparator());
        Command(FluentIcons.PersonAddFilled, "添加成员", Add);
        Command(FluentIcons.TagEditFilled, "批量标签", Tags);
        Command(FluentIcons.PeopleAddFilled, "导入名单", Import);
        Command(FluentIcons.ArrowDownloadFilled, "导出名单", Export);
        BuildColumns();
        _table.CellEditEnded += (_, _) => UpdateDuplicateHint();
        _empty.HorizontalAlignment = HorizontalAlignment.Center;
        _empty.IsHitTestVisible = false;
        _search.TextChanging += (_, _) => Table();
        var title = Columns("Auto,*", PageTitle("名单管理", back), _search);
        _search.HorizontalAlignment = HorizontalAlignment.Right;
        title.Margin = new(0, 0, 0, 8);
        var actions = Inline(ActionButton("取消", back), ActionButton("保存并使用", Save, true));
        var bottom = Columns("*,Auto", _duplicateHint, actions);
        bottom.Margin = new(0, 8, 0, 0);
        _message.Margin = new(0, 8, 0, 0);
        var table = new Border
        {
            CornerRadius = new(4, 4, 0, 0), BorderThickness = new(1), ClipToBounds = true,
            Margin = new(0, 8, 0, 0), Child = new Panel { Children = { _table, _empty } }
        };
        table.Bind(Border.BorderBrushProperty, table.GetResourceObservable("ControlElevationBorderBrush"));
        var body = PageContainer(Rows("Auto,Auto,*,Auto,Auto", title, Frame(bar), table, _message, bottom));
        _host.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        _host.VerticalContentAlignment = VerticalAlignment.Stretch;
        _host.Content = body;
        _host.PropertyChanged += (_, e) =>
        {
            if (e.Property != DrawerHost.IsDrawerOpenProperty) return;
            body.IsEnabled = !_host.IsDrawerOpen;
            if (!_host.IsDrawerOpen) _host.DrawerContent = null;
        };
        _host.SizeChanged += (_, _) => ResizeDrawer();
        Content = _host;
        Reload();
    }

    private void ResizeDrawer()
    {
        if (_host.DrawerContent is Control content)
            content.Width = Math.Max(0, Math.Min(_host.Bounds.Width - content.Margin.Left - content.Margin.Right,
                _drawerWidth));
    }

    private void Open(Control content, double width = 400)
    {
        _drawerWidth = width;
        _message.IsVisible = false;
        _host.DrawerContent = content;
        ResizeDrawer();
        _host.IsDrawerOpen = true;
        content.Focusable = true;
        content.Focus();
    }

    private void Close() => _host.IsDrawerOpen = false;

    private void Reload(bool keepOpen = false)
    {
        var name = _current.Name;
        _listButton.Label = name.Length > 14 ? name[..13] + "…" : name;
        ToolTip.SetTip(_listButton, $"当前名单：{name}，点击切换或管理名单");
        _search.Text = "";
        if (keepOpen) Table(); else Done();
    }

    private void Done(string message = "")
    {
        Close();
        _message.Text = message;
        _message.IsVisible = message.Length > 0;
        Table();
    }

    private void Lists()
    {
        var choices = new ListBox
        {
            MinHeight = 120, ItemsPanel = new FuncTemplate<Panel?>(() => new StackPanel()),
        };
        var delete = new Button { Content = "删除名单" };
        delete.Click += (_, _) => DeleteList();
        choices.ItemTemplate = new FuncDataTemplate<MemberList>((list, _) =>
            {
                var handle = new RosterDragHandle();
                handle.Moved += Move;
                var label = Text(list.Name);
                label.TextWrapping = TextWrapping.NoWrap;
                label.TextTrimming = TextTrimming.CharacterEllipsis;
                ToolTip.SetTip(label, list.Name);
                return Columns("Auto,6,*", handle, new Panel(), label);
            });
        var actions = new WrapPanel { Margin = new(0, 8, 0, 0) };
        actions.Children.Add(ActionButton("新增名单", () => EditList(null, Refresh)));
        actions.Children.Add(ActionButton("编辑名单", () => EditList(_current, Refresh)));
        actions.Children.Add(delete);
        foreach (var action in actions.Children) action.Margin = new(0, 0, 4, 4);
        var header = Stack(4, Heading("当前名单"), Secondary("点击名单编辑规则和内容，拖动左侧手柄调整顺序，保存后用于独立抽取"), actions);
        var layout = Rows("Auto,8,*", header, new Panel(), choices);
        layout.Margin = new(16);
        var refreshing = false;
        choices.SelectionChanged += (_, _) =>
        {
            if (refreshing || choices.SelectedItem is not MemberList selected || selected == _current) return;
            _current = selected;
            Reload(true);
        };
        choices.KeyDown += (_, e) =>
        {
            if (e.KeyModifiers != KeyModifiers.Alt || e.Key is not (Key.Up or Key.Down)) return;
            var index = choices.SelectedIndex;
            Move(index, index + (e.Key == Key.Up ? -1 : 1));
            e.Handled = true;
        };
        Refresh();
        Open(layout, 320);

        void Refresh()
        {
            refreshing = true;
            choices.ItemsSource = _lists.ToArray();
            choices.SelectedItem = _current;
            delete.IsEnabled = _lists.Count > 1;
            refreshing = false;
        }
        void Move(int from, int to)
        {
            if (from < 0 || from >= _lists.Count || to < 0 || to >= _lists.Count || from == to) return;
            var item = _lists[from];
            _lists.RemoveAt(from);
            _lists.Insert(to, item);
            Refresh();
        }
        async void DeleteList()
        {
            if (_lists.Count < 2) return;
            var dialog = Dialog("删除当前名单", Column(Text($"将删除名单“{_current.Name}”"),
                Text($"成员数：{_current.Rows.Count}"), Secondary("保存后会删除这份名单和它的独立抽取记录，删除后无法恢复")), "删除");
            dialog.DefaultButton = ContentDialogButton.Close;
            if (await dialog.ShowAsync(TopLevel.GetTopLevel(this)) != ContentDialogResult.Primary) return;
            _lists.Remove(_current);
            _current = _lists[0];
            Refresh();
            Reload(true);
        }
    }

    private async void EditList(MemberList? existing, Action? refreshDrawer = null)
    {
        var list = await RosterRuleEditor.ShowAsync(this, _lists, existing, _controller.Settings);
        if (list == null) return;
        if (existing == null) _lists.Add(list);
        _current = list;
        refreshDrawer?.Invoke();
        Reload(refreshDrawer != null);
    }

    private void Save()
    {
        if (!_table.CommitEdit()) return;
        try
        {
            _controller.Store.ReplaceLists(_lists, _current.Id);
            _controller.Configure(_controller.Settings);
            _back();
        }
        catch (Exception ex) { Done(ex.Message); }
    }

    private async void Add()
    {
        var number = new TextBox { MinWidth = 320 };
        var name = new TextBox { MinWidth = 320 };
        var gender = new TextBox { MinWidth = 320 };
        var group = new TextBox { MinWidth = 320 };
        var tags = new RosterTagEditor(_current.Rows);
        var error = Text("该编号已被使用，请更换或清空编号");
        error.Bind(TextBlock.ForegroundProperty, error.GetResourceObservable("SystemFillColorCriticalBrush"));
        var form = Scroll(Column(Field("序号/编号", number), error, Field("名称", name), Field("性别", gender),
            Field("分组", group), Text("标签"), tags));
        form.MaxHeight = 420;
        var dialog = Dialog("添加成员", form, "添加成员");
        void Validate()
        {
            var id = number.Text?.Trim() ?? "";
            error.IsVisible = id.Length > 0 && _current.Rows.Any(m => m.Number.Trim().Equals(id, StringComparison.OrdinalIgnoreCase));
            dialog.IsPrimaryButtonEnabled = !error.IsVisible && (id.Length != 0 || !string.IsNullOrWhiteSpace(name.Text));
        }
        number.TextChanging += (_, _) => Validate();
        name.TextChanging += (_, _) => Validate();
        Validate();
        if (await dialog.ShowAsync(TopLevel.GetTopLevel(this)) != ContentDialogResult.Primary) return;
        var member = new Member
        {
            Number = number.Text?.Trim() ?? "", Name = name.Text?.Trim() ?? "", Gender = gender.Text?.Trim() ?? "",
            Group = group.Text?.Trim() ?? "", Tags = string.Join("、", tags.Tags)
        };
        _current.Rows.Add(member);
        _search.Text = "";
        Done();
        _table.ScrollIntoView(member, null);
    }

    private Control TagCell(Member member)
    {
        var edit = ActionButton("标签", () => EditTags(member));
        var icon = new FluentIcon(FluentIcons.TagAddFilled) { FontSize = 16, Margin = new(0, 0, 6, 0) };
        icon.Bind(ForegroundProperty, icon.GetResourceObservable("AccentTextFillColorPrimaryBrush"));
        var label = Text(member.Tags.Length > 0 ? member.Tags : "添加标签");
        label.TextWrapping = TextWrapping.NoWrap;
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        if (member.Tags.Length == 0) label.Bind(ForegroundProperty, label.GetResourceObservable("AccentTextFillColorPrimaryBrush"));
        edit.Content = Columns("Auto,*", icon, label);
        edit.Padding = new(6, 4);
        edit.Background = Brushes.Transparent;
        edit.BorderThickness = default;
        edit.HorizontalAlignment = HorizontalAlignment.Stretch;
        edit.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        ToolTip.SetTip(edit, member.Tags.Length > 0 ? member.Tags : "添加标签");
        AutomationProperties.SetName(edit, $"编辑标签 {member.Label}");
        return edit;
    }

    private void Tags() => EditTags(null);

    private async void EditTags(Member? single)
    {
        if (_current.Rows.Count == 0) { Done("请先向名单中添加条目"); return; }
        if (await RosterTagDialog.ShowAsync(this, _current.Rows, single)) Done();
    }

    private async void DeleteMember(Member member)
    {
        var dialog = Dialog("删除成员", Text($"确认删除“{member.Label}”吗？"), "删除");
        dialog.DefaultButton = ContentDialogButton.Close;
        if (await dialog.ShowAsync(TopLevel.GetTopLevel(this)) != ContentDialogResult.Primary) return;
        _current.Rows.Remove(member);
        Done();
    }

    private void UpdateDuplicateHint()
    {
        var rows = _current.Rows;
        var duplicates = rows.Where(m => !string.IsNullOrWhiteSpace(m.Name)).GroupBy(m => m.Name.Trim())
            .Count(g => g.Count() > 1);
        _duplicateHint.Text = duplicates == 0 ? "" : $"{duplicates} 组重名，建议填写不同编号";
    }

    private void BuildColumns()
    {
        void Template(string header, double width, Func<Member, Control> build, string? sort = null) =>
            _table.Columns.Add(new DataGridTemplateColumn
            {
                Header = header, IsReadOnly = true, MinWidth = width,
                Width = sort == null ? new(width) : new(1.2, DataGridLengthUnitType.Star),
                CanUserSort = sort != null, SortMemberPath = sort,
                CellTemplate = new FuncDataTemplate<Member>((member, _) => build(member), supportsRecycling: false)
            });
        void Editable(string header, string path, double min, double ratio) =>
            _table.Columns.Add(new DataGridTextColumn
            {
                Header = header, Binding = new Binding(path) { Mode = BindingMode.TwoWay },
                MinWidth = min, Width = new(ratio, DataGridLengthUnitType.Star)
            });
        Template("启用", 64, member =>
        {
            var box = new CheckBox { IsChecked = member.Enabled, MinWidth = 20,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(box, $"启用 {member.Label}");
            box.IsCheckedChanged += (_, _) => member.Enabled = box.IsChecked == true;
            return box;
        });
        // Leave room for the sort indicator in ClassIsland's Avalonia 11 header template.
        Editable("序号/编号", nameof(Member.Number), 98, .8);
        Editable("名称", nameof(Member.Name), 150, 1.5);
        Editable("性别", nameof(Member.Gender), 100, 1);
        Editable("分组", nameof(Member.Group), 100, 1);
        Template("标签", 120, TagCell, nameof(Member.Tags));
        Template("操作", 64, m =>
        {
            var remove = IconButton(FluentIcons.DeleteFilled, $"删除 {m.Label}", () => DeleteMember(m));
            remove.HorizontalAlignment = HorizontalAlignment.Center;
            remove.Bind(ForegroundProperty, remove.GetResourceObservable("SystemFillColorCriticalBrush"));
            return remove;
        });
    }

    private void Table()
    {
        if (!_table.CommitEdit()) return;
        var filter = _search.Text?.Trim() ?? "";
        var matches = _current.Rows.Where(m => filter == "" || new[] { m.Number, m.Name, m.Group, m.Gender, m.Tags }
            .Any(s => s.Contains(filter, StringComparison.OrdinalIgnoreCase))).ToList();
        var view = new DataGridCollectionView(matches);
        if (_table.CollectionView != null)
            foreach (var sort in _table.CollectionView.SortDescriptions) view.SortDescriptions.Add(sort);
        _table.ItemsSource = view;
        _table.SelectedIndex = -1;
        _empty.Text = filter == "" ? "名单为空，请添加成员或导入名单" : "没有匹配的成员";
        _empty.IsVisible = matches.Count == 0;
        UpdateDuplicateHint();
    }

    private void Import()
    {
        Open(new ImportView(_current, plan =>
        {
            if (plan == null) { Close(); return; }
            _current.Rows = plan.Rows;
            _search.Text = "";
            var skipped = plan.Skipped == 0 ? "" : $"，跳过 {plan.Skipped} 人";
            Done($"已导入草稿，新增 {plan.Added} 人，更新 {plan.Updated} 人{skipped}，请点击“保存并使用”");
        }));
    }

    private void Export()
    {
        var copy = _current.Copy();
        if (copy.Rows.Count == 0) { Done("当前名单为空"); return; }
        Open(new ExportView(copy, Close));
    }
}
