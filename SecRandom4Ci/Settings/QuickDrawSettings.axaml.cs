using Avalonia.Controls;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Icons;
using SecRandom4Ci.Rosters;

namespace SecRandom4Ci.Settings;

[SettingsPageInfo("SecRandom.CI.quick", "SecRandom 抽取", FluentIcons.PeopleRegular, FluentIcons.PeopleFilled)]
internal sealed partial class QuickDrawSettings : SettingsPageBase
{
    private readonly QuickDrawSettingsViewModel _viewModel;

    public QuickDrawSettings(FlashController controller)
    {
        InitializeComponent();
        _viewModel = new QuickDrawSettingsViewModel(controller);
        DataContext = _viewModel;
        AttachedToVisualTree += (_, _) => _viewModel.Attach();
        DetachedFromVisualTree += (_, _) => _viewModel.Detach();
    }

    private void OnChannelsFlyoutOpening(object? sender, EventArgs e)
    {
        if (sender is Flyout { Content: Control content })
        {
            content.DataContext = _viewModel;
        }
    }
}
