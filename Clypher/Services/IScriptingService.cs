namespace Clypher.Services;

public interface IScriptingService
{
    Task<string> ExecuteAsync(string script, string content, CancellationToken ct = default);
}
