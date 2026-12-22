using Avalonia;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Novolis.Avalonia.Reach;
using Novolis.Reach.Client;

namespace Novolis.Reach.Client.Linux;

internal static class Program
{
    public static void Main(string[] args)
    {
        using var host = Host.CreateDefaultBuilder(args)
            .ConfigureServices(services =>
            {
                services.AddSingleton<ReachClientSession>();
                services.AddSingleton<IReachVideoPresenter>(
                    _ => new H264ReachVideoPresenter(
                        static (width, height) => new OpenH264FrameDecoder(width, height)));
                services.AddSingleton<ReachClientView>();
            })
            .Build();

        App.Services = host.Services;
        host.Start();
        try
        {
            AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .LogToTrace()
                .StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            host.StopAsync().GetAwaiter().GetResult();
        }
    }
}
