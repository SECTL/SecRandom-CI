using System.Text.Json;
using SecRandom.DrawKit;
using SecRandom.Integration;

namespace SecRandom4Ci.Rosters;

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
