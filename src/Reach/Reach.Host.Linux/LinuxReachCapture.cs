using System.Diagnostics;
using System.Runtime.InteropServices;
using H264Sharp;
using Novolis.Reach.Protocol.Framing;
using Novolis.Reach.Protocol.Host;
using Novolis.Reach.Protocol.Input;
using Novolis.Reach.Protocol.Media;

namespace Novolis.Reach.Host.Linux;

internal sealed class LinuxFramePump : IAsyncDisposable
{
    private readonly LinuxReachSession _session;
    private readonly CancellationTokenSource _lifetime = new();
    private LinuxDesktopPortal? _portal;
    private LinuxPipeWireCapture? _capture;
    private Task? _loop;
    private H264Encoder? _encoder;
    private int _framesPerSecond = 10;
    private int _bitrate = 2_500_000;
    private int _encoderWidth;
    private int _encoderHeight;
    private int _requestKeyframe;
    private int _metadataSent;
    private long _timestamp;

    internal LinuxFramePump(LinuxReachSession session) => _session = session;

    internal void ApplyProfile(string? profile)
    {
        (_framesPerSecond, _bitrate) = profile?.ToLowerInvariant() switch
        {
            "routed" => (8, 1_500_000),
            "constrained" => (5, 800_000),
            _ => (10, 2_500_000),
        };
    }

    internal void Configure(int framesPerSecond, int bitrate)
    {
        if (framesPerSecond is >= 5 and <= 30)
            _framesPerSecond = framesPerSecond;
        if (bitrate is >= 250_000 and <= 20_000_000)
            _bitrate = bitrate;
        _encoder?.Dispose();
        _encoder = null;
        Volatile.Write(ref _metadataSent, 0);
        RequestKeyFrame();
    }

    internal void RequestKeyFrame() => Volatile.Write(ref _requestKeyframe, 1);

