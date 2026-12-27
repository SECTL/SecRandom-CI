using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Icons;
using FluentAvalonia.UI.Controls;
using SecRandom.Integration;
using SecRandom4Ci.Floating;
using SecRandom4Ci.Rosters;
using static SecRandom4Ci.Settings.Ui;

namespace SecRandom4Ci.Settings;

[SettingsPageInfo("SecRandom.CI.quick", "SecRandom 抽取", FluentIcons.PeopleRegular, FluentIcons.PeopleFilled)]
public sealed class QuickDrawSettings : SettingsPageBase
{
    private readonly FlashController _controller;
    private FlashFace? _preview, _handle;
    private readonly InfoBar _error = new() { Severity = InfoBarSeverity.Error, IsClosable = false };
    private SettingsExpander? _status;

    public QuickDrawSettings(FlashController controller)
    {
        _controller = controller;
        AttachedToVisualTree += (_, _) => { _controller.Changed += Refresh; Refresh(); };
        DetachedFromVisualTree += (_, _) => _controller.Changed -= Refresh;
        Home();
    }

    private void Refresh()
    {
        var s = _controller.Settings;
        var state = _controller.Status;
        if (_status != null)
        {
            var status = state.Ready && state.Label == "抽取" ? "已连接到 SecRandom" : state.Label;
            _status.Description = string.Join("\n", new[] { status, state.Ready && state.Label == "抽取" ? null : state.Hint,
                _controller.LinkageStatus }.Where(text => !string.IsNullOrWhiteSpace(text)));
        }
        if (_preview == null || _handle == null) return;
        _preview.Apply(s);
        _handle.Apply(s, true);
        _handle.IsVisible = s.CanCollapse;
    }

    private void Change(Func<Preferences, Preferences> update, bool rebuild = false)
    {
        try
        {
            _controller.Configure(update(_controller.Settings));
            _error.IsOpen = _controller.Store.LoadError != null;
            if (rebuild) Home();
        }
        catch (Exception ex)
        {
            if (_preview != null) Floating(); else Home();
            _error.Message = ex.Message;
            _error.IsOpen = true;
        }
    }

    private static ToggleSwitch Switch(bool initial, Action<bool> update)
    {
        var toggle = new ToggleSwitch { IsChecked = initial, OnContent = "", OffContent = "" };
        toggle.IsCheckedChanged += (_, _) => update(toggle.IsChecked == true);
        return toggle;
    }

    private static NumericUpDown Number(int value, int min, int max, int step, Action<int> update)
    {
        var input = new NumericUpDown { Minimum = min, Maximum = max, Increment = step, Value = value,
            FormatString = "0", MinWidth = 128, ClipValueToMinMax = true };
        input.ValueChanged += (_, _) => { if (input.Value is { } n && (int)n != value) { value = (int)n; update(value); } };
        return input;
    }

    private void ShowPage(params Control[] items)
    {
        if (_error.Parent is Panel previous) previous.Children.Remove(_error);
        _error.Message = _controller.Store.LoadError;
        _error.IsOpen = _controller.Store.LoadError != null;
        var body = PageContainer(new StackPanel());
        body.Classes.Add("settings");
        body.Children.Add(_error);
        foreach (var item in items) body.Children.Add(item);
        Content = Scroll(body);
        Refresh();
    }

