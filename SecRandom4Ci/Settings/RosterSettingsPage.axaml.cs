using Avalonia.Controls;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using SecRandom4Ci.Navigation;

namespace SecRandom4Ci.Settings;

[SettingsPageInfo(SettingsNavigator.RosterPageId, "名单管理", hideDefault: true)]
internal sealed partial class RosterSettingsPage : SettingsPageBase
{
    private readonly RosterSettingsViewModel _viewModel;

    public RosterSettingsPage(FlashController controller)
    {
        InitializeComponent();
        _viewModel = new RosterSettingsViewModel(controller)
        {
            Owner = this,
            CommitEdit = () => Table.CommitEdit(),
            ScrollIntoView = member => Table.ScrollIntoView(member, null),
            RequestOpenDrawer = OpenHostDrawer,
            RequestCloseDrawer = () => CloseDrawer()
        };
        DataContext = _viewModel;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        Table.CellEditEnded += (_, _) => _viewModel.UpdateDuplicateHint();
        SizeChanged += OnSizeChanged;
        _viewModel.UpdateHostWidth(Bounds.Width);
    }

    /// <summary>Uses the settings page drawer API so the host window owns the drawer and its scrim.</summary>
    private void OpenHostDrawer(Control content)
    {
        content.Width = _viewModel.ResolveDrawerWidth();
        OpenDrawer(content, useGlobalDataContext: true);
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RosterSettingsViewModel.TableView)) Table.SelectedIndex = -1;
    }

    private void OnSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        _viewModel.UpdateHostWidth(e.NewSize.Width);
    }
}
