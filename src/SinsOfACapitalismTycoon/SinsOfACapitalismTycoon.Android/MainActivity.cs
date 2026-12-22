using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Avalonia;
using Avalonia.Android;
using Avalonia.Controls.ApplicationLifetimes;
using SinsOfACapitalismTycoon.Ui;

namespace SinsOfACapitalismTycoon.Android;

/// <summary>Main Avalonia activity for the Sins mobile bridge.</summary>
[Activity(
    Label = "Sins of a Capitalism Tycoon",
    Theme = "@style/MainTheme",
    MainLauncher = true,
    Exported = true,
    LaunchMode = LaunchMode.SingleTop,
    Icon = "@mipmap/ic_launcher",
    RoundIcon = "@mipmap/ic_launcher",
    WindowSoftInputMode = SoftInput.AdjustResize,
    ConfigurationChanges = ConfigChanges.Orientation
        | ConfigChanges.ScreenSize
        | ConfigChanges.ScreenLayout
        | ConfigChanges.SmallestScreenSize
        | ConfigChanges.UiMode)]
public sealed class MainActivity : AvaloniaMainActivity
{
    /// <inheritdoc />
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        BackRequested += OnAndroidBackRequested;
    }

    /// <inheritdoc />
    protected override void OnDestroy()
    {
        BackRequested -= OnAndroidBackRequested;
        base.OnDestroy();
    }

    private void OnAndroidBackRequested(object? sender, AndroidBackRequestedEventArgs e)
    {
        // During Avalonia root swaps / cold start MainView can be null — consume back so the
        // activity is not finished while UiTestAutomationBridge also reports a null root.
        if (Avalonia.Application.Current?.ApplicationLifetime is ISingleViewApplicationLifetime
            {
                MainView: MobileView mobile
            })
        {
            _ = mobile.TryHandleBack();
        }

        // Always stay in-app while this activity hosts the captain bridge.
        e.Handled = true;
    }
}
