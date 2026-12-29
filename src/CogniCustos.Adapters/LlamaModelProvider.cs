using System.Runtime.InteropServices;
using System.Text;
using CogniCustos.Contracts;
using CogniCustos.Core;
using LLama;
using LLama.Common;
using LLama.Native;

namespace CogniCustos.Adapters;

/// <summary>
/// The bundled local model (docs/PARTITION-MODEL.md §8.7): llama.cpp through LLamaSharp,
/// loading a GGUF file from <c>&lt;root&gt;/models/builtin</c>. Loading is lazy so starting
/// the app costs nothing until the model is actually used.
///
/// Honest failure: when the file is missing the provider reports unavailable and the
/// router falls back to standby instead of pretending to answer.
/// </summary>
public sealed class LlamaModelProvider : IStreamingModelProvider, IConstrainedModelProvider, IDisposable
{
    private readonly string _modelPath;
    private readonly int _contextSize;
    private readonly int _gpuLayers;
    private readonly bool _preferVulkan;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private LLamaWeights? _weights;
    private StatelessExecutor? _executor;

    /// <param name="gpuLayers">0 = CPU only; a high number offloads every layer to the GPU backend.</param>
    /// <param name="preferVulkan">Use the Vulkan build (works on AMD Radeon) instead of the CPU one.</param>
    public LlamaModelProvider(string modelPath, int contextSize = DefaultContext, int gpuLayers = 0,
        bool preferVulkan = false)
    {
        _modelPath = modelPath;
        _contextSize = contextSize;
        _gpuLayers = gpuLayers;
        _preferVulkan = preferVulkan;
    }

    /// <summary>What this instance will actually use, for logs and the settings page.</summary>
    public string Backend => _preferVulkan && _gpuLayers > 0 && !VulkanMissing
        ? PromptLanguage.L($"vulkan · {_gpuLayers} 层", $"vulkan · {_gpuLayers} layers", $"vulkan · {_gpuLayers} lapisan")
        : "cpu";

    /// <summary>The context window this instance was built with; the advanced panel shows it.</summary>
    public int ContextSize => _contextSize;

    /// <summary>Hard output cap per answer (was a literal inside the inference call).</summary>
    public const int MaxTokens = 512;

    /// <summary>The context window: the system prompt with its tool list and a passage does not fit 2048 (design 04, B4).</summary>
    public const int DefaultContext = 4096;

    /// <summary>The same sampling temperature as the Ollama path: small models call tools more steadily (B5).</summary>
    public const float Temperature = 0.2f;

    /// <summary>How the conversation is wrapped for the default model; <see cref="ChatTemplates.For"/> has the one of each file.</summary>
    public static string ChatTemplate => ChatTemplates.QwenInstruct;

    public string Id => "builtin:" + Path.GetFileNameWithoutExtension(_modelPath);

    public ModelRole Role => ModelRole.Reasoning;

    public bool IsAvailable => File.Exists(_modelPath);

    /// <summary>This model file's template, from the shared contract so the panel cannot drift.</summary>
    private string Wrap(string system, string user) =>
        Template.Fill(ChatTemplates.For(_modelPath), new Dictionary<string, string>
        {
            ["system"] = system,
            ["user"] = user,
        });

    public Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        => CompleteAsync(system, user, static _ => { }, ct);

    /// <summary>The same inference, with every non-empty token handed to <paramref name="onText"/> as it comes (design 08, F-M2).</summary>
    public Task<string> CompleteAsync(string system, string user, Action<string> onText, CancellationToken ct = default) =>
        InferAsync(system, user, MaxTokens, () => new LLama.Sampling.DefaultSamplingPipeline { Temperature = Temperature }, onText, ct);

    /// <summary>Design 22, step 9: the frame prefix is computed once and kept; each call forks it and adds only its own suffix.</summary>
    public bool CacheConstrainedPrefix { get; set; } = true;

    /// <summary>
    /// Design 22, step 9: the context size of the calls that keep their prefix. 12-26: 6144. The instruction for reading the meaning counts 3,420 to
    /// 3,610 tokens (Qwen3.5 and Qwen2.5), a usual sentence with its lines and turns before it 350 to 420, at the most some 1,500, the answer 180.
    /// </summary>
    public const int FrameContext = 6144;

    /// <summary>
    /// 12-26: the kept prefix and the one sentence that goes on from it. Qwen3.5 keeps a running state for each of them; with room for one
    /// only, the fork is refused (NoKvSlot). Qwen2.5 does not mind.
    /// </summary>
    private const uint FrameSequences = 2;

    /// <summary>
    /// 12-26: where computed instructions are kept for the next start, a folder of its own; null keeps them in memory only. At most
    /// <see cref="PrefixStore.Most"/> files of 50 to 200 MB.
    /// </summary>
    public string? PrefixFolder { get; init; }

    private PrefixStore? _store;
    private string? _modelMark, _engineMark;

    /// <summary>
    /// 12-26: instructions computed before that have no file, for as long as another one is in use; the one used last at the end. With
    /// files this stays empty: with the 4B each would take some 150 MB of memory.
    /// </summary>
    private readonly List<(string Text, LLama.Batched.Conversation.State State)> _aside = [];

    /// <summary>With the one in use, four: reading the meaning and the intent frame, each in Chinese and in English.</summary>
    private const int MostAside = 3;

    private LLama.Batched.BatchedExecutor? _frameExecutor;

    /// <summary>The instruction in use. Only one is in the engine at a time; another one is put in its place in a tenth of a second.</summary>
    private LLama.Batched.Conversation? _framePrefix;

    /// <summary>The text of the finished frame prefix; null while none is finished (design 40, 10.2-2). Written under the lock.</summary>
    private string? _framePrefixText;

    /// <summary>The instruction in use lies in a file as well.</summary>
    private bool _framePrefixFiled;

    /// <summary>Design 40, 10.2-3: the prefix build asked for last, and the text it builds; <see cref="_prefixBuilds"/> has every one that still runs.</summary>
    private Task<string>? _prefixBuild;
    private string? _prefixBuilding;
    private readonly List<Task> _prefixBuilds = [];
    private readonly object _prefixLock = new();

    /// <summary>Design 40, 10.2-3: a prefix build is stopped only when the program closes, never by one sentence's time limit.</summary>
    private readonly CancellationTokenSource _life = new();

    /// <summary>A stand-in for the student's part when only the prefix is wanted (the prefix ends where the student's part starts).</summary>
    private const string WarmUpUser = "[warm-up]";

    /// <summary>
    /// Design 22, step 9: how the last constrained call went, for the timing runs: "cached" (the instruction was in use), "read back" (it was
    /// computed before and came from its file or from memory), "prefix built", "uncached"; null when the call gave up.
    /// </summary>
    public static string? LastFramePath { get; private set; }

    /// <summary>
    /// One Infer call decodes one batch; a prefix longer than a batch needs several (step 9). What is queued is always decoded to the
    /// end: 12-23, a sentence that reached its time limit during a decode left its batch in the executor that every sentence shares, and
    /// the next sentence failed at once (CannotSampleRequiresInferenceException). So a time limit is looked at between the steps of a
    /// sentence, never inside one; <paramref name="closing"/> is only for the prefix build, whose executor is thrown away when it stops.
    /// </summary>
    private static async Task InferAll(LLama.Batched.BatchedExecutor executor, CancellationToken closing = default)
    {
        do
        {
            closing.ThrowIfCancellationRequested();
            var result = await executor.Infer(CancellationToken.None).ConfigureAwait(false);
            if (result != LLama.Native.DecodeResult.Ok) throw new InvalidOperationException("frame decode failed: " + result);
        }
        while (executor.BatchQueueCount > 0);
    }

