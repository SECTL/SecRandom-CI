using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SecRandom4Ci.Rosters;
using SecRandom4Ci.Transfer;

namespace SecRandom4Ci.Settings;

internal sealed partial class ExportViewModel : ObservableObject
{
    private readonly MemberList _list;
    private readonly Action _close;
    private static readonly string[] Modes = ["导出为文件", "扫码快速导出至其它设备", "无网导出至其它设备", "会话码导出至其它设备"];

    public ExportViewModel(MemberList list, Action close)
    {
        _list = list;
        _close = close;
    }

    public Control? Owner { get; set; }
    internal MemberList List => _list;
    public string TargetText => $"目标名单：{_list.Name}";
    public ObservableCollection<string> ModeOptions { get; } = new(Modes);
    public string Status { get => _status; set => SetProperty(ref _status, value); }
    public bool IsSaveEnabled { get => _saveEnabled; set => SetProperty(ref _saveEnabled, value); }
    public bool IsFileMode => ModeIndex == 0;
    public bool IsDeviceMode => ModeIndex != 0;
    public int ModeIndex
    {
        get => _modeIndex;
        set
        {
            if (!SetProperty(ref _modeIndex, value)) return;
            Status = "";
            OnPropertyChanged(nameof(IsFileMode));
            OnPropertyChanged(nameof(IsDeviceMode));
            ModeChanged?.Invoke();
        }
    }

    public event Action? ModeChanged;
    private string _status = "";
    private bool _saveEnabled = true;
    private int _modeIndex;

    public RosterCloudTransferMode DeviceMode => ModeIndex switch
    {
        1 => RosterCloudTransferMode.QuickQr,
        2 => RosterCloudTransferMode.OfflineQr,
        _ => RosterCloudTransferMode.SessionCode
    };

    [RelayCommand]
    private void Close() => _close();

    [RelayCommand]
    private async Task SaveAsync()
    {
        IsSaveEnabled = false;
        try
        {
            _list.Validate();
            var provider = TopLevel.GetTopLevel(Owner)!.StorageProvider;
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
            Status = "名单已导出为文件";
        }
        catch (Exception e) { Status = $"名单导出失败\n{e.Message}"; }
        finally { IsSaveEnabled = true; }
    }
}
