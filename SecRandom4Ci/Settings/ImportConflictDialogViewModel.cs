using CommunityToolkit.Mvvm.ComponentModel;

namespace SecRandom4Ci.Settings;

internal sealed partial class ImportConflictDialogViewModel : ObservableObject
{
    public ImportConflictDialogViewModel(string[] numbers, bool overlap)
    {
        DuplicateNumbersText = $"重复编号：{string.Join("、", numbers.Take(10))}";
        NumberVisible = numbers.Length > 0;
        NameVisible = overlap;
    }

    public string DuplicateNumbersText { get; }
    public bool NumberVisible { get; }
    public bool NameVisible { get; }
    public string[] NumberOptions { get; } = ["跳过冲突行", "清空重复编号", "按编号更新"];
    public string[] NameOptions { get; } = ["保留同名成员", "自动添加序号", "跳过同名成员"];
    public int NumberIndex { get; set; }
    public int NameIndex { get; set; }
}
