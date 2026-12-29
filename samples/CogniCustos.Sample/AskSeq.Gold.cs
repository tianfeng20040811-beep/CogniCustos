using System.Text.Json;
using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Sample;

public static partial class AskSeq
{
    /// <summary>
    /// For the practice talks only (CC_CASE_GOLD=file): the meaning of every sentence is taken from a file in place of a model, one line for each turn: "ID.turn|kind|lean|sentence // sentence".
    /// What comes out then is what the program makes of a right reading, so a wrong answer is the program's own.
    /// </summary>
    private sealed class GoldModel : IConstrainedModelProvider
    {
        private readonly Dictionary<string, string> _readings = new(StringComparer.Ordinal);

        public GoldModel(string file)
        {
            Read(file, _readings);
            if (Environment.GetEnvironmentVariable("CC_CASE_GOLD2") is { Length: > 0 } other && File.Exists(other)) Read(other, _other, _sure);
        }

        // CC_CASE_GOLD2=file: how sure the reader was of its kind, and what it would have read with the next one: "ID.turn|0.5840 order|lean|sentence // sentence" (AnswerFork)
        private readonly Dictionary<string, string> _other = new(StringComparer.Ordinal), _sure = new(StringComparer.Ordinal);

        private static void Read(string file, Dictionary<string, string> into, Dictionary<string, string>? sure = null)
        {
            foreach (var line in File.ReadAllLines(file))
                if (!line.StartsWith('#') && line.Split('|', 4) is [var id, var kind, var lean, var say])
                {
                    if (sure is not null) (sure[id.Trim()], kind) = (kind.Trim().Split(' ')[0], kind.Trim().Split(' ')[^1]);
                    into[id.Trim()] = JsonSerializer.Serialize(new { lean = lean.Trim(), kind = kind.Trim(), say = say.Split(" // ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) });
                }
        }

        /// <summary>The turn that is being asked: "FZC04.2".</summary>
        public string Now { get; set; } = string.Empty;

        /// <summary>CC_CASE_DUMP=file: every sentence goes there with what a trained reader is shown for it and its right reading, one JSON line each (to train the small reader on whole talks).</summary>
        private static readonly string? Dump = Environment.GetEnvironmentVariable("CC_CASE_DUMP");
        private string _dumped = string.Empty;

        public bool HasReader => Dump is { Length: > 0 };

        public string Id => "ollama:gold-4b";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;
        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());

        // the last line of what was asked shows what a model would have had to answer
        public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            var last = user.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? string.Empty;
            Console.WriteLine("    log    : meaning-gold: a model is asked: " + (last.Length > 150 ? last[^150..] : last));
            return Task.FromResult(last.Any(c => c is >= '\u4e00' and <= '\u9fff') ? "（这句由模型来答。）" : "(The model answers this one.)");
        }

        public Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default)
        {
            if (output.JsonSchema.Contains("\"say\"", StringComparison.Ordinal))
            {
                if (_readings.TryGetValue(Now, out var reading))
                {
                    if (HasReader && _dumped != Now)
                    {
                        _dumped = Now;
                        File.AppendAllText(Dump!, JsonSerializer.Serialize(new { id = Now, u = user, a = reading }) + "\n");
                    }

                    return Task.FromResult(_other.TryGetValue(Now, out var other) ? $"{reading}\t{_sure[Now]}\t{other}" : reading);
                }

                Console.WriteLine("    log    : meaning-gold: no reading for " + Now);
                return Task.FromResult("{}");
            }

            Console.WriteLine("    log    : meaning-gold: asked for something else: " + (output.JsonSchema.Length > 90 ? output.JsonSchema[..90] : output.JsonSchema));
            return Task.FromResult("{}");
        }
    }
}
