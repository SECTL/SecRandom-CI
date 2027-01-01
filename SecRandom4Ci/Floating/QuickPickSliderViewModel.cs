using System.Collections.ObjectModel;

namespace SecRandom4Ci.Floating;

/// <summary>快选滑轨的视图模型：自上而下的行集合与行间距。</summary>
internal sealed class QuickPickSliderViewModel
{
    public ObservableCollection<QuickPickRowViewModel> Rows { get; } = [];

    public double RowSpacing => QuickDrawLongPressGesture.RowSpacing;
}
