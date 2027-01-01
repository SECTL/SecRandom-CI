using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Labs.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Styling;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Controls;
using ClassIsland.Shared;
using ClassIsland.Core.Extensions.Registry;
using ClassIsland.Core.Services.Registry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SecRandom4Ci.Navigation;
using SecRandom4Ci.Settings;

namespace SecRandom4Ci.Tests;

/// <summary>Mimics the ClassIsland settings window: pages come from DI, the host navigation API swaps the visible page, and the window drawer binds to the settings page drawer commands.</summary>
internal sealed class SettingsTestHost : IDisposable, INotifyPropertyChanged
{
    private readonly IHost _host;
    private readonly IHost? _previous;
    private readonly DrawerHost _drawerHost = new();
    private readonly DispatcherTimer _focusTimer;
    private bool _isDrawerOpen;
    private object? _drawerContent;

    public List<Uri> Navigations { get; } = [];
    public Window Window { get; }
    public SettingsPageBase? Current { get; private set; }

    public bool IsDrawerOpen
    {
        get => _isDrawerOpen;
        set
        {
            if (_isDrawerOpen == value) return;
            _isDrawerOpen = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsDrawerOpen)));
        }
    }

    public object? DrawerContent
    {
        get => _drawerContent;
        set
        {
            if (ReferenceEquals(_drawerContent, value)) return;
            _drawerContent = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DrawerContent)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public SettingsTestHost(FlashController controller, double width, double height, ThemeVariant? variant = null)
    {
        SettingsNavigator.NavigationOverride = OnNavigate;
        // The host keeps its registration catalog in process-wide static collections, so a fresh
        // test service provider has to start from an empty catalog before registering the plugin again.
        SettingsWindowRegistryService.Registered.Clear();
        NotificationProviderRegistryService.RegisteredProviders.Clear();
        _host = new HostBuilder().ConfigureServices(services =>
        {
            services.AddSingleton(controller);
            Plugin.RegisterControls(services);
        }).Build();
        _previous = IAppHost.Host;
        IAppHost.Host = _host;
        Window = new Window { Width = width, Height = height };
        if (variant is { } theme) Window.RequestedThemeVariant = theme;
        var bindings = CommandManager.GetCommandBindings(Window);
        bindings.Add(new CommandBinding(SettingsPageBase.OpenDrawerCommand,
            (_, args) =>
            {
                DrawerContent = args.Parameter;
                IsDrawerOpen = true;
            },
            (_, args) => args.CanExecute = true));
        bindings.Add(new CommandBinding(SettingsPageBase.CloseDrawerCommand,
            (_, _) => IsDrawerOpen = false,
            (_, args) => args.CanExecute = true));
        CommandManager.SetCommandBindings(Window, bindings);
        _drawerHost.DrawerPlacement = DrawerHost.DrawerPlacementEnum.Right;
        _drawerHost.HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
        _drawerHost.VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Stretch;
        _drawerHost.Bind(DrawerHost.IsDrawerOpenProperty, new Binding(nameof(IsDrawerOpen)) { Source = this, Mode = BindingMode.TwoWay });
        _drawerHost.Bind(DrawerHost.DrawerContentProperty, new Binding(nameof(DrawerContent)) { Source = this });
        Window.Content = _drawerHost;
        // The settings page closes its drawer through the host RoutedCommand, which routes from the focused
        // element. Headless command execution does not move keyboard focus like a pointer click does, so
        // keep focus inside the window the way the real host window does.
        _focusTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _focusTimer.Tick += (_, _) =>
        {
            var focused = Window.FocusManager?.GetFocusedElement() as Visual;
            if (focused != null && focused.IsAttachedToVisualTree()) return;
            if (Current is not { } page || !page.IsAttachedToVisualTree()) return;
            page.Focusable = true;
            page.Focus();
        };
        _focusTimer.Start();
        Window.Show();
    }

    private void OnNavigate(Uri uri)
    {
        Navigations.Add(uri);
        var pageId = uri.Segments.Length > 2 ? uri.Segments[2].Trim('/') : SettingsNavigator.MainPageId;
        Open(pageId);
    }

    public SettingsPageBase Open(string pageId)
    {
        var page = (SettingsPageBase)_host.Services.GetRequiredKeyedService(typeof(SettingsPageBase), pageId);
        Current = page;
        _drawerHost.Content = page;
        return page;
    }

    public QuickDrawSettings OpenMain() => (QuickDrawSettings)Open(SettingsNavigator.MainPageId);
    public Control Page => (Control)Current!;

    public void Dispose()
    {
        _focusTimer.Stop();
        Window.Close();
        SettingsNavigator.NavigationOverride = null;
        IAppHost.Host = _previous;
        _host.Dispose();
    }
}
