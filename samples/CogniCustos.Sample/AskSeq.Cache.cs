using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CogniCustos.Contracts;

namespace CogniCustos.Sample;

public static partial class AskSeq
{
    private static readonly int CoolAt = int.TryParse(Environment.GetEnvironmentVariable("CC_CASE_COOL"), out var most) ? most : 0;

    /// <summary>For long rounds only (CC_CASE_COOL=79): before a question goes to the model the graphics card is looked at, and the round rests until it has cooled down.</summary>
    private static void Cool()
    {
        if (CoolAt == 0 || Heat() is not { } now || now < CoolAt) return;
        for (var i = 0; i < 60 && Heat() is { } still && still > CoolAt - 12; i++) Thread.Sleep(2000);

        static int? Heat()
        {
            try
            {
                using var look = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("nvidia-smi", "--query-gpu=temperature.gpu --format=csv,noheader,nounits") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
                return look is not null && int.TryParse(look.StandardOutput.ReadToEnd().Trim().Split('\n')[0], out var degrees) ? degrees : null;
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// For the practice talks only (CC_CASE_CACHE=folder): what a model answered to exactly the same words before is taken from the folder, so a round after a change of the program asks the model
    /// only what has changed. The answers come from the same model at temperature 0.
    /// </summary>
    private sealed class CachedModel : IConstrainedModelProvider, INetworkModel
    {
        private readonly IModelProvider _inner;
        private readonly ConcurrentDictionary<string, string> _known = new(StringComparer.Ordinal);
        private readonly string _own;
        private readonly Lock _write = new();
        private static readonly JsonSerializerOptions Plain = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        public CachedModel(IModelProvider inner, string folder)
        {
            _inner = inner;
            Directory.CreateDirectory(folder);
            _own = Path.Combine(folder, $"{Environment.ProcessId}-{DateTime.Now:HHmmssfff}.jsonl");
            foreach (var file in Directory.GetFiles(folder, "*.jsonl"))
            {
                using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var reader = new StreamReader(stream, Encoding.UTF8);
                while (reader.ReadLine() is { } line)
                    try
                    {
                        if (JsonSerializer.Deserialize<string[]>(line) is [var key, var said, ..]) _known[key] = said;
                    }
                    catch (JsonException)
                    {
                        // a line another run is just writing
                    }
            }
        }

        public int Asked { get; private set; }
        public int Known { get; private set; }
        public string Id => _inner.Id;
        public ModelRole Role => _inner.Role;
        public bool IsAvailable => _inner.IsAvailable;
        public bool HasReader => _inner is IConstrainedModelProvider { HasReader: true };
        public string BaseUrl => (_inner as INetworkModel)?.BaseUrl ?? "http://127.0.0.1:11434";
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => _inner.EmbedAsync(text, ct);

        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default) =>
            OnceAsync("plain", system, user, () => _inner.CompleteAsync(system, user, ct));

        public Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default) =>
            OnceAsync(output.JsonSchema + output.MaxTokens, system, user, () => ((IConstrainedModelProvider)_inner).CompleteConstrainedAsync(system, user, output, ct));

        private async Task<string> OnceAsync(string how, string system, string user, Func<Task<string>> ask)
        {
            var key = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(string.Join('\u0001', Id, how, system, user))));
            if (_known.TryGetValue(key, out var before)) { Known++; return before; }
            var said = await ask().ConfigureAwait(false);
            Asked++;
            _known[key] = said;
            lock (_write) File.AppendAllText(_own, JsonSerializer.Serialize(new[] { key, said, system.Length > 60 ? system[..60] : system, user }, Plain) + "\n", new UTF8Encoding(false));
            return said;
        }
    }
}
