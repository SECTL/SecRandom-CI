using Avalonia.Controls;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using SecRandom4Ci.Floating;
using SecRandom4Ci.Navigation;
using SecRandom4Ci.Rosters;

namespace SecRandom4Ci.Settings;

[SettingsPageInfo(SettingsNavigator.FloatingPageId, "悬浮窗管理", hideDefault: true)]
internal sealed partial class FloatingSettingsPage : SettingsPageBase
{
    private readonly FlashController _controller;
    private readonly FloatingSettingsViewModel _viewModel;

    public FloatingSettingsPage(FlashController controller)
    {
        InitializeComponent();
        _controller = controller;
        _viewModel = new FloatingSettingsViewModel(controller);
        DataContext = _viewModel;
        AttachedToVisualTree += (_, _) =>
        {
            _controller.Changed += OnControllerChanged;
            _viewModel.Attach();
            ApplyPreview();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            _controller.Changed -= OnControllerChanged;
            _viewModel.Detach();
        };
    }

    private void OnControllerChanged() => ApplyPreview();

    private void ApplyPreview()
    {
        var settings = _controller.Settings;
        PreviewFace.Apply(settings);
        HandleFace.Apply(settings, true);
        HandleFace.IsVisible = settings.CanCollapse;
    }

    private void OnHandleTextChanging(object? sender, TextChangingEventArgs e)
    {
        if (sender is not TextBox textBox) return;
        var text = _viewModel.ApplyHandleText(textBox.Text);
        if (textBox.Text != text)
        {
            textBox.SetCurrentValue(TextBox.TextProperty, text);
            textBox.CaretIndex = text.Length;
        }
    }

    private void OnControlSizeCardSizeChanged(object? sender, SizeChangedEventArgs e) =>
        _viewModel.UpdateSizeCardWidth(e.NewSize.Width);

    private void OnHoldDurationCardSizeChanged(object? sender, SizeChangedEventArgs e) =>
        _viewModel.UpdateHoldCardWidth(e.NewSize.Width);

    private void OnHandleSizeCardSizeChanged(object? sender, SizeChangedEventArgs e) =>
        _viewModel.UpdateHandleSizeCardWidth(e.NewSize.Width);
}
