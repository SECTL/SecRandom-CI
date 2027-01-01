using SecRandom4Ci.Rosters;

namespace SecRandom4Ci.Settings;

internal sealed class RosterTagRowViewModel
{
    private readonly Action<string, bool> _changed;
    private bool _isChecked;

    public RosterTagRowViewModel(Member member, string caption, bool isChecked, Action<string, bool> changed)
    {
        Member = member;
        Caption = caption;
        Tags = member.Tags;
        HasTags = member.Tags.Length > 0;
        _isChecked = isChecked;
        _changed = changed;
    }

    public Member Member { get; }

    public string Caption { get; }

    public string Tags { get; }

    public bool HasTags { get; }

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (_isChecked == value) return;
            _isChecked = value;
            _changed(Member.RecordId, value);
        }
    }
}
