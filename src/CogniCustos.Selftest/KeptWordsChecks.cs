using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>
/// 12-23, the review of the course version (复查_课程版_四个角度.md, items 2, 11 and 36): a button under an older answer, notes whose
/// readable copy cannot be written, and names of buttons inside a sentence.
/// </summary>
internal static partial class Program
{
    private static async Task KeptWordsChecks()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string folder)
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(folder, true); } catch { /* left for the next clean */ }
        }

        await Check("chat buttons (12-23, review 2): 忽略 or 确认 under an older answer never touches the newest item; it says where to decide", async () =>
        {
            var own = Own("old-button");
            var was = PromptLanguage.Code;
            PromptLanguage.Set("zh");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                rt.FrameClock = () => new DateTime(2026, 12, 10, 9, 0, 0);
                rt.AddModel(new FrameModel(
                    J("add", date: "周五", time: "下午三点", title: "小组会"),
                    J("add", date: "明天", time: "晚上8点", title: "交作业")));
                int Count() => rt.Gate.Pending().Count;
                var problems = new List<string>();
                var first = await rt.ChatReplyAsync("帮我设一个周五下午三点的小组会");
                var second = await rt.ChatReplyAsync("明天晚上8点提醒我交作业");
                if (Count() != 2) problems.Add($"{Count()} waiting: this tests nothing");
                foreach (var end in new[] { ":drop", ":ok" })
                {
                    var old = first.Actions!.First(a => a.Id.EndsWith(end, StringComparison.Ordinal));
                    var pressed = await rt.ChatChoiceAsync(old.Id, old.Label);
                    Console.WriteLine($"      {old.Label}: {pressed.Answer} | waiting {Count()}");
                    if (pressed.Answer != FrameMessages.OldButtons() || Count() != 2) problems.Add($"{end}: {pressed.Answer}, {Count()} waiting");
                }

                var mine = second.Actions!.First(a => a.Id.EndsWith(":drop", StringComparison.Ordinal));
                var dropped = await rt.ChatChoiceAsync(mine.Id, mine.Label);
                if (Count() != 1 || rt.Gate.Pending()[0].Id != first.Cards![0]) problems.Add("the newest answer's own button: " + dropped.Answer);
                rt.Gate.Reject(rt.Gate.Pending()[0].Id);
                var none = first.Actions!.First(a => a.Id.EndsWith(":drop", StringComparison.Ordinal));
                var empty = await rt.ChatChoiceAsync(none.Id, none.Label);
                if (empty.Answer != FrameMessages.NothingWaiting()) problems.Add("nothing waits: " + empty.Answer);
                foreach (var p in problems) Console.WriteLine("      " + p);
                return problems.Count == 0;
            }
            finally
            {
                PromptLanguage.Set(was);
                Drop(own);
            }
        });

        await Check("notes (12-23, review 11): SANDBOX.md and THOUGHTS.md that cannot be written fail nothing; the notes are kept and the next change writes the copy", async () =>
        {
            var own = Own("read-only-notes");
            try
            {
                var rt = CogniCustosRuntime.Create(own);
                await rt.Sandbox.WriteSectionAsync("notes", "one");
                await rt.Sandbox.AppendThoughtAsync("first thought");
                var files = Directory.GetFiles(own, "*.md", SearchOption.AllDirectories).Where(f => Path.GetFileName(f) is "SANDBOX.md" or "THOUGHTS.md").ToList();
                if (files.Count != 2) { Console.WriteLine($"      {files.Count} files: this tests nothing"); return false; }
                foreach (var f in files) File.SetAttributes(f, FileAttributes.ReadOnly);
                string? failure = null;
                try
                {
                    await rt.Sandbox.WriteSectionAsync("notes", "two");
                    await rt.Sandbox.AppendThoughtAsync("second thought");
                }
                catch (Exception ex)
                {
                    failure = ex.GetType().Name + ": " + ex.Message;
                }

                foreach (var f in files) File.SetAttributes(f, FileAttributes.Normal);
                var kept = ((SandboxStore)rt.Sandbox).Latest("notes")?.Text;
                await rt.Sandbox.WriteSectionAsync("notes", "three");
                var copy = await File.ReadAllTextAsync(files.First(f => f.EndsWith("SANDBOX.md", StringComparison.Ordinal)));
                Console.WriteLine($"      failure {failure ?? "none"}; kept '{kept}'; copy has the next change {copy.Contains("three")}");
                return failure is null && kept == "two" && copy.Contains("three");
            }
            finally
            {
                Drop(own);
            }
        });

        await Check("names in sentences (12-23, review 36): the sentence is in the question's language, the button in it is named as it stands on the screen", () =>
        {
            var saved = InterfaceNames.Lookup;
            var was = PromptLanguage.Code;
            InterfaceNames.Lookup = null;
            try
            {
                var problems = new List<string>();
                foreach (var (screen, answer) in new[] { ("en", "zh"), ("zh", "en"), ("zh", "zh"), ("en", "en") })
                {
                    PromptLanguage.Set(screen);
                    using var turn = PromptLanguage.AnswerIn(answer);
                    string Name(string zh, string en) => screen == "zh" ? zh : en;
                    foreach (var (sentence, name) in new[]
                    {
                        (FrameMessages.T19(), Name("确认", "Confirm")), (FrameMessages.T21(), Name("忽略这一条", "Ignore this one")),
                        (FrameMessages.DeleteWaiting("X"), Name("忽略这一条", "Ignore this one")), (FrameMessages.DeleteTask(["X"]), Name("删除", "Delete")),
                        (FrameMessages.DeleteTask(["X"]), Name("标为完成", "Mark as done")), (FrameMessages.T69(), Name("忽略", "Ignore")),
                        (ImageMessages.ManualAnswer(), Name("日历", "Calendar")), (ImageMessages.ManualAnswer(), Name("添加", "Add")),
                    })
                    {
                        var quoted = answer == "zh" ? $"「{name}」" : $"\"{name}\"";
                        if (!sentence.Contains(quoted, StringComparison.Ordinal)) problems.Add($"screen {screen}, question {answer}: {quoted} is not in {sentence}");
                        if ((answer == "en") == sentence.Contains('。')) problems.Add($"the sentence is not in {answer}: {sentence}");
                    }

                    if (answer == "zh" && !FrameMessages.NotWritten("X", "y").Contains($"「{Name("待确认", "To confirm")}」页", StringComparison.Ordinal)) problems.Add(FrameMessages.NotWritten("X", "y"));
                }

                foreach (var p in problems) Console.WriteLine("      " + p);
                return Task.FromResult(problems.Count == 0);
            }
            finally
            {
                PromptLanguage.Set(was);
                InterfaceNames.Lookup = saved;
            }
        });

        await Check("names in sentences: the names written in the program are the language files' words", () =>
        {
            var folder = AppContext.BaseDirectory;
            while (folder is not null && !File.Exists(Path.Combine(folder, "src", "CogniCustos.Ui", "Resources", "Lang.zh.axaml"))) folder = Path.GetDirectoryName(folder);
            if (folder is null) { Console.WriteLine("      no source tree here"); return Task.FromResult(true); }
            var saved = InterfaceNames.Lookup;
            var was = PromptLanguage.Code;
            try
            {
                var problems = new List<string>();
                foreach (var code in new[] { "zh", "en" })
                {
                    PromptLanguage.Set(code);
                    var text = File.ReadAllText(Path.Combine(folder, "src", "CogniCustos.Ui", "Resources", $"Lang.{code}.axaml"));
                    var asked = new List<string>();
                    string? Read(string key) { asked.Add(key); return System.Text.RegularExpressions.Regex.Match(text, $"x:Key=\"{System.Text.RegularExpressions.Regex.Escape(key)}\">([^<]*)<") is { Success: true } m ? m.Groups[1].Value : null; }
                    foreach (var name in typeof(InterfaceNames).GetProperties().Where(p => p.PropertyType == typeof(string)))
                    {
                        InterfaceNames.Lookup = null;
                        var own = (string?)name.GetValue(null);
                        asked.Clear();
                        InterfaceNames.Lookup = Read;
                        var shown = (string?)name.GetValue(null);
                        if (asked.Count > 0 && Read(asked[0]) is null) problems.Add($"{code}: no language key {asked[0]}");
                        InterfaceNames.Lookup = key => $"<{key}>"; // a button renamed in the language file is renamed in the sentences
                        if (asked.Count > 0 && (string?)name.GetValue(null) is var renamed && renamed != $"<{asked[0]}>") problems.Add($"{code}: {name.Name} stays '{renamed}' when the screen's word changes");
                        if (own != shown) problems.Add($"{code}: {name.Name} is '{own}' here and '{shown}' on the screen");
                    }
                }

                foreach (var p in problems) Console.WriteLine("      " + p);
                return Task.FromResult(problems.Count == 0);
            }
            finally
            {
                PromptLanguage.Set(was);
                InterfaceNames.Lookup = saved;
            }
        });
    }
}
