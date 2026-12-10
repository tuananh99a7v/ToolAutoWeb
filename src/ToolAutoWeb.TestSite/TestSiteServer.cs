using System.Collections.Concurrent;
using System.Net;
using System.Text;

namespace ToolAutoWeb.TestSite;

/// <summary>
/// Minimal cookie-based login site for lab/testing purposes only.
/// In-memory users, no HTTPS/CSRF/rate-limiting — never deploy this.
/// Used as the "web app test của tôi" target for LoginFlow/TaskRunner.
/// </summary>
public sealed class TestSiteServer : IAsyncDisposable
{
    private static readonly Dictionary<string, string> ValidUsers = new()
    {
        ["demo1"] = "pass1",
        ["demo2"] = "pass2",
    };

    private readonly HttpListener _listener = new();
    private readonly string _wwwroot;
    private readonly ConcurrentDictionary<string, string> _activeTokens = new();
    private CancellationTokenSource? _cts;
    private Task? _acceptLoop;

    public TestSiteServer(int port, string? wwwroot = null)
    {
        Port = port;
        _wwwroot = wwwroot ?? Path.Combine(AppContext.BaseDirectory, "wwwroot");
        _listener.Prefixes.Add($"http://localhost:{port}/");
    }

    public int Port { get; }

    public string BaseUrl => $"http://localhost:{Port}";

    public Task StartAsync()
    {
        _listener.Start();
        _cts = new CancellationTokenSource();
        _acceptLoop = AcceptLoopAsync(_cts.Token);
        return Task.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        _cts?.Cancel();
        _listener.Stop();
        if (_acceptLoop is not null)
        {
            try { await _acceptLoop; } catch (OperationCanceledException) { }
        }
        _listener.Close();
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync().WaitAsync(ct);
            }
            catch (Exception) when (ct.IsCancellationRequested)
            {
                return;
            }

            _ = HandleAsync(context);
        }
    }

    private async Task HandleAsync(HttpListenerContext context)
    {
        try
        {
            var path = context.Request.Url?.AbsolutePath ?? "/";

            if (path == "/" )
            {
                Redirect(context, "/login.html");
            }
            else if (path == "/api/login" && context.Request.HttpMethod == "POST")
            {
                await HandleLoginAsync(context);
            }
            else if (path == "/api/logout")
            {
                HandleLogout(context);
            }
            else if (path == "/dashboard.html")
            {
                await ServeDashboardAsync(context);
            }
            else
            {
                await ServeStaticAsync(context, path);
            }
        }
        catch
        {
            context.Response.StatusCode = 500;
        }
        finally
        {
            context.Response.Close();
        }
    }

    private async Task HandleLoginAsync(HttpListenerContext context)
    {
        using var reader = new StreamReader(context.Request.InputStream, context.Request.ContentEncoding);
        var body = await reader.ReadToEndAsync();
        var form = System.Web.HttpUtility.ParseQueryString(body);
        var username = form["username"] ?? string.Empty;
        var password = form["password"] ?? string.Empty;

        if (ValidUsers.TryGetValue(username, out var expected) && expected == password)
        {
            var token = Guid.NewGuid().ToString("N");
            _activeTokens[token] = username;
            context.Response.Headers.Add("Set-Cookie", $"session={token}; Path=/; HttpOnly");
            Redirect(context, "/dashboard.html");
        }
        else
        {
            Redirect(context, "/login.html?error=1");
        }
    }

    private void HandleLogout(HttpListenerContext context)
    {
        var token = GetCookie(context, "session");
        if (token is not null)
        {
            _activeTokens.TryRemove(token, out _);
        }

        context.Response.Headers.Add("Set-Cookie", "session=; Path=/; Max-Age=0");
        Redirect(context, "/login.html");
    }

    private async Task ServeDashboardAsync(HttpListenerContext context)
    {
        var token = GetCookie(context, "session");
        if (token is null || !_activeTokens.ContainsKey(token))
        {
            Redirect(context, "/login.html");
            return;
        }

        await ServeStaticAsync(context, "/dashboard.html");
    }

    private async Task ServeStaticAsync(HttpListenerContext context, string path)
    {
        var filePath = Path.Combine(_wwwroot, path.TrimStart('/'));
        if (!File.Exists(filePath))
        {
            context.Response.StatusCode = 404;
            return;
        }

        context.Response.ContentType = "text/html; charset=utf-8";
        var bytes = await File.ReadAllBytesAsync(filePath);
        await context.Response.OutputStream.WriteAsync(bytes);
    }

    private static void Redirect(HttpListenerContext context, string location)
    {
        context.Response.StatusCode = 302;
        context.Response.Headers.Add("Location", location);
    }

    private static string? GetCookie(HttpListenerContext context, string name)
    {
        var cookieHeader = context.Request.Headers["Cookie"];
        if (string.IsNullOrEmpty(cookieHeader))
        {
            return null;
        }

        foreach (var part in cookieHeader.Split(';', StringSplitOptions.TrimEntries))
        {
            var idx = part.IndexOf('=');
            if (idx > 0 && part[..idx] == name)
            {
                return part[(idx + 1)..];
            }
        }

        return null;
    }
}
