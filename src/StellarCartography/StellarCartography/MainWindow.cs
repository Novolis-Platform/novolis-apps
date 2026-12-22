using Avalonia.Controls;
using Novolis.Avalonia.GraphicalProfile;

namespace StellarCartography;

public sealed class MainWindow : Window
{
    public MainWindow()
    {
        Title = "Universe";
        Width = 1200;
        Height = 800;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        GraphicalProfileBinding.Bind(this, BackgroundProperty, GraphicalProfile.BackgroundResourceKey);
        FontFamily = GraphicalProfile.BodyFont;
        GraphicalProfileBinding.Bind(this, ForegroundProperty, GraphicalProfile.TextResourceKey);
    }
}
