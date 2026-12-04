using System.Text;
using BooksWriterStudio.Services;
using Novolis.Manuscript;

namespace BooksWriterStudio.Unit;

public sealed class ChapterSourceTests
{
    const string Source = "---\r\n# author comment\r\nstatus: draft\r\npov: Mara\r\n---\r\n# Harbor\r\n\r\n> [!date] 2140.4 [!time] evening\r\n> [!notes] private note\r\n\r\n> Ordinary prose quotation.\r\n";

    [Test]
    public async Task Only_the_reader_projection_filters_metadata()
    {
        await Assert.That(ChapterDraft.Open(Source).Source).IsEqualTo(Source);
        foreach (var dateline in new[] { false, true })
        {
            var preview = ChapterDraft.ForReading(Source, includeDateline: dateline);
            await Assert.That(preview.Contains("private note")).IsFalse();
            await Assert.That(preview.Contains("status:")).IsFalse();
            await Assert.That(preview.Contains("2140.4")).IsEqualTo(dateline);
            await Assert.That(preview.Contains("> Ordinary prose quotation.")).IsTrue();
            await Assert.That(preview.Split("# Harbor").Length).IsEqualTo(2);
        }
    }

    [Test]
    public async Task Reading_hides_author_boxes_in_prose_but_keeps_examples_and_normal_quotes()
    {
        const string source = "# Harbor\n\nText.\n\n> [!editors-notes] secret\n> another secret\n\n> Literal quotation\n\n```markdown\n> [!notes] example\n```\n";
        var preview = ChapterDraft.ForReading(source);
        await Assert.That(ChapterDraft.Open(source).Source).IsEqualTo(source);
        await Assert.That(preview.Contains("secret")).IsFalse();
        await Assert.That(preview.Contains("> Literal quotation")).IsTrue();
        await Assert.That(preview.Contains("> [!notes] example")).IsTrue();
    }

    [Test]
    public async Task Prose_only_recovery_from_an_older_studio_preserves_the_original_header()
    {
        const string prefix = "---\npov: Mara\n---\n# Harbor\n\n> [!notes] Author only\n\n";
        await Assert.That(ChapterDraft.RestoreLegacySnapshot(prefix + "Original", "Revised"))
            .IsEqualTo(prefix + "Revised");
        var windows = prefix.ReplaceLineEndings("\r\n");
        await Assert.That(ChapterDraft.RestoreLegacySnapshot(windows + "Original", "Revised"))
            .IsEqualTo(windows + "Revised");
        await Assert.That(ChapterDraft.RestoreLegacySnapshot(Source, Source)).IsEqualTo(Source);
    }

    [Test]
    public async Task Recovery_can_remove_the_entire_header_without_reinstating_disk_metadata()
    {
        var root = Directory.CreateTempSubdirectory("studio-recovery-");
        try
        {
            File.WriteAllText(Path.Combine(root.FullName, "manuscript.yaml"), "protocol: novolis.manuscript\nversion: 1\n");
            Directory.CreateDirectory(Path.Combine(root.FullName, "src"));
            if (!ManuscriptWorkspace.TryOpen(root.FullName, out var workspace) || workspace is null)
                throw new InvalidOperationException("Could not open fixture workspace.");
            var path = Path.Combine(root.FullName, "chapter.md");
            File.WriteAllText(path, Source);
            using var session = new WriterSession();
            session.OpenWorkspace(workspace);
            var legacy = new Novolis.IO.Recovery.ContentRecoveryStore(Path.Combine(workspace.ContentRoot, ".writer", "recovery"));
            legacy.WriteSnapshot(path, "Older prose");
            session.RecoveryStore!.WriteSnapshot(path, "Only the new prose.\n");
            await Assert.That(session.GetRecovery(path, Source)?.Content).IsEqualTo("Only the new prose.\n");
            session.ClearRecovery(path);
            await Assert.That(session.GetRecovery(path, Source) is null).IsTrue();
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Invalid_source_stays_editable_and_a_corrected_save_round_trips(bool bom)
    {
        var root = Directory.CreateTempSubdirectory("studio-source-");
        try
        {
            var path = Path.Combine(root.FullName, "chapter.md");
            var encoding = new UTF8Encoding(bom);
            File.WriteAllText(path, Source, encoding);
            var original = File.ReadAllBytes(path);
            using var session = new WriterSession();
            session.SelectChapter(new ChapterInfo("one", "Harbor", default, 1, path));
            session.LoadChapterText(Source);
            session.EditorText = Source.Replace("pov:", "unknowntypo:");
            await Assert.That(() => session.SaveCurrent()).ThrowsExactly<InvalidDataException>();
            await Assert.That(session.IsDirty).IsTrue();
            await Assert.That(session.EditorText.Contains("unknowntypo:")).IsTrue();
            await Assert.That(File.ReadAllBytes(path).SequenceEqual(original)).IsTrue();
            session.EditorText = Source.Replace("[!notes]", "[!nonsense]");
            await Assert.That(() => session.SaveCurrent()).ThrowsExactly<InvalidDataException>();

            var corrected = Source.Replace("pov: Mara", "pov: Ivo").Replace("private note", "revised note");
            session.EditorText = corrected;
            session.SaveCurrent();
            await Assert.That(session.IsDirty).IsFalse();
            await Assert.That(File.ReadAllText(path)).IsEqualTo(corrected);
            await Assert.That(File.ReadAllBytes(path).SequenceEqual(encoding.GetPreamble().Concat(encoding.GetBytes(corrected)))).IsTrue();
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
