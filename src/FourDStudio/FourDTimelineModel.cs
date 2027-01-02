using Novolis.Modeling;

namespace FourDStudio;

/// <summary>Time segments, cut marks, and keyed tracks for the 4D timeline.</summary>
internal static class FourDTimelineModel
{
    public static readonly string[] CameraPalette =
    [
        "#2FDFFF",
        "#237CFF",
        "#8F37FF",
        "#0BA8FF",
        "#4D86FF",
        "#B246FF",
        "#0997FF",
        "#6138D9",
    ];

    public static float Duration(SceneDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var keyed = Math.Max(document.Duration, SceneTimeEvaluator.Duration(document));
        return keyed > 0 ? keyed : 6f;
    }

    public static IReadOnlyList<StageShot> OrderedShots(SceneDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.Program?.Shots is not { Count: > 0 } shots)
            return [];
        return shots.OrderBy(shot => shot.Time).ToList();
    }

    public static IReadOnlyList<ShotClip> Clips(SceneDocument document, float duration)
    {
        ArgumentNullException.ThrowIfNull(document);
        duration = Math.Max(duration, 0.01f);
        var shots = OrderedShots(document);
        if (shots.Count == 0)
        {
            var fallback = document.ActiveCameraId is Guid active
                ? new[] { active }
                : document.Nodes.OfType<CameraNode>().Take(1).Select(camera => camera.Id).ToArray();
            return fallback.Length == 0
                ? []
                : [new ShotClip(0, duration, fallback, StageProgramResolver.Single, 0)];
        }

        var clips = new List<ShotClip>(shots.Count);
        for (var i = 0; i < shots.Count; i++)
        {
            var start = Math.Clamp(shots[i].Time, 0, duration);
            var end = i + 1 < shots.Count ? Math.Clamp(shots[i + 1].Time, 0, duration) : duration;
            if (end < start)
                end = start;
            var cameras = shots[i].CameraIds.Where(id => document.Find(id) is CameraNode).Distinct().ToArray();
            var layout = string.IsNullOrWhiteSpace(shots[i].Layout)
                ? StageProgramResolver.LayoutFor(cameras.Length)
                : shots[i].Layout!.Trim().ToLowerInvariant();
            clips.Add(new ShotClip(start, end, cameras, layout, i));
        }

        return clips;
    }

    public static IReadOnlyList<CutMark> Cuts(SceneDocument document, float duration)
    {
        var clips = Clips(document, duration);
        var cuts = new List<CutMark>();
        Guid[] previous = [];
        foreach (var clip in clips)
        {
            var changed = previous.Length == 0
                || previous.Length != clip.CameraIds.Count
                || !previous.SequenceEqual(clip.CameraIds);
            if (changed)
                cuts.Add(new CutMark(clip.Start, clip.CameraIds, clip.Index));
            previous = clip.CameraIds.ToArray();
        }

        return cuts;
    }

    public static IReadOnlyList<CameraLane> CameraLanes(SceneDocument document, float duration)
    {
        ArgumentNullException.ThrowIfNull(document);
        var clips = Clips(document, duration);
        return document.Nodes.OfType<CameraNode>()
            .Select(camera => new CameraLane(
                camera.Id,
                string.IsNullOrWhiteSpace(camera.Name) ? "Camera" : camera.Name,
                ColorIndex(document, camera.Id),
                camera.FollowSplineId is not null,
                clips.Where(clip => clip.CameraIds.Contains(camera.Id)).ToList()))
            .ToList();
    }

    public static IReadOnlyList<AnimLane> AnimLanes(SceneDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.Tracks is not { Count: > 0 })
            return [];

        return document.Tracks
            .Where(track => track.Keys.Count > 0)
            .Select(track =>
            {
                var node = document.Find(track.NodeId);
                var name = node?.Name ?? "Track";
                var channel = string.Equals(track.Channel, "state", StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(track.StateId)
                    ? track.StateId!
                    : track.Channel;
                return new AnimLane(
                    track.NodeId,
                    name + " · " + channel,
                    track.Keys.Select(key => key.Time).Distinct().OrderBy(time => time).ToArray());
            })
            .ToList();
    }

    public static int ColorIndex(SceneDocument document, Guid cameraId)
    {
        ArgumentNullException.ThrowIfNull(document);
        var index = 0;
        foreach (var camera in document.Nodes.OfType<CameraNode>())
        {
            if (camera.Id == cameraId)
                return index % CameraPalette.Length;
            index++;
        }

        return 0;
    }

    public static IReadOnlyList<CameraJump> Jumps(SceneDocument document, float duration)
    {
        var clips = Clips(document, duration);
        var jumps = new List<CameraJump>();
        Guid[] previous = [];
        foreach (var clip in clips)
        {
            if (previous.Length > 0
                && (previous.Length != clip.CameraIds.Count || !previous.SequenceEqual(clip.CameraIds)))
            {
                jumps.Add(new CameraJump(clip.Start, previous, clip.CameraIds.ToArray(), clip.Index));
            }

            previous = clip.CameraIds.ToArray();
        }

        return jumps;
    }

    public static float Snap(float time, IEnumerable<float> marks, float window)
    {
        var nearest = time;
        var best = window;
        foreach (var mark in marks)
        {
            var delta = Math.Abs(mark - time);
            if (delta <= best)
            {
                best = delta;
                nearest = mark;
            }
        }

        return nearest;
    }

    internal readonly record struct ShotClip(
        float Start,
        float End,
        IReadOnlyList<Guid> CameraIds,
        string Layout,
        int Index);

    internal readonly record struct CutMark(float Time, IReadOnlyList<Guid> CameraIds, int ShotIndex);

    internal readonly record struct CameraLane(
        Guid Id,
        string Name,
        int ColorIndex,
        bool Rail,
        IReadOnlyList<ShotClip> Live);

    internal readonly record struct AnimLane(Guid NodeId, string Name, IReadOnlyList<float> Keys);

    internal readonly record struct CameraJump(
        float Time,
        IReadOnlyList<Guid> FromCameraIds,
        IReadOnlyList<Guid> ToCameraIds,
        int ShotIndex);
}
