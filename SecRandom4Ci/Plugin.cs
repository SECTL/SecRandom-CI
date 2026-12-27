using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ClassIsland.Core;
using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Abstractions.Services.NotificationProviders;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Icons;
using ClassIsland.Core.Extensions.Registry;
using ClassIsland.Core.Models.Notification;
using ClassIsland.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SecRandom4Ci.Automations;
using SecRandom4Ci.Floating;
using SecRandom4Ci.Notifications;
using SecRandom4Ci.Rosters;
using SecRandom4Ci.Settings;

namespace SecRandom4Ci;

[PluginEntrance]
public sealed class Plugin : PluginBase
{
    public override void Initialize(HostBuilderContext context, IServiceCollection services)
    {
        services.AddSingleton(_ => new FlashController(new RosterStore(PluginConfigFolder), new SecRandomLink()));
        RegisterControls(services);
        AutomationRegistration.Register(services);
        AppBase.Current.AppStarted += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            var controller = IAppHost.GetService<FlashController>();
            AutomationRegistration.Start(controller.Results);
            controller.Start();
        });
        AppBase.Current.AppStopping += (_, _) => Dispatcher.UIThread.Invoke(() => IAppHost.GetService<FlashController>().Dispose());
    }

    internal static void RegisterControls(IServiceCollection services)
    {
        services.AddSettingsPage<QuickDrawSettings>();
        services.AddNotificationProvider<FlashNotification>();
    }
}

[NotificationProviderInfo("A0C99B32-EFA4-4843-ADF6-54DE7C6FCD56", "SecRandom 抽取", FluentIcons.PeopleFilled, "在岛上显示抽取结果")]
public sealed class FlashNotification : NotificationProviderBase
{
    public FlashNotification(FlashController controller)
    {
        controller.IslandResult += (names, animation) => ShowNotification(CreateRequest(names, animation));
    }

    internal static NotificationRequest CreateRequest(IReadOnlyList<string> names, ResultAnimation? animation = null)
    {
        var label = new TextBlock { Text = "抽取", FontSize = 14, Opacity = .88, VerticalAlignment = VerticalAlignment.Center };
        var divider = new Border { Width = 1, Height = 18, Margin = new(10, 0), Opacity = .45 };
        divider.Bind(Border.BackgroundProperty, label.GetObservable(TextBlock.ForegroundProperty));
        var icon = FlashFace.Icon(FluentIcons.PeopleFilled, 19);
        icon.Margin = new(0, 0, 5, 0);
        var line = new StackPanel
        {
            Orientation = Orientation.Horizontal, Children = { icon, label, divider }
        };
        for (var i = 0; i < names.Count; i++)
        {
            line.Children.Add(new TextBlock
            {
                Margin = new(i == 0 ? 0 : 16, 0, 0, 0),
                Text = names[i], FontSize = 23, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center
            });
        }
        animation?.Attach(line.Children.OfType<TextBlock>().Skip(1).ToArray());
        var content = new Viewbox { Child = line, StretchDirection = StretchDirection.DownOnly, Stretch = Stretch.Uniform };
        return new NotificationRequest
        {
            MaskContent = new NotificationContent(content) { Duration = TimeSpan.FromSeconds(5) + (animation?.Duration ?? TimeSpan.Zero), IsSpeechEnabled = false }
        };
    }
}
