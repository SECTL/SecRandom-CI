namespace SecRandom4Ci.Settings;

internal sealed class RosterImportRowViewModel
{
    public RosterImportRowViewModel(int row, string text)
    {
        Row = row;
        Number = $"第 {row} 行";
        Text = text.Length > 0 ? text : "（空行）";
    }

    public int Row { get; }
    public string Number { get; }
    public string Text { get; }
}
