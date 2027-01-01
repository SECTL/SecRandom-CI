using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SecRandom4Ci.Floating;
using SecRandom4Ci.Rosters;

namespace SecRandom4Ci.Settings;

internal sealed partial class FloatingSettingsViewModel : ObservableObject
{
    private readonly FlashController _controller;
    private bool _syncing;
    private bool _attached;

    [ObservableProperty] private bool _doNotStealFocus;
    [ObservableProperty] private double _holdMilliseconds;
    [ObservableProperty] private double _dockSize;
    [ObservableProperty] private bool _dock;
    [ObservableProperty] private bool _longPress;
    [ObservableProperty] private int _dockStyleIndex;
    [ObservableProperty] private decimal? _collapseSeconds;
    [ObservableProperty] private decimal? _opacity;
    [ObservableProperty] private int _topmostIndex;
    [ObservableProperty] private int _styleIndex;
    [ObservableProperty] private double _size;
    [ObservableProperty] private bool _draggable;
    [ObservableProperty] private string? _errorMessage;
    [ObservableProperty] private bool _isErrorOpen;
    [ObservableProperty] private string _holdMillisecondsText = "800ms";
    [ObservableProperty] private string _dockSizeText = "32px";
    [ObservableProperty] private string _sizeText = "56px";
    [ObservableProperty] private double _holdSliderWidth = 100;
    [ObservableProperty] private double _dockSliderWidth = 100;
    [ObservableProperty] private double _sizeSliderWidth = 100;
    [ObservableProperty] private double _handleTextLimit = 4;
    [ObservableProperty] private double _handleTextLength;

    public FloatingSettingsViewModel(FlashController controller)
    {
        _controller = controller;
        ErrorMessage = controller.Store.LoadError;
        IsErrorOpen = controller.Store.LoadError != null;
        SyncFromController();
    }

    public bool IsWindows => OperatingSystem.IsWindows();

    public bool IsDurationVisible => _controller.Settings.LongPress;

    public bool IsDelayEnabled => _controller.Settings.Dock;

    public bool IsCollapseEnabled => _controller.Settings.CanCollapse;

    public bool IsHandleTextVisible => _controller.Settings.DockStyle == 1;

    public string DockText => _controller.Settings.DockText;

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

    private void OnControllerChanged() => SyncFromController();

    private void SyncFromController()
    {
        _syncing = true;
        try
        {
            var settings = _controller.Settings;
            DoNotStealFocus = settings.DoNotStealFocus;
            var holdMilliseconds = Math.Clamp(settings.HoldMilliseconds, 200, 1500);
            HoldMilliseconds = holdMilliseconds;
            HoldMillisecondsText = $"{holdMilliseconds:0}ms";
            var dockSize = Math.Clamp(settings.DockSize, 28, 96);
            DockSize = dockSize;
            DockSizeText = $"{dockSize:0}px";
            Dock = settings.Dock;
            LongPress = settings.LongPress;
            DockStyleIndex = settings.DockStyle;
            CollapseSeconds = Math.Clamp(settings.Collapse ? settings.CollapseSeconds : 0, 0, 60);
            Opacity = Math.Clamp(settings.Opacity, 20, 100);
            TopmostIndex = settings.Topmost ? 1 : 0;
            StyleIndex = settings.Style;
            var size = Math.Clamp(settings.Size, 32, 160);
            Size = size;
            SizeText = $"{size:0}px";
            Draggable = settings.Draggable;
            HandleTextLimit = FlashFace.HandleTextLimit;
            HandleTextLength = FlashFace.NormalizeHandleText(settings.DockText, (int)HandleTextLimit).EnumerateRunes().Count();
        }
        finally
        {
            _syncing = false;
        }

        OnPropertyChanged(nameof(IsDurationVisible));
        OnPropertyChanged(nameof(IsDelayEnabled));
        OnPropertyChanged(nameof(IsCollapseEnabled));
        OnPropertyChanged(nameof(IsHandleTextVisible));
        OnPropertyChanged(nameof(DockText));
    }

