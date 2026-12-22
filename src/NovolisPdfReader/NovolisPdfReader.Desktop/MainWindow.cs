using Avalonia.Controls;
using Novolis.Avalonia.GraphicalProfile;

namespace NovolisPdfReader.Desktop;

internal sealed class MainWindow : Window
{
    public MainWindow()
    {
        Title = "Novolis PDF Reader";
        Width = 1100;
        Height = 800;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        GraphicalProfileBinding.Bind(this, BackgroundProperty, GraphicalProfile.BackgroundResourceKey);
        FontFamily = GraphicalProfile.BodyFont;
        GraphicalProfileBinding.Bind(this, ForegroundProperty, GraphicalProfile.TextResourceKey);
        Content = new PdfReaderView(Program.StartupPath);
    }
}
