using System.Net;
using System.Net.Sockets;
using Novolis.Reach.Protocol.Framing;
using Novolis.Reach.Protocol.Host;
using Novolis.Reach.Protocol.Input;
using Novolis.Reach.Protocol.Media;
using Novolis.Reach.Protocol.Session;

namespace Novolis.Reach.Host.Linux;

internal sealed class LinuxReachSession : IAsyncDisposable
{
    private readonly NetworkStream _control;
    private readonly SemaphoreSlim _controlGate;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly LinuxFramePump _pump;
    private readonly SemaphoreSlim _mediaGate = new(1, 1);
    private long _sequence;
    private Stream? _media;
    private int _screenWidth = 1;
    private int _screenHeight = 1;
    private int _videoWidth = 1;
    private int _videoHeight = 1;

    internal LinuxReachSession(
        NetworkStream control,
        SemaphoreSlim controlGate,
        EndPoint remote,
        long sequence)
    {
        _control = control;
        _controlGate = controlGate;
        Remote = remote;
        _sequence = sequence;
        _pump = new LinuxFramePump(this);
    }

    internal EndPoint Remote { get; }

    internal Guid SessionId { get; private set; }

    internal void Cancel() => _lifetime.Cancel();

    internal void AttachMedia(Stream stream) =>
        Interlocked.Exchange(ref _media, stream);

