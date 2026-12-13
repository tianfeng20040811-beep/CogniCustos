using CogniCustos.Core;

namespace CogniCustos.Sample;

internal static partial class SelfCheck
{
    /// <summary>
    /// Design 23, R17–R19 for the close reader (S10): a text result in the wrong language is asked once more with the stronger
    /// last line; still wrong, it carries T4 and the language to translate into. Maps and translations are not checked.
    /// </summary>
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
            var notTranslation = p4.Count == 1 && translation.TranslateTo is null;
            var ok = retried && marked && once && notTranslation;
            Console.WriteLine($"rd lang  : one more try {retried}, still wrong gets T4 and the button {marked}, right answer asked once {once}, " +
                              $"translation not checked {notTranslation}, ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine("rd lang  : FAILED " + ex.Message);
            return false;
        }
    }
}
