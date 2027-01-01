using System.ComponentModel;
using Avalonia.Controls;
using FluentAvalonia.UI.Controls;
using SecRandom4Ci.Rosters;

namespace SecRandom4Ci.Settings;

internal sealed partial class RosterMemberEditor : UserControl
{
    public RosterMemberEditor()
    {
        InitializeComponent();
    }

    public static async Task<Member?> ShowAsync(Control owner, IEnumerable<Member> rows)
    {
        var viewModel = new RosterMemberEditorViewModel(rows);
        var view = new RosterMemberEditor { DataContext = viewModel };
        var dialog = new ContentDialog
        {
            Title = "添加成员", Content = view, PrimaryButtonText = "添加成员", CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Primary, IsPrimaryButtonEnabled = viewModel.IsPrimaryEnabled
        };
        void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(RosterMemberEditorViewModel.IsPrimaryEnabled))
                dialog.IsPrimaryButtonEnabled = viewModel.IsPrimaryEnabled;
        }
        viewModel.PropertyChanged += OnViewModelChanged;
        try
        {
            if (await dialog.ShowAsync(TopLevel.GetTopLevel(owner)) != ContentDialogResult.Primary) return null;
            return viewModel.Build();
        }
        finally
        {
            viewModel.PropertyChanged -= OnViewModelChanged;
        }
    }
}
