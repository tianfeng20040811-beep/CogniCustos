using System.Diagnostics;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>Design 57: work the assistant does in the answer, told apart from what goes into the calendar or the tasks.</summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>What the model said about this turn's sentence, so the same question is not asked twice in one turn.</summary>
    private (string Message, bool? Reply) _where;

    /// <summary>R1 has found this sentence to be work for the answer (no question, no plan).</summary>
    private string? _workNow;

    private bool IsWorkNow(string message) => _workNow == message || _where == (message, true);

    private bool CanAskWhere => CanPickGuide;

    /// <summary>
    /// This turn's request and the text it brings along, once they are told apart. An empty request: the message is the pasted text and nothing
    /// of the student's own. Null: it brings no text, or nothing could be asked.
    /// </summary>
    private (string Message, (string Request, string Text)? Parts) _brought;

    private (string Request, string Text)? BroughtBy(string message) => _brought.Message == message ? _brought.Parts : null;

    /// <summary>
    /// A text pasted with no word of the student's: so the model on this computer said line by line, or, where nobody can be asked (the built-in 1.5B), so
    /// the first and the last line look: neither asks for anything nor points at what is under it (12-17).
    /// </summary>
    private bool OnlyPasted(string message) => BroughtBy(message) is { } brought ? brought.Request.Length == 0
        : !CanAskWhere && WorkNow.Lines(message) is { Count: > 1 } lines
          && new[] { lines[0], lines[^1] }.All(l => WorkNow.Greets(l) || WorkNow.ClosesNotice(l) || !IsChangeRequest(l) && !NamesAction(l) && !AsksByForm(l) && !WorkNow.AsksForIt(l) && !WorkNow.NamesRewrite(l) && !PointsAt.IsMatch(l));

    /// <summary>The student's own words of a message that brings a text along; the whole message when it brings none.</summary>
    private string OwnWords(string message) => BroughtBy(message) is { Request.Length: > 0 } brought ? brought.Request : message;

    /// <summary>
    /// R1: whether what the student wants comes in the answer now (true) or goes into their calendar or tasks (false). Null when no model on
    /// this computer can be asked, it takes too long or fails: the caller then goes by the form of the sentence, as before.
    /// </summary>
    private async Task<bool?> InTheReplyAsync(string message, CancellationToken ct)
    {
        if (!CanAskWhere) return null;
        if (_where.Message == message) return _where.Reply;
        var chinese = BroughtBy(message) is { Request.Length: > 0 } brought ? WorkNow.InChinese(brought.Request) : WorkNow.AskedInChinese(message);
        var said = WorkNow.InTheReply(await SmallAsync("where it goes", WorkNow.WhereSystem(chinese), WorkNow.WhereUser(message, chinese), WorkNow.WhereOutput, ct)
            .ConfigureAwait(false));
        _where = (message, said);
        return said;
    }

    /// <summary>
    /// R1, fourth version (12-17): a sentence with a day to come or an hour in it. "帮我写一段明天班会的开场白", "明天要考数据结构，给我出五道题" were
    /// entries on that day, and the program asked what time they are. One question alone takes plans for work (3 of 45 on the 3B), so two things
    /// have to agree: that it goes in the answer, and that the assistant does it; or one of the two and words that ask for it (<see
    /// cref="WorkNow.AsksForIt"/>). The second question is asked only when the first and the words disagree. Null: the model cannot be asked.
    /// </summary>
    private async Task<bool?> ForNowAsync(string message, CancellationToken ct)
    {
        if (!CanAskWhere) return null;
        var (asks, reply) = (WorkNow.AsksForIt(message), await InTheReplyAsync(message, ct).ConfigureAwait(false) == true);
        return asks == reply ? asks : await AssistantDoesAsync(message, ct).ConfigureAwait(false) == true;
    }

    /// <summary>
    /// R1, the other way round (12-17): the frame took a plan for a question ("后天考线性代数", "ask the speaker about funding on Wednesday", 3B). It
    /// is one when it has no form of a question, says a day to come and a name, and both small questions say so: into the plans, and the student
    /// does it. What is said with a sigh is read as chat, not as a question, and stays chat.
    /// </summary>
    private async Task<bool> PlanAfterAllAsync(string message, CancellationToken ct) =>
        CanAskWhere && await InTheReplyAsync(message, ct).ConfigureAwait(false) == false && await AssistantDoesAsync(message, ct).ConfigureAwait(false) == false;

    private async Task<bool?> AssistantDoesAsync(string message, CancellationToken ct)
    {
        var chinese = WorkNow.InChinese(message);
        return WorkNow.AssistantDoes(await SmallAsync("who does it", WorkNow.WhoSystem(chinese), WorkNow.WhoUser(message, chinese), WorkNow.WhoOutput, ct)
            .ConfigureAwait(false));
    }

    /// <summary>
    /// R3: the sentence brings a text along and the student wants that text back, translated, polished or shortened; or they ask something about
    /// a notice they pasted. Asked before the intent frame reads it, because the days and hours in that text are not the student's plans.
    /// </summary>
    private async Task<RouteDecision?> TextBackAsync(string message, CancellationToken ct)
    {
        // user test, 12-24: 「用中文总结一下这段：」 over a page of a lecture was asked what the thing is called. Seen from its form, whatever model it is and
        // however long the text; a longer one went on to the materials, which have nothing to do with it
        if ((message.Trim().Length > WorkNow.MaxText || WorkNow.TextFor(message) is null) && PastedAsk.Read(message, FrameClock().Date) is { } pasted)
        {
            _brought = (message, (pasted.Request, pasted.Text));
            if (!pasted.Rewords) _toTell = message;
            return Back(pasted.Rewords ? "text-back" : "frame-notice");
        }

        if (message.Trim().Length > WorkNow.MaxText) return null;
        // real window, 12-23: 「帮我写一条通知，说周五的讨论改到周六」 with a card waiting was read as a change of it; 「帮我发封邮件给老师说我明天请假」 became an entry
        // W24 (12-24): whatever model it is. The 7B read "帮我给组里写条通知，就说周五的讨论改到周六" as an entry, tried to add it four times and then wrote the notice
        if ((_letter is { } own && own.Message == message ? own.Parts : WorkNow.TextFor(message)) is { } letter)
        {
            _brought = (message, letter);
            return Back("text-back");
        }

        if (!WorkNow.BringsText(message)) return null;
        // R2: where the model cannot be asked, only a request that names the other form in as many words
        if (!CanAskWhere)
        {
            if (WorkNow.PartsByWords(message) is { } named && !IsChangeRequest(named.Request))
            {
                _brought = (message, named);
                return Back("text-back");
            }

            // design 59, R12: a reader's question about a notice is seen from its form alone
            if (ReaderAsked(WorkNow.Lines(message)) is not { } about || WorkNow.PutsItDown(about.Request)) return null;
            _brought = (message, about);
            return Back("frame-notice");
        }

        // a translation asked for in as many words, with the text beside it, needs nobody's opinion: the 7B, just started, gave none in 20 seconds, and
        // 「翻译成英文：老师，我明天要去医院…」 was asked what time it is (acceptance of design 57, 12-23)
        if (WorkNow.PartsByWords(message) is { } sure && TextWork.OnlyTranslates(sure.Request) && TextWork.TranslateInto(sure.Request, sure.Text) is not null)
        {
            _brought = (message, sure);
            return Back("text-back");
        }

        if (await TellApartAsync(message, ct).ConfigureAwait(false) is not { } brought) return null;
        _brought = (message, brought);
        // a notice and nothing else is pasted to be put down: nobody asked for an answer (the 3B and the 7B said "in the answer" of "Dear all, The
        // quiz will be held on 22 December …", and no card came, 12-17)
        if (brought.Request.Length == 0)
        {
            _where = (message, false);
            return null;
        }

        // what is asked about the text is answered, whatever the text is about: "这个要带什么吗" under a class moved to another hour, "what do I need to
        // bring" above one, went the way of a change (12-17, the 3B and the 7B)
        var asks = AsksByForm(brought.Request) ? !WorkNow.PutsItDown(brought.Request) : WorkNow.AsksAbout(brought.Request) && !WorkNow.SaysPlan(brought.Request);
        if (!asks && await InTheReplyAsync(message, ct).ConfigureAwait(false) != true) return null;
        var chinese = WorkNow.InChinese(brought.Request);
        var rewords = !WorkNow.AsksAbout(brought.Request) && (!AsksByForm(brought.Request) || WorkNow.MayReword(brought.Request));
        var basis = rewords && WorkNow.IsRewrite(await SmallAsync("the job", WorkNow.JobSystem(chinese), WorkNow.JobUser(message, chinese), WorkNow.JobOutput, ct)
            .ConfigureAwait(false)) ? "text-back"
            // 22a P11 (C06): a question about a notice is answered from the notice, whatever words it is asked in, and nothing is looked up
            : WorkNow.Lines(message).Count > 1 && ImageEvents.DatesIn(brought.Text, FrameClock().Date).Count > 0 ? "frame-notice" : null;
        return basis is null ? null : Back(basis);

        RouteDecision Back(string why)
        {
            if (CurrentFrame is { } idle) idle.Idle++;
            return new RouteDecision(RequestRoute.Chat, why, false, true, false) { ClassifierModel = OnDevice.Reasoning(Models)?.Id };
        }
    }

    /// <summary>The text made for the student in the last turn (R12); any other turn ends it.</summary>
    private string? _wrote;

    /// <summary>
    /// R12 (12-17): right after a text was made for the student, "再短一点", "把最后一句删掉" and "make it warmer" are about that text. Alone they name nothing: the
    /// 3B and the 7B took them for questions about the program and answered with the guide's page on the window. The text goes the way of R4 then, with
    /// the sentence as the request. Not asked about: a question, a day or a kind of event the text does not have (unless the words move a day or name a
    /// part of a text), and what is close to one guide topic alone ("字太小了"). A cloud model sees the earlier turns by its own rules and is left out.
    /// </summary>
    private async Task<RouteDecision?> ChangesTextAsync(string message, string? wrote, CancellationToken ct)
    {
        if (wrote is null || CsRemindOnly.IsMatch(message) || !ShortHere(message) || WorkNow.BringsText(message) || RequestClassifier.IsSmallTalk(message) || ClosesOnly(message, wrote) is not null) return null;
        var said = WorkNow.Plainly(message);
        // 12-23: the built-in 1.5B went on to a chat with 「再短一点，我要发群里」 and gave back a text from turns ago
        if (!CanAskWhere) return WorkNow.RewordsByForm(said) is { } asked ? TextAgain(message, wrote, asked) : TextWork.Changed(message, wrote, FrameClock().Date) is { More: null } || RkAddsToText.IsMatch(said) ? TextAgain(message, wrote) : null;
        if (said.Length == 0 || AsksByForm(said) || KindWord.Match(said) is { Success: true } kind && !wrote.Contains(kind.Value, StringComparison.OrdinalIgnoreCase)
            // 「加上截止时间，后天晚上」: a day in it, and still about the text (design 64, F0)
            || SaysWhen(message) && !NewTime.IsMatch(said) && !PartOfText.IsMatch(said))
            // "also lunch with Mei tomorrow 1pm": a name of its own, a day and an hour are a plan, whatever the model says (design 64, D5)
            return said.Length > 0 && !AsksByForm(said) && !(!PartOfText.IsMatch(said) && !RkAddsToText.IsMatch(said) && SaysDay(message) && (HourSaid.IsMatch(message) || System.Text.RegularExpressions.Regex.IsMatch(message, @"\bnoon\b|\bmidnight\b|中午|正午", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) && OwnTitle(message, !message.Any(SearchTerms.IsCjk)).Length > 1)
                && await LeanReadAsync(message, wrote, ct).ConfigureAwait(false) is { Kind: "edit_text" } ? TextAgain(message, wrote) : null;
        // 「看牙医也挪到下周」 after a message for the group: a thing of the calendar that this text does not speak of is moved, and no text is changed (7B, 12-26)
        if (ChangesSomething(message) && !PartOfText.IsMatch(said) && SaidWhole(message, await NamesThereAsync(ct).ConfigureAwait(false)) is { Count: > 0 } things && !things.Any(t => wrote.Contains(BareName(t), StringComparison.OrdinalIgnoreCase))) return null;
        var near = Manual.NearestTopics(message, 2);
        // 12-24: not where a new day or hour is given: 「把请假时间改成周四下午」 came near the page on reminders once that page said more about times
        if (!(SaysWhen(message) && NewTime.IsMatch(said)) && near.Count > 0 && near[0].Score >= GuidePick.NearEnough && (near.Count == 1 || near[0].Score - near[1].Score >= GuidePick.FarAhead)) return null;
        var chinese = WorkNow.InChinese(message);
        if (!WorkNow.ChangesText(await SmallAsync("what comes after the text", WorkNow.NextSystem(chinese), WorkNow.NextUser(message.Trim(), chinese), WorkNow.NextOutput, ct).ConfigureAwait(false))) return null;
        return TextAgain(message, wrote);
    }

    /// <summary>R12: words of the text just made are to be replaced, with or without quotation marks round them; nothing has to be asked.</summary>
    private RouteDecision? SwapsWords(string message, string? wrote)
    {
        if (TextWork.Quoted(message) is var (asked, quoted) && ShortHere(asked) && TextWork.ByHand(asked, quoted, FrameClock().Date) is not null) return TextAgain(message, quoted, asked);
        return wrote is not null && ShortHere(message) && (TextWork.ByHand(message, wrote, FrameClock().Date) is not null
                                                           || CanAskWhere && WorkNow.ReplacedIn(message, wrote) is { } old && !KindWord.IsMatch(old)) ? TextAgain(message, wrote) : null;
    }

    /// <summary>A few words, and a model on this computer that can be asked.</summary>
    private bool ChangesHere(string message) => CanAskWhere && ShortHere(message);

    /// <summary>A few words, not for a cloud model, which reads the conversation itself.</summary>
    private bool ShortHere(string message) =>
        WorkNow.FewWords(message) && !CloudChosen;

    /// <summary>The student has turned a cloud account on, and it answers what a model answers.</summary>
    private bool CloudChosen => Models.Resolve(ModelRole.Reasoning) is ICloudModelProvider or FallbackModelProvider { CloudFirst: true };

    /// <summary>The text written for the student in the turn before this one.</summary>
    private string? _textBefore;

    /// <summary>The message of the turn before and its answer, null when the program gave it.</summary>
    private (string Said, string? Answer) _last;

    /// <summary>F21: a model answered the turn before this one.</summary>
    private bool _afterModel;

    /// <summary>
    /// R12: "翻译成中文" alone, right after something. The text is the one just made, the one the student pasted, or the answer before it, the first of these
    /// that is not in that language. On 12-17 both sizes of model opened the guide page about asking in Chinese for it.
    /// </summary>
    private RouteDecision? TranslatesLast(string message, string? wrote, (string Said, string? Answer) last)
    {
        if (!ShortHere(message) || !TextWork.OnlyTranslates(message)) return null;
        foreach (var text in new[] { wrote, last.Said is { } said && TextWork.IsAText(said) && !AsksByForm(said) ? said : null, last.Answer })
            if (text is { Length: > 0 and <= WorkNow.MaxText } && TextWork.TranslateInto(message, text) is not null) return TextAgain(message, text);
        return null;
    }

    private RouteDecision TextAgain(string message, string wrote, string? asked = null)
    {
        _brought = (message, ((asked ?? message).Trim(), wrote));
        return new RouteDecision(RequestRoute.Chat, "text-back", false, true, false) { ClassifierModel = OnDevice.Reasoning(Models)?.Id };
    }

    /// <summary>
    /// R3: the request and the text. On one line they stand around a colon or quotation marks. In several lines the student's own words are the
    /// first line or the last ("翻译成中文" above a mail, "这个是哪天考" under a notice), or there are none; the form does not say which, so the
    /// model on this computer is shown one line at a time and says whether it is said to the assistant or belongs to the text. Two things it got
    /// wrong are seen from the lines: how a letter begins and how a notice ends (12-17, 8 of 28 notices on the 3B, 6 on the 7B).
    /// </summary>
    private async Task<(string Request, string Text)?> TellApartAsync(string message, CancellationToken ct)
    {
        var lines = WorkNow.Lines(message);
        if (lines.Count < 2) return WorkNow.Parts(message);
        async Task<bool?> Said(string line)
        {
            var chinese = WorkNow.InChinese(line);
            return WorkNow.SaidToAssistant(await SmallAsync("whose line", WorkNow.LineSystem(chinese), WorkNow.LineUser(line, chinese), WorkNow.LineOutput, ct)
                .ConfigureAwait(false));
        }

        var above = string.Join("\n", lines.Take(lines.Count - 1));
        var under = (Request: lines[^1], Text: above);
        var nothing = (Request: string.Empty, Text: message.Trim());
        // under a text with a day to come, a line that closes a notice, only says where, or has a day and an hour of its own, is the notice's
        var today = FrameClock().Date;
        var closes = ImageEvents.DatesIn(above, today).Any(d => d.Date >= today)
                     && (WorkNow.ClosesNotice(lines[^1]) || WorkNow.DrawsIn(lines[^1]) || ImageEvents.OnlySaysWhere(lines[^1]) || ImageEvents.DatesIn(lines[^1], today).Count > 0 && ImageEvents.TimeOf(lines[^1]) is not null);
        // "Kelas ganti CMT221" over a day, an hour and a hall: what is under it has no other name, so it is the notice's heading, whoever the model says
        // wrote it (7B, 12-17)
        var under0 = string.Join("\n", lines.Skip(1));
        if (ReaderAsked(lines) is { } asked) return asked;
        var heads = !IsChangeRequest(lines[0]) && !NamesAction(lines[0]) && !AsksByForm(lines[0]) && !WorkNow.AsksForIt(lines[0]) && !PointsAt.IsMatch(lines[0]) && !WorkNow.Greets(lines[0])
                    && ImageEvents.Find(under0, today, "text").First is { } item && (ImageEvents.OnlySaysWhere(item.Title) || SaysWhoSent(lines[0]))
                    || WorkNow.DrawsIn(lines[0]) && ImageEvents.DatesIn(under0, today).Count > 0;
        // a heading over the one line it stands for: nothing here is the student's ("Library notice" over "The 24-hour study area will be closed on …")
        if (heads && lines.Count == 2) return nothing;
        if (!heads && await Said(lines[0]).ConfigureAwait(false) != false)
        {
            // "老师好，请问作业可以晚一天交吗？" is the student's draft when the line under it says what to do with it
            var greets = WorkNow.Greets(lines[0]);
            if ((greets || WorkNow.NamesRewrite(lines[^1]) && !WorkNow.NamesRewrite(lines[0])) && !closes && await Said(lines[^1]).ConfigureAwait(false) == true) return under;
            return WorkNow.OnlyGreets(lines[0]) ? nothing : WorkNow.Parts(message);
        }

        if (closes) return nothing;
        return await Said(lines[^1]).ConfigureAwait(false) switch
        {
            true => under,
            false => nothing,
            null => WorkNow.Parts(message),
        };
    }

    /// <summary>Design 59, R2: a first line that says who sent it ("宿舍通知", "后勤处公告", "Library notice") or only that it is a notice ("Notice:", "【通知】").</summary>
    private static bool SaysWhoSent(string line) => OnlyNotice.IsMatch(line) || ImageEvents.IsSender(NoticeTitle(line.Trim().TrimEnd(':', '：')));

    private static readonly System.Text.RegularExpressions.Regex OnlyNotice = new(
        @"^\s*[【\[（(]?\s*(?:重要)?(?:通知|公告|提醒|温馨提[示醒]|notice|announcement|reminder|notis|makluman|peringatan|pengumuman)\s*[】\]）)]?\s*[:：]?\s*$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Design 59, R12: a reader's short question under or above a notice is the student's, whoever the model says wrote it.</summary>
    private (string Request, string Text)? ReaderAsked(IReadOnlyList<string> lines)
    {
        if (lines.Count < 2) return null;
        var (above, below) = (string.Join("\n", lines.Take(lines.Count - 1)), string.Join("\n", lines.Skip(1)));
        bool Dated(string text) => ImageEvents.DatesIn(text, FrameClock().Date).Count > 0;
        if (WorkNow.ReaderAsks(lines[^1]) && !WorkNow.ClosesNotice(lines[^1]) && Dated(above)) return (lines[^1].Trim(), above);
        return WorkNow.ReaderAsks(lines[0]) && Dated(below) ? (lines[0].Trim(), below) : null;
    }

    /// <summary>The small questions of this turn and their answers.</summary>
    private readonly Dictionary<(string What, string User), string> _smallNow = [];

    /// <summary>One small question to the model on this computer, held to a form; null when it cannot be asked, is late or fails.</summary>
    private async Task<string?> SmallAsync(string what, string system, string user, ConstrainedOutput form, CancellationToken ct, TimeSpan? within = null, bool meaning = false, bool counts = true)
    {
        if (!(meaning ? CanAskMeaning : CanAskSmall) || OnDevice.Reasoning(Models) is not IConstrainedModelProvider model) return null;
        // the rules read a first sentence before a model does, and may have asked this very question already (12-26: 「通知：…」 asked where it goes twice, 5 s each)
        if (_smallNow.TryGetValue((what, user), out var before)) return before;
        var clock = Stopwatch.StartNew();
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(within ?? SmallLimit);
            var raw = await model.CompleteConstrainedAsync(system, user, form, limit.Token).ConfigureAwait(false);
            _smallAnswered = DateTime.UtcNow;
            if (meaning) _meantLate = 0;
            else _guideLate = 0;
            Log?.Invoke($"{what}: {raw.Trim()} in {clock.ElapsedMilliseconds} ms by {model.Id}");
            _smallNow[(what, user)] = raw;
            return raw;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            if (ex is OperationCanceledException && meaning) (_meantLate, _meantLateAt) = (_meantLate + 1, DateTime.UtcNow);
            else if (ex is OperationCanceledException && counts) _guideLate++;
            Log?.Invoke($"{what}: {(ex is OperationCanceledException ? "timeout" : ex.GetType().Name)} in {clock.ElapsedMilliseconds} ms by {model.Id}");
            return null;
        }
    }

    /// <summary>
    /// C30 (12-24): 「给小组群写一条消息，提醒大家今晚把自己那部分发给我」 came back without 今晚. A day or an hour that the student gives for a text to somebody else and
    /// the text leaves out is asked for once more by name; the better of the two is kept, with what it still does not say (told under the answer).
    /// </summary>
    private async Task<(ModelReply Reply, string Text, IReadOnlyList<string> Left)> WithItsDayAsync(string message, ModelReply reply, string text,
        Func<string, Task<(ModelReply Reply, string? Text)>> write, bool chinese)
    {
        var left = WhenKept.Missing(message, text);
        if (left.Count == 0) return (reply, text, left);
        Log?.Invoke($"the text does not say {string.Join(", ", left)}; asked once more");
        var (second, again) = await write("\n\n" + WhenKept.Again(left, chinese)).ConfigureAwait(false);
        return again is not null && WhenKept.Missing(message, again) is var still && still.Count < left.Count ? (second, again, still) : (reply, text, left);
    }

    /// <summary>
    /// R11 (12-17): what R1 found to be work for the answer is made in one call with no tools named. In the tool loop the 3B called task.add four times
    /// over "draft a short message telling Amir I can't come on Friday" and ended with "The task is set for Friday", and wrote an opening for the class
    /// meeting into its own notes. Null when nothing came or the sentence asks for the student's own calendar, tasks or mail: the tool loop goes on.
    /// </summary>
    private async Task<string?> DoneAtOnceAsync(string message, string context, Trace trace, Func<string, string> last, CancellationToken ct)
    {
        if (!IsWorkNow(message) || WorkNow.ReadsOwn(message) || StagedTruth.AsksForSetting(message)) return null;
        var provider = Models.Resolve(ModelRole.Reasoning);
        var chinese = WorkNow.InChinese(message);
        try
        {
            async Task<(ModelReply Reply, string? Text)> Made(string more)
            {
                var reply = await ModelCalls.CompleteAsync(provider, WorkNow.DoSystem(chinese, TodayForPrompt()), last(context + more), ct, Models as ModelRouter).ConfigureAwait(false);
                // a small model may still answer in the form of the chat prompt
                var said = AgentProtocol.Parse(reply.Text, name => _registry.Find(name) is not null, name => _registry.Find(name)?.Describe().Parameters);
                // the text put into a call that writes the model's own notes is the text asked for (3B, 7B 12-17)
                var text = (said is null ? reply.Text : said.Kind == AgentProtocol.Kind.Answer ? said.Text
                    : said.ToolName == "sandbox.write" && said.Args.TryGetValue("content", out var noted) ? noted : string.Empty).Trim();
                var none = text.Length == 0 || said is null && BrokenToolCall(text) || WorkNow.OnlyRepeats(text, message) || WorkNow.OnlySaysDone(text) || WorkNow.SaysWritten(text, message) || TellsOfATool(text, message);
                return (reply, none ? null : WorkNow.WantsText(message) ? WorkNow.SaidDates(text, message, FrameClock().Date) : text);
            }

            var (reply, text) = await Made(string.Empty).ConfigureAwait(false);
            if (text is null) return null;
            if (WorkNow.WantsText(message)) (reply, text, trace.LeftOut) = await WithItsDayAsync(message, reply, text, Made, chinese).ConfigureAwait(false);

            (trace.Model, trace.FellBack) = (reply.ServedBy.Id, reply.FellBack);
            Log?.Invoke("work now: done in one call, without tools");
            return text;
        }
        catch (OutboundRefusedException)
        {
            return null;   // the tool loop says it in its own words
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log?.Invoke("work now: the one call failed: " + ex.Message);
            return null;
        }
    }

    /// <summary>This turn's question was answered from the notice pasted with it, in one call and with no tool in reach.</summary>
    private string? _toldFromText;

    /// <summary>The message that asks for a summary, the main points or an explanation of the text pasted with it (<see cref="PastedAsk"/>).</summary>
    private string? _toTell;

    /// <summary>
    /// User test, 12-24: a summary, the main points or an explanation of a pasted text, from that text alone, in one call, with no tool in reach and nothing
    /// looked up; in the language of the request, or the one it names. In another language it is asked for once more. Null when nothing came: the turn
    /// goes on as a chat.
    /// </summary>
    private async Task<ChatReply?> ToldReplyAsync(string message, Trace trace, CancellationToken ct)
    {
        var provider = Models.Resolve(ModelRole.Reasoning);
        if (provider is StandbyModelProvider || BroughtBy(message) is not { Request.Length: > 0, Text.Length: > 0 } parts) return null;
        var named = TextWork.LanguageNamed(parts.Request);
        var code = named is null ? AnswerLanguage.Of(parts.Request) : named == "中文" ? "zh" : named == "英文" ? "en" : null;
        try
        {
            async Task<(ModelReply Reply, string Text)> Say(bool otherLanguage)
            {
                var reply = await ModelCalls.CompleteAsync(provider, WorkNow.TellSystem(code == "zh"),
                    WorkNow.TellUser(parts, code == "zh", named) + (otherLanguage && code is not null ? "\n" + AnswerLanguage.StrongLine(code, parts.Request) : string.Empty), ct,
                    Models as ModelRouter).ConfigureAwait(false);
                return (reply, WorkNow.WithoutRepeats(PromptEcho.WithoutAsked(WorkNow.Finished(AnswerLanguage.WithoutOwnLine(reply.Text), parts.Text), parts.Request)));
            }

            bool Wrong(string text) => code is not null && AnswerLanguage.Wrong(text, code, parts.Text, parts.Request);
            bool NoGood(string text) => text.Length == 0 || BrokenToolCall(text) || TellsOfATool(text, message) || WorkNow.OnlySaysDone(text) || WorkNow.SaysWritten(text, message) || WorkNow.TemplateIn(text, parts.Text);
            var (reply, told) = await Say(otherLanguage: false).ConfigureAwait(false);
            if (NoGood(told) || Wrong(told))
            {
                Log?.Invoke("a pasted text to tell: nothing usable, or in another language; asked again");
                (reply, told) = await Say(otherLanguage: Wrong(told)).ConfigureAwait(false);
                if (NoGood(told)) return null;
            }

            (trace.Model, trace.FellBack) = (reply.ServedBy.Id, reply.FellBack);
            Log?.Invoke("a pasted text: told in one call, without tools");
            _toldFromText = message;
            _workNow = message;   // "再短一点" next is about this
            var notes = reply.FellBack && ModelCalls.FallbackNote(reply) is { } note ? new List<string> { note } : [];
            return Wrong(told) ? new ChatReply(told, [.. notes, NotInLanguage(code!)]) { TranslateTo = code } : new ChatReply(told, notes);
        }
        catch (OutboundRefusedException)
        {
            return null;   // the tool loop says it in its own words
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log?.Invoke("a pasted text to tell: the one call failed: " + ex.Message);
            return null;
        }
    }

    /// <summary>
    /// Design 59, R12: a question about a pasted notice is answered from the notice alone. In the tool loop the 3B told the student to add it to the
    /// calendar, and of "要带什么？" nothing was left but "这次没有生成新的提议" (12-17). "Not in there" is said as what it is: the model did not find it.
    /// Null when it takes more than the notice, or nothing usable came: the turn goes on as a chat.
    /// </summary>
    private async Task<ChatReply?> NoticeReplyAsync(string message, Trace trace, CancellationToken ct)
    {
        var provider = Models.Resolve(ModelRole.Reasoning);
        var parts = BroughtBy(message) is { Request.Length: > 0 } brought ? brought : SplitAttached(message) is { } pasted ? (Request: pasted.Words.Trim(), Text: pasted.Attached.Trim()) : default;
        if (provider is StandbyModelProvider || string.IsNullOrEmpty(parts.Request) || string.IsNullOrEmpty(parts.Text) || WorkNow.AsksBeyond(parts.Request)) return null;
        var (chinese, today) = (WorkNow.InChinese(parts.Request), FrameClock().Date);
        // whether it is today or tomorrow the program says itself when the notice has one day: with the days counted for it and put under the
        // notice, the 7B still answered "No, it is not tomorrow; it is for the day after tomorrow" of a notice for the next day (12-19)
        if (WorkNow.DayAsked(parts.Request) is { } asked && ImageEvents.DatesIn(parts.Text, today).Select(d => d.Date.Date).Distinct().ToList() is [var only])
        {
            Log?.Invoke("a question about the notice: which day it is, said by the program");
            _toldFromText = message;
            return new ChatReply(WorkNow.DayAnswer(only, asked, today, chinese), []) { ByProgram = true };
        }

        var days = WorkNow.AsksDay(parts.Request) ? WorkNow.DaysLine(ImageEvents.DatesIn(parts.Text + "\n" + parts.Request, today).Select(d => d.Date), today, chinese, parts.Text) : string.Empty;
        try
        {
            var reply = await ModelCalls.CompleteAsync(provider, WorkNow.AskSystem(chinese), WorkNow.AskUser(parts, chinese, days), ct, Models as ModelRouter).ConfigureAwait(false);
            var text = PromptEcho.WithoutAsked(WorkNow.Finished(WorkNow.OneAnswer(AnswerLanguage.WithoutOwnLine(reply.Text)), parts.Text), parts.Request);
            if (text.Length == 0 || BrokenToolCall(text) || TellsOfATool(text, message) || WorkNow.OnlySaysDone(text) || WorkNow.SaysWritten(text, message) || OfPlanner.IsMatch(text) && OwnPlannerClaim(text)
                || AnswerLanguage.Wrong(text, AnswerLanguage.Of(parts.Request), parts.Text + "\n" + days, parts.Request)) return null;
            var notThere = WorkNow.SaysNotThere(text);
            if (notThere && WorkNow.MayAskWhatItIs(parts.Request)) return null;
            (trace.Model, trace.FellBack) = (reply.ServedBy.Id, reply.FellBack);
            Log?.Invoke("a question about the notice: answered from it in one call");
            _toldFromText = message;
            var notes = reply.FellBack && ModelCalls.FallbackNote(reply) is { } note ? new List<string> { note } : [];
            return new ChatReply(notThere ? FrameMessages.T77() : text, notes);
        }
        catch (OutboundRefusedException)
        {
            return null;   // the tool loop says it in its own words
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log?.Invoke("a question about the notice: the one call failed: " + ex.Message);
            return null;
        }
    }

    /// <summary>
    /// R4: the text in the form the student asked for, by the model that answers chats (so a cloud model still passes the check before anything
    /// leaves), with no tools and nothing looked up. Null when nothing came: the turn goes on as a chat.
    /// </summary>
    private async Task<ChatReply?> TextReplyAsync(string message, Trace trace, CancellationToken ct)
    {
        var provider = Models.Resolve(ModelRole.Reasoning);
        // a text for somebody else: an answer that only tells of having moved or sent something is no such text, nor is one that declines
        var forOthers = _letter is { } own && own.Message == message || WorkNow.TextFor(message) is not null;
        if ((BroughtBy(message) ?? WorkNow.Parts(message)) is not { Request.Length: > 0 } parts) return null;
        if (_textMade is var (made0, madeAt) && madeAt == _turnNo) return new ChatReply(made0, [FrameMessages.T161(false)]) { ByProgram = true };   // Remarks.cs
        // "change tuesday to monday" needs no model
        if (provider is StandbyModelProvider && !forOthers && TextWork.Changed(parts.Request, parts.Text, FrameClock().Date) is { More: null } plainly) return new ChatReply(plainly.Text, []) { ByProgram = true };
        if (provider is StandbyModelProvider || forOthers && WorkNow.Worded(message)) return forOthers ? PlainLetter(parts) : null;
        var (swapped, wish) = ((string?)null, parts.Request);   // W11: the words are swapped by the program, the rest of what is asked for is left to the model
        if (TextWork.Changed(parts.Request, parts.Text, FrameClock().Date) is { } done)
        {
            Log?.Invoke("the text back: changed by the program" + (done.More is null ? "" : ", more is asked for"));
            if (done.More is null) return new ChatReply(done.Text, []) { ByProgram = true };
            swapped = done.Text;
            parts = (CanAskWhere ? done.More : WorkNow.RewordsByForm(done.More) ?? done.More, done.Text);
        }

        // the model did not make the rest: the student gets the text with the words swapped, and is told
        ChatReply Swapped() => new(swapped!, [PromptLanguage.A("字已经换好了，后面的要求这一次没有做成。可以单独再说一次。", "The words are changed, but the rest did not come out this time. You can ask for it again on its own.")]) { ByProgram = true };

        var chinese = WorkNow.InChinese(parts.Request);
        var into = TextWork.TranslateInto(parts.Request, parts.Text);
        // 「帮我写封英文的道歉信给老师，我昨天上课迟到了」: what is translated says sorry too
        if (into is not null && forOthers) parts = (parts.Request, MailDraft.WithSorry(parts.Request, parts.Text));
        // design 63, B12: a passage pasted in keeps to the words of the student's textbooks, as the reader's Translate button does (into English not with the smallest models: they wrote the words down and left the
        // passage out, 12-24)
        var asBook = into is { Language: "中文" or "英文" } book && KnowledgeStore is { } books && (book.Language == "中文" || EvidencePick.AppliesTo(provider.Id))
            && DocLecture.WordsLine(books.TermsIn(parts.Text.Replace('\n', ' '), cloud: AnswersElsewhere), book.Language == "中文") is { } line ? "\n" + line : string.Empty;
        try
        {
            // the second try for one of those is asked for in the student's own words: put as "request" and "text" the 1.5B took it for something cut off (12-24)
            Task<ModelReply> Write(bool again = false) => again && forOthers && swapped is null
                ? ModelCalls.CompleteAsync(provider, WorkNow.DoSystem(chinese, TodayForPrompt()), message.Trim(), ct, Models as ModelRouter)
                : ModelCalls.CompleteAsync(provider, into is { } to ? WorkNow.TranslateSystem(to.Language) + asBook : WorkNow.TextSystem(chinese),
                    into is null ? WorkNow.TextUser(parts, chinese) : parts.Text, ct, Models as ModelRouter);
            var reply = await Write().ConfigureAwait(false);
            var text = WorkNow.Finished(AnswerLanguage.WithoutOwnLine(reply.Text), parts.Text);
            bool NoGood(string made) => swapped is not null && (made.Length == 0 || WorkNow.Unchanged(parts, made) || into is null && !TextWork.KeepsSwap(wish, made, swapped)) || WorkNow.TemplateIn(made, parts.Text) || forOthers && (WorkNow.OnlySaysDone(made) && !WorkNow.OnlySaysDone(parts.Text) || WorkNow.Declines(made) && !WorkNow.Declines(message) || WorkNow.TurnsAround(parts.Text, made))
                || into is null && (!forOthers ? WorkNow.OtherLanguage(parts, made) : WorkNow.OtherLanguageThanAsked(parts, made) || WorkNow.AsksAThird(message, made) || WorkNow.TooMuchForAMessage(parts, made)
                    || OnDevice.IsUnder(provider, GuidePick.Trusted) && WorkNow.LosesTheSaid(parts, made));
            if (NoGood(text))
            {
                // Fable 12-19 (line 1244): asked once more the same way; twice so, the student gets no such text
                Log?.Invoke("the text back: the model's template was in it, or it only said it was done; asked again");
                reply = await Write(again: true).ConfigureAwait(false);
                text = TextWork.Itself(WorkNow.Finished(AnswerLanguage.WithoutOwnLine(reply.Text), parts.Text));
                if (NoGood(text))
                {
                    if (swapped is not null) return Swapped();
                    if (forOthers && !WorkNow.TurnsAround(parts.Text, text)) return PlainLetter(parts);
                    if (!forOthers)
                    {
                        trace.NoText = true;
                        return new ChatReply(FrameMessages.T78(), []) { ByProgram = true };
                    }

                    text = parts.Text;   // the days the wrong way round twice: what the student said is short, and right
                }
            }

            if (text.Length == 0) return forOthers ? PlainLetter(parts) : null;
            // an e-mail that is only the sentence it was to say ("周五下午三点的见面改到下周一上午十点。", 1.5B, 12-24): once more, for one with a greeting
            else if (forOthers && swapped is null && WorkNow.IsLetter(parts.Request) && WorkNow.Unchanged(parts, text))
            {
                var whole = await Write(again: true).ConfigureAwait(false);
                if (TextWork.Itself(WorkNow.Finished(AnswerLanguage.WithoutOwnLine(whole.Text), parts.Text)) is { } letter && letter.Length > text.Length && !NoGood(letter) && !WorkNow.OnlyRepeats(letter, message)) (reply, text) = (whole, letter);
            }

            if (into is null) text = WorkNow.SaidDates(text, message + "\n" + parts.Text, FrameClock().Date);
            IReadOnlyList<string> left = [];
            if (into is null && forOthers && swapped is null)
                (reply, text, left) = await WithItsDayAsync(message, reply, text, async more =>
                {
                    // in the student's own words, like every second try for one of those
                    var second = await ModelCalls.CompleteAsync(provider, WorkNow.DoSystem(chinese, TodayForPrompt()), message.Trim() + more, ct, Models as ModelRouter).ConfigureAwait(false);
                    var made = TextWork.Itself(WorkNow.Finished(AnswerLanguage.WithoutOwnLine(second.Text), parts.Text));
                    return (second, made.Length == 0 || NoGood(made) || WorkNow.OnlyRepeats(made, message) ? null : WorkNow.SaidDates(made, message + "\n" + parts.Text, FrameClock().Date));
                }, chinese).ConfigureAwait(false);
            if (into is null && forOthers && swapped is null) text = MailDraft.Greeted(MailDraft.ToThem(WorkNow.WithoutTelling(message, text)), parts.Request, parts.Text);
            if (into is { Also: { } also, Language: var language })
            {
                // "翻译成英文，语气客气一点": the rest is done to the translation; what comes back in the wrong language is not taken
                var again = await ModelCalls.CompleteAsync(provider, WorkNow.TextSystem(chinese), WorkNow.TextUser((also, text), chinese), ct, Models as ModelRouter).ConfigureAwait(false);
                if (WorkNow.Finished(AnswerLanguage.WithoutOwnLine(again.Text), text) is { Length: > 0 } better && !WorkNow.TemplateIn(better, parts.Text) && TextWork.LeftOver(language, parts.Text, better) is null
                    && TextWork.MostlyChinese(better) == TextWork.MostlyChinese(text)) text = better;
            }
            // 「帮我写封英文邮件给老师，问作业什么时候交」: the one sentence put into English is no mail yet (12-25)
            if (into is { Language: "英文" } && forOthers && swapped is null && WorkNow.IsLetter(parts.Request)) text = MailDraft.Greeted(text, parts.Request, parts.Text);
            (trace.Model, trace.FellBack) = (reply.ServedBy.Id, reply.FellBack);
            var notes = new List<string>();
            if (WorkNow.OtherWeekday(parts.Text + "\n" + parts.Request, text) is { } day)   // "改成周三请假" names the new one itself
                notes.Add(PromptLanguage.A($"原文里是{RelativeDates.ZhWeekdays[(int)day.InText]}，这里写成了{RelativeDates.ZhWeekdays[(int)day.Written]}，用之前请核对。",
                    $"The text says {day.InText}, this says {day.Written}. Check it before you use it.",
            $"Teks asal menyatakan {day.InText}, teks ini menyatakan {day.Written}. Semak sebelum anda menggunakannya."));
            if (left.Count > 0) notes.Add(WhenKept.Note(left));
            if (into is { Language: "马来文" } && OnDevice.IsUnder(provider, GuidePick.Trusted))   // "sakit hati" for a fever (built-in, 12-25)
                notes.Add(PromptLanguage.A("内置的小模型写马来文常常出错，用之前请让懂马来文的人看一遍。", "The small built-in model often makes mistakes in Malay. Ask somebody who knows Malay to read it before you use it.",
                    "Model kecil terbina dalam sering membuat kesilapan dalam bahasa Melayu. Minta seseorang yang mahir bahasa Melayu membacanya sebelum anda menggunakannya."));
            if (forOthers && (WorkNow.Sends(parts.Request) || text.Contains(MailDraft.Blank, StringComparison.Ordinal))) notes.Add(FrameMessages.T161(text.Contains(MailDraft.Blank, StringComparison.Ordinal)));   // F9
            if (!forOthers && WorkNow.Unchanged(parts, text))   // T70
                notes.Add(PromptLanguage.A("这一次和原文一样，没有改出来。想改哪里，可以说得具体一点。", "This came back as it was. Say more exactly what to change."));
            else if (into is { } asked && TextWork.LeftOver(asked.Language, parts.Text, text) is { } rest)
                notes.Add(rest.Length > 12
                    ? PromptLanguage.A("有一段没有翻译出来，用之前请看一遍。", "Part of this was not translated. Read it through before you use it.")
                    : PromptLanguage.A($"有的地方没有翻译出来：「{rest}」。用之前请看一遍。", $"Something was not translated: \"{rest}\". Read it through before you use it.",
                        $"Ada bahagian yang tidak diterjemahkan: \"{rest}\". Baca semuanya sebelum anda menggunakannya."));
            else if (TextWork.StillSaid(parts.Request, text))
                notes.Add(PromptLanguage.A("这一次没有全部改出来，用之前请看一遍。", "Not all of it was changed. Read it through before you use it."));
            if (reply.FellBack && ModelCalls.FallbackNote(reply) is { } note) notes.Add(note);
            return new ChatReply(text, notes);
        }
        catch (OutboundRefusedException)
        {
            return null;   // the chat path says it in its own words
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log?.Invoke("the text back failed: " + ex.Message);
            if (swapped is not null) return Swapped();
            return forOthers ? PlainLetter(parts) : null;
        }
    }
}