    internal async Task ReadControlLoopAsync(CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            _lifetime.Token);
        while (!linked.IsCancellationRequested)
        {
            var envelope = await LinuxReachWire.ReadAsync(_control, linked.Token)
                .ConfigureAwait(false);
            if (envelope is null)
                return;

            if (!await DispatchAsync(envelope, linked.Token).ConfigureAwait(false))
                return;
        }
    }

    internal async Task SendControlAsync(
        ReachMessageType type,
        object message,
        CancellationToken cancellationToken)
    {
        await LinuxReachWire.WriteAsync(
                _control,
                _controlGate,
                type,
                Interlocked.Increment(ref _sequence),
                message,
                cancellationToken)
            .ConfigureAwait(false);
    }

    internal async Task SendVideoAsync(
        ReachVideoFrame frame,
        CancellationToken cancellationToken)
    {
        var media = Volatile.Read(ref _media);
        var stream = media ?? _control;
        var gate = media is null ? _controlGate : _mediaGate;
        await LinuxReachWire.WriteAsync(
                stream,
                gate,
                ReachMessageType.VideoFrame,
                Interlocked.Increment(ref _sequence),
                frame,
                cancellationToken)
            .ConfigureAwait(false);
    }

    internal void NoteFrameSize(int screenWidth, int screenHeight, int videoWidth, int videoHeight)
    {
        _screenWidth = Math.Max(1, screenWidth);
        _screenHeight = Math.Max(1, screenHeight);
        _videoWidth = Math.Max(1, videoWidth);
        _videoHeight = Math.Max(1, videoHeight);
    }

    public async ValueTask DisposeAsync()
    {
        _lifetime.Cancel();
        await _pump.DisposeAsync().ConfigureAwait(false);
        _lifetime.Dispose();
        _mediaGate.Dispose();
    }

    private Task<bool> DispatchAsync(
        ReachMessageEnvelope envelope,
        CancellationToken cancellationToken) =>
        envelope.Type switch
        {
            ReachMessageType.LatencyProbe => ReplyLatencyAsync(envelope, cancellationToken),
            ReachMessageType.SessionOpen or ReachMessageType.SessionResume =>
                OpenAsync(envelope, cancellationToken),
            ReachMessageType.SessionClose => CloseAsync(),
            ReachMessageType.PointerMove => MoveAsync(envelope),
            ReachMessageType.PointerButton => ButtonAsync(envelope),
            ReachMessageType.PointerWheel => WheelAsync(envelope),
            ReachMessageType.KeyDown => KeyAsync(envelope, down: true),
            ReachMessageType.KeyUp => KeyAsync(envelope, down: false),
            ReachMessageType.TextInput => TypeAsync(envelope),
            ReachMessageType.ClipboardContent => ApplyClipboardAsync(envelope),
            ReachMessageType.ClipboardChanged => SendClipboardAsync(envelope, cancellationToken),
            ReachMessageType.RequestKeyFrame => KeyFrameAsync(),
            ReachMessageType.VideoStreamConfiguration => ConfigureAsync(envelope),
            _ => Task.FromResult(true),
        };

    private async Task<bool> ReplyLatencyAsync(
        ReachMessageEnvelope envelope,
        CancellationToken cancellationToken)
    {
        var probe = ReachMessageCodec.ReadBody<ReachLatencyProbe>(envelope);
        await SendControlAsync(
                ReachMessageType.LatencyResponse,
                new ReachLatencyResponse(probe.Id, probe.SentUtcTicks),
                cancellationToken)
            .ConfigureAwait(false);
        return true;
    }

    private Task<bool> MoveAsync(ReachMessageEnvelope envelope)
    {
        var move = ReachMessageCodec.ReadBody<ReachPointerMove>(envelope);
        var x = (int)Math.Round(move.X * _screenWidth / _videoWidth);
        var y = (int)Math.Round(move.Y * _screenHeight / _videoHeight);
        _pump.Move(x, y);
        return Task.FromResult(true);
    }

    private Task<bool> ButtonAsync(ReachMessageEnvelope envelope)
    {
        var button = ReachMessageCodec.ReadBody<ReachPointerButton>(envelope);
        _pump.Button(button.Button, button.IsDown);
        return Task.FromResult(true);
    }

    private Task<bool> WheelAsync(ReachMessageEnvelope envelope)
    {
        _pump.Wheel(ReachMessageCodec.ReadBody<ReachPointerWheel>(envelope).Delta / 120);
        return Task.FromResult(true);
    }

    private Task<bool> KeyAsync(ReachMessageEnvelope envelope, bool down)
    {
        _pump.Key(ReachMessageCodec.ReadBody<ReachKeyEvent>(envelope).VirtualKey, down);
        return Task.FromResult(true);
    }

    private Task<bool> TypeAsync(ReachMessageEnvelope envelope)
    {
        _pump.Type(ReachMessageCodec.ReadBody<ReachTextInput>(envelope).Text);
        return Task.FromResult(true);
    }

    private Task<bool> ApplyClipboardAsync(ReachMessageEnvelope envelope)
    {
        var content = ReachMessageCodec.ReadBody<ReachClipboardContent>(envelope);
        if (string.Equals(content.Format, "text", StringComparison.OrdinalIgnoreCase)
            && content.Text is not null)
            _pump.SetClipboard(content.Text);

        return Task.FromResult(true);
    }

    private async Task<bool> SendClipboardAsync(
        ReachMessageEnvelope envelope,
        CancellationToken cancellationToken)
    {
        var request = ReachMessageCodec.ReadBody<ReachClipboardChanged>(envelope);
        if (!string.Equals(request.Format, "text", StringComparison.OrdinalIgnoreCase))
            return true;

        var text = await _pump.ReadClipboardAsync(cancellationToken).ConfigureAwait(false);
        if (text is null)
            return true;

        await SendControlAsync(
                ReachMessageType.ClipboardContent,
                new ReachClipboardContent("text", text),
                cancellationToken)
            .ConfigureAwait(false);
        return true;
    }

    private Task<bool> KeyFrameAsync()
    {
        _pump.RequestKeyFrame();
        return Task.FromResult(true);
    }

    private Task<bool> ConfigureAsync(ReachMessageEnvelope envelope)
    {
        var configuration = ReachMessageCodec.ReadBody<ReachVideoStreamConfiguration>(envelope);
        _pump.Configure(configuration.FramesPerSecond, configuration.TargetBitrate);
        return Task.FromResult(true);
    }

    private async Task<bool> CloseAsync()
    {
        await _pump.StopAsync().ConfigureAwait(false);
        return false;
    }

    private async Task<bool> OpenAsync(
        ReachMessageEnvelope envelope,
        CancellationToken cancellationToken)
    {
        if (envelope.Type == ReachMessageType.SessionOpen)
        {
            var open = ReachMessageCodec.ReadBody<ReachSessionOpen>(envelope);
            SessionId = open.SessionId;
            _pump.ApplyProfile(open.InitialVideoProfile);
        }
        else
        {
            var resume = ReachMessageCodec.ReadBody<ReachSessionResume>(envelope);
            SessionId = resume.SessionId;
            _pump.ApplyProfile(resume.InitialVideoProfile);
        }

        await SendControlAsync(
                ReachMessageType.SharingState,
                new ReachSharingState(true, "Approve the screen share on the laptop."),
                cancellationToken)
            .ConfigureAwait(false);
        await _pump.StartAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}
