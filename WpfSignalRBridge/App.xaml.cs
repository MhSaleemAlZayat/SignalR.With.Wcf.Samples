using System;
using System.Windows;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using WpfSignalRBridge.SignalR;
using WpfSignalRBridge.Wcf;

namespace WpfSignalRBridge;

public partial class App : Application
{
    private WebApplication? _signalRApp;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://localhost:5056");
        builder.Services.AddSignalR(options => options.EnableDetailedErrors = true);
        builder.Services.AddSingleton<WcfSignalRCoordinator>();
        builder.Services.AddSingleton<MainWindow>();

        _signalRApp = builder.Build();
        _signalRApp.MapHub<SignalRBridgeHub>("/bridgeHub");
        _signalRApp.MapGet("/", () => "SignalR bridge is running.");

        _signalRApp.StartAsync().GetAwaiter().GetResult();

        var mainWindow = _signalRApp.Services.GetRequiredService<MainWindow>();
        MainWindow = mainWindow;
        mainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_signalRApp != null)
        {
            if (_signalRApp.Services.GetService(typeof(WcfSignalRCoordinator)) is IDisposable coordinator)
            {
                coordinator.Dispose();
            }

            _signalRApp.StopAsync().GetAwaiter().GetResult();
            _signalRApp.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }

        base.OnExit(e);
    }
}
