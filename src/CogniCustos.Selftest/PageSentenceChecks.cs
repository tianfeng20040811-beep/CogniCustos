using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

internal static partial class Program
{
    /// <summary>Real window, 12-24: "This A stack is a last-in, first-out (LIFO) data structure." as the first line and the first point of an explanation.</summary>
    private static async Task PageSentenceChecksAsync()
    {
        const string page = "Lecture 3: Stacks\nA stack is a last-in, first-out (LIFO) data structure.\nPush adds an element to the top, and pop removes the element\nfrom the top. A pop on an empty stack is an underflow.";
        const string zh = "第 3 讲 栈\n栈是一种后进先出的线性表。\n压栈把元素放到栈顶，出栈把栈顶的元素取出来。";
        (string Said, string Page, string Want)[] cases =
        [
            ("This A stack is a last-in, first-out (LIFO) data structure.\n\n- This A stack is a last-in, first-out (LIFO) data structure.\n- Pop takes the top one off.", page,
                "A stack is a last-in, first-out (LIFO) data structure.\n\n- A stack is a last-in, first-out (LIFO) data structure.\n- Pop takes the top one off."),
            ("1. The push adds an element to the top, and pop removes the element from the top.", page, "1. Push adds an element to the top, and pop removes the element from the top."),
            ("It matters. This A pop on an empty stack is an underflow. Check first.", page, "It matters. A pop on an empty stack is an underflow. Check first."),
            ("这栈是一种后进先出的线性表。", zh, "栈是一种后进先出的线性表。"), ("- 这是栈是一种后进先出的线性表。", zh, "- 栈是一种后进先出的线性表。"),
            // as the page has it, joined to what came before, a label, more than a word, less than the sentence
            ("A stack is a last-in, first-out (LIFO) data structure.", page, "A stack is a last-in, first-out (LIFO) data structure."), ("But a stack is a last-in, first-out (LIFO) data structure.", page, "But a stack is a last-in, first-out (LIFO) data structure."),
            ("Summary: A stack is a last-in, first-out (LIFO) data structure.", page, "Summary: A stack is a last-in, first-out (LIFO) data structure."), ("In short words a stack is a last-in, first-out (LIFO) data structure.", page, "In short words a stack is a last-in, first-out (LIFO) data structure."),
            ("This stack is a last-in, first-out (LIFO) structure.", page, "This stack is a last-in, first-out (LIFO) structure."), ("书上说栈是一种后进先出的线性表。", zh, "书上说栈是一种后进先出的线性表。"), ("", page, ""), ("This A stack is a list.", "", "This A stack is a list."),
        ];

        await Check("page sentence (real window 12-24): a sentence of the page with one word too many in front is put back as the page has it, in the explanation and in its points; everything else stays", async () =>
        {
            var wrong = cases.Where(c => PageSentence.Restore(c.Said, c.Page) != c.Want).ToList();
            foreach (var (said, _, _) in wrong) Console.WriteLine($"      {said.Replace("\n", " / ")} => {PageSentence.Restore(said, page).Replace("\n", " / ")}");
            var was = PromptLanguage.Code;
            DocActionResult explained, translated;
            try
            {
                PromptLanguage.Set("en");
                var router = new ModelRouter();
                router.Add(new SayingModel(cases[0].Said));
                var lecture = new DocLecture(router);
                Task<DocActionResult> Run(string action) => lecture.RunActionAsync(new DocActionRequest("a.pdf", 2, page, page, action, null, ReaderActionCatalog.FormText, new ReadingPrefs(ReadingPrefs.Auto, ReadingPrefs.Standard, true)));
                (explained, translated) = (await Run(ReaderActionCatalog.Explain), await Run(ReaderActionCatalog.Translate));
            }
            finally
            {
                PromptLanguage.Set(was);
            }

            if (explained.Text != cases[0].Want) Console.WriteLine("      explained: " + explained.Text.Replace("\n", " / "));
            return wrong.Count == 0 && explained.Text == cases[0].Want && translated.Text != cases[0].Want;
        });
    }
}
