using Microsoft.Extensions.Configuration;

namespace ToolAutoWeb.Infrastructure.Configuration;

public static class ConfigurationFactory
{
    public static IConfiguration Build(string basePath, string[] args) =>
        new ConfigurationBuilder()
            .SetBasePath(basePath)
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
            .AddEnvironmentVariables(prefix: "TOOLAUTOWEB_")
            .AddCommandLine(args)
            .Build();
}
