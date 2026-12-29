using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>F15 (real window on the final package, 12-24): more on one point of the answer just given.</summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>The point asked about: its words, the question and the answer it stands in, and the answer given last.</summary>
    private sealed record AskedPoint(string Text, string Question, string Answer, string Latest, bool Private, bool Unsent, bool Again = false, int Sentence = 0);

    /// <summary>Answers a model gave in the chat. A point of the user guide, the mail list or the calendar is not a model's to spin out.</summary>
    private readonly List<string> _talked = [];

    /// <summary>No numbered points in the answer: the student is told which sentence was taken for the one they mean.</summary>
    private static string SentenceLine(AskedPoint point) => PromptLanguage.L(
        $"上一条没有分点，我按第 {point.Sentence} 句来讲：「{point.Text}」", $"The last answer had no numbered points, so this is about sentence {point.Sentence}: \"{point.Text}\"",
        $"Jawapan tadi tidak mempunyai isi bernombor, jadi ini tentang ayat ke-{point.Sentence}: \"{point.Text}\"");

    private AskedPoint? PointOf(string message)
    {
        // an entry that was just put down waits for nothing; while a question of the program waits, "the second one" may be the answer to it, "the last part" is not
        if (PointAsked.In(message) is not { } number) return null;
        // 「第二个呢」 after a list of entries or tasks, with nothing said by a model since: the second of those (12-25)
        if (_manyListed is { } many && _turnNo - many.Turn <= 4 && (many.Turn > _talkedAt || FxAsksWhen.IsMatch(message)) && !Regex.IsMatch(message, @"[点段步]|\b(?:points?|parts?|steps?)\b", RegexOptions.IgnoreCase)) return null;
        if (CurrentFrame is { Waiting: not "none" } && !Regex.IsMatch(message, @"[点段]|\b(?:points?|parts?)\b", RegexOptions.IgnoreCase)) return null;
        lock (_turns)
        {
            var told = Told();
            for (var i = told.Count - 1; i >= 0 && i >= told.Count - 3; i--)
                if (PointAsked.Of(told[i].Answer, number) is { } text) return ByModel(told[i].Answer) ? Point(text, i) : null;
            // of two things asked about, "the second" is the second of them, not a sentence
            if (_study is { } thread && _turnNo - thread.Turn <= 2 && number is 1 or 2 && StudyTurn.Pair(thread.Question) is not null) return null;
            // a turn about the calendar in between does not change which answer is meant
            for (var i = told.Count - 1; i >= 0 && i >= told.Count - 3; i--)
                if (ByModel(told[i].Answer)) return PointAsked.Sentence(told[i].Answer, number) is var (sentence, at) ? Point(sentence, i) with { Sentence = at } : null;
            return null;

            bool ByModel(string answer) => _talked.Contains(answer) || (_turn.Value?.Slot ?? _slot).Id is { } id && Conversations.SaidByModel(id, answer);
            AskedPoint Point(string text, int i) => new(text, told[i].Question, told[i].Answer, told[^1].Answer, told[i].Private, told[i].Unsent);
        }
    }

    /// <summary>The turn a model answered last.</summary>
    private int _talkedAt = -1;

    private void NoteTalked(string answer)
    {
        lock (_turns)
        {
            _talkedAt = _turnNo;
            _talked.Add(answer.Trim());
            if (_talked.Count > TurnsKept) _talked.RemoveAt(0);
        }
    }

    private static bool OnlyRepeats(string answer, AskedPoint point) =>
        PointAsked.Repeats(answer, point.Answer) || PointAsked.Repeats(answer, point.Latest) || PointAsked.Repeats(answer, point.Text);

    /// <summary>What the model reads instead of the whole last answer, which a small one only copies.</summary>
    private static string PointBlock(AskedPoint point, string message) => PromptLanguage.L(
        $"学生刚才问过「{point.Question}」。你的回答里有这样一点：\n「{point.Text}」\n学生现在说：{message}\n"
        + (point.Again ? "你刚才只是把原话又说了一遍。写三句新的话：一句说原因，一句举一个带数字或者带名字的例子，一句说什么时候要注意。不要抄上面那一点。"
            : "只讲这一点，讲得比上面更细：它是什么意思，为什么会这样，再举一个具体的例子。不要重复上面那句，也不要讲别的几点。"),
        $"The student asked \"{point.Question}\". One point of your answer was:\n\"{point.Text}\"\nNow the student says: {message}\n"
        + (point.Again ? "You only said the same words again. Write three new sentences: one with the reason, one with an example that has numbers or names, one on when to be careful. Do not copy the point above."
            : "Speak about this point only, in more detail than above: what it means, why it is so, and one concrete example. Do not repeat the sentence above, and leave the other points out."));

    /// <summary>The model said the same twice: the program says so instead of showing it a third time.</summary>
    private static string NoMoreOnPoint(bool sources) => PromptLanguage.L(
        "这一点我讲不出更细的了，再说就是重复。换个小一点的问题试试，比如「为什么会这样」「举个例子」" + (sources ? "，或者打开出处看原文。" : "。"),
        sources ? "I can't say more about this point without repeating myself. Try a smaller question, such as why it is so, or open the source and read the original."
            : "I can't say more about this point without repeating myself. Try a smaller question, such as why it is so, or ask for an example.");
}