    internal Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_loop is not null)
            return Task.CompletedTask;

        _loop = Task.Run(() => EncodeLoopAsync(_lifetime.Token), CancellationToken.None);
        return Task.CompletedTask;
    }

    internal void Move(int x, int y) =>
        _ = _portal?.MoveAsync(x, y, CancellationToken.None);

    internal void Button(string button, bool down) =>
        _ = _portal?.ButtonAsync(button, down, CancellationToken.None);

    internal void Wheel(int notches) =>
        _ = _portal?.WheelAsync(notches, CancellationToken.None);

    internal void Key(int virtualKey, bool down) =>
        _ = _portal?.KeyAsync(virtualKey, down, CancellationToken.None);

    internal void Type(string text) =>
        _ = _portal?.TypeAsync(text, CancellationToken.None);

    internal void SetClipboard(string text) =>
        _ = LinuxClipboard.WriteTextAsync(text, CancellationToken.None);

    internal Task<string?> ReadClipboardAsync(CancellationToken cancellationToken) =>
        LinuxClipboard.ReadTextAsync(cancellationToken);

    internal async Task StopAsync()
    {
        _lifetime.Cancel();
        _capture?.Dispose();
        _capture = null;
        if (_portal is not null)
            _ = _portal.DisposeAsync();
        if (_loop is not null)
        {
            try
            {
                await _loop.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        _encoder?.Dispose();
        _lifetime.Dispose();
    }

    private async Task EncodeLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            _portal = await LinuxDesktopPortal.OpenAsync(cancellationToken).ConfigureAwait(false);
            _capture = new LinuxPipeWireCapture(_portal.PipeWireFd, _portal.NodeId);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Console.WriteLine($"Capture did not start: {exception.Message}");
            await _session.SendControlAsync(
                    ReachMessageType.SharingState,
                    new ReachSharingState(true, exception.Message),
                    CancellationToken.None)
                .ConfigureAwait(false);
            return;
        }

        var next = Stopwatch.GetTimestamp();
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                if (_capture is null || !_capture.TryRead(out var width, out var height, out var bgra))
                    continue;

                if (width is < 2 or > 8192 || height is < 2 or > 8192 || bgra.Length < width * height * 4)
                    continue;

                var interval = TimeSpan.FromSeconds(1d / _framesPerSecond);
                var now = Stopwatch.GetTimestamp();
                if (now < next)
                    continue;

                next = now + (long)(interval.TotalSeconds * Stopwatch.Frequency);
                var (videoWidth, videoHeight) = Fit(width, height);
                var rgb = ToRgb(bgra, width, height, bgra.Length / height, videoWidth, videoHeight);
                _session.NoteFrameSize(width, height, videoWidth, videoHeight);
                if (Interlocked.Exchange(ref _metadataSent, 1) == 0)
                {
                    await _session.SendControlAsync(
                            ReachMessageType.SharingState,
                            new ReachSharingState(false, "Sharing is active."),
                            cancellationToken)
                        .ConfigureAwait(false);
                    await _session.SendControlAsync(
                            ReachMessageType.DisplayTopology,
                            new ReachDisplayTopology(
                            [
                                new ReachDisplay(
                                    "display-0",
                                    0,
                                    0,
                                    videoWidth,
                                    videoHeight,
                                    96),
                            ]),
                            cancellationToken)
                        .ConfigureAwait(false);
                }

                if (!TryEncode(rgb, videoWidth, videoHeight, out var accessUnit, out var keyframe))
                    continue;

                if (Volatile.Read(ref _metadataSent) == 1
                    && Interlocked.CompareExchange(ref _metadataSent, 2, 1) == 1)
                {
                    await _session.SendControlAsync(
                            ReachMessageType.VideoStreamStart,
                            new ReachVideoStreamStart(
                                "H264",
                                videoWidth,
                                videoHeight,
                                _framesPerSecond),
                            cancellationToken)
                        .ConfigureAwait(false);
                }

                await _session.SendVideoAsync(
                        new ReachVideoFrame(
                            Interlocked.Increment(ref _timestamp),
                            videoWidth,
                            videoHeight,
                            Stopwatch.GetTimestamp(),
                            "H264",
                            keyframe,
                            accessUnit),
                        cancellationToken)
                    .ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Console.WriteLine($"Capture stopped: {exception.Message}");
        }
    }

    private bool TryEncode(
        byte[] rgb,
        int width,
        int height,
        out byte[] accessUnit,
        out bool keyframe)
    {
        accessUnit = [];
        keyframe = false;
        if (_encoder is null || _encoderWidth != width || _encoderHeight != height)
        {
            _encoder?.Dispose();
            _encoder = CreateEncoder();
            if (_encoder.Initialize(
                    width,
                    height,
                    _bitrate,
                    _framesPerSecond,
                    ConfigType.ScreenCaptureBasic) != 0)
            {
                throw new InvalidOperationException("OpenH264 failed to initialize.");
            }

            _encoderWidth = width;
            _encoderHeight = height;
            Volatile.Write(ref _metadataSent, 1);
        }

        if (Interlocked.Exchange(ref _requestKeyframe, 0) == 1)
            _encoder.ForceIntraFrame();

        using var image = new RgbImage(ImageFormat.Rgb, width, height);
        if (image.NativeBytes != IntPtr.Zero)
            Marshal.Copy(rgb, 0, image.NativeBytes, Math.Min(rgb.Length, width * height * 3));
        else if (image.ManagedBytes is { Length: > 0 } managed)
            rgb.AsSpan(0, Math.Min(rgb.Length, managed.Length)).CopyTo(managed);

        if (!_encoder.Encode(image, out var encoded) || encoded.Length == 0)
            return false;

        accessUnit = encoded.GetAllBytes();
        keyframe = encoded.Any(item =>
            item.FrameType is FrameType.IDR or FrameType.I);
        return accessUnit.Length > 0;
    }

    private static H264Encoder CreateEncoder()
    {
        var directory = Path.GetDirectoryName(typeof(LinuxFramePump).Assembly.Location);
        var fileName = OperatingSystem.IsWindows()
            ? "openh264-2.4.1-win64.dll"
            : "libopenh264-2.4.1-linux64.7.so";
        var path = string.IsNullOrEmpty(directory) ? null : Path.Combine(directory, fileName);
        return path is not null && File.Exists(path)
            ? new H264Encoder(path)
            : new H264Encoder();
    }

    private static (int Width, int Height) Fit(int width, int height)
    {
        const int maxWidth = 1280;
        var scale = width > maxWidth ? maxWidth / (double)width : 1d;
        var fittedWidth = Math.Max(2, (int)Math.Round(width * scale) & ~1);
        var fittedHeight = Math.Max(2, (int)Math.Round(height * scale) & ~1);
        return (fittedWidth, fittedHeight);
    }

    private static byte[] ToRgb(
        byte[] bgra,
        int sourceWidth,
        int sourceHeight,
        int stride,
        int width,
        int height)
    {
        var rgb = new byte[width * height * 3];
        for (var y = 0; y < height; y++)
        {
            var sourceY = y * sourceHeight / height;
            for (var x = 0; x < width; x++)
            {
                var sourceX = x * sourceWidth / width;
                var source = sourceY * stride + sourceX * 4;
                var destination = (y * width + x) * 3;
                if (source + 2 >= bgra.Length)
                    continue;

                rgb[destination] = bgra[source + 2];
                rgb[destination + 1] = bgra[source + 1];
                rgb[destination + 2] = bgra[source];
            }
        }

        return rgb;
    }
}
