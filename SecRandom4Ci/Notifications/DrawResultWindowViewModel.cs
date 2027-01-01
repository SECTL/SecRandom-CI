using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SecRandom4Ci.Notifications;

internal sealed class DrawResultWindowViewModel : ObservableObject
{
    public ObservableCollection<DrawResultCardViewModel> Cards { get; } = [];
    public string HintText => "连续点击 3 次关闭窗口";

    public void Present(IReadOnlyList<string> names)
    {
        Cards.Clear();
        var size = names.Count switch { 1 => 62, 2 => 59, 3 => 56, 4 => 53, _ => 50 };
        foreach (var name in names)
            Cards.Add(new DrawResultCardViewModel(name, size));
    }
}
