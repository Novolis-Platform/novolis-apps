using Tmds.DBus.Protocol;

namespace Novolis.Reach.Host.Linux;

internal sealed class LinuxDesktopPortal : IAsyncDisposable
{
    private const string Destination = "org.freedesktop.portal.Desktop";
    private const string DesktopPath = "/org/freedesktop/portal/desktop";
    private readonly DBusConnection _connection;
    private readonly string _sessionPath;
    private int _disposed;

    private LinuxDesktopPortal(
        DBusConnection connection,
        string sessionPath,
        int nodeId,
        int pipeWireFd)
    {
        _connection = connection;
        _sessionPath = sessionPath;
        NodeId = nodeId;
        PipeWireFd = pipeWireFd;
    }

    internal int NodeId { get; }

    internal int PipeWireFd { get; }

    internal static async Task<LinuxDesktopPortal> OpenAsync(CancellationToken cancellationToken)
    {
        var address = DBusAddress.Session
            ?? throw new InvalidOperationException(
                "Reach host needs the desktop session bus. Start it from the logged-in session.");
        var connection = new DBusConnection(address);
        await connection.ConnectAsync().ConfigureAwait(false);
        var tokenFile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".local",
            "share",
            "novolis",
            "reach-host",
            "restore-token");
        Directory.CreateDirectory(Path.GetDirectoryName(tokenFile)!);
        var created = await RequestAsync(
                connection,
                SessionMessage(connection),
                "CreateSession",
                "novolis_reach_session",
                TimeSpan.FromSeconds(15),
                cancellationToken)
            .ConfigureAwait(false);
        var sessionPath = ReadString(created["session_handle"]);
        var devices = new Dictionary<string, VariantValue>
        {
            ["handle_token"] = "novolis_reach_devices",
            ["types"] = VariantValue.UInt32(3),
        };

        await RequestAsync(
                connection,
                SelectMessage(connection, "org.freedesktop.portal.RemoteDesktop", "SelectDevices", sessionPath, devices),
                "SelectDevices",
                "novolis_reach_devices",
                TimeSpan.FromSeconds(15),
                cancellationToken)
            .ConfigureAwait(false);
        var sources = new Dictionary<string, VariantValue>
        {
            ["handle_token"] = "novolis_reach_sources",
            ["types"] = VariantValue.UInt32(1),
            ["multiple"] = false,
            ["cursor_mode"] = VariantValue.UInt32(2),
        };

        await RequestAsync(
                connection,
                SelectMessage(connection, "org.freedesktop.portal.ScreenCast", "SelectSources", sessionPath, sources),
                "SelectSources",
                "novolis_reach_sources",
                TimeSpan.FromSeconds(15),
                cancellationToken)
            .ConfigureAwait(false);
        Console.WriteLine("Approve the Reach screen share on this laptop if a prompt appears.");
        var started = await RequestAsync(
                connection,
                StartMessage(connection, sessionPath),
                "Start",
                "novolis_reach_start",
                TimeSpan.FromSeconds(90),
                cancellationToken)
            .ConfigureAwait(false);
        if (started.TryGetValue("restore_token", out var saved))
            await File.WriteAllTextAsync(tokenFile, saved.GetString(), cancellationToken)
                .ConfigureAwait(false);

