using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SecRandom.Integration;

namespace SecRandom4Ci.Notifications;

internal sealed record ResultAnimation(
    [property: JsonPropertyName("duration_ms")] int DurationMs,
    [property: JsonPropertyName("number_draw")] bool NumberDraw)
{
    internal TimeSpan Duration => TimeSpan.FromMilliseconds(Math.Clamp(DurationMs, 0, 3000));

    // Start when ClassIsland actually shows the mask. Queued notifications can wait off-screen.
    internal void Attach(IReadOnlyList<TextBlock> labels)
    {
        if (labels.Count == 0 || Duration == TimeSpan.Zero) return;
        var first = labels[0];
        var names = labels.Select(label => label.Text ?? "").ToArray();
        var transforms = labels.Select(_ => new TranslateTransform()).ToArray();
        var clock = new Stopwatch();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(32) };
        timer.Tick += (_, _) => Render();
        if (first.IsAttachedToVisualTree()) Start();
        else first.AttachedToVisualTree += OnAttached;

        void OnAttached(object? sender, VisualTreeAttachmentEventArgs e)
        {
            first.AttachedToVisualTree -= OnAttached;
            Start();
        }

        void Start()
        {
            first.DetachedFromVisualTree += OnDetached;
            for (var i = 0; i < labels.Count; i++) labels[i].RenderTransform = transforms[i];
            clock.Restart();
            timer.Start();
            Render();
        }

        void OnDetached(object? sender, VisualTreeAttachmentEventArgs e) => Finish();

        void Finish()
        {
            timer.Stop();
            first.DetachedFromVisualTree -= OnDetached;
            for (var i = 0; i < labels.Count; i++)
            {
                labels[i].Text = names[i];
                labels[i].Opacity = 1;
                labels[i].RenderTransform = null;
            }
        }

        void Render()
        {
            var progress = clock.Elapsed / Duration;
            if (progress >= 1) { Finish(); return; }
            for (var i = 0; i < labels.Count; i++)
            {
                // Stagger the stops, but always reveal the exact original string in its original slot.
                var stop = labels.Count == 1 ? 1 : .72 + .28 * i / (labels.Count - 1);
                var t = Math.Min(1, progress / stop);
                var label = labels[i];
                var phase = 9 * (1 - (1 - t) * (1 - t));
                var fraction = phase % 1;
                var reveal = Math.Clamp((t - .75) * 4, 0, 1);
                var name = names[i];
                label.Text = t >= .75 ? name : NumberDraw
                    ? string.Create(name.Length, (name, frame: (int)phase + i), static (span, state) =>
                    {
                        for (var j = 0; j < span.Length; j++)
                            span[j] = char.IsAsciiDigit(state.name[j])
                                ? (char)('0' + (state.frame * 3 + j * 7) % 10) : state.name[j];
                    })
                    : string.Create(Math.Clamp(name.Length, 2, 6), (int)phase + i, static (span, frame) =>
                    {
                        span.Fill('○');
                        span[frame % span.Length] = '●';
                    });
                label.Opacity = .45 + .55 * reveal;
                transforms[i].Y = (1 - reveal) * label.FontSize * (t < .75 ? .32 * (.5 - fraction) : .25);
            }
        }
    }
}

// The published, signed 1.2 client deserializes DrawResult with IntegrationJson.Options.
// Teach its JSON contract the optional field until the package exposes DrawResult.Animation.
internal static class AnimationContract
{
    private static readonly ConditionalWeakTable<DrawResult, ResultAnimation> Animations = new();
    private static readonly ConditionalWeakTable<DrawResult, string> Channels = new();
    internal static string? Channel(DrawResult result) => Channels.TryGetValue(result, out var channel) ? channel : null;

    // This plugin is loaded dynamically. Register before any SDK call freezes its serializer options.
#pragma warning disable CA2255
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Register()
    {
        var options = IntegrationJson.Options;
        if (options.IsReadOnly) return;
        var resolver = options.TypeInfoResolver ?? new DefaultJsonTypeInfoResolver();
        options.TypeInfoResolver = resolver.WithAddedModifier(info =>
        {
            if (info.Type != typeof(DrawResult) || info.Kind != JsonTypeInfoKind.Object) return;
            if (!info.Properties.Any(p => p.Name == "draw_channel"))
            {
                var channel = info.CreateJsonPropertyInfo(typeof(string), "draw_channel");
                channel.Set = (result, value) =>
                {
                    if (value is string name) Channels.AddOrUpdate((DrawResult)result, name);
                };
                info.Properties.Add(channel);
            }
            if (info.Properties.Any(p => p.Name == "animation")) return;
            var property = info.CreateJsonPropertyInfo(typeof(ResultAnimation), "animation");
            property.Set = (result, value) =>
            {
                if (value is ResultAnimation animation) Animations.AddOrUpdate((DrawResult)result, animation);
            };
            info.Properties.Add(property);
        });
    }

    internal static ResultAnimation? Get(DrawResult result) => Animations.TryGetValue(result, out var animation) ? animation : null;
}
