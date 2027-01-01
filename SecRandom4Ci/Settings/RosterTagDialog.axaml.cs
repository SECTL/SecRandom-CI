using System.ComponentModel;
using Avalonia.Controls;
using FluentAvalonia.UI.Controls;
using SecRandom4Ci.Rosters;

namespace SecRandom4Ci.Settings;

internal sealed partial class RosterTagDialog : UserControl
{
    public RosterTagDialog()
    {
        InitializeComponent();
    }

    public static async Task<bool> ShowAsync(Control owner, List<Member> members, Member? single)
    {
        var vm = new RosterTagDialogViewModel(members, single);
        var content = new RosterTagDialog { DataContext = vm };
        var dialog = new ContentDialog
        {
            Title = single == null ? "批量标签" : "编辑标签",
            Content = content,
            PrimaryButtonText = "保存",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.None,
            IsPrimaryButtonEnabled = vm.CanSave
        };
        vm.PropertyChanged += OnViewModelPropertyChanged;
        vm.Filtered += OnFiltered;
        try
        {
            if (await dialog.ShowAsync(TopLevel.GetTopLevel(owner)) != ContentDialogResult.Primary) return false;
            vm.Apply();
            return true;
        }
        finally
        {
            vm.PropertyChanged -= OnViewModelPropertyChanged;
            vm.Filtered -= OnFiltered;
        }

        void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(RosterTagDialogViewModel.CanSave))
                dialog.IsPrimaryButtonEnabled = vm.CanSave;
        }

        void OnFiltered() => content.EntriesScroll.ScrollToHome();
    }
}
