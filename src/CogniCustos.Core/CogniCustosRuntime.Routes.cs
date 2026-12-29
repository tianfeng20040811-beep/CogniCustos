using System.Text;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>"How do I use this?" answered from the guide (design 05, U6), and the record of unconfirmed lookups (L6).</summary>
public sealed partial class CogniCustosRuntime
{
    private const int GuideClip = 700;
    private const int GuideBudget = 1500;
    private const int GuideVerbatimClip = 1200;
    private const double SelfDocsThreshold = 0.6;

    /// <summary>
    /// U6's four endings: the guide found and a model words it; found but no model, so the guide text
    /// itself; not in the guide, then README and source; nothing at all, said by the program.
    /// </summary>
    private async Task<ChatReply> HowToReplyAsync(string userMessage, RouteDecision decision, Trace trace, CancellationToken ct)
    {
        var reply = await HowToAnswerAsync(userMessage, decision, trace, ct).ConfigureAwait(false);
        // design 42, C (R9-R10): an answer made from a guide topic names the buttons in the question's language; when the screen
        // is in the other language, one line under it says so. Not for "the guide has nothing", nor for the README and source.
        if (trace.Did is not ("guide" or "guide-verbatim" or "guide-page" or "guide-names")) return reply;
        return GuideAnswers.ScreenLanguageLine(PromptLanguage.AnswerMalay ? "ms" : AnswerLanguage.Of(userMessage), PromptLanguage.Malay ? "ms" : PromptLanguage.Code) is { } line
            ? reply with { Answer = reply.Answer.TrimEnd() + "\n\n" + line }
            : reply;
    }

