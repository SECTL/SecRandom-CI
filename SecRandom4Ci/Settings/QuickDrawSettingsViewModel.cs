using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SecRandom.DrawKit;
using SecRandom.Integration;
using SecRandom4Ci.Navigation;
using SecRandom4Ci.Rosters;

namespace SecRandom4Ci.Settings;

internal sealed partial class QuickDrawSettingsViewModel : ObservableObject
{
    private readonly FlashController _controller;
    private bool _syncing;
    private bool _attached;

    [ObservableProperty] private int _linkedIndex;
    [ObservableProperty] private bool _hideHostFloat;
    [ObservableProperty] private bool _showFloat;
    [ObservableProperty] private decimal? _resultSeconds;
    [ObservableProperty] private IReadOnlyList<string> _rosterNames = Array.Empty<string>();
    [ObservableProperty] private int _selectedRosterIndex = -1;
    [ObservableProperty] private int _drawModeIndex;
    [ObservableProperty] private int _strategyIndex;
    [ObservableProperty] private bool _isIslandChannelChecked;
    [ObservableProperty] private bool _isFloatingChannelChecked;
    [ObservableProperty] private bool _isIslandChannelEnabled;
    [ObservableProperty] private bool _isFloatingChannelEnabled;
    [ObservableProperty] private string _channelSummary = string.Empty;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private bool _isErrorOpen;
    [ObservableProperty] private string _connectionDescription = string.Empty;

    public QuickDrawSettingsViewModel(FlashController controller)
    {
        _controller = controller;
        ErrorMessage = controller.Store.LoadError;
        IsErrorOpen = controller.Store.LoadError != null;
        SyncFromController();
        UpdateConnectionDescription();
    }

    public bool IsLinked => _controller.Settings.Linked;

    public bool IsIndependent => !IsLinked;

    public string LinkedModeDescription => IsLinked ? "使用 SecRandom 的名单和抽取规则" : "使用插件中的名单和抽取规则";

    public string ChannelDescription => IsLinked
        ? "请先在 SecRandom 中配对插件，并在通知设置中勾选它"
        : "可同时选择岛上提醒和浮窗通知";

    public bool IsFairStrategyVisible => _controller.Store.ActiveMode == DrawMode.Fair;

    public bool IsResultSecondsVisible => _controller.Settings.Channels.HasFlag(ResultChannels.Floating);

    public string FloatingPageDescription => OperatingSystem.IsWindows()
        ? "调整显示样式、无焦点模式和贴边收纳"
        : "调整显示样式、长按选人和贴边收纳";

    public void Attach()
    {
        if (_attached) return;
        _attached = true;
        _controller.Changed += OnControllerChanged;
        OnControllerChanged();
    }

    public void Detach()
    {
        if (!_attached) return;
        _attached = false;
        _controller.Changed -= OnControllerChanged;
    }

    private void OnControllerChanged()
    {
        SyncFromController();
        UpdateConnectionDescription();
    }

    private void UpdateConnectionDescription()
    {
        var state = _controller.Status;
        var connected = state.Ready && state.Label == "抽取";
        var status = connected ? "已连接到 SecRandom" : state.Label;
        var parts = new[] { status, connected ? null : state.Hint, _controller.LinkageStatus };
        ConnectionDescription = string.Join("\n", parts.Where(text => !string.IsNullOrWhiteSpace(text)));
    }

    private void SyncFromController()
    {
        _syncing = true;
        try
        {
            var settings = _controller.Settings;
            var store = _controller.Store;
            var lists = store.Lists.ToList();

            LinkedIndex = settings.Linked ? 1 : 0;
            HideHostFloat = settings.HideHostFloat;
            ShowFloat = settings.ShowFloat;
            ResultSeconds = settings.ResultSeconds;

            var names = lists.Select(list => list.Name).ToArray();
            if (!RosterNames.SequenceEqual(names))
            {
                RosterNames = names;
                SelectedRosterIndex = -1;
            }
            SelectedRosterIndex = lists.FindIndex(list => list.Id == store.Active.Id);
            DrawModeIndex = (int)store.ActiveMode;
            StrategyIndex = (int)store.ActiveStrategy;

            IsIslandChannelChecked = settings.Channels.HasFlag(ResultChannels.Island);
            IsFloatingChannelChecked = settings.Channels.HasFlag(ResultChannels.Floating);
            IsIslandChannelEnabled = settings.Channels != ResultChannels.Island;
            IsFloatingChannelEnabled = settings.Channels != ResultChannels.Floating;
            ChannelSummary = settings.Channels switch
            {
                ResultChannels.Island => "ClassIsland 岛上提醒",
                ResultChannels.Floating => "SecRandom 浮窗通知",
                _ => "岛上提醒、浮窗通知"
            };
        }
        finally
        {
            _syncing = false;
        }

        OnPropertyChanged(nameof(IsLinked));
        OnPropertyChanged(nameof(IsIndependent));
        OnPropertyChanged(nameof(LinkedModeDescription));
        OnPropertyChanged(nameof(ChannelDescription));
        OnPropertyChanged(nameof(IsFairStrategyVisible));
        OnPropertyChanged(nameof(IsResultSecondsVisible));
    }