    private void Home()
    {
        _preview = _handle = null;
        var s = _controller.Settings;
        var store = _controller.Store;
        var items = new List<Control>
        {
            Section(FluentIcons.PeopleFilled, "抽取设置"),
            Setting(FluentIcons.PeopleFilled, "抽取模式", s.Linked ? "使用 SecRandom 的名单和抽取规则" : "使用插件中的名单和抽取规则",
                Options(["独立抽取", "联动 SecRandom"], s.Linked ? 1 : 0,
                    i => Change(p => p with { Linked = i == 1 }, true), 182))
        };
        if (s.Linked)
        {
            _status = Setting(FluentIcons.PlugConnectedFilled, "连接状态", null,
                ActionButton("刷新状态", async () => await _controller.RefreshAsync()));
            items.Add(_status);
            items.Add(Setting(FluentIcons.LinkFilled, "显示插件浮窗时临时隐藏本体浮窗", "需先在 SecRandom 的第三方联动中配对并授权",
                Switch(s.HideHostFloat, v => Change(p => p with { HideHostFloat = v }))));
        }
        else
        {
            void ChangeRule(MemberList edited) => Change(p =>
            {
                store.ReplaceLists(store.Lists.Select(list => list.Id == edited.Id ? edited : list), edited.Id);
                return p;
            }, true);
            var lists = store.Lists.ToList();
            items.Add(Setting(FluentIcons.PeopleListFilled, "当前名单", "选择独立抽取使用的成员名单",
                Options(lists.Select(l => l.Name), lists.IndexOf(store.Active), i => Change(p =>
                {
                    store.ReplaceLists(lists, lists[i].Id);
                    return p;
                }, true), 182)));
            items.Add(Setting(FluentIcons.TargetFilled, "抽取方式", "公平抽取会参考本地抽取记录",
                Options(["随机抽取", "公平抽取"], (int)store.ActiveMode, i => ChangeRule(store.Active with { Mode = (DrawMode)i }), 182)));
            if (store.ActiveMode == DrawMode.Fair)
                items.Add(Setting(FluentIcons.ArrowSortFilled, "公平抽取策略", null,
                    Options(["均匀优先", "随机优先"], (int)store.ActiveStrategy, i => ChangeRule(store.Active with { Strategy = (FairDrawStrategy)i }), 182)));
            _status = null;
            items.Add(Navigate(FluentIcons.PeopleFilled, "名单管理", "新建、编辑、导入或导出成员名单",
                () => Content = new RosterEditor(_controller, Home)));
        }
        var duration = Setting(FluentIcons.TimerFilled, "浮窗通知时长", "单位为秒，设为 0 时需连续点击 3 次关闭",
            Number(s.ResultSeconds, 0, 60, 1, v => Change(p => p with { ResultSeconds = v })));
        items.Add(Setting(FluentIcons.AlertFilled, "通知渠道", s.Linked
            ? "请先在 SecRandom 中配对插件，并在通知设置中勾选它" : "可同时选择岛上提醒和浮窗通知", ChannelPicker(duration)));
        items.Add(duration);
        items.Add(Divider());
        items.Add(Section(FluentIcons.WindowFilled, "悬浮窗"));
        items.Add(Setting(FluentIcons.WindowFilled, "显示抽取浮窗", "单击浮窗抽取 1 人，可在悬浮窗管理中设置长按选人",
            Switch(s.ShowFloat, v => Change(p => p with { ShowFloat = v }))));
        items.Add(Navigate(FluentIcons.WindowSettingsFilled, "悬浮窗管理", OperatingSystem.IsWindows()
            ? "调整显示样式、无焦点模式和贴边收纳" : "调整显示样式、长按选人和贴边收纳", Floating));
        var credit = Hint("抽取功能由 SecRandom 集成 SDK 提供");
        credit.Margin = new(0, 8, 0, 0);
        items.Add(credit);
        ShowPage(items.ToArray());
    }

