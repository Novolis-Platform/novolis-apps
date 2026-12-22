using Avalonia.Controls;
using Novolis.Avalonia.GraphicalProfile;

namespace Merglyph.Desktop;

internal sealed class MainWindow : Window
{
    public MainWindow()
    {
        Title = "Merglyph";
        Width = 1200;
        Height = 800;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        GraphicalProfileBinding.Bind(this, BackgroundProperty, GraphicalProfile.BackgroundResourceKey);
        FontFamily = GraphicalProfile.BodyFont;
        GraphicalProfileBinding.Bind(this, ForegroundProperty, GraphicalProfile.TextResourceKey);
        Content = new MerglyphView(Program.StartupPath);
    }
}
