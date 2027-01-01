using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SecRandom4Ci.Rosters;

namespace SecRandom4Ci.Settings;

internal sealed partial class RosterTagDialogViewModel : ObservableObject
{
    private static readonly StringComparer Comparer = StringComparer.OrdinalIgnoreCase;
    private static readonly string[] Modes = ["添加标签", "移除标签", "替换全部标签", "清空标签"];
    private readonly List<Member> _members;
    private readonly Member? _single;
    private readonly HashSet<string> _selected = [];
    private readonly Dictionary<string, string[]> _original;
    private List<Member> _matches;
    private int _modeIndex;
    private string _searchText = "";
    private string _countText = "";
    private bool _emptyVisible;
    private bool _selectAllEnabled;
    private bool _clearEnabled;
    private bool _editorVisible;
    private bool _canSave;

    public RosterTagDialogViewModel(List<Member> members, Member? single)
    {
        _members = members;
        _single = single;
        _original = members.ToDictionary(m => m.RecordId, m => Member.SplitTags(m.Tags));
        TagEditor = new RosterTagEditorViewModel(members, single?.Tags ?? "");
        TagEditor.Changed += Update;
        _matches = members;
        SingleTitle = single == null ? "" : Label(single);
        _editorVisible = true;
        Filter();
    }

    public RosterTagEditorViewModel TagEditor { get; }

    public ObservableCollection<RosterTagRowViewModel> Entries { get; } = [];

    public bool IsSingle => _single != null;

    public bool IsBatch => _single == null;

    public string SingleTitle { get; }

    public IReadOnlyList<string> ModeOptions => Modes;

    public string[] Tags => TagEditor.Tags;

    public int ModeIndex
    {
        get => _modeIndex;
        set
        {
            if (!SetProperty(ref _modeIndex, value)) return;
            EditorVisible = _single != null || value != 3;
            Update();
        }
    }

    public bool EditorVisible
    {
        get => _editorVisible;
        private set => SetProperty(ref _editorVisible, value);
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value ?? "")) Filter();
        }
    }

    public string CountText
    {
        get => _countText;
        private set => SetProperty(ref _countText, value);
    }

    public bool EmptyVisible
    {
        get => _emptyVisible;
        private set => SetProperty(ref _emptyVisible, value);
    }

    public bool SelectAllEnabled
    {
        get => _selectAllEnabled;
        private set => SetProperty(ref _selectAllEnabled, value);
    }

    public bool ClearEnabled
    {
        get => _clearEnabled;
        private set => SetProperty(ref _clearEnabled, value);
    }

    public bool CanSave
    {
        get => _canSave;
        private set => SetProperty(ref _canSave, value);
    }

    public event Action? Filtered;

    public void Apply()
    {
        if (_single != null)
        {
            _single.Tags = string.Join("、", TagEditor.Tags);
            return;
        }

        foreach (var (member, tags) in Changes()) member.Tags = tags;
    }

    [RelayCommand]
    private void SelectAllMatches()
    {
        foreach (var member in _matches) _selected.Add(member.RecordId);
        Filter();
    }

    [RelayCommand]
    private void ClearSelection()
    {
        _selected.Clear();
        Filter();
    }

    private void Filter()
    {
        var query = _searchText.Trim();
        _matches = _members.Where(m => Label(m).Contains(query, StringComparison.OrdinalIgnoreCase) ||
            m.Tags.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
        Entries.Clear();
        foreach (var member in _matches)
        {
            var caption = Label(member);
            Entries.Add(new RosterTagRowViewModel(member, caption, _selected.Contains(member.RecordId),
                (id, value) =>
                {
                    if (value) _selected.Add(id); else _selected.Remove(id);
                    Update();
                }));
        }

        SelectAllEnabled = _matches.Count > 0;
        EmptyVisible = _matches.Count == 0;
        Update();
        Filtered?.Invoke();
    }

    private IEnumerable<(Member, string)> Changes()
    {
        var tags = TagEditor.Tags;
        if (_modeIndex != 3 && tags.Length == 0) yield break;
        foreach (var member in _members.Where(m => _selected.Contains(m.RecordId)))
        {
            var before = _original[member.RecordId];
            IEnumerable<string> after = _modeIndex switch
            {
                0 => before.Union(tags, Comparer),
                1 => before.Except(tags, Comparer),
                2 => tags,
                _ => []
            };
            if (!after.SequenceEqual(before)) yield return (member, string.Join("、", after));
        }
    }

    private void Update()
    {
        if (_single != null)
        {
            CanSave = true;
            return;
        }

        var changed = Changes().Count();
        CountText = $"匹配 {_matches.Count} 项，已选 {_selected.Count} 项，将修改 {changed} 项";
        ClearEnabled = _selected.Count > 0;
        CanSave = changed > 0;
    }

    private static string Label(Member member) => string.Join("　",
        new[] { member.Number, member.Name, member.Group }.Where(s => !string.IsNullOrWhiteSpace(s)));
}
