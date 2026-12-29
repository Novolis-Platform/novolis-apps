using Novolis.Cad.Primitives;

namespace CadStudio.Unit;

public sealed class CadStudioSceneRefreshTests
{
    [Test]
    public async Task NeedsRebuild_WhenStampChangesOrSceneIsEmpty()
    {
        var document = new CadDocument { Name = "refresh" };
        document.Entities.Add(new CadEntity
        {
            Name = "Box",
            Kind = "box",
            Center = [0f, 0.5f, 0f],
            HalfExtents = [0.5f, 0.5f, 0.5f],
        });
        document.ModifiedAt = "2026-12-29T00:00:00Z";
        var stamp = CadDocumentStamp.Compute(document);

        await Assert.That(CadStudioSceneRefresh.NeedsRebuild(stamp, stamp, sceneEmpty: false)).IsFalse();
        await Assert.That(CadStudioSceneRefresh.NeedsRebuild(stamp, stamp, sceneEmpty: true)).IsTrue();

        document.Entities.Add(new CadEntity
        {
            Name = "Box 2",
            Kind = "box",
            Center = [2f, 0.5f, 0f],
            HalfExtents = [0.5f, 0.5f, 0.5f],
        });
        document.ModifiedAt = "2026-12-29T00:00:01Z";
        await Assert.That(CadStudioSceneRefresh.NeedsRebuild(document, stamp, sceneEmpty: false)).IsTrue();
    }
}
