using Android.App;
using Android.Content;
using Android.Content.PM;

namespace PresenceLedger.Android;

/// <summary>
/// Restarts the location foreground service after boot when background
/// location was already granted. Does not prompt for new permissions.
/// </summary>
[BroadcastReceiver(
    Name = "com.novolis.presenceledger.PresenceBootReceiver",
    Exported = true,
    Enabled = true,
    DirectBootAware = false)]
[IntentFilter(
    new[]
    {
        Intent.ActionBootCompleted,
        Intent.ActionLockedBootCompleted,
        "android.intent.action.QUICKBOOT_POWERON",
    })]
public sealed class PresenceBootReceiver : BroadcastReceiver
{
    /// <inheritdoc />
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent?.Action is null)
            return;

        if (!HasBackgroundLocation(context))
            return;

        var service = new Intent(context, typeof(PresenceObservationService));
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
            context.StartForegroundService(service);
        else
            context.StartService(service);
    }

    static bool HasBackgroundLocation(Context context)
    {
        var fine = context.CheckSelfPermission(global::Android.Manifest.Permission.AccessFineLocation)
            == Permission.Granted;
        var coarse = context.CheckSelfPermission(global::Android.Manifest.Permission.AccessCoarseLocation)
            == Permission.Granted;
        if (!fine && !coarse)
            return false;

        if (!OperatingSystem.IsAndroidVersionAtLeast(29))
            return true;

        return context.CheckSelfPermission(global::Android.Manifest.Permission.AccessBackgroundLocation)
            == Permission.Granted;
    }
}
