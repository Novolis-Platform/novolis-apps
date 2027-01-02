using System.Numerics;
using FourDStudio;
using Novolis.Agent.Core;
using Novolis.Avalonia.Modeling.Session;
using Novolis.Modeling;

namespace FourDStudio.Unit;

public sealed class FourDGpuPublicationTests
{
    [Test]
    public async Task Gpu_actions_are_registered_beside_the_cycles_master()
    {
        var session = new SceneSessionService();
        session.ReplaceDocument(SceneDocument.CreateStage("GpuActions"), path: null);
        var host = new FourDStudioSession(session);
        var ids = host.Actions().Actions.Select(action => action.Id).ToArray();

        await Assert.That(ids).Contains(SceneSessionActionIds.SaveRenderPng);
        await Assert.That(ids).Contains(FourDStudioSession.SaveGpuRenderPngAction);
        await Assert.That(ids).Contains(FourDStudioSession.ExportGpuVideoAction);
        var gpuStillAction = FourDStudioSession.SaveGpuRenderPngAction;
        var gpuVideoAction = FourDStudioSession.ExportGpuVideoAction;
        await Assert.That(gpuStillAction).IsEqualTo("saverendergpupng");
        await Assert.That(gpuVideoAction).IsEqualTo("exportgpuvideo");
    }

    [Test]
    public async Task Publication_png_uses_the_FourD_host_and_never_raises_the_preview_request()
    {
        var session = new SceneSessionService();
        var previewRequested = false;
        session.SaveRenderPngRequested += _ => previewRequested = true;
        string? rendered = null;
        var host = new FourDStudioSession(session)
        {
            RenderPublicationAsync = path =>
            {
                rendered = path;
                return Task.FromResult(true);
            },
        };
        var output = Path.Combine(Path.GetTempPath(), "publication.png");
        var result = host.Execute(new AgentCommand { ActionId = SceneSessionActionIds.SaveRenderPng, Path = output });

        await Assert.That(result.Ok).IsTrue();
        await Assert.That(rendered).IsEqualTo(output);
        await Assert.That(previewRequested).IsFalse();
    }

    [Test]
    public async Task Gpu_output_names_stay_beside_cycles_files()
    {
        var stillName = FourDSceneExport.GpuStillSuggestedName;
        var videoName = FourDSceneExport.GpuVideoSuggestedName;
        await Assert.That(stillName).IsEqualTo("scene-gpu.png");
        await Assert.That(videoName).IsEqualTo("scene-gpu.mp4");
        await Assert.That(FourDSceneExport.GpuOutputPath(@"D:\renders\scene.png"))
            .IsEqualTo(@"D:\renders\scene-gpu.png");
        await Assert.That(FourDSceneExport.GpuOutputPath(@"D:\renders\scene-gpu.mp4"))
            .IsEqualTo(@"D:\renders\scene-gpu.mp4");
    }

    [Test]
    public async Task Gpu_backend_reloads_when_state_or_lighting_changes()
    {
        var first = FourDSceneExport.GpuSceneNeedsReload(null, null, "closed", "sun");
        var same = FourDSceneExport.GpuSceneNeedsReload("closed", "sun", "closed", "sun");
        var stateChanged = FourDSceneExport.GpuSceneNeedsReload("closed", "sun", "open", "sun");
        var lightingChanged = FourDSceneExport.GpuSceneNeedsReload("closed", "sun", "closed", "night");
        await Assert.That(first).IsTrue();
        await Assert.That(same).IsFalse();
        await Assert.That(stateChanged).IsTrue();
        await Assert.That(lightingChanged).IsTrue();
        var cycles = FourDPublicationBackend.Cycles;
        var gpu = FourDPublicationBackend.Gpu;
        await Assert.That(cycles).IsNotEqualTo(gpu);
        var videoScale = FourDSceneExport.GpuScale(1920, video: true);
        var stillScale = FourDSceneExport.GpuScale(1920, video: false);
        var finalVideoScale = FourDSceneExport.GpuScale(3840, video: true);
        await Assert.That(videoScale).IsEqualTo(1);
        await Assert.That(stillScale).IsEqualTo(2);
        await Assert.That(finalVideoScale).IsEqualTo(1);
    }

    [Test]
    public async Task Instance_pose_maps_uploaded_vertices_into_the_current_world()
    {
        var uploaded = Matrix4x4.CreateRotationX(.4f) * Matrix4x4.CreateTranslation(2, 3, 5);
        var world = Matrix4x4.CreateRotationY(1.2f) * Matrix4x4.CreateTranslation(-7, 11, 13);
        var vertex = new Vector3(1, 2, 3);
        var poses = FourDSceneExport.GpuRelativePoses([uploaded, world], [world, world])!;
        var moved = Vector3.Transform(Vector3.Transform(vertex, uploaded), poses[0]);
        await Assert.That(Vector3.Distance(moved, Vector3.Transform(vertex, world))).IsLessThan(1e-5f);
        await Assert.That(poses[1]).IsEqualTo(Matrix4x4.Identity);

        var singular = FourDSceneExport.GpuRelativePoses([Matrix4x4.CreateScale(0)], [world]);
        await Assert.That(singular).IsNull();
    }

    [Test]
    public async Task Multicamera_tiles_composite_without_a_graphics_context()
    {
        var left = Solid(4, 4, 255, 0, 0);
        var right = Solid(4, 4, 0, 0, 255);
        var single = FourDSceneExport.CompositePublicationTiles([left], 4, 4, StageProgramResolver.Single);
        await Assert.That(single).IsEquivalentTo(left);

        var stacked = FourDSceneExport.CompositePublicationTiles([left, right], 4, 4, StageProgramResolver.Stack);
        var stackedLength = stacked.Length;
        var top = (0 * 4 + 1) * 4;
        var bottom = (3 * 4 + 1) * 4;
        var topRed = stacked[top];
        var topBlue = stacked[top + 2];
        var bottomRed = stacked[bottom];
        var bottomBlue = stacked[bottom + 2];
        await Assert.That(stackedLength).IsEqualTo(4 * 4 * 4);
        await Assert.That(topRed).IsEqualTo((byte)255);
        await Assert.That(topBlue).IsEqualTo((byte)0);
        await Assert.That(bottomRed).IsEqualTo((byte)0);
        await Assert.That(bottomBlue).IsEqualTo((byte)255);
    }

    static byte[] Solid(int width, int height, byte r, byte g, byte b)
    {
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = r;
            pixels[i + 1] = g;
            pixels[i + 2] = b;
            pixels[i + 3] = 255;
        }

        return pixels;
    }
}
