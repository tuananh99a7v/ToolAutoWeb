using ToolAutoWeb.Core.Models;

namespace ToolAutoWeb.Core.Abstractions;

public interface ITaskRunnerFactory
{
    ITaskRunner Create(SessionConfig config, IProgress<SessionState> progress);
}
