using System.Runtime.CompilerServices;
using System.Text.Json.Serialization.Metadata;
using SecRandom.Integration;

namespace SecRandom4Ci.Notifications;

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