    private DropDownButton ChannelPicker(Control duration)
    {
        var island = new CheckBox { Content = "ClassIsland 岛上提醒" };
        var floating = new CheckBox { Content = "SecRandom 浮窗通知" };
        var picker = new DropDownButton
        {
            Width = 182, HorizontalContentAlignment = HorizontalAlignment.Left,
            Flyout = new Flyout { Content = Column(island, floating) }
        };
        void RefreshPicker()
        {
            var channels = _controller.Settings.Channels;
            island.IsChecked = channels.HasFlag(ResultChannels.Island);
            floating.IsChecked = duration.IsVisible = channels.HasFlag(ResultChannels.Floating);
            island.IsEnabled = channels != ResultChannels.Island;
            floating.IsEnabled = channels != ResultChannels.Floating;
            picker.Content = channels switch
            {
                ResultChannels.Island => "ClassIsland 岛上提醒",
                ResultChannels.Floating => "SecRandom 浮窗通知",
                _ => "岛上提醒、浮窗通知"
            };
        }
        void Select(object? sender, EventArgs args)
        {
            var selected = (island.IsChecked == true ? ResultChannels.Island : 0)
                | (floating.IsChecked == true ? ResultChannels.Floating : 0);
            if (selected != 0) Change(p => p with { Channels = selected });
            RefreshPicker();
        }
        RefreshPicker();
        island.IsCheckedChanged += Select;
        floating.IsCheckedChanged += Select;
        return picker;
    }

    private static SettingsExpander SliderCard(string icon, string title, string description, int value,
        int min, int max, int step, string unit, Action<int> update)
    {
        var slider = new Slider { Minimum = min, Maximum = max, TickFrequency = step, SmallChange = step,
            LargeChange = step, IsSnapToTickEnabled = true, Value = Math.Clamp(value, min, max), Width = 100 };
        AutomationProperties.SetName(slider, title);
        var reading = Text($"{slider.Value:0}{unit}");
        reading.MinWidth = unit == "ms" ? 56 : 40;
        reading.TextAlignment = TextAlignment.Right;
        var row = Inline(slider, reading);
        row.Spacing = 12;
        var card = Setting(icon, title, description, row);
        card.SizeChanged += (_, e) =>
        {
            // The Fluent template puts the footer below the description in narrow windows.
            var width = e.NewSize.Width;
            slider.Width = Math.Clamp(width - (width < 480 ? 160 : 410), 100, 260);
        };
        slider.ValueChanged += (_, _) =>
        {
            var next = (int)Math.Round(slider.Value);
            reading.Text = $"{next}{unit}";
            if (value == next) return;
            value = next;
            update(next);
        };
        return card;
    }

