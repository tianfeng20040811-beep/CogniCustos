using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace CogniCustos.Sample;

/// <summary>
/// Design 04, G16: <c>--cloud-silent &lt;port&gt;</c> starts a server on 127.0.0.1 that accepts connections and never answers,
/// so the cloud wait (the "use the local model" button after a while, and the give-up at 45 s) can be tried in the real window.
/// Point the cloud model's address at http://127.0.0.1:&lt;port&gt;/v1 and ask something. Stop it with Ctrl+C.
/// </summary>
internal static class CloudSilent
{
    public static int Run(string[] args)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
        var at = Array.IndexOf(args, "--cloud-silent");
        var port = at + 1 < args.Length && int.TryParse(args[at + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) && p is > 0 and < 65536
            ? p
            : 18080;

        var listener = new TcpListener(IPAddress.Loopback, port);
        try
        {
            listener.Start();
        }
        catch (SocketException ex)
        {
            Console.WriteLine($"cloud-silent: port {port} cannot be used: {ex.SocketErrorCode}");
            return 2;
        }

        using var stop = new ManualResetEventSlim();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            stop.Set();
        };

        var held = new List<TcpClient>();
        _ = Task.Run(async () =>
        {
            while (!stop.IsSet)
            {
                try
                {
                    var client = await listener.AcceptTcpClientAsync().ConfigureAwait(false);
                    lock (held) held.Add(client);   // kept open, never answered
                    Console.WriteLine($"cloud-silent: a connection came in at {DateTime.Now:HH:mm:ss}; it gets no answer");
                }
                catch (Exception)
                {
                    return;
                }
            }
        });

        Console.WriteLine($"cloud-silent: listening on http://127.0.0.1:{port}/v1 (this computer only); it never answers. Stop with Ctrl+C.");
        stop.Wait();
        listener.Stop();
        lock (held) foreach (var client in held) client.Dispose();
        return 0;
    }
}