    private bool Change(Func<Preferences, Preferences> update)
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
            ErrorMessage = ex.Message;
            IsErrorOpen = true;
        }
        finally
        {
            SyncFromController();
        }
        return success;
    }

    public string ApplyHandleText(string? text)
    {
        var normalized = FlashFace.NormalizeHandleText(text, (int)HandleTextLimit);
        HandleTextLength = normalized.EnumerateRunes().Count();
        if (!_syncing && _controller.Settings.DockText != normalized)
        {
            Change(settings => settings with { DockText = normalized });
        }
        return normalized;
    }

    public void UpdateSizeCardWidth(double cardWidth) => SizeSliderWidth = ComputeSliderWidth(cardWidth);

    public void UpdateHoldCardWidth(double cardWidth) => HoldSliderWidth = ComputeSliderWidth(cardWidth);

    public void UpdateHandleSizeCardWidth(double cardWidth) => DockSliderWidth = ComputeSliderWidth(cardWidth);

    private static double ComputeSliderWidth(double cardWidth) =>
        Math.Clamp(cardWidth - (cardWidth < 480 ? 160 : 410), 100, 260);

    [RelayCommand]
    private void ResetPosition() => Change(settings => settings with { X = null, Y = null });

    partial void OnDoNotStealFocusChanged(bool value)
    {
        if (_syncing) return;
        Change(settings => settings with { DoNotStealFocus = value });
    }

    partial void OnHoldMillisecondsChanged(double value)
    {
        if (_syncing) return;
        var next = (int)Math.Round(value);
        HoldMillisecondsText = $"{next}ms";
        if (next == _controller.Settings.HoldMilliseconds) return;
        Change(settings => settings with { HoldMilliseconds = next });
    }

    partial void OnDockSizeChanged(double value)
    {
        if (_syncing) return;
        var next = (int)Math.Round(value);
        DockSizeText = $"{next}px";
        if (next == _controller.Settings.DockSize) return;
        Change(settings => settings with { DockSize = next });
    }

    partial void OnDockChanged(bool value)
    {
        if (_syncing) return;
        Change(settings => settings with { Dock = value });
    }

    partial void OnLongPressChanged(bool value)
    {
        if (_syncing) return;
        Change(settings => settings with { LongPress = value });
    }

    partial void OnDockStyleIndexChanged(int value)
    {
        if (_syncing) return;
        if (value < 0 || value > 2) return;
        Change(settings => settings with { DockStyle = value });
    }

    partial void OnCollapseSecondsChanged(decimal? value)
    {
        if (_syncing || value is not { } seconds) return;
        var next = (int)seconds;
        var current = _controller.Settings.Collapse ? _controller.Settings.CollapseSeconds : 0;
        if (next == current) return;
        Change(settings => settings with { CollapseSeconds = next, Collapse = next > 0 });
    }

    partial void OnOpacityChanged(decimal? value)
    {
        if (_syncing || value is not { } opacity) return;
        var next = (int)opacity;
        if (next == _controller.Settings.Opacity) return;
        Change(settings => settings with { Opacity = next });
    }

    partial void OnTopmostIndexChanged(int value)
    {
        if (_syncing) return;
        if (value < 0 || value > 1) return;
        Change(settings => settings with { Topmost = value == 1 });
    }

    partial void OnStyleIndexChanged(int value)
    {
        if (_syncing) return;
        if (value < 0 || value > 2) return;
        Change(settings => settings with { Style = value });
    }

    partial void OnSizeChanged(double value)
    {
        if (_syncing) return;
        var next = (int)Math.Round(value);
        SizeText = $"{next}px";
        if (next == _controller.Settings.Size) return;
        Change(settings => settings with { Size = next });
    }

    partial void OnDraggableChanged(bool value)
    {
        if (_syncing) return;
        Change(settings => settings with { Draggable = value });
    }
}
