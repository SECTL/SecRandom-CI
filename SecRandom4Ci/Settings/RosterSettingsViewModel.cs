using System.Collections.ObjectModel;
using Avalonia.Collections;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SecRandom4Ci.Navigation;
using SecRandom4Ci.Rosters;

namespace SecRandom4Ci.Settings;

internal sealed partial class RosterSettingsViewModel : ObservableObject
{
    private readonly FlashController _controller;
    private readonly List<MemberList> _lists;
    private MemberList _current;
    private bool _refreshing;
    private double _hostWidth;
    private double _drawerRequestedWidth = 400;
    private double _drawerMargin;
    private DataGridCollectionView? _tableView;
    private RosterListEntryViewModel? _selectedEntry;
    private string _searchText = "";
    private string _message = "";
    private bool _messageVisible;
    private string _emptyText = "";
    private bool _emptyVisible;
    private string _duplicateHint = "";
    private string _listButtonLabel = "";
    private string _listButtonToolTip = "";
    private bool _canDeleteList = true;

    public RosterSettingsViewModel(FlashController controller)
    {
        _controller = controller;
        _lists = controller.Store.Lists.Select(l => l.Copy()).ToList();
        _current = _lists.Single(l => l.Id == controller.Store.Active.Id);
        UpdateListButton();
        RefreshListEntries();
        RefreshTable();
    }

    public Control? Owner { get; set; }

    /// <summary>Opens a drawer through the settings page (the page delegates to the host's drawer API).</summary>
    public Action<Control>? RequestOpenDrawer { get; set; }

    public Action? RequestCloseDrawer { get; set; }

    public Func<bool>? CommitEdit { get; set; }

    public Action<Member>? ScrollIntoView { get; set; }

    public ObservableCollection<RosterListEntryViewModel> ListEntries { get; } = new();

    public DataGridCollectionView? TableView
    {
        get => _tableView;
        private set => SetProperty(ref _tableView, value);
    }