    /// <summary>The prompt as the plain call would send it, cut where the student's part starts: everything before it is the same each time.</summary>
    private (string Prefix, string Suffix) SplitPrompt(string system, string user)
    {
        var full = Wrap(system, user);
        var cut = full.LastIndexOf(user, StringComparison.Ordinal);
        if (cut <= 0) throw new InvalidOperationException("frame prompt has no user part");
        return (full[..cut], full[cut..]);
    }

    /// <summary>Design 22, R2: greedy sampling held to a GBNF grammar, at most <see cref="ConstrainedOutput.MaxTokens"/> tokens.</summary>
    public async Task<string> CompleteConstrainedAsync(string system, string user, ConstrainedOutput output, CancellationToken ct = default)
    {
        LastFramePath = null; // set once this call gets its answer: a call that gives up leaves none
        if (output.ByReader && HasReader) return await ReadAsync(system, user, output, ct).ConfigureAwait(false);
        if (output.ByTalker && HasTalker) return await TalkAsync(system, user, output, ct).ConfigureAwait(false);
        // design 40, 10.2-1: only the intent frame keeps a prefix. Any other constrained call goes the plain way with the grammar, with the
        // usual context size, and leaves the frame's prefix alone
        if (!CacheConstrainedPrefix || !output.KeepPrefix && !output.KeepsAlso)
        {
            LastFramePath = "uncached";
            GreedyGrammarSampler? held = null;
            var written = await InferAsync(system, user, output.MaxTokens,
                () => held = new GreedyGrammarSampler(output.Gbnf) { Weighed = output.TellsShare ? Enumerable.Range(0, 10).Select(i => _weights!.Tokenize(i.ToString(System.Globalization.CultureInfo.InvariantCulture), false, false, Encoding.UTF8)[^1]).ToHashSet() : null }, static _ => { }, ct)
                .ConfigureAwait(false);
            return output.TellsShare && held is not null ? written + "\t" + held.Share.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture) : written;
        }

        if (!IsAvailable)
            throw new FileNotFoundException(PromptLanguage.L("内置模型文件不存在", "The built-in model file does not exist"), _modelPath);

        var (prefixText, suffixText) = SplitPrompt(system, user);
        var path = "cached";
        while (true)
        {
            // design 40, 10.2-3: this sentence may give up at its time limit; the build goes on and the next sentence finds it done
            if (BuildRunningFor(prefixText) is { } running) path = await running.WaitAsync(ct).ConfigureAwait(false);
            await _gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                if (_framePrefixText != prefixText && _frameExecutor is not null && BringBack(prefixText) && path == "cached") path = "read back";
                if (_framePrefixText == prefixText)
                {
                    LastFramePath = path;
                    return await GoOnAsync(suffixText, output, ct).ConfigureAwait(false);
                }
            }
            finally
            {
                _gate.Release();
            }

