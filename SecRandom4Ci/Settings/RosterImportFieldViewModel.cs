using CommunityToolkit.Mvvm.ComponentModel;

namespace SecRandom4Ci.Settings;

internal sealed class RosterImportFieldViewModel : ObservableObject
{
    private readonly Action<int> _changed;
    private int _selectedIndex;

    public RosterImportFieldViewModel(string label, string[] options, int selectedIndex, Action<int> changed)
    {
        Label = label;
        Options = options;
        _selectedIndex = selectedIndex;
        _changed = changed;
    }

    public string Label { get; }
    public string[] Options { get; }
    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            if (!SetProperty(ref _selectedIndex, value)) return;
            _changed(value);
        }
    }
}
