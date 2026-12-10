using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ToolAutoWeb.Core.Abstractions;
using ToolAutoWeb.Core.Models;

namespace ToolAutoWeb.Automation;

public sealed class TaskRunnerFactory : ITaskRunnerFactory
{
    private readonly IContextFactory _contextFactory;
    private readonly ILoginFlow _loginFlow;
    private readonly TaskRunnerOptions _options;
    private readonly ILoggerFactory _loggerFactory;

    public TaskRunnerFactory(
        IContextFactory contextFactory,
        ILoginFlow loginFlow,
        IOptions<TaskRunnerOptions> options,
        ILoggerFactory loggerFactory)
    {
        _contextFactory = contextFactory;
        _loginFlow = loginFlow;
        _options = options.Value;
        _loggerFactory = loggerFactory;
    }

    public ITaskRunner Create(SessionConfig config, IProgress<SessionState> progress) => new TaskRunner(
        config,
        _contextFactory,
        _loginFlow,
        _options,
        progress,
        _loggerFactory.CreateLogger<TaskRunner>());
}
