using System.Numerics;
using Novolis.Avalonia.Cad.Services;
using Novolis.Simulation.View;

namespace CadStudio.Unit;

public sealed class CadStudioPreviewCameraTests
{
    [Test]
    public async Task SeedWalk_StartsFromPreviewEyeAndTarget()
    {
        var orbit = new OrbitCameraRig
        {
            Target = new Vector3(2f, 1f, 3f),
            Distance = 8f,
            Yaw = 0.4f,
            Pitch = 0.2f,
            FieldOfViewDegrees = 50f,
            MinDistance = 0.02f,
            MaxDistance = 500f,
            MinPitch = -1.45f,
        };
        var walk = new CadWalkCamera();
        CadPreviewCamera.SeedWalk(walk, orbit, 55f);

        await Assert.That(Vector3.Distance(walk.Eye, orbit.BuildEyePosition())).IsLessThan(0.001f);
        await Assert.That(walk.FieldOfViewDegrees).IsEqualTo(55f);
        var previewLook = Vector3.Normalize(orbit.Target - orbit.BuildEyePosition());
        await Assert.That(Vector3.Dot(walk.Forward, previewLook)).IsGreaterThan(0.999f);
    }

    [Test]
    public async Task ApplyWalkToOrbit_MovesPreviewToWalkPose()
    {
        var walk = new CadWalkCamera();
        walk.PlaceFromEye(new Vector3(4f, 1.8f, 6f), new Vector3(4f, 1.6f, 2f));
        walk.FieldOfViewDegrees = 48f;
        var orbit = new OrbitCameraRig
        {
            MinDistance = 0.02f,
            MaxDistance = 500f,
            MinPitch = -1.45f,
        };

        CadPreviewCamera.ApplyWalkToOrbit(orbit, walk);

        await Assert.That(Vector3.Distance(orbit.BuildEyePosition(), walk.Eye)).IsLessThan(0.02f);
        await Assert.That(orbit.FieldOfViewDegrees).IsEqualTo(48f);
    }
}
