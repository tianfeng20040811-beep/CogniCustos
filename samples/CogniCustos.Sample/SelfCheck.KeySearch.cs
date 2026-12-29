using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using CogniCustos.Core;

namespace CogniCustos.Sample;

/// <summary>
/// Design 50, C14 (design 39, Z2 R8): a made-up cloud key is saved as the settings page saves it, two questions go to a stand-in
/// cloud on this computer (it answers one with the key in its error text), --model-status and --env-check run as programs of their
/// own on that data folder, and the settings file is damaged and read. Then every file of the data folder, and what those two
/// printed, is searched for the key.
/// </summary>
internal static partial class SelfCheck
{
    private static bool KeySearchChecks()
    {
        const string key = "made-up-key-39-search";
        var home = Path.Combine(Path.GetTempPath(), "cc-key-search-" + Guid.NewGuid().ToString("N")[..6]);
        var before = AppRuntime.StartupNotices.ToList();
        var listener = new TcpListener(IPAddress.Loopback, 0);
        var sentKey = 0;
        try
        {
            listener.Start();
            var url = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/v1";
            _ = Task.Run(() => FakeCloudAsync(listener, key, () => sentKey++));

            var (runtime, vision) = AppRuntime.Build(home, borrowLocalModel: false);
            CogniCustos.Ui.ViewModels.IShellDataSource source = new RuntimeShellDataSource(runtime, vision);
            var refused = source.SaveCloud("made-up-model", url, key);
            var said = new StringBuilder();
            foreach (var question in new[] { "数据库讲义讲了什么？", "再说一遍", "What is a heap?" })
                said.AppendLine(Task.Run(() => runtime.ChatReplyAsync(question)).GetAwaiter().GetResult().Combined);
            runtime.Gate.ProposeSet("made-up proposal", "made-up", [new CogniCustos.Contracts.Change(BuiltinTools.TargetTasksAdd, "{\"title\":\"made-up\"}")]);
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

            var status = OwnProgram(home, "--model-status");
            var env = OwnProgram(home, "--env-check", "--out", Path.Combine(home, "env.txt"));

            // the settings file is damaged by hand and read by the next start: the copy kept beside it holds what the file held
            var settings = Path.Combine(home, "state", "settings.json");
            var stored = File.ReadAllText(settings);
            File.WriteAllText(settings, stored[..^3] + " made-up damage");
            AppRuntime.StartupNotices.Clear();
            AppRuntime.Build(home, borrowLocalModel: false);
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

            var files = Directory.GetFiles(home, "*", SearchOption.AllDirectories);
            var kinds = new[] { Encoding.UTF8.GetBytes(key), Encoding.Unicode.GetBytes(key), Encoding.UTF8.GetBytes(Convert.ToBase64String(Encoding.UTF8.GetBytes(key))) };
            var held = files.Where(f => kinds.Any(k => ReadShared(f).AsSpan().IndexOf(k) >= 0)).Select(f => Path.GetRelativePath(home, f)).ToList();
            // the search itself finds a planted key, and the places the design names are really there
            var planted = Path.Combine(home, "planted.txt");
            File.WriteAllText(planted, "x " + key);
            var finds = ReadShared(planted).AsSpan().IndexOf(kinds[0]) >= 0;
            var broken = files.Any(f => Path.GetFileName(f).StartsWith("settings.broken-", StringComparison.Ordinal) && File.ReadAllText(f).Contains("dpapi1:"));
            var exported = files.Any(f => Path.GetFileName(f) == "proposals.json");
            var records = runtime.Sandbox is SandboxStore store ? store.Requests().Count : 0;
            var printed = said + status.Text + env.Text;
            var ok = refused is null && stored.Contains("dpapi1:") && sentKey > 0 && held.Count == 0 && !printed.Contains(key, StringComparison.Ordinal)
                     && finds && broken && exported && records > 0 && status.Text.Contains("made-up-model", StringComparison.Ordinal) && env.Text.Length > 0;
            Console.WriteLine($"key      : saved {refused is null}, sent in {sentKey} requests, {records} request records; --model-status exit {status.Exit}, --env-check exit {env.Exit}; {files.Length} files searched (broken settings copy {broken}, proposals.json {exported}), in {held.Count} [{string.Join(", ", held)}], printed {printed.Contains(key, StringComparison.Ordinal)}; ok {ok}");
            // what the three questions were answered with, so a run that fails says why
            if (!ok) Console.WriteLine("  key problem: " + said.ToString().Replace(key, "(key)").ReplaceLineEndings(" | "));
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"key      : FAILED ({ex.GetType().Name}: {ex.Message})");
            return false;
        }
        finally
        {
            listener.Stop();
            AppRuntime.StartupNotices.Clear();
            AppRuntime.StartupNotices.AddRange(before);
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(home, true); } catch { }
        }
    }

    /// <summary>A stand-in cloud: the first request gets a 401 that repeats the key, the next ones an answer.</summary>
    private static async Task FakeCloudAsync(TcpListener listener, string key, Action sawKey)
    {
        for (var i = 0; ; i++)
        {
            try
            {
                using var client = await listener.AcceptTcpClientAsync();
                var stream = client.GetStream();
                var buffer = new byte[65536];
                var got = new StringBuilder();
                var length = -1;
                var chunked = false;
                while (true)
                {
                    var n = await stream.ReadAsync(buffer);
                    if (n == 0) break;
                    got.Append(Encoding.Latin1.GetString(buffer, 0, n));
                    var end = got.ToString().IndexOf("\r\n\r\n", StringComparison.Ordinal);
                    if (end < 0) continue;
                    if (length < 0)
                    {
                        var head = System.Text.RegularExpressions.Regex.Match(got.ToString(), @"Content-Length:\s*(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                        length = head.Success ? int.Parse(head.Groups[1].Value) : 0;
                        chunked = got.ToString()[..end].Contains("Transfer-Encoding: chunked", StringComparison.OrdinalIgnoreCase);
                    }

                    // a body sent in chunks has no length: answered and closed before its end, the client reports a broken connection now and then
                    if (chunked ? got.ToString().EndsWith("0\r\n\r\n", StringComparison.Ordinal) : got.Length >= end + 4 + length) break;
                }

                if (got.ToString().Contains("Bearer " + key, StringComparison.Ordinal)) sawKey();
                var body = i == 0
                    ? "{\"error\":{\"message\":\"Incorrect API key provided: " + key + "\"}}"
                    : "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"A made-up answer.\"}}]}";
                await stream.WriteAsync(Encoding.UTF8.GetBytes((i == 0 ? "HTTP/1.1 401 Unauthorized" : "HTTP/1.1 200 OK")
                    + "\r\nContent-Type: application/json\r\nContent-Length: " + Encoding.UTF8.GetByteCount(body) + "\r\nConnection: close\r\n\r\n" + body));
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException or InvalidOperationException)
            {
                return; // the check is over
            }
            catch (IOException)
            {
                // the program hung up; the next request
            }
        }
    }

    /// <summary>This program run once more on <paramref name="home"/>; its exit code and all it printed.</summary>
    private static (int Exit, string Text) OwnProgram(string home, params string[] args)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        start.Environment[DataHome.RootVariable] = home;
        using var child = Process.Start(start)!;
        var (text, errors) = (child.StandardOutput.ReadToEndAsync(), child.StandardError.ReadToEndAsync());
        if (child.WaitForExit(120_000)) return (child.ExitCode, text.Result + errors.Result);
        child.Kill(true);
        return (-1, text.Result + errors.Result);
    }

    private static byte[] ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
