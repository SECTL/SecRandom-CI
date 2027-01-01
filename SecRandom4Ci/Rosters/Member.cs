using System.Text.Json.Serialization;

namespace SecRandom4Ci.Rosters;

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
