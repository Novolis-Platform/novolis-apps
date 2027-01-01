using Novolis.Agent.Core;
using Novolis.Avalonia.Modeling.Services;
using Novolis.Avalonia.Modeling.Session;
using Novolis.Avalonia.Modeling.Ui;
using Novolis.Modeling;

namespace FourDStudio;

/// <summary>Renders the scene program to one MP4: cuts, multicam, and rail cameras.</summary>
internal static class FourDSceneExport
{
    public static async Task<string> ExportAsync(
        SceneEditorSurface surface,
        FourDStudioSession host,
        string path,
        int fps = 24)
    {
        ArgumentNullException.ThrowIfNull(surface);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        fps = Math.Max(1, fps);

        var session = host.Scene;
        var duration = Math.Max(session.Document.Duration, SceneTimeEvaluator.Duration(session.Document));
        if (duration <= 0f)
            duration = 1f;
        var frames = Math.Max(1, (int)Math.Ceiling(duration * fps));
        var restoreTime = session.CurrentTime;
        var restoreCamera = session.Document.ActiveCameraId;
        surface.SetShadedPreview(true);
        surface.Viewport.Camera.FollowDocumentCamera = true;

        SceneVideoEncoder? encoder = null;
        try
        {
            for (var i = 0; i < frames; i++)
            {
                var time = frames == 1 ? 0f : duration * i / (frames - 1);
                host.Execute(new AgentCommand
                {
                    ActionId = FourDStudioSession.SetAnimationAction,
                    Distance = time,
                }.With("time", time));

                var frame = StageProgramResolver.Resolve(session.Document, time);
                var tiles = new List<byte[]>();
                var sizes = new List<(int Width, int Height)>();
                foreach (var camera in frame.Cameras)
                {
                    session.Execute(new AgentCommand
                    {
                        ActionId = SceneSessionActionIds.SetActiveCamera,
                        NodeId = camera.Id.ToString(),
                    });
                    surface.Viewport.Camera.ApplyActiveCameraFromDocument();
                    surface.Viewport.RequestPresent();
                    await Task.Delay(40).ConfigureAwait(true);
                    var capture = await surface.Viewport.CaptureRgbaAsync().ConfigureAwait(true);
                    if (capture is null)
                        throw new InvalidOperationException("Shaded viewport capture failed.");
                    tiles.Add(capture.Value.Rgba);
                    sizes.Add((capture.Value.Width, capture.Value.Height));
                }

                if (tiles.Count == 0)
                    throw new InvalidOperationException("The scene has no camera to render.");

                var width = sizes[0].Width;
                var height = sizes[0].Height;
                var rgba = tiles.Count == 1
                    ? tiles[0]
                    : StageProgramResolver.Composite(tiles, sizes, width, height, frame.Layout);

                encoder ??= new SceneVideoEncoder(path, width, height, fps);
                encoder.Write(rgba);
            }

            encoder?.Finish();
            return path;
        }
        finally
        {
            encoder?.Dispose();
            host.Execute(new AgentCommand
            {
                ActionId = FourDStudioSession.SetAnimationAction,
                Distance = restoreTime,
            }.With("time", restoreTime));
            if (restoreCamera is { } cameraId)
            {
                session.Execute(new AgentCommand
                {
                    ActionId = SceneSessionActionIds.SetActiveCamera,
                    NodeId = cameraId.ToString(),
                });
            }
        }
    }
}
