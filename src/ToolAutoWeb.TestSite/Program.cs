namespace ToolAutoWeb.TestSite;

public static class Program
{
    public static async Task Main(string[] args)
    {
        var port = args.Length > 0 && int.TryParse(args[0], out var p) ? p : 5178;
        await using var server = new TestSiteServer(port);
        await server.StartAsync();

        Console.WriteLine($"Test site đang chạy tại {server.BaseUrl} (demo1/pass1, demo2/pass2).");

        if (Console.IsInputRedirected)
        {
            // Non-interactive (background/CI) run — stay alive until killed instead
            // of exiting immediately on EOF from a closed/redirected stdin.
            await Task.Delay(Timeout.Infinite);
        }
        else
        {
            Console.WriteLine("Nhấn Enter để dừng.");
            Console.ReadLine();
        }
    }
}
