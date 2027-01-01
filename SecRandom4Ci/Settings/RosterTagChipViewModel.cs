using CommunityToolkit.Mvvm.Input;

namespace SecRandom4Ci.Settings;

internal sealed class RosterTagChipViewModel
{
    public RosterTagChipViewModel(string tag, bool selected, Action click)
    {
        Tag = tag;
        AccessibleName = selected ? $"移除标签 {tag}" : tag;
        ClickCommand = new RelayCommand(click);
    }

    public string Tag { get; }

    public string AccessibleName { get; }

    public IRelayCommand ClickCommand { get; }
}
