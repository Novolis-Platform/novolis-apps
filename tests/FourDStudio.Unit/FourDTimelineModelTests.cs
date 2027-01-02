using FourDStudio;
using Novolis.Cad.Primitives;
using Novolis.Modeling;

namespace FourDStudio.Unit;

public sealed class FourDTimelineModelTests
{
    [Test]
    public async Task Shot_clips_run_until_the_next_cut_and_mark_camera_jumps()
    {
        var document = SceneDocument.CreateStage("Cuts");
        var wide = document.Nodes.OfType<CameraNode>().First();
        var close = new CameraNode { Name = "Close", ParentId = wide.ParentId };
        document.Nodes.Add(close);
        document.Duration = 6;
        document.Program = new StageProgram
        {
            Shots =
            [
                new StageShot { Time = 0, CameraIds = [wide.Id] },
                new StageShot { Time = 1.5f, CameraIds = [close.Id] },
                new StageShot { Time = 4.5f, CameraIds = [wide.Id, close.Id] },
            ],
        };

        var clips = FourDTimelineModel.Clips(document, 6);
        await Assert.That(clips).Count().IsEqualTo(3);
        await Assert.That(clips[0].Start).IsEqualTo(0);
        await Assert.That(clips[0].End).IsEqualTo(1.5f);
        await Assert.That(clips[1].CameraIds[0]).IsEqualTo(close.Id);
        await Assert.That(clips[2].CameraIds).Count().IsEqualTo(2);
        await Assert.That(clips[2].End).IsEqualTo(6);

        var cuts = FourDTimelineModel.Cuts(document, 6);
        await Assert.That(cuts.Select(cut => cut.Time)).IsEquivalentTo([0f, 1.5f, 4.5f]);

        var lanes = FourDTimelineModel.CameraLanes(document, 6);
        var closeLane = lanes.First(lane => lane.Id == close.Id);
        await Assert.That(closeLane.Live).Count().IsEqualTo(2);
    }

    [Test]
    public async Task Rail_camera_stays_marked_while_another_camera_is_live()
    {
        var document = SceneDocument.CreateStage("Rail");
        var wide = document.Nodes.OfType<CameraNode>().First();
        var rail = new CameraNode { Name = "Rail", ParentId = wide.ParentId, FollowSplineId = Guid.NewGuid() };
        document.Nodes.Add(rail);
        document.Duration = 6;
        document.Program = new StageProgram
        {
            Shots =
            [
                new StageShot { Time = 0, CameraIds = [wide.Id] },
                new StageShot { Time = 2, CameraIds = [rail.Id] },
            ],
        };

        var lane = FourDTimelineModel.CameraLanes(document, 6).First(item => item.Id == rail.Id);
        await Assert.That(lane.Rail).IsTrue();
        await Assert.That(lane.Live).Count().IsEqualTo(1);
        await Assert.That(lane.Live[0].Start).IsEqualTo(2);
    }

    [Test]
    public async Task Thirty_second_program_starts_and_ends_on_the_rail_camera()
    {
        var document = SceneDocument.CreateStage("RailShow");
        var preview = document.Nodes.OfType<CameraNode>().First();
        var rail = new CameraNode { Name = "Model 9 rail", ParentId = preview.ParentId, FollowSplineId = Guid.NewGuid() };
        var bow = new CameraNode { Name = "Bow", ParentId = preview.ParentId };
        var high = new CameraNode { Name = "High", ParentId = preview.ParentId };
        document.Nodes.Add(rail);
        document.Nodes.Add(bow);
        document.Nodes.Add(high);
        FourDStudioCommands.SetDuration(document, 30);
        document.Program = new StageProgram
        {
            Shots =
            [
                new StageShot { Time = 0, CameraIds = [rail.Id] },
                new StageShot { Time = 7, CameraIds = [bow.Id] },
                new StageShot { Time = 14, CameraIds = [high.Id] },
                new StageShot { Time = 24, CameraIds = [rail.Id] },
            ],
        };

        var clips = FourDTimelineModel.Clips(document, 30);
        await Assert.That(clips).Count().IsEqualTo(4);
        await Assert.That(clips[0].CameraIds[0]).IsEqualTo(rail.Id);
        await Assert.That(clips[0].End).IsEqualTo(7);
        await Assert.That(clips[^1].CameraIds[0]).IsEqualTo(rail.Id);
        await Assert.That(clips[^1].Start).IsEqualTo(24);
        await Assert.That(clips[^1].End).IsEqualTo(30);

        var jumps = FourDTimelineModel.Jumps(document, 30);
        await Assert.That(jumps.Select(jump => jump.Time)).IsEquivalentTo([7f, 14f, 24f]);
        await Assert.That(jumps[0].FromCameraIds[0]).IsEqualTo(rail.Id);
        await Assert.That(jumps[^1].ToCameraIds[0]).IsEqualTo(rail.Id);

        var railLane = FourDTimelineModel.CameraLanes(document, 30).First(lane => lane.Id == rail.Id);
        await Assert.That(railLane.Rail).IsTrue();
        await Assert.That(railLane.Live).Count().IsEqualTo(2);
    }

