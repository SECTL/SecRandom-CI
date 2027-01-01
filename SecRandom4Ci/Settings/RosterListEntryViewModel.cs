using System.Windows.Input;
using SecRandom4Ci.Rosters;

namespace SecRandom4Ci.Settings;

internal sealed class RosterListEntryViewModel
{
    public RosterListEntryViewModel(MemberList list, ICommand moveCommand)
    {
        List = list;
        MoveCommand = moveCommand;
    }

    public MemberList List { get; }

    public string Name => List.Name;

    public ICommand MoveCommand { get; }
}