    private async Task<ChatReply> HowToAnswerAsync(string userMessage, RouteDecision decision, Trace trace, CancellationToken ct)
    {
        var guide = decision.Guide.Where(h => h.Score >= CogniCustos.Core.SelfDocs.GuideThreshold).Take(2).ToList();
        var carried = Manual.TopicCount("zh") + Manual.TopicCount("en") > 0;

        ChatReply ByProgram(string answer, string did)
        {
            trace.Model = "program:guide";
            trace.Did = did;
            return ChatReply.Of(Shown(answer)) with { ByProgram = true };
        }

        // 12-29: a question in Malay is looked for in the English pages, and what is found is shown from the same page in Malay
        string Shown(string answer)
        {
            if (!PromptLanguage.AnswerMalay) return answer;
            for (var i = 0; i < trace.Guide.Count; i++) if (Manual.MalayPage(trace.Guide[i].Id) is { } its) trace.Guide[i] = trace.Guide[i] with { Title = its.Title };
            return Manual.InMalay(answer);
        }

        if (!carried)
            return ByProgram(PromptLanguage.A("这份程序没有带使用说明文件，所以这个问题我答不了。",
                "This copy of the program has no guide files, so I cannot answer this."), "guide-none");

        // "How do I add an event?", "can I undo it": the topic the question is still about says so itself (design 50, A2)
        if (StagedTruth.AsksToUndoLast(userMessage) && !(decision.Basis == "follow-guide" && StagedTruth.AsksIfUndone(userMessage))) return ByProgram(StagedTruth.PlainNo(userMessage), "guide-none");

        // 待定 1457: asked to put something back the way it was. No page says how, and no model words this. A model below 7 billion is not offered the
        // topic and opened 《换到另一台电脑》 for "把知识库恢复到上周的状态" (3B, 12-24): it has said the sentence is about this program, the words say the rest
        if (decision.Guide is [{ Id: GuidePick.NoPageId }] || StagedTruth.AsksToRestore(userMessage))
            return ByProgram(StagedTruth.AsksToRestore(userMessage) ? StagedTruth.PlainNo(userMessage) : GuidePick.NoPageLine(), "guide-none");

        // nor how to clear away all of the chat or the materials, or to give the assistant another name: 3B opened 《换到另一台电脑》 and "Add to the calendar by chatting" for these
        if (StagedTruth.AsksToClear(userMessage) || StagedTruth.AsksToRename(userMessage)) return ByProgram(StagedTruth.PlainNo(userMessage), "guide-none");

        var provider = Models.Resolve(ModelRole.Reasoning);
        var hasModel = provider is not StandbyModelProvider;

        if (guide.Count == 0)
        {
            var notes = Manual.SearchNotes(userMessage, 3).Where(h => h.Score >= SelfDocsThreshold).ToList();
            if (notes.Count > 0 && hasModel)
            {
                var block = string.Join("\n\n", notes.Select(n => $"[{n.Source}]\n{SensitiveContentChecker.ClipSafely(n.Snippet, GuideClip)}"));
                var answer = await AskGuideModelAsync(provider, userMessage, block, trace, ct).ConfigureAwait(false);
                if (answer is not null)
                {
                    trace.Did = "selfdocs";
                    trace.Retrieved.AddRange(notes.Select(n => n.Source));
                    var from = PromptLanguage.A("出自程序里的说明和代码：", "From the app's own notes and code: ")
                               + string.Join(PromptLanguage.A("；", "; "), notes.Select(n => n.Source));
                    return new ChatReply(answer, trace.GuideLanguageWrong ? [from, NotInLanguage(AnswerLanguage.Of(userMessage))] : [from]);
                }
            }

            var shown = userMessage.Trim();
            if (shown.Length > 60) shown = shown[..60] + "…";
            // C55 (built-in 1.5B, 12-24): 「考前想快速过一遍重点，有啥功能能用」 was sent away with nothing, though the page on quick cards shares its words with it
            if (Manual.NearestTopics(userMessage, 3) is { Count: > 0 } close && close[0].Score >= GuidePick.WorthAsking)
                return ByProgram(GuidePick.OnlyCloseLine(shown, close.Select(n => n.Topic.Title).ToList()), "guide-none");
            return ByProgram(PromptLanguage.A(
                $"使用说明里没有找到和「{shown}」有关的内容，所以我不编步骤。可以点左下角的「帮助」看全部篇目，或者换个说法再问。",
                $"The guide has nothing on \"{shown}\", so I will not make up steps. Click Help at the bottom left for all topics, or ask in other words.",
                $"Tiada apa-apa tentang \"{shown}\" dalam panduan, jadi saya tidak akan mereka-reka langkah. Klik Bantuan di kiri bawah untuk melihat semua topik, atau tanya dengan perkataan lain."),
                "guide-none");
        }

        // "how do i set up the ai", 「怎么把老师的邮件单独标出来」: the words themselves name the page (FirstDay.cs)
        if (FdPageOf(userMessage) is { } named0)
        {
            if (guide[0].Id != named0 && Manual.Topic(named0, guide[0].Language) is { } its0) guide = [new GuideHit(its0.Id, its0.Language, its0.Title, its0.Body, guide[0].Score, 0)];
        }
        else if (hasModel && await LastPageAsync(userMessage, guide[0], ct).ConfigureAwait(false) is { } same9) guide = [same9];
        foreach (var hit in guide) trace.Guide.Add(new GuideRef(hit.Id, hit.Title));
        trace.Retrieved.AddRange(guide.Select(h => PromptLanguage.L($"使用说明《{h.Title}》", $"Guide: {h.Title}", $"Panduan: {h.Title}")));

        // design 47, 3-8 R5: the sentence went on about the last answer and brought up no other topic; when the model reads nothing on it in that
        // topic, the program says so and does not print the same page again
        if (decision.SameTopic && await TopicSaysAsync(userMessage, guide[0], ct).ConfigureAwait(false) == "unsaid")
            return ByProgram(NotInTopic(guide[0].Title), "guide-none");

        // design 56, R5: the topics next to the one picked, after the answer's own text. One the text above already points to is left out,
        // and with none left there is no line (12-17 ruling, coordinator, after line C's window run: 《添加、修改、删除日程》 ends with
        // 「想让助手加，见《在对话里加日程》。」, and the line under it named 《在对话里加日程》 again). A model's answer points to a topic
        // by its name alone, with or without the marks. Nor is a topic named that the chips under the answer list (trace.Guide): Fable
        // 12-17 (待定 1110 起第 18 条) took away the note that named them above a model's answer, so the chips are where they are named
        string NearUnder(string above, string? written = null) => GuidePick.NearLine(decision.Near
            .Where(title => !GuidePick.PointsTo(above, title) && written?.Contains(title, StringComparison.Ordinal) != true
                            && !trace.Guide.Any(g => g.Title == title)).ToList());
        string WithNear(string text, string? written = null) =>
            NearUnder(text, written) is { Length: > 0 } line ? text.TrimEnd() + "\n\n" + line : text;

        // design 42, A (R1-R4): a small model on this computer does not reword the guide (12-14: the built-in 1.5B took seconds
        // and made up the buttons "Reminders" and "Add"); the topic as written is the answer, at once, and is not a failure. The
        // second topic stays as a chip only when it is R3's see-also topic: named by the see-also line, or by the first topic's own text
        // when that already points to it (Fable 12-17, the line is then left out).
        // design 56, R9: nor does any model when the question is answered by yes or no. The 3B wrote "a plan for the next month" where the
        // guide says seven days; the 7B opened with a flat "no" on a topic that was about something else. The topic as written, with one
        // line above it that the model chose from four
        var yesOrNo = AsksYesOrNo(userMessage);
        // 12-17: nor does the 3B: in 4 of 11 answers about the app it added steps the guide has not ("check your notification settings", "点击右上角的「提醒卡」"),
        // with no made-up button name for the check below to find
        if (hasModel && (OnDevice.IsUnder(provider, GuidePick.Trusted) || yesOrNo))
        {
            var seeAlso = GuideAnswers.SeeAlso(guide);
            trace.Guide.RemoveAll(g => g.Id != guide[0].Id && g.Id != seeAlso?.Id);
            _guideUnsaid = false;
            var canIt = yesOrNo ? await CanItAsync(userMessage, guide[0], ct).ConfigureAwait(false) : string.Empty;
            var shown9 = _guidePage is { } page9 && page9.Id == guide[0].Id && _turnNo - page9.Turn <= 2;
            _guidePage = (guide[0].Id, _turnNo);
            // the sentence of the page that answers it stands above the page, and alone when the page was shown just before (12-28)
            var small9 = OnDevice.IsUnder(provider, 3);
            var line = !shown9 && GuideLine.AsksHow.IsMatch(userMessage) ? null : await PageLineAsync(userMessage, guide[0], ct).ConfigureAwait(false);
            // "if i switch laptops can i bring it": the sentence only names another page ("To change computers, see \"Move to another computer\"."), and that page is what was asked for (12-28). "1. Download the local speech model first (see …)" says something itself and is no such sentence
            if (NwReader && line is ({ Length: > 0 and < 120 } points9, _) && System.Text.RegularExpressions.Regex.Match(points9, "^\\W*(?:(?:to|for)\\b[^.;]{3,60},\\s*)?see\\s+[\"“](?<t>[^\"”]+)[\"”]\\W*$|^\\W*(?:想[^，。；]{2,18}，|[^，。；]{2,8})?见《(?<t>[^》]+)》\\W*$", Loose) is { Success: true } other9
                && Manual.Topics(guide[0].Language).FirstOrDefault(t => t.Title.Equals(other9.Groups["t"].Value.Trim(), StringComparison.OrdinalIgnoreCase)) is { } there9 && there9.Id != guide[0].Id)
            {
                _guidePage = (there9.Id, _turnNo);
                return ByProgram(WithNear(GuideAnswers.Page([new GuideHit(there9.Id, there9.Language, there9.Title, there9.Body, guide[0].Score, 0)])), "guide-page");
            }

            // the same model said that the page does not tell it: only a sentence it is very sure of goes before that (「整个电脑都会变暗吗」, "does it go back when i restart")
            if (line is ({ Length: > 0 } its, var sure) && sure >= (small9 ? GuideLine.SureSmall : GuideLine.Sure) && !(_guideUnsaid && sure < 0.85))
                return ByProgram((canIt.Length == 0 ? "" : canIt + "\n\n") + (shown9 && sure >= (small9 ? GuideLine.AloneSmall : GuideLine.Alone) ? FrameMessages.T442(guide[0].Title, its)
                    : (GuideLine.Sentences(guide[0].Body) is [var top9, ..] && top9 == its ? string.Empty : its + "\n\n") + WithNear(GuideAnswers.Page(guide))), "guide-line");   // the page itself begins with it
            if (line is (null, >= GuideLine.SureOfNone) && !small9 && canIt.Length == 0) _guideUnsaid = true;
            if (_guideUnsaid && canIt.Length == 0)
            {
                if (shown9) return ByProgram(FrameMessages.T439(guide[0].Title), "guide-unsaid");
                canIt = FrameMessages.T440();
            }

            return ByProgram((canIt.Length == 0 ? "" : canIt + "\n\n") + WithNear(GuideAnswers.Page(guide)), "guide-page");
        }

        if (hasModel)
        {
            var parts = new List<string>();
            var size = 0;
            // in Malay the model reads the Malay pages: the names of the buttons are then those on the screen
            var pages = PromptLanguage.AnswerMalay ? guide.Select(h => Manual.MalayPage(h.Id) is { } own ? h with { Title = own.Title, Body = own.Body } : h).ToList() : guide;
            foreach (var hit in pages)
            {
                var body = SensitiveContentChecker.ClipSafely(hit.Body, GuideClip);
                if (parts.Count > 0 && size + body.Length > GuideBudget) break;
                parts.Add(PromptLanguage.A($"《{hit.Title}》", $"\"{hit.Title}\"") + "\n" + body);   // 12-11 ruling: the question's language
                size += body.Length;
            }

            var guideText = string.Join("\n\n", parts);
            // design 47, 3-8: "那删除呢" alone does not say what is asked; what it follows on from goes with it, when both are in one language
            var question = decision.AskedBefore is { } earlier && AnswerLanguage.Of(earlier) == AnswerLanguage.Of(userMessage)
                ? PromptLanguage.A($"（刚才问过：{earlier.Replace('\n', ' ')}）", $"(Asked just before: {earlier.Replace('\n', ' ')}) ", $"(Ditanya sebentar tadi: {earlier.Replace('\n', ' ')}) ") + userMessage.Trim() : userMessage;
            var answer = await AskGuideModelAsync(provider, question, guideText, trace, ct).ConfigureAwait(false);
            // design 42, B (R5-R8): every interface name in the answer has to be in the guide text the model was given or in the
            // question; one made up (12-16, 3B: "Reminders" section, "Add" / "New Reminder" button) and the whole answer is the
            // first topic as written, not asked again. An answer that names nothing is kept.
            if (answer is not null && GuideNames.Unsourced(answer, guideText, userMessage, pages.Select(h => h.Title)) is { Count: > 0 } madeUp)
            {
                trace.GuideLanguageWrong = false;
                Log?.Invoke("guide answer replaced, names not in the guide: " + string.Join(" | ", madeUp));   // R7: the model's words, not the student's
                trace.Guide.RemoveAll(g => g.Id != guide[0].Id);
                return ByProgram(WithNear(GuideNames.Mismatch(guide[0])), "guide-names");
            }

            if (answer is not null)
            {
                trace.Did = "guide";
                // Fable 12-17 (待定 1110 起第 18 条), on line C's window run (3B, 「怎么换到另一台电脑」): one topic was named three times, in
                // a note above the answer (「出自使用说明：《…》」, with R5's line after it), in the chips under the answer and in the stamp.
                // The note is gone: the chips list the topics the model was given. R5's line goes after the answer's own text, where the
                // program's answers have always had it
                var worded = Shown(WithNear(answer, answer));
                return new ChatReply(worded, trace.GuideLanguageWrong ? [NotInLanguage(AnswerLanguage.Of(userMessage))] : []);
            }
        }

        // no model, or the model gave nothing usable: the topic as written (ending ②)
        var first = guide[0];
        trace.Guide.RemoveAll(g => g.Id != first.Id);
        var lead = hasModel
            ? PromptLanguage.A($"模型这次没有答上来，下面是使用说明《{first.Title}》的原文：", $"The model could not answer this time; here is the guide topic \"{first.Title}\" as written:",
                $"Model tidak dapat menjawab kali ini; berikut ialah teks asal topik panduan \"{first.Title}\":")
            : PromptLanguage.A($"现在没有可用的模型，下面是使用说明《{first.Title}》的原文：", $"No model is available, so here is the guide topic \"{first.Title}\" as written:",
                $"Tiada model yang tersedia, jadi berikut ialah teks asal topik panduan \"{first.Title}\":");
        var text = first.Body.Length <= GuideVerbatimClip ? first.Body : first.Body[..GuideVerbatimClip] + "…";
        return ByProgram(WithNear(lead + "\n\n" + text), "guide-verbatim");
    }

