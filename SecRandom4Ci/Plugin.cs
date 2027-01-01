using Avalonia.Threading;
using ClassIsland.Core;
using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Extensions.Registry;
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
        services.AddSettingsPage<FloatingSettingsPage>();
        services.AddSettingsPage<RosterSettingsPage>();
        services.AddNotificationProvider<FlashNotification>();
    }
}