    [Test]
    public async Task Rail_follow_keys_span_the_full_stage_duration()
    {
        var document = SceneDocument.CreateStage("RailDuration");
        var camera = document.Nodes.OfType<CameraNode>().First();
        var spline = new SplineNode { Name = "Orbit", ParentId = camera.ParentId, Closed = true };
        document.Nodes.Add(spline);
        FourDStudioCommands.PutCameraOnRail(document, camera.Id, spline.Id);
        FourDStudioCommands.SetDuration(document, 30);

        var track = document.Tracks!.Single(item => item.NodeId == camera.Id && item.Channel == "follow");
        await Assert.That(camera.FollowAlign).IsFalse();
        await Assert.That(track.Keys[0].Time).IsEqualTo(0);
        await Assert.That(track.Keys[0].Scalar).IsEqualTo(0);
        await Assert.That(track.Keys[^1].Time).IsEqualTo(30);
        await Assert.That(track.Keys[^1].Scalar).IsEqualTo(1);
        await Assert.That(document.Duration).IsEqualTo(30);
    }

    [Test]
    public async Task Model_can_follow_a_path_and_a_bank_rail()
    {
        var document = SceneDocument.CreateStage("Bank");
        var paths = document.Nodes.OfType<GroupNode>().First(group => group.Name == "Paths");
        var models = document.Nodes.OfType<GroupNode>().First(group => group.Name == "Models");
        var ship = new GroupNode { Name = "Ship", ParentId = models.Id };
        var path = new SplineNode { Name = "Flight", ParentId = paths.Id, Points = [[0, 0, 0], [0, 0, 20]] };
        var rail = new SplineNode { Name = "Bank", ParentId = paths.Id, Points = [[4, 0, 0], [4, 0, 20]] };
        document.Nodes.Add(ship);
        document.Nodes.Add(path);
        document.Nodes.Add(rail);
        FourDStudioCommands.PutNodeOnRail(document, ship.Id, path.Id, rail.Id, align: true);
        FourDStudioCommands.SetDuration(document, 30);

        var track = document.Tracks!.Single(item => item.NodeId == ship.Id && item.Channel == "follow");
        await Assert.That(ship.FollowSplineId).IsEqualTo(path.Id);
        await Assert.That(ship.FollowRailSplineId).IsEqualTo(rail.Id);
        await Assert.That(ship.FollowAlign).IsTrue();
        await Assert.That(track.Keys[^1].Time).IsEqualTo(30);
    }

    [Test]
    public async Task Camera_can_look_at_a_model_while_riding_a_rail()
    {
        var document = SceneDocument.CreateStage("LookAt");
        var paths = document.Nodes.OfType<GroupNode>().First(group => group.Name == "Paths");
        var models = document.Nodes.OfType<GroupNode>().First(group => group.Name == "Models");
        var cameras = document.Nodes.OfType<GroupNode>().First(group => group.Name == "Cameras");
        var ship = new GroupNode { Name = "Ship", ParentId = models.Id };
        var camera = new CameraNode { Name = "Chase", ParentId = cameras.Id };
        var path = new SplineNode { Name = "Chase Path", ParentId = paths.Id, Points = [[0, 4, 0], [0, 4, 20]] };
        document.Nodes.Add(ship);
        document.Nodes.Add(camera);
        document.Nodes.Add(path);
        FourDStudioCommands.PutNodeOnRail(document, camera.Id, path.Id, align: false, lookAtId: ship.Id);
        await Assert.That(camera.FollowLookAtId).IsEqualTo(ship.Id);
        await Assert.That(camera.FollowAlign).IsFalse();
    }

