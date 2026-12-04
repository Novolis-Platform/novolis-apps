using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using Android.Views;
using Avalonia.Android;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using System.Runtime.Versioning;
using PresenceLedger.App;
using PresenceLedgerApp = PresenceLedger.App.App;

namespace PresenceLedger.Android;

/// <summary>The main Avalonia activity for the mobile product.</summary>
[Activity(
    Label = "Presence Ledger",
    MainLauncher = true,
    Exported = true,
    Theme = "@style/PresenceLedgerTheme",
    ConfigurationChanges = ConfigChanges.Orientation
        | ConfigChanges.ScreenSize
        | ConfigChanges.ScreenLayout
        | ConfigChanges.SmallestScreenSize
        | ConfigChanges.UiMode,
    WindowSoftInputMode = SoftInput.AdjustResize)]
public sealed class MainActivity : AvaloniaMainActivity
{
    const int ForegroundPermissionRequest = 7401;
    const int BackgroundPermissionRequest = 7402;
    bool _backgroundPermissionRequested;

    /// <summary>Activity currently able to show the legacy folder picker.</summary>
    public static MainActivity? Current { get; private set; }

    /// <inheritdoc />
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        Current = this;
        RequestObservationPermissions();
    }

    /// <inheritdoc />
    protected override void OnDestroy()
    {
        if (ReferenceEquals(Current, this))
            Current = null;
        base.OnDestroy();
    }

    /// <inheritdoc />
    protected override void OnResume()
    {
        base.OnResume();
        if (HasForegroundLocationPermission())
            StartObservationService();
        _ = RefreshTodayAsync();
    }

    static async Task RefreshTodayAsync()
    {
        try
        {
            // Let the foreground service claim the coordinator before the chip reads IsRunning.
            await Task.Delay(400).ConfigureAwait(false);
            await Dispatcher.UIThread.InvokeAsync(async () =>
            {
                var mainView = PresenceLedgerApp.Services.GetService<MainView>();
                if (mainView is not null)
                    await mainView.RefreshObservationSurfaceAsync().ConfigureAwait(true);
            }).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Resume must not crash the activity if Avalonia is still starting.
        }
    }

    /// <inheritdoc />
    public override void OnRequestPermissionsResult(
        int requestCode,
        string[] permissions,
        [GeneratedEnum] Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode == ForegroundPermissionRequest)
        {
            RequestBackgroundPermissionOrStart();
        }
        else if (requestCode == BackgroundPermissionRequest)
        {
            StartObservationService();
        }
    }

    /// <inheritdoc />
    protected override void OnActivityResult(
        int requestCode,
        Result resultCode,
        Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode == AndroidLegacyLedgerImport.RequestCode)
        {
            PresenceLedgerApp.Services
                .GetService<AndroidLegacyLedgerImport>()
                ?.Complete(resultCode, data);
        }
        else if (requestCode is AndroidLedgerBundleTransfer.ImportRequestCode
            or AndroidLedgerBundleTransfer.ExportRequestCode)
        {
            PresenceLedgerApp.Services
                .GetService<AndroidLedgerBundleTransfer>()
                ?.Complete(requestCode, resultCode, data);
        }
    }

    void RequestObservationPermissions()
    {
        var permissions = new List<string>
        {
            global::Android.Manifest.Permission.AccessCoarseLocation,
            global::Android.Manifest.Permission.AccessFineLocation,
        };

        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            permissions.Add(global::Android.Manifest.Permission.NearbyWifiDevices);
            permissions.Add(global::Android.Manifest.Permission.PostNotifications);
        }

        if (permissions.Any(permission => !IsGranted(permission)))
            RequestPermissions(permissions.ToArray(), ForegroundPermissionRequest);
        else
            RequestBackgroundPermissionOrStart();
    }

    void RequestBackgroundPermissionOrStart()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(29)
            && !IsBackgroundLocationGranted()
            && !_backgroundPermissionRequested)
        {
            _backgroundPermissionRequested = true;
            RequestPermissions(
                [global::Android.Manifest.Permission.AccessBackgroundLocation],
                BackgroundPermissionRequest);
            return;
        }

        StartObservationService();
    }

    [SupportedOSPlatform("android29.0")]
    bool IsBackgroundLocationGranted() =>
        IsGranted(global::Android.Manifest.Permission.AccessBackgroundLocation);

    bool HasForegroundLocationPermission() =>
        IsGranted(global::Android.Manifest.Permission.AccessFineLocation)
        || IsGranted(global::Android.Manifest.Permission.AccessCoarseLocation);

    bool IsGranted(string permission) =>
        CheckSelfPermission(permission) == Permission.Granted;

    void StartObservationService()
    {
        if (!HasForegroundLocationPermission())
            return;

        var intent = new Intent(this, typeof(PresenceObservationService));
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
            StartForegroundService(intent);
        else
            StartService(intent);
    }
}