    private void Floating()
    {
        _status = null;
        var s = _controller.Settings;
        _preview = new() { IsHitTestVisible = false };
        _handle = new() { IsHitTestVisible = false };
        var preview = Inline(_preview, _handle);
        preview.Spacing = 20;
        preview.HorizontalAlignment = HorizontalAlignment.Center;
        preview.Margin = new(0, 12);
        var focus = Setting(FluentIcons.WindowFilled, "无焦点模式", "点击悬浮窗时尽量不抢占当前窗口焦点",
            Switch(s.DoNotStealFocus, v => Change(p => p with { DoNotStealFocus = v })));
        focus.IsVisible = OperatingSystem.IsWindows();
        var duration = SliderCard(FluentIcons.TimerFilled, "长按判定时间", "触发长按操作需要持续的毫秒数",
            s.HoldMilliseconds, 200, 1500, 50, "ms", v => Change(p => p with { HoldMilliseconds = v }));
        var handleSize = SliderCard(FluentIcons.ResizeLargeFilled, "收纳手柄尺寸", "调整贴边收纳后边缘手柄的正方形边长",
            s.DockSize, 28, 96, 4, "px", v => Change(p => p with { DockSize = v }));
        var limit = FlashFace.HandleTextLimit;
        var input = new TextBox { Text = s.DockText, Watermark = "抽", Width = 128 };
        AutomationProperties.SetName(input, "手柄文字");
        var progress = new ProgressRing { Width = 20, Height = 20, IsIndeterminate = false, IsActive = true,
            Maximum = limit, Value = FlashFace.NormalizeHandleText(s.DockText, limit).EnumerateRunes().Count() };
        input.TextChanging += (_, _) =>
        {
            var text = FlashFace.NormalizeHandleText(input.Text, limit);
            if (input.Text != text) { input.Text = text; input.CaretIndex = text.Length; }
            progress.Value = text.EnumerateRunes().Count();
            if (_controller.Settings.DockText != text) Change(p => p with { DockText = text });
        };
        var handleText = Setting(FluentIcons.TextFontFilled, "手柄文字", "收纳手柄上显示的文字，中文只允许一个字，其它语言最多四个字符",
            Inline(input, progress));
        var stylePicker = Options(["图标", "文字", "箭头"], s.DockStyle, i => Change(p => p with { DockStyle = i }));
        var handleStyle = Setting(FluentIcons.DockFilled, "收纳手柄样式", "选择收纳手柄显示图标、文字或方向箭头", stylePicker);
        var seconds = Number(s.Collapse ? s.CollapseSeconds : 0, 0, 60, 1,
            v => Change(p => p with { CollapseSeconds = v, Collapse = v > 0 }));
        var delay = Setting(FluentIcons.TimerFilled, "自动收纳延迟", "贴边后等待指定秒数再收纳，设为 0 时保持展开", seconds);
        void UpdateVisibility()
        {
            var options = _controller.Settings;
            duration.IsVisible = options.LongPress;
            delay.IsEnabled = options.Dock;
            handleStyle.IsEnabled = handleSize.IsEnabled = handleText.IsEnabled = options.CanCollapse;
            handleText.IsVisible = options.DockStyle == 1;
        }
        stylePicker.SelectionChanged += (_, _) => UpdateVisibility();
        seconds.ValueChanged += (_, _) => UpdateVisibility();
        UpdateVisibility();
        var previewFrame = Frame(preview);
        previewFrame.Margin = new(0, 0, 0, 12);
        ShowPage(PageTitle("悬浮窗管理", Home), previewFrame,
            Section(FluentIcons.WindowFilled, "窗口显示"),
            Setting(FluentIcons.ColorFilled, "悬浮窗不透明度", "调整抽取浮窗和收纳手柄的背景不透明度",
                Number(s.Opacity, 20, 100, 1, v => Change(p => p with { Opacity = v }))),
            Setting(FluentIcons.PinFilled, "悬浮窗置顶模式", "选择悬浮窗是否保持在其他窗口上方",
                Options(["不置顶", "置顶"], s.Topmost ? 1 : 0, i => Change(p => p with { Topmost = i == 1 }))),
            Divider(), Section(FluentIcons.PeopleFilled, "悬浮窗控件"),
            Setting(FluentIcons.TextBulletListSquareFilled, "控件显示样式", "选择悬浮窗控件显示图标、文字或二者同时显示",
                Options(["图标和文字", "仅图标", "仅文字"], s.Style, i => Change(p => p with { Style = i }))),
            SliderCard(FluentIcons.ResizeLargeFilled, "控件尺寸", "调整每个正方形控件的边长，图标和文字会同步缩放",
                s.Size, 32, 160, 8, "px", v => Change(p => p with { Size = v })),
            Divider(), Section(FluentIcons.GestureFilled, "移动与贴边"),
            Setting(FluentIcons.GestureFilled, "可拖动", "关闭后悬浮窗和收纳手柄都不能拖动",
                Switch(s.Draggable, v => Change(p => p with { Draggable = v }))),
            focus,
            Setting(FluentIcons.DockFilled, "贴边功能", "拖动松开后自动吸附到当前屏幕最近的左侧或右侧边缘",
                Switch(s.Dock, v => { Change(p => p with { Dock = v }); UpdateVisibility(); })),
            Setting(FluentIcons.PeopleFilled, "长按选择人数", "按住后滑动选择人数，短按抽取 1 人",
                Switch(s.LongPress, v => { Change(p => p with { LongPress = v }); UpdateVisibility(); })), duration,
            Divider(), Section(FluentIcons.DockFilled, "贴边收纳"),
            delay, handleSize, handleStyle, handleText,
            Setting(FluentIcons.ArrowResetFilled, "重置悬浮窗位置", "将悬浮窗移回主屏幕右侧",
                ActionButton("重置位置", () => Change(p => p with { X = null, Y = null }))));
    }
}