    public RosterListEntryViewModel? SelectedEntry
    {
        get => _selectedEntry;
        set
        {
            if (!SetProperty(ref _selectedEntry, value) || _refreshing || value == null) return;
            if (ReferenceEquals(value.List, _current)) return;
            _current = value.List;
            Reload(true);
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value ?? "")) RefreshTable();
        }
    }

    public string Message
    {
        get => _message;
        private set => SetProperty(ref _message, value);
    }

    public bool MessageVisible
    {
        get => _messageVisible;
        private set => SetProperty(ref _messageVisible, value);
    }

    public string EmptyText
    {
        get => _emptyText;
        private set => SetProperty(ref _emptyText, value);
    }

    public bool EmptyVisible
    {
        get => _emptyVisible;
        private set => SetProperty(ref _emptyVisible, value);
    }

    public string DuplicateHint
    {
        get => _duplicateHint;
        private set => SetProperty(ref _duplicateHint, value);
    }

    public string ListButtonLabel
    {
        get => _listButtonLabel;
        private set => SetProperty(ref _listButtonLabel, value);
    }

    public string ListButtonToolTip
    {
        get => _listButtonToolTip;
        private set => SetProperty(ref _listButtonToolTip, value);
    }

    public bool CanDeleteList
    {
        get => _canDeleteList;
        private set => SetProperty(ref _canDeleteList, value);
    }

    private bool TryCommit() => CommitEdit?.Invoke() ?? true;

    private void UpdateListButton()
    {
        var name = _current.Name;
        ListButtonLabel = name.Length > 14 ? name[..13] + "…" : name;
        ListButtonToolTip = $"当前名单：{name}，点击切换或管理名单";
    }

    public void UpdateHostWidth(double width)
    {
        _hostWidth = width;
    }

    /// <summary>Computes the requested drawer width clamped to the available page width.</summary>
    public double ResolveDrawerWidth()
    {
        if (_drawerRequestedWidth <= 0) return 0;
        return _hostWidth <= 0
            ? _drawerRequestedWidth
            : Math.Max(0, Math.Min(_hostWidth - _drawerMargin, _drawerRequestedWidth));
    }

    private void OpenListDrawer()
    {
        RefreshListEntries();
        MessageVisible = false;
        _drawerRequestedWidth = 320;
        _drawerMargin = 32;
        RequestOpenDrawer?.Invoke(new RosterListsDrawer { DataContext = this });
    }

    private void OpenCustom(Control content, double width, double margin)
    {
        MessageVisible = false;
        _drawerRequestedWidth = width;
        _drawerMargin = margin;
        RequestOpenDrawer?.Invoke(content);
    }

    private void Close()
    {
        RequestCloseDrawer?.Invoke();
    }

    private void Reload(bool keepOpen = false)
    {
        UpdateListButton();
        SearchText = "";
        if (keepOpen) RefreshTable();
        else Done();
    }

    private void Done(string message = "")
    {
        Close();
        Message = message;
        MessageVisible = message.Length > 0;
        RefreshTable();
    }

    private void RefreshListEntries()
    {
        _refreshing = true;
        try
        {
            ListEntries.Clear();
            foreach (var list in _lists)
                ListEntries.Add(new RosterListEntryViewModel(list, MoveListRequestCommand));
            SelectedEntry = ListEntries.FirstOrDefault(e => ReferenceEquals(e.List, _current));
            CanDeleteList = _lists.Count > 1;
        }
        finally
        {
            _refreshing = false;
        }
    }

    public void RefreshTable()
    {
        if (!TryCommit()) return;
        var filter = (_searchText ?? "").Trim();
        var matches = _current.Rows.Where(m => filter.Length == 0 ||
            new[] { m.Number, m.Name, m.Group, m.Gender, m.Tags }
                .Any(s => s.Contains(filter, StringComparison.OrdinalIgnoreCase))).ToList();
        var view = new DataGridCollectionView(matches);
        if (_tableView != null)
            foreach (var sort in _tableView.SortDescriptions) view.SortDescriptions.Add(sort);
        TableView = view;
        EmptyText = filter.Length == 0 ? "名单为空，请添加成员或导入名单" : "没有匹配的成员";
        EmptyVisible = matches.Count == 0;
        UpdateDuplicateHint();
    }

    public void UpdateDuplicateHint()
    {
        var duplicates = _current.Rows
            .Where(m => !string.IsNullOrWhiteSpace(m.Name))
            .GroupBy(m => m.Name.Trim())
            .Count(g => g.Count() > 1);
        DuplicateHint = duplicates == 0 ? "" : $"{duplicates} 组重名，建议填写不同编号";
    }

    [RelayCommand]
    private void OpenLists()
    {
        if (!TryCommit()) return;
        OpenListDrawer();
    }

    [RelayCommand]
    private void Refresh()
    {
        if (!TryCommit()) return;
        Reload();
    }

    [RelayCommand]
    private async Task EditCurrentListAsync()
    {
        if (!TryCommit()) return;
        await EditListAsync(_current, false);
    }

    [RelayCommand]
    private async Task AddMemberAsync()
    {
        if (!TryCommit()) return;
        if (Owner == null) return;
        var member = await RosterMemberEditor.ShowAsync(Owner, _current.Rows);
        if (member == null) return;
        _current.Rows.Add(member);
        SearchText = "";
        Done();
        ScrollIntoView?.Invoke(member);
    }

    [RelayCommand]
    private async Task BatchTagsAsync()
    {
        if (!TryCommit()) return;
        await EditTagsAsync(null);
    }

    [RelayCommand]
    private async Task EditTagsAsync(Member? single)
    {
        if (_current.Rows.Count == 0)
        {
            Done("请先向名单中添加条目");
            return;
        }
        if (Owner == null) return;
        if (await RosterTagDialog.ShowAsync(Owner, _current.Rows, single)) Done();
    }

    [RelayCommand]
    private void Import()
    {
        if (!TryCommit()) return;
        OpenCustom(new ImportView(_current, plan =>
        {
            if (plan == null)
            {
                Close();
                return;
            }
            _current.Rows = plan.Rows;
            SearchText = "";
            var skipped = plan.Skipped == 0 ? "" : $"，跳过 {plan.Skipped} 人";
            Done($"已导入草稿，新增 {plan.Added} 人，更新 {plan.Updated} 人{skipped}，请点击“保存并使用”");
        }), 400, 0);
    }

    [RelayCommand]
    private void Export()
    {
        if (!TryCommit()) return;
        var copy = _current.Copy();
        if (copy.Rows.Count == 0)
        {
            Done("当前名单为空");
            return;
        }
        OpenCustom(new ExportView(copy, Close), 400, 0);
    }

    [RelayCommand]
    private void Save()
    {
        if (!TryCommit()) return;
        try
        {
            _controller.Store.ReplaceLists(_lists, _current.Id);
            _controller.Configure(_controller.Settings);
            SettingsNavigator.OpenMain();
        }
        catch (Exception ex)
        {
            Done(ex.Message);
        }
    }

    [RelayCommand]
    private void Cancel() => SettingsNavigator.OpenMain();

    [RelayCommand]
    private async Task AddListAsync() => await EditListAsync(null, true);

    [RelayCommand]
    private async Task EditCurrentListFromDrawerAsync() => await EditListAsync(_current, true);

    [RelayCommand]
    private async Task DeleteListAsync()
    {
        if (_lists.Count < 2) return;
        if (Owner == null) return;
        if (!await RosterDialogs.DeleteListAsync(Owner, _current)) return;
        _lists.Remove(_current);
        _current = _lists[0];
        RefreshListEntries();
        Reload(true);
    }

    [RelayCommand]
    private void MoveListRequest(RosterMoveRequest? request)
    {
        if (request == null) return;
        MoveList(request.From, request.To);
    }

    public void MoveList(int from, int to)
    {
        if (from < 0 || from >= _lists.Count || to < 0 || to >= _lists.Count || from == to) return;
        var item = _lists[from];
        _lists.RemoveAt(from);
        _lists.Insert(to, item);
        RefreshListEntries();
    }

    public void MoveSelected(int delta)
    {
        var index = _lists.FindIndex(l => ReferenceEquals(l, _current));
        MoveList(index, index + delta);
    }

    private async Task EditListAsync(MemberList? existing, bool fromDrawer)
    {
        if (Owner == null) return;
        var list = await RosterRuleEditor.ShowAsync(Owner, _lists, existing, _controller.Settings);
        if (list == null) return;
        if (existing == null) _lists.Add(list);
        _current = list;
        if (fromDrawer) RefreshListEntries();
        Reload(fromDrawer);
    }
}
