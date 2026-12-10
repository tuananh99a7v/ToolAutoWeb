using Microsoft.Extensions.Configuration;
using Serilog;

namespace ToolAutoWeb.Infrastructure.Logging;

public static class SerilogConfigurator
{
    /// <summary>
    /// Builds a Serilog logger from the "Serilog" section of appsettings.json
    /// (console + rolling file sinks), falling back to sane defaults if absent.
    /// </summary>
    public static Serilog.ILogger CreateLogger(IConfiguration configuration)
    {
        // Absolute path based on the app's base directory (not the process's current
        // working directory, which varies depending on how/where it's launched).
        var logPath = Path.Combine(AppContext.BaseDirectory, "logs", "toolautoweb-.log");

        return new LoggerConfiguration()
            .ReadFrom.Configuration(configuration)
            .Enrich.FromLogContext()
            .WriteTo.Console()
            .WriteTo.File(
                logPath,
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14)
            .CreateLogger();
    }
}
