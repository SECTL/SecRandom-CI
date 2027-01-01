using ClassIsland.Core.Icons;
using ClassIsland.Shared;
using SuperAutoIsland.Interface;
using SuperAutoIsland.Interface.MetaData;
using SuperAutoIsland.Interface.MetaData.ArgsType;
using SuperAutoIsland.Interface.Services;

namespace SecRandom4Ci.Automations;

internal static class SaiBlocks
{
    internal static void Register(AutomationResults results)
    {
        var server = IAppHost.GetService<ISaiServer>();
        server.RegisterBlocks("SecRandom-Ci", Metadata());
        // SAI 0.1's data interface only returns text. Preserve order, one item per line.
        server.RegisterDataGetter<object>(AutomationResults.PeopleId, _ => Task.FromResult(string.Join("\n", results.People())));
    }

    internal static RegisterData Metadata()
    {
        static CheckboxMetaArgs Check(string title, bool value = false) =>
            new() { Name = title, Type = MetaType.checkbox, DefaultValue = value };
        static CommonMetaArgs Text(string title) => new() { Name = title, Type = MetaType.text };
        return new RegisterData
        {
            Actions = [new BlockMetadata
            {
                Id = AutomationResults.ResetId, Name = "重置 SecRandom 记录", Icon = ("删除人员", "\uED09"),
                DropdownUseNumbers = true,
                Args = new Dictionary<string, MetaArgsBase>
                {
                    ["Mode"] = new DropDownMetaArgs { Name = "", Type = MetaType.dropdown,
                        Options = [("点名/闪抽", "0"), ("抽奖", "1")] }
                }
            }],
            Rules = [new BlockMetadata
            {
                Id = AutomationResults.RuleId, Name = "SecRandom 上次抽到", Icon = ("人员可用", "\uECF9"),
                Args = new Dictionary<string, MetaArgsBase>
                {
                    ["_string1"] = new CommonMetaArgs { Name = "\n", Type = MetaType.dummy },  // HACK. 2.2 及以上移除这里的换行符
                    ["OnRollCall"] = Check("包含点名", true), ["OnQuickDraw"] = Check("包含闪抽", true),
                    ["OnLottery"] = Check("包含抽奖", true), ["FilterByPersonName"] = Check("按姓名筛选", true),
                    ["PersonName"] = Text("姓名"), ["FilterByGroupName"] = Check("按组名筛选"),
                    ["GroupName"] = Text("组名"), ["FilterByLotteryName"] = Check("按奖项筛选"),
                    ["LotteryName"] = Text("奖项")
                },
                InlineBlock = false,
                InlineField = false
            }],
            Data = [new BlockMetadata
            {
                Id = AutomationResults.PeopleId, Name = "SecRandom 上次抽到的所有人",
                Icon = ("人员可用", FluentIcons.PeopleTeamRegular), Args = []
            }]
        };
    }
}
