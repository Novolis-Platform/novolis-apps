using Avalonia.Controls;
using BooksWriterStudio.Shell;

namespace BooksWriterStudio;

internal sealed class MainWindow : Window
{
    public MainWindow(WriterShell shell)
    {
        Title = "Books Writer Studio";
        Width = 1480;
        Height = 920;
        shell.Attach(this);
    }
}
