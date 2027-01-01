using Avalonia.Controls;
using FluentAvalonia.UI.Controls;
using SecRandom4Ci.Rosters;

namespace SecRandom4Ci.Settings;

internal static class RosterDialogs
{
    private static async Task<bool> ConfirmAsync(Control owner, string title, string message, string? detail,
        string? hint, string primary)
    {
        var content = new RosterDialogContent
        {
            DataContext = new RosterDialogMessageViewModel
            {
                Message = message, Detail = detail ?? "", Hint = hint ?? ""
            }
        };
        var dialog = new ContentDialog
        {
            Title = title, Content = content, PrimaryButtonText = primary, CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Close
        };
        return await dialog.ShowAsync(TopLevel.GetTopLevel(owner)) == ContentDialogResult.Primary;
    }

    public static Task<bool> DeleteListAsync(Control owner, MemberList list) => ConfirmAsync(owner, "删除当前名单",
        $"将删除名单“{list.Name}”", $"成员数：{list.Rows.Count}",
        "保存后会删除这份名单和它的独立抽取记录，删除后无法恢复", "删除");

    public static Task<bool> DeleteMemberAsync(Control owner, Member member) => ConfirmAsync(owner, "删除成员",
        $"确认删除“{member.Label}”吗？", null, null, "删除");
}
