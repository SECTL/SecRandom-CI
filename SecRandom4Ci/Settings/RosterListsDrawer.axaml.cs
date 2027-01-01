using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace SecRandom4Ci.Settings;

internal sealed partial class RosterListsDrawer : UserControl
{
    public RosterListsDrawer()
    {
        InitializeComponent();
        Loaded += (_, _) => Dispatcher.UIThread.Post(() => DrawerListBox.Focus());
    }

    private void OnDrawerListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.Alt || e.Key is not (Key.Up or Key.Down)) return;
        if (DataContext is not RosterSettingsViewModel viewModel) return;
        viewModel.MoveSelected(e.Key == Key.Up ? -1 : 1);
        e.Handled = true;
    }
}
