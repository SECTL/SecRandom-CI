using Avalonia;
using ClassIsland.Core.Abstractions.Controls;
using SecRandom4Ci.Models.Automations.Actions;

namespace SecRandom4Ci.Automations;

internal sealed partial class ResetRecordActionSettingsControl : ActionSettingsControlBase<ResetRecordActionSettings>
{
    public ResetRecordActionSettingsControl()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        DataContext = Settings;
    }
}
