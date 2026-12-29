namespace CogniCustos.Core;

/// <summary>One piece of a recording to be recognised: where it starts (seconds from the beginning) and its samples.</summary>
public sealed record LectureSound(double Start, float[] Samples)
{
    public double End => Start + Samples.Length / (double)SpeechGate.SampleRate;
}

/// <summary>
/// Design 47, 3-7 (R3): cuts a recording at its pauses into pieces of at most 28 seconds; stretches without speech are left out,
/// so the model never hears silence (it makes words up from it). A piece ends at the first pause of half a second once it holds
/// 5 seconds, after 2 seconds without speech in any case, or at its longest pause once 28 seconds are full. Longer pieces would be
/// faster, but the model hears one language in a piece: on 12-24 whole English sentences between Chinese ones were lost in pieces
/// of 28 seconds (18 of 174 sentences).
/// </summary>
public sealed class LectureCutter
{
    public const int MaxFrames = 1400;  // 28 s
    private const int CutFrom = 500;    // 10 s: no cut before
    private const int EndFrames = 100;  // 2 s
    private const int SentenceFrames = 25; // 500 ms: a pause between sentences
    private const int EnoughFrames = 250;  // 5 s: a piece that may end there
    private const int KeepFrames = 10;  // 200 ms before and after speech
    private const int PauseFrames = 10; // 200 ms: the shortest pause worth cutting at
    private const int MinVoiced = 15;   // 300 ms: less is a click or a cough

    private readonly SpeechGate _gate = new();
    private readonly List<(float[] Samples, bool Voiced, double Level)> _piece = [];
    private readonly Queue<(float[] Samples, bool Voiced, double Level)> _before = new();
    private readonly double _from;
    private long _frame;
    private long _pieceStart;
    private int _quiet;

    /// <param name="from">Resuming: what comes before this second is only listened to for its noise level.</param>
    public LectureCutter(double from = 0) => _from = from;

    /// <summary>Seconds pushed so far.</summary>
    public double At => _frame * SpeechGate.FrameSamples / (double)SpeechGate.SampleRate;

    /// <summary>One frame of 20 ms; a finished piece comes back, else null.</summary>
    public LectureSound? Push(float[] frame)
    {
        var voiced = _gate.Push(frame);
        var at = _frame++;
        if (at * SpeechGate.FrameSamples / (double)SpeechGate.SampleRate < _from) return null;
        var one = (frame, voiced, _gate.LastLevel);
        if (_piece.Count == 0)
        {
            if (!voiced)
            {
                _before.Enqueue(one);
                while (_before.Count > KeepFrames) _before.Dequeue();
                return null;
            }

            _pieceStart = at - _before.Count;
            _piece.AddRange(_before);
            _before.Clear();
        }

        _piece.Add(one);
        _quiet = voiced ? 0 : _quiet + 1;
        if (_quiet >= EndFrames || (_quiet >= SentenceFrames && _piece.Count - _quiet >= EnoughFrames)) return Finish(_piece.Count, _piece.Count);
        return _piece.Count >= MaxFrames ? Finish(CutPoint(), null) : null;
    }

    /// <summary>The piece in progress when the recording ends.</summary>
    public LectureSound? Flush() => _piece.Count == 0 ? null : Finish(_piece.Count, _piece.Count);

    /// <summary>The middle of the longest pause after the tenth second; without one the quietest frame of the last 8 seconds.</summary>
    private int CutPoint()
    {
        int best = 0, length = 0, run = 0;
        for (var i = CutFrom; i < _piece.Count; i++)
        {
            run = _piece[i].Voiced ? 0 : run + 1;
            if (run >= PauseFrames && run >= length) (best, length) = (i - run / 2, run);
        }

        if (best > 0) return best;
        return Enumerable.Range(_piece.Count - 400, 399).MinBy(i => _piece[i].Level) + 1;
    }

    /// <summary>The first <paramref name="count"/> frames become the piece; what follows them starts the next one.</summary>
    private LectureSound? Finish(int count, int? drop)
    {
        var first = _piece.FindIndex(f => f.Voiced);
        var last = _piece.FindLastIndex(count - 1, f => f.Voiced);
        var start = _pieceStart;
        LectureSound? piece = null;
        if (first >= 0 && last >= first && _piece.Take(count).Count(f => f.Voiced) >= MinVoiced)
        {
            var from = Math.Max(0, first - KeepFrames);
            var to = Math.Min(count, last + 1 + KeepFrames);
            var samples = new float[(to - from) * SpeechGate.FrameSamples];
            for (var i = from; i < to; i++) _piece[i].Samples.CopyTo(samples, (i - from) * SpeechGate.FrameSamples);
            piece = new LectureSound((start + from) * SpeechGate.FrameSamples / (double)SpeechGate.SampleRate, samples);
        }

        _piece.RemoveRange(0, drop ?? count);
        _pieceStart = start + (drop ?? count);
        // the rest begins at its first voiced frame, as a new piece does
        var voiced = _piece.FindIndex(f => f.Voiced);
        if (voiced < 0) voiced = _piece.Count;
        var skip = Math.Max(0, voiced - KeepFrames);
        _piece.RemoveRange(0, skip);
        _pieceStart += skip;
        if (_piece.Count > 0 && voiced - skip >= _piece.Count) // nothing said in the rest: it only leads in
        {
            foreach (var f in _piece) _before.Enqueue(f);
            while (_before.Count > KeepFrames) _before.Dequeue();
            _piece.Clear();
        }

        _quiet = 0;
        for (var i = _piece.Count - 1; i >= 0 && !_piece[i].Voiced; i--) _quiet++;
        return piece;
    }
}