            path = await PrefixBuildFor(prefixText).WaitAsync(ct).ConfigureAwait(false);
        }
    }

    /// <summary>One sentence, going on from the instruction in use. Called under the gate.</summary>
    private async Task<string> GoOnAsync(string suffixText, ConstrainedOutput output, CancellationToken ct)
    {
        try
        {
            var suffix = _frameExecutor!.Context.Tokenize(suffixText, false, true);
            if (_framePrefix!.TokenCount + suffix.Length + output.MaxTokens > FrameContext)
                throw new PromptTooLongException(_framePrefix.TokenCount + suffix.Length + output.MaxTokens, FrameContext);

            ct.ThrowIfCancellationRequested();   // before anything is queued; see InferAll
            using var turn = _framePrefix.Fork();
            return await AnswerAsync(_frameExecutor, turn, suffix, output, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or PromptTooLongException))
        {
            DropFrameExecutor(); // what is queued in it would fail the next sentence as well
            throw;
        }
    }

    /// <summary>What the engine answers to these tokens in this turn, held to the form.</summary>
    private async Task<string> AnswerAsync(LLama.Batched.BatchedExecutor executor, LLama.Batched.Conversation turn, LLamaToken[] prompt, ConstrainedOutput output, CancellationToken ct)
    {
        turn.Prompt(prompt);
        await InferAll(executor).ConfigureAwait(false);
        if (output.Fork is { } fork) return await ForkedAsync(executor, turn, output, fork, ct).ConfigureAwait(false);
        using var sampler = new GreedyGrammarSampler(output.Gbnf);
        var decoder = new StreamingTokenDecoder(Encoding.UTF8, _weights!);
        for (var i = 0; i < output.MaxTokens; i++)
        {
            ct.ThrowIfCancellationRequested();
            var token = sampler.Sample(executor.Context.NativeHandle, turn.GetSampleIndex());
            if (token.IsEndOfGeneration(_weights!.NativeHandle)) break;
            decoder.Add(token);
            turn.Prompt(token);
            await InferAll(executor).ConfigureAwait(false);
        }

        return decoder.Read().Trim();
    }

    /// <summary>
    /// The same, with an eye on one word of the answer (<see cref="AnswerFork"/>): the share it had, and, when the model was not sure of it, the answer it would have given with the next word. The
    /// second one goes on from the same place, so what was read of the question is not read again.
    /// </summary>
    private async Task<string> ForkedAsync(LLama.Batched.BatchedExecutor executor, LLama.Batched.Conversation turn, ConstrainedOutput output, AnswerFork fork, CancellationToken ct)
    {
        var words = fork.Words.Select(w => executor.Context.Tokenize(w, false, false)[0]).ToArray();
        var of = words[fork.Words.ToList().IndexOf(fork.Of)];
        var said = new List<LLamaToken>();
        var (at, share, next) = (-1, 1d, default(LLamaToken));
        LLama.Batched.Conversation? other = null;
        try
        {
            using var sampler = new GreedyGrammarSampler(output.Gbnf);
            var first = await WriteAsync(turn, sampler, text =>
            {
                if (at >= 0 || !text.Replace(" ", string.Empty).EndsWith(fork.Behind, StringComparison.Ordinal)) return;
                at = said.Count;
                (share, var best, next) = Shares(executor.Context.NativeHandle, turn.GetSampleIndex(), words);
                if (best == of && share < fork.Below) other = turn.Fork();
            }, said).ConfigureAwait(false);
            var told = first + "\t" + share.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture) + "\t";
            if (other is null) return told;

            using var second = new GreedyGrammarSampler(output.Gbnf);
            var before = said.Take(at).Append(next).ToList();
            second.Begin(executor.Context.NativeHandle, before);
            var opening = new StreamingTokenDecoder(Encoding.UTF8, _weights!);
            opening.AddRange(before);
            other.Prompt(next);
            await InferAll(executor).ConfigureAwait(false);
            return told + opening.Read() + await WriteAsync(other, second, null, []).ConfigureAwait(false);
        }
        finally
        {
            other?.Dispose();
        }

        async Task<string> WriteAsync(LLama.Batched.Conversation conversation, GreedyGrammarSampler sampler, Action<string>? look, List<LLamaToken> tokens)
        {
            var decoder = new StreamingTokenDecoder(Encoding.UTF8, _weights!);
            var text = new StringBuilder();
            for (var i = 0; i < output.MaxTokens; i++)
            {
                ct.ThrowIfCancellationRequested();
                look?.Invoke(text.ToString());
                var token = sampler.Sample(executor.Context.NativeHandle, conversation.GetSampleIndex());
                if (token.IsEndOfGeneration(_weights!.NativeHandle)) break;
                tokens.Add(token);
                decoder.Add(token);
                text.Append(decoder.Read());
                conversation.Prompt(token);
                await InferAll(executor).ConfigureAwait(false);
            }

            return text.ToString().Trim();
        }
    }

    /// <summary>What the best of these words has of all of them at this place of the answer, which one it is, and the one that comes after it.</summary>
    private static (double Share, LLamaToken Best, LLamaToken Next) Shares(SafeLLamaContextHandle context, int index, LLamaToken[] words)
    {
        var logits = context.GetLogitsIth(index);
        var scores = new double[words.Length];
        for (var i = 0; i < words.Length; i++) scores[i] = logits[(int)words[i]];
        var order = Enumerable.Range(0, words.Length).OrderByDescending(i => scores[i]).ToArray();
        return (1 / scores.Sum(s => Math.Exp(s - scores[order[0]])), words[order[0]], words[order[1]]);
    }

    // ---- the trained reader (12-26)

    /// <summary>The sentence with its lines and the turns before it: 300 to 700 tokens, at the most some 1,500; the answer 180.</summary>
    public const int ReaderContext = 3072;

    private LLama.Batched.BatchedExecutor? _readerExecutor;
    private LoraAdapter? _reader;
    private bool? _hasReader;

    /// <summary>
    /// 12-26: a small file trained for one call, the reading of what a sentence means: <c>&lt;model file&gt;.reader</c>, beside the model, or in the program's own folder for a model that was downloaded
    /// later. A model that was trained as a whole read just as well, and could write no message any more; so the model stays as its makers gave it, and this file works in that one call only.
    /// </summary>
    public static string? ReaderFor(string modelPath) => BesideModel(modelPath, ".reader");

    /// <summary>12-27: the same for talk and for short explanations, <c>&lt;model file&gt;.talk</c>. A small model hears an order well and talks badly ("That's a funny observation, and it sounds like you're trying to make a joke").</summary>
    public static string? TalkerFor(string modelPath) => BesideModel(modelPath, ".talk");

    private static string? BesideModel(string modelPath, string ending)
    {
        var name = Path.GetFileNameWithoutExtension(modelPath) + ending;
        return new[] { Path.GetDirectoryName(modelPath), Path.Combine(AppContext.BaseDirectory, "models", "builtin") }
            .Where(d => !string.IsNullOrEmpty(d)).Select(d => Path.Combine(d!, name)).FirstOrDefault(File.Exists);
    }

    public bool HasReader => _hasReader ??= ReaderFor(_modelPath) is not null;

    /// <summary>A line said before, the remark or the question, and an answer of 80 tokens.</summary>
    public const int TalkerContext = 1024;

    private LLama.Batched.BatchedExecutor? _talkerExecutor;
    private LoraAdapter? _talker;
    private bool? _hasTalker;

    public bool HasTalker => _hasTalker ??= TalkerFor(_modelPath) is not null;

    /// <summary>The likeliest word at this place, and the logarithm of the share it had of all of them.</summary>
    private static (LLamaToken Token, double Log) Likeliest(SafeLLamaContextHandle context, int index)
    {
        var logits = context.GetLogitsIth(index);
        var best = 0;
        for (var i = 1; i < logits.Length; i++) if (logits[i] > logits[best]) best = i;
        var (top, all) = (logits[best], 0d);
        foreach (var l in logits) if (l > top - 20) all += Math.Exp(l - top);
        return ((LLamaToken)best, -Math.Log(all));
    }

    /// <summary>One line, always the likeliest word, and behind a tab how sure of it the model was on the whole (the mean of the logarithms: near 0 it was, under -1.2 it was guessing).</summary>
    private async Task<string> TalkAsync(string system, string user, ConstrainedOutput output, CancellationToken ct)
    {
        if (!IsAvailable)
            throw new FileNotFoundException(PromptLanguage.L("内置模型文件不存在", "The built-in model file does not exist"), _modelPath);

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            EnsureExecutor();
            if (_talkerExecutor is null)
            {
                _talker ??= _weights!.NativeHandle.LoadLoraFromFile(AsciiPathOf(TalkerFor(_modelPath)!, say: false));
                _talkerExecutor = new LLama.Batched.BatchedExecutor(_weights!, new ModelParams(_modelPath) { ContextSize = TalkerContext, SeqMax = 1 });
                _talkerExecutor.Context.NativeHandle.SetLoraAdapters((_talker, 1f));
            }

            var prompt = _talkerExecutor.Context.Tokenize(Wrap(system, user), true, true);
            if (prompt.Length + output.MaxTokens > TalkerContext) throw new PromptTooLongException(prompt.Length + output.MaxTokens, TalkerContext);
            ct.ThrowIfCancellationRequested();   // before anything is queued; see InferAll
            using var turn = _talkerExecutor.Create();
            turn.Prompt(prompt);
            await InferAll(_talkerExecutor).ConfigureAwait(false);
            var decoder = new StreamingTokenDecoder(Encoding.UTF8, _weights!);
            var text = new StringBuilder();
            var (sum, count) = (0d, 0);
            for (var i = 0; i < output.MaxTokens; i++)
            {
                ct.ThrowIfCancellationRequested();
                var (token, log) = Likeliest(_talkerExecutor.Context.NativeHandle, turn.GetSampleIndex());
                (sum, count) = (sum + log, count + 1);
                if (token.IsEndOfGeneration(_weights!.NativeHandle)) break;
                decoder.Add(token);
                var piece = decoder.Read();
                var end = piece.IndexOf('\n');
                text.Append(end < 0 ? piece : piece[..end]);
                if (end >= 0 && text.ToString().Trim().Length > 0) break;   // one line is all that was asked for
                turn.Prompt(token);
                await InferAll(_talkerExecutor).ConfigureAwait(false);
            }

            LastFramePath = "talker";
            return text.ToString().Trim() + "\t" + (count == 0 ? 0 : sum / count).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or PromptTooLongException))
        {
            _talkerExecutor?.Dispose();
            _talkerExecutor = null;
            throw;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<string> ReadAsync(string system, string user, ConstrainedOutput output, CancellationToken ct)
    {
        if (!IsAvailable)
            throw new FileNotFoundException(PromptLanguage.L("内置模型文件不存在", "The built-in model file does not exist"), _modelPath);

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            EnsureExecutor();
            _readerExecutor ??= NewReader();
            var prompt = _readerExecutor.Context.Tokenize(Wrap(system, user), true, true);
            if (prompt.Length + output.MaxTokens > ReaderContext) throw new PromptTooLongException(prompt.Length + output.MaxTokens, ReaderContext);
            ct.ThrowIfCancellationRequested();   // before anything is queued; see InferAll
            using var turn = _readerExecutor.Create();
            var answer = await AnswerAsync(_readerExecutor, turn, prompt, output, ct).ConfigureAwait(false);
            LastFramePath = "reader";
            return answer;
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or PromptTooLongException))
        {
            _readerExecutor?.Dispose(); // what is queued in it would fail the next sentence as well
            _readerExecutor = null;
            throw;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>A small context of its own, the only one the trained file is put on. Called under the gate, with the weights loaded.</summary>
    private LLama.Batched.BatchedExecutor NewReader()
    {
        _reader ??= _weights!.NativeHandle.LoadLoraFromFile(AsciiPathOf(ReaderFor(_modelPath)!, say: false));
        // two: the answer, and the one that branches off from it (see ForkedAsync)
        var executor = new LLama.Batched.BatchedExecutor(_weights!, new ModelParams(_modelPath) { ContextSize = ReaderContext, SeqMax = 2 });
        executor.Context.NativeHandle.SetLoraAdapters((_reader, 1f));
        return executor;
    }

    /// <summary>
    /// Design 40, 10.2-4: get the prefix for this system prompt ready in the background (the program has started, the cursor entered the ask
    /// box): from its file when it has one, computed otherwise. Any instruction whose output keeps its prefix can be asked for; after several,
    /// the last one is in use and the others are ready to be put back. The task ends when the prefix is ready; cancelling
    /// <paramref name="ct"/> stops only the waiting, never the build.
    /// </summary>
    public Task WarmUpAsync(string system, ConstrainedOutput output, CancellationToken ct = default)
    {
        // the reader has nothing long to compute; the model and its file are loaded, and one word is asked for
        if (output.ByReader && HasReader && IsAvailable) return Task.Run(() => ReadAsync(system, WarmUpUser, output with { MaxTokens = 1 }, _life.Token)).WaitAsync(ct);
        if (!CacheConstrainedPrefix || !output.KeepPrefix && !output.KeepsAlso || !IsAvailable) return Task.CompletedTask;
        var (prefixText, _) = SplitPrompt(system, WarmUpUser);
        return PrefixBuildFor(prefixText).WaitAsync(ct);
    }

    private Task<string>? BuildRunningFor(string prefixText)
    {
        lock (_prefixLock) return _prefixBuild is { IsCompleted: false } && _prefixBuilding == prefixText ? _prefixBuild : null;
    }

    /// <summary>The task that has the prefix for <paramref name="prefixText"/> in use at its end, and says how it got there (started when none runs for it).</summary>
    private Task<string> PrefixBuildFor(string prefixText)
    {
        lock (_prefixLock)
        {
            if (_framePrefixText == prefixText) return Task.FromResult("cached");
            if (_prefixBuild is { IsCompleted: false } && _prefixBuilding == prefixText) return _prefixBuild;
            _prefixBuilding = prefixText;
            _prefixBuild = Task.Run(() => BuildPrefixAsync(prefixText));
            _prefixBuilds.RemoveAll(b => b.IsCompleted);
            _prefixBuilds.Add(_prefixBuild);
            return _prefixBuild;
        }
    }

    /// <summary>
    /// Design 40, 10.2-2 and -3: the frame prefix, brought back or computed under the gate. The old text is forgotten before anything is
    /// rebuilt, so a build stopped half-way is never taken for a finished one; only the program closing stops a build, never one sentence's
    /// time limit.
    /// </summary>
    private async Task<string> BuildPrefixAsync(string prefixText)
    {
        var life = _life.Token;
        await _gate.WaitAsync(life).ConfigureAwait(false);
        try
        {
            if (_framePrefixText == prefixText) return "cached"; // an earlier build made it meanwhile
            EnsureExecutor();
            _frameExecutor ??= NewFrameExecutor();
            if (BringBack(prefixText)) return "read back";
            PutAside();
            _frameExecutor ??= NewFrameExecutor();
            try
            {
                var prefix = _framePrefix = _frameExecutor.Create();
                prefix.Prompt(_frameExecutor.Context.Tokenize(prefixText, true, true));
                await InferAll(_frameExecutor, life).ConfigureAwait(false);
            }
            catch (Exception)
            {
                DropFrameExecutor(); // a part of it is still queued
                throw;
            }

            lock (_prefixLock) _framePrefixText = prefixText;
            _framePrefixFiled = FileNameOf(prefixText) is { } name && Store!.Keep(name, _framePrefix.Save);
            return "prefix built";
        }
        finally
        {
            _gate.Release();
        }
    }

    private LLama.Batched.BatchedExecutor NewFrameExecutor() =>
        new(_weights!, new ModelParams(_modelPath) { ContextSize = FrameContext, SeqMax = FrameSequences });

    private PrefixStore? Store => PrefixFolder is { Length: > 0 } folder ? _store ??= new PrefixStore(folder) : null;

    /// <summary>
    /// The engine and the processor or graphics card are in the name: they round differently, and an answer is to be the same after a start as
    /// before it. Null when nothing is kept in files.
    /// </summary>
    private string? FileNameOf(string prefixText)
    {
        if (Store is null) return null;
        try { _modelMark ??= PrefixStore.ModelMark(_modelPath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        _engineMark ??= $"{typeof(LLamaWeights).Assembly.GetName().Version} {LastNativeSet} {(UsesVulkanSet(LastNativeSet) ? LastDevice : null)}";
        return PrefixStore.NameFor(_modelMark, _engineMark, FrameContext, prefixText);
    }

    /// <summary>
    /// 12-26: put an instruction that was computed before in the place of the one in use, from its file or from memory. False when there is
    /// none, or when it cannot be read: then it has to be computed. Called under the gate, with an executor.
    /// </summary>
    private bool BringBack(string prefixText)
    {
        var name = FileNameOf(prefixText);
        var file = name is null ? null : Store!.Find(name);
        var at = _aside.FindIndex(a => a.Text == prefixText);
        if (file is null && at < 0) return false;
        PutAside(keeping: prefixText);
        at = _aside.FindIndex(a => a.Text == prefixText);
        try
        {
            var back = file is not null ? _frameExecutor!.Load(file) : _frameExecutor!.Load(_aside[at].State);
            _framePrefix = back;
            if (back.TokenCount != _frameExecutor.Context.Tokenize(prefixText, true, true).Length) throw new InvalidDataException("another instruction");
            _framePrefixFiled = file is not null;
            lock (_prefixLock) _framePrefixText = prefixText;
            return true;
        }
        catch (Exception)
        {
            // whole, but not what this engine can go on from: never the student's trouble, it is computed anew
            if (name is not null) Store!.Drop(name);
            DropFrameExecutor();
            return false;
        }
        finally
        {
            if (at >= 0)
            {
                _aside[at].State.Dispose();
                _aside.RemoveAt(at);
            }
        }
    }

    /// <summary>Take the instruction in use out of the engine; one that has no file is held in memory, the one used longest ago makes room.</summary>
    /// <param name="keeping">Never the one to make room: it is wanted next.</param>
    private void PutAside(string? keeping = null)
    {
        if (_framePrefix is null) return;
        var text = _framePrefixText;
        lock (_prefixLock) _framePrefixText = null;
        if (text is not null && !_framePrefixFiled)
        {
            try { _aside.Add((text, _framePrefix.Save())); }
            catch (Exception) { /* no memory for it: it is computed anew when it is wanted again */ }

            while (_aside.Count(a => a.Text != keeping) > MostAside)
            {
                var oldest = _aside.FindIndex(a => a.Text != keeping);
                _aside[oldest].State.Dispose();
                _aside.RemoveAt(oldest);
            }
        }

        _framePrefix.Dispose();
        _framePrefix = null;
    }

    private void DropFrameExecutor()
    {
        lock (_prefixLock) _framePrefixText = null;
        _framePrefix?.Dispose();
        _framePrefix = null;
        _frameExecutor?.Dispose();
        _frameExecutor = null;
    }

    private async Task<string> InferAsync(string system, string user, int maxTokens, Func<LLama.Sampling.ISamplingPipeline> sampling,
        Action<string> onText, CancellationToken ct)
    {
        // a failure is an exception, never an answer: a sentence returned here would be shown, or kept as a summary (T7)
        if (!IsAvailable)
            throw new FileNotFoundException(PromptLanguage.L("内置模型文件不存在", "The built-in model file does not exist"), _modelPath);

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        // 12-06: the first GPU run of a process may compile the Vulkan shaders (58 s the first time on the test laptop,
        // 1.8-6 s once the driver has them cached, also after a restart and from another folder). Until the first
        // token comes back the screen may say why it is slow; once one came, it never says it again in this run.
        var watchGpu = _preferVulkan && _gpuLayers > 0 && !_gpuAnswered;
        if (watchGpu) GpuPreparing = true;
        try
        {
            var executor = EnsureExecutor();
            var prompt = Wrap(system, user);
            // counted before sending: llama.cpp would otherwise shift the context and drop the system prompt (B4)
            var tokens = _weights!.Tokenize(prompt, true, true, Encoding.UTF8).Length;
            if (tokens + maxTokens > _contextSize) throw new PromptTooLongException(tokens + maxTokens, _contextSize);

            var parameters = new InferenceParams
            {
                MaxTokens = maxTokens,
                AntiPrompts = ["<|im_end|>", "<|endoftext|>"],
                SamplingPipeline = sampling(),
            };

            var builder = new StringBuilder();
            await foreach (var token in executor.InferAsync(prompt, parameters, ct).ConfigureAwait(false))
            {
                builder.Append(token);
                if (watchGpu && !_gpuAnswered)
                {
                    _gpuAnswered = true;
                    GpuPreparing = false;
                }

                if (!string.IsNullOrEmpty(token)) onText(token);
            }

            // LLamaSharp ends the loop quietly when it is stopped: half an answer must not go back as a whole one (as with Ollama)
            ct.ThrowIfCancellationRequested();
            var answer = builder.ToString().Trim();
            // review 12-23, 6: it stopped because no more tokens were allowed, not because it had finished
            if (AnswerMarks.Current is { } marks && answer.Length > 0 && _weights.Tokenize(builder.ToString(), false, false, Encoding.UTF8).Length >= maxTokens - 2) marks.Stopped.Add(answer);
            return answer;
        }
        finally
        {
            if (watchGpu) GpuPreparing = false;
            _gate.Release();
        }
    }

    /// <summary>12-06: true while the first GPU answer of this run is loading and has no token yet (it may be compiling shaders).</summary>
    public static bool GpuPreparing { get; private set; }

    private bool _gpuAnswered;

    public Task<float[]> EmbedAsync(string text, CancellationToken ct = default)
        => Task.FromResult(Array.Empty<float>());

    /// <summary>
    /// Review S1/S4: the native set beside the exe. The CPU build is picked by the instruction sets this CPU has
    /// (avx512, avx2, avx, noavx), so a CPU without AVX2 no longer crashes at the first question. The Vulkan set is used
    /// only when vulkan-1.dll loads; its CPU backend (ggml-cpu.dll) comes from the same CPU build. The set copied is
    /// recorded in native-set.txt beside the exe, and every file is overwritten whenever the wanted set differs, so
    /// turning acceleration off really goes back to the CPU build.
    /// </summary>
    private void EnsureNativeBesideApp()
    {
        var native = Path.Combine(AppContext.BaseDirectory, "runtimes",
            RuntimeInformation.RuntimeIdentifier, "native");
        if (!Directory.Exists(native))
        {
            // no native folders to choose from (a development layout): the loader's own pick, as before
            LastNativeSet = _preferVulkan && _gpuLayers > 0 ? "vulkan-default" : "default";
            return;
        }

        var cpuName = CpuBuild(native);
        var cpu = cpuName.Length == 0 ? native : Path.Combine(native, cpuName);
        var vulkan = Path.Combine(native, "vulkan");
        var wantVulkan = _preferVulkan && _gpuLayers > 0 && Directory.Exists(vulkan);
        VulkanMissing = false;
        if (wantVulkan && !VulkanLoads())
        {
            wantVulkan = false;
            VulkanMissing = true;
        }

        var wanted = wantVulkan ? "vulkan+" + cpuName : (cpuName.Length == 0 ? "native" : cpuName);
        LastNativeSet = wanted;
        var marker = Path.Combine(AppContext.BaseDirectory, "native-set.txt");
        string? recorded = null;
        try { recorded = File.Exists(marker) ? File.ReadAllText(marker).Trim() : null; }
        catch (IOException) { }

        var same = recorded == wanted;
        var files = new List<string>();
        if (wantVulkan)
        {
            files.AddRange(Directory.EnumerateFiles(vulkan));
            // the Vulkan set has no CPU backend, and llama.dll will not load without one (#22): take it from this CPU's build
            if (!File.Exists(Path.Combine(vulkan, "ggml-cpu.dll")) && File.Exists(Path.Combine(cpu, "ggml-cpu.dll")))
                files.Add(Path.Combine(cpu, "ggml-cpu.dll"));
        }
        else
        {
            files.AddRange(Directory.EnumerateFiles(cpu).Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)));
        }

        var (allCopied, denied) = (true, false);
        foreach (var file in files)
        {
            var target = Path.Combine(AppContext.BaseDirectory, Path.GetFileName(file));
            if (same && File.Exists(target)) continue;
            try
            {
                File.Copy(file, target, overwrite: true);
            }
            catch (IOException)
            {
                // another process is using the file; the loader keeps the previous copy, and the next start tries again
                allCopied = false;
            }
            catch (UnauthorizedAccessException)
            {
                (allCopied, denied) = (false, true);
            }
        }

        // 12-24, tried on "somebody else's computer": unzipped where this student may not write (Program Files, a shared folder), nothing
        // could be put beside the exe and no question was answered. The set is then loaded from the folder it came in
        if (denied || !allCopied && files.Any(f => !File.Exists(Path.Combine(AppContext.BaseDirectory, Path.GetFileName(f))))) LoadInPlace(files);

        if (allCopied && !same)
        {
            try { File.WriteAllText(marker, wanted); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>The order the native files need each other in: a file already loaded is found by its name, whatever folder it lies in.</summary>
    private static readonly string[] RuntimeFiles = ["vcruntime140.dll", "vcruntime140_1.dll", "msvcp140.dll", "msvcp140_1.dll", "vcomp140.dll"],
        SetFiles = ["ggml-base.dll", "ggml-cpu.dll", "ggml-vulkan.dll", "ggml.dll"];

    /// <summary>What <see cref="LoadInPlace"/> loads, in order: the C++ runtime beside the exe, then the set's own files (never an older set's file beside the exe).</summary>
    public static IReadOnlyList<string> InPlaceOrder(string appFolder, IReadOnlyList<string> set) =>
        [.. RuntimeFiles.Select(name => Path.Combine(appFolder, name)).Where(File.Exists),
            .. SetFiles.SelectMany(name => set.Where(f => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase)).Take(1))];

    private static void LoadInPlace(IReadOnlyList<string> set)
    {
        string? Of(string name) => set.FirstOrDefault(f => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase));
        if (Of("llama.dll") is not { } llama) return;
        var loaded = new Dictionary<string, IntPtr>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in InPlaceOrder(AppContext.BaseDirectory, set).Append(llama).Append(Of("mtmd.dll")).OfType<string>())
            if (NativeLibrary.TryLoad(file, out var handle)) loaded[Path.GetFileNameWithoutExtension(file)] = handle;
        try
        {
#if NET10_0_OR_GREATER
            // LLamaSharp for .NET 10 has a loader of its own
            LLama.Native.NativeLibraryConfig.All.WithLibrary(llama, Of("mtmd.dll"));
#else
            NativeLibrary.SetDllImportResolver(typeof(LLama.Native.NativeApi).Assembly,
                (name, _, _) => loaded.GetValueOrDefault(name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name));
#endif
        }
        catch (InvalidOperationException) { } // said once in this run already
    }

    /// <summary>Review A2: the native set that was put beside the program is the Vulkan one.</summary>
    public static bool UsesVulkanSet(string? nativeSet) => nativeSet?.StartsWith("vulkan", StringComparison.Ordinal) == true;

    /// <summary>Which native set the last load used ("avx2", "vulkan+avx2", "noavx"); null before the first load.</summary>
    public static string? LastNativeSet { get; private set; }

    /// <summary>Review S4: acceleration was on, but this computer has no Vulkan driver, so the CPU build was used.</summary>
    public static bool VulkanMissing { get; private set; }

    /// <summary>Review S1: the best CPU build this processor can run, among the folders the package ships.</summary>
    internal static string CpuBuild(string native) =>
        CpuBuild(native, System.Runtime.Intrinsics.X86.Avx512F.IsSupported, System.Runtime.Intrinsics.X86.Avx2.IsSupported,
            System.Runtime.Intrinsics.X86.Avx.IsSupported);

    /// <summary>The rule apart from the processor, so it can be tested: the first shipped folder this CPU can run; "" for the base folder.</summary>
    public static string CpuBuild(string native, bool avx512, bool avx2, bool avx)
    {
        var order = new List<string>();
        if (avx512) order.Add("avx512");
        if (avx2) order.Add("avx2");
        if (avx) order.Add("avx");
        order.Add("noavx");
        foreach (var name in order)
            if (Directory.Exists(Path.Combine(native, name)) && File.Exists(Path.Combine(native, name, "llama.dll"))) return name;
        return string.Empty;
    }

    /// <summary>Design 24, R4g: the environment check's Vulkan row (the loader opens or not).</summary>
    public static bool ProbeVulkan()
    {
        try
        {
            return VulkanLoads();
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Design 24, R4g: where a copy of the model would go when the app folder's path is not plain English; null when
    /// no candidate works. No folder is created and nothing is copied.
    /// </summary>
    public static string? ProbeMirror() =>
        PickMirrorDir(MirrorCandidates(), dir => Directory.Exists(dir) ? ShortPathOf(dir) : null);

    /// <summary>Review S4: the Vulkan loader is part of the graphics driver; without it the Vulkan build cannot start.</summary>
    private static bool VulkanLoads()
    {
        if (!NativeLibrary.TryLoad("vulkan-1.dll", out var handle)) return false;
        NativeLibrary.Free(handle);
        return true;
    }

    /// <summary>
    /// llama.cpp opens the GGUF with a narrow (non-Unicode) file call on Windows, so a data
    /// directory whose path contains non-ASCII characters cannot be opened by it. When that
    /// happens the file is mirrored once into an ASCII path under LocalApplicationData and
    /// loaded from there; everything else keeps using the real location.
    /// </summary>
    private string ResolveLoadPath() => AsciiPathOf(_modelPath, say: true);

    /// <summary>The same for any file the engine opens; <paramref name="say"/>: a copy is announced (the model's own file, about a gigabyte).</summary>
    private static string AsciiPathOf(string file, bool say)
    {
        if (file.All(c => c < 128)) return file;

        // a Windows 8.3 short path is plain ASCII and points at the same file, so a
        // non-ASCII data directory works without copying half a gigabyte
        var shortPath = ShortPathOf(file);
        if (!string.IsNullOrEmpty(shortPath) && shortPath.All(c => c < 128)) return shortPath;

        // review S8 (12-06): with a Chinese Windows user name the per-user folder is not ASCII either; the mirror
        // goes to the first folder whose path (or short path) is plain ASCII
        var asciiDir = PickMirrorDir(MirrorCandidates(), dir =>
        {
            try { Directory.CreateDirectory(dir); } catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; }
            return ShortPathOf(dir);
        }) ?? throw new InvalidOperationException(PromptLanguage.L(
            "模型文件所在的文件夹路径里有中文，内置模型读不了；也找不到一个纯英文路径的文件夹来放一份副本。请把程序解压到只有英文字母的文件夹（例如 D:\\CogniCustos）再试。",
            "The model file's folder path has non-English characters, which the built-in model cannot read, and no folder with a plain English path was found for a copy. Unzip the app into a folder whose path has only English letters (for example D:\\CogniCustos) and try again."));
        Directory.CreateDirectory(asciiDir);

        var mirrored = Path.Combine(asciiDir, Path.GetFileName(file));
        var sourceLength = new FileInfo(file).Length;
        if (File.Exists(mirrored) && new FileInfo(mirrored).Length == sourceLength) return mirrored;

        // the copy is about a gigabyte: say where it goes (the log and the model status show it)
        if (say) MirrorNotice = PromptLanguage.L(
            $"程序文件夹的路径里有中文，内置模型第一次使用前要把模型复制一份到 {asciiDir}（约 {sourceLength / (1024 * 1024)} MB），之后不再复制。",
            $"The app folder's path has non-English characters, so before its first use the built-in model is copied once to {asciiDir} (about {sourceLength / (1024 * 1024)} MB).",
            $"Laluan folder aplikasi mengandungi aksara bukan Inggeris, jadi sebelum kali pertama digunakan, model terbina dalam akan disalin sekali ke {asciiDir} (lebih kurang {sourceLength / (1024 * 1024)} MB).");
        var partial = mirrored + ".part";
        File.Copy(file, partial, overwrite: true);
        File.Move(partial, mirrored, overwrite: true);
        return mirrored;
    }

    /// <summary>Review S8: set when the model had to be copied to a plain-ASCII folder; null otherwise.</summary>
    public static string? MirrorNotice { get; private set; }

    /// <summary>
    /// Review S8 (12-07): said at start-up, before any copy: the model at <paramref name="modelPath"/> will be copied once
    /// to a plain-ASCII folder before its first answer (its path is not ASCII, has no ASCII short path, and no
    /// copy is there yet). Null when nothing will be copied.
    /// </summary>
    public static string? MirrorPlan(string modelPath)
    {
        try
        {
            if (string.IsNullOrEmpty(modelPath) || modelPath.All(c => c < 128) || !File.Exists(modelPath)) return null;
            if (ShortPathOf(modelPath) is { Length: > 0 } alias && alias.All(c => c < 128)) return null;
            var length = new FileInfo(modelPath).Length;
            foreach (var dir in MirrorCandidates())
            {
                var copy = Path.Combine(dir, Path.GetFileName(modelPath));
                if (File.Exists(copy) && new FileInfo(copy).Length == length) return null;
            }

            var target = PickMirrorDir(MirrorCandidates(), dir => Directory.Exists(dir) ? ShortPathOf(dir) : null)
                         ?? MirrorCandidates().FirstOrDefault(d => d.All(c => c < 128)) ?? "C:\\CogniCustos-models";
            return PromptLanguage.L(
                $"程序所在文件夹的路径里有中文，内置模型读不了这样的路径。第一次提问前，程序会把模型复制一份到 {target}（约 {length / (1024 * 1024)} MB），这一次会多等一两分钟，以后不再复制。想避免复制，可以把程序解压到只有英文字母的文件夹（例如 D:\\CogniCustos）。",
                $"The app folder's path has non-English characters, which the built-in model cannot read. Before the first question the app copies the model once to {target} (about {length / (1024 * 1024)} MB); that first answer takes a minute or two longer, later ones do not. To avoid the copy, unzip the app into a folder whose path has only English letters (for example D:\\CogniCustos).",
                $"Laluan folder aplikasi mengandungi aksara bukan Inggeris, yang tidak dapat dibaca oleh model terbina dalam. Sebelum soalan pertama, aplikasi akan menyalin model itu sekali ke {target} (lebih kurang {length / (1024 * 1024)} MB); jawapan pertama itu mengambil masa seminit dua lebih lama, tetapi jawapan yang seterusnya tidak. Untuk mengelakkan penyalinan, ekstrak aplikasi ini ke dalam folder yang laluannya hanya mengandungi huruf Inggeris (contohnya D:\\CogniCustos).");
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Where a mirror may go, in order: the per-user folder, ProgramData, then the system drive.</summary>
    private static IEnumerable<string> MirrorCandidates()
    {
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CogniCustos", "models");
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "CogniCustos", "models");
        var drive = Path.GetPathRoot(Environment.SystemDirectory);
        if (!string.IsNullOrEmpty(drive)) yield return Path.Combine(drive, "CogniCustos-models");
    }

    /// <summary>
    /// Review S8: the first candidate folder whose path is plain ASCII, or whose short (8.3) path is; null when none is.
    /// <paramref name="shortPath"/> creates the folder and gives its short path (null when it cannot).
    /// </summary>
    public static string? PickMirrorDir(IEnumerable<string> candidates, Func<string, string?> shortPath)
    {
        foreach (var dir in candidates)
        {
            if (string.IsNullOrEmpty(dir)) continue;
            if (dir.All(c => c < 128)) return dir;
            var alias = shortPath(dir);
            if (!string.IsNullOrEmpty(alias) && alias.All(c => c < 128)) return alias;
        }

        return null;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern uint GetShortPathNameW(string lpszLongPath, System.Text.StringBuilder lpszShortPath, uint cchBuffer);

    private static string? ShortPathOf(string path)
    {
        try
        {
            var buffer = new System.Text.StringBuilder(1024);
            var length = GetShortPathNameW(path, buffer, (uint)buffer.Capacity);
            return length > 0 && length < buffer.Capacity ? buffer.ToString() : null;
        }
        catch
        {
            return null;
        }
    }

    private StatelessExecutor EnsureExecutor()
    {
        if (_executor is not null) return _executor;

        // the CPU backend ships its native library under runtimes/<rid>/native (with AVX
        // variants in subfolders); point the loader there before the first native call
        NativeModelLog.Route(); // design 50, C2: before it, so nothing reaches the error stream
        EnsureNativeBesideApp();

        ModelParams parameters;
        try
        {
            parameters = new ModelParams(ResolveLoadPath())
            {
                ContextSize = (uint)_contextSize,
                // review A2 (12-07): with the CPU set loaded (no usable Vulkan) no layer goes to a GPU and no device is named
                GpuLayerCount = UsesVulkanSet(LastNativeSet) ? _gpuLayers : 0,
            };
        }
        catch (Exception ex) when (IsNativeLoadFailure(ex))
        {
            // 12-24: this is the first native call, so a library that cannot be loaded fails here, not at LoadFromFile
            throw NativeNotLoaded(ex);
        }

        (string Name, string Description)? chosenVulkan = null;
        if (_preferVulkan && _gpuLayers > 0 && UsesVulkanSet(LastNativeSet))
        {
            // 0.30 hands device selection to llama.cpp via these names; without it the
            // Vulkan build loads but keeps every layer on the CPU. User test 12-06 (#22): Vulkan0 is often the
            // integrated GPU (on the test laptop: Intel, with the RTX 4060 as Vulkan1), so the discrete one is chosen
            var (device, description) = PickVulkanDevice();
            parameters.Devices = [device];
            LastDevice = description;
            chosenVulkan = (device, description);
        }

        try
        {
            _weights = LLamaWeights.LoadFromFile(parameters);
            // design 29, R20: the speech model may follow onto this GPU when it is a discrete one
            if (chosenVulkan is { } loaded) LastVulkanDevice = loaded;
        }
        catch (Exception ex) when (ex.GetType().Name.Contains("UnknownDevice", StringComparison.Ordinal))
        {
            // review A2: a device name the loaded build does not know; say it in the student's words
            throw new InvalidOperationException(CogniCustos.Core.PromptLanguage.L(
                "内置模型找不到可用的显卡。请在设置的「模型配置」里关掉硬件加速，改用 CPU 运行。",
                "The built-in model found no graphics card it can use. Turn hardware acceleration off under Settings › Model configuration to run on the CPU."), ex);
        }
        catch (LLama.Exceptions.LoadWeightsFailedException ex)
        {
            // 12-24: its own message is English and holds the whole path
            throw new InvalidOperationException(NotOpened(contextFailed: false), ex);
        }
        catch (Exception ex) when (IsNativeLoadFailure(ex))
        {
            throw NativeNotLoaded(ex);
        }

        try
        {
            _executor = new StatelessExecutor(_weights, parameters);
        }
        catch (LLama.Exceptions.RuntimeError ex)
        {
            // 12-24: "Failed to create context from model": the working memory could not be had. The weights go again, or
            // every further question would load the file once more on top of them
            _weights.Dispose();
            _weights = null;
            throw new InvalidOperationException(NotOpened(contextFailed: true), ex);
        }

        return _executor;
    }

    /// <summary>The native library itself could not be loaded, in the student's words and in the answer's language (see <see cref="NotOpenedWords"/>).</summary>
    private static InvalidOperationException NativeNotLoaded(Exception ex)
    {
        // review S4: the GPU set did not load; say it is the graphics side, not the VC++ runtime
        if (UsesVulkanSet(LastNativeSet))
            return new InvalidOperationException(PromptLanguage.A(
                "内置模型的显卡加速（Vulkan）在这台电脑上启动不了，可能是显卡驱动太旧或不支持。请在设置的「模型配置」里关掉硬件加速，改用 CPU 运行，然后重新打开程序。",
                "The built-in model's graphics acceleration (Vulkan) could not start on this computer; the graphics driver may be too old or not support it. Turn hardware acceleration off under Settings › Model configuration to run on the CPU, then restart the app."), ex);
        // user test 12-06 (#23): a computer without the VC++ runtime (or with a broken copy) cannot load llama.dll;
        // say what it means in the student's words instead of a crash or an English loader message
        return new InvalidOperationException(PromptLanguage.A(
            "内置模型的底层程序库加载不了，这台电脑可能缺少 Microsoft Visual C++ 运行库。发布包里本来带着这几个文件（msvcp140.dll、vcruntime140.dll 等），请确认解压时没有漏掉；也可以改用 Ollama 或云端模型。",
            "The built-in model's native library could not be loaded; this computer may be missing the Microsoft Visual C++ runtime. The package carries those files (msvcp140.dll, vcruntime140.dll and others), so check nothing was left out when unzipping; or use Ollama or a cloud model instead."), ex);
    }

    private string NotOpened(bool contextFailed)
    {
        var bundled = Path.GetFullPath(_modelPath).StartsWith(Path.GetFullPath(AppContext.BaseDirectory), StringComparison.OrdinalIgnoreCase);
        var onGpu = UsesVulkanSet(LastNativeSet) && _gpuLayers > 0;
        var shortOfMemory = false;
        try { shortOfMemory = FreeCommitBytes() is { } free && free < new FileInfo(_modelPath).Length * 11 / 10 + 512L * 1024 * 1024; }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return NotOpenedWords(Path.GetFileName(_modelPath), bundled, onGpu, contextFailed || shortOfMemory);
    }

    /// <summary>
    /// 12-24: why the built-in model could not be opened and what to do, in the student's words. A graphics card is said first
    /// (its memory is what runs out on a small one), then the computer's memory; only then is it the file. One that came with
    /// the zip cannot be downloaded over, so that one is unzipped again. In the answer's language: PlainErrors keeps only such a sentence.
    /// </summary>
    public static string NotOpenedWords(string file, bool bundled, bool onGpu, bool shortOfMemory)
    {
        if (onGpu)
            return PromptLanguage.A(
                $"内置模型（{file}）没能在显卡上打开，可能是显存不够。请在设置的「模型配置」里关掉硬件加速，改用 CPU 运行。",
                $"The built-in model ({file}) could not be opened on the graphics card, which may not have enough memory. Turn hardware acceleration off under Settings › Model configuration to run on the CPU.",
                $"Model terbina dalam ({file}) tidak dapat dibuka pada kad grafik; memori kad itu mungkin tidak mencukupi. Matikan pecutan perkakasan di Tetapan › Konfigurasi model supaya model berjalan pada CPU.");
        if (shortOfMemory)
            return PromptLanguage.A(
                $"内存不够，内置模型（{file}）这次没能打开。关掉几个别的程序再问一次；还是不行，在设置的「模型配置」里换一个小一点的模型。",
                $"There was not enough memory to open the built-in model ({file}) this time. Close some other programs and ask again; if it still fails, choose a smaller model under Settings › Model configuration.",
                $"Memori tidak mencukupi untuk membuka model terbina dalam ({file}) kali ini. Tutup beberapa program lain dan tanya sekali lagi; jika masih gagal, pilih model yang lebih kecil di Tetapan › Konfigurasi model.");
        return bundled
            ? PromptLanguage.A(
                $"内置模型的文件打不开（{file}），可能没有解压完整，或者已经损坏。请把压缩包整个重新解压一次。",
                $"The built-in model's file could not be opened ({file}); it may not have been fully extracted, or it is damaged. Extract the whole zip again.",
                $"Fail model terbina dalam tidak dapat dibuka ({file}); fail itu mungkin tidak diekstrak sepenuhnya, atau sudah rosak. Ekstrak keseluruhan fail zip sekali lagi.")
            : PromptLanguage.A(
                $"内置模型的文件打不开（{file}），可能没有下载完整，或者已经损坏。请在设置的「存储与数据」里删掉它，再到「模型配置」重新下载；也可以先用 Ollama 或云端模型。",
                $"The built-in model's file could not be opened ({file}); it may be incomplete or damaged. Delete it under Settings › Storage and data, then download it again under Model configuration; or use Ollama or a cloud model for now.",
                $"Fail model terbina dalam tidak dapat dibuka ({file}); fail itu mungkin tidak lengkap atau rosak. Padam fail itu di Tetapan › Storan dan data, kemudian muat turun semula di Konfigurasi model; atau gunakan Ollama atau model awan buat masa ini.");
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhysical, FreePhysical, TotalCommit, FreeCommit, TotalVirtual, FreeVirtual, FreeExtended;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    /// <summary>What programs may still ask Windows for (memory and page file together); null when it cannot be read.</summary>
    public static long? FreeCommitBytes()
    {
        if (!OperatingSystem.IsWindows()) return null;
        var status = new MemoryStatus { Length = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MemoryStatus>() };
        return GlobalMemoryStatusEx(ref status) ? (long)status.FreeCommit : null;
    }

    /// <summary>Design 29, R20: the Vulkan device the built-in model loaded on in this run ("Vulkan1", its description); null until then.</summary>
    public static (string Name, string Description)? LastVulkanDevice { get; private set; }

    private const string DiscretePattern = @"NVIDIA|GeForce|RTX|Quadro|Radeon\s*(RX|Pro)|\bArc(?:\(TM\))?\s+[AB]\d{3}";

    /// <summary>Design 29, R20: the description names a discrete GPU (the rule ChooseDevice gives 2 points).</summary>
    public static bool IsDiscrete(string description) =>
        System.Text.RegularExpressions.Regex.IsMatch(description, DiscretePattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>#22: the GPU the built-in model last ran on ("NVIDIA GeForce RTX 4060 Laptop GPU"); null until it ran on one.</summary>
    public static string? LastDevice { get; private set; }

    [System.Runtime.InteropServices.DllImport("ggml-base", CallingConvention = System.Runtime.InteropServices.CallingConvention.Cdecl)]
    private static extern IntPtr ggml_backend_dev_description(IntPtr device);

    /// <summary>#22: the Vulkan device to use: a discrete GPU before an integrated one; Vulkan0 when nothing can be told apart.</summary>
    private static (string Name, string Description) PickVulkanDevice()
    {
        var found = new List<(string Name, string Description)>();
        try
        {
            var count = (int)LLama.Native.NativeApi.ggml_backend_dev_count();
            for (var i = 0; i < count; i++)
            {
                var dev = LLama.Native.NativeApi.ggml_backend_dev_get((nuint)i);
                var name = System.Runtime.InteropServices.Marshal.PtrToStringAnsi(LLama.Native.NativeApi.ggml_backend_dev_name(dev)) ?? string.Empty;
                if (!name.StartsWith("Vulkan", StringComparison.OrdinalIgnoreCase)) continue;
                string description;
                try { description = System.Runtime.InteropServices.Marshal.PtrToStringAnsi(ggml_backend_dev_description(dev)) ?? name; }
                catch (Exception) { description = name; }
                found.Add((name, description));
            }
        }
        catch (Exception)
        {
            // the device list cannot be read: the first Vulkan device, as before
        }

        return ChooseDevice(found);
    }

    /// <summary>#22: the rule, apart from the native calls so it can be tested.</summary>
    public static (string Name, string Description) ChooseDevice(IReadOnlyList<(string Name, string Description)> devices)
    {
        if (devices.Count == 0) return ("Vulkan0", "Vulkan0");
        static int Score(string d)
        {
            if (IsDiscrete(d)) return 2;
            if (System.Text.RegularExpressions.Regex.IsMatch(d, @"Intel|UHD|Iris|Graphics Controller|Radeon\(TM\) Graphics|Vega|llvmpipe|Basic Render", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return 0;
            return 1;
        }

        return devices.Select((d, i) => (d, i)).OrderByDescending(x => Score(x.d.Description)).ThenBy(x => x.i).First().d;
    }

    /// <summary>The native llama library (or one it needs) could not be loaded, as opposed to a bad model file.</summary>
    internal static bool IsNativeLoadFailure(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException or TypeInitializationException) return true;
            if (e.GetType().Name == "RuntimeError" && e.Message.Contains("native library", StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }

    public void Dispose()
    {
        // design 40, 10.2-3: closing the program is the one thing that stops a prefix build; let it stop before the model is freed
        _life.Cancel();
        var stopped = true;
        Task[] builds;
        lock (_prefixLock) builds = [.. _prefixBuilds];
        try { stopped = Task.WaitAll(builds, TimeSpan.FromSeconds(10)); }
        catch (AggregateException) { /* cancelled or failed: it has let go of the model */ }
        if (!stopped) return; // still decoding: the process exit frees the native objects, not this call under the build's feet

        _executor = null;
        _readerExecutor?.Dispose();
        _readerExecutor = null;
        _talkerExecutor?.Dispose();
        _talkerExecutor = null;
        DropFrameExecutor();
        foreach (var (_, state) in _aside) state.Dispose();
        _aside.Clear();
        _weights?.Dispose();
        _weights = null;
        _gate.Dispose();
        _life.Dispose();
    }
}
