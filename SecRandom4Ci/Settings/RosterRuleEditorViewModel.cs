using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SecRandom.Integration;
using SecRandom4Ci.Rosters;

namespace SecRandom4Ci.Settings;

internal sealed partial class RosterRuleEditorViewModel : ObservableObject
{
    private readonly List<MemberList> _lists;
    private readonly MemberList? _existing;
    private readonly string[] _strategyOptions = ["均匀优先", "随机优先"];
    private string _name;
    private string _errorText = "";
    private bool _isFairMode;
    private int _strategyIndex;
    private bool _isPrimaryEnabled;

    public RosterRuleEditorViewModel(List<MemberList> lists, MemberList? existing, Preferences defaults)
    {
        _lists = lists;
        _existing = existing;
        _name = existing?.Name ?? "默认名单";
        for (var suffix = 2; existing == null && Taken(_name); suffix++) _name = $"默认名单 {suffix}";
        _isFairMode = (int)(existing?.Mode ?? defaults.Mode) == 1;
        _strategyIndex = (int)(existing?.Strategy ?? defaults.Strategy);
        Validate();
    }

    public string Name
    {
        get => _name;
        set
        {
            if (SetProperty(ref _name, value)) Validate();
        }
    }

    public string ErrorText
    {
        get => _errorText;
        private set
        {
            if (SetProperty(ref _errorText, value)) OnPropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => _errorText.Length > 0;

    public bool IsRandomMode => !_isFairMode;

    public bool IsFairMode => _isFairMode;

    public int StrategyIndex
    {
        get => _strategyIndex;
        set
        {
            if (value >= 0) SetProperty(ref _strategyIndex, value);
        }
    }

    public string[] StrategyOptions => _strategyOptions;

    public bool IsPrimaryEnabled
    {
        get => _isPrimaryEnabled;
        private set => SetProperty(ref _isPrimaryEnabled, value);
    }

    public MemberList Build()
    {
        var list = _existing ?? new MemberList();
        list.Name = Name.Trim();
        list.Mode = (DrawMode)(_isFairMode ? 1 : 0);
        list.Strategy = (FairDrawStrategy)_strategyIndex;
        return list;
    }

    [RelayCommand]
    private void SelectRandom() => Choose(0);

    [RelayCommand]
    private void SelectFair() => Choose(1);

    private void Choose(int index)
    {
        var fair = index == 1;
        if (_isFairMode == fair) return;
        _isFairMode = fair;
        OnPropertyChanged(nameof(IsFairMode));
        OnPropertyChanged(nameof(IsRandomMode));
    }

    private bool Taken(string value) =>
        _lists.Any(list => list != _existing && list.Name.Equals(value, StringComparison.OrdinalIgnoreCase));

    private void Validate()
    {
        var value = Name?.Trim() ?? "";
        ErrorText = value.Length == 0 ? "名单名称不能为空" : Taken(value) ? $"名单“{value}”已存在" :
            value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ? "名单名称不能包含文件名非法字符" : "";
        IsPrimaryEnabled = ErrorText.Length == 0;
    }
}
