using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using BooksWriterStudio.Ui;

namespace BooksWriterStudio.Unit;

/// <summary>Exercise the actual PDF actions in the headless screenshot application's control tree.</summary>
internal static class PdfViewerChecks
{
    public static void Verify(IReadOnlyList<byte[]> pages, IReadOnlyList<byte[]> packetPages)
    {
        var surface = new StudioSurface();
        var editor = new TextBox();
        var window = new Window { Width = 1000, Height = 750, Content = surface };
        var requests = new List<string?>();
        surface.SavePdfRequested += (_, path) => requests.Add(path);
        window.Show();
        try
        {
            foreach (var layout in new[] { PreviewLayout.Full, PreviewLayout.Split })
            {
                surface.ShowPage(new PagePresentation
                {
                    Room = EditorRoom.Reader, PreviewRender = PreviewRender.Pdf,
                    PreviewLayout = layout, PreviewPages = pages, ChaptersOpen = true,
                }, editor);
                VerifyClick(null);

                surface.ShowPreview(new PreviewPresentation
                {
                    Layout = layout, Render = PreviewRender.Pdf, PdfPages = pages,
                }, editor);
                VerifyClick(null);
            }

            var packetPath = Path.Combine(Path.GetTempPath(), "pdf-viewer-packet.pdf");
            var packet = new PacketPresentation { Created = true, OutputPath = packetPath, Pages = packetPages };
            surface.ShowPacket(packet);
            VerifyClick(packetPath);
            surface.ShowPage(new PagePresentation { SendOpen = true, Packet = packet }, editor);
            VerifyClick(packetPath);

            surface.ShowPage(new PagePresentation { Room = EditorRoom.Reader, PreviewRender = PreviewRender.Markdown }, editor);
            if (SaveButtons().Length != 0)
                throw new InvalidOperationException("The Markdown preview offered to save a PDF.");
            surface.ShowPacket(new PacketPresentation());
            if (SaveButtons().Length != 0)
                throw new InvalidOperationException("The packet offered to save before a PDF existed.");
        }
        finally
        {
            window.Close();
        }

        Button[] SaveButtons()
        {
            window.UpdateLayout();
            return window.GetVisualDescendants().OfType<Button>()
                .Where(b => b.IsEffectivelyVisible && b.Content is TextBlock { Text: "Save PDF" }).ToArray();
        }

        void VerifyClick(string? expected)
        {
            var save = SaveButtons().Single();
            if (!save.IsEnabled || save.Bounds.Width <= 0 || save.Bounds.Height <= 0)
                throw new InvalidOperationException("The PDF viewer has no visible, enabled Save PDF button.");
            requests.Clear();
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (requests.Count != 1 || requests[0] != expected)
                throw new InvalidOperationException("Save PDF did not select the document in its viewer.");
        }
    }
}
