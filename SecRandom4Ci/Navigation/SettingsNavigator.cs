using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Shared;

namespace SecRandom4Ci.Navigation;

/// <summary>导航到插件注册的设置页面，路径由宿主设置窗口处理。</summary>
internal static class SettingsNavigator
{
    internal const string MainPageId = "SecRandom.CI.quick";
    internal const string FloatingPageId = "SecRandom.CI.floating";
    internal const string RosterPageId = "SecRandom.CI.roster";

    /// <summary>测试用导航接收器；正常运行始终交给宿主导航服务。</summary>
    internal static Action<Uri>? NavigationOverride { get; set; }

    internal static void OpenMain() => Navigate(MainPageId, keepHistory: false);
    internal static void OpenFloating() => Navigate(FloatingPageId, keepHistory: true);
    internal static void OpenRoster() => Navigate(RosterPageId, keepHistory: true);

    private static void Navigate(string pageId, bool keepHistory)
    {
        var query = keepHistory ? "?ci_keepHistory=true" : "";
        var uri = new Uri($"classisland://app/settings/{pageId}{query}");
        if (NavigationOverride is { } navigate) navigate(uri);
        else IAppHost.GetService<IUriNavigationService>().NavigateWrapped(uri);
    }
}
