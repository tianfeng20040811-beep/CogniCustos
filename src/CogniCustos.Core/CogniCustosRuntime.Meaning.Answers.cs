using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// What is asked and no rule of the program answers, when the model on this computer understands well enough (<see cref="CanUnderstand"/>): a question of the student's own is answered from
/// the calendar, the tasks, the waiting cards, the course plans and the names of the files, and from nothing else; general knowledge, advice and ideas from what the model knows. It has no
/// tools here, so it cannot promise to look something up, and what it claims to have done is taken out.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>The little words people here put behind a Chinese sentence: "har", "lah", "lor", "meh".</summary>
    private static readonly System.Text.RegularExpressions.Regex MoodBehind = new(@"(?<=[\u4e00-\u9fff，,]\s*)(?:har|haa?|ah|lah?|lor|leh|meh|wor|hor|liao|eh)(?=[\s?？!！.。~]*$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private async Task<ChatReply?> MeantAnswerAsync(string message, RouteDecision decision, Trace trace, CancellationToken ct)
    {
        if (_meant is not { } meant || meant.Read.Kind is not (MeaningReader.Ask or MeaningReader.Know) || !CanUnderstand || OnDevice.Reasoning(Models) is not { } model) return null;
        var own = meant.Read.Kind == MeaningReader.Ask;
        // who has chosen a cloud model wants it to explain; what the calendar and the tasks hold is told on this computer all the same (12-28)
        if (!own && CloudChosen) return null;
        // what follows from a course plan is worked out, and the model only names the sentence (12-27)
        if (own && await PlanPickedAsync(message, "a model would have answered", ct).ConfigureAwait(false) is { } worked9) return worked9;
        if (own && await DpInsteadAsync(meant.Typed, message, ct).ConfigureAwait(false) is { } ofDays9) return ofDays9;   // DayPicked.cs
        // the materials are about it: answered from their pages, with the page beside it; also when the lecture is in the other language (12-29)
        if (await InLecturesAsync(message, ct).ConfigureAwait(false) || AsksSubject(message) && await InOtherTongueAsync(message, ct).ConfigureAwait(false)) return null;
        // "explain recursion in chinese", 「用英文解释一下递归」
        using var asWished = !own && ToldIn(meant.Typed) is { } wishedIn ? PromptLanguage.AnswerIn(wishedIn, meant.Typed) : null;
        var code = PromptLanguage.A("zh", "en", "ms");
        var chinese = code == "zh";
        var before = _talkSoFar.Where(t => _turnNo - t.Turn <= 3 && FrameClock() - t.At <= TimeSpan.FromMinutes(10)).TakeLast(2).Select(t => (t.Said, t.Answer)).ToList();
        var facts = own || MeantStudy.IsMatch(meant.Typed) ? await FactLinesAsync(meant.Typed + "\n" + message, chinese, before, own, ct).ConfigureAwait(false) : string.Empty;
        // 「和小雅的晚饭还在吗」, and it stands nowhere: "it is still there, but see whether she has time" was made up (12-28)
        if (own && NwReader && FwNowhere(message, facts) is { } nowhere) return Program(message, FrameReply(FrameMessages.T465(nowhere)), "not-there");
        if (own && NoAmountOf(meant, message, facts) is { } unpriced) return Program(message, FrameReply(FrameMessages.T441(unpriced)), "no-amount");
        // "tell me im allowed to nap", "what if i flunk everything": the plan was asked about it, and told that it says nothing of napping (12-28)
        if (own && TcOfNothing(meant.Typed + "\n" + message, await NamesThereAsync(ct).ConfigureAwait(false)))
        {
            NoteMeant("asks nothing of what is kept here: it is talked about");
            return await MeantTalkAsync(meant.Typed, ct).ConfigureAwait(false);
        }

        var talk = string.Concat(before.Select(b => chinese ? $"学生：{WorkNow.OneLine(b.Said, 200)}\n助手：{WorkNow.OneLine(b.Answer, 300)}\n" : $"Student: {WorkNow.OneLine(b.Said, 200)}\nAssistant: {WorkNow.OneLine(b.Answer, 300)}\n"));
        var typed = meant.Typed.Trim();
        if (chinese) typed = MoodBehind.Replace(typed, string.Empty);   // 「等下试音要带什么 har」: it was answered that no "har" is needed (12-27)
        if (OfPiece(typed) && _piece is { } piece) talk = piece.From + (chinese ? "刚才写的：\n" : "What was written just now:\n") + piece.Text + "\n\n" + (AnswersPiece(typed) ? chinese ? "学生现在在答上面的题。先说对不对，再用一句话说为什么。\n" : "The student now answers the questions above. Say first whether it is right, then why in one sentence.\n" : talk);
        var same = typed.Trim('?', '？', '.', '。').Equals(message.Trim('?', '？', '.', '。', ' '), StringComparison.OrdinalIgnoreCase) || !own;
        var user = (facts.Length > 0 ? facts + "\n\n" : string.Empty) + (talk.Length > 0 ? talk + "\n" : string.Empty)
            + (chinese ? $"学生现在说：{typed}{(same ? string.Empty : $"（意思是：{message}）")}" : $"The student now: {typed}{(same ? string.Empty : $" (that is: {message})")}");
        var known = NumbersIn(facts + "\n" + talk + "\n" + typed + "\n" + message);
        var made = 0;
        // 12-27: a small model explains at length and with examples that are wrong; a file was trained beside it for one or two short sentences
        // 12-28: the bigger model takes its own file for a plain question too; what asks for an example, for code or for more than a word or two is its own to write
        var brief = !own && (OnDevice.IsUnder(model, 3) || Talker is not null && typed.Length <= 140 && !MeantAtLength.IsMatch(typed)) && !(OfPiece(typed) && _piece is not null) && (facts.Length == 0 || MeantConcept.IsMatch(typed) && !MeantOfMine.IsMatch(typed));
        for (var i = 0; i < 2; i++)
        {
            string text;
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(TimeSpan.FromSeconds(40));
                if (brief && i == 0 && Talker is { } talker)
                {
                    var (system9, user9) = PlainTalk.Question(code, before.Count > 0 ? WorkNow.OneLine(before[^1].Answer, 200) : null, typed);
                    (text, _) = PlainTalk.Heard(await talker.CompleteConstrainedAsync(system9, user9, PlainTalk.Form with { MaxTokens = 110 }, limit.Token).ConfigureAwait(false));
                    trace.Model = talker.Id;
                }
                else
                {
                var came = await ModelCalls.CompleteAsync(model, own ? MeaningReader.Own(code) : brief ? MeaningReader.Brief(code) : MeaningReader.Known(code), user + (i == 0 ? string.Empty : chinese ? "\n只用中文，只用上面有的数字。" : "\nOnly numbers that stand above."), limit.Token, Models as ModelRouter).ConfigureAwait(false);
                (trace.Model, trace.FellBack) = (came.ServedBy.Id, came.FellBack);
                text = AgentProtocol.Parse(came.Text) is { Kind: AgentProtocol.Kind.Answer } parsed ? parsed.Text : came.Text;
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                Log?.Invoke("own answer: " + ex.GetType().Name);
                return null;
            }

            Log?.Invoke($"own answer ({(own ? "lines" : "known")}): {WorkNow.OneLine(text, 240)}");
            if (!own) _knownAt = _turnNo;
            if (TextLoop.In(text)) continue;   // "cuba cuba cuba cuba" (the 2B, 12-29)
            if (code != "ms" && AnswerLanguage.Wrong(text, code, string.Empty, typed)) continue;
            var kept = WeekTied.Without(Trimmed(text, own ? known : null), facts);
            if (kept.Length == 0)
            {
                if (own && Trimmed(text, null).Length > 0) made++;
                continue;
            }

            // "what did I get for Quiz 1", and no mark is written anywhere: where it could come from is told as well
            if (own && MeantOwnMark.IsMatch(typed) && MeantNotThere.IsMatch(kept)) return Program(message, FrameReply(await OwnCourseAnswerAsync(message, ct).ConfigureAwait(false)), "own-answer");
            // 「内连接和左连接差在哪」: no plan and no file says it, and it is general knowledge
            // 「打印机按什么顺序处理文件」, taken for a question about the program first: "the library does not say" was all it got (12-29)
            if (own && MeantNotThere.IsMatch(kept) && (_noPage == _turnNo || MeantConcept.IsMatch(typed + "\n" + message)) && !MeantOfMine.IsMatch(typed) && !SaysDay(typed) && CurrentFrame is not { Waiting: not "none" })
            {
                _meant = meant with { Read = meant.Read with { Kind = MeaningReader.Know } };
                try { if (await MeantAnswerAsync(message, decision, trace, ct).ConfigureAwait(false) is { } knownSo) return knownSo; }
                finally { _meant = meant; }
            }

            // answered from their own lines: the list of the week is not put in its place ("can I still sit the final if I skip one practical", 12-27); an hour that is in none of them still is
            if (own && facts.Length > 0) _plansRead = true;
            var reply = new ChatReply(kept, []) { ServedBy = trace.Model, FellBack = trace.FellBack };
            reply = reply with { Route = RouteOf(decision, trace, reply) };
            Remember(message, kept, withOwnNotes: true, unsent: true);
            RecordRequest(message, trace, kept, reply.Route);
            return reply;
        }

        // both times a number that stands nowhere ("47 people come to it"): it is not known, and not asked a third time
        return made == 2 ? Program(message, FrameReply(await OwnCourseAnswerAsync(message, ct).ConfigureAwait(false)), "own-answer") : null;
    }

    /// <summary>The thing that is asked for by its name ("When is X?", 「X是什么时候？」), when no word of it stands in what the program holds.</summary>
    private string? FwNowhere(string asked, string facts)
    {
        if (asked.Length > 80 || FwWhenIs.Match(asked.Trim()) is not { Success: true } when || when.Groups["x"].Value.Trim() is not { Length: > 1 } thing || SaysDay(thing) || HourSaid.IsMatch(thing) || Regex.IsMatch(thing, @"^(?:it|that|this|there|he|she|they)\b|[它他她]|考试|小测|期[末中]|作业|课|假|\b(?:exam|final|test|quiz|midterm|mid-term|assignment|class|lecture|holiday|break|week|semester|term|deadline|due)\b", Loose)) return null;
        if (thing.Any(SearchTerms.IsCjk)) return Enumerable.Range(0, Math.Max(0, thing.Length - 1)).Select(i => thing.Substring(i, 2)).Where(b => b.All(SearchTerms.IsCjk) && !b.Contains('的') && !b.Contains('和')).Any(b => facts.Contains(b, StringComparison.Ordinal)) ? null : thing;
        return Regex.Matches(thing, @"[A-Za-z]{3,}").Select(m => m.Value).Where(w => !Regex.IsMatch(w, "^(?:the|and|with|for|from|our)$", Loose)).ToList() is { Count: > 0 } words && !words.Any(w => facts.Contains(w, StringComparison.OrdinalIgnoreCase)) ? thing : null;
    }

    private static string? ToldIn(string said) =>
        !Regex.IsMatch(said, @"\b(?:explain|tell|describe|say|answer|define|what|how|why|introduce|teach)\b|解释|说|讲|告诉|介绍|回答|教", Loose) ? null
        : Regex.IsMatch(said, @"\bin\s+(?:simple\s+|plain\s+)?(?:chinese|mandarin)\b|用(?:中文|华文|汉语|普通话)", Loose) ? "zh" : Regex.IsMatch(said, @"\bin\s+(?:simple\s+|plain\s+)?english\b|用(?:简单的?)?(?:英文|英语)", Loose) ? "en" : Regex.IsMatch(said, @"\bin\s+(?:malay|bahasa|bm)\b|用(?:马来文|马来语)", Loose) ? "ms" : null;

    private static readonly Regex
        MeantOwnMark = new(@"\bwhat(?:\s+(?:mark|grade|score|result)s?\s+(?:did|have)|\s+did)\s+i\s+(?:get|got|scored?)\s+(?:for|in|on|from)\b|\bwhat\s+have\s+i\s+got\s+(?:for|in|from)\s+(?:the\s+|my\s+)?(?:quiz|test|exam|mid|final|assignment|project|lab\s+report)|\bhow\s+(?:well\s+)?did\s+i\s+do\s+(?:in|on|for)\b|\bdid\s+i\s+(?:pass|fail)\b|\bhow\s+many\s+marks\s+did\s+i\b|\bwhat(?:['’]s|s|\s+is|\s+are|\s+was|\s+were)\s+my\s+(?:\w+\s+){0,3}(?:marks?|grades?|results?|scores?|c?gpa)\b|我[^，,。要需该能想？?]{0,10}(?:考|得|拿)了(?:多少|几)分|我的?[^，,。？?]{0,8}(?:成绩|分数|绩点)(?:是|有)?(?:多少|几|怎么样|如何|好吗)|我[^，,。？?]{0,8}考得(?:怎么样|如何|好不好|好吗)|我[^，,。要需该能想？?]{0,8}(?:及格|挂)了?(?:吗|没有?)", Loose),
        MeantAtLength = new(@"详细|展开|例子|举例|举个|一步[一]?步|具体|多讲|讲细|写|代码|列出|\b(?:in\s+detail|detailed|step\s+by\s+step|examples?|walk\s+me|code|write|list|steps|longer|more\s+about)\b", Loose),
        MeantConcept = new(@"差在哪|差别|区别|不同|不一样|是什么(?!时候)|什么是|为什么|为啥|怎么(?:算|用|学|理解|实现|工作)|原理|什么意思|\b(?:difference|vs\.?|versus|compare|mean(?:s|ing)?|explain|define|definition)\b|\bwhat\s+(?:is|are|does|do)\b|\bwhy\b|\bhow\s+(?:does|do|is|are|to)\b", Loose),
        MeantOfMine = new(@"我的?|我们|这门课|课程|老师|考试|小测|作业|期末|期中|实验|第.{1,3}[周章讲]|占|分数|成绩|截止|几点|哪天|什么时候|\b(?:my|our|mine|i|me|we)\b|\bthe\s+(?:exam|final|quiz|mid-?\s?term|assignment|course|lecturer|plan|class|report|test)\b|\bweek\b|\bdue\b|\bwhen\b|\bmarks?\b|\bgrade", Loose),
        MeantNotThere = new(@"\bnot\s+(?:written|listed|noted|recorded|there|in)\b|\bdo(?:es)?(?:\s+not|n['’]t)\s+(?:say|list|show|know|have|give)\b|\bnobody\s+can\s+tell\b|\bno\s+(?:marks?|grades?|results?|scores?)\b|不知道|没写|没有写|没有记|没记|看不出|查不到|没有[^，,。]{0,6}(?:成绩|分数)", Loose);

    /// <summary>"what did I get for Quiz 1", 「我实验得了多少分」: read from a file that holds it, else told that it is written nowhere, and where it could come from.</summary>
    private async Task<ChatReply?> OwnMarkAskedAsync(string message, CancellationToken ct) =>
        message.Length <= 90 && MeantOwnMark.IsMatch(message) && !Regex.IsMatch(message, @"\d{2}") && CurrentFrame is not { Waiting: not "none" } && !await InLecturesAsync(message, ct).ConfigureAwait(false)
            ? Program(message, FrameReply(await OwnCourseAnswerAsync(message, ct).ConfigureAwait(false)), "own-mark") : null;

    private static readonly Regex MeantStudy = new(@"\b(?:revis\w*|stud(?:y|ying)|exams?|finals?|midterm|mid-term|quiz(?:zes)?|course|chapter|topic|lecture|syllabus|[a-z]{3}\s?\d{3})\b|复习|考试|期[中末]|小测|备考|课|章|学习|[A-Za-z]{3}\s?\d{3}", Loose);

    /// <summary>The materials beside the course plans hold what was asked.</summary>
    private async Task<bool> InLecturesAsync(string message, CancellationToken ct)
    {
        if (_otherTongue is { Found: true } tongue && tongue.Turn == _turnNo && tongue.Question == message) return true;
        if (KnowledgeStore is not { } kb || !await InMaterialsAsync(message, ct).ConfigureAwait(false)) return false;
        var plans = Plans(Knowledge.Documents().ToList(), kb).Select(p => p.Document.Id).ToHashSet();
        return (await Knowledge.SearchAsync(message, 3, ct).ConfigureAwait(false)).Any(h => h.DocumentId is { } id && !plans.Contains(id) && SubjectAsked.Shares(SubjectAsked.Of(message), h.Text ?? h.Snippet));
    }

    /// <summary>What the answer may rest on, a line for each thing.</summary>
    private async Task<string> FactLinesAsync(string said, bool chinese, IReadOnlyList<(string Said, string Answer)> before, bool all, CancellationToken ct)
    {
        var lines = await MeaningLinesAsync(said, chinese, before, ct).ConfigureAwait(false);
        var now = FrameClock();
        var told = new List<string> { chinese ? $"现在：{now.Year}年{now.Month}月{now.Day}日 周{"日一二三四五六"[(int)now.DayOfWeek]} {now:HH:mm}。" : $"Now: {now.ToString("ddd d MMM yyyy, HH:mm", CultureInfo.InvariantCulture)}." };
        // "the dentist appointment and the group meeting are in the past" (4B, three days before the first): how far away a day is stands beside it
        string Away(MeaningLine l) => l.Day is not { } day ? l.Text : l.Text + ((day.Date - now.Date).Days switch
        {
            0 => chinese ? "（今天）" : " (today)", 1 => chinese ? "（明天）" : " (tomorrow)", -1 => chinese ? "（昨天）" : " (yesterday)",
            < 0 and var ago => chinese ? $"（{-ago} 天前，已过）" : $" ({-ago} days ago, over)", var to => chinese ? $"（还有 {to} 天）" : $" (in {to} days)",
        });
        if (all)
        {
            var (tasks, cards) = (chinese ? "任务：" : "Task: ", chinese ? "卡片：" : "Card: ");
            void Part(string head, IEnumerable<string> of, string none) => told.Add(of.ToList() is { Count: > 0 } rows ? head + "\n" + string.Join("\n", rows.Select(r => "- " + r)) : head + none);
            Part(chinese ? "日历：" : "Calendar:", lines.Where(l => l.Name.Length > 0 && !l.Card && !l.Text.StartsWith(tasks, StringComparison.Ordinal)).Select(Away), chinese ? "没有安排。" : " nothing.");
            Part(chinese ? "没做完的任务：" : "Open tasks:", lines.Where(l => l.Text.StartsWith(tasks, StringComparison.Ordinal)).Select(l => Away(l)[tasks.Length..]), chinese ? "没有。" : " none.");
            if (lines.Any(l => l.Card)) Part(chinese ? "还没确认的卡片：" : "Cards not confirmed yet:", lines.Where(l => l.Card).Select(l => Away(l)[cards.Length..]), string.Empty);
        }

        told.AddRange(lines.Where(l => l.Name.Length == 0).Select(l => l.Text));
        var files = Knowledge.Documents().Where(d => d.Kind != "review" && !d.Name.StartsWith("raw:", StringComparison.Ordinal)).Select(d => d.Name).ToList();
        if (all) told.Add((chinese ? "资料库里的文件：" : "Files in the library: ") + (files.Count == 0 ? chinese ? "没有。" : "none." : string.Join(chinese ? "；" : "; ", files.Take(12)) + (files.Count > 12 ? chinese ? $"；还有 {files.Count - 12} 个" : $"; {files.Count - 12} more" : string.Empty)));
        return string.Join("\n", told);
    }

    private static readonly Regex
        OwnOffers = new(@"\b(?:would\s+you\s+like|do\s+you\s+want\s+me|want\s+me\s+to|shall\s+i|let\s+me\s+know\s+if|i\s+can\s+(?:also\s+)?help|feel\s+free)\b|(?:需要|要不要|想要|用不用)我|要我帮|我(?:还|也)?可以帮|随时(?:跟|和|告诉|问|找)我|告诉我就行", Loose),
        OwnPromises = new(@"\b(?:let\s+me|i(?:['’]ll|\s+will|['’]m\s+going\s+to))\s+(?:first\s+)?(?:check|look|search|find|see)\b|我(?:先|来|这就|去)?(?:帮你)?(?:查看|查一下|看一下|搜一下|找一下|检索)", Loose);

    /// <summary>The model's words without its offers, its promises, what it claims to have done, its marks, and (for the student's own things) without a number that stands nowhere.</summary>
    private static string Trimmed(string raw, HashSet<int>? known)
    {
        var text = Regex.Replace(raw.Replace("\r", string.Empty, StringComparison.Ordinal).Trim(), @"\*\*|__|^#+\s*", string.Empty, RegexOptions.Multiline);
        text = RkPictures.Replace(text, string.Empty);
        var rows = new List<string>();
        foreach (var row in text.Split('\n').Select(r => r.TrimEnd()))
        {
            if (row.Trim().Length == 0) { if (rows.Count > 0 && rows[^1].Length > 0) rows.Add(string.Empty); continue; }
            var kept = OwnPieces.Split(row).Where(p => p.Trim().Length > 0).Where(p => !OwnOffers.IsMatch(p) && !OwnPromises.IsMatch(p) && !RkDid.IsMatch(p) && !(known is not null && SaThird.IsMatch(p))
                && (known is null || Regex.Matches(Regex.Replace(p, @"^\s*\d{1,2}[.、)]\s", string.Empty), @"\d{1,6}").All(n => int.Parse(n.Value, CultureInfo.InvariantCulture) is var v && (v < 4 || known.Contains(v))))).ToList();
            if (kept.Count > 0) rows.Add(string.Concat(kept).TrimEnd());
        }

        return string.Join("\n", rows).Trim();
    }

    // ---- a message for somebody

    private static readonly Regex
        TextNews = new(@"\b(?:about\s+(?:it|that|this|the\s+(?:change|move|new\s+time))|(?:the|that)\s+(?:change|new\s+time|new\s+day)|it['’]?s\s+(?:been\s+)?moved)\b|(?:这|那)(?:件事|个事|事|个改动|次改动)|改(?:了)?(?:时间|期)(?:的事)?$", Loose),
        TextInEnglish = new(@"(?:用|写|成|发|翻)[^，,。]{0,4}(?:英文|英语)|英文(?:的)?(?:短信|消息|邮件|信)|\bin\s+english\b|\bdalam\s+bahasa\s+inggeris\b", Loose),
        TextInChinese = new(@"\bin\s+(?:chinese|mandarin)\b|用中文", Loose),
        TextInMalay = new(@"\bin\s+(?:malay|bahasa(?:\s+melayu)?|bm)\b|马来(?:文|语)|\bdalam\s+bahasa\s+melayu\b", Loose),
        TextIsMail = new(@"\b(?:e-?mails?|mail|letter)\b|邮件|信(?!息|用|号|心)|\b(?:emel|surat)\b", Loose),
        TextCount = new(@"(?:[\d一二两三四五]\s*[到至或、-]?\s*)?[\d一二两三四五]\s*(?:句|条|行|段|个字)|\b(?:(?:\d|one|two|three|four|five)\s*(?:or|to|-|–)\s*)?(?:\d|one|two|three|four|five|a\s+few)\s+(?:short\s+)?(?:lines?|sentences?|versions?|options?|messages?)\b", Loose),
        TextChanges = new(@"\bnot\b|\binstead\b|不是|改成|换成|而不是|\bchange\b", Loose),
        TextFrame = new(@"^\s*(?:here(?:['’]s|\s+is)[^\n:]{0,60}:|sure[^\n]{0,40}[:!]|(?:当然|好的|可以)[^\n]{0,24}[：:])\s*", Loose);

    /// <summary>
    /// 12-26: a message or a mail in the student's own voice, written by a model that understands well enough: for whom, what was said to be written, and nothing else. The text of the turn before is
    /// changed the same way. Null when it did not come out (a number that was lost or made up, the wrong language), and for a letter the program has its own form of: then it goes on as before.
    /// </summary>
    private static readonly Regex MeantPointsAt = new(@"\b(?:it|them|that|this|him|her)\b|[这那它他她]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private async Task<ChatReply?> MeantTextAsync(MeantTurn meant, CancellationToken ct)
    {
        if (CloudChosen) return null;   // the text is written by the model the student has chosen
        var typed = meant.Typed.Trim();
        // "jk. write one asking to swap sunday shift": a new one, not a change of the one before (12-28)
        if (_wrote is not null && TextNewOne.Match(typed) is { Success: true } anew && meant.Read.Say is [{ } wish8] && TextPlainly.IsMatch(wish8.Trim())) (_wrote, _plainLetter, typed) = (null, null, typed[anew.Groups["w"].Index..]);
        if (OnDevice.Reasoning(Models) is not { } model || typed.Length > 600 || WorkNow.BringsText(typed) && !(typed.Length <= 160 && (MeantToTeacherWith.IsMatch(typed) || NwReader && TextColon.IsMatch(typed))) || TextNews.IsMatch(typed) || MailDraft.Read(typed) is { Kind: MailDraft.Kind.Leave or MailDraft.Kind.Later } leave9 && !LetterLacks(leave9, typed)) return null;
        var chinese = typed.Any(SearchTerms.IsCjk);
        // 「开头加上我是哪门课的学生」: the one course there is a plan of. Without one it is left blank, and never made up (「高等数学」, 4B, 12-28)
        if (TextMyCourse.IsMatch(typed) && await CaPlanAsync(typed, ct).ConfigureAwait(false) is var (plan9, pages9) && (CourseCodes.First(plan9.Name) ?? pages9.Select(p => CourseCodes.First(p.Text ?? p.Snippet)).FirstOrDefault(c => c is not null)) is { } code9)
        {
            string Mine(string s) => TextMyCourse.Replace(s, m => m.Groups["z"].Success ? $"我是 {code9} 的" : $"that i'm {(m.Groups["p"].Success ? m.Groups["p"].Value : m.Groups["r"].Success ? m.Groups["r"].Value : "in")} {code9}");
            (typed, meant) = (Mine(typed), meant with { Read = meant.Read with { Say = [.. meant.Read.Say.Select(Mine)] } });
        }
        // 「英文的」, "chinese version pls": the wish of the model says it in full
        var tongue = typed.Length <= 24 && TextTongue.IsMatch(typed) ? typed + "\n" + string.Join("\n", meant.Read.Say) : typed;
        var into = TextInEnglish.IsMatch(tongue) || typed.Length <= 16 && Regex.IsMatch(typed, @"英文|英语|\benglish\b", RegexOptions.IgnoreCase) ? "en"
            : TextInChinese.IsMatch(tongue) || typed.Length <= 16 && Regex.IsMatch(typed, @"中文|华文|汉语|\b(?:chinese|mandarin)\b", RegexOptions.IgnoreCase) ? "zh" : TextInMalay.IsMatch(tongue) ? "ms" : _wrote is { } written ? AnswerLanguage.IsMalaySaid(written) ? "ms" : AnswerLanguage.Of(written) : AnswerLanguage.IsMalaySaid(typed) ? "ms" : chinese ? "zh" : "en";
        // "write him an email then", two turns after "i want to drop the course": what it is about stands further back
        var before = _talkSoFar.Where(t => _turnNo - t.Turn <= 4 && FrameClock() - t.At <= TimeSpan.FromMinutes(10)).TakeLast(MeantEmptyMail.IsMatch(typed) || MeantShortWish.IsMatch(typed) || typed.Length <= 26 ? 4 : 2).Select(t => (t.Said, t.Answer)).ToList();
        // 「说小组会改四点了」: the student says the hour, and the line of the calendar still has the old one, which the writer took (12-26)
        var lines9 = SaysWhen(typed) || HourSaid.IsMatch(typed) || BareHourIn(typed) is not null ? [] : (await MeaningLinesAsync(typed, chinese, before, ct).ConfigureAwait(false)).Where(l => l.Name.Length > 1 && (SaidIn(typed, l.Name) || l.Name.Equals(meant.Read.Lean, StringComparison.OrdinalIgnoreCase))).Take(3).ToList();
        var things = lines9.Select(l => l.Text).ToList();
        var about9 = lines9 is [var first9, ..] ? first9 : null;
        var now = FrameClock();
        var user = (chinese ? $"现在：{now.Year}年{now.Month}月{now.Day}日 周{"日一二三四五六"[(int)now.DayOfWeek]} {now:HH:mm}。\n" : $"Now: {now.ToString("ddd d MMM yyyy, HH:mm", CultureInfo.InvariantCulture)}.\n")
            + (things.Count > 0 ? (chinese ? "日历里：" : "In the calendar: ") + string.Join(chinese ? "；" : "; ", things) + "\n" : string.Empty)
            + (_wrote is { } last ? (chinese ? "上一段文字：" : "The last text: ") + last + "\n" : string.Concat(before.Select(b => (chinese ? "学生：" : "The student: ") + WorkNow.OneLine(b.Said, 200) + "\n")))
            + (chinese ? "学生现在说：" : "The student now: ") + typed
            // "ya write one" says nothing of what is to be in it: what it was understood as says it (12-26)
            // "can you write it asking for friday afternoon instead": what "it" is stands in no word of the sentence (12-27)
            + (_wrote is null && (MeantShortWish.IsMatch(typed) || meant.Read.Lean == MeaningReader.KnownWish || meant.Read.Lean.Trim() is { Length: > 1 } of0 && !SaidIn(typed, of0) && MeantPointsAt.IsMatch(typed)) && meant.Read.Say is [{ Length: > 6 } wish, ..] ? (chinese ? "\n意思是：" : "\nThat is: ") + wish : string.Empty);
        if (_wrote is not null && TextTone.IsMatch(typed) && ToneMeans(typed, chinese) is { } tone) user += "\n" + tone;
        // the hour it is now is no hour of the message ("our meeting on Friday, December 25th, at 17:20", 12-26)
        var known = NumbersIn(user[(user.IndexOf('\n') + 1)..]);
        known.UnionWith([now.Day, now.Month, now.Year]);
        var asked = _wrote is not null && TextChanges.IsMatch(typed) ? [] : NumbersIn(TextCount.Replace(typed, " ") + (_wrote is { } kept ? "\n" + kept : string.Empty));   // a shorter one keeps its ten minutes
        var mail = TextIsMail.IsMatch(typed) || _wrote is { } old && Regex.IsMatch(old, @"(?m)^\s*(?:Subject|主题)\s*[:：]", RegexOptions.IgnoreCase);
        var (shorter, again) = (false, false);
        // a small model hears it rightly and writes it badly: the program writes what was heard (12-27)
        // 「前面加个称呼」: the name stands in what was heard, and the text stays as it is (12-28)
        if (_wrote is { Length: > 1 } nameless && TextNameFirst.IsMatch(typed) && TextWhom.Match(meant.Read.Lean + "\n" + string.Join("\n", meant.Read.Say)) is { Success: true } whom && whom.Groups["n"].Value.Trim() is { Length: > 0 } who9
            && !Regex.IsMatch(nameless, @"^\s*(?:hi|hello|hey|dear)\b|^[^，,。\n]{0,8}(?:您好|你好)", RegexOptions.IgnoreCase))
        {
            // 「小组长，周二要去医院复查…」 has the name already: a word of greeting comes behind it
            var (named9, bare9) = nameless.TrimStart().StartsWith(who9, StringComparison.OrdinalIgnoreCase) ? (true, nameless.TrimStart()[who9.Length..].TrimStart('，', ',', '：', ':', ' ')) : (false, nameless);
            return ToldText(typed, (nameless.Any(SearchTerms.IsCjk) ? Regex.IsMatch(who9, "老师|教授|经理|导师|主任|医生|教练|老板|阿姨|叔叔") ? who9 + "您好，" : named9 ? who9 + "你好，" : who9 + "，" : "Hi " + who9 + ", ") + bare9);
        }

        // 「快递那个理由别提了」, "leave out the parcel": the part that says it is taken out, and nothing is put in its place (12-28: it stayed, or became 「家里有点事」)
        if (_wrote is { Length: > 1 } whole8 && TextWithout(whole8, typed) is { } cut8) { NoteMeant("a part of the text is taken out"); return ToldText(typed, cut8); }

        var built = BuiltText(meant, typed, into);
        // 12-28: the small file for talk was trained on 1,200 such messages and on what became of them, for both models. It writes first; what it lost or made up is seen below, and then it is written as before
        var writer9 = into != "ms" && !AnswerLanguage.IsMalaySaid(typed) && !TextAtLength.IsMatch(typed) ? Talker : null;
        (string Text, string By)? spare9 = null;
        for (var i = writer9 is null ? 0 : -1; i < 2; i++)
        {
            if (i == 0 && built is not null && (OnDevice.IsUnder(model, 3) || _wrote is not null && (PlainText.IsSwap(typed) || _plainLetter is { Ours: true } own9 && own9.Text == _wrote))) return ToldBuilt(typed, built);   // what the program wrote it also changes: 「再客气一点」 made a request for leave into a question whether the teacher is free (12-28)
            string text, by;
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(TimeSpan.FromSeconds(i < 0 ? 20 : 40));
                if (i < 0)
                {
                    // "write him an email then": what it says stands in what was heard, not in these words
                    var wish9 = (MeantEmptyMail.IsMatch(typed) || MeantShortWish.IsMatch(typed) || _wrote is null && (MeantPointsAt.IsMatch(TextThat.Replace(typed, " ")) || TextOnlyAsks.IsMatch(typed))) && meant.Read.Say is [{ Length: > 12 } heard0, ..] ? heard0 : typed;
                    // 「气死我了 帮我写个客气一点的提醒」: what it is to say was told in the sentence before, and only the reading holds it (12-28)
                    if (_wrote is null && wish9 == typed && meant.Read.Say is [{ Length: > 12 } heard1] && TextPlainly.Match(heard1.Trim()) is { Success: true } plain1 && plain1.Groups["t"].Value.Trim() is { Length: > 3 } says1 && AnswerLanguage.Of(says1) == AnswerLanguage.Of(typed) && !TextHolds(typed, says1, 0.45)) { NoteMeant("the wish does not say it all: what was heard is written"); wish9 = heard1; }
                    var line9 = about9 is { Day: { } on9 } ? (chinese ? $"{on9.Month}月{on9.Day}日 周{"日一二三四五六"[(int)on9.DayOfWeek]}" : on9.ToString("ddd d MMM", CultureInfo.InvariantCulture)) + (about9.Start is { } s9 ? $" {s9:HH:mm}" + (about9.End is { } e9 ? $"-{e9:HH:mm}" : string.Empty) : about9.Due ? chinese ? " 截止" : " due" : string.Empty) + " " + about9.Name : null;
                    var (system9, user9) = PlainTalk.Message(chinese ? "zh" : "en", line9, _wrote is { } stands9 ? Regex.Replace(stands9.Replace("\r", string.Empty, StringComparison.Ordinal).Trim(), @"\s*\n+\s*", " / ") : null, WorkNow.OneLine(wish9, 400));
                    var (text9, sure9) = PlainTalk.Heard(await writer9!.CompleteConstrainedAsync(system9, user9, PlainTalk.MessageForm, limit.Token).ConfigureAwait(false));
                    Log?.Invoke($"a text, trained ({sure9.ToString("0.00", CultureInfo.InvariantCulture)}): {WorkNow.OneLine(text9, 240)}");
                    // "text mum im staying in the library" became "You are staying", "the dishes, theyve been there since friday" became "I've been washing": once more with the words as they are spelled (2B and 4B, 12-28)
                    if (!chinese && TextSpelled(wish9) is var spelled9 && spelled9 != wish9 && (TextOfOther(text9) && TextOfMyself.IsMatch(spelled9) || Regex.IsMatch(text9, @"\bI(?:['’]ve|['’]m)?\b") && !TextSaysI.IsMatch(spelled9)))
                    {
                        (text9, sure9) = PlainTalk.Heard(await writer9!.CompleteConstrainedAsync(system9, user9.Replace(WorkNow.OneLine(wish9, 400), WorkNow.OneLine(spelled9, 400), StringComparison.Ordinal), PlainTalk.MessageForm, limit.Token).ConfigureAwait(false));
                        Log?.Invoke($"a text, trained, once more ({sure9.ToString("0.00", CultureInfo.InvariantCulture)}): {WorkNow.OneLine(text9, 240)}");
                    }

                    (by, text) = (writer9.Id, TextTidied(Regex.Replace(text9, @"\s+/\s+", "\n")));
                    if (!chinese && TextOfMyself.IsMatch(TextSpelled(wish9)) && TextOfOther(text)) { NoteMeant("the trained one says it of the other"); continue; }
                    // it guesses, or nothing of the message has changed: the older way first, and this one when that brings nothing
                    if (text.Length > 3 && sure9 < PlainTalk.GuessesText) { spare9 = (text, by); continue; }
                    if (_wrote is { } as9 && WorkNow.OneLine(text, 4000).Equals(WorkNow.OneLine(as9, 4000), StringComparison.OrdinalIgnoreCase)) { NoteMeant("the trained one left it as it was"); continue; }
                }
                else
                {
                var came = await ModelCalls.CompleteAsync(model, MeaningReader.Write(chinese && into == "zh", into == "zh" ? "Chinese" : into == "ms" ? "Malay (Bahasa Melayu, as used in Malaysia)" : "English"),
                    user + (i == 0 ? string.Empty : again ? chinese ? "\n和上一段一模一样就不行：照学生刚才说的改语气或内容，意思不变，换掉几个词。" : "\nThe same text again is no good: change its tone or content the way the student just said, keep the meaning, use other words." : shorter ? chinese ? "\n要比上一段短得多：只留最要紧的一两句，不要客套话。" : "\nMuch shorter than the last text: only the one or two sentences that matter." : chinese ? "\n日子、钟点、数字都要照学生说的写；直接写给收信的人，先称呼。" : "\nEvery day, hour and number just as the student said them. Write it to that person, with a greeting."), limit.Token, Models as ModelRouter).ConfigureAwait(false);
                (by, text) = (came.ServedBy.Id, AgentProtocol.Parse(came.Text) is { Kind: AgentProtocol.Kind.Answer } parsed ? parsed.Text : came.Text);
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                Log?.Invoke("a text: " + ex.GetType().Name);
                if (i < 0) continue;
                return null;
            }

            text = TextFrame.Replace(text.Replace("\r", string.Empty, StringComparison.Ordinal).Trim(), string.Empty).Trim().Trim('"', '“', '”');
            if (!mail)
            {
                text = Regex.Replace(text, @"(?m)^\s*(?:Subject|主题)\s*[:：].*\n+", string.Empty, RegexOptions.IgnoreCase);
                text = Regex.Replace(text, @"\n+\s*(?:(?:best|kind)?\s*(?:regards|wishes),?\s*\n+)?\s*\[[^\]\n]{2,20}\]\s*$", string.Empty, RegexOptions.IgnoreCase).Trim();
            }

            // a course nobody named: its place stays empty
            text = Regex.Replace(text, "《(?<c>[^》\\n]{1,24})》", m => (user + "\n" + typed + "\n" + _wrote).Contains(m.Groups["c"].Value, StringComparison.OrdinalIgnoreCase) ? m.Value : "____（课号或课名）");
            Log?.Invoke($"a text: {WorkNow.OneLine(text, 240)}");
            if (text.Length < 4 || into != "ms" && AnswerLanguage.Wrong(text, into, typed, typed) || WorkNow.ClaimsSent(text)) continue;
            // "Hi Ben, can you come?": nobody of that name was spoken of (2B, 12-27)
            // "Hey everyone", "Dear Professor", and a name put into the other language are no such names (12-28)
            if (TextGreeted.Match(text) is { Success: true } greeted && !TextGreetsAll.IsMatch(greeted.Groups["n"].Value) && !(user + "\n" + typed).Contains(greeted.Groups["n"].Value, StringComparison.OrdinalIgnoreCase) && !(i < 0 && _wrote is { } was9 && AnswerLanguage.Of(was9) != into)) continue;
            // 「说课时会补上」: the word that only says what it is for is no part of the text
            if (TextLead.Match(typed) is { Success: true } leads && typed.TrimEnd('。', '.', '!', '！') is var whole9 && text.Contains(whole9, StringComparison.Ordinal)) text = text.Replace(whole9, whole9[leads.Length..], StringComparison.Ordinal);
            // something is added: what stood there stays, and what is new is in it
            if (_wrote is { } stood9 && TextLead.IsMatch(typed) && !TextTone.IsMatch(typed) && !TextShorter.IsMatch(typed) && !TextChanges.IsMatch(typed) && !(TextHolds(text, stood9, 0.6) && TextAdded(text, stood9, typed))) continue;
            // "I am ready to help you write the message. Could you please confirm …", and the wish itself as JSON (2B, 12-26)
            if (text[0] is '{' or '[' && text.Contains('"') || TextOfItself.IsMatch(text)) { if (i <= 0) continue; else break; }
            // "I am writing to ask about [topic].": nothing is known that it could say
            if (MeantBlankTopic.IsMatch(text)) { if (i <= 0) continue; else break; }
            // 「周四下午四点」 for 「四点」: a weekday nobody said
            if (WeekdaysIn(text).Except(WeekdaysIn(user[(user.IndexOf('\n') + 1)..] + "\n" + typed)).Any() && !SaysDay(typed)) continue;
            // "I need to ask Dr. Tan about week 9.": nobody was greeted, and it speaks of the one it goes to
            if (_wrote is null && into != "ms" && (MeantToTeacher.IsMatch(typed) || MeantToTeacherZh.IsMatch(typed)) && !TextGreets.IsMatch(text)) continue;
            if (_wrote is { } dated9 && LostWhen(dated9, text, typed)) { NoteMeant("the text lost its day"); continue; }
            // 「短一点」, and the same text came once more (4B, 12-26)
            if (_wrote is { } had && TextShorter.IsMatch(typed) && WorkNow.OneLine(text, 4000).Length >= WorkNow.OneLine(had, 4000).Length * (NwReader && had.Trim().Length <= 70 ? 1.0 : 0.92))
            {
                if (i < 0) continue;
                if (i == 0) { shorter = true; continue; }
                if (Trimmed1(had) is { Length: > 8 } less && less.Length < had.Trim().Length) text = less;
            }

            // "shorter", and one of the two things it says is gone (12-28: "I've already tried resetting it")
            // an explanation with its points in a list is no message to somebody: made shorter, it says less (4B, 12-29: "shorter please" behind an example)
            if (_wrote is { } full9 && TextShorter.IsMatch(typed) && !TextChanges.IsMatch(typed) && SbListLine.Count(full9) < 2 && (TextLostPoint(full9, text) || !Regex.IsMatch(full9, "[?？]") && Regex.IsMatch(text, "[?？]")))
            {
                NoteMeant("the shorter one lost a point");
                if (Trimmed1(TextBareGreeting.Replace(full9, string.Empty)) is { Length: > 8 } less9 && less9.Length < full9.Trim().Length && !TextLostPoint(full9, less9)) text = char.ToUpperInvariant(less9[0]) + less9[1..];
                else if (i <= 0) continue;
            }

            // 「我可以改天补班」 is offered, and not asked for: 「可以改天补班吗」 (12-28)
            if (!AsksByForm(typed) && !TextAsksThem.IsMatch(typed) && (TextOffersZh.IsMatch(typed) && TextCanIZh.IsMatch(text) && !TextOffersZh.IsMatch(text) || TextOffersEn.IsMatch(typed) && TextCanIEn.IsMatch(text) && !TextOffersEn.IsMatch(text))) { NoteMeant("an offer became a question"); continue; }
            if (_wrote is { } same0 && TextTone.IsMatch(typed) && WorkNow.OneLine(text, 4000).Equals(WorkNow.OneLine(same0, 4000), StringComparison.Ordinal))
            {
                if (i < 0) continue;
                if (i == 0) { again = true; continue; }
                break;
            }

            // 「周二下午三点半的小组会」 for one from 15:00 to 16:00: an hour that nobody said and no line has (4B, 12-26)
            var hours = HoursOf(user[(user.IndexOf('\n') + 1)..] + "\n" + typed);
            if (hours.Count > 0 && HoursOf(text).Any(h => !hours.Contains(h))) continue;
            if (!mail && !MeantToTeacher.IsMatch(typed) && !MeantToTeacherZh.IsMatch(typed))
            {
                // a note for a roommate with "[time]" and "[your name]" in it
                var lines = text.Split('\n').Where(l => !Regex.IsMatch(l, @"\[[^\]\n]{1,24}\]")).ToList();
                if (lines.Count < text.Split('\n').Length && lines.Any(l => l.Trim().Length >= 8)) text = string.Join('\n', lines).Trim();
                text = Regex.Replace(text, @"^\s*(?:组里|小组|群里)\s*[，,：:]\s*", "大家好，");
            }

            var inText = NumbersIn(text);
            if (asked.Any(n => !inText.Contains(n) && !inText.Contains(n % 12) && n > 1) || Regex.Matches(text, @"\d{1,6}").Any(m => int.Parse(m.Value, CultureInfo.InvariantCulture) is var v && v > 3 && !known.Contains(v) && !known.Contains(v % 12))) continue;
            if (CurrentFrame is { } idle) idle.Idle++;
            var route = new RouteTrace("chat", "text", by, "", 0, [], by, false, false, null, null);
            Remember(typed, text, withOwnNotes: false);
            RecordRequest(typed, new Trace { Model = by }, text, route);
            _wrote = text;
            // what was heard is kept beside the model's own text: 「别写办签证，写家里有事」 is then changed in what was heard. Changed in the text itself, which had 办理签证, it lost its day and the leave that was asked for (12-28)
            _plainLetter = built is { } heard9 ? (heard9.Of, text, false) : null;
            return new ChatReply(text, WorkNow.Sends(typed) || text.Contains('[') ? [FrameMessages.T161(text.Contains('['))] : []) { ServedBy = by, Route = route };
        }

        // the model's own did not keep what was said ("add a smiley"): the program writes it (12-27)
        if (built is not null) return ToldBuilt(typed, built);
        // the one sentence that is new, written alone and put behind what stands there (12-27: "ask if tonight is ok" came back without the apology before it)
        if (_wrote is { Length: > 3 } base9 && TextLead.IsMatch(typed) && !TextShorter.IsMatch(typed) && !TextChanges.IsMatch(typed) && await OneMoreSentenceAsync(model, typed, base9, chinese, into, ct).ConfigureAwait(false) is { } more9)
        {
            if (CurrentFrame is { } idle9) idle9.Idle++;
            Remember(typed, more9.Text, withOwnNotes: false);
            var route9 = new RouteTrace("chat", "text", more9.By, "", 0, [], more9.By, false, false, null, null);
            RecordRequest(typed, new Trace { Model = more9.By }, more9.Text, route9);
            _wrote = more9.Text;
            return new ChatReply(more9.Text, WorkNow.Sends(typed) ? [FrameMessages.T161(false)] : []) { ServedBy = more9.By, Route = route9 };
        }

        if (spare9 is { } given9)
        {
            Remember(typed, given9.Text, withOwnNotes: false);
            _wrote = given9.Text;
            return new ChatReply(given9.Text, WorkNow.Sends(typed) ? [FrameMessages.T161(false)] : []) { ServedBy = given9.By, Route = new RouteTrace("chat", "text", given9.By, "", 0, [], given9.By, false, false, null, null) };
        }

        // a text was asked for, and none came that keeps what was said: left to the rules, 「给组员写句话 展示改十点了」 changed the calendar (12-27)
        using var inTongue9 = PromptLanguage.AnswerIn(chinese ? "zh" : AnswerLanguage.IsMalaySaid(typed) ? "ms" : "en");
        if (meant.Read.Kind != MeaningReader.Text || !(ReadsBeside ?? TrainedReader)) return null;
        // the model could not write it, and what is to be in it was read in full: it is said as plainly as that ("Write a message to the village head: we'll arrive late, around 9.30.")
        if (_wrote is null && meant.Read.Say is [{ } wanted] && TextPlainly.Match(wanted.Trim()) is { Success: true } plainly && plainly.Groups["t"].Value.Trim() is { Length: > 3 } content && TextHolds(typed, content, 0.5) && HoursOf(content).All(h => HoursOf(typed).Contains(h))
            && NumbersIn(content).All(n => n < 4 || NumbersIn(typed).Contains(n) || NumbersIn(typed).Contains(n % 12)) && AnswerLanguage.Of(content) == into)
        {
            var own = char.ToUpperInvariant(content[0]) + content[1..].TrimEnd('.', '。') + (into == "zh" ? "。" : ".");
            Log?.Invoke("a text: said as plainly as it was read");
            Remember(typed, own, withOwnNotes: false);
            _wrote = own;
            return FrameReply(own) with { Notes = WorkNow.Sends(typed) ? [FrameMessages.T161(false)] : [] };
        }

        return FrameReply(FrameMessages.T422());
    }

    private static readonly Regex
        TextGreetsAll = new(@"^(?:everyone|everybody|all|there|team|guys|folks|both|friends?|class|group|professor|prof|lecturer|teacher|tutor|sir|madam|doctor|dr|coach|boss|manager|mum|mom|mummy|dad|grandma|grandpa|aunt(?:ie)?|uncle|neighbou?rs?|clinic|landlord|landlady|librarian|mate|bro|sis|dude|fam|senior|captain|leader|to)$", Loose),
        TextNewOne = new(@"^\W*(?:(?:jk|lol|haha+|never\s*mind|nvm|no|ok(?:ay)?|anyway|now|next|then|算了|不用了|好了|开玩笑的?|哈哈+)[\s,.，。!！]*)+(?<w>(?:(?:can|could)\s+(?:you|u)\s+)?(?:please\s+)?(?:write|draft|make|send)\s+(?:me\s+)?(?:(?:a\s+)?(?:new|different|another)\s+(?:one|message|text|email|note)|one|a\s+(?:message|text|note))\s+(?:to|for|asking|saying|telling|that)\b.*|(?:再|另外?|重新)(?:帮我)?写(?:一?[条个段封份])?.{2,})$", Loose | RegexOptions.Singleline),
        TextOnlyAsks = new(@"^\W*(?:(?:那|好|行|可以|你)?(?:帮我|替我|给我)?(?:给(?:他|她|老师|导师|助教|\S{1,4}老师))?(?:写|发|编|拟)(?:一?[个条段封份]|一下)?(?:消息|短信|信息|邮件|微信)?(?:给|去|来)?(?:问问?|请教|跟|告诉|通知)?(?:一下)?(?:他|她|老师|导师|助教|\S{1,4}老师|组员|大家)?(?:一?(?:下|声))?(?:吧|呗)?|(?:can\s+(?:you|u)\s+)?(?:pls\s+|please\s+)?(?:help\s+me\s+)?(?:write|draft|send|make)\s+(?:me\s+)?(?:a\s+)?(?:message|text|email|mail|note|msg)\s+(?:to\s+)?(?:ask(?:ing)?|tell(?:ing)?|for|to)\s+(?:my\s+|the\s+)?[A-Za-z.]+(?:\s+[A-Za-z.]+)?)\W*$", Loose),
        TextThat = new(@"\bthat\s+(?=(?:i|im|we|you|he|she|they|the|my|our|there|it|its)\b|i['’]|\S+\s+(?:is|are|will|was|were|has|have|can|comes?)\b)", Loose),   // "tell the landlord that rent will come": it points at nothing
        TextFace = new(@"\b(?:smiley|emoji|smile|sticker|heart)s?\b|表情|笑脸|爱心|颜文字", Loose);

    /// <summary>What the student wanted to have in it is in it: the words, a face for "add a smiley", one more question for "ask if thats ok, dont just announce it".</summary>
    private static bool TextAdded(string text, string stood, string typed)
    {
        if (TextFace.IsMatch(typed)) return text.EnumerateRunes().Any(r => r.Value is >= 0x1F300 and <= 0x1FAFF or >= 0x2600 and <= 0x27BF) || Regex.IsMatch(text, @"[:;]-?[)D]|\^_?\^", Loose);
        if (Regex.IsMatch(typed, @"^\W*(?:and\s+|also\s+)?ask\b|^\W*(?:再|还|也|顺便|另外)?问", Loose) && text.Count(c => c is '?' or '？') > stood.Count(c => c is '?' or '？')) return true;
        var more = Regex.Replace(TextLead.Replace(typed, string.Empty), @"[,，]\s*(?:(?:do\s*n['’]?t|dont|not?|without)\b|别|不要|不用).*$", string.Empty, Loose);
        return TextHolds(text, more, 0.4);
    }

    /// <summary>The message the program wrote itself, with what it is made of: the next wish changes that.</summary>
    private (PlainText.Letter Of, string Text, bool Ours)? _plainLetter;

    /// <summary>What was read, as a message of the program's own words; null when a model has to write it, or when what was read is not what was typed.</summary>
    private (PlainText.Letter Of, string Text)? BuiltText(MeantTurn meant, string typed, string into)
    {
        if (meant.Read.Kind != MeaningReader.Text || into is not ("zh" or "en")) return null;
        // the wish came back empty (「别写去医院，写身体不舒服」): the student's own words are the wish, when a text stands there to be changed
        if (meant.Read.Say is not [{ } wanted])
        {
            if (_wrote is null || typed.Length is < 3 or > 60 || typed.Any(SearchTerms.IsCjk) != (into == "zh")) return null;
            wanted = (into == "zh" ? "改一下给他的消息：" : "Change the message to them: ") + typed.TrimEnd('.', '。', '!', '！') + (into == "zh" ? "。" : ".");
        }

        var stands = _plainLetter is { } last && _wrote == last.Text ? last.Of : _wrote is { } other && PlainText.Taken(other) is { } taken ? taken : null;
        if (PlainText.Of(wanted, _wrote is null ? null : stands) is not { } letter || letter.Chinese != (into == "zh")) return null;
        // the hours and the numbers are the student's
        var (said, new1) = (typed + (_wrote is { } had ? "\n" + had : string.Empty), string.Join(" ", letter.Says));
        if (HoursOf(new1).Any(h => !HoursOf(said).Contains(h)) || NumbersIn(new1).Any(n => n > 3 && !NumbersIn(said).Contains(n) && !NumbersIn(said).Contains(n % 12))) return null;
        if (WeekdaysIn(new1).Except(WeekdaysIn(said)).Any()) return null;
        var text = PlainText.Written(letter);
        return text == _wrote ? null : (letter, text);
    }

    // "msg to mei: physio runs till 5.30 so dinner at 6": the words behind the colon are for them, and no text that is to be worked over
    private static readonly Regex TextColon = new(@"^\W*(?:(?:please|pls|can\s+you|could\s+you)\s+)?(?:msg|message|text|reply|respond|write(?:\s+back)?|e-?mail|tell)\s+(?:(?:to|for)\s+)?(?!me\b|it\b|this\b|that\b)[\w'’ ]{2,28}?\s*[:：](?!\d\d)|^\W*(?:(?:帮我|麻烦你?|请|替我)\s*)*(?:告诉|转告|通知|回复?|发给|给|(?:跟|和)(?=[^：:，,\n]{1,10}(?:说|讲)))[^：:，,\n]{1,14}[：:](?!\d\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex TextNameFirst = new(@"^\W*(?:在)?(?:最)?(?:前面|开头|前头)?(?:再)?(?:加|写)(?:上|个|一个)?(?:称呼|抬头|名字|他的名字|她的名字)(?:在(?:最)?(?:前面|开头))?(?:吧|啊|呀)?\W*$|^\W*(?:please\s+|can\s+you\s+)?(?:add|put|start\s+with)\s+(?:a\s+|the\s+|his\s+|her\s+|their\s+)?(?:greeting|salutation|name)(?:\s+(?:at|in|on|to)\s+(?:the\s+)?(?:front|start|top|beginning))?\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
        TextWhom = new(@"(?:给|回复?)(?<n>[^，,。：:的\n]{1,8}?)(?:的(?:回复|消息|邮件|信|短信|话)|写|发|：|:)|(?:\bto|\bfor)\s+(?<n>(?!the\b|my\b|a\b)[A-Z][\w.'’]*(?:\s+[A-Z][\w.'’]*){0,2})", RegexOptions.CultureInvariant);

    /// <summary>A text the program changed by itself.</summary>
    private ChatReply ToldText(string typed, string text)
    {
        text = TextTidied(text);
        Log?.Invoke($"a text: changed by the program: {WorkNow.OneLine(text, 200)}");
        if (CurrentFrame is { } idle) idle.Idle++;
        Remember(typed, text, withOwnNotes: false);
        var route = new RouteTrace("chat", "text", null, "", 0, [], null, true, false, null, null);
        RecordRequest(typed, new Trace { Model = "program:text" }, text, route);
        (_wrote, _plainLetter) = (text, null);
        return new ChatReply(text, []) { ByProgram = true, Route = route };
    }

    private ChatReply ToldBuilt(string typed, (PlainText.Letter Of, string Text)? built)
    {
        var (of, text) = built!.Value;
        text = TextTidied(text);
        Log?.Invoke($"a text: written by the program from what was read: {WorkNow.OneLine(text, 200)}");
        if (CurrentFrame is { } idle) idle.Idle++;
        Remember(typed, text, withOwnNotes: false);
        var route = new RouteTrace("chat", "text", null, "", 0, [], null, true, false, null, null);
        RecordRequest(typed, new Trace { Model = "program:text" }, text, route);
        (_wrote, _plainLetter) = (text, (of, text, true));
        return new ChatReply(text, WorkNow.Sends(typed) ? [FrameMessages.T161(false)] : []) { ByProgram = true, Route = route };
    }

    private async Task<(string Text, string By)?> OneMoreSentenceAsync(IModelProvider model, string typed, string stands, bool chinese, string into, CancellationToken ct)
    {
        var wish = TextLead.Replace(typed, string.Empty).Trim().TrimEnd('。', '.', '！', '!');
        if (wish.Length < 2) return null;
        string? one = null;
        var by = "program:text";
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(20));
            var came = await ModelCalls.CompleteAsync(model, MeaningReader.Write(chinese && into == "zh", into == "zh" ? "Chinese" : into == "ms" ? "Malay (Bahasa Melayu, as used in Malaysia)" : "English"),
                (chinese ? $"上一段文字：{stands}\n学生现在说：{typed}\n只写要加在后面的那一句，别的都不要写。" : $"The last text: {stands}\nThe student now: {typed}\nWrite only the one sentence that comes behind it. Write nothing else."), ct: limit.Token).ConfigureAwait(false);
            by = came.ServedBy.Id;
            var text = (AgentProtocol.Parse(came.Text) is { Kind: AgentProtocol.Kind.Answer } parsed ? parsed.Text : came.Text).Replace("\r", string.Empty, StringComparison.Ordinal).Trim().Trim('"', '“', '”');
            if (text.StartsWith(stands.Trim(), StringComparison.Ordinal)) text = text[stands.Trim().Length..].Trim();
            Log?.Invoke("one more sentence: " + WorkNow.OneLine(text, 160));
            var said = stands + "\n" + typed;
            if (text.Length is > 3 and <= 220 && !text.Contains('\n') && !AnswerLanguage.Wrong(text, into, typed, typed) && !WorkNow.ClaimsSent(text) && !TextOfItself.IsMatch(text) && TextHolds(text, wish, 0.3) && !TextGreeted.IsMatch(text)
                && HoursOf(text).IsSubsetOf(HoursOf(said)) && NumbersIn(text).IsSubsetOf(NumbersIn(said)) && !(WeekdaysIn(text).Except(WeekdaysIn(said)).Any())) one = text;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            Log?.Invoke("one more sentence: " + ex.GetType().Name);
        }

        // 「说课时会补上」: the words themselves, where nobody is spoken of in the third person
        if (one is null && chinese && into == "zh" && !Regex.IsMatch(typed, "[他她它]|问|是不是|能不能|行不行") && TextSays.IsMatch(typed)) one = wish;
        if (one is null) return null;
        if (!".!?。！？".Contains(one[^1])) one += into == "zh" ? "。" : ".";
        // a mail ends with its thanks and a name: the sentence goes before them
        var old = stands.TrimEnd();
        var end = TextCloses.Match(old);
        if (end is { Success: true, Index: > 0 }) return (old[..end.Index].TrimEnd() + (into == "zh" ? string.Empty : " ") + one + "\n\n" + old[end.Index..].TrimStart(), by);
        if (!".!?。！？".Contains(old[^1])) old += into == "zh" ? "。" : ".";
        return (old + (into == "zh" ? string.Empty : " ") + one, by);
    }

    /// <summary>How much of what was said is in a text: words of three letters and more, or single Chinese characters.</summary>
    private static readonly Regex TextPlainly = new(@"^(?:write|send|draft|text|tell|reply|answer|post|leave)\b[^:]{2,60}:\s*(?<t>.+)$|^(?:给|写|回|发)[^：:]{1,24}[：:]\s*(?<t>.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool TextHolds(string text, string said, double share)
    {
        var chinese = said.Any(SearchTerms.IsCjk);
        var words = chinese ? [.. said.Where(c => SearchTerms.IsCjk(c) && !"的了是在和跟也就都还会要我你他她它们说问给把吧呢吗啊这那".Contains(c)).Select(c => c.ToString()).Distinct()]
            : Regex.Matches(said, "[A-Za-z]{3,}").Select(m => m.Value.ToLowerInvariant()).Where(w => w is not ("the" or "and" or "that" or "for" or "are" or "you" or "she" or "her" or "him" or "his" or "they" or "them" or "will" or "with" or "has" or "have" or "was" or "but" or "its" or "say" or "ask" or "tell" or "also" or "can")).Distinct().ToList();
        return words.Count == 0 || words.Count(w => text.Contains(chinese || w.Length < 6 ? w : w[..^2], StringComparison.OrdinalIgnoreCase)) >= share * words.Count;
    }

    private static readonly Regex
        TextLead = new(@"^\W*(?:(?:and|also|oh)\s+)?(?:add(?:\s+(?:that|in|a\s+line))?|say(?:\s+that)?|tell\s+(?:him|her|them|\w+)(?:\s+that)?|mention(?:\s+that)?|ask(?:\s+(?:him|her|them))?(?=\s+(?:if|whether|when|where|what|how)\b)|put\s+in(?:\s+that)?)\s+|^\W*(?:再|还|也|顺便|另外)?(?:加(?:上|一句|句)?|说(?:一下|一声|清楚)?|告诉(?:他|她|他们|她们|大家)|写上|提(?:一下|一句)|问(?:一下|问)?(?:他|她|他们|她们)?)[：:，,]?", Loose),
        TextSays = new(@"^\W*(?:再|还|也|顺便|另外)?(?:加(?:上|一句|句)?|说|写上)", Loose),
        TextGreeted = new(@"^\s*(?:hi|hello|hey|dear)\s+(?<n>[A-Z][a-z]{1,20})\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase),
        TextCloses = new(@"\n+\s*(?:(?:best|kind|warm)?\s*(?:regards|wishes)|thanks?(?:\s+(?:you|again|a\s+lot|so\s+much))?|sincerely|yours|cheers|谢谢[^\n]{0,8}|祝[^\n]{1,10}|此致)[^\n]{0,30}(?:\n[^\n]{0,40}){0,3}\s*$", Loose);

    /// <summary>The hours in a text, morning and afternoon taken as one: 15:00, 「三点」 and "3 pm" are the same.</summary>
    private static HashSet<int> HoursOf(string text) =>
        [.. IntentFrame.AllTimes(text).SelectMany(t => new[] { t.Start, t.EndAssumed ? null : t.End }).OfType<string>().Concat(Regex.Matches(text, @"(?<!\d)\d{1,2}:\d{2}(?!\d)").Select(m => m.Value))
            .Select(h => h.Split(':') is [var a, var b] && int.TryParse(a, out var hour) && int.TryParse(b, out var min) ? hour % 12 * 60 + min : -1).Where(v => v >= 0)];

    /// <summary>"make it sound less bossy", 「语气别那么硬」: the same text again is no answer to it.</summary>
    /// <summary>What a tone means in words: 「别那么硬」 alone came back with the same text twice (4B, 12-26).</summary>
    private static string? ToneMeans(string typed, bool chinese)
    {
        if (Regex.IsMatch(typed, @"别那么(?:硬|凶|冲)|没那么(?:硬|凶)|委婉|温柔|软|客气|礼貌|友好|\b(?:soft|nice|polite|friendl|warm|gentl|less\s+(?:bossy|rude|harsh|stiff)|bossy|rude|harsh)", Loose)) return chinese ? "（也就是用请人帮忙、商量的口气，比如用上「麻烦」「可以的话」「辛苦啦」。）" : "(That is: ask instead of telling, with words like \"could you\", \"if you can\", \"thanks a lot\".)";
        if (Regex.IsMatch(typed, @"正式|\bformal(?:ly)?\b", Loose) && !Regex.IsMatch(typed, @"别那么|没那么|不要太|\b(?:less|not|too|informal)\b", Loose)) return chinese ? "（也就是用书面、正式的说法，用「您」。）" : "(That is: full sentences, no short forms, a formal greeting and ending.)";
        if (Regex.IsMatch(typed, @"随意|轻松|口语|活泼|别那么正式|没那么正式|\b(?:casual|informal|less\s+formal|loosen|relaxed|stiff)", Loose)) return chinese ? "（也就是像跟朋友聊天那样说，短一点，可以用「啦」「哈」。）" : "(That is: the way one talks to a friend, short, with short forms.)";
        return null;
    }

    private static readonly Regex TextAtLength = new(@"\b(?:paragraph|essay|report|summary|article|speech|script|poem|\d+\s*words|long(?:er)?|detailed|cover\s+letter|cv|resume)\b|一段|作文|文章|[一两三]篇|\d+\s*字|详细|长一[点些]|演讲|稿子|简历|诗", Loose);
    private static readonly Regex TextTone = new(@"\b(?:less|more|softer|nicer|polite(?:ly|r)?|formal(?:ly)?|informal|casual|friendl(?:y|ier)|warmer|rewrite|rephrase|reword|tone|simpler|better|bossy|rude|harsh)\b|语气|口气|客气|礼貌|正式|随意|委婉|硬|温柔|友好|换个说法|重写|改写|润色|好听|别那么|没那么", Loose);

    private static readonly Regex TextShorter = new(@"\b(?:shorter|short|brief(?:er)?|less\s+words|cut\s+it|too\s+long|concise)\b|短|简短|精简|简洁|太长|少一点|少点", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex TextOutZh = new(@"^(?:那|但|就|还是|算了|哦|嗯|[，,\s])*(?:先|就|请)?(?:别|不要|不用|甭)(?:再|去)?(?:说|写|提|讲)(?:到|起)?(?<x>[^，,。\s]{1,20}?)(?:的?(?:那个|这个|那件|这件)?(?:事情?|理由|原因|部分|那句|那段|这句|这段))?(?:了|吧|啦)*[。！!]*$|^(?:那|但|就|还是|算了|哦|嗯|[，,\s])*(?<x>[^，,。\s]{0,16}?)(?:的?(?:那个|这个|那件|这件)?(?:事情?|理由|原因|部分|那句|那段|这句|这段))?(?:就|还是|先|也)?(?:别|不要|不用|甭)(?:再|去)?(?:说|写|提|讲)(?:了|吧|啦)*[。！!]*$|^(?:把)?(?<x>[^，,。\s]{0,16}?)(?:的?(?:那个|这个)?(?:理由|原因|部分|那句|那段|这句|这段))(?:话)?(?:给)?(?:去掉|删掉|删了|删去|拿掉)(?:吧)?[。！!]*$", RegexOptions.CultureInvariant),
        TextOutEn = new(@"^\W*(?:(?:actually|ok(?:ay)?|hmm|and|but|please|pls|also)\W+)*(?:(?:don['’]?t|do\s+not|no\s+need\s+to)\s+(?:mention|say|bring\s+up|include|write|tell\s+(?:him|her|them))\s+(?:about\s+)?(?<x>[^,;]{2,60}?)|(?:leave|take|cut)\s+(?:out\s+(?<x>[^,;]{2,60}?)|(?<x>[^,;]{2,60}?)\s+out)|(?:remove|drop|delete|skip)\s+(?<x>[^,;]{2,60}?))(?:\s+(?:please|pls|then|though|actually))?\W*$", Loose),
        TextReasonOnly = new(@"^(?:the\s+)?(?:reason|excuse|why|because)(?:\s+(?:why|part|bit))?$|^(?:(?:那个|这个)?(?:理由|原因|借口))?$", Loose),
        TextPartZh = new(@"[^，。；！？\n]+[，。；！？]*\n*", RegexOptions.CultureInvariant),
        TextPartEn = new(@"(?:(?!\s+(?:because|since|as\s+i|due\s+to|cos|cuz)\b)[^,.;!?\n]|(?<=\d)[.,](?=\d))+[,.;!?]*\n*|\s+(?:because|since|as\s+i|due\s+to|cos|cuz)\b(?:[^,.;!?\n]|(?<=\d)[.,](?=\d))*[,.;!?]*\n*", Loose),
        TextGreetingPart = new(@"^\s*(?:hi|hello|hey|dear|good\s+(?:morning|afternoon|evening))\b|(?:您好|你好|大家好)|^\s*(?:thank|thanks|best|sorry|regards|cheers)\b[^.]{0,20}[,.!]?\s*$|^\s*(?:不好意思|对不起|抱歉|谢谢|麻烦您?了?|辛苦了?)[^，。]{0,4}[，。！]*\s*$", Loose),
        TextDayOnly = new(@"^(?:monday|tuesday|wednesday|thursday|friday|saturday|sunday|mon|tues?|wed|thurs?|fri|sat|sun|yesterday|today|tomorrow|the\s+date|昨天|今天|明天|后天|前天)$", Loose),
        TextNameFirstPart = new(@"^\s*(?![^，,]*(?:[我不没了有会要能可\d]|周|点|号|\bi\b|\bwe\b))[^，。,.\s]{1,8}[，,]\s*$", Loose),
        TextBareGreeting = new(@"^\s*(?:(?:hi|hello|hey|dear)\b[^,.!\n]{0,30}[,.!]\s*|[^，。\n]{0,8}(?:您好|你好)[，。！]\s*)", Loose),
        TextOffersZh = new(@"我(?:也|还|们)?(?:可以|能|会|愿意)(?!不)", RegexOptions.CultureInvariant), TextOffersEn = new(@"\b(?:i|we)(?:\s+(?:can|could|will|would\s+be\s+happy\s+to|am\s+happy\s+to)|['’]ll)\b(?!\s+i\b)", Loose),
        TextCanIZh = new(@"(?:可以|能|能不能|可不可以|能否)[^。？?！，]{1,14}(?:吗|呢|？|\?)", RegexOptions.CultureInvariant), TextCanIEn = new(@"\b(?:can|could|may)\s+i\b[^.?!]*\?", Loose),
        TextAsksThem = new(@"问|能不能|可不可以|\b(?:ask|whether|if\s+i)\b", Loose),
        TextSmallWords = new(@"^(?:hello|dear|would|could|please|have|been|since|with|that|this|your|just|also|really|very|there|will|they|them|what|when|from|about|sorry|thanks|thank|know|like|want|need|already|today|tomorrow|everyone|professor|sincerely|regards|best)$", Loose);

    private static string TextSpelled(string wish) => Regex.Replace(Regex.Replace(wish, @"\bim\b", "i'm", Loose), @"\b(i|they|we|you)ve\b", "$1've", Loose);

    private static bool TextOfOther(string text) => Regex.IsMatch(text, @"^\W*you\s*(?:['’]re|are)\b", Loose) && !Regex.IsMatch(text, @"\bI\b");

    private static readonly Regex TextSaysI = new(@"\bi\b|\bi['’]|\b(?:me|mine|myself)\b", Loose);

    private static readonly Regex TextOfMyself = new(@"\bi\s*(?:['’]?m|am)\b", Loose),
        TextSmallDay = new(@"\b(?:monday|tuesday|wednesday|thursday|friday|saturday|sunday|january|february|april|june|july|august|september|october|november|december)(?=s?\b)", RegexOptions.CultureInvariant),
        TextTwiceHello = new(@"(您好|你好)([，,！!])\s*(?:您好|你好)[，,！!]\s*", RegexOptions.CultureInvariant),
        TextFamilyHello = new(@"^(\s*)(老?妈妈?|老?爸爸?|姐姐?|哥哥?|弟弟?|妹妹?|爷爷|奶奶|外婆|外公)(?:你好|您好)([，,！!])", RegexOptions.CultureInvariant);

    /// <summary>Names of days and months as they are written, one greeting and not two, and no 「妈你好」.</summary>
    private static string TextTidied(string text) => TextWhichOne.Replace(TextTidied1(text), m => m.Groups["a"].Value + "____（" + m.Groups["k"].Value switch { "课" or "门课" or "一门课" => "课号或课名", "班" or "个班" => "班级", "专业" or "个专业" => "专业", "年级" => "年级", _ => "系别" } + "）的");

    /// <summary>「我是哪门课的学生」, written as it was wished: what is not known is left blank (12-28).</summary>
    private static readonly Regex TextMyCourse = new("(?<z>我是)(?:哪一?门课|什么课|哪个课|哪一?科)的|\\b(?:which|what)\\s+(?:course|class|module|subject)\\s+(?:i['’]?m|i\\s+am)(?:\\s+(?<p>in|from|taking))?(?=\\W*$|\\s)|\\b(?<r>in|from)\\s+(?:which|what)\\s+(?:course|class|module|subject)\\s+(?:i['’]?m|i\\s+am)(?=\\W*$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex TextWhichOne = new("(?<a>我是)(?:哪一?|什么|几)(?<k>门课|课|个班|班|个专业|专业|年级|个系|系)的(?=学生|[，。]|$)", RegexOptions.CultureInvariant);

    private static string TextTidied1(string text) => TextToRole.Replace(TextHelloBoth.Replace(TextFamilyHello.Replace(TextTwiceHello.Replace(TextSmallDay.Replace(text, m => char.ToUpperInvariant(m.Value[0]) + m.Value[1..]), "$1$2"), "$1$2$3"), string.Empty), "Hi, ");

    // 「您好，面试官您好，」 greets twice, and "The choir leader, I can't make it" calls nobody (12-28)
    private static readonly Regex TextHelloBoth = new(@"^\s*(?:您好|你好)[，,！!]\s*(?=[^，,。！!\n]{1,10}(?:您好|你好)[，,！!])", RegexOptions.CultureInvariant),
        TextToRole = new(@"^\s*(?:To\s+)?[Tt]he\s+[a-z]+(?:\s+[a-z]+){0,2},\s+(?=(?:I|we|We|sorry|Sorry|can|could|just)\b)", RegexOptions.CultureInvariant);

    /// <summary>The text without the part that holds what is not to be said; null when no part does, or when nothing would be left.</summary>
    private static string? TextWithout(string text, string wish)
    {
        var zh = text.Any(SearchTerms.IsCjk);
        if (wish.Length > 70 || wish.Any(SearchTerms.IsCjk) != zh || (zh ? TextOutZh : TextOutEn).Match(wish.Trim()) is not { Success: true } m) return null;
        var x = Regex.Replace(m.Groups["x"].Value.Trim(), zh ? "^(?:关于|因为|我)|的$" : @"^(?:(?:the|my|that)\s+)?(?:part|bit|line|reason|thing)\s+(?:about|with|on|that)\s+|^(?:the|my|a|an|that|about)\s+", string.Empty, Loose).Trim();
        var reason = TextReasonOnly.IsMatch(x);
        if (!reason && x.Length < 2 && !(zh && x.Length == 1 && Regex.IsMatch(wish, Regex.Escape(x) + "的?(?:事|那个|这个|理由|原因|部分|那句|那段)"))) return null;
        // "dont mention friday", 「别提周五」: only the words of the day go, and what was said of it stays
        if ((RelativeDates.WeekdayNamed(x) is not null || TextDayOnly.IsMatch(x)) && Regex.Escape(x) is var day8)
        {
            if (Regex.IsMatch(wish, @"\b(?:skip|drop|delete|remove|cut)\b", Loose)) return null;   // "skip wednesday": a day of the calendar
            var bare8 = zh ? Regex.Replace(text, $"(?:从|自从|到)?{day8}(?:(?:放|开始|起)?到(?:现在|今天)|(?:早上|上午|中午|下午|晚上)|起|开始|那天|就)?", string.Empty, Loose)
                : Regex.Replace(text, $@"\s+(?:(?:since|on|from|by|until|till|for|this|next|last)\s+)*{day8}(?:\s+(?:morning|afternoon|evening|night))?\b", string.Empty, Loose);
            return bare8 != text && bare8.Trim().Length > 6 ? bare8.Trim() : null;
        }

        var parts = (zh ? TextPartZh : TextPartEn).Matches(text.Replace("\r", string.Empty, StringComparison.Ordinal)).Select(p => p.Value).ToList();
        if (string.Concat(parts) != text.Replace("\r", string.Empty, StringComparison.Ordinal)) return null;
        var words = zh ? [] : Regex.Matches(x, @"[a-z']{4,}", Loose).Select(w => w.Value.ToLowerInvariant()).Where(w => !TextSmallWords.IsMatch(w)).Select(w => w[..Math.Min(w.Length, 5)]).ToList();
        bool Greets(string part, int i) => TextGreetingPart.IsMatch(part) || i == 0 && TextNameFirstPart.IsMatch(part);
        bool Holds(string part) => reason ? Regex.IsMatch(part, @"^\s*(?:因为|由于)|^\s*(?:because|since|as\s+i|due\s+to|cos|cuz)\b|^\s*(?:我)?(?:今天|昨天|这两天|周.)?(?:生?病了?|不舒服|发烧了?|感冒了?|(?:家里)?有[点急]?事)\s*[，,。]|^\s*i\s*(?:['’]?m|am|was|['’]?ve\s+been|have\s+been)\s+(?:ill|sick|unwell|not\s+well|not\s+feeling\s+well)\b[^,.]{0,24}[.,]", Loose)
            : part.Contains(x, StringComparison.OrdinalIgnoreCase) || (zh ? Enumerable.Range(0, Math.Max(0, x.Length - 1)).Any(i => part.Contains(x.Substring(i, 2), StringComparison.Ordinal) && !Regex.IsMatch(x.Substring(i, 2), "[的了我你是个]")) : words.Count > 0 && words.All(w => part.Contains(w, StringComparison.OrdinalIgnoreCase)));
        var gone = parts.Select((p, i) => (p, i)).Where(p => !Greets(p.p, p.i) && Holds(p.p)).Select(p => p.i).ToList();
        if (gone.Count == 0 || !parts.Select((p, i) => (p, i)).Any(p => !gone.Contains(p.i) && p.p.Trim().Length > 4 && !Greets(p.p, p.i))) return null;
        // its day or its number stands nowhere else: more than the reason would go
        var rest = string.Concat(parts.Where((_, i) => !gone.Contains(i)));
        if (gone.Any(i => Regex.Matches(parts[i], @"\d+").Any(n => !rest.Contains(n.Value, StringComparison.Ordinal)) || WeekdaysIn(parts[i]).Except(WeekdaysIn(rest)).Any())) return null;
        // the mark that ended the part that is gone ends the one before it
        foreach (var i in gone.OrderByDescending(i => i))
        {
            var end = Regex.Match(parts[i], @"[，。；！？,.;!?]*\n*$").Value;
            parts.RemoveAt(i);
            if (i > 0 && !parts[i - 1].EndsWith('\n') && !Greets(parts[i - 1], i - 1) && Regex.IsMatch(end, "[。！？.!?\n]")) parts[i - 1] = Regex.Replace(parts[i - 1].TrimEnd(), "[，；,;]+$", string.Empty) is var kept && Regex.IsMatch(kept, "[。！？.!?]$") ? kept + end.TrimStart('。', '.', '!', '?', '！', '？') : kept + end;
        }

        var left = Regex.Replace(string.Concat(parts).Trim(), @"\n[ \t]+", "\n");
        return left.Length > 4 && left != text.Trim() ? char.ToUpperInvariant(left[0]) + left[1..] : null;
    }

    /// <summary>One of the things a text says is in the shorter one no more. Greetings and thanks do not count.</summary>
    private static bool TextLostPoint(string full, string shorter)
    {
        var zh = full.Any(SearchTerms.IsCjk);
        if (shorter.Any(SearchTerms.IsCjk) != zh) return false;
        foreach (var part in Regex.Split(full, zh ? "[，。；！？\n]+" : @"[.;!?\n]+(?=\s|$)").Select(p => p.Trim()).Where(p => p.Length > 3 && !TextGreetingPart.IsMatch(p + (zh ? "，" : "."))))
        {
            if (zh)
            {
                var pairs = Enumerable.Range(0, part.Length - 1).Select(i => part.Substring(i, 2)).Where(p => p.All(SearchTerms.IsCjk) && !Regex.IsMatch(p, "[的了我你您是个吗请会能可以在有]")).ToList();
                if (pairs.Count > 1 && !pairs.Any(p => shorter.Contains(p, StringComparison.Ordinal))) return true;
            }
            else
            {
                var words = Regex.Matches(part, @"(?<!['’])\b[a-z]{4,}\b(?!['’])", Loose).Select(w => w.Value.ToLowerInvariant()).Where(w => !TextSmallWords.IsMatch(w)).Select(w => w[..Math.Min(w.Length, 5)]).Concat(Regex.Matches(part, @"\d+").Select(n => n.Value)).ToList();
                if (words.Count > 0 && !words.Any(w => shorter.Contains(w, StringComparison.OrdinalIgnoreCase))) return true;
            }
        }

        return false;
    }

    /// <summary>A letter without its courtesies: "I hope you are well.", "Thank you for your time.", 「您好！」.</summary>
    private static string Trimmed1(string text) => Regex.Replace(Regex.Replace(text.Replace("\r", string.Empty, StringComparison.Ordinal),
        @"(?mi)(?:^|(?<=[.!?。！]\s?))[ \t]*(?:i\s+hope\s+(?:you|this)[^.!?\n]*[.!?]|thank\s+you\s+(?:for|very|so)[^.!?\n]*[.!?]|您好[！!。，,]?|(?:非常|十分)?(?:感谢|谢谢)(?:您|老师)?(?:的)?[^。！\n]{0,12}[。！!]|祝[^。！\n]{0,12}[。！!]?)[ \t]*", string.Empty), @"\n{3,}", "\n\n").Trim();

    private static readonly Regex TextGreets = new(@"^\s*(?:(?:subject|主题)\s*[:：][^\n]*\n+\s*)?(?:(?:dear|hi|hello|hey|good\s+(?:morning|afternoon|evening|day)|dr|prof(?:essor)?|mr|ms|mrs|assalam\w*|salam)\b|[^\n，,。]{0,10}(?:老师|教授|您好|你好|导师|老板|经理|主任|助教))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex TextTongue = new(@"英文|英语|中文|华文|汉语|马来|\b(?:english|chinese|mandarin|malay|bahasa|bm)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static HashSet<DayOfWeek> WeekdaysIn(string text) =>
        [.. Regex.Matches(text, @"(?:周|星期|礼拜)(?<z>[一二三四五六日天])(?!之后)|\b(?<e>mon|tues|wednes|thurs|fri|satur|sun)day\b|\b(?<e>mon|tue|wed|thu|fri|sat|sun)\b(?=\s+\d)|\b(?<m>isnin|selasa|rabu|khamis|jumaat|sabtu|ahad)\b", RegexOptions.IgnoreCase)
            .Select(m => m.Groups["z"].Success ? (DayOfWeek)("日一二三四五六天".IndexOf(m.Groups["z"].Value[0]) % 7)
                : m.Groups["m"].Success ? (DayOfWeek)((Array.IndexOf(new[] { "ahad", "isnin", "selasa", "rabu", "khamis", "jumaat", "sabtu" }, m.Groups["m"].Value.ToLowerInvariant())))
                : (DayOfWeek)Array.IndexOf(new[] { "su", "mo", "tu", "we", "th", "fr", "sa" }, m.Groups["e"].Value[..2].ToLowerInvariant()))];

    private static readonly Regex TextOfItself = new(@"\b(?:(?:ready|happy|here|glad)\s+to\s+help\s+you\s+(?:write|draft|with)|help\s+you\s+(?:write|draft|word)\s+(?:the|a|this|your)|as\s+an\s+ai\b|here(?:['’]s|\s+is)\s+(?:the|a|your)\s+(?:message|draft|text|email|mail|note)|could\s+you\s+(?:please\s+)?(?:confirm|provide|tell\s+me|share)\s+(?:the|which|what|more)\s+(?:specific|exact|details?|name|course|file))|我(?:可以|来|能)?(?:帮|替)你(?:写|起草|拟)|(?:请|麻烦)(?:先)?(?:提供|告诉我|补充)(?:一下)?(?:具体|更多|收件|详细)|以下是(?:给|为|草稿|消息|邮件)|作为(?:一个)?(?:AI|人工智能|助手)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex MeantBlankTopic = new(@"\[(?:the\s+|your\s+)?(?:topic|subject|reason|matter|content|message|issue|purpose|question|details?)\b[^\]]*\]|\[(?:主题|事由|原因|内容|事情|问题)[^\]]*\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // "ya write one", "ok write it for me", 「那你帮我写一个」
    private static readonly Regex MeantShortWish = new(@"^\W*(?:(?:ya|yes|yeah|yep|ok(?:ay)?|sure|please|pls|then|so|and|alright|好的?|行|嗯|那|可以|要)[,，\s]*)*(?:(?:can|could|would)\s+(?:you|u)\s+)?(?:please\s+|help\s+me\s+)?(?:(?:write|draft|make|send)\s+(?:me\s+)?(?:one|it|that|this|something|a\s+(?:message|text|note|msg))(?:\s+for\s+me)?|(?:你)?(?:帮我|替我|给我)?(?:写|发|拟|编)(?:一?[个条段封句]|一下|吧)?(?:吧|呗)?)\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex OwnPieces = new(@"(?<=[。！？!?])(?![。！？!?""”’）)])|(?<=[a-z\d)""”]\.)(?=\s+[A-Z])", RegexOptions.CultureInvariant);
}
