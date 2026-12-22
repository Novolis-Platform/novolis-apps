using Avalonia.Controls;
using Avalonia.Layout;
using Novolis.Avalonia.GraphicalProfile;

namespace NovolisPdfReader.Desktop;

internal sealed class PasswordPromptWindow : Window
{
    readonly TextBox _password = new()
    {
        PasswordChar = '*',
        MinWidth = 280,
    };

    public PasswordPromptWindow(string message)
    {
        Title = "PDF password";
        Width = 420;
        Height = 180;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        GraphicalProfileBinding.Bind(this, BackgroundProperty, GraphicalProfile.BackgroundResourceKey);
        var open = new Button { Content = "Unlock" };
        var cancel = new Button { Content = "Cancel" };
        open.Click += (_, _) => Close(_password.Text);
        cancel.Click += (_, _) => Close(null);
        Content = new StackPanel
        {
            Margin = new Avalonia.Thickness(16),
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                _password,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children = { open, cancel },
                },
            },
        };
    }
}