    /// <summary>One model call, no tools; null when the reply is a tool call, empty, or the call failed.</summary>
    private async Task<string?> AskGuideModelAsync(IModelProvider provider, string question, string guideBlock, Trace trace, CancellationToken ct)
    {
        // design 23, R16: the answer's language follows the question, said on the last line; R17-R18 (12-10 ruling): the
        // how-to answer is checked too and asked again once with the stronger line; still wrong gives T4 (no translate
        // button: the guide answer keeps its topic tags as it is)
        if (AnswerLanguage.Named(question)) return await AskGuideOnceAsync(provider, question, guideBlock, null, trace, ct).ConfigureAwait(false);
        var expected = AnswerLanguage.Of(question);
        var first = await AskGuideOnceAsync(provider, question, guideBlock, AnswerLanguage.GuideLine(expected), trace, ct).ConfigureAwait(false);
        var context = question + "\n" + guideBlock;
        if (first is null || !AnswerLanguage.Wrong(first, expected, context, question)) return first;
        var again = await AskGuideOnceAsync(provider, question, guideBlock, AnswerLanguage.StrongLine(expected, question), trace, ct).ConfigureAwait(false);
        Log?.Invoke($"answer language: expected {expected}, asked again{(again is null ? " without a usable answer" : "")} (how-to)");
        var kept = again ?? first;
        trace.GuideLanguageWrong = AnswerLanguage.Wrong(kept, expected, context, question);
        return kept;
    }

