using System.Text.Json;
using System.Text.Json.Serialization;
using SecRandom.DrawKit;
using SecRandom.Integration;

namespace SecRandom4Ci.Rosters;

[Flags]
internal enum ResultChannels { Island = 1, Floating = 2, Both = Island | Floating }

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

internal sealed record Member
{
    public string RecordId { get; init; } = Guid.NewGuid().ToString("N");
    public bool Enabled { get; set; } = true;
    public string Number { get; set; } = "";
    public string Name { get; set; } = "";
    public string Gender { get; set; } = "";
    public string Group { get; set; } = "";
    public string Tags { get; set; } = "";
    [JsonIgnore] public string Label => Name.Length == 0 ? Number : Name;

    public static string[] SplitTags(string text) => text.Split([',', '，', '、', ' ', '｜', '/', '／', '＼', '\\', '\t', ';', '；', '|', '\n'],
        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    public Member Clean() => this with
    {
        Number = Number.Trim(), Name = Name.Trim(), Gender = Gender.Trim(), Group = Group.Trim(),
        Tags = string.Join("、", SplitTags(Tags))
    };
}

internal sealed record MemberList
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "默认名单";
    // Lists saved before per-list editing inherit the existing flash settings.
    public DrawMode? Mode { get; set; }
    public FairDrawStrategy? Strategy { get; set; }
    public List<Member> Rows { get; set; } = [];
    [JsonIgnore] public int Available => Rows.Count(m => m.Enabled && m.Label.Length > 0);
    public override string ToString() => Name;

    public MemberList Copy() => this with { Rows = Rows.Select(m => m.Clean()).ToList() };
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Name)) throw new InvalidDataException("请填写名单名称。");
        var numbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var identities = new HashSet<string>();
        foreach (var m in Rows)
        {
            if (m.Label.Length == 0) throw new InvalidDataException($"「{Name}」有成员未填写编号和姓名。");
            if (m.Number.Length > 0 && !numbers.Add(m.Number))
                throw new InvalidDataException($"「{Name}」中编号 {m.Number} 重复，请修改或清空该编号。");
            if (string.IsNullOrWhiteSpace(m.RecordId) || !identities.Add(m.RecordId))
                throw new InvalidDataException("成员标识重复或缺失。");
        }
    }
}

// Only the UI thread publishes snapshots. An open editor never owns or replaces draw history.
internal sealed class RosterStore
{
    private sealed record State(List<MemberList> Lists, List<HistoryEntry> History, string? ActiveId = null);
    private readonly string _folder;
    private State _state = new([new()], []);
    public Preferences Settings { get; private set; } = new();
    public IReadOnlyList<MemberList> Lists => _state.Lists;
    public MemberList Active => Lists.FirstOrDefault(x => x.Id == _state.ActiveId) ?? Lists[0];
    public DrawMode ActiveMode => Active.Mode ?? Settings.Mode;
    public FairDrawStrategy ActiveStrategy => Active.Strategy ?? Settings.Strategy;
    public IReadOnlyList<HistoryEntry> History => _state.History;
    public string? LoadError { get; }

    public RosterStore(string folder)
    {
        _folder = folder;
        try
        {
            Settings = Read<Preferences>("settings.json") ?? new();
            var data = Read<State>("rosters.json");
            if (data != null)
            {
                Validate(data.Lists);
                if (data.History.Any(h => h?.MemberIds is null)) throw new InvalidDataException();
                _state = data;
            }
        }
        catch (Exception e)
        {
            LoadError = $"无法读取插件数据，已停止写入。请检查 {_folder} 下的文件。{e.Message}";
        }
    }

    private T? Read<T>(string file) where T : class
    {
        var path = Path.Combine(_folder, file);
        if (!File.Exists(path)) return null;
        using var input = File.OpenRead(path);
        return JsonSerializer.Deserialize<T>(input) ?? throw new InvalidDataException(file);
    }

    private void Save<T>(string name, T value)
    {
        if (LoadError != null) throw new InvalidDataException(LoadError);
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, name);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(output, value);
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }

    public void Configure(Preferences settings)
    {
        if (Settings == settings) return;
        Save("settings.json", settings);
        Settings = settings;
    }

    private static void Validate(List<MemberList> lists)
    {
        if (lists.Count == 0 || lists.Select(l => l.Id).Distinct().Count() != lists.Count)
            throw new InvalidDataException("请至少保留一份名单，且名单标识必须唯一。");
        if (lists.Select(l => l.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != lists.Count)
            throw new InvalidDataException("名单名称重复。");
        foreach (var list in lists) list.Validate();
    }

    public void ReplaceLists(IEnumerable<MemberList> draft, string activeId)
    {
        var lists = draft.Select(l => l.Copy()).ToList();
        Validate(lists);
        if (!lists.Any(l => l.Id == activeId)) throw new InvalidDataException("请选择一份名单。");
        var next = new State(lists, _state.History.Where(h => lists.Any(l => l.Id == h.RosterId)).ToList(), activeId);
        Save("rosters.json", next);
        _state = next;
    }

    public IReadOnlyList<string> Draw(int count) => DrawRound(count, out _);

    public IReadOnlyList<string> DrawRound(int count, out DrawResult result)
    {
        if (Settings.Linked) throw new InvalidOperationException("联动模式不能使用本地名单。");
        if (count is < 1 or > 5) throw new ArgumentOutOfRangeException(nameof(count));
        var list = Active;
        if (list.Available < count) throw new InvalidOperationException($"当前名单只有 {list.Available} 人可抽。");
        var roster = new Roster(list.Id, list.Name, RosterKind.Students, list.Rows.Select(m =>
            new RosterMember(m.RecordId, m.Label, m.Gender, m.Group, m.Enabled)).ToArray());
        var request = new DrawRequest(list.Id, count, ActiveMode) { FairStrategy = ActiveStrategy };
        result = new DrawEngine().Draw(roster, _state.History, request, "SecRandom.CI");
        var entry = new HistoryEntry(result.RoundId, list.Id, result.Members.Select(m => m.Id).ToArray(),
            ActiveMode, result.At, result.SourceAppId) { FairStrategy = ActiveStrategy };
        var next = _state with { History = [.. _state.History, entry] };
        Save("rosters.json", next);
        _state = next;
        return result.Members.Select(m =>
        {
            var row = list.Rows.Single(x => x.RecordId == m.Id);
            return row.Number.Length > 0 && list.Rows.Count(x => x.Label == row.Label) > 1
                ? $"{row.Label}（{row.Number}）" : row.Label;
        }).ToArray();
    }
}
