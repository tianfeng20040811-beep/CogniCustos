using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>检查更新 (line Q, 12-23): what the check says, and that a download is whole, checked, or leaves nothing.</summary>
internal static partial class Program
{
    /// <summary>Answers instead of GitHub: the release list first, then the package.</summary>
    private sealed class FakeReleases(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Asked.Add(request.RequestUri!.ToString());
            return answer(request, ct);
        }
    }

    /// <summary>Gives a few bytes and then nothing more, as a connection that hangs.</summary>
    private sealed class HangingStream(byte[] first, Action? afterFirst = null) : Stream
    {
        private bool _given;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            if (!_given)
            {
                _given = true;
                first.CopyTo(buffer);
                return first.Length;
            }

            afterFirst?.Invoke();
            await Task.Delay(Timeout.Infinite, ct);
            return 0;
        }
    }

    private static byte[] MadePackage(params (string Name, string Text)[] files)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, text) in files)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(text);
            }

        return memory.ToArray();
    }

    private static string MadeRelease(string tag, byte[] zip, string name = "CogniCustos-ver9.9.9_261224-win-x64.zip", string? sha = null, long? size = null) =>
        "{\"tag_name\":\"" + tag + "\",\"assets\":["
        + "{\"name\":\"source.zip\",\"size\":5,\"browser_download_url\":\"https://example.invalid/source.zip\"},"
        + "{\"name\":\"" + name + "\",\"size\":" + (size ?? zip.Length) + ",\"digest\":\"sha256:" + (sha ?? Convert.ToHexString(SHA256.HashData(zip)).ToLowerInvariant())
        + "\",\"browser_download_url\":\"https://example.invalid/package.zip\"}]}";

    private static FakeReleases Releases(string json, byte[]? zip = null, Func<HttpContent>? body = null) => new((request, _) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = request.RequestUri!.Host == "api.github.com" ? new StringContent(json, Encoding.UTF8, "application/json")
                : body?.Invoke() ?? new ByteArrayContent(zip!),
        }));

    private static async Task UpdateChecks()
    {
        var made = Path.Combine(AppContext.BaseDirectory, "updates-" + Guid.NewGuid().ToString("N")[..6]);
        var count = 0;
        string Fresh() => Path.Combine(made, "u" + ++count, "updates");
        const long plenty = 1L << 40;
        UpdateService Service(string root, HttpMessageHandler handler, long free = plenty, string? running = null, double answer = 5, double stall = 5) =>
            new(root, handler, TimeSpan.FromSeconds(answer), TimeSpan.FromSeconds(stall), () => free, running ?? Path.Combine(made, "running"), "1.0.23");
        static string Left(string root) => Directory.Exists(root)
            ? string.Join(",", Directory.EnumerateFileSystemEntries(root).Select(Path.GetFileName).Where(n => n != "download-errors.log").Order(StringComparer.Ordinal))
            : "";
        var package = MadePackage(("CogniCustos/CogniCustos.exe", "new program"), ("CogniCustos/lib/a.dll", "a"));

        await Check("updates: a check says what is there, and downloads and writes nothing", async () =>
        {
            async Task<string> Say(FakeReleases handler, double answer = 5)
            {
                var root = Fresh();
                var result = await Service(root, handler, answer: answer).CheckAsync();
                return result.State + (result.Package is { } p ? $"/{p.Version}/{p.Bytes}" : "") + (handler.Asked.Count == 1 ? "" : " asked " + handler.Asked.Count) + Left(root);
            }

            FakeReleases Code(HttpStatusCode code) => new((_, _) => Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent("{}") }));
            var got = new[]
            {
                await Say(Releases(MadeRelease("ver9.9.9_261224", package))),
                await Say(Releases(MadeRelease("ver1.0.23_261230", package))),
                await Say(Releases(MadeRelease("ver1.0.22_261201", package))),
                await Say(Releases(MadeRelease("ver9.9.9", package, name: "CogniCustos-ver9.9.9-linux-x64.zip"))),
                await Say(Releases(MadeRelease("..", package))),
                await Say(Releases("<html>sign in to the campus network</html>")),
                await Say(Code(HttpStatusCode.Forbidden)),
                await Say(Code(HttpStatusCode.NotFound)),
                await Say(new FakeReleases((_, _) => throw new HttpRequestException("no such host"))),
                await Say(new FakeReleases(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return null!; }), answer: 0.3),
            };
            var want = new[]
            {
                $"Newer/9.9.9/{package.Length}", "UpToDate", "UpToDate", "NoPackage/9.9.9/0", "NoAnswer", "NoAnswer", "TooMany", "NoAnswer", "Offline", "Offline",
            };
            for (var i = 0; i < want.Length; i++) if (got[i] != want[i]) Console.WriteLine($"      {i}: {got[i]}, expected {want[i]}");
            return got.SequenceEqual(want);
        });

        await Check("updates: a package of any of the three shapes ends as one CogniCustos folder, and is not downloaded twice", async () =>
        {
            var shapes = new[]
            {
                package,
                MadePackage(("CogniCustos-ver9.9.9-dev-abc-win-x64/CogniCustos.exe", "new program"), ("CogniCustos-ver9.9.9-dev-abc-win-x64/lib/a.dll", "a")),
                MadePackage(("CogniCustos.exe", "new program"), ("lib/a.dll", "a")),
            };
            var ok = true;
            foreach (var zip in shapes)
            {
                var root = Fresh();
                var handler = Releases(MadeRelease("ver9.9.9_261224", zip), zip);
                var service = Service(root, handler);
                var found = await service.CheckAsync();
                var seen = new List<double>();
                var done = await service.DownloadAsync(found.Package!, new Direct(seen.Add));
                var program = Path.Combine(root, "ver9.9.9_261224", "CogniCustos", "CogniCustos.exe");
                var again = await service.CheckAsync();
                var twice = await service.DownloadAsync(found.Package!);
                var fine = done.State == UpdateState.Ready && done.Program == program && File.ReadAllText(program) == "new program"
                           && File.Exists(Path.Combine(root, "ver9.9.9_261224", "CogniCustos", "lib", "a.dll")) && Left(root) == "ver9.9.9_261224"
                           && Directory.GetFiles(root, "*.zip", SearchOption.AllDirectories).Length == 0
                           && again.State == UpdateState.Ready && twice.State == UpdateState.Ready && handler.Asked.Count(u => u.EndsWith("package.zip", StringComparison.Ordinal)) == 1
                           && seen.Count > 0 && seen[^1] == 1;
                if (!fine) Console.WriteLine($"      {done.State} {done.Program} left={Left(root)} again={again.State} twice={twice.State} asked={handler.Asked.Count}");
                ok &= fine;
            }

            return ok;
        });

        await Check("updates: a file that is not the published one is refused and leaves nothing", async () =>
        {
            var noProgram = MadePackage(("CogniCustos/readme.txt", "no program here"));
            var outside = MadePackage(("CogniCustos/CogniCustos.exe", "x"), ("../../outside.txt", "written outside"));
            var cases = new (string What, string Json, byte[] Zip)[]
            {
                ("other checksum", MadeRelease("ver9.9.9", package, sha: new string('0', 64)), package),
                ("other size", MadeRelease("ver9.9.9", package, size: package.Length + 1), package),
                ("not a zip", MadeRelease("ver9.9.9", [1, 2, 3, 4]), [1, 2, 3, 4]),
                ("no program in it", MadeRelease("ver9.9.9", noProgram), noProgram),
                ("a name outside the folder", MadeRelease("ver9.9.9", outside), outside),
            };
            var ok = true;
            foreach (var (what, json, zip) in cases)
            {
                var root = Fresh();
                var service = Service(root, Releases(json, zip));
                var done = await service.DownloadAsync((await service.CheckAsync()).Package!);
                var fine = done.State == UpdateState.Damaged && Left(root) == "" && Directory.GetFiles(made, "outside.txt", SearchOption.AllDirectories).Length == 0;
                if (!fine) Console.WriteLine($"      {what}: {done.State}, left={Left(root)}");
                ok &= fine;
            }

            return ok;
        });

        await Check("updates: cancelling, a connection that hangs, and a full disk leave nothing and are told apart", async () =>
        {
            var root = Fresh();
            using var stop = new CancellationTokenSource();
            var service = Service(root, Releases(MadeRelease("ver9.9.9", package), body: () => new StreamContent(new HangingStream([80, 75], stop.Cancel))));
            var cancelled = await service.DownloadAsync((await service.CheckAsync()).Package!, ct: stop.Token);
            var leftA = Left(root);

            var hanging = Service(root, Releases(MadeRelease("ver9.9.9", package), body: () => new StreamContent(new HangingStream([80, 75]))), stall: 0.3);
            var hung = await hanging.DownloadAsync((await hanging.CheckAsync()).Package!);
            var leftB = Left(root);

            var handler = Releases(MadeRelease("ver9.9.9", package), package);
            var full = Service(root, handler, free: 10 * 1048576);
            var none = await full.DownloadAsync((await full.CheckAsync()).Package!);
            var leftC = Left(root);

            Console.WriteLine($"      {cancelled.State}[{leftA}] {hung.State}[{leftB}] {none.State}[{leftC}] need {none.NeedMb} free {none.FreeMb} asked {handler.Asked.Count}");
            return cancelled.State == UpdateState.Cancelled && hung.State == UpdateState.Offline && none.State == UpdateState.NoSpace
                   && leftA + leftB + leftC == "" && none is { NeedMb: 200, FreeMb: 10 } && handler.Asked.Count == 1;
        });

        await Check("updates: the models beside the running program go along when the new package has none of that kind", async () =>
        {
            var running = Path.Combine(made, "with-model");
            Directory.CreateDirectory(Path.Combine(running, "models", "builtin"));
            Directory.CreateDirectory(Path.Combine(running, "models", "ocr"));
            File.WriteAllText(Path.Combine(running, "models", "builtin", "chat.gguf"), "the student's model");
            File.WriteAllText(Path.Combine(running, "models", "ocr", "old.onnx"), "old reader");
            var zip = MadePackage(("CogniCustos/CogniCustos.exe", "x"), ("CogniCustos/models/ocr/new.onnx", "new reader"));
            var root = Fresh();
            var service = Service(root, Releases(MadeRelease("ver9.9.9", zip), zip), running: running);
            var done = await service.DownloadAsync((await service.CheckAsync()).Package!);
            var models = Path.Combine(root, "ver9.9.9", "CogniCustos", "models");
            return done.State == UpdateState.Ready && File.ReadAllText(Path.Combine(models, "builtin", "chat.gguf")) == "the student's model"
                   && File.Exists(Path.Combine(running, "models", "builtin", "chat.gguf"))
                   && Directory.GetFiles(Path.Combine(models, "ocr")).Select(Path.GetFileName).SequenceEqual(["new.onnx"]);
        });

        await Check("updates: older versions are cleared; the running one, newer ones and a folder with data stay", async () =>
        {
            var root = Fresh();
            string Kept(string tag, bool data = false)
            {
                var program = Path.Combine(root, tag, "CogniCustos");
                Directory.CreateDirectory(program);
                File.WriteAllText(Path.Combine(program, "CogniCustos.exe"), tag);
                File.WriteAllText(Path.Combine(root, tag, "ready.json"), "{}");
                if (data)
                {
                    Directory.CreateDirectory(Path.Combine(program, "data", "state"));
                    File.WriteAllText(Path.Combine(program, "data", "state", "settings.json"), "{}");
                }

                return program;
            }

            Kept("ver1.0.20_261201");
            Kept("ver1.0.19_261201", data: true);
            var running = Kept("ver1.0.22_261201"); // named lower than what runs: it is still the running program's folder
            Kept("ver2.0.0");
            Directory.CreateDirectory(Path.Combine(root, ".new")); // what a crash left
            File.WriteAllText(Path.Combine(root, ".new", "package.zip"), "half");
            var service = Service(root, Releases(MadeRelease("ver9.9.9", package), package), running: running);
            var done = await service.DownloadAsync((await service.CheckAsync()).Package!);
            Console.WriteLine($"      {done.State} left={Left(root)}");
            return done.State == UpdateState.Ready && Left(root) == "ver1.0.19_261201,ver1.0.22_261201,ver2.0.0,ver9.9.9";
        });

        await Check("updates: a second window neither clears nor joins a download that runs", async () =>
        {
            var root = Fresh();
            Directory.CreateDirectory(Path.Combine(root, ".new"));
            File.WriteAllText(Path.Combine(root, ".new", "package.zip"), "the other window's half");
            UpdateResult second;
            string during;
            using (new FileStream(Path.Combine(root, ".new", "in-use"), FileMode.Create, FileAccess.Write, FileShare.None))
            {
                UpdateService.RemoveLeftovers(root);
                var service = Service(root, Releases(MadeRelease("ver9.9.9", package), package));
                second = await service.DownloadAsync((await service.CheckAsync()).Package!);
                during = File.Exists(Path.Combine(root, ".new", "package.zip")) ? "kept" : "gone";
            }

            UpdateService.RemoveLeftovers(root);
            Console.WriteLine($"      {second.State}, the other half {during}, after: [{Left(root)}]");
            return second.State == UpdateState.CannotWrite && during == "kept" && Left(root) == "";
        });

        try { Directory.Delete(made, true); } catch { /* temp */ }
    }

    /// <summary>Reports at once on the caller's thread (Progress posts to a context the check does not have).</summary>
    private sealed class Direct(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
