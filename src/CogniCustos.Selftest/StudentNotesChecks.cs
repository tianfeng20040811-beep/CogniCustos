using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>Review of 12-23, findings 4 and 8: what the student wrote in the AI notes stays when the AI writes there.</summary>
internal static partial class Program
{
    private static async Task StudentNotesChecks()
    {
        await Check("student notes: the AI's new text of a section keeps the student's lines above it, once, in their paragraphs", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "notesmine-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var runtime = CogniCustosRuntime.Create(own);
                var store = (SandboxStore)runtime.Sandbox;
                var problems = new List<string>();
                async Task<string> Ai(string section, string content)
                {
                    var r = await runtime.Tools.Find("sandbox.write")!.InvokeAsync(new Dictionary<string, string> { ["section"] = section, ["content"] = content });
                    if (!r.Ok) problems.Add(r.Content);
                    return r.Content;
                }
                void Is(string what, string want, string section = "notes")
                {
                    var got = store.Latest(section)?.Text.Trim();
                    if (got != want) problems.Add($"{what}: {got?.Replace("\n", "⏎")}");
                }

                var first = await Ai("notes", "旧的一条");
                Is("nothing of the student's yet", "旧的一条");
                if (first.Contains("the student wrote", StringComparison.Ordinal)) problems.Add("said something was kept when nothing was");

                const string lab = "周五前交实验报告\n带 U 盘", early = "我只在早上复习";
                await store.EditSectionAsync("notes", lab + "\n\n" + early);
                var said = await Ai("notes", "下周一带学生证");
                Is("the AI writes", $"{lab}\n\n{early}\n\n下周一带学生证");
                if (!said.Contains("3 line(s) the student wrote", StringComparison.Ordinal)) problems.Add("the model is not told: " + said);
                if (store.Latest("notes") is not { Kind: "section", Status: "unverified" }) problems.Add("the entry is not the AI's, or not marked unchecked");
                await Ai("notes", "- 周三开会");
                Is("the AI writes again: its own old text goes", $"{lab}\n\n{early}\n\n- 周三开会");

                // the student changes one note in the mixed text: the others are still theirs, the AI's line is not
                await store.EditSectionAsync("notes", $"{lab}\n\n我只在晚上复习\n\n- 周三开会");
                if (!store.StudentLines("notes").SequenceEqual(["周五前交实验报告", "带 U 盘", "我只在晚上复习"])) problems.Add("whose lines: " + string.Join(";", store.StudentLines("notes")));
                // a copy of a line with a bullet is that line
                await Ai("notes", "• 我只在晚上复习\n周四交作业");
                Is("copied with a bullet", $"{lab}\n\n我只在晚上复习\n周四交作业");

                // taken out by the student: it does not come back; all of it out: the AI's text stands alone
                await store.EditSectionAsync("notes", "我只在晚上复习\n周四交作业");
                await Ai("notes", "周四交作业");
                Is("the student took two lines out", "我只在晚上复习\n\n周四交作业");
                await store.EditSectionAsync("notes", "");
                await Ai("notes", "新的");
                Is("the student emptied it", "新的");

                // an empty line kept inside a note (NoteText.AsOne) stays inside it
                await store.EditSectionAsync("notes", "一\n \n二\n\n三");
                await Ai("notes", "四");
                Is("an empty line in a note", "一\n \n二\n\n三\n\n四");
                await Ai("notes", "");
                Is("the AI clears it", "一\n \n二\n\n三");

                // typed on the AI notes page, where Enter gives "\r\n"
                await store.EditSectionAsync("notes", "甲\r\n乙\r\n\r\n丙");
                await Ai("notes", "丁");
                Is("two notes typed with Enter", "甲\n乙\n\n丙\n\n丁");

                // a date is no list number
                await store.EditSectionAsync("notes", "12.25 考试");
                await Ai("notes", "25 考试");
                Is("a date in front", "12.25 考试\n\n25 考试");

                // the other sections, also where the program itself writes (a proposed task replaces 最近的提议)
                foreach (var section in new[] { "brief", "output", "proposals" })
                {
                    await store.EditSectionAsync(section, "我写的 " + section);
                    if (section == "proposals") await runtime.Tools.Find("task.add")!.InvokeAsync(new Dictionary<string, string> { ["title"] = "写终稿", ["due"] = "2027-01-08" });
                    else await Ai(section, "AI 写的");
                    if (store.Latest(section)!.Text is not { } text || !text.StartsWith($"我写的 {section}\n\n", StringComparison.Ordinal)) problems.Add(section + ": " + store.Latest(section)!.Text);
                }

                foreach (var p in problems) Console.WriteLine("      " + p);
                return problems.Count == 0;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
            }
        });

        await Check("student notes: asked to change or remove a note, the answer says the student's own ones were not changed; not when something is only written down", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "notessaid-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var runtime = CogniCustosRuntime.Create(own);
                runtime.ClassifyByModel = false;
                var store = (SandboxStore)runtime.Sandbox;
                runtime.AddModel(new ScriptedChatProvider(
                    """{"action":"tool","tool":"sandbox.write","args":{"section":"notes","content":"下周一带学生证"}}""", """{"action":"answer","text":"记下了：下周一带学生证。"}""",
                    """{"action":"tool","tool":"sandbox.write","args":{"section":"notes","content":"交报告的那条不要了"}}""", """{"action":"answer","text":"好的，笔记里那条已经去掉了。"}""",
                    """{"action":"tool","tool":"sandbox.write","args":{"section":"output","content":"改过的开头"}}""", """{"action":"answer","text":"开头改好了。"}"""));
                await store.EditSectionAsync("notes", "周五前交实验报告");
                static bool Said(ChatReply r) => (r.Answer + string.Join("\n", r.Notes)).Contains("你自己写的笔记没有动", StringComparison.Ordinal);
                var down = await runtime.ChatReplyAsync("帮我记一下：下周一带学生证");
                var out_ = await runtime.ChatReplyAsync("把我笔记里交报告那条删掉");
                var text = store.Latest("notes")!.Text;
                // what they wrote in another part is not under Notes on the Today page: the answer names the page it is on
                await store.EditSectionAsync("output", "我自己写的开头");
                var draft = await runtime.ChatReplyAsync("把你写的草稿的开头改一下");
                var draftSaid = draft.Answer + string.Join("\n", draft.Notes);
                var ok = !Said(down) && Said(out_) && text.StartsWith("周五前交实验报告\n\n", StringComparison.Ordinal)
                         && !Said(draft) && draftSaid.Contains("还在「AI 笔记」页里", StringComparison.Ordinal);
                if (!ok) Console.WriteLine($"      the draft: {draftSaid}");
                if (!ok) Console.WriteLine($"      written down: {down.Answer} / {string.Join(" / ", down.Notes)}\n      taken out: {out_.Answer} / {string.Join(" / ", out_.Notes)}\n      {text.Replace("\n", "⏎")}");
                return ok;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
            }
        });

        await Check("student notes: lines an earlier version let an AI text replace come back with the next write", async () =>
        {
            var own = Path.Combine(AppContext.BaseDirectory, "notesback-" + Guid.NewGuid().ToString("N")[..6]);
            try
            {
                var runtime = CogniCustosRuntime.Create(own);
                var store = (SandboxStore)runtime.Sandbox;
                await store.EditSectionAsync("notes", "周五前交实验报告\n\n带 U 盘");
                // the way the version before this one stored it
                await store.AppendEntryAsync("notes", "section", "下周一带学生证");
                var lost = store.Latest("notes")!.Text == "下周一带学生证";
                await store.WriteSectionAsync("notes", "周三开会");
                var text = store.Latest("notes")!.Text;
                var ok = lost && text == "周五前交实验报告\n带 U 盘\n\n周三开会";
                if (!ok) Console.WriteLine($"      lost {lost}; {text}");
                return ok;
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                try { Directory.Delete(own, true); } catch { /* left for the next clean */ }
            }
        });
    }
}
