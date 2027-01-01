using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SecRandom4Ci.Rosters;

namespace SecRandom4Ci.Settings;

internal sealed partial class RosterTagEditorViewModel : ObservableObject
{
    private static readonly StringComparer Comparer = StringComparer.OrdinalIgnoreCase;
    private readonly string[] _available;
    private readonly List<string> _tags;
    private string[] _completed = [];
    private string _inputText = "";
    private bool _canAdd;
    private bool _hasSelection;
    private bool _hasSuggestions;

    public RosterTagEditorViewModel(IEnumerable<Member> members, string current = "")
    {
        _available = members.SelectMany(m => Member.SplitTags(m.Tags)).GroupBy(tag => tag, Comparer)
            .OrderByDescending(g => g.Count()).Select(g => g.Key).ToArray();
        _tags = Member.SplitTags(current).ToList();
        Refresh();
    }

    public event Action? Changed;

    public event Action? Accepted;

    public ObservableCollection<RosterTagChipViewModel> SelectedChips { get; } = [];

    public ObservableCollection<RosterTagChipViewModel> SuggestionChips { get; } = [];

    public string InputText
    {
        get => _inputText;
        set
        {
            if (SetProperty(ref _inputText, value)) Suggest();
        }
    }

    public bool CanAdd
    {
        get => _canAdd;
        private set => SetProperty(ref _canAdd, value);
    }

    public bool HasSelection
    {
        get => _hasSelection;
        private set => SetProperty(ref _hasSelection, value);
    }

    public bool HasSuggestions
    {
        get => _hasSuggestions;
        private set => SetProperty(ref _hasSuggestions, value);
    }

    public string[] Tags => _tags.Union(Member.SplitTags(InputText ?? ""), Comparer).ToArray();

    [RelayCommand]
    private void Add() => Accept(Tags);

    private void RemoveTag(string tag)
    {
        _tags.Remove(tag);
        Refresh();
    }

    private void AddSuggestion(string tag) => Accept(_tags.Union(_completed.Append(tag), Comparer).ToArray());

    private void Accept(IEnumerable<string> values)
    {
        _tags.Clear();
        _tags.AddRange(values);
        _inputText = "";
        OnPropertyChanged(nameof(InputText));
        Refresh();
        Accepted?.Invoke();
    }

    private void Refresh()
    {
        SelectedChips.Clear();
        foreach (var tag in _tags)
        {
            var value = tag;
            SelectedChips.Add(new RosterTagChipViewModel(value, true, () => RemoveTag(value)));
        }

        HasSelection = SelectedChips.Count > 0;
        Suggest();
    }

    private void Suggest()
    {
        var text = _inputText ?? "";
        var pending = Member.SplitTags(text);
        CanAdd = pending.Length > 0;
        var query = pending.Length > 0 && text.EndsWith(pending[^1], StringComparison.Ordinal) ? pending[^1] : "";
        _completed = query == "" ? pending : pending[..^1];
        var suggestions = _available.Except(_tags, Comparer).Except(_completed, Comparer)
            .Where(tag => tag.Contains(query, StringComparison.OrdinalIgnoreCase)).Take(24).ToArray();
        SuggestionChips.Clear();
        foreach (var tag in suggestions)
        {
            var value = tag;
            SuggestionChips.Add(new RosterTagChipViewModel(value, false, () => AddSuggestion(value)));
        }

        HasSuggestions = SuggestionChips.Count > 0;
        Changed?.Invoke();
    }
}
