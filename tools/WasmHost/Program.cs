using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace WasmHost;

/// <summary>
/// Tiny dependency-free static file server for the WebAssembly build.
///
/// WebAssembly + WebGPU need a real HTTP origin (file:// will not work), mostly
/// because the wasm file must be served as application/wasm and the browser
/// enforces CORS/CSP rules. This host binds to localhost only.
/// </summary>
internal static class Program
{
    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".html"] = "text/html; charset=utf-8",
        [".htm"] = "text/html; charset=utf-8",
        [".js"] = "text/javascript; charset=utf-8",
        [".mjs"] = "text/javascript; charset=utf-8",
        [".css"] = "text/css; charset=utf-8",
        [".json"] = "application/json; charset=utf-8",
        [".map"] = "application/json; charset=utf-8",
        [".wasm"] = "application/wasm",
        [".data"] = "application/octet-stream",
        [".mem"] = "application/octet-stream",
        [".symbols"] = "application/octet-stream",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".svg"] = "image/svg+xml",
        [".ico"] = "image/x-icon",
        [".webmanifest"] = "application/manifest+json",
        [".txt"] = "text/plain; charset=utf-8",
        [".woff2"] = "font/woff2",
    };

    public static async Task<int> Main(string[] args)
    {
        var root = Path.GetFullPath(Path.Combine("artifacts", "browser-wasm"));
        var port = 8080;
        var openBrowser = false;

        foreach (var arg in args)
        {
            if (arg == "--open")
            {
                openBrowser = true;
            }
            else if (int.TryParse(arg, out var parsedPort))
            {
                port = parsedPort;
            }
            else
            {
                root = Path.GetFullPath(arg);
            }
        }

        if (!Directory.Exists(root))
        {
            Console.Error.WriteLine($"Directory not found: {root}");
            Console.Error.WriteLine();
            Console.Error.WriteLine("Usage: WasmHost [directory] [port] [--open]");
            Console.Error.WriteLine("Example: dotnet run --project tools/WasmHost -- artifacts/browser-wasm 8080 --open");
            return 1;
        }

        var indexPath = Path.Combine(root, "index.html");
        if (!File.Exists(indexPath))
        {
            Console.Error.WriteLine($"No index.html in {root}.");
            Console.Error.WriteLine("Build the web target first:");
            Console.Error.WriteLine("  dotnet publish src/InstancedQuads.Web -c Release -r browser-wasm -o artifacts/browser-wasm");
            return 1;
        }

        using var listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();

        var url = $"http://localhost:{port}/";
        Console.WriteLine($"Serving {root}");
        Console.WriteLine(url);
        Console.WriteLine("Press Ctrl+C to stop.");

        if (openBrowser)
        {
            TryOpenBrowser(url);
        }

        using var shutdown = new CancellationTokenSource();
        Console.CancelKeyPress += (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            shutdown.Cancel();
        };

        while (!shutdown.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(shutdown.Token);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            _ = HandleClientAsync(client, root);
        }

        return 0;
    }

    private static async Task HandleClientAsync(TcpClient client, string root)
    {
        using var _ = client;

        try
        {
            await using var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, leaveOpen: true);

            var requestLine = await reader.ReadLineAsync();
            if (string.IsNullOrWhiteSpace(requestLine))
            {
                return;
            }

            string? header;
            while (!string.IsNullOrEmpty(header = await reader.ReadLineAsync()))
            {
            }

            var parts = requestLine.Split(' ');
            if (parts.Length < 2)
            {
                return;
            }

            var method = parts[0];
            var path = Uri.UnescapeDataString(parts[1].Split('?')[0]);

            if (path == "/")
            {
                path = "/index.html";
            }

            var fullPath = Path.GetFullPath(Path.Combine(root, path.TrimStart('/')));
            var relative = Path.GetRelativePath(root, fullPath);

            if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
            {
                await WriteTextAsync(stream, "404 Not Found", "text/plain; charset=utf-8", "Not found");
                return;
            }

            if (Directory.Exists(fullPath))
            {
                fullPath = Path.Combine(fullPath, "index.html");
            }

            if (!File.Exists(fullPath))
            {
                await WriteTextAsync(stream, "404 Not Found", "text/plain; charset=utf-8", "Not found");
                return;
            }

            var contentType = ContentTypes.TryGetValue(Path.GetExtension(fullPath), out var type)
                ? type
                : "application/octet-stream";

            var content = await File.ReadAllBytesAsync(fullPath);
            await WriteAsync(stream, "200 OK", contentType, content, headOnly: method == "HEAD");
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
        {
            // The browser closed the connection (reload/navigation); ignore.
        }
    }

    private static async Task WriteTextAsync(
        NetworkStream stream,
        string status,
        string contentType,
        string text) =>
        await WriteAsync(stream, status, contentType, Encoding.UTF8.GetBytes(text), headOnly: false);

    private static async Task WriteAsync(
        NetworkStream stream,
        string status,
        string contentType,
        byte[] content,
        bool headOnly)
    {
        var header =
            $"HTTP/1.1 {status}\r\n" +
            $"Content-Type: {contentType}\r\n" +
            $"Content-Length: {content.Length}\r\n" +
            "Cache-Control: no-store, no-cache, must-revalidate\r\n" +
            "X-Content-Type-Options: nosniff\r\n" +
            "Connection: close\r\n\r\n";

        await stream.WriteAsync(Encoding.ASCII.GetBytes(header));

        if (!headOnly)
        {
            await stream.WriteAsync(content);
        }

        await stream.FlushAsync();
    }

    private static void TryOpenBrowser(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Could not open a browser automatically: {ex.Message}");
        }
    }
}
