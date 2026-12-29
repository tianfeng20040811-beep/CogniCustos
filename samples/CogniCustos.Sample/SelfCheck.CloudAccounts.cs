using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 45, 1-4, the acceptance through the real data source: two made-up accounts on two stand-in servers on this computer; after a
/// switch the line under the answer names the chosen model; settings.json holds no key in plain text; a made-up plain secrets.json in
/// the old data folder is listed and goes when asked for.
/// </summary>
internal static partial class SelfCheck
{
    private static bool CloudAccountChecks(string root)
    {
        var problems = new List<string>();
        void Expect(bool ok, string what)
        {
            if (!ok) problems.Add(what);
        }

        const string question = "Explain in one sentence why spaced repetition helps memory.";
        try
        {
            using var first = new StandInCloud("The first server answers.");
            using var second = new StandInCloud("The second server answers.");
            var home = Path.Combine(root, "cloud-accounts");
            var (runtime, vision) = AppRuntime.Build(home, borrowLocalModel: false);
            runtime.AddModel(new FixedAnswerModel());
            var source = new RuntimeShellDataSource(runtime, vision);
            source.SetOutboundConsent(_ => Task.FromResult(OutboundAnswer.SendOriginal));
            string Stamp()
            {
                var reply = source.AskReplyAsync(question, new AskProgress()).GetAwaiter().GetResult();
                return reply?.Stamp is { } stamp ? stamp.Engine + ":" + stamp.Name : "none";
            }

            Expect(source.CloudAccounts() is { Accounts.Count: 0, On: false, InUseId: null, Max: 10 }, $"a new folder: {source.CloudAccounts()}");
            var one = source.AddCloudAccount("", "made-up-model-one", first.Url, "made-up-key-one");
            var two = source.AddCloudAccount("Second", "made-up-model-two", second.Url, "made-up-key-two");
            var list = source.CloudAccounts()!;
            Expect(one.Ok && two.Ok && list.Accounts.Count == 2 && list.InUseId == list.Accounts[0].Id, $"added: {one.Message} / {two.Message}, in use {list.InUseId}");
            Expect(list.Accounts is [{ Name: "127.0.0.1", OwnName: "", Key: CloudAccountKey.Saved }, { Name: "Second", Host: "127.0.0.1", Model: "made-up-model-two" }],
                "the list reads " + string.Join(" | ", list.Accounts));

            // the acceptance: the answer's line names the account chosen
            var before = Stamp();
            Expect(before == "cloud:made-up-model-one", $"the first account's answer is signed {before}");
            var used = source.UseCloudAccount(list.Accounts[1].Id);
            var after = Stamp();
            Expect(used.Ok && after == "cloud:made-up-model-two", $"after the switch the answer is signed {after}");
            var asked = (first.Keys.Count, second.Keys.Count);
            var off = source.UseCloudAccount(null);
            var local = Stamp();
            // (next to a built-in model, as in the package, that one answers)
            Expect(off.Ok && (local == "other:check:fixed" || local.StartsWith("builtin", StringComparison.Ordinal)) && (first.Keys.Count, second.Keys.Count) == asked, $"with 本机模型 chosen the answer is signed {local}");
            Expect(first.Keys.All(k => k == "Bearer made-up-key-one") && second.Keys.All(k => k == "Bearer made-up-key-two") && asked is { Item1: > 0, Item2: > 0 },
                "a key went to the other account's address");

            // the tick is the same value
            Expect(source.SetCloudEnabled(true) is null && source.CloudAccounts()!.InUseId == list.Accounts[1].Id, "the tick did not turn on the account chosen last");

            // the form's test uses the key of the account being edited, not of the one in use
            var tested = source.TestCloudAccountAsync(list.Accounts[0].Id, "made-up-model-one", first.Url, "••••••").GetAwaiter().GetResult();
            Expect(tested.Ok && first.Keys.Last() == "Bearer made-up-key-one", $"the test of the account not in use: {tested.Message}");

            var saved = File.ReadAllText(runtime.SettingsPath);
            Expect(!saved.Contains("made-up-key", StringComparison.Ordinal) && saved.Contains("made-up-model-two", StringComparison.Ordinal), "settings.json holds a key in plain text");

            // R7: the data folder is changed, and an old copy in the folder left behind is found; nothing goes until it is asked for
            var moved = Path.Combine(root, "cloud-accounts-moved");
            var failure = source.ChangeDataRoot(moved);
            var old = Path.Combine(runtime.Root, "state", "secrets.broken-20260101-000000.json");
            var olderHome = Path.Combine(root, "cloud-accounts-older");
            var older = Path.Combine(olderHome, "state", "secrets.json");
            Directory.CreateDirectory(Path.GetDirectoryName(old)!);
            Directory.CreateDirectory(Path.GetDirectoryName(older)!);
            File.WriteAllText(old, "{ \"made.up@example.edu\": \"made-up-pass-old\" }");
            File.WriteAllText(older, "{ \"made.up@example.edu\": \"made-up-pass-older\" }");
            SettingsStore.Update(runtime.SettingsPath, s => OldKeyFiles.Noted(s, olderHome));
            var noted = SettingsStore.Load(runtime.SettingsPath).OldDataFolders ?? [];
            Expect(failure is null && noted.Count == 2 && noted[0].Equals(Path.GetFullPath(runtime.Root), StringComparison.OrdinalIgnoreCase),
                $"changing the data folder noted {noted.Count} old folders {failure}");
            var (again, againVision) = AppRuntime.Build(home, borrowLocalModel: false);
            var restarted = new RuntimeShellDataSource(again, againVision);
            var found = restarted.OldKeyFilesAsync().GetAwaiter().GetResult();
            Expect(found.Count == 2 && found.Contains(old, StringComparer.OrdinalIgnoreCase) && found.Contains(older, StringComparer.OrdinalIgnoreCase),
                "found " + string.Join(" | ", found.Select(f => Path.GetRelativePath(root, f))));
            Expect(File.Exists(old) && File.Exists(older), "an old file went by itself");
            var (deleted, left) = restarted.DeleteOldKeyFilesAsync(found).GetAwaiter().GetResult();
            Expect((deleted, left) == (2, 0) && !File.Exists(old) && !File.Exists(older) && restarted.OldKeyFilesAsync().GetAwaiter().GetResult().Count == 0,
                $"deleted {deleted}, left {left}");
            Expect(restarted.CloudAccounts() is { On: true, Accounts.Count: 2 } kept && kept.InUseId == list.Accounts[1].Id
                   && kept.Accounts.All(a => a.Key == CloudAccountKey.Saved), "after a restart the accounts read otherwise");
        }
        catch (Exception ex)
        {
            problems.Add(ex.GetType().Name + ": " + ex.Message);
        }

        foreach (var p in problems) Console.WriteLine("  accounts problem: " + p);
        Console.WriteLine($"accounts : two cloud accounts on stand-in servers: the answer names the chosen model, each key only at its address, none in plain text, "
                          + $"old key files listed and deleted, ok {problems.Count == 0}");
        return problems.Count == 0;
    }