    private async Task<string?> AskGuideOnceAsync(IModelProvider provider, string question, string guideBlock, string? lastLine, Trace trace, CancellationToken ct)
    {
        // design 21, X5: a how-to answer is about the app, so the student's own guidance is not sent with it
        var user = new StringBuilder();
        // the guide first and the question last: with the question first, qwen2.5:3b answered from one part of the
        // topic, or said the guide had nothing (12-06)
        // 12-11 ruling (coordinator; an exception to design 25 S5): everything the model reads on this path is in the question's
        // language, the instruction included. In the interface language, qwen2.5:7b answered 4 of 6 English questions in Chinese
        user.Append(PromptLanguage.A("--- 使用说明 ---", "--- The guide ---")).Append('\n').Append(guideBlock).Append("\n\n");
        user.Append(PromptLanguage.A("学生的问题：", "The student's question: ")).Append(question.Trim());
        // design 23, R16: the answer's language follows the question, said on the last line; a language the student named
        // keeps the usual rule (their language wins)
        user.Append("\n\n").Append(lastLine ?? PromptLanguage.Directive());
        var system = PromptCatalog.Segment(PromptKeys.HelpAnswer, PromptLanguage.A("instruction", "instruction-en"));

        try
        {
            var reply = await ModelCalls.CompleteAsync(provider, system, user.ToString(), ct,
                Models as ModelRouter).ConfigureAwait(false);
            trace.Model = reply.ServedBy.Id;
            trace.FellBack |= reply.FellBack;
            var raw = reply.Text ?? string.Empty;
            // a model used to the chat protocol may still answer {"action":"answer",…}: take the text, run nothing
            var call = AgentProtocol.Parse(raw, _ => false);
            if (call is not null)
            {
                if (call.Kind != AgentProtocol.Kind.Answer) return null;
                raw = call.Text;
            }

            var (text, _) = ToolSyntax.Remove(raw);
            text = DropLabels(DropLanguageTalk(PromptEcho.StripReworded(text.Trim(), system, question, guideBlock)));   // 12-24: our own lines, a few words changed
            return text.Length == 0 || text.StartsWith("(内置模型调用失败", StringComparison.Ordinal) ? null : text;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Log?.Invoke("how-to answer: the model call failed: " + ex.Message);
            return null;
        }
    }

