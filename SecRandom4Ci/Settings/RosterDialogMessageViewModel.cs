namespace SecRandom4Ci.Settings;

internal sealed class RosterDialogMessageViewModel
{
    public string Message { get; init; } = "";

    public string Detail { get; init; } = "";

    public string Hint { get; init; } = "";

    public bool HasDetail => Detail.Length > 0;

    public bool HasHint => Hint.Length > 0;
}