    private bool Change(Func<Preferences, Preferences> update, Action? rollback = null)
    {
        var success = false;
        try
        {
            _controller.Configure(update(_controller.Settings));
            success = true;
            ErrorMessage = _controller.Store.LoadError;
            IsErrorOpen = _controller.Store.LoadError != null;
        }
        catch (Exception ex)
        {
            if (rollback != null)
            {
                try { rollback(); } catch { }
            }
            ErrorMessage = ex.Message;
            IsErrorOpen = true;
        }
        finally
        {
            SyncFromController();
            UpdateConnectionDescription();
        }
        return success;
    }

    private bool ChangeRule(MemberList edited)
    {
        var store = _controller.Store;
        var previousLists = store.Lists.ToList();
        var previousId = store.Active.Id;
        Action rollback = () =>
        {
            try { store.ReplaceLists(previousLists, previousId); } catch { }
        };
        return Change(settings =>
        {
            store.ReplaceLists(store.Lists.Select(list => list.Id == edited.Id ? edited : list), edited.Id);
            return settings;
        }, rollback);
    }

    private void RevertWithoutChange(Action revert)
    {
        _syncing = true;
        try
        {
            revert();
        }
        finally
        {
            _syncing = false;
        }
    }

    [RelayCommand]
    private async Task RefreshStatus()
    {
        await _controller.RefreshAsync();
        SyncFromController();
        UpdateConnectionDescription();
    }

    [RelayCommand]
    private void OpenRoster() => SettingsNavigator.OpenRoster();

    [RelayCommand]
    private void OpenFloating() => SettingsNavigator.OpenFloating();

    partial void OnLinkedIndexChanged(int value)
    {
        if (_syncing) return;
        var linked = value == 1;
        Change(settings => settings with { Linked = linked });
    }

    partial void OnHideHostFloatChanged(bool value)
    {
        if (_syncing) return;
        Change(settings => settings with { HideHostFloat = value });
    }

    partial void OnShowFloatChanged(bool value)
    {
        if (_syncing) return;
        Change(settings => settings with { ShowFloat = value });
    }

    partial void OnResultSecondsChanged(decimal? value)
    {
        if (_syncing || value is not { } seconds) return;
        var result = (int)seconds;
        if (result == _controller.Settings.ResultSeconds) return;
        Change(settings => settings with { ResultSeconds = result });
    }

    partial void OnSelectedRosterIndexChanged(int value)
    {
        if (_syncing) return;
        var store = _controller.Store;
        var lists = store.Lists.ToList();
        if (value < 0 || value >= lists.Count) return;
        var previous = lists.FindIndex(list => list.Id == store.Active.Id);
        var previousId = store.Active.Id;
        Action rollback = () =>
        {
            try { store.ReplaceLists(lists, previousId); } catch { }
        };
        if (!Change(settings =>
        {
            store.ReplaceLists(lists, lists[value].Id);
            return settings;
        }, rollback))
        {
            RevertWithoutChange(() => SelectedRosterIndex = previous);
        }
    }

    partial void OnDrawModeIndexChanged(int value)
    {
        if (_syncing) return;
        var previous = (int)_controller.Store.ActiveMode;
        if (value < 0 || value > 1)
        {
            RevertWithoutChange(() => DrawModeIndex = previous);
            return;
        }
        var edited = _controller.Store.Active with { Mode = (DrawMode)value };
        if (!ChangeRule(edited))
        {
            RevertWithoutChange(() => DrawModeIndex = previous);
        }
    }

    partial void OnStrategyIndexChanged(int value)
    {
        if (_syncing) return;
        var previous = (int)_controller.Store.ActiveStrategy;
        if (value < 0 || value > 1)
        {
            RevertWithoutChange(() => StrategyIndex = previous);
            return;
        }
        var edited = _controller.Store.Active with { Strategy = (FairDrawStrategy)value };
        if (!ChangeRule(edited))
        {
            RevertWithoutChange(() => StrategyIndex = previous);
        }
    }

    partial void OnIsIslandChannelCheckedChanged(bool value)
    {
        if (_syncing) return;
        ApplyChannelSelection();
    }

    partial void OnIsFloatingChannelCheckedChanged(bool value)
    {
        if (_syncing) return;
        ApplyChannelSelection();
    }

    private void ApplyChannelSelection()
    {
        var selected = (IsIslandChannelChecked ? ResultChannels.Island : 0)
            | (IsFloatingChannelChecked ? ResultChannels.Floating : 0);
        if (selected == 0)
        {
            SyncFromController();
            return;
        }
        Change(settings => settings with { Channels = selected });
    }
}