        var nodeId = ReadNodeId(started);
        var pipeWireFd = await OpenPipeWireAsync(connection, sessionPath, cancellationToken)
            .ConfigureAwait(false);
        Console.WriteLine($"Sharing PipeWire node {nodeId}.");
        return new LinuxDesktopPortal(connection, sessionPath, nodeId, pipeWireFd);
    }

    internal Task MoveAsync(double x, double y, CancellationToken cancellationToken)
    {
        var writer = _connection.GetMessageWriter();
        WriteRemoteDesktopHeader(ref writer, "NotifyPointerMotionAbsolute", "oa{sv}udd");
        WriteSession(ref writer);
        writer.WriteUInt32((uint)NodeId);
        writer.WriteDouble(x);
        writer.WriteDouble(y);
        var message = writer.CreateMessage();
        writer.Dispose();
        return SendAsync(message, cancellationToken);
    }

    internal Task ButtonAsync(string button, bool down, CancellationToken cancellationToken)
    {
        var code = button.ToLowerInvariant() switch
        {
            "right" => 273,
            "middle" => 274,
            _ => 272,
        };
        var writer = _connection.GetMessageWriter();
        WriteRemoteDesktopHeader(ref writer, "NotifyPointerButton", "oa{sv}iu");
        WriteSession(ref writer);
        writer.WriteInt32(code);
        writer.WriteUInt32(down ? 1u : 0u);
        var message = writer.CreateMessage();
        writer.Dispose();
        return SendAsync(message, cancellationToken);
    }

    internal Task WheelAsync(int notches, CancellationToken cancellationToken)
    {
        var writer = _connection.GetMessageWriter();
        WriteRemoteDesktopHeader(ref writer, "NotifyPointerAxisDiscrete", "oa{sv}ui");
        WriteSession(ref writer);
        writer.WriteUInt32(0);
        writer.WriteInt32(notches);
        var message = writer.CreateMessage();
        writer.Dispose();
        return SendAsync(message, cancellationToken);
    }

    internal async Task TypeAsync(string text, CancellationToken cancellationToken)
    {
        foreach (var character in text)
        {
            var keysym = LinuxKeysym.FromCharacter(character);
            if (keysym is null)
                continue;

            await KeysymAsync(keysym.Value, down: true, cancellationToken).ConfigureAwait(false);
            await KeysymAsync(keysym.Value, down: false, cancellationToken).ConfigureAwait(false);
        }
    }

    internal Task KeyAsync(int virtualKey, bool down, CancellationToken cancellationToken)
    {
        var code = LinuxEvdevKey.FromVirtualKey(virtualKey);
        if (code is null or 0)
            return Task.CompletedTask;

        return KeyEventAsync("NotifyKeyboardKeycode", code.Value, down, cancellationToken);
    }

    private Task KeysymAsync(int keysym, bool down, CancellationToken cancellationToken) =>
        KeyEventAsync("NotifyKeyboardKeysym", keysym, down, cancellationToken);

    private Task KeyEventAsync(
        string member,
        int code,
        bool down,
        CancellationToken cancellationToken)
    {
        var writer = _connection.GetMessageWriter();
        WriteRemoteDesktopHeader(ref writer, member, "oa{sv}iu");
        WriteSession(ref writer);
        writer.WriteInt32(code);
        writer.WriteUInt32(down ? 1u : 0u);
        var message = writer.CreateMessage();
        writer.Dispose();
        return SendAsync(message, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _connection.Dispose();
    }

    private void WriteRemoteDesktopHeader(ref MessageWriter writer, string member, string signature) =>
        writer.WriteMethodCallHeader(
            Destination,
            DesktopPath,
            "org.freedesktop.portal.RemoteDesktop",
            member,
            signature,
            MessageFlags.None);

    private void WriteSession(ref MessageWriter writer)
    {
        writer.WriteObjectPath(_sessionPath);
        writer.WriteDictionary(new Dictionary<string, VariantValue>());
    }

    private async Task SendAsync(MessageBuffer message, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        await _connection.CallMethodAsync(message).WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private static MessageBuffer SessionMessage(DBusConnection connection)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(
            Destination,
            DesktopPath,
            "org.freedesktop.portal.RemoteDesktop",
            "CreateSession",
            "a{sv}",
            MessageFlags.None);
        writer.WriteDictionary(new Dictionary<string, VariantValue>
        {
            ["handle_token"] = "novolis_reach_session",
            ["session_handle_token"] = "novolis_reach",
        });
        return writer.CreateMessage();
    }

    private static MessageBuffer SelectMessage(
        DBusConnection connection,
        string interfaceName,
        string member,
        string sessionPath,
        Dictionary<string, VariantValue> options)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(
            Destination,
            DesktopPath,
            interfaceName,
            member,
            "oa{sv}",
            MessageFlags.None);
        writer.WriteObjectPath(sessionPath);
        writer.WriteDictionary(options);
        return writer.CreateMessage();
    }

    private static MessageBuffer StartMessage(DBusConnection connection, string sessionPath)
    {
        using var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(
            Destination,
            DesktopPath,
            "org.freedesktop.portal.RemoteDesktop",
            "Start",
            "osa{sv}",
            MessageFlags.None);
        writer.WriteObjectPath(sessionPath);
        writer.WriteString(string.Empty);
        writer.WriteDictionary(new Dictionary<string, VariantValue>
        {
            ["handle_token"] = "novolis_reach_start",
        });
        return writer.CreateMessage();
    }

    private static async Task<Dictionary<string, VariantValue>> RequestAsync(
        DBusConnection connection,
        MessageBuffer message,
        string member,
        string token,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var path = RequestPath(connection, token);
        var done = new TaskCompletionSource<(uint Code, Dictionary<string, VariantValue> Results)>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        using var watch = await connection.WatchSignalAsync(
                sender: Destination,
                path: path,
                @interface: "org.freedesktop.portal.Request",
                signal: "Response",
                reader: static (Message message, object? _) =>
                {
                    var reader = message.GetBodyReader();
                    return (reader.ReadUInt32(), reader.ReadDictionaryOfStringToVariantValue());
                },
                handler: (Notification<(uint Code, Dictionary<string, VariantValue> Results)> notification) =>
                {
                    if (notification.IsCompletion)
                        done.TrySetException(
                            notification.CompletionReason
                            ?? new InvalidOperationException("The portal request ended."));
                    else if (notification.HasValue)
                        done.TrySetResult(notification.Value);
                },
                flags: ObserverFlags.None,
                emitOnCapturedContext: false,
                state: null)
            .ConfigureAwait(false);

        await connection.CallMethodAsync(
                message,
                static (Message reply, object? _) => reply.GetBodyReader().ReadObjectPathAsString(),
                null)
            .WaitAsync(cancellationToken)
            .ConfigureAwait(false);
        var response = await done.Task.WaitAsync(timeout, cancellationToken).ConfigureAwait(false);
        if (response.Code != 0)
            throw new InvalidOperationException($"{member} was declined ({response.Code}).");

        return response.Results;
    }

    private static async Task<int> OpenPipeWireAsync(
        DBusConnection connection,
        string sessionPath,
        CancellationToken cancellationToken)
    {
        MessageBuffer message;
        using (var writer = connection.GetMessageWriter())
        {
            writer.WriteMethodCallHeader(
                Destination,
                DesktopPath,
                "org.freedesktop.portal.ScreenCast",
                "OpenPipeWireRemote",
                "oa{sv}",
                MessageFlags.None);
            writer.WriteObjectPath(sessionPath);
            writer.WriteDictionary(new Dictionary<string, VariantValue>());
            message = writer.CreateMessage();
        }

        var fd = await connection.CallMethodAsync(
                message,
                static (Message reply, object? _) =>
                    LinuxPipeWireNative.dup((int)reply.GetBodyReader().ReadHandleRaw()),
                null)
            .WaitAsync(cancellationToken)
            .ConfigureAwait(false);
        if (fd < 0)
            throw new InvalidOperationException("The portal did not provide a PipeWire connection.");

        return fd;
    }

    private static string ReadString(VariantValue value) =>
        value.Type == VariantValueType.ObjectPath ? value.GetObjectPathAsString() : value.GetString();

    private static int ReadNodeId(Dictionary<string, VariantValue> started)
    {
        if (!started.TryGetValue("streams", out var streams) || streams.Count == 0)
            throw new InvalidOperationException("The portal started without a screen stream.");

        var first = streams.GetItem(0);
        return (int)first.GetItem(0).GetUInt32();
    }

    private static string RequestPath(DBusConnection connection, string token)
    {
        var sender = (connection.UniqueName ?? string.Empty).TrimStart(':').Replace('.', '_');
        return $"/org/freedesktop/portal/desktop/request/{sender}/{token}";
    }
}
