using Novolis.Modeling;

namespace FourDStudio.Unit;

public sealed class FourDCyclesPublicationTests
{
    [Test]
    [Arguments(3840, 2160, 1, StageProgramResolver.Single, 1, 3840, 2160)]
    [Arguments(3840, 2160, 4, StageProgramResolver.Single, 1, 3840, 2160)]
    [Arguments(3840, 2160, 2, StageProgramResolver.Stack, 2, 1920, 1080)]
    [Arguments(3840, 2160, 3, StageProgramResolver.Stack, 3, 1280, 720)]
    [Arguments(3840, 2160, 4, StageProgramResolver.Stack, 4, 960, 540)]
    [Arguments(3840, 2160, 4, StageProgramResolver.Grid, 4, 1920, 1080)]
    [Arguments(1920, 1080, 4, StageProgramResolver.Grid, 4, 960, 540)]
    [Arguments(1001, 601, 2, StageProgramResolver.Stack, 2, 1001, 601)]
    public async Task TileRastersPreserveCameraAspectAndSkipUnusedViews(
        int width, int height, int cameras, string layout, int tiles, int renderWidth, int renderHeight)
    {
        var sizes = FourDSceneExport.CycleTileSizes(width, height, cameras, layout);

        await Assert.That(sizes.Length).IsEqualTo(tiles);
        foreach (var size in sizes)
            await Assert.That(size).IsEqualTo((renderWidth, renderHeight));
    }

    [Test]
    [Arguments(2, StageProgramResolver.Stack)]
    [Arguments(3, StageProgramResolver.Stack)]
    [Arguments(4, StageProgramResolver.Grid)]
    public async Task TileSizedRendersKeepExistingLetterboxAndCameraOrder(int count, string layout)
    {
        const int width = 192;
        const int height = 108;
        var sizes = FourDSceneExport.CycleTileSizes(width, height, count, layout);
        var native = sizes.Select((size, i) => Solid(size.Width, size.Height, i)).ToArray();
        var oversized = sizes.Select((_, i) => Solid(width, height, i)).ToArray();
        var previous = FourDSceneExport.CompositePublicationTiles(oversized, width, height, layout);
        var current = StageProgramResolver.Composite(native, sizes, width, height, layout);

        await Assert.That(current.AsSpan().SequenceEqual(previous)).IsTrue();
    }

    static byte[] Solid(int width, int height, int camera)
    {
        var pixels = new byte[width * height * 4];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = (byte)(100 + camera * 20);
            pixels[i + 3] = 255;
        }
        return pixels;
    }
}
