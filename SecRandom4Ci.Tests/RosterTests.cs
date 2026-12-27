using System.Text;
using SecRandom.Integration;
using SecRandom4Ci.Rosters;
using Xunit;

namespace SecRandom4Ci.Tests;

public sealed class RosterTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("SecRandom.CI-").FullName;
    public void Dispose() => Directory.Delete(_directory, true);

    [Fact]
    public void EditDoesNotRollbackFairHistoryOrMergeNames()
    {
        var store = new RosterStore(_directory);
        var list = store.Active.Copy();
        list.Rows = [new() { Name = "同名", Number = "01" }, new() { Name = "同名", Number = "02" },
            new() { Name = "停用", Enabled = false }];
        store.ReplaceLists([list], list.Id);
        store.Configure(store.Settings with { Linked = false, Mode = DrawMode.Fair });
        var draft = store.Active.Copy();
        Assert.Contains("同名（0", Assert.Single(store.Draw(1)));
        var first = store.History.Single().MemberIds.Single();
        var changed = draft.Rows.First(m => m.RecordId == first);
        changed.Name = "新名字";
        changed.Number = "006";
        draft.Name = "重命名";
        store.ReplaceLists([draft], draft.Id);
        var loaded = new RosterStore(_directory);
        Assert.Equal("重命名", loaded.Active.Name);
        Assert.Equal(first, loaded.Active.Rows.Single(m => m.Name == "新名字").RecordId);
        Assert.Equal("同名", Assert.Single(loaded.Draw(1)));
        Assert.NotEqual(first, loaded.History.Last().MemberIds.Single());
        Assert.Throws<InvalidOperationException>(() => loaded.Draw(3));
        Assert.Equal(2, loaded.History.Count);
    }

    [Fact]
    public void InvalidDraftOrBrokenFileNeverReplacesSavedData()
    {
        var store = new RosterStore(_directory);
        var list = store.Active.Copy();
        list.Rows = [new() { Number = "001" }];
        store.ReplaceLists([list], list.Id);
        list.Rows.Add(new() { Number = "001", Name = "重号" });
        Assert.Throws<InvalidDataException>(() => store.ReplaceLists([list], list.Id));
        Assert.Single(new RosterStore(_directory).Active.Rows);
        var path = Path.Combine(_directory, "rosters.json");
        File.WriteAllText(path, "broken");
        var damaged = new RosterStore(_directory);
        Assert.NotNull(damaged.LoadError);
        Assert.Throws<InvalidDataException>(() => damaged.ReplaceLists([new()], "x"));
        Assert.Equal("broken", File.ReadAllText(path));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SpreadsheetRoundTrip(bool csv)
    {
        var list = new MemberList { Rows = [new() { Number = "007", Name = "A,\"B\"", Gender = "女", Group = "甲组",
            Tags = "组长、值日", Enabled = false }, new() { Name = "小李" }] };
        using var data = new MemoryStream();
        Spreadsheet.Write(data, list, csv);
        using var input = new MemoryStream(data.ToArray());
        var sheet = Assert.Single(Spreadsheet.Read(input, csv ? "sample.csv" : "sample.xlsx"));
        Assert.Equal(1, sheet.DetectHeader());
        var rows = sheet.Parse(2, 3, sheet.Map(1));
        Assert.Equal(list.Rows[0], rows[0] with { RecordId = list.Rows[0].RecordId });
        Assert.True(rows[1].Enabled);
    }

    [Fact]
    public void HeaderRangeAndPastedNames()
    {
        var sheet = Spreadsheet.ParseText("七年级\n分组\t是否启用\t学号\t姓名\t标签\n甲\t否\t01\t甲同学\tA B，C\n乙\t是\t02\t乙同学\tB");
        Assert.Equal(2, sheet.DetectHeader());
        var row = Assert.Single(sheet.Parse(3, 3, sheet.Map(2)));
        Assert.Equal("01", row.Number);
        Assert.False(row.Enabled);
        Assert.Equal("甲同学", row.Name);
        Assert.Equal("A、B、C", row.Tags);
        var names = Spreadsheet.ParseText("小明\n小红");
        Assert.Equal(0, names.DetectHeader());
        Assert.Equal(["小明", "小红"], names.Parse(1, 2, names.Map(0)).Select(x => x.Name).ToArray());
    }

    [Fact]
    public void ConflictDecisionsOnlyChangeDraft()
    {
        List<Member> before = [new() { Number = "1", Name = "甲" }];
        List<Member> incoming = [new() { Number = "1", Name = "乙" }, new() { Number = "2", Name = "乙" }];
        Assert.Throws<InvalidDataException>(() => ImportPlan.Prepare(before, incoming, false, Conflict.Reject, Duplicate.Keep));
        var update = ImportPlan.Prepare(before, incoming, false, Conflict.Update, Duplicate.Rename);
        Assert.Equal("乙 (2)", update.Rows[1].Name);
        Assert.Equal(before[0].RecordId, update.Rows[0].RecordId);
        Assert.Equal("甲", before[0].Name);
        Assert.Equal(1, ImportPlan.Prepare(before, incoming, false, Conflict.Skip, Duplicate.Keep).Skipped);
        Assert.Equal("", ImportPlan.Prepare(before, incoming, false, Conflict.Clear, Duplicate.Keep).Rows[1].Number);
        var replace = ImportPlan.Prepare(before, [new() { Number = "1", Name = "甲" }], true, Conflict.Reject, Duplicate.Keep);
        Assert.Equal(before[0].RecordId, replace.Rows.Single().RecordId);
    }
}
