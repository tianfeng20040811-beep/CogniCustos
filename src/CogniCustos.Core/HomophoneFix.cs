using System.Text;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>Design 47, 3-6: one thing changed in what dictation heard.</summary>
public sealed record HeardChange(string From, string To);

/// <summary>What dictation heard after the known words were put right, and what was changed.</summary>
public sealed record HeardText(string Text, IReadOnlyList<HeardChange> Changes);

/// <summary>
/// Design 47, 3-6: dictation writes a word that sounds the same (狂选 for 框选). Only words of a short list are put right,
/// without a model: a piece as long as a listed word, every character with the same sound (tones aside), at least one of them
/// the same character, and the piece itself no listed word. Two words that fit change nothing. A course code said digit by
/// digit (A B C 一二三) is written as the code when it is a known one. English words are left alone.
/// </summary>
/// <remarks>
/// The list is short on purpose (trial of 12-24, docs/stage1): with every button of two characters 1239 pieces of 459,000
/// characters of correct text were changed (下一 → 下移); with the names of pages and functions, 3.
/// </remarks>
public sealed partial class HomophoneFix
{
    private static readonly Lazy<Dictionary<char, int>> Sounds = new(ReadSounds);

    private readonly HashSet<string> _words;
    private readonly Dictionary<string, string?> _bySound = new(StringComparer.Ordinal);
    private readonly HashSet<string> _codes;
    private readonly int[] _lengths;

    /// <param name="words">Words the student is likely to say; anything that is not Chinese characters only is ignored.</param>
    /// <param name="codes">Course codes of this student, as written (ABC123).</param>
    public HomophoneFix(IEnumerable<string> words, IEnumerable<string> codes)
    {
        _words = words.Where(w => w.Length >= 2 && w.All(SearchTerms.IsCjk)).ToHashSet(StringComparer.Ordinal);
        foreach (var w in _words)
            if (SoundOf(w) is { } sound) _bySound[sound] = _bySound.ContainsKey(sound) ? null : w; // two words, one sound: no telling which
        _codes = codes.Select(c => c.Replace(" ", string.Empty).ToUpperInvariant()).ToHashSet(StringComparer.Ordinal);
        _lengths = _words.Select(w => w.Length).Distinct().OrderDescending().ToArray();
    }

    public static HomophoneFix None { get; } = new([], []);

    /// <summary>The terms of three and more characters of the word list (课程大纲, 参考书): said often in questions about a course.</summary>
    public static IReadOnlyList<string> StudyTerms { get; } =
        StudyGlossary.Rows.Where(r => r.Topic).SelectMany(r => r.Chinese).Where(w => w.Length >= 3).Distinct(StringComparer.Ordinal).ToList();

    public HeardText Fix(string heard)
    {
        var changes = new List<HeardChange>();
        var text = FixCodes(FixWords(heard, changes), changes);
        return new HeardText(text, changes);
    }

    private string FixWords(string heard, List<HeardChange> changes)
    {
        if (_words.Count == 0) return heard;
        // a listed word that was heard right is not touched, not even one character of it
        var right = new bool[heard.Length];
        foreach (var w in _words)
            for (var at = heard.IndexOf(w, StringComparison.Ordinal); at >= 0; at = heard.IndexOf(w, at + 1, StringComparison.Ordinal))
                Array.Fill(right, true, at, w.Length);

        var result = new StringBuilder(heard.Length);
        for (var i = 0; i < heard.Length;)
        {
            var (piece, word) = At(heard, i, right);
            if (word is null) { result.Append(heard[i++]); continue; }
            changes.Add(new HeardChange(piece, word));
            result.Append(word);
            i += word.Length;
        }

        return result.ToString();
    }

    private (string Piece, string? Word) At(string heard, int start, bool[] right)
    {
        foreach (var length in _lengths)
        {
            if (start + length > heard.Length) continue;
            var piece = heard.Substring(start, length);
            if (SoundOf(piece) is { } sound && _bySound.TryGetValue(sound, out var word) && word is not null
                && word != piece && piece.Zip(word).Any(p => p.First == p.Second)
                && !Enumerable.Range(0, length).Any(k => right[start + k] && piece[k] != word[k]))
                return (piece, word);
        }

        return (string.Empty, null);
    }

    private string FixCodes(string text, List<HeardChange> changes) => _codes.Count == 0 ? text : SpokenCode().Replace(text, m =>
    {
        var code = string.Concat(m.Value.Where(c => !char.IsWhiteSpace(c) && c != '-').Select(c => Digit(c) ?? char.ToUpperInvariant(c)));
        // "ABC 123" and "abc123" are read as the code already
        if (!_codes.Contains(code) || CourseCodes.First(m.Value) == code) return m.Value;
        changes.Add(new HeardChange(m.Value, code));
        return code;
    });

    private static char? Digit(char c) => "零一二三四五六七八九".IndexOf(c) is >= 0 and var i ? (char)('0' + i) : c == '〇' ? '0' : c == '幺' ? '1' : null;

    /// <summary>The syllables of the piece, without tones; null when one character's sound is not known.</summary>
    private static string? SoundOf(string piece)
    {
        var sounds = new StringBuilder();
        foreach (var c in piece)
        {
            if (!Sounds.Value.TryGetValue(c, out var sound)) return null;
            sounds.Append(sound).Append(' ');
        }

        return sounds.ToString();
    }

    private static Dictionary<char, int> ReadSounds()
    {
        var sounds = new Dictionary<char, int>();
        using var stream = typeof(HomophoneFix).Assembly.GetManifestResourceStream("han-sounds.txt");
        if (stream is null) return sounds;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        for (var row = 0; reader.ReadLine() is { } line; row++)
            foreach (var c in line[(line.IndexOf(' ') + 1)..]) sounds[c] = row;
        return sounds;
    }

    // 2 to 5 letters and 3 or 4 digits, in one piece or said one by one
    [GeneratedRegex(@"(?<![A-Za-z0-9])[A-Za-z](?:[\s\-]?[A-Za-z]){1,4}(?:[\s\-]?[0-9零〇幺一二三四五六七八九]){3,4}(?![A-Za-z0-9零〇幺一二三四五六七八九])", RegexOptions.CultureInvariant)]
    private static partial Regex SpokenCode();
}
