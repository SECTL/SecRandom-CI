// Adapted from SECTL/SecRandom RosterListExportView (GPL-3.0).
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using ClassIsland.Core.Icons;
using SecRandom4Ci.Rosters;
using SecRandom4Ci.Transfer;
using static SecRandom4Ci.Settings.Ui;

namespace SecRandom4Ci.Settings;

internal sealed class ExportView : UserControl
{
    private readonly MemberList _list;
    private readonly TextBlock _status = Secondary("");
    private readonly Button _save;

    public ExportView(MemberList list, Action close)
    {
        _list = list;
        var cancel = ActionButton("取消", close);
        cancel.HorizontalAlignment = HorizontalAlignment.Right;
        _save = AccentButton(FluentIcons.ArrowDownloadFilled, "导出为文件", Save);
        var file = Group("导出为文件", Stack(6, _save, Secondary("支持 .xlsx 和 .csv 文件")));
        var source = new ContentControl { Content = file };
        var mode = Options(["导出为文件", "扫码快速导出至其它设备", "无网导出至其它设备", "会话码导出至其它设备"], 0, i =>
        {
            _status.Text = "";
            source.Content = i == 0 ? file : new DeviceExportView(_list, i switch
            {
                1 => RosterCloudTransferMode.QuickQr, 2 => RosterCloudTransferMode.OfflineQr,
                _ => RosterCloudTransferMode.SessionCode
            });
        }, double.NaN);
        AutomationProperties.SetName(mode, "选择导出方式");
        Content = TransferDrawer("导出名单", list.Name, 12, cancel,
            Group("选择导出方式", mode), source, _status);
    }

    private async void Save()
    {
        _save.IsEnabled = false;
        try
        {
            _list.Validate();
            var provider = TopLevel.GetTopLevel(this)!.StorageProvider;
            var file = await provider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "导出为文件", SuggestedFileName = $"{_list.Name}.xlsx", DefaultExtension = "xlsx",
                FileTypeChoices = [new FilePickerFileType("Excel") { Patterns = ["*.xlsx"] },
                    new FilePickerFileType("CSV") { Patterns = ["*.csv"] }]
            });
            if (file == null) return;
            var csv = Path.GetExtension(file.Name).Equals(".csv", StringComparison.OrdinalIgnoreCase);
            using var data = new MemoryStream();
            await Task.Run(() => Spreadsheet.Write(data, _list, csv));
            await using (var stream = await file.OpenWriteAsync())
            {
                if (stream.CanSeek) stream.SetLength(0);
                data.Position = 0;
                await data.CopyToAsync(stream);
            }
            _status.Text = "名单已导出为文件";
        }
        catch (Exception e) { _status.Text = $"名单导出失败\n{e.Message}"; }
        finally { _save.IsEnabled = true; }
    }
}
