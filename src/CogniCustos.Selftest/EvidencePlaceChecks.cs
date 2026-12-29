using CogniCustos.Core;
using CogniCustos.Documents;

namespace CogniCustos.Selftest;

internal static partial class Program
{
    /// <summary>Design 27, R26 (P10): the place of a source sentence on its page.</summary>
    private static async Task EvidencePlaceChecksAsync()
    {
        await Check("evidence place (27 R26): a sentence of the sample PDF is found on its page, one word changed it is not, an ellipsis gives both pieces", () =>
        {
            if (RepoRoot() is not { } root) return Task.FromResult(false);
            using var book = DocumentBook.OpenPdf(Path.Combine(root, "eval", "evidence", "ABC123_L3.pdf"));
            const string sentence = "A stack is a last-in, first-out (LIFO) data structure.";
            var words = book.Words(2);
            var place = ReaderEvidence.Locate(sentence, words);
            var wrong = ReaderEvidence.Locate(sentence.Replace("stack", "queue"), words);
            var pieces = ReaderEvidence.Locate("A stack is a last-in … data structure", words);
            var inside = place.All(p => p.X0 >= 0 && p.Y0 >= 0 && p.X1 <= 1 && p.Y1 <= 1 && p.X1 > p.X0 && p.Y1 > p.Y0);
            var read = ReaderEvidence.Normalize(string.Join(' ', place.Select(p => p.Text)));
            // the words under the marks, read back from the page itself
            var under = string.Join(' ', place.Select(p => book.TextIn(2, p.X0, p.Y0, p.X1, p.Y1)));
            Console.WriteLine($"      {place.Count} line(s): '{read}' | under them '{under.Replace("\n", " ")}'");
            return Task.FromResult(place.Count is 1 or 2 && inside && read.Contains("a stack is a lastin, firstout (lifo) data structure", StringComparison.Ordinal)
                                   && ReaderEvidence.Verify(sentence, under, null) && wrong.Count == 0
                                   && pieces.Count >= 2 && pieces[0].Text.StartsWith("A stack", StringComparison.Ordinal) && pieces[^1].Text.Contains("structure", StringComparison.Ordinal));
        });

        await Check("evidence place (27 R26): over a line break with a hyphen, Chinese words, a second column beside it, the first of two, and nothing to find", () =>
        {
            // made-up words on made-up lines; the order is the PDF's own, not the reading order
            static WordBox W(string text, double x, double y) => new(text, x, y, x + 0.01 * text.Length, y + 0.02);
            WordBox[] page =
            [
                W("Inheritance", 0.1, 0.20), W("lets", 0.25, 0.20), W("a", 0.31, 0.20), W("sub-", 0.33, 0.20),
                W("things.", 0.27, 0.23), W("class", 0.1, 0.23), W("reuse", 0.17, 0.23),
                W("期末考试", 0.1, 0.30), W("占百分之六十", 0.2, 0.30), W("，作业占四十。", 0.3, 0.30),
                W("The", 0.1, 0.40), W("same", 0.15, 0.40), W("line.", 0.2, 0.40), W("The", 0.1, 0.50), W("same", 0.15, 0.50), W("line.", 0.2, 0.50),
            ];
            var broken = ReaderEvidence.Locate("Inheritance lets a subclass reuse things.", page);
            var chinese = ReaderEvidence.Locate("期末考试占百分之六十", page);
            var twice = ReaderEvidence.Locate("the same line", page);
            var pieces = ReaderEvidence.Locate("Inheritance lets a … 作业占四十，The same", page);
            var ok = broken is [{ Y0: 0.20, X0: 0.1 }, { Y0: 0.23, X0: 0.1 }] && Math.Abs(broken[1].X1 - 0.34) < 0.001
                     && chinese is [{ X0: 0.1, Y0: 0.30 } c] && Math.Abs(c.X1 - 0.26) < 0.001
                     && twice is [{ Y0: 0.40 }] && pieces.Count == 0
                     && ReaderEvidence.Locate("Inheritance lets a subclass", []).Count == 0 && ReaderEvidence.Locate("", page).Count == 0;
            Console.WriteLine($"      hyphen {broken.Count} lines, chinese {chinese.Count}, twice at {(twice.Count > 0 ? twice[0].Y0 : -1)}, pieces {pieces.Count}");
            return Task.FromResult(ok);
        });
    }
}
