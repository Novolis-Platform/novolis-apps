using Android.App;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;
using SinsOfACapitalismTycoon.Ui;

namespace SinsOfACapitalismTycoon.Android;

/// <summary>Android application host for the shared Sins Avalonia application.</summary>
[Application]
public class MainApplication : AvaloniaAndroidApplication<App>
{
    protected MainApplication(nint javaReference, JniHandleOwnership transfer)
        : base(javaReference, transfer)
    {
    }

    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) =>
        base.CustomizeAppBuilder(builder).LogToTrace();
}
