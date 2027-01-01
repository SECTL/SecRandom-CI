using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using SecRandom4Ci.Rosters;

namespace SecRandom4Ci.Settings;

internal sealed partial class ImportView : UserControl
{
    private readonly ImportViewModel _viewModel;

    public ImportView(MemberList target, Action<ImportPlan?> finish)
    {
        InitializeComponent();
        _viewModel = new ImportViewModel(target, finish) { Owner = this };
        DataContext = _viewModel;
        _viewModel.Region = new RosterImportRegionSelector(_viewModel.Preview);
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        DetachedFromVisualTree += (_, _) => _viewModel.Detach();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ImportViewModel.IsSessionMode) && _viewModel.IsSessionMode)
            Dispatcher.UIThread.Post(() => SessionCodeBox.Focus());
    }
}
