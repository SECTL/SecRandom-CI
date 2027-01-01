using Avalonia.Controls;
using SecRandom4Ci.Rosters;

namespace SecRandom4Ci.Settings;

internal sealed partial class RosterImportRegionSelector : UserControl
{
    private readonly RosterImportRegionViewModel _viewModel;

    public RosterImportRegionSelector(Action<List<Member>?, string> preview)
    {
        InitializeComponent();
        _viewModel = new RosterImportRegionViewModel(preview);
        DataContext = _viewModel;
    }

    public void Clear() => _viewModel.Clear();

    public void Load(List<Sheet> sheets) => _viewModel.Load(sheets);
}
