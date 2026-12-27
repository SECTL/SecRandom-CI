using System.Runtime.CompilerServices;
using System.Threading.Channels;
using FlashCap;

namespace SecRandom4Ci.Transfer;

// Keep camera ownership scoped to the scanner. No frame is written to disk or sent to Sync.
internal sealed class QrCamera(CaptureDeviceDescriptor descriptor, VideoCharacteristics format)
{
    public string Name => descriptor.Name;

    public static QrCamera[] List() => new CaptureDevices().EnumerateDescriptors()
        .Where(device => device.DeviceType != DeviceTypes.VideoForWindows)
        .Select(device => (device, format: device.Characteristics
            .Where(v => v.PixelFormat != PixelFormats.Unknown && v.Width is >= 320 and <= 1920 && v.Height is >= 240 and <= 1080)
            .OrderBy(v => Math.Abs(v.Width - 1280) + Math.Abs(v.Height - 720))
            .ThenByDescending(v => v.PixelFormat == PixelFormats.JPEG).FirstOrDefault()))
        .Where(item => item.format != null).Select(item => new QrCamera(item.device, item.format!)).ToArray();

    public async IAsyncEnumerable<byte[]> Frames([EnumeratorCancellation] CancellationToken token)
    {
        var frames = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(1)
        {
            SingleReader = true, FullMode = BoundedChannelFullMode.DropOldest
        });
        long next = 0;
        void Capture(PixelBufferScope scope)
        {
            if (token.IsCancellationRequested || Environment.TickCount64 < next) return;
            next = Environment.TickCount64 + 100;
            try { frames.Writer.TryWrite(scope.Buffer.CopyImage()); }
            catch (Exception ex) { frames.Writer.TryComplete(ex); }
        }
        await using var camera = await descriptor.OpenAsync(format, Capture, token).ConfigureAwait(false);
        await camera.StartAsync(token).ConfigureAwait(false);
        try
        {
            while (!token.IsCancellationRequested)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromSeconds(8));
                yield return await frames.Reader.ReadAsync(timeout.Token).ConfigureAwait(false);
            }
        }
        finally { await camera.StopAsync(CancellationToken.None).ConfigureAwait(false); }
    }
}
