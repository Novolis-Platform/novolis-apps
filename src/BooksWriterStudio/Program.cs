using System.Runtime.Versioning;
using Avalonia;
using BooksWriterStudio.Services;
using BooksWriterStudio.Shell;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Novolis.Audio.Voice;
using Novolis.Avalonia.Mobile;
using Novolis.Avalonia.Mobile.Desktop;
using Novolis.Avalonia.Speech;
using Novolis.IO.Git;
using Novolis.Logging.Agent;
using Novolis.Logging.Core;
using Novolis.Manuscript.Export.Audio;

namespace BooksWriterStudio;

internal static class Program
{
    static IHost ApplicationHost { get; set; } = null!;

    internal static MainWindow CreateMainWindow() => ApplicationHost.Services.GetRequiredService<MainWindow>();

    [STAThread]
    public static void Main(string[] args)
    {
        CrashLog.Install();

        try
        {
            var startupFolder = args.Length > 0 && Directory.Exists(args[0]) ? Path.GetFullPath(args[0]) : null;
            using var host = Host.CreateDefaultBuilder(args)
                .ConfigureServices(services =>
                {
                    services.AddRemoteLogging();
                    AddWriterStudioServices(services, startupFolder);
                    if (OperatingSystem.IsWindows())
                        AddWriterStudioPlatformServices(services);
                })
                .Build();

            ApplicationHost = host;
            host.Start();
            LoggingSurface? logs = null;
            try
            {
                logs = LoggingSurface.TryAttachFromEnvironment(host.Services.GetRequiredService<RemoteLogHub>());
            }
            catch (Exception ex)
            {
                // A busy logging port is not a reason to skip the window.
                System.Diagnostics.Trace.TraceWarning($"Logging surface did not attach: {ex.Message}");
            }

            try
            {
                BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            }
            finally
            {
                if (logs is not null)
                    logs.DisposeAsync().AsTask().GetAwaiter().GetResult();
                host.StopAsync().GetAwaiter().GetResult();
            }
        }
        catch (Exception ex)
        {
            CrashLog.WriteAndOpen(ex, "Program.Main");
            Environment.ExitCode = 1;
        }
    }

    internal static void AddWriterStudioServices(IServiceCollection services, string? startupFolder = null)
    {
        services.AddSingleton(new WriterStartup(startupFolder));
        services.AddSingleton<WriterSettingsStore>();
        services.AddSingleton<WriterSession>();
        services.AddSingleton<WriterLibrary>();
        services.AddSingleton<ChapterInsertionService>();
        services.AddSingleton<SpellService>();
        services.AddTransient<BookContent>();
        services.AddSingleton<GitRepositoryService>();
        services.AddSingleton<BookChanges>();
        services.AddSingleton<BookWork>();
        services.TryAddSingleton<IVoiceService, StudioDeviceVoice>();
        if (!OperatingSystem.IsWindows())
            services.TryAddSingleton<ISecureTokenStore, SessionSpeechStore>();
        services.AddNovolisSpeech();
        services.AddSingleton<ISynthesizer, SpeechFrontSynthesizer>();
        services.AddSingleton<IAudioPlayer, NaudioMp3Player>();
        services.AddSingleton<SpeechPreview>();
        services.AddSingleton<WriterSpeech>();
        services.AddTransient<WriterShell>();
        services.AddTransient<MainWindow>();
    }

    [SupportedOSPlatform("windows")]
    internal static void AddWriterStudioPlatformServices(IServiceCollection services)
    {
        services.AddNovolisMobileDesktop("BooksWriterStudio");
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace()
            .AfterSetup(_ => CrashLog.InstallAvalonia(Avalonia.Threading.Dispatcher.UIThread));
}
