namespace SecRandom4Ci.Notifications;

internal sealed class FlashNotificationViewModel
{
    public FlashNotificationViewModel(IReadOnlyList<string> names, ResultAnimation? animation)
    {
        Names = names;
        Animation = animation;
    }

    public IReadOnlyList<string> Names { get; }
    public ResultAnimation? Animation { get; }
}
