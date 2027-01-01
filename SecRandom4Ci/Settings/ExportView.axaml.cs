using Avalonia.Controls;
using SecRandom4Ci.Rosters;

namespace SecRandom4Ci.Settings;

internal sealed partial class ExportView : UserControl
{
    private readonly ExportViewModel _viewModel;

    public ExportView(MemberList list, Action close)
    {
        InitializeComponent();
        _viewModel = new ExportViewModel(list, close) { Owner = this };
        _viewModel.ModeChanged += OnModeChanged;
        DataContext = _viewModel;
    }

    private void OnModeChanged()
    {
        DeviceHost.Content = _viewModel.IsDeviceMode
            ? new DeviceExportView(_viewModel.List, _viewModel.DeviceMode)
            : null;
    }
}
