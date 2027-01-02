using Novolis.Avalonia.Modeling.Services;
using Novolis.Avalonia.Modeling.Ui;
using Novolis.Modeling;

namespace FourDStudio;

/// <summary>Renders the scene program to one MP4: cuts, multicam, and rail cameras.</summary>
internal static class FourDSceneExport
{
    public const int Width = 1920;
    public const int Height = 1080;
    public const int Fps = 24;

    public static async Task<string> ExportAsync(
        SceneEditorSurface surface,
        FourDStudioSession host,
        string path,
        int fps = Fps,
        Action<string>? notice = null)
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        fps = Math.Max(Fps, fps);
        var width = Width;
        var height = Height;

        var session = host.Scene;
        var duration = Math.Max(session.Document.Duration, SceneTimeEvaluator.Duration(session.Document));
        if (duration <= 0f)
            duration = 1f;
        var frames = Math.Max(1, (int)Math.Ceiling(duration * fps));
        var restoreTime = session.CurrentTime;
        var restoreCamera = session.Document.ActiveCameraId;
        surface.SetShadedPreview(true);
        surface.Viewport.Camera.FollowDocumentCamera = true;
        var restoreGizmos = session.RenderSettings.ShowEditorGizmos;
        session.RenderSettings.ShowEditorGizmos = false;

        SceneVideoEncoder? encoder = null;
        try
        {
            encoder = new SceneVideoEncoder(path, width, height, fps);
            for (var i = 0; i < frames; i++)
            {
                var time = frames == 1 ? 0f : duration * i / (frames - 1);
                host.EvaluateAnimation(time);
                notice?.Invoke($"Rendering {i + 1}/{frames} at {width}×{height}…");

                var frame = StageProgramResolver.Resolve(session.Document, time);
                var tiles = new List<byte[]>();
                var sizes = new List<(int Width, int Height)>();
                foreach (var camera in frame.Cameras)
                {
                    session.Document.ActiveCameraId = camera.Id;
                    surface.Viewport.Camera.ApplyActiveCameraFromDocument();
                    surface.Viewport.RequestPresent();
                    var capture = await surface.Viewport.CaptureRgbaAsync(width, height).ConfigureAwait(true);
                    if (capture is null)
                        throw new InvalidOperationException("Shaded viewport capture failed.");
                    tiles.Add(capture.Value.Rgba);
                    sizes.Add((capture.Value.Width, capture.Value.Height));
                }

                if (tiles.Count == 0)
                    throw new InvalidOperationException("The scene has no camera to render.");

                var rgba = tiles.Count == 1
                    ? tiles[0]
                    : StageProgramResolver.Composite(tiles, sizes, width, height, frame.Layout);
                encoder.Write(rgba);
            }

            encoder.Finish();
            return path;
        }
        finally
        {
            encoder?.Dispose();
            session.RenderSettings.ShowEditorGizmos = restoreGizmos;
            host.EvaluateAnimation(restoreTime);
            if (restoreCamera is { } cameraId)
            {
                session.Document.ActiveCameraId = cameraId;
                session.RequestLookThrough();
            }
        }
    }
}