    [Test]
    public async Task Attach_engine_burns_to_exhaust_liners()
    {
        var document = SceneDocument.CreateStage("Burn");
        var models = document.Nodes.OfType<GroupNode>().First(group => group.Name == "Models");
        var ship = new GroupNode { Name = "Ship", ParentId = models.Id };
        document.Nodes.Add(ship);
        document.Models!.Add(new StageModel { Name = "Ship", GroupId = ship.Id, Path = "ship.cadjson" });
        var liner = new MeshNode
        {
            Name = "main-engine-exhaust-liner-port",
            ParentId = ship.Id,
            Vertices = [-0.2f, 0f, -12.4f, 0.2f, 0f, -12.4f, 0f, 0.2f, -10.4f],
            Indices = [0, 1, 2],
        };
        document.Nodes.Add(liner);
        document.Nodes.Add(new MeshNode
        {
            Name = "main-engine-nozzle/port/exit",
            ParentId = ship.Id,
            Vertices = [-0.2f, 0f, -12.52f, 0.2f, 0f, -12.52f, 0f, 0.2f, -12.2f],
            Indices = [0, 1, 2],
        });
        document.Nodes.Add(new MeshNode
        {
            Name = "main-engine-nozzle/port/tile-01",
            ParentId = ship.Id,
            Vertices = [-0.2f, 0f, -12.4f, 0.2f, 0f, -12.4f, 0f, 0.2f, -10.4f],
            Indices = [0, 1, 2],
        });
        document.Nodes.Add(new MeshNode
        {
            Name = "watch-galley/tap-nozzle",
            ParentId = ship.Id,
            Vertices = [1f, 0f, 5f, 1.1f, 0f, 5f, 1f, 0.1f, 5.1f],
            Indices = [0, 1, 2],
        });
        document.Nodes.Add(new MeshNode
        {
            Name = "WB-RCS-P-AFT-PAD",
            ParentId = ship.Id,
            Vertices = [1.4f, 0f, -1f, 1.5f, 0f, -1f, 1.4f, 0.1f, -0.9f],
            Indices = [0, 1, 2],
        });

        var evaluator = new SceneEvaluator();
        var added = FourDStudioCommands.AttachEngineBurns(document, evaluator);
        await Assert.That(added).IsEqualTo(1);
        var emitter = document.Nodes.OfType<EmitterNode>().Single();
        await Assert.That(emitter.ParentId).IsEqualTo(ship.Id);
        await Assert.That(emitter.Name).Contains("exit");
        await Assert.That(emitter.Transform.Position[2]).IsLessThan(-12.5f);

        var again = FourDStudioCommands.AttachEngineBurns(document, evaluator);
        await Assert.That(again).IsEqualTo(0);
    }

