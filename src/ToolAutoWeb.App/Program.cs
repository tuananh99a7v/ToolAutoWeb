using Avalonia;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using ToolAutoWeb.App.Configuration;
using ToolAutoWeb.App.ViewModels;
using ToolAutoWeb.Automation;
using ToolAutoWeb.Core.Abstractions;
using ToolAutoWeb.Core.Models;
using ToolAutoWeb.Infrastructure.Configuration;
using ToolAutoWeb.Infrastructure.Logging;
using ToolAutoWeb.Infrastructure.Storage;

namespace ToolAutoWeb.App;

internal static class Program
{
    private static ServiceProvider? _serviceProvider;

    public static IServiceProvider Services => _serviceProvider!;

    [STAThread]
    public static void Main(string[] args)
    {
        var configuration = ConfigurationFactory.Build(AppContext.BaseDirectory, args);

        Log.Logger = SerilogConfigurator.CreateLogger(configuration);

        try
        {
            var services = new ServiceCollection();
            ConfigureServices(services, configuration);
            _serviceProvider = services.BuildServiceProvider();

            RegisterSessionsFromFile(Services, Path.Combine(AppContext.BaseDirectory, "sessions.json"));

            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            // Cascades to every singleton's Dispose/DisposeAsync — in particular
            // BrowserManager, so the Chromium process it launched doesn't get
            // leaked as an orphan when the app window closes normally.
            _serviceProvider?.DisposeAsync().AsTask().GetAwaiter().GetResult();
            Log.CloseAndFlush();
        }
    }

    private static void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddLogging(builder => builder.AddSerilog(dispose: true));

        services.Configure<AutomationOptions>(configuration.GetSection("Automation"));
        services.Configure<TaskRunnerOptions>(configuration.GetSection("TaskRunner"));

        services.AddSingleton<IBrowserManager, BrowserManager>();
        services.AddSingleton<IStorageStateStore, FileStorageStateStore>();
        services.AddSingleton<IContextFactory, ContextFactory>();
        services.AddSingleton<ILoginFlow, LoginFlow>();
        services.AddSingleton<ITaskRunnerFactory, TaskRunnerFactory>();
        services.AddSingleton<ISessionScheduler, SessionScheduler>();

        services.AddSingleton<MainViewModel>();
    }

    private static void RegisterSessionsFromFile(IServiceProvider services, string sessionsPath)
    {
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("Startup");
        if (!File.Exists(sessionsPath))
        {
            logger.LogWarning("Không tìm thấy {Path}, chưa có session nào được đăng ký.", sessionsPath);
            return;
        }

        var scheduler = services.GetRequiredService<ISessionScheduler>();
        var configs = SessionConfigLoader.LoadFromFile(sessionsPath);
        foreach (var config in configs)
        {
            scheduler.Register(config);
        }

        logger.LogInformation("Đã đăng ký {Count} session từ {Path}", configs.Count, sessionsPath);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<global::ToolAutoWeb.App.App>()
        .UsePlatformDetect()
        .WithInterFont()
        .LogToTrace();
}
