using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SecRandom4Ci.Rosters;

namespace SecRandom4Ci.Settings;

internal sealed partial class RosterTagEditor : UserControl
{
    public RosterTagEditor()
    {
        InitializeComponent();
        InputBox.AddHandler(KeyDownEvent, OnInputKeyDown, RoutingStrategies.Tunnel);
    }

    public RosterTagEditor(IEnumerable<Member> members, string current = "") : this()
    {
        DataContext = new RosterTagEditorViewModel(members, current);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is RosterTagEditorViewModel vm)
        {
            vm.Accepted -= OnAccepted;
            vm.Accepted += OnAccepted;
        }
    }

    private void OnAccepted()
    {
        SelectionScroll.ScrollToEnd();
        InputBox.Focus();
    }

    private void OnInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || DataContext is not RosterTagEditorViewModel vm) return;
        vm.AddCommand.Execute(null);
        e.Handled = true;
    }
}
