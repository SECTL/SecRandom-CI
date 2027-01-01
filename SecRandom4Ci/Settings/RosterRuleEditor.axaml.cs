using System.ComponentModel;
using Avalonia.Controls;
using FluentAvalonia.UI.Controls;
using SecRandom4Ci.Rosters;

namespace SecRandom4Ci.Settings;

internal sealed partial class RosterRuleEditor : UserControl
{
    public RosterRuleEditor()
    {
        InitializeComponent();
    }

    public static async Task<MemberList?> ShowAsync(Control owner, List<MemberList> lists, MemberList? existing, Preferences defaults)
    {
        var vm = new RosterRuleEditorViewModel(lists, existing, defaults);
        var content = new RosterRuleEditor { DataContext = vm };
        var dialog = new ContentDialog
        {
            Title = existing == null ? "新增名单" : "编辑名单",
            Content = content,
            PrimaryButtonText = existing == null ? "新增" : "保存",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = vm.IsPrimaryEnabled
        };
        vm.PropertyChanged += OnViewModelPropertyChanged;
        try
        {
            if (await dialog.ShowAsync(TopLevel.GetTopLevel(owner)) != ContentDialogResult.Primary) return null;
            return vm.Build();
        }
        finally
        {
            vm.PropertyChanged -= OnViewModelPropertyChanged;
        }

        void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(RosterRuleEditorViewModel.IsPrimaryEnabled))
                dialog.IsPrimaryButtonEnabled = vm.IsPrimaryEnabled;
        }
    }
}
