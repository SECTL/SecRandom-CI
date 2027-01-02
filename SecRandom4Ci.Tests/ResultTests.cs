using System.Reflection;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SecRandom.Integration;
using SecRandom.Integration.Client;
using SecRandom4Ci.Models.Automations.Rules;
using SecRandom4Ci.Notifications;
using SecRandom4Ci.Rosters;
using SecRandom4Ci.Settings;
using Xunit;

namespace SecRandom4Ci.Tests;

public sealed partial class FlashTests
{
    private static QuickDrawResultGridPanel Cards(Window window) =>
        window.GetVisualDescendants().OfType<QuickDrawResultGridPanel>().Single();

    private static Border CardBorder(Control container) => container as Border
        ?? container.GetVisualChildren().OfType<Border>().FirstOrDefault()
        ?? (Border)((ContentPresenter)container).Child!;

    private static string[] Names(Window window) => Cards(window).Children
        .Select(c => Assert.IsType<TextBlock>(CardBorder(c).Child).Text!).ToArray();

    [Fact]
    public void ResultChannelsDefaultToIslandForOldOrInvalidPreferences()
    {
        foreach (var json in new[] { "{}", """{"Channels":0}""", """{"Channels":8}""" })
        {
            File.WriteAllText(Path.Combine(_directory, "settings.json"), json);
            var store = new RosterStore(_directory);
            Assert.Null(store.LoadError);
            Assert.Equal(ResultChannels.Island, store.Settings.Channels);
            Assert.Equal(3, store.Settings.ResultSeconds);
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public Task ResultChannelsShareOneCommittedDraw(bool island, bool floating) => Session.Value.Dispatch(async () =>
    {
        Theme();
        using var controller = Local();
        var list = controller.Store.Active.Copy();
        list.Rows = [new() { Name = "任　安" }, new() { Name = "林溪", Number = "01" }, new() { Name = "林溪", Number = "02" }];
        controller.Store.ReplaceLists([list], list.Id);
        var channels = (island ? ResultChannels.Island : 0) | (floating ? ResultChannels.Floating : 0);
        controller.Configure(controller.Settings with { Channels = channels, ShowFloat = false });
        var notifications = new List<IReadOnlyList<string>>();
        controller.IslandResult += (names, _) => notifications.Add(names);
        controller.Start();
        await controller.DrawAsync(3);
        Dispatcher.UIThread.RunJobs();
        var history = Assert.Single(new RosterStore(_directory).History);
        var expected = history.MemberIds.Select(id => list.Rows.Single(r => r.RecordId == id))
            .Select(r => r.Number == "" ? r.Name : $"{r.Name}（{r.Number}）").ToArray();
        Assert.Equal(3, expected.Length);
        if (island) Assert.Equal(expected, Assert.Single(notifications));
        else Assert.Empty(notifications);
        if (floating)
        {
            var window = Assert.IsType<DrawResultWindow>(controller.ResultWindow);
            Assert.True(window.IsVisible);
            Assert.False(window.ShowActivated);
            Assert.True(window.Topmost);
            Assert.Equal(expected, Names(window));
            controller.Configure(controller.Settings with { Channels = ResultChannels.Island });
            Assert.False(window.IsVisible);
        }
        Assert.Null(controller.ResultWindow);
        return true;
    }, CancellationToken.None);

    [Fact]
    public Task ResultChannelsIsolateFailuresAndResetOnNextRound() => Session.Value.Dispatch(async () =>
    {
        Theme();
        using var controller = Local();
        controller.IslandResult += (_, _) => throw new InvalidOperationException();
        controller.Configure(controller.Settings with { Channels = ResultChannels.Floating | ResultChannels.Island, ResultSeconds = 0 });
        await controller.RefreshAsync();
        await controller.DrawAsync(1);
        var window = Assert.IsType<DrawResultWindow>(controller.ResultWindow);
        Assert.True(controller.Status.Ready);
        await Task.Delay(340);
        await controller.DrawAsync(4);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(window, controller.ResultWindow);
        Assert.Equal(4, Names(window).Length);
        Assert.Equal(2, controller.Store.History.Count);
        Assert.False(window.GetVisualDescendants().OfType<EdgeCountdownRing>().Single().IsVisible);
        var point = new Point(window.Bounds.Width / 2, window.Bounds.Height / 2);
        for (var i = 0; i < 3; i++)
        {
            Assert.True(window.IsVisible);
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
        }
        Assert.Null(controller.ResultWindow);
        return true;
    }, CancellationToken.None);

    [Fact]
    public Task ResultChannelsReceiveLinkedNamesWithoutHidingOrDrawingAgain() => Session.Value.Dispatch(async () =>
    {
        Theme();
        var host = new IntegrationHostManifest("SecRandom", Guid.NewGuid().ToString("N"), Environment.ProcessId,
            "test-host", IntegrationProtocol.ProtocolName);
        await File.WriteAllTextAsync(Path.Combine(_directory, "host.json"), JsonSerializer.Serialize(host, IntegrationJson.Options));
        var store = new RosterStore(Path.Combine(_directory, "plugin"));
        store.Configure(new Preferences { ShowFloat = false, Channels = ResultChannels.Island | ResultChannels.Floating });
        var link = new Link();
        using var controller = new FlashController(store, link, _directory);
        var notifications = new List<IReadOnlyList<string>>();
        ResultAnimation? received = null;
        controller.IslandResult += (names, animation) => { notifications.Add(names); received = animation; };
        controller.Start();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!controller.Status.Ready) await Task.Delay(20, timeout.Token);
        Assert.Empty(controller.LinkageStatus);
        var key = typeof(NotificationReceiver).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(a => a.Key == "SecRandomIntegrationPublicKey").Value;
        var manifest = Assert.Single(new IntegrationDiscovery(_directory, key).Discover());
        var result = new DrawResult("round", "class", null, [new("1", "林　海"), new("2", "陈星")], DateTimeOffset.UtcNow, "id");
        var reply = await new IntegrationIpcClient().CallAsync(manifest.Endpoint, "notification.result", result, timeout.Token);
        Assert.True(Assert.IsType<JsonElement>(reply.Result).GetProperty("accepted").GetBoolean());
        Assert.Equal(["林　海", "陈星"], Assert.Single(notifications));
        Assert.Equal(Assert.Single(notifications), Names(controller.ResultWindow!));
        Assert.Null(received);
        Assert.Equal(["林　海", "陈星"], controller.Results.People());

        // Exercise the published SDK receiver, including the optional extension on the wire.
        string[] numbers = ["-12", "0", "37"];
        var frame = new
        {
            round_id = "n", roster_id = ":numbers", mode = 0, at = DateTimeOffset.UtcNow, idempotency_key = "n",
            members = numbers.Select(n => new RosterMember(n, n)), animation = new { duration_ms = 900, number_draw = true }
        };
        reply = await new IntegrationIpcClient().CallAsync(manifest.Endpoint, "notification.result", frame, timeout.Token);
        Assert.True(Assert.IsType<JsonElement>(reply.Result).GetProperty("accepted").GetBoolean());
        Assert.Equal(2, notifications.Count);
        Assert.Equal(numbers, notifications[1]);
        Assert.Equal(["林　海", "陈星"], controller.Results.People());
        Assert.Equal(new ResultAnimation(900, true), received);
        var floating = Assert.IsType<DrawResultWindow>(controller.ResultWindow);
        Assert.NotEqual(numbers, Names(floating));
        var mask = FlashNotification.CreateRequest(notifications[1], received).MaskContent;
        Assert.Equal(TimeSpan.FromMilliseconds(5900), mask.Duration);
        var island = new Window { Width = 340, Height = 46, Content = new Border
        {
            Classes = { "primaryColorZone" }, Padding = new(12, 0), Child = Assert.IsType<FlashNotificationView>(mask.Content)
        }};
        island.Show();
        try
        {
            var labels = island.GetVisualDescendants().OfType<TextBlock>().TakeLast(3).ToArray();
            Assert.Equal(3, labels.Length);
            Assert.StartsWith("-", labels[0].Text);
            Assert.All(labels, l => Assert.NotNull(l.RenderTransform));
            await Task.Delay(180);
            Capture(island, "numbers-rolling");
            await Task.Delay(900);
            Capture(island, "numbers-final");
            Capture(floating, "numbers-floating");
            Assert.Equal(numbers, labels.Select(l => l.Text));
            Assert.All(labels, l => Assert.Null(l.RenderTransform));
            Assert.Equal(numbers, Names(floating));
        }
        finally { island.Close(); }

        // A disabled quick button must not disconnect other authorized result channels.
        link.Status = new(false, "已禁用", "未启用闪抽") { CanReceiveResults = true };
        await controller.RefreshAsync();
        await controller.DrawAsync(1);
        Assert.False(controller.Status.Ready);
        var triggered = 0;
        controller.Results.Completed += () => triggered++;
        var rollCall = new
        {
            round_id = "r2", roster_id = "class", draw_channel = "roll_call", at = DateTimeOffset.UtcNow,
            idempotency_key = "r2", members = new[] { new RosterMember("3", "小林", Group: "二组") }
        };
        reply = await new IntegrationIpcClient().CallAsync(manifest.Endpoint, "notification.result", rollCall, timeout.Token);
        Assert.True(Assert.IsType<JsonElement>(reply.Result).GetProperty("accepted").GetBoolean());
        Assert.Equal(1, triggered);
        Assert.True(controller.Results.Matches(new LastCalledPersonRuleSettings { OnQuickDraw = false, PersonName = "小林" }));
        Assert.False(controller.Results.Matches(new LastCalledPersonRuleSettings { OnRollCall = false, PersonName = "小林" }));
        Assert.Equal(["二组-小林"], controller.Results.People());
        Assert.Empty(store.History);
        Assert.Equal(0, link.Calls);
        controller.Configure(store.Settings with { Linked = false });
        Assert.Null(controller.ResultWindow);
        // Repeatedly opening the manifest with Discover can block the SDK's File.Delete on Windows.
        while (Directory.EnumerateFiles(_directory, "*.json").Any(path => Path.GetFileName(path) != "host.json"))
            await Task.Delay(20, timeout.Token);
        Assert.Empty(new IntegrationDiscovery(_directory, key).Discover());
        return true;
    }, CancellationToken.None);

    [Fact]
    public Task ResultAnimationEndsOnDetachAndDoesNotOverwriteTheNextRound() => Session.Value.Dispatch(async () =>
    {
        Theme();
        var window = new DrawResultWindow();
        try
        {
            string[] names = ["林安", "林安", "余雪"];
            window.Present(names, 0, new ResultAnimation(250, false));
            var original = Cards(window).Children.Select(c => (TextBlock)CardBorder(c).Child!).ToArray();
            Assert.All(original, label => Assert.Contains("●", label.Text));
            window.Present(["下一轮"], 0);
            var newLabels = Cards(window).Children.Select(c => (TextBlock)CardBorder(c).Child!).ToArray();
            Assert.NotSame(original[0], newLabels[0]);
            Assert.All(original, label => Assert.False(label.IsAttachedToVisualTree()));
            Assert.All(original, label => Assert.Null(label.RenderTransform));
            Assert.Equal(["下一轮"], Names(window));
            await Task.Delay(310);
            Assert.Equal(["下一轮"], Names(window));
            Assert.All(original, label => Assert.Null(label.RenderTransform));
            window.Present(names, 0, new ResultAnimation(0, false));
            Assert.Equal(names, Names(window));
            Assert.Equal(TimeSpan.FromSeconds(3), new ResultAnimation(int.MaxValue, true).Duration);
        }
        finally { window.Close(); }
        return true;
    }, CancellationToken.None);

    [Fact]
    public Task ResultPickerKeepsMenuOpenAndPersistsBothChannels() => Session.Value.Dispatch(async () =>
    {
        Theme();
        using var controller = Local();
        using var host = new SettingsTestHost(controller, 830, 750);
        var window = host.Window;
        Control page = host.OpenMain();
        try
        {
            await Task.Delay(150);
            var picker = page.GetVisualDescendants().OfType<DropDownButton>().Single(b => AutomationProperties.GetName(b) == "通知渠道");
            var duration = page.GetVisualDescendants().OfType<FluentAvalonia.UI.Controls.SettingsExpander>()
                .Single(b => Equals(b.Header, "浮窗通知时长"));
            Assert.False(duration.IsVisible);
            picker.BringIntoView();
            window.UpdateLayout();
            var point = picker.TranslatePoint(new Point(picker.Bounds.Width / 2, picker.Bounds.Height / 2), window)!.Value;
            window.MouseMove(point);
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            await Task.Delay(200);
            var flyout = Assert.IsType<Flyout>(picker.Flyout);
            Assert.True(flyout.IsOpen);
            var boxes = Assert.IsType<StackPanel>(flyout.Content).Children.Cast<CheckBox>().ToArray();
            Assert.False(boxes[0].IsEnabled);
            boxes[1].IsChecked = true;
            Assert.True(flyout.IsOpen);
            Dispatcher.UIThread.RunJobs();
            var seconds = Assert.IsType<NumericUpDown>(duration.Footer);
            Assert.True(seconds.IsEffectivelyVisible);
            Assert.Equal("岛上提醒、浮窗通知", picker.Content);
            await Task.Delay(200);
            Capture(window, "channels-open");
            boxes[0].IsChecked = false;
            Assert.False(boxes[1].IsEnabled);
            Assert.Equal(ResultChannels.Floating, new RosterStore(_directory).Settings.Channels);
            boxes[0].IsChecked = true;
            flyout.Hide();
            await Task.Delay(200);
            Capture(window, "channels");
            seconds.Value = 0;
            var saved = new RosterStore(_directory).Settings;
            Assert.Equal(ResultChannels.Island | ResultChannels.Floating, saved.Channels);
            Assert.Equal(0, saved.ResultSeconds);
            Assert.Empty(controller.Store.History);
        }
        finally { }
        return true;
    }, CancellationToken.None);

    [Fact]
    public Task ResultCardsFitAndCountdownRestarts() => Session.Value.Dispatch(async () =>
    {
        Theme();
        var window = new DrawResultWindow();
        string[] names = ["林沐阳", "沈知夏", "江予安", "苏禾", "陆子墨"];
        try
        {
            window.Present(names[..1], 3);
            await Task.Delay(200);
            Capture(window, "result-one");
            window.Present(names[..4], 3);
            await Task.Delay(250);
            Capture(window, "result-four");
            var cards = Cards(window).Children;
            Border Card(int index) => CardBorder((Control)cards[index]);
            Control Cell(int index) => (Control)cards[index];
            Assert.Equal(Cell(0).Bounds.Top, Cell(1).Bounds.Top);
            Assert.Equal(Cell(0).Bounds.Left, Cell(2).Bounds.Left);
            Assert.True(Cell(0).Bounds.Bottom <= Cell(2).Bounds.Top);
            window.Present(names, 1);
            await Task.Delay(300);
            Capture(window, "result-five");
            Assert.True(Cell(3).Bounds.Left > Cell(0).Bounds.Left);
            Assert.Equal(Cell(0).Bounds.Left + Cell(2).Bounds.Right, Cell(3).Bounds.Left + Cell(4).Bounds.Right, 1);
            window.RequestedThemeVariant = ThemeVariant.Dark;
            await Task.Delay(300);
            Capture(window, "result-dark");
            window.Present(["欧阳晴川（20260518）", "林沐阳"], 1);
            await Task.Delay(550);
            Assert.True(window.IsVisible);
            Capture(window, "result-long");
            var longName = Assert.IsType<TextBlock>(Card(0).Child);
            Assert.Equal(2, longName.TextLayout.TextLines.Count);
            await Task.Delay(650);
            Assert.False(window.IsVisible);
        }
        finally { if (window.IsVisible) window.Close(); }
        return true;
    }, CancellationToken.None);

    [Fact]
    public Task ResultIslandFitsSingleMultipleAndNarrowHosts() => Session.Value.Dispatch(() =>
    {
        Theme();
        string[] names = ["林沐阳", "沈知夏", "江予安", "苏禾", "陆子墨"];
        static Border Mask(string[] names, double maxWidth)
        {
            var request = FlashNotification.CreateRequest(names);
            Assert.Equal(TimeSpan.FromSeconds(5), request.MaskContent.Duration);
            Assert.False(request.MaskContent.IsSpeechEnabled);
            return new Border { Classes = { "primaryColorZone" }, Padding = new(12, 0), Height = 40,
                CornerRadius = new(10), MaxWidth = maxWidth, HorizontalAlignment = HorizontalAlignment.Center,
                Child = Assert.IsType<FlashNotificationView>(request.MaskContent.Content) };
        }
        var panel = new StackPanel { Spacing = 16, Margin = new(16), Children =
            { Mask(names[..1], 540), Mask(names, 540), Mask(names, 320) } };
        var window = new Window { Content = panel, Width = 572, Height = 184, Background = Brushes.Transparent };
        window.Show();
        try
        {
            Capture(window, "island");
            foreach (var mask in panel.Children.Cast<Border>())
            {
                Assert.True(mask.Bounds.Width <= mask.MaxWidth);
                Assert.True(mask.Child!.Bounds.Height <= 40);
            }
        }
        finally { window.Close(); }
    }, CancellationToken.None);
}