    /// <summary>An OpenAI-style server on this computer that always answers the same and keeps the key header of each request (made-up keys).</summary>
    private sealed class StandInCloud : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly byte[] _answer;

        public StandInCloud(string text)
        {
            var content = System.Text.Json.JsonSerializer.Serialize(new { action = "answer", text });
            var body = System.Text.Json.JsonSerializer.Serialize(new { choices = new[] { new { message = new { content } } } });
            _answer = Encoding.UTF8.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {Encoding.UTF8.GetByteCount(body)}\r\nConnection: close\r\n\r\n{body}");
            _listener.Start();
            _ = Task.Run(ServeAsync);
        }

        public string Url => $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/v1";

        public ConcurrentQueue<string> Keys { get; } = new();

        private async Task ServeAsync()
        {
            while (true)
            {
                TcpClient client;
                try { client = await _listener.AcceptTcpClientAsync().ConfigureAwait(false); }
                catch { return; }

                using (client)
                {
                    try { await AnswerAsync(client.GetStream()).ConfigureAwait(false); }
                    catch { /* a client that went away */ }
                }
            }
        }

        private async Task AnswerAsync(NetworkStream stream)
        {
            var text = new StringBuilder();
            var buffer = new byte[65536];
            int end;
            while ((end = text.ToString().IndexOf("\r\n\r\n", StringComparison.Ordinal)) < 0)
            {
                var n = await stream.ReadAsync(buffer).ConfigureAwait(false);
                if (n == 0) return;
                text.Append(Encoding.Latin1.GetString(buffer, 0, n));
            }

            var head = text.ToString()[..end].Split("\r\n");
            string Header(string name) => head.FirstOrDefault(l => l.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase))?[(name.Length + 1)..].Trim() ?? string.Empty;
            var length = int.TryParse(Header("Content-Length"), out var declared) ? declared : 0;
            var chunked = Header("Transfer-Encoding").Contains("chunked", StringComparison.OrdinalIgnoreCase);
            // the whole body first: closing while the client still sends reads as a broken connection there
            while (chunked ? !text.ToString().EndsWith("0\r\n\r\n", StringComparison.Ordinal) : text.Length - end - 4 < length)
            {
                var n = await stream.ReadAsync(buffer).ConfigureAwait(false);
                if (n == 0) break;
                text.Append(Encoding.Latin1.GetString(buffer, 0, n));
            }

            Keys.Enqueue(Header("Authorization"));
            await stream.WriteAsync(_answer).ConfigureAwait(false);
        }

        public void Dispose() => _listener.Stop();
    }
}