    [Test]
    public async Task Attach_engine_burns_to_aft_rcs_pods_when_a_model_has_no_main_nozzle()
    {
        var document = SceneDocument.CreateStage("BeeBurn");
        var models = document.Nodes.OfType<GroupNode>().First(group => group.Name == "Models");
        var bee = new GroupNode { Name = "Bee", ParentId = models.Id };
        document.Nodes.Add(bee);
        document.Models!.Add(new StageModel { Name = "Bee", GroupId = bee.Id, Path = "bee.cadjson" });
        document.Nodes.Add(new MeshNode
        {
            Name = "WB-RCS-P-AFT-POD",
            ParentId = bee.Id,
            Vertices = [-1.8f, 0.4f, -1.9f, -1.6f, 0.4f, -1.9f, -1.7f, 0.6f, -1.7f],
            Indices = [0, 1, 2],
        });
        document.Nodes.Add(new MeshNode
        {
            Name = "WB-RCS-S-AFT-POD",
            ParentId = bee.Id,
            Vertices = [1.6f, 0.4f, -1.9f, 1.8f, 0.4f, -1.9f, 1.7f, 0.6f, -1.7f],
            Indices = [0, 1, 2],
        });
        document.Nodes.Add(new MeshNode
        {
            Name = "WB-RCS-P-AFT-PAD",
            ParentId = bee.Id,
            Vertices = [-1.5f, 0.4f, -1.6f, -1.4f, 0.4f, -1.6f, -1.45f, 0.5f, -1.5f],
            Indices = [0, 1, 2],
        });
        document.Nodes.Add(new MeshNode
        {
            Name = "WB-RCS-P-FWD-POD",
            ParentId = bee.Id,
            Vertices = [-1.8f, 0.4f, 1.4f, -1.6f, 0.4f, 1.4f, -1.7f, 0.6f, 1.6f],
            Indices = [0, 1, 2],
        });

        var added = FourDStudioCommands.AttachEngineBurns(document, new SceneEvaluator());
        await Assert.That(added).IsEqualTo(2);
        var emitters = document.Nodes.OfType<EmitterNode>().ToArray();
        await Assert.That(emitters).Count().IsEqualTo(2);
        await Assert.That(emitters.All(emitter => emitter.Name.Contains("AFT-POD"))).IsTrue();
        await Assert.That(emitters.All(emitter => emitter.Scale < 0.3f)).IsTrue();
    }

    [Test]
    public async Task Publication_export_converts_stage_vertical_fov_to_horizontal()
    {
        var horizontal = FourDSceneExport.HorizontalFovFromVertical(38, 16.0 / 9.0);
        await Assert.That(horizontal).IsGreaterThan(60);
        await Assert.That(horizontal).IsLessThan(66);
        var roundTrip = CadCameraOptics.VerticalFovDeg(horizontal, 16.0 / 9.0);
        await Assert.That(roundTrip).IsEqualTo(38).Within(0.01);
    }

    [Test]
    public async Task Film_gate_keeps_a_centered_16_by_9_frame()
    {
        var wide = FourDFilmGateOverlay.Fit(928, 339);
        await Assert.That(wide.Height).IsEqualTo(339);
        await Assert.That(wide.Width).IsEqualTo(339 * 16.0 / 9.0).Within(0.01);
        await Assert.That(wide.X).IsGreaterThan(0);

        var tall = FourDFilmGateOverlay.Fit(800, 800);
        await Assert.That(tall.Width).IsEqualTo(800);
        await Assert.That(tall.Height).IsEqualTo(800 * 9.0 / 16.0).Within(0.01);
        await Assert.That(tall.Y).IsGreaterThan(0);
    }

    [Test]
    public async Task Export_presets_are_draft_1080_and_final_4k()
    {
        var draft = FourDSceneExport.SizeForPreset("draft");
        await Assert.That(draft.Width).IsEqualTo(1920);
        await Assert.That(draft.Height).IsEqualTo(1080);
        var final = FourDSceneExport.SizeForPreset("final");
        await Assert.That(final.Width).IsEqualTo(3840);
        await Assert.That(final.Height).IsEqualTo(2160);
    }

    [Test]
    public async Task Undo_snapshot_restores_placement_and_keeps_linked_meshes()
    {
        var document = SceneDocument.CreateStage("Undo");
        var group = new GroupNode { Name = "Ship" };
        document.Nodes.Add(group);
        var mesh = new MeshNode
        {
            Name = "Hull",
            ParentId = group.Id,
            Vertices = [0, 0, 0, 1, 0, 0, 0, 1, 0],
            Indices = [0, 1, 2],
        };
        document.Nodes.Add(mesh);
        document.Models!.Add(new StageModel
        {
            Name = "Ship",
            GroupId = group.Id,
            Path = "ship.cadjson",
            EntityIds = [group.Id, mesh.Id],
        });
        group.Transform.Position = [0, 0, 0];
        var snapshot = FourDStudioCommands.SnapshotStage(document);
        group.Transform.Position = [4, 1, 8];

        var restored = FourDStudioCommands.RestoreStage(snapshot, document);
        await Assert.That(restored.Find(group.Id)!.Transform.Position[0]).IsEqualTo(0);
        await Assert.That(restored.Find(mesh.Id)).IsNotNull();
        await Assert.That(restored.Models![0].EntityIds).Contains(mesh.Id);
    }
}
