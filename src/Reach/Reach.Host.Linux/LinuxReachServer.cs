using System.Net;
using System.Net.Sockets;
using System.Text;
using Novolis.Reach.Protocol;
using Novolis.Reach.Protocol.Framing;
using Novolis.Reach.Protocol.Host;
using Novolis.Reach.Protocol.Input;
using Novolis.Reach.Protocol.Media;
using Novolis.Reach.Protocol.Session;

namespace Novolis.Reach.Host.Linux;

internal static class LinuxReachServer
{
    private static readonly ReachCapabilities HostCapabilities = new(
        ReachCapability.H264
            | ReachCapability.Mouse
            | ReachCapability.Keyboard
            | ReachCapability.ClipboardText
            | ReachCapability.SingleDisplay
            | ReachCapability.AdaptiveQuality,
        MaximumDisplays: 1,
        MaximumWidth: 1920,
        MaximumHeight: 1080,
        VideoCodecs: ["H264"]);

    internal static async Task RunAsync(CancellationToken cancellationToken)
    {
        var endpoints = LinuxReachWire.Endpoints();
        if (endpoints.Length == 0)
            endpoints = [$"tcp://127.0.0.1:{ReachProtocol.ControlPort}"];

        foreach (var endpoint in endpoints)
            Console.WriteLine($"Reach host listening at {endpoint}");

        var sessions = new SessionTable();
        await Task.WhenAll(
            ListenAsync(
                ReachProtocol.ControlPort,
                (stream, remote, token) => AcceptControlAsync(
                    sessions, endpoints, stream, remote, token),
                cancellationToken),
            ListenAsync(
                ReachProtocol.MediaPort,
                (stream, remote, token) => AcceptMediaAsync(
                    sessions, stream, remote, token),
                cancellationToken),
            DiscoverAsync(endpoints, cancellationToken))
            .ConfigureAwait(false);
    }

    private static async Task AcceptControlAsync(
        SessionTable sessions,
        string[] endpoints,
        NetworkStream stream,
        EndPoint remote,
        CancellationToken cancellationToken)
    {
        Console.WriteLine($"Client connected from {remote}.");
        LinuxReachSession? session = null;
        try
        {
            var hello = await ReadAsync<ReachClientHello>(
                    stream,
                    ReachMessageType.ClientHello,
                    cancellationToken)
                .ConfigureAwait(false);
            if (!string.Equals(hello.AppId, ReachProtocol.AppId, StringComparison.Ordinal)
                || !ReachProtocol.IsCompatible(hello.ProtocolVersion))
            {
                throw new InvalidDataException("Incompatible Reach client hello.");
            }

            var offered = await ReadAsync<ReachCapabilitiesMessage>(
                    stream,
                    ReachMessageType.ClientCapabilities,
                    cancellationToken)
                .ConfigureAwait(false);
            var negotiated = ReachCapabilities.Intersect(
                HostCapabilities,
                offered.Capabilities);
            var gate = new SemaphoreSlim(1, 1);
            var sequence = 0L;
            await LinuxReachWire.WriteAsync(
                    stream,
                    gate,
                    ReachMessageType.HostHello,
                    Interlocked.Increment(ref sequence),
                    new ReachHostHello(
                        ReachProtocol.AppId,
                        ReachProtocol.Version,
                        Environment.MachineName,
                        endpoints),
                    cancellationToken)
                .ConfigureAwait(false);
            await LinuxReachWire.WriteAsync(
                    stream,
                    gate,
                    ReachMessageType.HostCapabilities,
                    Interlocked.Increment(ref sequence),
                    new ReachCapabilitiesMessage(negotiated),
                    cancellationToken)
                .ConfigureAwait(false);

            session = sessions.Replace(
                new LinuxReachSession(
                    stream,
                    gate,
                    remote,
                    sequence));
            Console.WriteLine($"Handshake complete for {hello.ClientName}.");
            await session.ReadControlLoopAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Console.WriteLine($"Client {remote} ended: {exception.Message}");
        }
        finally
        {
            if (session is not null)
                await sessions.CloseIfCurrentAsync(session).ConfigureAwait(false);
        }
    }

    private static async Task AcceptMediaAsync(
        SessionTable sessions,
        NetworkStream stream,
        EndPoint remote,
        CancellationToken cancellationToken)
    {
        try
        {
            var hello = await ReadAsync<ReachMediaHello>(
                    stream,
                    ReachMessageType.MediaHello,
                    cancellationToken)
                .ConfigureAwait(false);
            if (!string.Equals(hello.AppId, ReachProtocol.AppId, StringComparison.Ordinal)
                || !ReachProtocol.IsCompatible(hello.ProtocolVersion))
            {
                throw new InvalidDataException("Incompatible Reach media hello.");
            }

            LinuxReachSession? session = null;
            for (var attempt = 0; attempt < 60 && session is null; attempt++)
            {
                session = sessions.Find(hello.SessionId, remote);
                if (session is null)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(50), cancellationToken)
                        .ConfigureAwait(false);
                }
            }

            if (session is null)
                throw new InvalidDataException("Reach media hello has no active control session.");

            session.AttachMedia(stream);
            Console.WriteLine($"Media channel attached for {remote}.");
            var ignored = new byte[8192];
            while (!cancellationToken.IsCancellationRequested
                && await stream.ReadAsync(ignored, cancellationToken).ConfigureAwait(false) > 0)
            {
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Console.WriteLine($"Media connection ended: {exception.Message}");
        }
    }

    private static async Task<T> ReadAsync<T>(
        Stream stream,
        ReachMessageType expected,
        CancellationToken cancellationToken)
    {
        var envelope = await LinuxReachWire.ReadAsync(stream, cancellationToken)
                .ConfigureAwait(false)
            ?? throw new EndOfStreamException("Reach client closed the stream.");
        return ReachMessageCodec.ReadBody<T>(envelope, expected);
    }

    private static async Task ListenAsync(
        int port,
        Func<NetworkStream, EndPoint, CancellationToken, Task> accept,
        CancellationToken cancellationToken)
    {
        var listener = new TcpListener(IPAddress.Any, port);
        listener.Start();
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var client = await listener.AcceptTcpClientAsync(cancellationToken)
                    .ConfigureAwait(false);
                client.NoDelay = true;
                var stream = client.GetStream();
                var remote = client.Client.RemoteEndPoint ?? new IPEndPoint(IPAddress.None, 0);
                _ = Task.Run(
                    async () =>
                    {
                        try
                        {
                            await accept(stream, remote, cancellationToken).ConfigureAwait(false);
                        }
                        finally
                        {
                            client.Dispose();
                        }
                    },
                    CancellationToken.None);
            }
        }
        finally
        {
            listener.Stop();
        }
    }

    private static async Task DiscoverAsync(
        string[] endpoints,
        CancellationToken cancellationToken)
    {
        using var client = new UdpClient(ReachProtocol.DiscoveryPort);
        var beacon = LinuxReachWire.Beacon(endpoints);
        var probe = Encoding.UTF8.GetBytes(ReachProtocol.DiscoveryProbe);
        while (!cancellationToken.IsCancellationRequested)
        {
            var received = await client.ReceiveAsync(cancellationToken).ConfigureAwait(false);
            if (!received.Buffer.AsSpan().SequenceEqual(probe))
                continue;

            await client.SendAsync(beacon, received.RemoteEndPoint, cancellationToken)
                .ConfigureAwait(false);
        }
    }
}
