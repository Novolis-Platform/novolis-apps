using System.Numerics;
using Novolis.Cad.Query;

namespace CadStudio;

/// <summary>Orbit, flyby, walk, and virtual-eye cameras for CadStudio movies.</summary>
internal static class CadStudioMoves
{
    public static CadRenderView[] Orbit(IReadOnlyList<CadTourSolid> solids, int frames = 48)
    {
        var (_, _, center, size) = CadStillRig.Bounds(solids);
        var radius = MathF.Max(size * 1.8f, 0.4f);
        var height = center.Y + MathF.Max(size * 0.45f, 0.2f);
        var fill = Fill(size);
        return Enumerable.Range(0, frames).Select(i =>
        {
            var yaw = i / (float)frames * MathF.Tau;
            var eye = new Vector3(center.X + MathF.Sin(yaw) * radius, height, center.Z + MathF.Cos(yaw) * radius);
            return new CadRenderView("orbit", eye, center, 35, fill);
        }).ToArray();
    }

    public static CadRenderView[] Flyby(IReadOnlyList<CadTourSolid> solids, int frames = 48)
    {
        var (_, _, center, size) = CadStillRig.Bounds(solids);
        var span = MathF.Max(size * 2.2f, 0.6f);
        var height = center.Y + MathF.Max(size * 0.35f, 0.25f);
        var from = new Vector3(center.X - span, height, center.Z + span * 0.35f);
        var to = new Vector3(center.X + span, height, center.Z - span * 0.35f);
        var fill = Fill(size);
        return Enumerable.Range(0, frames).Select(i =>
        {
            var t = frames == 1 ? 0f : i / (float)(frames - 1);
            return new CadRenderView("flyby", Vector3.Lerp(from, to, t), center, 35, fill);
        }).ToArray();
    }

    public static CadRenderView[] Walk(IReadOnlyList<CadTourSolid> solids, int frames = 48)
    {
        var (min, max, center, size) = CadStillRig.Bounds(solids);
        var eyeY = min.Y + 1.65f;
        var start = new Vector3(center.X, eyeY, max.Z + MathF.Max(size * 1.4f, 1.2f));
        var end = new Vector3(center.X, eyeY, min.Z - MathF.Max(size * 0.2f, 0.3f));
        var fill = Fill(size);
        return Enumerable.Range(0, frames).Select(i =>
        {
            var t = frames == 1 ? 0f : i / (float)(frames - 1);
            var eye = Vector3.Lerp(start, end, t);
            var look = Vector3.Lerp(center, end + new Vector3(0f, 0f, -0.4f), t);
            return new CadRenderView("walk", eye, look, 28, fill);
        }).ToArray();
    }

    public static CadRenderView[] Captain(IReadOnlyList<CadTourSolid> solids, int frames = 48)
    {
        var (_, _, center, size) = CadStillRig.Bounds(solids);
        var eye = new Vector3(center.X, center.Y + 0.35f, center.Z + MathF.Max(size * 0.15f, 0.4f));
        var left = center + new Vector3(-MathF.Max(size * 0.8f, 0.4f), 0.1f, 0f);
        var right = center + new Vector3(MathF.Max(size * 0.8f, 0.4f), 0.1f, 0f);
        var fill = Fill(size);
        return Enumerable.Range(0, frames).Select(i =>
        {
            var t = frames == 1 ? 0f : i / (float)(frames - 1);
            var look = t < 0.5f
                ? Vector3.Lerp(center, left, t * 2f)
                : Vector3.Lerp(left, right, (t - 0.5f) * 2f);
            return new CadRenderView("captain", eye, look, 28, fill);
        }).ToArray();
    }

    public static CadRenderView[] For(string kind, IReadOnlyList<CadTourSolid> solids) =>
        kind.Trim().ToLowerInvariant() switch
        {
            "flyby" => Flyby(solids),
            "walk" => Walk(solids),
            "captain" or "eyes" => Captain(solids),
            _ => Orbit(solids),
        };

    static double Fill(float size) => size < 1f ? 1.0 : System.Math.Max(1.0, size * 1.5);
}
