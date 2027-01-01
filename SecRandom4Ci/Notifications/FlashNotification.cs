using ClassIsland.Core.Abstractions.Services.NotificationProviders;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Icons;
using ClassIsland.Core.Models.Notification;
using SecRandom4Ci.Floating;

namespace SecRandom4Ci.Notifications;

[NotificationProviderInfo("A0C99B32-EFA4-4843-ADF6-54DE7C6FCD56", "SecRandom 抽取", FluentIcons.PeopleFilled, "在岛上显示抽取结果")]
public sealed partial class FlashNotification : NotificationProviderBase
{
    public FlashNotification(FlashController controller)
    {
        controller.IslandResult += (names, animation) => ShowNotification(CreateRequest(names, animation));
    }

    internal static NotificationRequest CreateRequest(IReadOnlyList<string> names, ResultAnimation? animation = null)
    {
        var view = new FlashNotificationView
        {
            DataContext = new FlashNotificationViewModel(names, animation)
        };
        return new NotificationRequest
        {
            MaskContent = new NotificationContent(view)
            {
                Duration = TimeSpan.FromSeconds(5) + (animation?.Duration ?? TimeSpan.Zero),
                IsSpeechEnabled = false
            }
        };
    }
}
