using CogniCustos.Core;

namespace CogniCustos.Sample;

internal static partial class SelfCheck
{
    /// <summary>
    /// Design 23, R17–R19 for the close reader (S10): a text result in the wrong language is asked once more with the stronger
    /// last line; still wrong, it carries T4 and the language to translate into. Maps and translations are not checked.
    /// </summary>
    /// <remarks>P08: the same for a typed question, with the question itself in the check and in the second try.</remarks>
    private static bool ReaderLanguageChecks()
    {
        try
        {
            const string region = "A stack is a last-in, first-out (LIFO) data structure. Push adds an item to the top; pop removes the top item.";
            const string english = "A stack keeps the newest item on top, so the last one pushed is the first one popped. This is why undo lists use stacks.";
            const string chinese = "栈把最新的元素放在最上面，所以最后压进去的元素最先弹出来。撤销列表就是用栈来实现的，这一点考试常考。";
            DocActionRequest Request(string action, string form = ReaderActionCatalog.FormText) =>
                new("ABC123_L3.pdf", 2, region, region, action, null, form, new ReadingPrefs(ReadingPrefs.Chinese, "standard", true));

            DocActionResult Run(Func<int, string> reply, string action, out List<string> prompts, string form = ReaderActionCatalog.FormText)
            {
                var router = new ModelRouter();
                var calls = 0;
                var seen = new List<string>();
                router.Add(new ScriptModel((_, user) =>
                {
                    seen.Add(user);
                    return reply(++calls);
                }));
                var result = new DocLecture(router).RunActionAsync(Request(action, form)).GetAwaiter().GetResult();
                prompts = seen;
                return result;
            }

            var fixedOnce = Run(n => n == 1 ? english : chinese, ReaderActionCatalog.Explain, out var p1);
            var retried = p1.Count == 2 && p1[1].EndsWith(AnswerLanguage.StrongLine("zh"), StringComparison.Ordinal)
                          && fixedOnce.Text == chinese && fixedOnce.TranslateTo is null;
            var stillWrong = Run(_ => english, ReaderActionCatalog.Explain, out var p2);
            var marked = p2.Count == 2 && stillWrong.TranslateTo == "zh" && stillWrong.Note.Length > 0;
            var right = Run(_ => chinese, ReaderActionCatalog.Explain, out var p3);
            var once = p3.Count == 1 && right.TranslateTo is null;
            var translation = Run(_ => english, ReaderActionCatalog.Translate, out var p4);
            // 12-24: a translation that came back in English is asked for once more, and the second one is not shown as a translation either
            var notTranslation = p4.Count == 2 && translation is { TranslateTo: null, Status: DocActionStatus.Failed, Text: "" };
            var typed = TypedLanguageChecks();
            var ok = retried && marked && once && notTranslation && typed;
            Console.WriteLine($"rd lang  : one more try {retried}, still wrong gets T4 and the button {marked}, right answer asked once {once}, " +
                              $"English for a translation not shown {notTranslation}, ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine("rd lang  : FAILED " + ex.Message);
            return false;
        }
    }

    private static bool TypedLanguageChecks()
    {
        const string page = "A stack is a last-in, first-out (LIFO) data structure. Push adds an item to the top; pop removes the top item.";
        const string english = "A stack keeps the newest item on top, so the last one pushed is the first one popped. This is why undo lists use stacks.";
        const string chinese = "栈把最新的元素放在最上面，所以最后压进去的元素最先弹出来。撤销列表就是用栈来实现的，这一点考试常考。";
        const string german = "Ein Stapel ist eine Datenstruktur, bei der das letzte Element zuerst entfernt wird. Das ist wichtig für die Prüfung und nicht schwer.";
        const string malay = "Tindanan ialah struktur data yang menyimpan item terbaharu di atas, jadi item terakhir yang masuk akan keluar dahulu.";

        (DocAnswer Answer, List<string> Prompts) Ask(string question, params string[] replies)
        {
            var router = new ModelRouter();
            var seen = new List<string>();
            router.Add(new ScriptModel((_, user) =>
            {
                seen.Add(user);
                return replies[Math.Min(seen.Count, replies.Length) - 1];
            }));
            return (new DocLecture(router).AskCheckedAsync(new DocQuestion("ABC123_L3.pdf", 2, page, string.Empty, question), null).GetAwaiter().GetResult(), seen);
        }

        bool Ends(string prompt, string line) => prompt.TrimEnd().EndsWith(line, StringComparison.Ordinal);
        var results = new List<(string Name, bool Ok)>();
        const string inChinese = "栈为什么常用来做撤销？";

        var (a, pa) = Ask(inChinese, english, chinese);
        results.Add(("a", pa.Count == 2 && Ends(pa[1], AnswerLanguage.StrongLine("zh", inChinese)) && !pa[1].Contains("（请用简体中文回答。）") && a is { Note: "", TranslateTo: null } && a.Text == chinese));
        var (b, pb) = Ask(inChinese, english);
        results.Add(("b", pb.Count == 2 && b.TranslateTo == "zh" && b.Note.Length > 0 && b.Text == english));
        var (c, pc) = Ask(inChinese, chinese);
        results.Add(("c", pc.Count == 1 && c is { Note: "", TranslateTo: null }));
        var (d, pd) = Ask("把这一页翻成英文", english);
        results.Add(("d", pd.Count == 1 && d is { Note: "", TranslateTo: null } && !pd[0].Contains("请用简体中文回答") && !pd[0].Contains("Answer in English")));
        var none = new DocLecture(new ModelRouter()).AskCheckedAsync(new DocQuestion("f.pdf", 2, page, english, inChinese), null).GetAwaiter().GetResult();
        results.Add(("e", none is { Note: "", TranslateTo: null } && none.Text.Contains(english)));
        const string inMalay = "Kenapa tindanan digunakan untuk undo dan apa gunanya?";
        var (f, pf) = Ask(inMalay, chinese, malay);
        results.Add(("f", pf.Count == 2 && Ends(pf[1], AnswerLanguage.StrongLine("en", inMalay)) && pf[1].Contains("in the language of the question above, not in Chinese") && f.TranslateTo is null && f.Text == malay));
        var (g, pg) = Ask("Why is a stack used for undo?", german);
        results.Add(("g", pg.Count == 2 && g.TranslateTo == "en" && g.Note.Length > 0));
        // R18: the second try comes back empty: the first answer is kept, and marked
        var (h, ph) = Ask(inChinese, english, string.Empty);
        results.Add(("h", ph.Count == 2 && h.Text == english && h.TranslateTo == "zh"));

        var wrong = results.Where(r => !r.Ok).Select(r => r.Name).ToList();
        Console.WriteLine($"rd typed : {results.Count - wrong.Count}/{results.Count}{(wrong.Count > 0 ? " wrong: " + string.Join(", ", wrong) : string.Empty)}, ok {wrong.Count == 0}");
        return wrong.Count == 0;
    }
}