    /// <summary>
    /// K9: the student's choice when they made one; otherwise on when a local reasoning model is registered
    /// (registered, not "answering right now", so an Ollama that is closed leads to a question, not to no check).
    /// </summary>
    public bool ModelCheckOn()
    {
        bool? chosen = null;
        if (SettingsPath.Length > 0)
        {
            try { chosen = SettingsStore.Load(SettingsPath).OutboundModelCheck; }
            catch (Exception) { /* an unreadable file: follow the machine */ }
        }

        return chosen ?? OnDevice.Reasoning(Models, availableOnly: false) is not null;
    }

    /// <summary>
    /// Design 05, K13: only a window sets this. The selftest and the command line never warm the model.
    /// </summary>
    public bool WarmUpAllowed { get; set; }

    /// <summary>When the last warm-up ran and whether it worked (for checks and the log).</summary>
    public (DateTimeOffset At, bool Ok)? LastWarmUp { get; private set; }

    private int _warming;

    /// <summary>
    /// Design 05, K13: with a cloud model configured, the check switch on and a window up, let the local model answer
    /// one fixed sentence in the background. Does nothing otherwise, and never runs twice at once.
    /// </summary>
    public async Task WarmUpScreeningAsync(CancellationToken ct = default)
    {
        if (!WarmUpAllowed || Cloud is null || Checker is not SensitiveContentChecker checker) return;
        if (Interlocked.Exchange(ref _warming, 1) == 1) return;
        try
        {
            var on = await Task.Run(ModelCheckOn, ct).ConfigureAwait(false);
            if (!on) return;
            var ok = await checker.WarmUpAsync(ct).ConfigureAwait(false);
            LastWarmUp = (DateTimeOffset.Now, ok);
            Log?.Invoke($"warm-up: {(ok ? "ok" : "not done")}");
        }
        catch (Exception) { /* a warm-up that fails changes nothing */ }
        finally { Interlocked.Exchange(ref _warming, 0); }
    }

