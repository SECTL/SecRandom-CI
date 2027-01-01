using System.Text.Json.Serialization;
using SecRandom.DrawKit;
using SecRandom.Integration;

namespace SecRandom4Ci.Rosters;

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
