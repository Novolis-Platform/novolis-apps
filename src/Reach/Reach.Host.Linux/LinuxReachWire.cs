using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Novolis.Reach.Protocol;
using Novolis.Reach.Protocol.Framing;

namespace Novolis.Reach.Host.Linux;

internal static class LinuxReachWire
{
    internal static async Task WriteAsync(
        Stream stream,
        SemaphoreSlim gate,
        ReachMessageType type,
        long sequence,
        object message,
        CancellationToken cancellationToken)
    {
        var payload = ReachMessageCodec.Serialize(type, sequence, message);
        var prefix = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(prefix, payload.Length);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await stream.WriteAsync(prefix, cancellationToken).ConfigureAwait(false);
            await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
        }
    }

    internal static async Task<ReachMessageEnvelope?> ReadAsync(
        Stream stream,
        CancellationToken cancellationToken)
    {
        var prefix = new byte[sizeof(int)];
        if (!await ReadExactlyAsync(stream, prefix, cancellationToken).ConfigureAwait(false))
            return null;

        var length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
        if (length is < 0 or > 64 * 1024 * 1024)
            throw new InvalidDataException($"Invalid Reach frame length: {length}.");

        var payload = new byte[length];
        if (!await ReadExactlyAsync(stream, payload, cancellationToken).ConfigureAwait(false))
            return null;

        return ReachMessageCodec.Deserialize(payload);
    }

    internal static string[] Endpoints()
    {
        var endpoints = new List<string>();
        foreach (var address in Dns.GetHostAddresses(Dns.GetHostName()))
        {
            if (address.AddressFamily != AddressFamily.InterNetwork
                || IPAddress.IsLoopback(address))
            {
                continue;
            }

            var text = address.ToString();
            if (text.StartsWith("169.254.", StringComparison.Ordinal))
                continue;

            endpoints.Add($"tcp://{text}:{ReachProtocol.ControlPort}");
        }

        return endpoints.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal static byte[] Beacon(string[] endpoints)
    {
        var beacon = new DiscoveryBeacon(
            ReachProtocol.AppId,
            ReachProtocol.Version,
            Environment.MachineName,
            endpoints);
        return JsonSerializer.SerializeToUtf8Bytes(
            beacon,
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
    }

    private static async Task<bool> ReadExactlyAsync(
        Stream stream,
        Memory<byte> buffer,
        CancellationToken cancellationToken)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = await stream.ReadAsync(
                    buffer[offset..],
                    cancellationToken)
                .ConfigureAwait(false);
            if (read == 0)
            {
                if (offset == 0)
                    return false;

                throw new EndOfStreamException("Reach frame ended early.");
            }

            offset += read;
        }

        return true;
    }

    private sealed record DiscoveryBeacon(
        string ApplicationId,
        string ProtocolVersion,
        string HostName,
        string[] Endpoints);
}
