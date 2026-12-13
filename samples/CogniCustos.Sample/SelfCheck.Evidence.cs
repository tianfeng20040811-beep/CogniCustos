using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Sample;

internal static partial class SelfCheck
{
    private sealed class SlowModel(TimeSpan wait) : IModelProvider
    {
        public string Id => "builtin:check-slow";
        public ModelRole Role => ModelRole.Reasoning;
        public bool IsAvailable => true;

        public async Task<string> CompleteAsync(string system, string user, CancellationToken ct = default)
        {
            await Task.Delay(wait, ct).ConfigureAwait(false);
            return """{"evidence":[{"i":1,"quote":"Push adds an item to the top"}]}""";
        }

        public Task<float[]> EmbedAsync(string text, CancellationToken ct = default) => Task.FromResult(Array.Empty<float>());
    }

    /// <summary>Design 27, 7.1 items 1, 2, 3, 5 and 11: supporting sentences, checked by the program (made-up text).</summary>
    private static bool EvidenceChecks()
    {
        try
        {
            const string page = "Stacks\nA stack is a last-\nin, first-out (LIFO) data structure. Push adds an item to the top; pop removes the top item.\n" +
                                "An exam-\nple of a stack is the “undo” list… it keeps    the latest change on top. 课程 要求 每周 交 作业。";
            // 1: line-end hyphens, case, spaces, curly quotes, an ellipsis in pieces, spaces between Chinese characters
            var verify = ReaderEvidence.Verify("a stack is a last-in, first-out (LIFO) data structure.", page, "")
                         && ReaderEvidence.Verify("An example of a stack is the \"undo\" list", page, "")
                         && ReaderEvidence.Verify("PUSH adds an item   to the top", page, "")
                         && ReaderEvidence.Verify("A stack is a last-in … pop removes the top item", page, "")
                         && ReaderEvidence.Verify("课程要求每周交作业", page, "")
                         && ReaderEvidence.Verify("only in the boxed words here", page, "only in the boxed words here, nowhere else")
                         && !ReaderEvidence.Verify("Push adds an item to the bottom", page, "")
                         && !ReaderEvidence.Verify("Stack", page, "")
                         && !ReaderEvidence.Verify("pop removes the top item … A stack is a last-in", page, "")
                         // 12-10 ruling: only the quote's closing punctuation, quote marks and brackets are dropped
                         && ReaderEvidence.Verify("Push adds an item to the top.”）", page, "")
                         && ReaderEvidence.Verify("「课程要求每周交作业。」", page, "") == false
                         && ReaderEvidence.Verify("课程要求每周交作业。」", page, "")
                         && !ReaderEvidence.Verify("Push adds one item to the top.", page, "");
            var points = new List<EvidencePoint>
            {
                new(1, "a", EvidenceState.Found, "Push adds an item to the top"),
                new(2, "b", EvidenceState.Found, "push adds an item to the top"),
                new(3, "c", EvidenceState.Found, "Push adds an item to the top"),
            };
            var repeats = ReaderEvidence.MarkRepeats(points).Select(p => p.State).SequenceEqual(
                [EvidenceState.Found, EvidenceState.Found, EvidenceState.Repeated]);

            // 2: two top-level objects, a bare array, a code block, i out of range or twice, an outer brace never closed
            var parse = ReaderEvidence.Parse("""{"i":1,"quote":"x1"} {"i":2,"quote":"x2"}""", 3).Count == 2
                        && ReaderEvidence.Parse("""[{"i":1,"quote":"a"},{"i":3,"quote":"c"}]""", 3).Count == 2
                        && ReaderEvidence.Parse("```json\n{\"evidence\":[{\"i\":1,\"quote\":\"a {b}\"}]}\n```", 3)[1] == "a {b}"
                        && ReaderEvidence.Parse("""{"evidence":[{"i":0,"quote":"a"},{"i":9,"quote":"b"},{"i":2,"quote":"c"},{"i":2,"quote":"d"}]}""", 3) is { Count: 1 } one && one[2] == "c"
                        && ReaderEvidence.Parse("""{"evidence":[{"i":1,"quote":"a"},{"i":2,"quote":"b"},{"i":3,"quo""", 3).Count == 2
                        && ReaderEvidence.Parse("ü¥§ nothing here {{{", 3).Count == 0;

            // 3: a sentence not on the page is E8; a point that is itself on the page needs no model call
            var calls = 0;
            var lecture = new DocLecture(new ModelRouter());
            var invented = new ScriptModel((_, _) =>
            {
                calls++;
                return """{"evidence":[{"i":1,"quote":"Queues are first-in, first-out."}]}""";
            });
            var limit = TimeSpan.FromSeconds(15);
            var notFound = lecture.EvidenceAsync(2, ["Stacks take the newest item first."], page, "", invented, limit).GetAwaiter().GetResult();
            var e8 = notFound.Points[0].State == EvidenceState.NotFound && notFound.Found == 0 && notFound.Outcome == EvidenceOutcome.Checked && calls == 1;
            calls = 0;
            var self = lecture.EvidenceAsync(2, ["Push adds an item to the top; pop removes the top item."], page, "", invented, limit).GetAwaiter().GetResult();
            var noCall = self.Found == 1 && calls == 0 && self.Outcome == EvidenceOutcome.Checked;

            // 5: a slow model is stopped at the limit and nothing counts; a found point stays (E3 with E4)
            var slow = lecture.EvidenceAsync(2, ["The newest item comes off first."], page, "", new SlowModel(TimeSpan.FromSeconds(20)), TimeSpan.FromMilliseconds(300))
                .GetAwaiter().GetResult();
            var mixed = lecture.EvidenceAsync(2, ["Push adds an item to the top; pop removes the top item.", "The newest item comes off first."], page, "",
                new SlowModel(TimeSpan.FromSeconds(20)), TimeSpan.FromMilliseconds(300)).GetAwaiter().GetResult();
            var timeout = slow.TimedOut && slow.Outcome == EvidenceOutcome.NotChecked
                          && mixed.TimedOut && mixed.Outcome == EvidenceOutcome.Partial && mixed.NotLookedUp == 1;

            // 11: a 3000-character page boxed at its end: the boxed part is in what the model sees; no text: no call
            var longPage = new string('x', 2900) + " the boxed passage at the end of the page.";
            var sourceText = ReaderEvidence.SourceText("the boxed passage at the end of the page.", longPage);
            calls = 0;
            var empty = lecture.EvidenceAsync(2, ["A point about nothing at all."], "", "", invented, limit).GetAwaiter().GetResult();
            var source = sourceText.StartsWith("the boxed passage", StringComparison.Ordinal) && sourceText.Length <= 1500
                         && calls == 0 && empty.Outcome == EvidenceOutcome.NotChecked;
            // over 6 points: the rest are not asked and are counted apart
            var many = lecture.EvidenceAsync(2, Enumerable.Range(1, 8).Select(i => $"Point number {i} about stacks.").ToList(), page, "", invented, limit)
                .GetAwaiter().GetResult();
            var cap = many.Points.Count == 6 && many.Extra == 2;

            var ok = verify && repeats && parse && e8 && noCall && timeout && source && cap;
            Console.WriteLine($"evidence : verify {verify}, third same sentence not counted {repeats}, loose parse {parse}, invented quote E8 {e8}, " +
                              $"on-page point no call {noCall}, time limit {timeout}, boxed part kept {source}, six at most {cap}, ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine("evidence : FAILED " + ex.Message);
            return false;
        }
    }
}
