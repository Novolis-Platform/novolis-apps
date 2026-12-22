using System.Net;

namespace Novolis.Reach.Host.Linux;

internal sealed class SessionTable
{
    private readonly object _gate = new();
    private LinuxReachSession? _current;

    internal LinuxReachSession Replace(LinuxReachSession session)
    {
        LinuxReachSession? previous;
        lock (_gate)
        {
            previous = _current;
            _current = session;
        }

        previous?.Cancel();
        return session;
    }

    internal LinuxReachSession? Find(Guid sessionId, EndPoint remote)
    {
        lock (_gate)
        {
            var current = _current;
            if (current is null || current.SessionId != sessionId)
                return null;

            if (remote is IPEndPoint remoteIp
                && current.Remote is IPEndPoint currentIp
                && !remoteIp.Address.Equals(currentIp.Address))
            {
                return null;
            }

            return current;
        }
    }

    internal async Task CloseIfCurrentAsync(LinuxReachSession session)
    {
        var close = false;
        lock (_gate)
        {
            if (ReferenceEquals(_current, session))
            {
                _current = null;
                close = true;
            }
        }

        if (close)
            await session.DisposeAsync().ConfigureAwait(false);
    }
}
