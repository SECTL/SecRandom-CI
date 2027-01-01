using Avalonia.Controls;
using ClassIsland.Core.Abstractions.Controls;
using SecRandom4Ci.Models.Automations.Rules;

namespace SecRandom4Ci.Automations;

internal sealed partial class LastCalledPersonRuleSettingsControl : RuleSettingsControlBase<LastCalledPersonRuleSettings>
{
    public LastCalledPersonRuleSettingsControl()
    {
        InitializeComponent();
    }

    internal static Control Editor(LastCalledPersonRuleSettings settings) =>
        new LastCalledPersonRuleEditor { DataContext = settings };

    private void OnFilterFlyoutOpening(object? sender, EventArgs e)
    {
        if (sender is Flyout { Content: LastCalledPersonRuleEditor editor }) editor.DataContext = Settings;
    }
}
