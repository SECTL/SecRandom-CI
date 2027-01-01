using System.Text.Json.Serialization;
using SecRandom.DrawKit;
using SecRandom.Integration;

namespace SecRandom4Ci.Rosters;

internal sealed record Preferences
{
    private readonly ResultChannels _channels = ResultChannels.Island;
    private readonly int _resultSeconds = 3;
    public ResultChannels Channels
    {
        get => _channels;
        init => _channels = Enum.IsDefined(value) ? value : ResultChannels.Island;
    }
    public int ResultSeconds { get => _resultSeconds; init => _resultSeconds = Math.Clamp(value, 0, 60); }
    public bool Linked { get; init; } = true;
    public bool HideHostFloat { get; init; }
    public bool ShowFloat { get; init; } = true;
    public bool DoNotStealFocus { get; init; } = true;
    public bool Topmost { get; init; } = true;
    public bool LongPress { get; init; } = true;
    public bool Draggable { get; init; } = true;
    public int CollapseSeconds { get; init; } = 3;
    public bool Dock { get; init; } = true;
    public bool Collapse { get; init; } = true;
    [JsonIgnore] public bool CanCollapse => Dock && Collapse && CollapseSeconds > 0;
    public string DockText { get; init; } = "";
    public int DockSize { get; init; } = 32;
    public int DockStyle { get; init; } = 1;
    public int Size { get; init; } = 56;
    public int Opacity { get; init; } = 80;
    public int Style { get; init; }
    public int HoldMilliseconds { get; init; } = 800;
    public int? X { get; init; }
    public int? Y { get; init; }
    public DrawMode Mode { get; init; }
    public FairDrawStrategy Strategy { get; init; }
}
