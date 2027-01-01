using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Automation;
using Avalonia.Markup.Xaml.Styling;
using ClassIsland.Core.Controls;
using FluentAvalonia.UI.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using FluentAvalonia.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Models.Notification;
using ClassIsland.Core.Services.Registry;
using ClassIsland.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SecRandom4Ci.Floating;
using SecRandom4Ci.Navigation;
using SecRandom4Ci.Notifications;
using SecRandom4Ci.Rosters;
using SecRandom4Ci.Settings;
using Xunit;

namespace SecRandom4Ci.Tests;

public sealed partial class FlashTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("SecRandom.CI-").FullName;
    public void Dispose() => Directory.Delete(_directory, true);
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<Application>().UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    private static void Theme()
    {
        if (Application.Current!.Styles.OfType<FluentAvaloniaTheme>().Any()) return;
        Application.Current.Styles.Add(new FluentAvaloniaTheme
        {
            PreferSystemTheme = false, PreferUserAccentColor = false, CustomAccentColor = Colors.DodgerBlue
        });
        Application.Current.Styles.Add(new StyleInclude(new Uri("avares://ClassIsland.Core/"))
        {
            Source = new Uri("avares://ClassIsland.Core/StylesBase.axaml")
        });
    }

    private static void Capture(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("SECRANDOM_CI_SCREENSHOTS") is not { Length: > 0 } directory) return;
        Dispatcher.UIThread.RunJobs();
        using var image = window.CaptureRenderedFrame();
        image!.Save(Path.Combine(directory, "plugin-" + name + ".png"));
    }
    private static readonly Lazy<HeadlessUnitTestSession> Session = new(() => HeadlessUnitTestSession.StartNew(typeof(FlashTests)));

    private sealed class Link : IFlashLink
    {
        public TaskCompletionSource<bool> Completion { get; } = new();
        public int Calls, Count, Probes;
        public bool Supports = true;
        public FlashStatus Status = new(true, "抽取", "单击抽取");
        public Task<FlashStatus> ProbeAsync(CancellationToken token)
        {
            Probes++;
            return Task.FromResult(Status);
        }
        public Task<bool> SupportsCountAsync(CancellationToken token) => Task.FromResult(Supports);
        public Task TriggerAsync(int count, CancellationToken token)
        {
            Calls++; Count = count;
            return Completion.Task;
        }
    }

    [Fact]
    public Task LinkedDoesNotFallbackOrRetryOnUnconfirmedResult() => Session.Value.Dispatch(async () =>
    {
        var link = new Link();
        using var controller = new FlashController(new RosterStore(_directory), link);
        var list = controller.Store.Active.Copy();
        list.Rows.Add(new() { Name = "本地成员" });
        controller.Store.ReplaceLists([list], list.Id);
        await controller.RefreshAsync();
        var first = controller.DrawAsync(4);
        await controller.DrawAsync(1);
        Assert.Equal(1, link.Calls);
        Assert.Equal(4, link.Count);
        link.Completion.SetException(new TimeoutException());
        await first;
        Assert.Equal("未确认", controller.Status.Label);
        Assert.Empty(controller.Store.History);
        await controller.RefreshAsync();
        Assert.Equal(1, link.Calls);
        return true;
    }, CancellationToken.None);

    [Fact]
    public Task OldAndRestrictedHostsCannotAccidentallyDraw() => Session.Value.Dispatch(async () =>
    {
        var link = new Link { Supports = false };
        using var controller = new FlashController(new RosterStore(_directory), link);
        await controller.RefreshAsync();
        await controller.DrawAsync(3);
        Assert.Equal("仅单人", controller.Status.Label);
        link.Status = new(false, "已禁用", "课间");
        await controller.RefreshAsync();
        await controller.DrawAsync(1);
        Assert.False(controller.Status.Ready);
        Assert.Equal(0, link.Calls);
        return true;
    }, CancellationToken.None);

    private FlashController Local()
    {
        var store = new RosterStore(_directory);
        var list = store.Active.Copy();
        list.Rows = Enumerable.Range(1, 6).Select(n => new Member { Name = $"同学{n}", Number = $"{n:D2}",
            Gender = n % 2 == 0 ? "女" : "男", Group = n <= 3 ? "一组" : "二组", Tags = n % 3 == 1 ? "组长" : "" }).ToList();
        store.ReplaceLists([list], list.Id);
        store.Configure(store.Settings with { Linked = false, HoldMilliseconds = 50, X = 110, Y = 330 });
        return new FlashController(store, new Link());
    }

    [Fact]
    public Task StableSdkRegistersSettingsAndNotificationsWithoutComponents() => Session.Value.Dispatch(async () =>
    {
        Theme();
        using var controller = Local();
        controller.Configure(controller.Settings with { ShowFloat = false });
        var services = new ServiceCollection();
        services.AddSingleton(controller);
        SettingsWindowRegistryService.Registered.Clear();
        NotificationProviderRegistryService.RegisteredProviders.Clear();
        Plugin.RegisterControls(services);
        Assert.DoesNotContain(services, s => typeof(ComponentBase).IsAssignableFrom(s.ServiceType));
        Assert.Contains(services, s => s.ServiceType == typeof(IHostedService) && s.ImplementationType == typeof(FlashNotification));
        using var host = services.BuildServiceProvider();
        var settings = host.GetRequiredKeyedService<SettingsPageBase>("SecRandom.CI.quick");
        Assert.IsType<QuickDrawSettings>(settings);
        var requests = new List<NotificationRequest>();
        controller.IslandResult += (names, animation) => requests.Add(FlashNotification.CreateRequest(names, animation));
        controller.Start();
        await controller.DrawAsync(1);
        var result = Assert.Single(requests);
        var view = Assert.IsType<FlashNotificationView>(result.MaskContent.Content);
        var id = Assert.Single(Assert.Single(controller.Store.History).MemberIds);
        var name = controller.Store.Active.Rows.Single(m => m.RecordId == id).Name;
        var island = new Window { Width = 340, Height = 46, Content = view };
        island.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var texts = island.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToArray();
            Assert.Contains("抽取", texts);
            Assert.Contains(name, texts);
            Assert.Single(island.GetVisualDescendants().OfType<FluentIcon>());
        }
        finally { island.Close(); }
        return true;
    }, CancellationToken.None);

    private static void Click(Control page, string label)
    {
        Dispatcher.UIThread.RunJobs();
        var root = TopLevel.GetTopLevel(page)!;
        // The settings window hosts drawers outside the page; while a host drawer is open only its content is operable.
        var drawer = root.GetVisualDescendants().OfType<DrawerHost>().FirstOrDefault(d => d.IsEffectivelyVisible && d.IsDrawerOpen);
        var scope = root.GetVisualDescendants().OfType<ContentDialog>().FirstOrDefault(d => d.IsEffectivelyVisible) as Control
            ?? drawer?.DrawerContent as Control ?? page;
        var controls = scope.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible).ToList();
        if (controls.OfType<SettingsExpander>().SingleOrDefault(e => e.IsClickEnabled && Equals(e.Header, label)) is { } entry)
        {
            if (entry.Command is { } command) command.Execute(entry.CommandParameter);
            else entry.RaiseEvent(new RoutedEventArgs(SettingsExpander.ClickEvent));
        }
        else
        {
            var button = controls.OfType<Button>().Where(b => b.IsEffectivelyEnabled).First(b => Equals(b.Content, label) ||
                AutomationProperties.GetName(b) == label || b is CommandBarButton cmd && cmd.Label == label);
            Assert.True(button.IsEffectivelyEnabled, label);
            if (button.Command is { } command)
            {
                Assert.True(command.CanExecute(button.CommandParameter), label);
                command.Execute(button.CommandParameter);
            }
            else button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        Dispatcher.UIThread.RunJobs();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public Task RosterEntryAlwaysNamesTheFeature(int count) => Session.Value.Dispatch(async () =>
    {
        Theme();
        using var controller = Local();
        var list = controller.Store.Active.Copy();
        list.Rows = list.Rows.Take(count).ToList();
        controller.Store.ReplaceLists([list], list.Id);
        controller.Configure(controller.Settings with { HoldMilliseconds = 800 });
        using var host = new SettingsTestHost(controller, 830, 768);
        var window = host.Window;
        Control page = host.OpenMain();
        try
        {
            await controller.RefreshAsync();
            Dispatcher.UIThread.RunJobs();
            var cards = page.GetVisualDescendants().OfType<SettingsExpander>().ToList();
            var entry = Assert.Single(cards, e => Equals(e.Header, "名单管理"));
            Assert.True(entry.IsClickEnabled);
            Assert.DoesNotContain(cards, e => $"{e.Header}{e.Description}".Contains("可抽"));
            Assert.DoesNotContain(cards, e => $"{e.Header}{e.Description}".IndexOfAny(['·', '•', '。']) >= 0);
            if (count == 6) Capture(window, "settings");
            var target = entry.TranslatePoint(new Point(entry.Bounds.Width / 2, entry.Bounds.Height / 2), window)!.Value;
            window.MouseDown(target, MouseButton.Left);
            window.MouseUp(target, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.IsType<RosterSettingsPage>(host.Current);
            Assert.Equal("classisland://app/settings/SecRandom.CI.roster?ci_keepHistory=true",
                host.Navigations.Last().ToString());
            page = host.OpenMain();
            Dispatcher.UIThread.RunJobs();
            Click(page, "悬浮窗管理");
            Dispatcher.UIThread.RunJobs();
            Assert.IsType<FloatingSettingsPage>(host.Current);
            Assert.Equal("classisland://app/settings/SecRandom.CI.floating?ci_keepHistory=true",
                host.Navigations.Last().ToString());
            await Task.Delay(300);
            page = host.Page;
            if (count == 6) Capture(window, "floating");
            var toggles = page.GetVisualDescendants().OfType<ToggleSwitch>().ToList();
            toggles.Single(t => AutomationProperties.GetName(t) == "贴边功能").IsChecked = false;
            Assert.False(controller.Settings.Dock);
            Assert.Single(page.GetVisualDescendants().OfType<FlashFace>(), face => face.IsVisible);
            toggles.Single(t => AutomationProperties.GetName(t) == "长按选择人数").IsChecked = false;
            Assert.False(controller.Settings.LongPress);
            Assert.False(page.GetVisualDescendants().OfType<SettingsExpander>()
                .Single(c => Equals(c.Header, "长按判定时间")).IsVisible);
            toggles.Single(t => AutomationProperties.GetName(t) == "长按选择人数").IsChecked = true;
            page = host.OpenMain();
            Dispatcher.UIThread.RunJobs();
            ComboBox Option(string label) => page.GetVisualDescendants().OfType<ComboBox>()
                .Single(b => AutomationProperties.GetName(b) == label);
            Option("抽取方式").SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0, Option("公平抽取策略").SelectedIndex);
            Option("抽取模式").SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();
            Assert.False(page.GetVisualDescendants().OfType<SettingsExpander>()
                .Single(c => Equals(c.Header, "名单管理")).IsEffectivelyVisible);
            await Task.Delay(300);
            if (count == 6) Capture(window, "linked");
        }
        finally { }
        return true;
    }, CancellationToken.None);

    [Theory]
    [InlineData(460)]
    [InlineData(830)]
    [InlineData(1260)]
    public Task SettingsAndRosterShareTheActualPageInsets(int width) => Session.Value.Dispatch(async () =>
    {
        Theme();
        using var controller = Local();
        using var host = new SettingsTestHost(controller, width, 720);
        var window = host.Window;
        Control page = host.OpenMain();
        Dispatcher.UIThread.RunJobs();
        async Task CheckPage(bool roster = false)
        {
            await Task.Delay(200);
            page = host.Page;
            var body = Assert.Single(page.GetVisualDescendants().OfType<Panel>(), p => p.Classes.Contains("page-container"));
            var origin = body.TranslatePoint(default, window)!.Value;
            Assert.Equal(new Thickness(12, 12, 18, 12), body.Margin);
            Assert.Equal(Math.Min(960, width - 30), body.Bounds.Width);
            Assert.Equal(12 + Math.Max(0, width - 990) / 2, origin.X);
            Assert.Equal(12, origin.Y);
            if (roster)
            {
                Assert.Equal(12, window.Height - origin.Y - body.Bounds.Height);
                var bar = Assert.Single(body.GetVisualDescendants().OfType<CommandBar>());
                var table = Assert.Single(body.GetVisualDescendants().OfType<DataGrid>());
                var tools = Assert.IsType<Border>(bar.Parent);
                var frame = Assert.IsType<Border>(table.Parent!.Parent);
                Assert.Equal(8, frame.Bounds.Top - tools.Bounds.Bottom);
                Assert.Equal(tools.Bounds.Width, frame.Bounds.Width);
                if (width == 1260) Capture(window, "wide-roster");
            }
            else
            {
                Assert.Equal(4, Assert.IsType<StackPanel>(body).Spacing);
                Assert.All(body.GetVisualDescendants().OfType<ToggleSwitch>(), toggle =>
                {
                    Assert.Equal("", toggle.OnContent);
                    Assert.Equal("", toggle.OffContent);
                });
            }
        }
        try
        {
            await CheckPage();
            Click(page, "名单管理");
            await CheckPage(true);
            page = host.OpenMain();
            Dispatcher.UIThread.RunJobs();
            Click(page, "悬浮窗管理");
            await CheckPage();
            Assert.Equal(50, controller.Settings.HoldMilliseconds);
            if (width == 460) Capture(window, "compact-floating");
        }
        finally { }
        return true;
    }, CancellationToken.None);

    [Fact]
    public Task FloatOptionsUpdateIndependentlyAndSurviveReload() => Session.Value.Dispatch(async () =>
    {
        Theme();
        var link = new Link();
        using var controller = new FlashController(new RosterStore(_directory), link, _directory);
        controller.Start();
        using var host = new SettingsTestHost(controller, 830, 768);
        var window = host.Window;
        var main = host.OpenMain();
        Dispatcher.UIThread.RunJobs();
        T Find<T>(string title) where T : Control => host.Page.GetVisualDescendants().OfType<T>()
            .Single(t => AutomationProperties.GetName(t) == title);
        try
        {
            Click(main, "悬浮窗管理");
            await Task.Delay(250);
            var page = host.Page;
            Assert.IsType<FloatingSettingsPage>(host.Current);
            var scroll = Assert.IsType<ScrollViewer>(((ContentControl)page).Content);
            var interaction = page.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "移动与贴边");
            scroll.Offset = new Vector(0, interaction.TranslatePoint(default, scroll)!.Value.Y - 12);
            await Task.Delay(250);
            Capture(window, "floating-interaction");
            var focus = Find<ToggleSwitch>("无焦点模式");
            Assert.Equal(OperatingSystem.IsWindows(), focus.IsEffectivelyVisible);
            Assert.True(focus.IsChecked);
            focus.IsChecked = false;
            Assert.False(new RosterStore(_directory).Settings.DoNotStealFocus);
            Find<ComboBox>("悬浮窗置顶模式").SelectedIndex = 0;
            Assert.False(controller.Settings.Topmost);
            focus.IsChecked = true;
            var size = Find<Slider>("控件尺寸");
            Assert.Equal((32d, 160d, 8d), (size.Minimum, size.Maximum, size.TickFrequency));
            Assert.Equal(260, size.Bounds.Width);
            size.Value = 88;
            Find<Slider>("长按判定时间").Value = 950;
            scroll.ScrollToEnd();
            await Task.Delay(250);
            Capture(window, "floating-dock");
            var delay = Find<NumericUpDown>("自动收纳延迟");
            delay.Value = 0;
            Assert.False(controller.Settings.CanCollapse);
            Assert.Single(page.GetVisualDescendants().OfType<FlashFace>(), f => f.IsVisible);
            delay.Value = 60;
            Assert.True(controller.Settings.CanCollapse);
            Find<Slider>("收纳手柄尺寸").Value = 48;
            Find<TextBox>("手柄文字").Text = "⚡选";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(2, page.GetVisualDescendants().OfType<FlashFace>().Count(f => f.IsVisible));
            Assert.Contains(page.GetVisualDescendants().OfType<FlashFace>(), f => f.Button.Content is TextBlock { Text: "选" });
            Find<ComboBox>("收纳手柄样式").SelectedIndex = 2;
            Assert.False(page.GetVisualDescendants().OfType<SettingsExpander>().Single(c => Equals(c.Header, "手柄文字")).IsVisible);
            var saved = new RosterStore(_directory).Settings;
            Assert.Equal((true, false, 88, 950, 48, 60, "选"), (saved.DoNotStealFocus, saved.Topmost, saved.Size,
                saved.HoldMilliseconds, saved.DockSize, saved.CollapseSeconds, saved.DockText));
            Assert.Equal(1, link.Probes);
        }
        finally { }
        return true;
    }, CancellationToken.None);

    [Fact]
    public Task NarrowRosterOnlyShowsEnableCheckboxAndPreservesEdits() => Session.Value.Dispatch(async () =>
    {
        Theme();
        using var controller = Local();
        using var host = new SettingsTestHost(controller, 460, 540, ThemeVariant.Dark);
        var window = host.Window;
        Control page = host.OpenMain();
        try
        {
            await Task.Delay(300);
            Capture(window, "compact");
            Click(page, "名单管理");
            await Task.Delay(300);
            Capture(window, "compact-roster");
            page = host.Page;
            Assert.IsType<RosterSettingsPage>(host.Current);
            var grid = page.GetVisualDescendants().OfType<DataGrid>().Single();
            var search = page.GetVisualDescendants().OfType<TextBox>().Single(t => t.Watermark?.Contains("搜索") == true);
            search.Text = "二组";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(3, grid.CollectionView.Cast<Member>().Count());
            Assert.Equal(DataGridSelectionMode.Single, grid.SelectionMode);
            Assert.Equal(new[] { "启用", "序号/编号", "名称", "性别", "分组", "标签", "操作" },
                grid.Columns.Select(c => (string)c.Header!).ToArray());
            var enabled = grid.GetVisualDescendants().OfType<CheckBox>().Where(c => c.IsEffectivelyVisible).ToArray();
            Assert.Equal(3, enabled.Length);
            Assert.All(enabled, c => Assert.StartsWith("启用 ", AutomationProperties.GetName(c)));
            enabled.Single(c => AutomationProperties.GetName(c) == "启用 同学4").IsChecked = false;
            search.Text = "";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("同学4", Assert.Single(grid.CollectionView.Cast<Member>(), m => !m.Enabled).Name);
            grid.SelectedIndex = 0;
            grid.CurrentColumn = grid.Columns.Single(c => Equals(c.Header, "名称"));
            grid.Focus();
            Assert.True(grid.BeginEdit());
            Dispatcher.UIThread.RunJobs();
            grid.GetVisualDescendants().OfType<TextBox>().Single().Text = "小林";
            Assert.True(grid.CommitEdit());
            Assert.Equal("小林", grid.CollectionView.Cast<Member>().First().Name);
            Click(page, "默认名单");
            await Task.Delay(300);
            Capture(window, "compact-lists");
            Click(page, "新增名单");
            await Task.Delay(300);
            var input = window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Watermark == "请输入名单名称");
            Assert.Equal("默认名单 2", input.Text);
            input.Text = "默认名单";
            Assert.False(window.GetVisualDescendants().OfType<ContentDialog>().Single().IsPrimaryButtonEnabled);
            input.Text = "临时名单";
            Click(page, "公平抽取");
            await Task.Delay(300);
            Capture(window, "new-list");
            Click(page, "新增");
            await Task.Delay(350);
            Assert.Empty(grid.CollectionView.Cast<Member>());
            var handles = window.GetVisualDescendants().OfType<RosterDragHandle>().Where(h => h.IsEffectivelyVisible).OrderBy(h => h.TranslatePoint(default, window)!.Value.Y).ToArray();
            Assert.Equal(2, handles.Length);
            var from = handles[1].TranslatePoint(new Point(18, 20), window)!.Value;
            var to = handles[0].TranslatePoint(new Point(18, 20), window)!.Value;
            window.MouseDown(from, MouseButton.Left);
            window.MouseMove(to);
            window.MouseUp(to, MouseButton.Left);
            await Task.Delay(300);
            Capture(window, "sorted-lists");
            window.MouseDown(new Point(16, 160), MouseButton.Left);
            window.MouseUp(new Point(16, 160), MouseButton.Left);
            await Task.Delay(250);
            Click(page, "保存并使用");
            Dispatcher.UIThread.RunJobs();
            Assert.IsType<QuickDrawSettings>(host.Current);
            Assert.Equal("classisland://app/settings/SecRandom.CI.quick", host.Navigations.Last().ToString());
            var saved = new RosterStore(_directory);
            Assert.Equal("临时名单", saved.Active.Name);
            Assert.Equal(SecRandom.Integration.DrawMode.Fair, saved.ActiveMode);
            Assert.Null(saved.Lists[1].Mode);
            Assert.Equal(saved.Lists[0].Id, saved.Active.Id);
            Assert.Equal("小林", saved.Lists[1].Rows[0].Name);
            Assert.False(saved.Lists[1].Rows[3].Enabled);
        }
        finally { }
        return true;
    }, CancellationToken.None);

    [Fact]
    public Task ImportPromptsForDuplicateNamesAndConflictsOnlyWhenNeeded() => Session.Value.Dispatch(async () =>
    {
        Theme();
        var list = new MemberList { Rows = [new Member { Number = "01", Name = "原成员" }] };
        ImportPlan? saved = null;
        var view = new ImportView(list, plan => saved = plan);
        var window = new Window { Content = view, Width = 400, Height = 650 };
        window.Show();
        T Find<T>(string name) where T : Control => window.GetVisualDescendants().OfType<T>()
            .Single(c => c.IsEffectivelyVisible && AutomationProperties.GetName(c) == name);
        async Task Choose(string button, string nextTitle)
        {
            Click(view, button);
            await Task.Delay(400);
            Assert.Equal(nextTitle, window.GetVisualDescendants().OfType<ContentDialog>().Single().Title);
            Assert.Null(saved);
        }
        try
        {
            Find<ComboBox>("选择导入方式").SelectedIndex = 4;
            Dispatcher.UIThread.RunJobs();
            var paste = view.GetVisualDescendants().OfType<TextBox>().Single(t => t.Watermark?.Contains("每行一个") == true);
            paste.Text = "小陈\n小陈";
            Click(view, "预览表格");
            Assert.Equal(0, Find<ComboBox>("表头行").SelectedIndex);
            Assert.Equal(1, Find<NumericUpDown>("起始行").Value);
            await Choose("导入", "发现重复名称");
            Capture(window, "duplicate-names");
            Click(view, "返回修改");
            await Task.Delay(350);
            Assert.Null(saved);
            await Choose("导入", "发现重复名称");
            await Choose("自动重命名", "覆盖当前名单");
            Click(view, "覆盖导入");
            await Task.Delay(350);
            Assert.Equal(["小陈", "小陈 (2)"], saved!.Rows.Select(m => m.Name).ToArray());
            saved = null;
            paste.Text = "学号\t姓名\n01\t更新后\n02\t新增";
            Click(view, "预览表格");
            await Choose("导入", "覆盖当前名单");
            await Choose("追加导入", "处理名单冲突");
            Find<ComboBox>("编号冲突").SelectedIndex = 2;
            Click(view, "导入");
            await Task.Delay(350);
            Assert.Equal(1, saved!.Updated);
            Assert.Equal(1, saved.Added);
            Assert.Equal(list.Rows.Single().RecordId, saved.Rows[0].RecordId);
            Assert.Equal("原成员", list.Rows.Single().Name);
        }
        finally { window.Close(); }
        return true;
    }, CancellationToken.None);

    [Fact]
    public Task SettingsCanEditAndImportWithoutOpeningMainWindow() => Session.Value.Dispatch(async () =>
    {
        Theme();
        using var controller = Local();
        controller.Store.Configure(controller.Settings with { HoldMilliseconds = 800 });
        await controller.RefreshAsync();
        using var host = new SettingsTestHost(controller, 830, 768);
        var window = host.Window;
        Control page = host.OpenMain();
        Dispatcher.UIThread.RunJobs();
        void Press(string label)
        {
            page = host.Page;
            Click(page, label);
        }
        // The host keeps the last drawer content alive after the drawer closes; only the open drawer is an active surface.
        bool IsStaleDrawerContent(Control c) => window.GetVisualDescendants().OfType<DrawerHost>().Any(d =>
            !d.IsDrawerOpen && d.DrawerContent is Control dc && (ReferenceEquals(c, dc) || dc.IsVisualAncestorOf(c)));
        IEnumerable<T> Controls<T>() where T : Control => window.GetVisualDescendants().OfType<T>().Where(c => c.IsEffectivelyVisible && !IsStaleDrawerContent(c));
        T Named<T>(string name) where T : Control => Controls<T>().Single(c => AutomationProperties.GetName(c) == name);
        try
        {
            Press("名单管理");
            await Task.Delay(300);
            page = host.Page;
            Assert.IsType<RosterSettingsPage>(host.Current);
            Capture(window, "roster");
            Press("默认名单");
            await Task.Delay(300);
            Capture(window, "lists");
            window.MouseDown(new Point(125, 152), MouseButton.Left);
            window.MouseUp(new Point(125, 152), MouseButton.Left);
            await Task.Delay(250);
            Press("导出名单");
            await Task.Delay(300);
            Capture(window, "export");
            var export = Named<ComboBox>("选择导出方式");
            Assert.Equal(4, export.ItemCount);
            export.SelectedIndex = 2;
            await Task.Delay(300);
            Capture(window, "offline-export");
            export.SelectedIndex = 3;
            Dispatcher.UIThread.RunJobs();
            Assert.Single(Controls<DeviceExportView>());
            export.SelectedIndex = 0;
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(Controls<DeviceExportView>());
            Press("取消");
            var grid = Controls<DataGrid>().Single();
            void Sort()
            {
                var header = Controls<DataGridColumnHeader>().Single(c => Equals(c.Content, "序号/编号"));
                var point = header.TranslatePoint(new Point(15, 15), window)!.Value;
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
            }
            Sort(); Sort();
            Assert.Equal("06", grid.CollectionView.Cast<Member>().First().Number);
            Sort();
            Press("编辑标签 同学1");
            await Task.Delay(300);
            Press("移除标签 组长");
            var tag = window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Watermark?.Contains("分隔标签") == true);
            tag.Text = "值日、组";
            Press("组长");
            tag.Text = "团员";
            await Task.Delay(200);
            Capture(window, "tags");
            Press("保存");
            await Task.Delay(350);
            Assert.Equal("组长", controller.Store.Active.Rows[0].Tags);
            Press("导入名单");
            await Task.Delay(300);
            Capture(window, "import");
            var mode = Named<ComboBox>("选择导入方式");
            Assert.Equal("Excel/CSV", mode.SelectedItem);
            mode.SelectedIndex = 2;
            await Task.Delay(220);
            Capture(window, "offline-import");
            mode.SelectedIndex = 0;
            Dispatcher.UIThread.RunJobs();
            mode.SelectedIndex = 3;
            await Task.Delay(200);
            Capture(window, "session");
            var session = Named<TextBox>("会话码");
            session.Text = "ab-12 c";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("AB12C", session.Text);
            mode.SelectedIndex = 4;
            Dispatcher.UIThread.RunJobs();
            var paste = Controls<TextBox>().Single(t => t.Watermark?.Contains("每行一个") == true);
            paste.Text = "学号\t姓名\t启用\n07\t甲\t是\n08\t乙\t否";
            Press("预览表格");
            await Task.Delay(300);
            var view = Controls<ImportView>().Single();
            var scroll = view.GetVisualDescendants().OfType<ScrollViewer>().First();
            scroll.Offset = new(0, 380);
            await Task.Delay(180);
            Capture(window, "region");
            scroll.ScrollToEnd();
            await Task.Delay(250);
            Capture(window, "mapping");
            var preview = Controls<ImportView>().Single().GetVisualDescendants().OfType<DataGrid>().Single();
            Assert.Equal(2, preview.CollectionView.Cast<Member>().Count());
            var raw = view.GetVisualDescendants().OfType<ListBox>().Single();
            raw.SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(2, Named<ComboBox>("表头行").SelectedIndex);
            Assert.False(Controls<Button>().Single(b => Equals(b.Content, "导入")).IsEnabled);
            Named<ComboBox>("表头行").SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();
            Named<ComboBox>("名称列").SelectedIndex = 1;
            Assert.Null(preview.ItemsSource);
            Assert.False(Controls<Button>().Single(b => Equals(b.Content, "导入")).IsEnabled);
            Named<ComboBox>("名称列").SelectedIndex = 2;
            Assert.Equal(6, preview.Columns.Count(c => c.IsVisible));
            Press("导入");
            await Task.Delay(300);
            Assert.Equal("覆盖当前名单", Controls<ContentDialog>().Single().Title);
            Press("取消");
            await Task.Delay(350);
            Press("导入");
            await Task.Delay(300);
            Press("追加导入");
            await Task.Delay(350);
            Assert.Equal(6, controller.Store.Active.Rows.Count);
            Assert.False(host.IsDrawerOpen, "drawer should close after import committed");
            Press("保存并使用");
            Dispatcher.UIThread.RunJobs();
            Assert.IsType<QuickDrawSettings>(host.Current);
            Assert.Equal(8, controller.Store.Active.Rows.Count);
            Assert.Equal(7, controller.Store.Active.Available);
            Assert.Equal("01", controller.Store.Active.Rows[0].Number);
            Assert.Equal("值日、组长、团员", controller.Store.Active.Rows[0].Tags);
            Press("名单管理");
            page = host.Page;
            await Task.Delay(200);
            Assert.DoesNotContain(Controls<CommandBarButton>(), b => b.Label == "批量操作");
            Press("批量标签");
            await Task.Delay(300);
            Assert.False(Controls<Button>().Single(b => Equals(b.Content, "清空选择")).IsEnabled);
            var filter = Controls<TextBox>().Single(t => t.Watermark == "搜索名称、编号、分组或标签");
            filter.Text = "二组";
            Press("全选匹配项");
            var tags = Controls<TextBox>().Single(t => t.Watermark?.Contains("分隔标签") == true);
            tags.Text = "全员";
            await Task.Delay(300);
            Capture(window, "batch-tags");
            Assert.Contains(Controls<TextBlock>(), t => t.Text == "匹配 3 项，已选 3 项，将修改 3 项");
            filter.Text = "";
            Press("全选匹配项");
            Press("保存");
            await Task.Delay(350);
            Assert.Equal(8, Controls<DataGrid>().Single().CollectionView.Cast<Member>().Count(m => m.Tags.Contains("全员")));
            Press("添加成员");
            await Task.Delay(300);
            Capture(window, "add");
            Assert.False(Controls<ContentDialog>().Single().IsPrimaryButtonEnabled);
            Named<TextBox>("名称").Text = "新成员";
            Press("添加成员");
            await Task.Delay(350);
            Assert.Equal(9, Controls<DataGrid>().Single().CollectionView.Cast<Member>().Count());
            Press("取消");
            Assert.DoesNotContain(controller.Store.Active.Rows, m => m.Tags.Contains("全员"));
            Assert.Equal(8, controller.Store.Active.Rows.Count);
        }
        finally { }
        return true;
    }, CancellationToken.None);

    [Theory]
    [InlineData(PointerType.Touch)]
    [InlineData(PointerType.Pen)]
    public Task TapWithoutMouseButtonsAndIgnoreShortRightClick(PointerType type) => Session.Value.Dispatch(async () =>
    {
        Theme();
        using var controller = Local();
        await controller.RefreshAsync();
        var window = new FlashWindow(controller);
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            window.MouseDown(new(28, 28), MouseButton.Right);
            window.MouseUp(new(28, 28), MouseButton.Right);
            Assert.Empty(controller.Store.History);
            var pointer = new Pointer(43, type, true);
            window.RaiseEvent(new PointerPressedEventArgs(window, pointer, window, new(28, 28), 0, new(), default, 1));
            Assert.Same(window, pointer.Captured);
            window.RaiseEvent(new PointerReleasedEventArgs(window, pointer, window, new(30, 28), 1, new(), default, MouseButton.Left));
            Assert.Single(controller.Store.History);
        }
        finally { window.Close(); }
        return true;
    }, CancellationToken.None);

    [Fact]
    public Task PromotedTouchFinishesTheSamePickerOnce() => Session.Value.Dispatch(async () =>
    {
        Theme();
        using var controller = Local();
        var notifications = new List<IReadOnlyList<string>>();
        controller.IslandResult += (names, _) => notifications.Add(names);
        await controller.RefreshAsync();
        var window = new FlashWindow(controller);
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var touch = new Pointer(44, PointerType.Touch, true);
            window.RaiseEvent(new PointerPressedEventArgs(window, touch, window, new(28, 28), 0, new(), default, 1));
            touch.Capture(null);
            window.MouseDown(new(28, 28), MouseButton.Right);
            await Task.Delay(170);
            var slider = window.GetVisualDescendants().OfType<QuickPickSlider>().Single();
            Assert.Equal(52, slider.RowHeight);
            var row = QuickDrawLongPressGesture.ResolveRowIndex(slider.RowCounts, 4);
            var point = new Point(45, 8 + QuickDrawLongPressGesture.ResolveRowCenterOffset(row, slider.RowHeight));
            window.MouseUp(point, MouseButton.Right);
            Assert.Equal(4, Assert.Single(controller.Store.History).MemberIds.Count);
            Assert.Equal(4, Assert.Single(notifications).Count);
        }
        finally { window.Close(); }
        return true;
    }, CancellationToken.None);

    [Fact]
    public Task PickerShowsInsufficientMembersAfterRestoringTheButton() => Session.Value.Dispatch(async () =>
    {
        Theme();
        using var controller = Local();
        var roster = controller.Store.Active.Copy();
        foreach (var member in roster.Rows.Skip(1)) member.Enabled = false;
        controller.Store.ReplaceLists([roster], roster.Id);
        await controller.RefreshAsync();
        var window = new FlashWindow(controller);
        window.Show();
        try
        {
            window.MouseDown(new(28, 28), MouseButton.Left);
            await Task.Delay(170);
            var slider = Assert.Single(window.GetVisualDescendants().OfType<QuickPickSlider>());
            var row = QuickDrawLongPressGesture.ResolveRowIndex(slider.RowCounts, 3);
            var point = new Point(45, 8 + QuickDrawLongPressGesture.ResolveRowCenterOffset(row, slider.RowHeight));
            window.MouseUp(point, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(controller.Store.History);
            var button = Assert.IsType<FlashFace>(window.Content).Button;
            Assert.True(ToolTip.GetIsOpen(button));
            Assert.Contains("只有 1 人", Assert.IsType<string>(ToolTip.GetTip(button)));
        }
        finally { window.Close(); }
        return true;
    }, CancellationToken.None);

    [Fact]
    public Task FirstTapOnDockOnlyExpandsAndLockedDragCannotDraw() => Session.Value.Dispatch(async () =>
    {
        Theme();
        using var controller = Local();
        controller.Configure(controller.Settings with { X = 0, CollapseSeconds = 1, Draggable = false, LongPress = false });
        var window = new FlashWindow(controller);
        window.Show();
        try
        {
            await Task.Delay(1250);
            Assert.Equal(40, window.Width);
            Capture(window, "dock");
            var dockPosition = window.Position;
            controller.Configure(controller.Settings with { DoNotStealFocus = false, Topmost = false });
            window.ApplySettings();
            Assert.True(window.ShowActivated);
            Assert.False(window.Topmost);
            Assert.Equal(40, window.Width);
            Assert.Equal(dockPosition, window.Position);
            controller.Configure(controller.Settings with { DoNotStealFocus = true, Topmost = true });
            window.ApplySettings();
            Assert.False(window.ShowActivated);
            Assert.True(window.Topmost);
            window.MouseDown(new(16, 16), MouseButton.Left);
            window.MouseUp(new(16, 16), MouseButton.Left);
            Assert.Equal(controller.Settings.Size + 12, window.Width);
            Assert.Empty(controller.Store.History);
            var position = window.Position;
            window.MouseDown(new(28, 28), MouseButton.Left);
            window.MouseMove(new(90, 28));
            window.MouseUp(new(90, 28), MouseButton.Left);
            Assert.Equal(position, window.Position);
            Assert.Empty(controller.Store.History);
            window.MouseDown(new(28, 28), MouseButton.Left);
            await Task.Delay(150);
            Assert.Empty(window.GetVisualDescendants().OfType<QuickPickSlider>());
            window.MouseUp(new(28, 28), MouseButton.Left);
            Assert.Single(controller.Store.History);
        }
        finally { window.Close(); }
        return true;
    }, CancellationToken.None);

    [Fact]
    public Task FloatAcceptsClickDragAndLongPress() => Session.Value.Dispatch(async () =>
    {
        Theme();
        using var controller = Local();
        var notifications = new List<IReadOnlyList<string>>();
        controller.IslandResult += (names, _) => notifications.Add(names);
        await controller.RefreshAsync();
        var window = new FlashWindow(controller);
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            Assert.False(window.ShowActivated);
            Capture(window, "button");
            window.RequestedThemeVariant = ThemeVariant.Dark;
            await Task.Delay(300);
            Capture(window, "button-dark");
            window.RequestedThemeVariant = ThemeVariant.Light;
            window.MouseDown(new(28, 28), MouseButton.Left);
            window.MouseUp(new(28, 28), MouseButton.Left);
            Assert.Single(controller.Store.History);
            window.MouseDown(new(28, 28), MouseButton.Left);
            window.MouseMove(new(90, 28));
            window.MouseUp(new(28, 28), MouseButton.Left);
            Assert.Single(controller.Store.History);
            await Task.Delay(330);
            window.MouseDown(new(28, 28), MouseButton.Left);
            await Task.Delay(150);
            var slider = window.GetVisualDescendants().OfType<QuickPickSlider>().Single();
            var orb = ((Canvas)window.Content!).Children.OfType<Border>().Last();
            var x = Canvas.GetLeft(orb);
            var row = QuickDrawLongPressGesture.ResolveRowIndex(slider.RowCounts, 3);
            var point = new Point(45, 8 + QuickDrawLongPressGesture.ResolveRowCenterOffset(row, slider.RowHeight));
            window.MouseMove(point);
            Assert.Equal(x, Canvas.GetLeft(orb));
            Capture(window, "slider");
            window.MouseUp(point, MouseButton.Left);
            Assert.Equal(2, controller.Store.History.Count);
            Assert.Equal(3, controller.Store.History.Last().MemberIds.Distinct().Count());
            Assert.Equal([1, 3], notifications.Select(n => n.Count));
            await Task.Delay(330);
            window.MouseDown(new(28, 28), MouseButton.Left);
            await Task.Delay(150);
            row = QuickDrawLongPressGesture.ResolveRowIndex(slider.RowCounts, 0);
            point = new Point(45, 8 + QuickDrawLongPressGesture.ResolveRowCenterOffset(row, slider.RowHeight));
            window.MouseMove(point);
            window.MouseUp(point, MouseButton.Left);
            Assert.Equal(2, controller.Store.History.Count);
        }
        finally { window.Close(); }
        return true;
    }, CancellationToken.None);
}
