using CogniCustos.Core;

namespace CogniCustos.Selftest;

internal static partial class Program
{
    /// <summary>C30 (line C's sixty sentences, 12-24): the real 1.5B wrote the message to the group without 今晚.</summary>
    private static async Task WhenKeptChecksAsync()
    {
        static string Own(string name) => Path.Combine(AppContext.BaseDirectory, name + "-" + Guid.NewGuid().ToString("N")[..6]);
        static void Drop(string folder) { try { Directory.Delete(folder, recursive: true); } catch { /* windows releases the file later */ } }

        await Check("when kept (C30): a day or an hour of the request that the text leaves out is found in both languages, in other words it counts as said", () =>
        {
            (string Request, string Text, string Missing)[] cases =
            [
                ("给小组群写一条消息，提醒大家今晚把自己那部分发给我", "各位组员：\n\n请把你们的部分发给我，谢谢！", "今晚"),
                ("给小组群写一条消息，提醒大家今晚把自己那部分发给我", "大家好，请在今天晚上把各自的部分发给我。", ""),
                ("给小组群写一条消息，提醒大家今晚八点前把自己那部分发给我", "大家好，今晚请把各自的部分发给我。", "八点"),
                ("给小组群写一条消息，提醒大家今晚八点前把自己那部分发给我", "大家好，请在今晚 20:00 前把各自的部分发给我。", ""),
                ("我明天去不了，帮我写封邮件跟老师说", "老师您好，我因身体不适无法到课，望批准。", "明天"),
                ("我明天去不了，帮我写封邮件跟老师说", "老师您好，我明天因身体不适无法到课。", ""),
                ("明天帮我写一封信给房东", "房东您好，……", ""), ("帮我写一条短信告诉室友周五不用等我吃饭", "星期五不用等我吃饭啦。", ""), ("帮我写一条短信告诉室友周五不用等我吃饭", "不用等我吃饭啦。", "周五"),
                ("帮我写条通知，说 12月30日 停电", "本楼将停电，请大家提前准备。", "12月30日"), ("帮我写条通知，说 12月30日 停电", "12月30号停电，请提前准备。", ""), ("帮我写条通知，说下周三开会", "12月30日开会，请准时参加。", ""),
                ("Write a message to my group: send me your parts tonight", "Hi all, please send me your parts. Thanks!", "tonight"), ("Write a message to my group: send me your parts tonight", "Hi all, please send me your parts this evening.", ""),
                ("Help me word an email to Dr Quill saying my part will be a day late", "Dear Dr Quill, my part will be one day late.", ""), ("draft a text telling Miro I can't come on Friday at 3pm", "Hi Miro, I can't come on Friday.", "3pm"),
                ("draft a text telling Miro I can't come on Friday at 3pm", "Hi Miro, I can't make it on Friday at 15:00.", ""), ("给老师写封英文邮件说我明天去不了", "Dear Sir, I cannot come tomorrow.", ""), ("帮我写一条祝福的话给妈妈", "妈妈，生日快乐！", ""), ("write a poem about rain", "", ""),
            ];
            var wrong = cases.Where(c => string.Join("、", WhenKept.Missing(c.Request, c.Text)) != c.Missing).ToList();
            foreach (var (request, text, missing) in wrong) Console.WriteLine($"      {request} | {text.Replace("\n", " ")}: {string.Join("、", WhenKept.Missing(request, text))}, not {missing}");
            return Task.FromResult(wrong.Count == 0);
        });

        await Check("when kept (C30): a text for somebody without its day is asked for once more with the day named; what is still left out is said under it", async () =>
        {
            var folder = Own("when-kept");
            try
            {
                const string said = "给小组群写一条消息，提醒大家今晚把自己那部分发给我", without = "各位组员：请把你们的部分发给我，谢谢！", with = "各位组员：请今晚把你们的部分发给我，谢谢！";
                async Task<(ChatReply Reply, GuideModel Model)> Turn(string sentence, params string[] says)
                {
                    var runtime = CogniCustosRuntime.Create(Path.Combine(folder, Guid.NewGuid().ToString("N")[..6]));
                    var model = new GuideModel("""{"about_app": false}""", """{"act": "ask", "kind": "event", "which": [], "all": false, "date_text": "", "time_text": "", "title_text": "", "place_text": ""}""", where: "reply") { Says = says[^1], SaysFirst = new Queue<string>(says[..^1]), Who = "assistant" };
                    runtime.AddModel(model);
                    return (await runtime.ChatReplyAsync(sentence), model);
                }

                var wrong = new List<string>();
                void Want(string what, bool ok) { if (!ok) wrong.Add(what); }
                var (again, one) = await Turn(said, without, with);
                Want($"asked once more: {one.Users.Count} call(s), '{again.Answer}', notes {string.Join(" / ", again.Notes)}", again.Answer == with && one.Users.Count == 2
                    && one.Users[1].Contains("今晚", StringComparison.Ordinal) && one.Users[1].Contains("一定要写上", StringComparison.Ordinal) && !again.Notes.Any(n => n.Contains("没有写到")));
                var (still, two) = await Turn(said, without, without);
                Want($"still left out: {two.Users.Count} call(s), '{still.Answer}', notes {string.Join(" / ", still.Notes)}", still.Answer == without && two.Users.Count == 2
                    && still.Notes.Any(n => n.Contains("没有写到「今晚」", StringComparison.Ordinal)));
                var (good, three) = await Turn(said, with);
                Want($"said at once: {three.Users.Count} call(s), '{good.Answer}'", good.Answer == with && three.Users.Count == 1 && !good.Notes.Any(n => n.Contains("没有写到")));
                foreach (var w in wrong) Console.WriteLine("      " + w);
                return wrong.Count == 0;
            }
            finally { Drop(folder); }
        });
    }
}
