using Avalonia.Controls;
using SecRandom4Ci.Rosters;
using SecRandom4Ci.Transfer;

namespace SecRandom4Ci.Settings;

internal sealed partial class DeviceExportView : UserControl
{
    private readonly DeviceExportViewModel _viewModel;

    public DeviceExportView(MemberList list, RosterCloudTransferMode mode)
    {
        InitializeComponent();
        _viewModel = new DeviceExportViewModel(list, mode) { Owner = this };
        DataContext = _viewModel;
        DetachedFromVisualTree += (_, _) => _viewModel.Detach();
    }
}
