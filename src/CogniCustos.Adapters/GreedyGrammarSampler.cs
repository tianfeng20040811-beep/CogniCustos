using System.Numerics.Tensors;
using LLama.Native;
using LLama.Sampling;

namespace CogniCustos.Adapters;

/// <summary>
/// 12-26: greedy sampling held to a GBNF grammar, with the same answer as <see cref="GreedySamplingPipeline"/> and a grammar, sooner.
/// That one puts the whole vocabulary to the grammar for every token (47 ms a token with Qwen3.5's 248,000 words, 0.7-3 ms here).
/// Here the best token is asked first; when the grammar refuses it, the best 64, and only then all of them. Each step looks at the
/// tokens with the highest scores, so the first one the grammar allows is the one the slow way finds.
/// </summary>
public sealed class GreedyGrammarSampler(string gbnf, string root = "root") : ISamplingPipeline
{
    private const int Few = 64;

    /// <summary>
    /// The grammar goes to the engine in the code page of the computer, not in UTF-8. On a Chinese Windows the titles of the guide pages became other bytes, the grammar could not be read, and the engine
    /// ended the whole program at the next word (12-26). Written with \uXXXX it is plain ASCII, and the same everywhere.
    /// </summary>
    private readonly string _gbnf = InAscii(gbnf);

    /// <summary>The same grammar with every character outside ASCII written as its number.</summary>
    public static string InAscii(string grammar)
    {
        if (grammar.All(char.IsAscii)) return grammar;
        var plain = new System.Text.StringBuilder(grammar.Length * 3);
        foreach (var c in grammar.EnumerateRunes())
            if (c.IsAscii) plain.Append((char)c.Value);
            else plain.Append(c.IsBmp ? $"\\u{c.Value:X4}" : $"\\U{c.Value:X8}");
        return plain.ToString();
    }

    /// <summary>12-28: of these tokens (the digits of a number) the share is kept that each had among all there are.</summary>
    public IReadOnlySet<LLamaToken>? Weighed { get; init; }

    /// <summary>The shares of the weighed tokens that were written, multiplied.</summary>
    public double Share { get; private set; } = 1;

    private readonly LLamaTokenData[] _few = new LLamaTokenData[Few];
    private readonly int[] _ids = new int[Few];
    private readonly float[] _scores = new float[Few];
    private LLamaTokenData[]? _all;
    private SafeLLamaSamplerChainHandle? _grammar;

    /// <summary>The answer has begun with these tokens already.</summary>
    public void Begin(SafeLLamaContextHandle ctx, IEnumerable<LLamaToken> said)
    {
        foreach (var token in said) Grammar(ctx).Accept(token);
    }

    private SafeLLamaSamplerChainHandle Grammar(SafeLLamaContextHandle ctx)
    {
        if (_grammar is not null) return _grammar;
        _grammar = SafeLLamaSamplerChainHandle.Create(LLamaSamplerChainParams.Default());
        _grammar.AddGrammar(ctx.ModelHandle.Vocab, _gbnf, root);
        return _grammar;
    }

    public LLamaToken Sample(SafeLLamaContextHandle ctx, int index)
    {
        Grammar(ctx);
        var logits = ctx.GetLogitsIth(index);
        var best = TensorPrimitives.IndexOfMax(logits);
        _few[0] = new LLamaTokenData((LLamaToken)best, logits[best], 0);
        var token = Allowed(_few.AsMemory(0, 1)) ?? Allowed(_few.AsMemory(0, TakeBest(logits))) ?? Allowed(Everything(logits));
        // nothing is allowed any more: the slow way hands back a token here as well, and the caller's limit ends the answer
        var chosen = token ?? (LLamaToken)best;
        if (Weighed?.Contains(chosen) == true)
        {
            var (top, all) = (logits[best], 0d);
            foreach (var l in logits) all += Math.Exp(l - top);
            Share *= Math.Exp(logits[(int)chosen] - top) / all;
        }

        if (token is not null) _grammar!.Accept(chosen);
        return chosen;
    }

    /// <summary>The best of these the grammar allows; null when it refuses them all.</summary>
    private LLamaToken? Allowed(Memory<LLamaTokenData> tokens)
    {
        using (LLamaTokenDataArrayNative.Create(new LLamaTokenDataArray(tokens, false), out var native)) _grammar!.Apply(ref native);
        LLamaToken? best = null;
        var top = float.NegativeInfinity;
        foreach (var t in tokens.Span)
            if (t.Logit > top) (top, best) = (t.Logit, t.ID);
        return best;
    }

    /// <summary>The highest scores, kept in order while the vocabulary goes by once; how many there are.</summary>
    private int TakeBest(ReadOnlySpan<float> logits)
    {
        var n = 0;
        for (var id = 0; id < logits.Length; id++)
        {
            var score = logits[id];
            if (n == Few && !(score > _scores[Few - 1])) continue;
            var at = n < Few ? n++ : Few - 1;
            for (; at > 0 && _scores[at - 1] < score; at--) (_scores[at], _ids[at]) = (_scores[at - 1], _ids[at - 1]);
            (_scores[at], _ids[at]) = (score, id);
        }

        for (var i = 0; i < n; i++) _few[i] = new LLamaTokenData((LLamaToken)_ids[i], _scores[i], 0);
        return n;
    }

    private Memory<LLamaTokenData> Everything(ReadOnlySpan<float> logits)
    {
        _all ??= new LLamaTokenData[logits.Length];
        for (var id = 0; id < logits.Length; id++) _all[id] = new LLamaTokenData((LLamaToken)id, logits[id], 0);
        return _all;
    }

    public void Apply(SafeLLamaContextHandle ctx, LLamaTokenDataArray data)
    {
        using (LLamaTokenDataArrayNative.Create(data, out var native)) _grammar?.Apply(ref native);
    }

    public void Reset() => _grammar?.Reset();

    public void Accept(LLamaToken token) => _grammar?.Accept(token);

    public void Dispose()
    {
        _grammar?.Dispose();
        _grammar = null;
    }
}
