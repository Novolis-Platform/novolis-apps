using System.Diagnostics;
using System.Threading.Channels;
using Novolis.Reach.Protocol;
using Novolis.Video;

namespace Novolis.Reach.Client;

/// <summary>Decodes an H.264 Reach stream on a worker and keeps only the latest frames.</summary>
public sealed class H264ReachVideoPresenter :
    IReachVideoPresenter,
    IReachVideoPerformanceSource,
    IReachKeyFrameRequester,
    IReachVideoStreamResetter,
    IReachVideoDropSource
{
    private readonly Func<int, int, IReachFrameDecoder> _decoderFactory;
    private readonly Channel<ReachVideoFrame> _frames =
        Channel.CreateBounded<ReachVideoFrame>(
            new BoundedChannelOptions(3)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = true,
                SingleWriter = true,
            });
    private readonly CancellationTokenSource _decodeCancellation = new();
    private readonly Task _decodeTask;
    private readonly object _gate = new();
    private IReachFrameDecoder? _decoder;
    private int _width;
    private int _height;
    private int _resetRequested;
    private int _disposeStarted;
    private int _keyFrameRequestSent;

    /// <summary>Creates a presenter that opens a decoder for each stream size.</summary>
    public H264ReachVideoPresenter(Func<int, int, IReachFrameDecoder> decoderFactory)
    {
        ArgumentNullException.ThrowIfNull(decoderFactory);
        _decoderFactory = decoderFactory;
        _decodeTask = DecodeLoopAsync(_decodeCancellation.Token);
    }

    /// <inheritdoc />
    public event Action<RawVideoFrame>? FrameDecoded;

    /// <inheritdoc />
    public event Action<double>? DecodeCompleted;

    /// <inheritdoc />
    public event Action? KeyFrameRequested;

    /// <inheritdoc />
    public event Action? FrameDropped;

    /// <inheritdoc />
    public void ResetStream()
    {
        lock (_gate)
        {
            if (Volatile.Read(ref _disposeStarted) != 0)
                return;

            while (_frames.Reader.TryRead(out _))
            {
            }

            ResetDecoder();
            Interlocked.Exchange(ref _resetRequested, 0);
            Interlocked.Exchange(ref _keyFrameRequestSent, 0);
        }
    }

    /// <inheritdoc />
    public void Present(ReachVideoFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ObjectDisposedException.ThrowIf(
            Volatile.Read(ref _disposeStarted) != 0,
            this);
        if (!string.Equals(frame.Codec, "H264", StringComparison.OrdinalIgnoreCase))
            return;

        if (_frames.Writer.TryWrite(frame))
            return;

        while (_frames.Reader.TryRead(out _))
        {
        }

        FrameDropped?.Invoke();
        Interlocked.Exchange(ref _resetRequested, 1);
        RequestKeyFrame();
        _frames.Writer.TryWrite(frame);
    }

    private async Task DecodeLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var frame in _frames.Reader.ReadAllAsync(cancellationToken))
            {
                if (Interlocked.Exchange(ref _resetRequested, 0) != 0)
                    ResetStream();

                if (!TryDecode(frame, out var decoded, out var elapsed, out var requestKeyFrame))
                    return;

                if (requestKeyFrame)
                    KeyFrameRequested?.Invoke();
                if (decoded is null)
                    continue;

                foreach (var picture in decoded)
                {
                    DecodeCompleted?.Invoke(elapsed);
                    FrameDecoded?.Invoke(picture);
                }
            }
        }
        catch (OperationCanceledException) when (
            cancellationToken.IsCancellationRequested)
        {
        }
        finally
        {
            lock (_gate)
                ResetDecoder();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposeStarted, 1) != 0)
            return;

        _frames.Writer.TryComplete();
        _decodeCancellation.Cancel();
        try
        {
            _decodeTask.GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
        }

        _decodeCancellation.Dispose();
        FrameDecoded = null;
        DecodeCompleted = null;
        KeyFrameRequested = null;
        FrameDropped = null;
    }

    private bool TryDecode(
        ReachVideoFrame frame,
        out List<RawVideoFrame>? decoded,
        out double elapsed,
        out bool requestKeyFrame)
    {
        decoded = null;
        requestKeyFrame = false;
        var decodeStart = Stopwatch.GetTimestamp();
        lock (_gate)
        {
            if (Volatile.Read(ref _disposeStarted) != 0)
            {
                elapsed = 0;
                return false;
            }

            EnsureDecoder(frame);
            try
            {
                _decoder!.Submit(
                    new EncodedVideoFrame(
                        frame.Width,
                        frame.Height,
                        frame.Timestamp,
                        frame.AccessUnit,
                        frame.IsKeyFrame,
                        frame.Codec));
            }
            catch (Exception exception) when (exception is InvalidOperationException
                or DllNotFoundException
                or TypeInitializationException)
            {
                if (frame.IsKeyFrame)
                    ResetDecoder();
                requestKeyFrame =
                    Interlocked.Exchange(ref _keyFrameRequestSent, 1) == 0;
                elapsed = Stopwatch.GetElapsedTime(decodeStart).TotalMilliseconds;
                return true;
            }
        }

        decoded = WaitForReadyFrames();
        if (frame.IsKeyFrame)
            Interlocked.Exchange(ref _keyFrameRequestSent, 0);
        elapsed = Stopwatch.GetElapsedTime(decodeStart).TotalMilliseconds;
        return true;
    }

    private List<RawVideoFrame> WaitForReadyFrames()
    {
        var ready = TakeReadyFrames();
        var deadline = Stopwatch.GetTimestamp() + (Stopwatch.Frequency * 3 / 4);
        while (ready.Count == 0
            && Stopwatch.GetTimestamp() < deadline
            && Volatile.Read(ref _disposeStarted) == 0)
        {
            Thread.Sleep(5);
            ready = TakeReadyFrames();
        }

        return ready;
    }

    private void EnsureDecoder(ReachVideoFrame frame)
    {
        if (_decoder is not null
            && _width == frame.Width
            && _height == frame.Height)
            return;

        ResetDecoder();
        _decoder = _decoderFactory(frame.Width, frame.Height);
        _width = frame.Width;
        _height = frame.Height;
    }

    private List<RawVideoFrame> TakeReadyFrames()
    {
        var ready = new List<RawVideoFrame>();
        while (_decoder!.TryTake(out var picture) && picture is not null)
            ready.Add(picture);

        return ready;
    }

    private void RequestKeyFrame()
    {
        if (Volatile.Read(ref _disposeStarted) != 0)
            return;

        if (Interlocked.Exchange(ref _keyFrameRequestSent, 1) == 0)
            KeyFrameRequested?.Invoke();
    }

    private void ResetDecoder()
    {
        _decoder?.Dispose();
        _decoder = null;
        _width = 0;
        _height = 0;
    }
}
