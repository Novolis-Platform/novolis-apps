using Avalonia.Threading;
using Novolis.Avalonia.Cad.Session;

namespace CadStudio;

/// <summary>Reloads the open CAD file when it changes on disk.</summary>
internal sealed class CadStudioDocumentWatch : IDisposable
{
    readonly MainWindow _window;
    readonly DispatcherTimer _delay = new() { Interval = TimeSpan.FromMilliseconds(400) };
    FileSystemWatcher? _watcher;
    string? _path;
    DateTime _ignoreUntil = DateTime.MinValue;
    bool _disposed;

    public CadStudioDocumentWatch(MainWindow window)
    {
        _window = window;
        _delay.Tick += (_, _) =>
        {
            _delay.Stop();
            ReloadIfClean();
        };
    }

    public void Start()
    {
        _window._doc.Changed += Retarget;
        Retarget();
    }

    public void IgnoreOwnWrite() => _ignoreUntil = DateTime.UtcNow.AddSeconds(1.2);

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _window._doc.Changed -= Retarget;
        _delay.Stop();
        StopWatcher();
    }

    void Retarget()
    {
        var path = _window._doc.DocumentPath;
        if (string.Equals(path, _path, StringComparison.OrdinalIgnoreCase))
            return;
        _path = path;
        StopWatcher();
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return;
        var folder = Path.GetDirectoryName(path);
        var name = Path.GetFileName(path);
        if (string.IsNullOrWhiteSpace(folder) || string.IsNullOrWhiteSpace(name))
            return;
        _watcher = new FileSystemWatcher(folder, name)
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
            EnableRaisingEvents = true,
        };
        _watcher.Changed += OnDiskChanged;
        _watcher.Created += OnDiskChanged;
        _watcher.Renamed += OnDiskChanged;
    }

    void OnDiskChanged(object sender, FileSystemEventArgs e)
    {
        if (DateTime.UtcNow < _ignoreUntil)
            return;
        Dispatcher.UIThread.Post(() =>
        {
            _delay.Stop();
            _delay.Start();
        });
    }

    void ReloadIfClean()
    {
        if (_window._doc.IsDirty)
        {
            _window._feedback.Flash("Open file changed on disk. Save or Reload to pick it up.");
            return;
        }

        _window.OnReload();
    }

    void StopWatcher()
    {
        if (_watcher is null)
            return;
        _watcher.EnableRaisingEvents = false;
        _watcher.Changed -= OnDiskChanged;
        _watcher.Created -= OnDiskChanged;
        _watcher.Renamed -= OnDiskChanged;
        _watcher.Dispose();
        _watcher = null;
    }
}
