using CommunityToolkit.Mvvm.ComponentModel;
using SecRandom4Ci.Rosters;

namespace SecRandom4Ci.Settings;

internal sealed class RosterMemberEditorViewModel : ObservableObject
{
    private readonly List<Member> _rows;
    private string _number = "";
    private string _name = "";
    private string _gender = "";
    private string _group = "";
    private bool _duplicateErrorVisible;
    private bool _isPrimaryEnabled;

    public RosterMemberEditorViewModel(IEnumerable<Member> rows)
    {
        _rows = rows.ToList();
        TagEditor = new RosterTagEditorViewModel(_rows);
        Validate();
    }

    public RosterTagEditorViewModel TagEditor { get; }

    public string Number
    {
        get => _number;
        set
        {
            if (SetProperty(ref _number, value ?? "")) Validate();
        }
    }

    public string Name
    {
        get => _name;
        set
        {
            if (SetProperty(ref _name, value ?? "")) Validate();
        }
    }

    public string Gender
    {
        get => _gender;
        set => SetProperty(ref _gender, value ?? "");
    }

    public string Group
    {
        get => _group;
        set => SetProperty(ref _group, value ?? "");
    }

    public bool DuplicateErrorVisible
    {
        get => _duplicateErrorVisible;
        private set => SetProperty(ref _duplicateErrorVisible, value);
    }

    public bool IsPrimaryEnabled
    {
        get => _isPrimaryEnabled;
        private set => SetProperty(ref _isPrimaryEnabled, value);
    }

    private void Validate()
    {
        var id = Number.Trim();
        DuplicateErrorVisible = id.Length > 0 &&
            _rows.Any(m => m.Number.Trim().Equals(id, StringComparison.OrdinalIgnoreCase));
        IsPrimaryEnabled = !DuplicateErrorVisible && (id.Length != 0 || !string.IsNullOrWhiteSpace(Name));
    }

    public Member Build() => new()
    {
        Number = Number.Trim(),
        Name = Name.Trim(),
        Gender = Gender.Trim(),
        Group = Group.Trim(),
        Tags = string.Join("、", TagEditor.Tags)
    };
}