    /// <summary>For the privacy page: on or off, chosen or followed, which model, and whether it answers now. Not on the UI thread.</summary>
    public (bool On, bool ChosenByStudent, string? ModelId, bool ModelAvailable) ModelCheckState()
    {
        bool? chosen = null;
        if (SettingsPath.Length > 0)
        {
            try { chosen = SettingsStore.Load(SettingsPath).OutboundModelCheck; }
            catch (Exception) { }
        }

        var registered = OnDevice.Reasoning(Models, availableOnly: false);
        var available = OnDevice.Reasoning(Models);
        return (chosen ?? registered is not null, chosen is not null, (available ?? registered)?.Id, available is not null);
    }

    /// <summary>Saves the student's choice, reading the file again first so nothing saved meanwhile is lost.</summary>
    public (bool Ok, string Message) SetModelCheck(bool on)
    {
        if (SettingsPath.Length == 0) return (false, PromptLanguage.L("没有设置文件。", "There is no settings file."));
        try
        {
            SettingsStore.Save(SettingsPath, SettingsStore.Load(SettingsPath) with { OutboundModelCheck = on });
            if (on) _ = WarmUpScreeningAsync(); // design 05, K13
            return (true, string.Empty);
        }
        catch (Exception ex)
        {
            return (false, PlainErrors.Say(ex));
        }
    }

    /// <summary>
    /// Design 56, R10: the 3B copies the headings of its own prompt to the top of the answer ("The guide", "学生的问题：…", "回答：").
    /// They are the program's words, so they come off; an answer that is nothing else stays as it is.
    /// </summary>
    public static string DropLabels(string text)
    {
        while (PromptLabel.Match(text) is { Success: true } label && text.Length > label.Length) text = text[label.Length..].TrimStart();
        return text;
    }

    private static readonly System.Text.RegularExpressions.Regex PromptLabel = new(
        @"\A\s*(?:[-#*\s]*(?:使用说明|the guide)[-*:：\s]*\r?\n|[#*\s]*(?:学生的问题|the student's question)[*\s]*[:：][^\n]*\n|[#*\s]*(?:回答|答|answer)[*\s]*[:：][*\s]*)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// A small model sometimes opens by repeating the answer-language rule ("The user's own language beats…",
    /// measured with qwen2.5:3b on 12-06). That line is about the prompt, not the app: it is dropped when steps follow.
    /// </summary>
    internal static string DropLanguageTalk(string text)
    {
        var lines = text.Split('\n').ToList();
        while (lines.Count > 1 && System.Text.RegularExpressions.Regex.IsMatch(lines[0],
                   @"(?i)\b(?:language|interface language)\b|回答语言|界面语言|用户的语言|学生的语言")
               && !System.Text.RegularExpressions.Regex.IsMatch(lines[0], @"^\s*\d+[.、]"))
        {
            lines.RemoveAt(0);
            while (lines.Count > 1 && lines[0].Trim().Length == 0) lines.RemoveAt(0);
        }

        return string.Join("\n", lines).Trim();
    }

    /// <summary>Raw items by number ("raw #12, #15"); other unconfirmed lookups by tool name only (L6).</summary>
    private static string RawIds(string tool, ToolResult result)
    {
        if (tool is "raw.list" or "raw.search")
        {
            var ids = System.Text.RegularExpressions.Regex.Matches(result.Content, @"#\s*([A-Za-z0-9\-]+)")
                .Select(m => "#" + m.Groups[1].Value).Distinct().Take(12).ToList();
            return ids.Count == 0 ? tool : $"{tool}: raw {string.Join(", ", ids)}";
        }

        return tool;
    }
}
