using System.Globalization;
using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>
/// The first step of a turn when the model on this computer is good enough for it: the model writes down what the sentence means, as plain sentences that need nothing of the talk before
/// (<see cref="MeaningReader"/>). The program checks them against the student's own words and against what is there, and carries them out with the rules it has: it takes the days and hours, works
/// out, writes and answers. What does not pass the checks is read the way it was read before.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>Billions of parameters. Of 170 sentences nobody had seen a 4B understood 83 %, a 2B 59 % and the 3B of the generation before 50 % (12-26).</summary>
    public double UnderstandsFrom { get; set; } = 3.5;

    /// <summary>What this turn's sentence means, while its plain sentences are carried out.</summary>
    /// <param name="Typed">The words just as they were typed.</param>
    /// <param name="Orders">These words themselves order a change; only then is it written at once.</param>
    private sealed record MeantTurn(Meaning Read, string Typed, bool Orders);

    private MeantTurn? _meant;

    /// <summary>The time the first step gets. Without a graphics card a sentence takes the built-in 2B up to 5 seconds and the 4B up to 11 (12-26), and its instruction may still be on its way.</summary>
    public TimeSpan MeaningLimit { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary>How often in a row the first step ran out of time, and when: after two it rests for three minutes. A page of the guide that came too late does not switch it off (12-26).</summary>
    private int _meantLate;
    private DateTime _meantLateAt;

    private bool CanAskMeaning => ClassifyByModel && (_meantLate < 2 || DateTime.UtcNow - _meantLateAt > TimeSpan.FromMinutes(3)) && OnDevice.Reasoning(Models) is IConstrainedModelProvider;

    private bool CanUnderstand => FormFirst && CanAskMeaning && OnDevice.Reasoning(Models) is { } model && (TrainedReader || !OnDevice.IsUnder(model, UnderstandsFrom));

    /// <summary>The model on this computer is the one trained for this step.</summary>
    private bool TrainedReader => (OnDevice.Reasoning(Models) is FallbackModelProvider chain ? chain.Primary : OnDevice.Reasoning(Models)) is IConstrainedModelProvider { HasReader: true };


    private ConstrainedOutput MeaningForm => TrainedReader ? MeaningReader.ReaderOutput : MeaningReader.Output;

    private string MeaningSystem(bool chinese) => TrainedReader ? MeaningReader.TrainedSystem : MeaningReader.System(chinese);

    private string MeaningExamples(bool chinese, string typed, string? answer) => TrainedReader ? string.Empty : ExampleBook.For(chinese, typed, answer, _meantNames, Examples);

    private bool MeantIs(string kind) => _meant is { } m && m.Read.Kind == kind;

    private void NoteMeant(string what)
    {
        if (!_mute) Log?.Invoke("meaning: " + what);
    }

    // a check that is made only to see whether the reading would stand it writes no notes (Doubt.cs)
    private bool _mute;

    /// <summary>A thing the sentence can be about, as the model is shown it.</summary>
    private sealed record MeaningLine(string Name, string Text, DateTime? Day, TimeOnly? Start, TimeOnly? End, bool Card, bool Due = false, bool TaskCard = false);

    /// <summary>Which sentences are read this way: not a button's words, not a bare answer to the program's own question, not a pasted text, not what belongs to a picture or a list of mails.</summary>
    /// <summary>Only for trials: the first sentence of a talk is read by the model as well, before the rules (the older talks: 78 % this way, 93 % with the rules first).</summary>
    /// <summary>How many solved examples stand in front of a sentence that a model reads (<see cref="ExampleBook"/>).</summary>
    public int Examples { get; set; } = 5;

    private bool MeaningWanted(string said)
    {
        if (_meant is not null || !CanUnderstand || said.Length > 260 || said.Length < 2 && !(said.Length == 1 && char.IsAsciiDigit(said[0]) && TrainedReader && _leanedOn is { } told1 && _turnNo - told1.Turn <= 1) || said.Contains('\n') || said.StartsWith('/')) return false;
        if (Pressed(said) is not null || Answered(said) is not null || _olderActions.Any(a => string.Equals(a.Label, said, StringComparison.Ordinal))) return false;
        if (SplitAttached(said) is not null || WorkNow.BringsText(said) && !SeSeveral(said) && !(NwReader && said.Length <= 160 && PkNotesIt.IsMatch(said)) && !(NwReader && said.Length <= 160 && TextColon.IsMatch(said)) && !LabelOnly(said) && !(NwReader && said.Length <= 160 && !WorkNow.NamesRewrite(said) && (NwLabelToDo.IsMatch(said) || NwLabel.IsMatch(said) && !WorkNow.BringsText(NwLabel.Replace(said, string.Empty)))) && !((ReadsBeside ?? TrainedReader) && QuotesAName(said)) && !(said.Length <= 160 && MeantToTeacherWith.IsMatch(said)) || AnswerLanguage.IsMalaySaid(said) || LocalMalay.Everyday(said) is not null) return false;
        // "advisor email me, thurs or next tue", 「教务的话我一个字都不敢信」: only what is asked of the mails belongs to the rules, when a trained reader is there (12-27)
        if (MailQuestion.NamesMail(said) && (AsksByForm(said) || !ApWaitsMail.IsMatch(said)) && !MeantWritesMail.IsMatch(said) && (!(ReadsBeside ?? TrainedReader) || AsksByForm(said) || MeantOfMails.IsMatch(said)) || _mailListed is { Idle: 0 } || AsksAboutLastPicture(said)) return false;
        var open = CurrentFrame;
        if (open is { Waiting: not "none" } && (MeantNoDue.IsMatch(said) || MeantSkips.IsMatch(said)) || MeantRuled.IsMatch(said) && !MeantNotForRules.IsMatch(said) || HowBack.IsMatch(said) || StagedTruth.AsksIfUndone(said) || StagedTruth.AsksTheWay(said) && SaysBack.IsMatch(said)) return false;
        // "What should I call it?", "What time?": the answer is the rules' (a name, an hour, a day, a length, who comes along, where); a remark in between, or a question, is not (12-26, the older talks with the 4B)
        if (open is { Waiting: not "none" } asksNow && !AsksByForm(said) && !said.EndsWith('?') && !said.EndsWith('？') && said.Length <= 60
            && (asksNow.Waiting == "title" ? !MeantStillZh.IsMatch(said) && !MeantDoesIt.IsMatch(said) && !MeantPraises.IsMatch(said)
                : (SaysWhen(said) || HourSaid.IsMatch(said) || BareHourIn(said) is not null || MinutesSaid(said) is not null && asksNow.Waiting is not ("past" or "passed") || MeantOnlyWith.IsMatch(said) || MeantOnlyPlace.IsMatch(said) || MeantBarePlace.IsMatch(said))
                    && !UnreadNumber(said) && !PutsDownAnother(said, asksNow.Title))) return false;
        return !(ThanksAlone.IsMatch(said) || RefusesOnly(said) || AgreesOnly.IsMatch(said) || CancelAlone.IsMatch(said) || OnlyValue(open, said) is not null || SaysNo(open, said) || OnlyRemind(open, said) || ClosesOnly(said, _wrote) is not null);
    }

    /// <summary>"only one? leave it la": the question is an echo, and what is said comes behind it (12-27).</summary>
    // "idk where to start", 「不知道从哪下手」: a sigh, and no question, when the reader hears it as talk (12-28)
    private static readonly Regex MeantNoIdea = new(@"^\W*(?:(?:honestly|ugh|man|and|but|so|i)\W+)*(?:idk|dunno|do\s*n['’]?t\s+(?:even\s+|really\s+)?know|have\s+no\s+(?:idea|clue)|no\s+(?:idea|clue)|not\s+sure)\s+(?:where\s+to\s+(?:start|begin)|what\s+to\s+do|what\s+i['’]?m\s+doing|how\s+(?:i['’]?m\s+(?:going\s+to|gonna)|i['’]?ll|to)\s+(?:cope|manage|survive|do\s+(?:this|it\s+all)|get\s+through|finish|catch\s+up|even\s+start|make\s+it))\b[^?]*$|^(?:我|真的|真|都|也|完全|[，,\s])*不知道(?:该|要|应该)?(?:从哪(?:里|儿)?(?:开始|下手|做起)|怎么办|咋办|咋整|怎么开始|干(?:嘛|什么|啥)(?:好)?)(?:了|啊|好)?[。.！!~～\s]*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool AsksInTheEnd(string said) => said.LastIndexOfAny(['?', '？']) is >= 0 and <= 30 and var mark && said[(mark + 1)..].Trim() is { } behind && (behind.Any(SearchTerms.IsCjk) ? behind.Length > 2 : behind.Split(' ').Length > 1) ? AsksByForm(behind) : AsksByForm(said);

    /// <summary>"and remind me to return the drill by monday", while the last day of another task is asked for: a thing of its own, and its day is no answer (12-27: the first one got the Monday).</summary>
    private static bool PutsDownAnother(string said, string open) =>
        MeantOwnThing.Match(said) is { Success: true } own && own.Groups["x"].Value is { Length: > 2 } its && !its.Contains(open, StringComparison.OrdinalIgnoreCase)
        && (said.Any(SearchTerms.IsCjk) ? !its.Any(c => c is not ('买' or '交' or '写' or '做' or '去' or '的') && SearchTerms.IsCjk(c) && open.Contains(c)) : !WordsOf(its, false).Any(w => w.Length > 3 && open.Contains(w, StringComparison.OrdinalIgnoreCase)));

    private static readonly Regex
        MeantWeekday = new("(?:周|星期|礼拜)[一二三四五六]", Loose),
        MeantCallsOff = new(@"^\W*(?:delete|cancel|drop|remove)\b|^\W*(?:删掉|删除|取消|不要)", Loose),
        MeantNotesOrDone = new(@"\bnotes?\b|\bas\s+done\b|备注|做完了|标为完成", Loose);

    private static readonly Regex MeantYesDo = new(@"\b(?:yes|yeah|yep|yup|ok(?:ay)?|sure|please|pls|go\s+ahead|do\s+(?:it|that)|change\s+(?:it|that))\b|好|可以|行|对|改吧|就这么", Loose);

    private static readonly Regex MeantOwnThing = new(@"\b(?:remind\s+me\s+to|add(?!\s+(?:it|that|this|one)\b)|put(?!\s+(?:it|that|this)\b)|note\s+down|i\s+(?:also\s+)?(?:need|have|must|gotta)\s+(?:to\s+)?)\s*(?:(?:a|another|one\s+more)\s+(?:task|thing)?\s*(?:to|:)?\s*)?(?<x>[a-z][^,.?!\n]{2,50}?)(?:\s+(?:by|before|on|due|until|this|next|tomorrow|today|tonight)\b.*)?\W*$|(?:再|还要?|顺便|另外)?(?:提醒我|记得|加个?|记个?|记一下)(?!到|上|进|下来)(?<x>[\u4e00-\u9fff][^，,。？?！!]{1,20})[。！!\s]*$", Loose);

    /// <summary>"quick: 11 am flat inspection", 「文献综述：已搞定」, "maths practice: an hour and a half": a short sentence with a colon in it, and no text that was brought along (12-26, thirty wordings that never reached the reading).</summary>
    private static bool LabelOnly(string said) => said.Length <= (said.Any(SearchTerms.IsCjk) ? 60 : 120) && !said.Contains('\n') && MeantQuoted.Matches(said).All(q => q.Groups["q"].Value is var inIt && (inIt.Any(SearchTerms.IsCjk) ? inIt.Length <= 10 : inIt.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 7))
        && WorkNow.Parts(said) is { } parts && !WorkNow.NamesRewrite(MeantTextTask.Replace(said, " ")) && !WorkNow.Greets(said) && !MeantTextLabel.IsMatch(parts.Request);

    /// <summary>「十点钟写个「上床」」: what stands in the marks is a name, and no text that was brought along (12-27).</summary>
    private static bool QuotesAName(string said) =>
        said.Length <= 160 && !said.Contains('\n') && said.IndexOfAny([':', '：']) < 0 && MeantQuoted.Matches(said) is { Count: > 0 } quotes && quotes.All(q => q.Groups["q"].Value is { Length: > 0 } inIt && (inIt.Any(SearchTerms.IsCjk) ? inIt.Length <= 8 : inIt.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 4));

    // 「不是那个「健身」，是开放日。」, "My list needs 'sign up for the career fair'."; "that translation homework" is work to do, and no wish for a translation
    private static readonly Regex MeantQuoted = new("[\"\u201C「『\u2018](?<q>[^\"\u201D」』\u2019]*)[\"\u201D」』\u2019]", RegexOptions.CultureInvariant);
    private static readonly Regex MeantTextTask = new(@"\b(?:translation|writing|summary|proofreading|editing)\s+(?:homework|assignment|task|exercise|class|quiz|test|exam|essay|project|report)\b|(?:翻译|写作|润色)(?:作业|课|练习|考试|报告)", Loose);

    private static readonly Regex MeantTheWeekOf = new(@"\b(?:which|what)\s+week\b|第几周|哪一?[周个]", Loose);

    private static readonly Regex MeantTextLabel = new(@"\b(?:translat\w*|rephras\w*|summar\w*|explain|check|fix|correct|proofread|polish|read|means?|meaning|write|draft|send|texts?|messages?|msg|mail|e-?mail|letter|repl(?:y|ied)|answers?|tell|says?|said|asks?|asked|notice|reminder|announcement|subject|dear|from|re|fwd|question|sentence|paragraph|this(?!\s+(?:coming\s+)?(?:mon|tue|wed|thu|fri|sat|sun|week|month|morning|afternoon|evening|semester))|these|following|below)\b"
        + "|翻译|改写|润色|检查|解释|意思|总结|概括|写|发(?!生)|告诉|回复|通知|公告|提醒|消息|邮件|短信|信|原文|[这下]面?[段句篇]|下面|如下|以下|题|问题|(?<!刚才那?|刚|昨天|之前|前面)(?:说|讲|问)", Loose);

    /// <summary>
    /// What the program's own rules are asked first, because the words themselves say it: they were right on such sentences they had never seen, and the plain sentence of a model lost a word of some
    /// (12-26). They keep it for good: read by the model after all, "until 1am" became 13:00 and 「跟他们说一声」 a letter about something else. Only the first sentence of a talk is left over.
    /// </summary>
    private bool RulesFirst(string said)
    {
        var english = !said.Any(SearchTerms.IsCjk);
        // 「晓晨问组会能不能中午十二点半 我说行」 is the model's (12-27); "tell the others", up to two turns behind a change, is of that change, whatever was asked in between
        if (MeantNotForRules.IsMatch(said)) return said.Length <= 60 && _lastAtOnce is { } changed0 && _turnNo - changed0.Turn <= 2 && (english ? FmTellEn : FmTellZh).IsMatch(said);
        if ((english ? WkCanMakeEn : WkCanMakeZh).IsMatch(said)) return true;
        // "what time is it now?", 「现在几点了」 behind "When is Test 1?": the clock (the 2B wrote "When is Test 1?" of it, and the week was told once more, 12-29)
        if (ApClockNow.IsMatch(said) || (FxClockAsked.IsMatch(said) || AkClockZh.IsMatch(said) || ApDateNow.IsMatch(said)) && _planTalk is { } ofPlan && _turnNo - ofPlan.Turn <= 1) return true;
        if (SeSeveral(said)) return false;   // "three nights in a row from monday" (Series.cs)
        if (SureAsTyped(said, english)) return true;
        // "so what do i need on the final to get 80 overall", "so whats happening in week 14", "set a timer": the program has an answer of its own to it, and the model wrote a sentence that lost the number (12-26)
        if (AsTyped(said, english)) return true;
        if (_talkSoFar.Count > 0 && TrWeekly.IsMatch(said)) return true;   // "can you make that every week"
        // "tell them im sick", 「跟他们说我病了」, "tell my group about it": handed over as it was said; the model wished itself a speedy recovery (12-26)
        // "write an email to Dr Tan then", and nothing was talked of: what it should say is asked, and no meeting is made up for it
        if (_talkSoFar.Count == 0 && _wrote is null && MeantEmptyMail.IsMatch(said)) return true;
        if (_letterAsked is not null || MeantTells(said, english) || (_wrote is not null || WorkNow.WantsText(said)) && MeantNotTell.IsMatch(said)) return true;
        if (HomeworkAsked(said) || MarksToldIn(said).Count > 0 || (english ? RkPersonEn : RkPersonZh).IsMatch(said) && !MeantWritesMail.IsMatch(said) && !WorkNow.WantsText(said) || WeekNowAsked(said)) return true;
        // "where is that?", right after "deleting is done on the Calendar page": about that page, and not the place of the entry
        if ((MeantWhereThat.IsMatch(said) || (english ? PoWhereEn : PoWhereZh).IsMatch(said)) && _talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 1 && MeantOnThePage.IsMatch(_talkSoFar[^1].Answer)) return true;
        // "ok do that", 「那就这么改」, after a change was only shown, or with a card that waits: that one, and no second change on top of it (12-26: an hour earlier became two)
        if (said.Length <= 40 && MeantAgrees.IsMatch(said) && (_wouldBeAt is { } shownAt && _turnNo - shownAt.Turn <= 2 || Gate.Pending().Count > 0 && !ApLeftBehind)) return true;
        // "what if i add lunch at 3": asked, and nothing is put down; "sign me up": what the program cannot do outside itself, it says so
        if (MeantWhatIf.IsMatch(said) && (HourSaid.IsMatch(said) || SaysWhen(said) || BareHourIn(said) is not null)) return true;
        if (said.Length <= 60 && _wrote is null && !(NwReader && FwCalls.IsMatch(said.Trim())) && OutsideAsk.Read(said, FrameClock().Date) is { Alone: true }) return true;
        // "with Mia", 「和小林」, right behind a card; "just note it down then", after "I can't book anything for you"; 「算了留着」 when nothing was changed; "how about in the afternoon", behind a question about a day
        if ((LastPut() is not null || Gate.Pending().Count == 1) && MeantOnlyWith.IsMatch(said)) return true;
        if ((LastPut() is not null || _halfGuess is { } guessed && _turnNo - guessed.Turn <= 2) && MeantHalfOnly.IsMatch(said)) return true;
        // 「一个小时」, "its an hour long", behind a card or a change: how long it is
        if ((LastPut() is not null || _lastAtOnce is { } atOnce0 && _turnNo - atOnce0.Turn <= 1) && MeantOnlyLength.IsMatch(said)) return true;
        if (_deedAsked is var (_, refused1) && _turnNo - refused1 <= 2 && said.Length <= 60 && MeantNoteDown.IsMatch(said)) return true;
        if (_lastAtOnce is not { } atOnce1 || _turnNo - atOnce1.Turn > 1) if (MeantLeaveIt.IsMatch(said)) return true;
        if (MeantWhatAbout.IsMatch(said) && (SaysDay(said) || MeantPartOfDay.IsMatch(said) || MeantStretch.IsMatch(said)) && !MeantNamed(said) || MeantWhatAbout.IsMatch(said) && HourSaid.IsMatch(said) && !MeantNamed(said) && said.Length <= 30) return true;
        if (MeantCancelsOutside.IsMatch(said)) return true;
        // 「她说三点」, "she says 3", right after a card was put down: the hour of that card (PlainMore.cs)
        if (HourSheSaid(said, english) is not null) return true;
        return false;
    }

    // ---- a turn that is taken back: what a talk stands at is in the fields of this object that change, and the second reading finds everything as it was before the first

    private static readonly HashSet<string> NotOfTheTalk = new(StringComparer.Ordinal)
    {
        "_mcp", "_mcpFault", "_practice", "_cards", "_warming", "_frameWarm", "_smallAnswered", "_guideLate", "_meantLate", "_meantLateAt", "_keywordTimeouts", "_keywordsOff", "_plansRead", "_kbWords", "_keepConversations", "_talk", "_slot",
        "_meant", "_rulesOnly", "_leftOver", "_rulesTried", "_waitingAtHead", "_pagesOwn", "_notUsed", "_noSecondLook", "_soft", "_forShow", "_turnsAtHead", "_secondLook", "_readHere", "_meantHere", "_onlySpokenAt", "_whenAskedAt", "_cardsThen",
        "_planRowsAt",   // that the share or the week was read from the rows of a plan is asked about after the turn is taken back: 「演讲占几分」 had its 15 % and was then read as a project (12-29)
    };

    private static readonly System.Reflection.FieldInfo[] OfTheTalk =
        [.. typeof(CogniCustosRuntime).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Where(f => !f.IsInitOnly && f.Name.StartsWith('_') && !NotOfTheTalk.Contains(f.Name))];

    private object?[] StandsAt() => [.. OfTheTalk.Select(f => f.GetValue(this) is OpenFrame open ? open.Copy() : f.GetValue(this))];

    private void BackTo(object?[] stood)
    {
        for (var i = 0; i < stood.Length; i++) OfTheTalk[i].SetValue(this, stood[i] is OpenFrame open ? open.Copy() : stood[i]);
    }

    /// <summary>"tomorrow morning 9": a number the rules make no hour, day or length of.</summary>
    private static bool UnreadNumber(string said) =>
        !HourSaid.IsMatch(said) && BareHourIn(said) is null && MinutesSaid(said) is null && IntentFrame.WithoutDatesAndTimes(said).Any(char.IsAsciiDigit);

    /// <summary>"ok 4pm", 「那周二下午五点吧」: a day or an hour, and nothing of what it is for.</summary>
    private static bool SaysOnlyWhen(string said) => said.Length <= 40 && MeantWhenWords.Replace(HourSaid.Replace(IntentFrame.WithoutDatesAndTimes(said), " "), string.Empty).All(c => !char.IsLetterOrDigit(c));

    private static readonly Regex MeantStartsAt = new(@"^\W*(?:(?:and|so|ok(?:ay)?|then|let['’]?s|it|should|will)[,\s]+)*(?:starts?|begins?|ends?|finish(?:es)?|starting|ending)\s+(?:at\s+|from\s+|by\s+)?(?:\d|noon\b|midnight\b)", Loose);

    // 「跟他们说我病了」, 「告诉小林我晚点到」: who, and the words that are handed over
    private static readonly Regex MeantAsSaid = new(@"^\W*(?:那么?|然后|再|也|顺便|请|麻烦|[，,\s])*你?(?:帮我|替我)?(?:跟|和|告诉|通知)(?<w>(?!我)[^，,。：:\s说讲问]{1,8}?)(?:说|讲)?(?:一声|一下)?[，,：:\s]*(?<t>(?:我|咱)[^？?吗呢]{2,40}?)[。！!\s]*$", RegexOptions.CultureInvariant);

    private static readonly Regex
        MeantToTeacher = new(@"\b(?:dr|prof(?:essor)?|mr|mrs|ms|miss|madam|sir|teachers?|lecturers?|tutors?|boss|supervisor|dean|landlord)\b", Loose),
        MeantOfMe = new(@"^\W*(?:i|i['’]?m|im|we|we['’]?re|i['’]?ll|we['’]?ll|i['’]?ve|my|our)\b", Loose);

    /// <summary>A short message in the student's own words, with a greeting: no model has to write it. Not to a teacher (that is worded politely), and not with a wish about its style.</summary>
    private static (string Request, string Text)? AsSaid(string said) =>
        !said.Any(SearchTerms.IsCjk) ? said.Length <= 90 && !MeantStyle.IsMatch(said) && !MeantToTeacher.IsMatch(said) && (MeantGivenEn.Match(said) is { Success: true } given ? ($"tell {given.Groups["w"].Value.Trim()}", Tidied(given.Groups["t"].Value.Trim()))
            : MeantTellEn.IsMatch(said) && WorkNow.TextFor(said) is { } parts && MeantOfMe.IsMatch(parts.Text) ? (parts.Request, Tidied(parts.Text)) : ToldByName(said)) is { } own0 ? own0 : null
        : !MeantStyle.IsMatch(said) && MeantGivenZh.Match(said) is { Success: true } g && !MeantToTeacherZh.IsMatch(g.Groups["w"].Value) ? ($"告诉{g.Groups["w"].Value.Trim()}", g.Groups["t"].Value.Trim())
        : !MeantStyle.IsMatch(said) && MeantAsSaid.Match(said) is { Success: true } m && !MeantToTeacherZh.IsMatch(m.Groups["w"].Value) ? ($"告诉{m.Groups["w"].Value.Trim()}", m.Groups["t"].Value.Trim()) : ToldByName(said);

    /// <summary>"tell mia the meeting moved to 4", 「跟米娅说小组会改到四点了」: the words are there already.</summary>
    private static (string Request, string Text)? ToldByName(string said)
    {
        var english = !said.Any(SearchTerms.IsCjk);
        return said.Length <= 90 && !MeantStyle.IsMatch(said) && (english ? FmTellNameEn : FmTellNameZh).Match(said) is { Success: true } m && m.Groups["w"].Value.Trim() is { Length: > 0 } who && !(english ? MeantToTeacher : MeantToTeacherZh).IsMatch(who)
            && m.Groups["t"].Value.Trim() is { Length: > 3 } text && !AsksByForm(text) ? (english ? "tell " + who : "告诉" + who, english ? Tidied(text) : text) : null;
    }

    /// <summary>"tell them ok", 「跟他们说好的」, when nothing was changed that they could be told of.</summary>
    private (string Request, string Text)? OkSaid(string said) => _lastAtOnce is { } done && _turnNo - done.Turn <= 1 || said.Length > 60 ? null
        : MeantOkZh.Match(said) is { Success: true } zh ? ("告诉" + zh.Groups["w"].Value, zh.Groups["t"].Value) : MeantOkEn.Match(said) is { Success: true } en ? ("tell " + en.Groups["w"].Value, en.Groups["t"].Value) : null;

    /// <summary>"im sick" as it is written to somebody: "I'm sick".</summary>
    internal static string Tidied(string text)
    {
        foreach (var (was, now) in new[] { (@"\bim\b", "I'm"), (@"\bive\b", "I've"), (@"\bi\b(?!\.)", "I"), (@"\bcant\b", "can't"), (@"\bdont\b", "don't"), (@"\bwont\b", "won't"), (@"\bdidnt\b", "didn't"), (@"\bisnt\b", "isn't"), (@"\bthats\b", "that's"),
            (@"\bill\b(?=\s+(?:be|come|go|send|do|have|get|try|miss|join|call|let|see|bring|take|need|finish)\b)", "I'll") })
            text = Regex.Replace(text, was, now, RegexOptions.IgnoreCase);
        return text;
    }

    private static readonly Regex
        MeantToTeacherZh = new("老师|教授|导师|讲师|助教|主任|老板|经理|院长|学校|辅导员|房东", RegexOptions.CultureInvariant),
        // 「写条消息给组员：周日晚上交幻灯片」: what stands behind the colon is the text
        MeantGivenZh = new(@"^\W*(?:那么?|请|麻烦|再|[，,\s])*你?(?:帮我|替我)?(?:(?:写|发|编|拟)(?:一?[条个段则]|一下)?(?:消息|短信|微信|信息|通知)?(?:给|告诉)(?<w>[^：:，,\s]{1,8})|给(?<w>[^：:，,\s]{1,8}?)(?:写|发|编|拟)(?:一?[条个段则]|一下)?(?:消息|短信|微信|信息|通知))[：:]\s*(?<t>[^？?\n]{4,60}?)[。\s]*$", RegexOptions.CultureInvariant),
        MeantGivenEn = new(@"^\W*(?:(?:and|then|ok(?:ay)?|please|pls)[,\s]+)*(?:(?:can|could)\s+you\s+)?(?:write|send|draft|text)\s+(?:(?:an?|the)\s+(?:short\s+|quick\s+)?(?:message|text|note|msg)\s+)?(?:to\s+)?(?<w>(?:my|the|our)\s+[a-z]+(?:\s+(?:mates?|members?|friends?))?|them|him|her|everyone)\s*:\s*(?<t>[^?\n]{4,90}?)\W*$", Loose);

    private bool MeantTells(string said, bool english) =>
        said.Length <= 90 && ((_lastAtOnce is { } done && _turnNo - done.Turn <= 2 || LastPut() is not null || _dayListed is { Count: 1 }) && (english ? FmTellEn : FmTellZh).IsMatch(said)
            || (english ? MeantTellEn : MeantTellZh).IsMatch(said) && !MeantStyle.IsMatch(said) && WorkNow.TextFor(said) is not null);

    private static readonly Regex
        MeantTellEn = new(@"^\W*(?:(?:and|also|then|ok(?:ay)?|so|please|pls)[,\s]+)*(?:(?:can|could)\s+you\s+)?(?:please\s+)?(?:tell|let)\s+(?:(?:my|our|the)\s+)?(?!me\b|us\b)[A-Za-z]+(?:\s+(?:mates?|members?|friends?))?\s+(?:know\s+)?(?:that\s+)?(?:i\b|i['’]?m\b|im\b|we\b|the\b|my\b|our\b|there['’]?s\b)(?!.*\b(?:about\s+(?:it|that|this)|it|that|this)\b)", Loose),
        MeantTellZh = new(@"^\W*(?:那么?|然后|再|也|顺便|请|麻烦|[，,\s])*(?:你)?(?:帮我|替我)?(?:跟|和|给|告诉|通知)(?!我)[^，,。]{1,8}?(?:说|讲)?(?:一声|一下)?[，,：:\s]*(?:我|咱|今|明|后|下|这周|小组|会议|周)(?!.*(?:这件事|这个事|这事|改期的事))", RegexOptions.CultureInvariant),
        MeantStyle = new(@"\b(?:short(?:er)?|funny|polite(?:ly)?|formal(?:ly)?|nice(?:ly)?|casual|english|chinese|malay|email|e-mail|mail|letter)\b|搞笑|客气|委婉|礼貌|正式|短|英文|中文|马来|邮件|信|语气", Loose),
        MeantEmptyMail = new(@"^\W*(?:(?:and|so|ok(?:ay)?|then|hi|hey|please|pls)[,\s]+)*(?:(?:can|could|would)\s+you\s+)?(?:please\s+)?(?:help\s+me\s+)?(?:write|draft|send|make|compose)\s+(?:me\s+)?(?:(?:an?|the)\s+(?:short\s+|quick\s+)?(?:e-?mail|mail|message|text|letter|note)\s+)?(?:to|for)\s+(?:my\s+|the\s+|our\s+)?[A-Za-z.]+(?:\s+[A-Za-z.]+)?(?:\s+(?:then|please|pls|for\s+me))?\W*$"
            + @"|^\W*(?:那么?|请|麻烦|[，,\s])*(?:你)?(?:帮我|替我)?(?:给|跟)[^，,。]{1,8}?(?:写|发)(?:一?封|一?条|个|一下)?(?:邮件|信|消息|短信)?(?:吧|呗)?\W*$", Loose),
        MeantNotTell = new(@"\b(?:don['’]?t|do\s+not|no\s+need\s+to|never\s+mind)\s+(?:tell(?:ing)?|send(?:ing)?|text(?:ing)?|messag(?:e|ing)|writ(?:e|ing))\b|(?:别|不用|不要|先不)(?:跟[^，,。]{1,6})?(?:说|发|告诉|讲|写|通知)(?:了|他们|她们|大家|他|她)?", Loose);

    /// <summary>
    /// What the typed words ask of a course plan in a whole question of their own ("which is worth more, the assignment or the midterm", "when is quiz 2"), whether a reminder rings, and whether the
    /// work just talked of may be late: the program's rules were right on every such sentence it had never seen (12-26), and the plain sentence of a model lost a word of some.
    /// </summary>
    private bool SureAsTyped(string said, bool english)
    {
        if (said.Length > 110 || MeantWritesMail.IsMatch(said) || WorkNow.WantsText(said)) return false;   // 「帮我写封邮件问谭老师小测二考啥」 wants the mail
        if ((english ? RkHasAlarmEn : RkHasAlarmZh).IsMatch(said) || (_apSure == _sentenceFrom || _sbSure == _sentenceFrom) && !_secondLook) return true;
        if (said.Length <= 40 && MeantIsItOn.IsMatch(said) && SaysDay(said) && _talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 1 && SaysDay(_talkSoFar[^1].Answer)) return true;
        var justNow = _talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 1;
        bool ofPlanNow() => _planTalk is { } p1 && _turnNo - p1.Turn <= 1;
        // may I miss it, keep it longer, have more time for it: for others to say, and the program tells whom to ask (T290, T255); other free time; what is due, and what of it is first
        if (said.Length <= 80 && (MeantMayI.IsMatch(said) || SlLongerIt.IsMatch(said) || MeantOtherFree.IsMatch(said) || MeantAllDue.IsMatch(said) || justNow && MeantFirstOfThem.IsMatch(said))) return true;
        // "whole day?", "is that all", "what else is that day", 「就这些吗」, right behind a day; 「我有什么课」; 「那还剩什么没考」
        if (justNow && said.Length <= 50 && MeantOfThatDay.IsMatch(said) || OwnClasses.IsMatch(said) && CodeIn(said).Length == 0 || said.Length <= 50 && MeantStillToSit.IsMatch(said)) return true;
        // "is that before or after the dentist?", "anything due before that": the words say what is compared, and which side of it is asked for
        if (said.Length <= 80 && (MeantBeforeOrAfter.IsMatch(said) || (english ? LtDueBeforeEn : LtDueBeforeZh).IsMatch(said))) return true;
        // "am i free on monday", then "ok 4pm": what it is for has not been said, and the program asks for it; the model put a task of that day there
        if (_dayBefore is ({ Free: true }, var freeAsked) && _turnNo - freeAsked <= 2 && LastPut() is null && (SaysWhen(said) || HourSaid.IsMatch(said) || BareHourIn(said) is not null) && SaysOnlyWhen(said)) return true;
        if (MeantResolve.IsMatch(said)) return false;
        // "what's the last thing on tuesday": told by the clock (T358)
        if ((PmoLastEn.IsMatch(said) || PmoLastZh.IsMatch(said)) && SaysDay(said)) return true;
        // work with notes that are not there: said by the program (T359)
        if (NotesNotThere(said) is not null) return true;
        // "in 2 hours" is counted from now, and no length; time that is kept for a piece of work; whether two things clash; how long something takes; "remind me when it starts"
        if (said.Length <= 80 && (MeantFromNow.IsMatch(said) || MeantKeepsTime.IsMatch(said) && !Regex.IsMatch(said, @"它|这个|那个|\b(?:for|on)\s+(?:it|that|this|them)\b", Loose) || MeantClash.IsMatch(said) || MeantTakesLong.IsMatch(said) || MeantWhenStarts.IsMatch(said))) return true;
        // "the first one is done", "the other one to 4", "did that already", "add another one the week after", "the nearest one?": of what was told just before, and the words say which
        if (justNow && said.Length <= 60 && (MeantNthDone.IsMatch(said) || MeantNthTo.IsMatch(said) || TmNthOff.IsMatch(said) || (english ? TmNthEn : TmNthZh).IsMatch(said) || MeantTheOther.IsMatch(said) && !Regex.IsMatch(said, @"\bhow\s+(?:long|many|much)\b|几天|多久|多少", Loose) || MeantDidIt.IsMatch(said) || MeantAnotherOne.IsMatch(said) || _turnNo - _deadlineTold <= 2 && MeantEdgeOne.IsMatch(said))) return true;
        if (said.Length <= 60 && MeantWayThere.IsMatch(said) || said.Length <= 20 && MeantStillThere.IsMatch(said)) return true;
        // "which one takes longest", "which Friday do you mean", "only for January" of a weekly thing, "can you see my photos", which room the exam is in; "great, whats next"
        if (_dayListed is { Count: > 0 } && _turnNo - _listedTurn <= 2 && (english ? TmLongEn : TmLongZh).IsMatch(said) || (english ? TmWhichEn : TmWhichZh).IsMatch(said) || (english ? TmSeesEn : TmSeesZh).IsMatch(said)
            || _turnNo - _weeklyAt is >= 1 and <= 3 && (english ? TmUntilEn : TmUntilZh).IsMatch(said) || said.Length <= 60 && MeantWhichRoom.IsMatch(said) && (Regex.IsMatch(said, "考|测验|小测|exam|test|quiz|final|mid-?term", Loose) || MeantNamed(said))
            || justNow && said.Length <= 50 && MeantPraiseLead.Replace(said, string.Empty) is var after1 && after1.Length < said.Length && (english ? PoNextEn : PoNextZh).IsMatch(after1)) return true;
        // 「很好」, "perfect", right behind a card: it still waits, and how it is confirmed is told
        if (said.Length <= 50 && (english ? WkAwayEn : WkAwayZh).IsMatch(said)) return true;
        if (said.Length <= 20 && MeantGood.IsMatch(said) && _lastMade is var (_, justMade) && _turnNo - justMade <= 1 && Gate.Pending().Count > 0) return true;
        if (_longAsked is var (_, longAt) && _turnNo - longAt <= 1 && MinutesSaid(said) is not null) return true;
        // "i meant 7", "not gym, badminton", "and badminton after that", right behind a card; "add it" while one waits
        if (LastPut() is not null && !ApLeftBehind && said.Length <= 50 && (MeantMeant.IsMatch(said) || MeantNotThis.IsMatch(said) || MeantAfterIt.IsMatch(said))) return true;
        if ((Gate.Pending().Count > 0 && !ApLeftBehind || CurrentFrame is { Waiting: not "none" }) && said.Length <= 50 && MeantAddIt.IsMatch(said)) return true;
        // "the book and the lab report", to "which of them are done?"; "great, whats next"; "and exams?" behind a list; "undo what"; "sign me up"; "what is 20% of 50"
        if (said.Length <= 80 && !AsksByForm(said) && _talkSoFar.Where(t => _turnNo - t.Turn <= 2).Any(t => MeantAsksDone.IsMatch(t.Answer))) return true;
        if (justNow && MeantWhatsNext.IsMatch(said) || justNow && !ofPlanNow() && MeantAndExams.IsMatch(said) || MeantVerbWhat.IsMatch(said) || said.Length <= 80 && SlSignUp.IsMatch(said) || SmallSum.Of(said) is not null) return true;
        // 「等等还没写完」, "not finished yet", with a "done" card that waits; 「帮我确认」, "confirm it": the button does it
        if (Gate.Pending().Count > 0 && said.Length <= 40 && (MeantUndone.IsMatch(said) || MeantConfirm.IsMatch(said))) return true;
        if (justNow && said.Length <= 40 && MeantNoDue.IsMatch(said) && Regex.IsMatch(_talkSoFar[^1].Answer, @"截止[？?]|\b(?:when|what\s+day)\s+(?:is|are)\s+(?:it|they)\s+due\?|bila", Loose)) return true;
        // 「我那天去不了，下周哪天有空」: both halves are for the rules; the plain sentence kept only the second one, and the thing did not move
        if (said.Length <= 60 && (english ? FmOtherTimeEn : FmOtherTimeZh).IsMatch(said) && MeantFreeWhen.IsMatch(said)) return true;
        // 「周六现在有什么」, "and whats still on" behind a question about a day
        if ((SlDayNow.IsMatch(said) || MeantDayOnly.IsMatch(said)) && said.Length <= 30 || SlStillOn.IsMatch(said) && _dayBefore is var (_, lookedAt) && _turnNo - lookedAt <= 5) return true;
        if (MeantDayBeside.IsMatch(said) && (_dayAsked is not null || _dayBefore is var (_, dayAt) && _turnNo - dayAt <= 2)) return true;
        if (said.Length <= 60 && TrFitIn.IsMatch(said) && !SaysDay(said) && !HourSaid.IsMatch(said)) return true;
        // 「那改到下午两点」, "then make it 2pm", after 「会撞上…」: the thing that was changed moves once more, and not the one it runs into
        if (justNow && said.Length <= 40 && MeantClashTold.IsMatch(_talkSoFar[^1].Answer) && !AsksByForm(said) && !AsksToDelete(said) && (SaysWhen(said) || HourSaid.IsMatch(said) || ShiftSaid(said) is not null) && !MeantNamed(said)) return true;
        // "if it moves to 5pm, will I still make lunch with Mia?", 「我赶不上羽毛球了」, "dinner with the team that same evening at 8"
        if (said.Length <= 90 && MeantIfMoved.IsMatch(said) || said.Length <= 40 && MeantCantMake.IsMatch(said) || justNow && said.Length <= 80 && MeantSameDay.IsMatch(said) && HourSaid.IsMatch(said) && !ChangeAsked.IsMatch(said)) return true;
        // what I got: no file holds it, or a file does (OwnMarkAskedAsync)
        if (said.Length <= 90 && MeantOwnMark.IsMatch(said) && !said.Any(char.IsDigit)) return true;
        // 「小测二在第几周，占多少」: two plain questions, each read from the plan; 「期末呢」 after "how much is the mid-term"; how the course is graded
        if (said.Length <= 90 && PlanClause.Pieces(said) is { Count: 2 or 3 } halves && PlanTable.Read(halves[0]) is { What: PlanTable.Want.Week or PlanTable.Want.Share, Thing: { Length: > 0 } first1 } && !PlanTable.IsPronoun(first1)
            && halves.Skip(1).All(h => FactHalf.IsMatch(h) || MeantShareAlone.IsMatch(h) || PlanTable.Read(h) is { What: PlanTable.Want.Week or PlanTable.Want.Share })) return true;
        // 「把 ABC441 的教学计划写进日历」 has a button and a page of its own
        if (PlanIntoCalendar(said) is not null) return true;
        if (_planTalk is { Asked.What: PlanTable.Want.Share } share1 && _turnNo - share1.Turn <= 1 && said.Length <= 40 && MeantAndPart.IsMatch(said) && PlanTable.KindIn(said) is not null) return true;
        if (MeantHowGraded.IsMatch(said)) return true;
        // "drop the friday one", with a card for each of three days: the card of that day
        if (Gate.Pending().Count > 1 && said.Length <= 40 && MeantDrops.IsMatch(said) && MeantThatOne.IsMatch(said) && SaysDay(said) && !HourSaid.IsMatch(said)) return true;
        // "ok both are done", with the cards of both waiting
        if (Gate.Pending().Count > 1 && said.Length <= 40 && MeantBothDone.IsMatch(said)) return true;
        // "did you mark it"; "no wait dont", 「等等先别」; "so it ends at 11"; "what if i am late" for something with an hour; somebody's mail address; 「考完跟小林吃午饭」
        if (_turnNo > 1 && TpReally.IsMatch(said) || said.Length <= 30 && MeantHoldOn.IsMatch(said) || said.Length <= 60 && MeantSoIts.IsMatch(said) || said.Length <= 70 && MeantReach.IsMatch(said)) return true;
        if (justNow && said.Length <= 60 && MeantComesLate.IsMatch(said) && !(NwReader && GwStartOnly.IsMatch(said)) && Regex.IsMatch(_talkSoFar[^1].Answer, @"\d{2}:\d{2}")) return true;
        if (justNow && said.Length <= 40 && MeantWhenOver.IsMatch(said) && Regex.IsMatch(_talkSoFar[^1].Answer, @"\d{2}:\d{2}")) return true;
        if (said.Length <= 80 && MeantRightTag.IsMatch(said) && (SaysDay(said) || HourSaid.IsMatch(said) || BareHourIn(said) is not null)) return true;
        // "before the group meeting", 「小组会之前」, to "when is it due?"
        if (CurrentFrame is { Waiting: "due" or "date" } && said.Length <= 40 && Regex.IsMatch(said, @"^\W*(?:(?:ok|well|just|sometime)[,\s]+)*before\b|(?:之前|以前|前)[吧。\s]*$", Loose)) return true;
        // "till 2am", "on zoom", "in the library" behind a card or a change: its end, its place
        if (said.Length <= 40 && (LastPut() is not null || _lastAtOnce is { } done1 && _turnNo - done1.Turn <= 1) && (MeantOnlyEnd.IsMatch(said) || !SaysWhen(said) && !HourSaid.IsMatch(said) && MeantOnlyPlace.IsMatch(said))) return true;
        // "15 minutes is too short", "make it an hour", right behind the page on reminders: how early they come
        if (_guided is { TopicId: "reminder-settings" or "reminders" } && said.Length <= 60 && MinutesSaid(said) is not null) return true;
        if (_guided is not null && OnlyNamesEntry(said)) return true;
        if (_planTalk is { } talk && _turnNo - talk.Turn <= 1 && ((english ? PmLateEn : PmLateZh).IsMatch(said) || MeantLaterStill.IsMatch(said))) return true;
        // whether a reminder comes, what is due first, what is still to do, what comes next: the words themselves say it, and the model made questions about the settings or about one thing of them (12-26)
        if (said.Length <= 60 && ((english ? PoRemindsEn : PoRemindsZh).IsMatch(said) || (english ? PoFirstEn : PoFirstZh).IsMatch(said))) return true;
        var ofPlan = _planTalk is { } plans && _turnNo - plans.Turn <= 1;
        if (!ofPlan && said.Length <= 50 && ((english ? MeantToDoEn : MeantToDoZh).IsMatch(said) || _talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 1 && (english ? PoNextEn : PoNextZh).IsMatch(said))) return true;
        if (_talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 1 && (english ? WhichFirstEn : WhichFirstZh).IsMatch(said)) return true;
        if (_dayListed is { Count: > 1 } && _turnNo - _listedTurn <= 1 && (english ? PmoOfTheseEn : PmoOfTheseZh).IsMatch(said)) return true;
        // 「那剩下的都是啥」, "and both quizzes together", right after a share was told: the plan answers (PlanMore.cs); the model asked for the sum of all of it
        if ((ofPlan || _talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 1 && _talkSoFar[^1].Answer.Contains('%')) && said.Length <= 60
            && ((english ? PmRestEn : PmRestZh).IsMatch(said) || (english ? PmBothEn : PmBothZh).IsMatch(said))) return true;
        // what the page just shown says of it (「能写地点不」)
        if (_guided is { } shown && said.Length <= 80 && RkPageSays.Any(p => p.Topic == shown.TopicId && p.Asked.IsMatch(said)) && AsksOfPage(said)) return true;
        // "and both quizzes together", 「那两次小测加起来呢」, right after a share was told
        if (_talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 1 && _talkSoFar[^1].Answer.Contains('%') && said.Length <= 60 && PlanTable.KindIn(said) is not null && Regex.IsMatch(said, @"\b(?:together|in\s+total|combined|altogether|added\s+up)\b|加起来|一共|总共|合起来|合计", Loose)) return true;
        var plainly = MeantLead.Replace(said, string.Empty);
        if (ofPlan && plainly.Length < said.Length && !MeantLeans.IsMatch(plainly) && PlanTable.KindIn(plainly) is not null && PlanTable.Read(plainly) is { What: PlanTable.Want.Together }) return true;
        if (MeantLeans.IsMatch(plainly)) return false;
        // a whole question about days of the calendar, leaning on nothing
        if (AsksByForm(plainly) && !MeantAlsoSays.IsMatch(plainly) && (DayAsked.Net(plainly, FrameClock().Date) is not null
            || Regex.Replace(plainly, @"现在|目前|\s*\b(?:right\s+now|now|currently)\b", string.Empty, Loose) is var anyTime && anyTime.Length < plainly.Length && SaysDay(anyTime) && DayAsked.Net(anyTime, FrameClock().Date) is not null)) return true;
        if (plainly.Length < said.Length && MeantLeans.IsMatch(said) && !ofPlan) return false;
        if (MeantCompares.IsMatch(said) && MkKind.Matches(said).Count == 2) return true;
        if (PlanTable.KindIn(said) is null) return false;
        if ((english ? RkAboutEn : RkAboutZh).IsMatch(said)) return true;
        var bare = CodeInName.Replace(said, " ").Trim();
        return PlanTable.MayAsk(bare) && PlanTable.Read(bare) is { What: PlanTable.Want.Share or PlanTable.Want.Together or PlanTable.Want.Covers or PlanTable.Want.CoversIt or PlanTable.Want.InWeek } plan && !PlanTable.IsPronoun(plan.Thing);
    }

    /// <summary>One of the names that stood in the last lines given to the model, or in the calendar's own list (<see cref="_meantNames"/>).</summary>
    private bool MeantNamed(string said) => _meantNames.Any(n => n.Length > 1 && SaidIn(said, n));

    private bool MeantNamedLoosely(string said) => MeantNamed(said) || said.Any(SearchTerms.IsCjk) is var chinese && _meantNames.Any(n => SharedWith(said, n, chinese).Length > (chinese ? 1 : 3));

    private List<string> _meantNames = [];

    /// <summary>"and the dentist", 「那看牙医呢」: a thing of the student's by its name, and nothing asked of it.</summary>
    private bool OnlyNamesEntry(string said) =>
        said.Trim().Length <= 60 && MeantLead.Replace(said.Trim(), string.Empty) is var rest && Regex.IsMatch(rest, @"^(?:the|my)\s+[A-Za-z][A-Za-z ]{2,30}\??$|^[\u4e00-\u9fff]{2,10}呢[？?]?$", Loose) && MeantNamed(rest);

    private static readonly Regex
        MeantBarePlace = new(@"^\W*(?:(?:oh|and|so)[,\s]+)*(?:the\s+|my\s+|our\s+)?(?:main\s+|school\s+|campus\s+|uni\s+)?(?:library|cafe|café|canteen|cafeteria|lab|gym|office|hall|lecture\s+hall|classroom|mall|hostel|dorm|clinic|zoom|online|home|campus|park|pool|studio|student\s+cent(?:re|er))\W*$"
            + @"|^\W*(?:在|就|是|[，,\s])*(?:学校|校内|市)?(?:的)?(?:图书馆|食堂|饭堂|教室|实验室|宿舍|办公室|咖啡厅|咖啡店|体育馆|健身房|操场|会议室|家里?|学校|线上|网上|讲堂|礼堂|商场|公园|诊所|医院)(?:吧|啊)?\W*$", Loose),
        MeantBareSpan = new(@"[一二两三四五六七八九十\d]{1,3}点(?:半|[一二三四五]刻|\d{1,2}分?)?\s*(?:到|至|-|~|–|—)\s*[一二两三四五六七八九十\d]{1,3}点(?:半|\d{1,2}分?)?|(?<![\d:.])\d{1,2}(?::\d{2})?\s*(?:to|-|–|until|till)\s*\d{1,2}(?::\d{2})?(?![\d:.])(?!\s*(?:am|pm|a\.m|p\.m))", Loose),
        MeantComesIn = new(@"来|到访|\b(?:com(?:es?|ing)|visit\w*|arriv\w+|stay\w*|here|over|flying|flight|pick|meet|fetch|dinner|lunch|with|for)\b", Loose),
        MeantShareAlone = new(@"^\W*(?:and\s+|又|各|一共|总共)*(?:how\s+(?:much|many\s+(?:marks?|points?|percent))(?:\s+(?:is|are|does|do)\s+(?:it|they|that)(?:\s+(?:worth|count))?)?|what\s+(?:percent(?:age)?|weight)|(?:占|算|值)?(?:多少|几)(?:分|%|％|个?百分点|比例)?|占(?:百分之)?几|第几周|哪一?周|几时|什么时候(?:考|交)?|when(?:\s+is\s+(?:it|that))?)\W*$", Loose),
        MeantIfMoved = new(@"^\W*(?:(?:and|so|but|ok(?:ay)?)[,\s]+)*(?:what\s+)?if\s+(?:i|we)\s+(?:moves?|is\s+moved|goes|shifts?|were|was|move\s+it|moved\s+it)\s+(?:it\s+)?(?:to|at)\b|^\W*(?:那么?)?(?:要是|如果|假如|万一)(?:改|挪|移|推)(?:到|至)", Loose),
        MeantCantMake = new(@"\bcan['’]?t\s+make\s+(?:it\s+(?:to|for)\s+)?(?!it\b)[a-z]|赶不上|来不及去|去不成|参加不了", Loose),
        MeantSameDay = new(@"\b(?:that|the)\s+same\s+(?:evening|night|day|afternoon|morning)\b|\bthat\s+(?:evening|night|afternoon|morning)\b|当晚|当天(?:晚上|下午|上午|中午|早上)|同一天|那天(?:晚上|下午|上午|中午|早上)", Loose),
        MeantIsItOn = new(@"^\W*(?:(?:and|so|ok(?:ay)?|then|but)[,\s]+)*(?:is|was|isn['’]?t)\s+(?:it|that|this)\s+(?:not\s+)?(?:on\s+|the\s+)?[^,.?!\n]{3,22}\?*\s*$|^\W*(?:那么?|所以|[，,\s])*(?:它|这个|那个|考试)?(?:不?是|在)(?:不是)?[^，,。？?！!\n]{2,12}?(?:吗|么|吧|嘛)\W*$", Loose),
        MeantDayOnly = new(@"^\W*(?:那么?|所以|[，,\s])*(?:今天|明天|后天|大后天|(?:这|下)?个?(?:周|星期|礼拜)[一二三四五六日天]|\d{1,2}月\d{1,2}[号日](?:\s*(?:周|星期)[一二三四五六日天])?)(?:都|还|总共)?有(?:什么|啥|哪些|几[件个])(?:安排|事情?|课|活动)?(?:吗|呢|啊|呀)?\W*$", Loose),
        MeantDayBeside = new(@"^\W*(?:那么?|再|还有|[，,\s])*(?:后一天|第二天|前一天|隔天|下一天|次日|再后一天|再前一天)(?:呢|有什么(?:安排|事)?|有啥(?:安排|事)?|有安排吗|有事吗|有空吗)?\W*$|^\W*(?:(?:and|ok(?:ay)?|so|then)[,\s]+)*(?:what(?:['’]?s|\s+is)\s+(?:on\s+)?|what\s+about\s+|how\s+about\s+)?(?:the\s+)?(?:next\s+day|day\s+(?:after|before)|following\s+day)(?:\s+(?:that|it))?\W*$", Loose),
        MeantFreeWhen = new(@"(?:哪(?:一?天|几天|个时间|个时候)|什么时候|几号|周几)[^，,。？?]{0,4}(?:有空|空|可以|行|方便|没事)|\bwhen\s+(?:else\s+)?(?:am|are|is)\s+(?:i|we|it)\b[^.?!]{0,12}\bfree\b|\b(?:which|what)\s+(?:other\s+)?(?:day|time|days|times|slot)s?\s+(?:am\s+i|are|is|can|do)\b", Loose),
        MeantBothDone = new(@"^\W*(?:(?:ok(?:ay)?|yes|yeah|no|so|and|i\s+mean)[,\s]+)*(?:(?:they(?:\s+a|['’])re|they\s+are)\s+)?(?:both|all|all\s+of\s+(?:them|it)|both\s+of\s+them)\s*(?:(?:are|r|is)\s+)?(?:done|finished|complete[d]?)\W*$|^\W*(?:好的?|嗯|对|不是|[，,\s])*(?:两个|两件|这两[个件]|都|全都?|全部|它们)+[^，,。？?]{0,4}?(?:完成|做完|写完|弄完|搞定|做好|好)了?(?:都)?(?:了|啦)?\W*$", Loose),
        MeantUndone = new(@"还(?:没有?|未)(?:真的|全部|都)?(?:写|做|弄|交|还|看|改|搞|完成|读|背)?(?:完|好|掉|成|呢)?(?:呢|啊|吧|的)?[。！!\s]*$|\b(?:not|isn['’]?t|haven['’]?t|didn['’]?t)\s+(?:actually\s+|really\s+)?(?:done|finished|finish|complete[d]?|handed\s+(?:it\s+)?in|submitted|returned)\b", Loose),
        MeantConfirm = new(@"^\W*(?:可以的?话?|没问题|行|好的?|对|那么?|就|你|请|帮我|给我|替我|[，,\s])*(?:点)?确认(?:一下|掉|吧|了)?\W*$|^\W*(?:(?:ok(?:ay)?|yes|please|pls|just|can\s+you|then)[,\s]+)*confirm(?:\s+(?:it|that|this|them|all|both|everything))?(?:\s+(?:for\s+me|please|pls|then))*\W*$", Loose),
        MeantAsksDone = new(@"Which of them are done\?|Yang mana sudah selesai\?|(?:哪些|哪几[件个项])[^。？?\n]{0,8}(?:做完|完成)[^。？?\n]{0,4}[？?]", Loose),
        MeantWhatsNext = new(@"^\W*(?:(?:great|ok(?:ay)?|nice|cool|good|alright|thanks?|so|and|then|now|perfect)[,.!\s]+)*what(?:['’]?s|\s+is|\s+comes)?\s+(?:up\s+)?next(?:\s+(?:then|now))?\W*$|^\W*(?:太好了|好的?|很好|不错|那么?|嗯|行|ok|然后|[，,。！!\s])*(?:接下来|下一[步个件])(?:呢|是什么|有什么|做什么|该做什么|干嘛|干什么)?\W*$", Loose),
        MeantAndExams = new(@"^\W*(?:(?:and|what\s+about|how\s+about|ok(?:ay)?|so|any)[,\s]+)*(?:the\s+|my\s+)?(?:exams?|tests?|finals?)\W*$|^\W*(?:那么?|还有|[，,\s])*(?:我的)?(?:考试|期末考试?)(?:呢)?\W*$", Loose),
        MeantVerbWhat = new(@"^\W*(?:undo|cancel|change|delete|move|add|remove)\s+what\W*$|^\W*(?:撤销|取消|改|删|加|撤)(?:什么|啥|哪个)\W*$", Loose),
        MeantOkZh = new(@"^\W*(?:那么?|就|你|请|帮我|[，,\s])*(?:跟|和|告诉|回复?)(?<w>他们|她们|他|她|大家|组员们?|同学们?|朋友们?|群里)(?:说|讲|一声|一下)*[，,：:\s]*(?<t>好的?|行|可以|没问题|ok|okay|收到|知道了|同意)(?:了|啊|哦|吧)?[。！!\s]*$", Loose),
        MeantOkEn = new(@"^\W*(?:(?:ok(?:ay)?|and|then|so|please|pls|great|cool)[,\s]+)*(?:tell|text|message|reply(?:\s+to)?)\s+(?<w>them|him|her|everyone|everybody|(?:the\s+|my\s+)?(?:group(?:\s*mates?)?|team(?:\s*mates?)?|others|friends?))\s*,?\s+(?:that\s+)?(?<t>ok(?:ay)?|yes|sure|fine|no\s+problem|noted|got\s+it)\W*$", Loose),
        MeantNthTo = new(@"^\W*(?:(?:and|so|ok(?:ay)?|then)[,\s]+)*(?:the\s+)?(?:first|second|third|fourth|last|1st|2nd|3rd)(?:\s+(?:one|task|thing))?\s+(?:is\s+)?(?:by|on|to|at|until|till|due|for\s+(?!me\b)|tomorrow|today|tonight|next\s|this\s|(?:mon|tues|wednes|thurs|fri|satur|sun)day)|^\W*(?:那么?|然后|[，,\s])*第[一二三四五]个?(?:任务|件)?(?:就|的)?(?:改|挪|放|到|周|星期|明天|后天|今天|下|\d)", Loose),
        MeantForget = new(@"^\W*(?:算了吧?|不说了|不管了|没事了?|(?:oh\s+)?never\s*mind|nvm|forget\s+(?:it|about\s+(?:it|that)))[，,。.!\s]+", Loose),
        // "friday same time", 「二号就去 时间一样」: the hour stays, and that is no second one (12-27: four times of four on the sets nobody had mended the program on)
        MeantAlsoDay = new(@"也|(?<!时间|钟点|时候|地方|地点)(?:同样|一样)(?!的?(?:时间|钟点|时候|地方|地点))|\b(?:too|as\s+well|also)\b|\bsame\b(?!\s+(?:time|hour|slot|place|day|room|venue)\b)", Loose),
        MeantHoldOn = new(@"^\W*(?:(?:no|nah|wait|stop|hold\s+on|hang\s+on|actually|oh|ok(?:ay)?)[,.!\s]+)*(?:don['’]?t|do\s+not|stop|wait|hold\s+on)(?:\s+(?:do|move|change|delete|add)\s+(?:it|that|this))?(?:\s+(?:yet|please|pls))?\W*$|^\W*(?:等等|等一?下|慢着|先|哎|不|算了|[，,\s])*(?:先)?别(?:了|动|改|删|加|弄|急|这样)?(?:它|那个|这个|啊|先)?\W*$", Loose),
        MeantSoIts = new(@"^\W*(?:(?:ok(?:ay)?|ah|oh|right)[,\s]+)*so\s+(?:it|that|this|the\s+\w+(?:\s+\w+)?)(?:['’]?s|\s+(?:is|ends?|starts?|begins?|finishes|takes?|lasts?))\b[^?]*\d[^?]*$|^\W*(?:哦|嗯|[，,\s])*那(?:就|么)?是[^，,？?]*[\d一二两三四五六七八九十]+\s*点[^，,？?]{0,8}$", Loose),
        MeantReach = new(@"(?:他|她|老师|教授|助教)(?:的)?(?:邮箱|电话|手机号?|微信号?|联系方式)|怎么联系(?:他|她|老师|助教)|\b(?:his|her|their|the\s+lecturer['’]?s|dr\.?\s+\w+['’]?s)\s+(?:e-?mail(?:\s+address)?|phone|number|contact|whatsapp)\b|\bhow\s+(?:do|can)\s+(?:i|we)\s+(?:contact|reach|get\s+hold\s+of)\s+(?:him|her|them|the\s+lecturer)\b", Loose),
        MeantComesLate = new(@"\bif\s+i(?:['’]?m|\s+am|\s+get\s+there|\s+come|\s+arrive|\s+turn\s+up|m)\s+(?:\w+\s+){0,3}late\b(?!\s+(?:with|handing|submitting))|\blate\s+for\s+(?:it|that|the)\b|迟到|晚到|晚点到", Loose),
        MeantWhenOver = new(@"^\W*(?:(?:那|然后|之后|[，,\s])*)(?:考|开|上|看|打|吃|下|面试|弄|忙)完(?:试|会|课|球|饭|牙|班|了)?(?:以后|之后|后)?(?:[，,\s])*(?:再|就|去|跟|和|想)", RegexOptions.CultureInvariant),
        MeantRightTag = new(@"\b(?:right|correct)\s*\??\s*$|(?:对吧|对吗|是吧|是吗|没错吧)[？?。\s]*$", Loose),
        MeantWhichRoom = new(@"在(?:哪|几号|什么)(?:一?个|一?间)?(?:教室|考场|房间|地方)|\b(?:which|what)\s+(?:room|hall|building)\b", Loose),
        MeantPraiseLead = new(@"^\W*(?:(?:great|nice|cool|good|alright|thanks?|perfect|awesome|太好了|很好|不错)[,.!，。！\s]*)+", Loose),
        MeantGood = new(@"^\W*(?:(?:that|it)(?:['’]?s|\s+is|\s+looks|\s+sounds)\s+)?(?:great|perfect|nice|good|cool|awesome|fine|right|correct)\W*$|^\W*(?:很好|不错|可以|完美|太好了|没问题|对)(?:的|啊|啦|了)?\W*$", Loose),
        MeantToStretch = new(@"(?:到|去)(?:下下?|这)个?(?:周|星期|礼拜|月)(?![一二三四五六日天末])|\bto\s+(?:the\s+)?(?:next|following|this)\s+(?:week|month)\b(?!\s*(?:mon|tue|wed|thu|fri|sat|sun))", Loose),
        MeantFits = new(@"\b(?:fine|ok(?:ay)?|possible|good|alright|works?|suit(?:s|able)?)\b|行不行|可不可以|可以吗|行吗|好吗|成吗|合适吗|怎么样", Loose),
        MeantNthDone = new(@"^\W*(?:(?:and|so|ok(?:ay)?|oh|yes|yeah)[,\s]+)*(?:the\s+)?(?:first|second|third|last|1st|2nd|3rd)(?:\s+one)?\s+(?:is|was|has\s+been)\s+(?:already\s+)?(?:done|finished|handed\s+in|submitted|returned)\W*$|^\W*(?:那么?|哦|[，,\s])*(?:第[一二三四]|最后一)个?(?:已经|我)?(?:做|弄|写|交|还|搞|完)(?:完|好|定|成|掉)?了\W*$", Loose),
        MeantTheOther = new(@"\bthe\s+other(?:\s+one)?\b(?!\s+(?:day|week|side|group|people|members?|hand|way))|另(?:外)?一?个|另外那", Loose),
        MeantDidIt = new(@"^\W*(?:(?:and|so|ok(?:ay)?|oh|yes|yeah|wait|actually)[,\s]+)*(?:i\s+)?(?:have\s+|['’]ve\s+)?(?:already\s+)?(?:did|done|finished|completed|submitted|returned)\s+(?:that|it|this)(?:\s+(?:one|already|yesterday|just\s+now|too))*\W*$|^\W*(?:这个|那个|它|哦|啊|嗯|[，,\s])*我?(?:(?:已经|都|早就|早)?(?:做完|弄完|搞定|写完|交掉|还掉|弄好|做好|买好|买完|订好|去过)了|(?:已经|早就)[\u4e00-\u9fff]{1,2}(?:好|完|掉|过)了?)[啦啊哦]?\W*$", Loose),
        MeantAnotherOne = new(@"\b(?:add|put|make|do)\s+(?:another|one\s+more)(?:\s+one)?\b|\b(?:same|another)\s+(?:one|thing)\s+(?:the\s+)?(?:week|day)\s+after\b|再(?:加|来|排)一(?:个|次|场|条)", Loose),
        MeantEdgeOne = new(@"^\W*(?:(?:and|so|what\s+about|how\s+about)[,\s]+)*(?:the\s+)?(?:nearest|earliest|latest|last|first|next|soonest)(?:\s+one)?\W*$|^\W*(?:那么?)?[，,\s]*最(?:近|早|晚|后|先)的?(?:那?一?个)?(?:呢|是(?:哪个|什么))?\W*$", Loose),
        MeantWayThere = new(@"\bhow\s+(?:do|can|should|would)\s+(?:i|we)\s+(?:get|go)\s+(?:there|to\s+(?:the|that|it)\b)|^\W*(?:那么?|请问|[，,\s])*(?:那(?:里|边|儿)|这(?:里|边)|.{0,10})?怎么(?:去|走|过去)(?:那(?:里|边|儿))?(?:啊|呢|呀)?\W*$", Loose),
        MeantStillThere = new(@"^\W*(?:你)?(?:在吗|在不在|在么)\W*$|^\W*(?:are\s+you|r\s+u|you|u)\s+(?:still\s+)?there\W*$", Loose),
        MeantMeant = new(@"^\W*(?:(?:no|sorry|oops|wait|oh)[,\s]+)*i\s+mean(?:t)?\b|^\W*(?:不对?|不是|哦|啊|抱歉|[，,\s])*(?:我(?:是)?(?:说|指)的?(?:是)?|说错了)", Loose),
        MeantNotThis = new(@"^\W*(?:no[,\s]+)?not\s+(?:the\s+)?[A-Za-z]+(?:\s+[A-Za-z]+)?\s*[,;]\s*(?:but\s+|its\s+|it['’]s\s+)?[A-Za-z]+(?:\s+[A-Za-z]+)?\W*$|^\W*不是(?!我)[^，,。\d点]{1,8}[，,]?\s*(?:而?是|[，,])\s*[^，,。\d点]{1,8}\W*$", Loose),
        MeantAfterIt = new(@"\b(?:right\s+|straight\s+|just\s+)?after\s+(?:that|it|this)\W*$", Loose),
        MeantAddIt = new(@"^\W*(?:(?:yes|yeah|ok(?:ay)?|sure|great|please|so|then)[,\s]+)*(?:please\s+)?(?:add|put|save|write)\s+(?:it|that|this)(?:\s+(?:to|in|into|on|down)(?:\s+(?:my|the)\s+calendar)?)?(?:\s+(?:please|then|now))?\W*$|^\W*(?:好的?|行|嗯|可以|那就?|[，,\s])*(?:加|放|写|存)(?:进去|上去|上|进日历(?:里)?|到日历(?:里|上)?)(?:吧|啊)?\W*$", Loose),
        MeantFromNow = new(@"^\W*(?:(?:and|ok(?:ay)?|no|so|then|maybe|make\s+it|remind\s+me|let['’]?s\s+say)[,\s]+)*(?:in|after)\s+(?:an?|half\s+an|one|two|three|four|five|\d{1,3})\s+(?:hours?|hrs?|minutes?|mins?)\W*$|\bfrom\s+now\b|^\W*(?:那|就|改成|改到|[，,\s])*(?:[一二两三四五六七八九十半\d]+\s*个?\s*半?\s*(?:小时|分钟|钟头|刻钟)|半个?小时)(?:以|之)?后(?:吧|提醒我)?\W*$", Loose),
        MeantKeepsTime = new(@"\b(?:put|block|set\s+aside|reserve|keep|give|spare|leave|save|spend|need|want)\s+(?:(?:it|me|that|myself)\s+)?(?:about\s+|like\s+|maybe\s+|at\s+least\s+)?(?:an?|half\s+an|one|two|three|four|five|\d(?:\.5)?)\s+(?:hours?|hrs?)\b(?:[^.?!]{0,30}\b(?:for|on|to)\b)|(?:留|抽|空出|腾出|花|安排|拿)(?:出)?\s*[一二两三四五六七八九十半\d]+\s*个?\s*半?\s*(?:小时|钟头|分钟)", Loose),
        MeantClash = new(@"\b(?:clash(?:es|ing)?|overlaps?|conflicts?|double[\s-]booked|at\s+the\s+same\s+time\s+as)\b|撞(?:上|车|到|了|吗|时间)|冲突|冲不冲突|重叠", Loose),
        MeantTakesLong = new(@"\bhow\s+(?:long|much\s+time)\b[^?.]{0,40}\b(?:take|takes|need|needs)\b|(?:要|得|会|需要)?(?:花|用|写|做|弄)?(?:要)?多(?:久|长时间)(?:才?能?(?:写|做|弄)?完)?(?:啊|呢)?[？?。\s]*$", Loose),
        MeantWhenStarts = new(@"^\W*(?:please\s+|can\s+you\s+)?(?:remind|notify|alert|tell)\s+me\s+(?:when|before|once)\s+.{2,40}\b(?:starts?|begins?|is\s+(?:about\s+to|starting))\b|(?:开始|到时间|到点)(?:了|的时候|前|之前)?(?:再)?(?:提醒|叫|告诉|通知)我", Loose),
        MeantOwnThings = new(@"\b(?:quiz\w*|tests?|mid-?terms?|finals?|exams?|assignments?|reports?|weeks?|due|deadline|calendar|my|mine|our|i|we)\b|小测|测验|期中|期末|作业|考试|报告|周|截止|日历|我|任务", Loose),
        MeantAgrees = new(@"^\W*(?:(?:yes|yep|yeah|ya|ok(?:ay)?|sure|alright|fine|great|perfect|cool|good|please)[,.!\s]+)*(?:(?:do|make|change|move|write)\s+(?:that|it|so|this)|(?:put|pop|stick|add)\s+(?:that|it|this)\s+(?:in|down|there)|go\s+(?:ahead|with\s+(?:that|it))|let['’]?s\s+do\s+(?:that|it)|that\s+works|do\s+so)(?:\s+(?:then|please|pls|now))?\W*$|^\W*(?:(?:it|that)(?:['’]?s|\s+is)\s+(?:fine|ok(?:ay)?|alright|good)|no\s+(?:problem|worries))[,.!\s]+(?:do|make|change|move)\s+(?:that|it)(?:\s+(?:then|please|pls))?\W*$|^\W*(?:没事儿?|没关系|不要紧|不碍事|那么?|好的?|行|嗯|可以)*[，,\s]*(?:就|那就)?(?:这么|这样|按这个|照这个)(?:改|定|办|弄|安排|来|写)(?:吧|了|好了)?\W*$|^\W*(?:行|好的?|可以|嗯|那)[，,\s]*(?:就)?(?:改|定|写|挪)(?:吧|了)\W*$", Loose),
        MeantWhatIf = new(@"^\W*(?:(?:and|so|but|hm+|ok(?:ay)?|then)[,\s]+)*what\s+if\b|^\W*(?:那么?|[，,\s])*(?:要是|如果|假如|万一)[^。]{2,30}(?:呢|会怎(?:么)?样|行(?:吗|不行)|可以吗|撞(?:不撞|吗))[？?。\s]*$", Loose),
        MeantHalfOnly = new(@"^\W*(?:(?:in|at)\s+(?:the\s+)?)?(?:morning|afternoon|evening|night|noon)\W*$|^\W*(?:是|就)?(?:上午|下午|晚上|早上|中午|傍晚)的?(?:吧|啊)?\W*$", Loose),
        MeantOnlyLength = new(@"^\W*(?:(?:it['’]?s|its|it\s+is|about|around|for|like|maybe|just|only|make\s+it|ok(?:ay)?|so)[,\s]+)*(?:an?|half\s+an|one|two|three|four|\d+(?:\.5)?)(?:\s+and\s+a\s+half)?\s*(?:hours?|hrs?|h|minutes?|mins?)(?:\s+(?:and\s+a\s+half|long|only|max))*\W*$|^\W*(?:大概|大约|就|只|要|差不多|估计|一共)*(?:[一二两三四五六七八九十半\d]+个?半?(?:小时|钟头|分钟|刻钟)|半个?小时)(?:左右|吧|就够|就行|够了|长)*\W*$", Loose),
        MeantOfThatDay = new(@"^\W*(?:(?:and|so|ok(?:ay)?|hm+)[,\s]+)*(?:(?:the\s+)?(?:whole|entire|all|full)\s+day|is\s+(?:that|this)\s+(?:all|it|everything)|that['’]?s\s+(?:it|all)(?=\s*\?)|nothing\s+else|(?:what|anything)(?:['’]?s)?\s+else\s+(?:is\s+)?(?:there\s+)?(?:(?:on|for)\s+)?(?:that|the\s+same)\s+day|(?:what|anything)\s+else\s+(?:do\s+i\s+have|have\s+i\s+got)\s+(?:on\s+)?(?:that|the\s+same)\s+day)\W*$|^\W*(?:那么?)?(?:一?整天|全天|一天)都?(?:有?空)?(?:吗|么)?\W*$|^\W*(?:就|只有?)(?:这些|这个|这么多|一个|这一个)(?:了)?(?:吗|么)?\W*$|^\W*(?:那|同一|当)天(?:还)?(?:有)?(?:没有)?(?:什么|啥|别的|其他|其它)(?:的|安排|事情?)?(?:吗|么|没有?)?\W*$", Loose),
        MeantStillToSit = new(@"(?:什么|哪些|哪几?门|几门|啥)(?:还)?(?:没|未)考|没考的(?:有|是|还)|还(?:有|剩)(?:几门|哪些|什么|啥)(?:考试|没考|要考)|\b(?:what|which)\s+(?:exams?|tests?)\s+(?:are\s+(?:still\s+)?left|do\s+i\s+still\s+have|are\s+still\s+to\s+come)\b", Loose),
        MeantBeforeOrAfter = new(@"\bbefore\s+or\s+after\b|\b(?:earlier|later)\s+(?:or\s+(?:earlier|later)\s+)?than\b|(?:之?前|以前|前面)(?:还是|或者?)(?:之?后|以后|后面)|(?:早|晚)于", Loose),
        MeantWhenWords = new(@"\b(?:ok(?:ay)?|then|so|at|on|by|make|it|let['’]?s|lets|say|do|go|with|how|about|the|in|morning|afternoon|evening|night|noon|am|pm|please|pls|is|fine|works?|good|maybe|yes|yea?h?|ya|yup|sure|alright|right|for|me)\b|那么?|就|吧|好的?|的|了|嗯+|行|可以|定|要不|放|在|安排|上午|下午|晚上|早上|中午|傍晚|到时候", Loose),
        MeantOnlyWith = new(@"^\W*(?:(?:and|oh|so|maybe|it['’]?s|its)[,\s]+)*(?:with|w/)\s+(?:my\s+|the\s+)?[A-Za-z][A-Za-z' ]{0,28}\W*$|^\W*(?:还有|是|就)?(?:和|跟|与|同)[^，,。？?说讲去在]{1,8}(?:一起)?(?:[，,\s]*在[^，,。？?]{2,10})?\W*$", Loose),
        // 「九点开始」 names nothing and says nothing of a change: only shown
        MeantSubject = new(@"\b(?:it|that|this|they|the|my|our|its)\b|它|这|那|会|课|考试|安排", Loose),
        MeantAskWords = new(@"\b(?:what|when|where|which|who|whom|whose|why|how|whats|whens|wheres|whos)\b|^\W*(?:is|are|was|were|do|does|did|can|could|will|would|should|may|am|has|have)\b|什么|啥|干嘛|哪|谁|几|多少|怎么|吗|呢|没有|是不是|能不能|多久", Loose),
        MeantMakeIt = new(@"^\W*(?:just\s+)?make\s+it\s+[A-Za-z]{3,12}\W*$", Loose),
        MeantNoteDown = new(@"\b(?:note|write|jot|put|add)\s+(?:it|that|this)\s+(?:down|in|on)\b|\b(?:remind\s+me\s+to|remember\s+(?:it|to))\b(?!\s+(?!do\b)[a-z]+\s+(?:it|that|them|this)\b)|(?:记|写)(?:一?下|一笔|上|着|到)|提醒我", Loose),
        MeantLeaveIt = new(@"^\W*(?:(?:no|nah|ok(?:ay)?|actually|never\s*mind|hm+|then)[,.!\s]+)*(?:just\s+)?(?:keep|leave)\s+(?:it|them|that|this)(?:\s+(?:there|then|for\s+now|as\s+(?:it|they)\s+(?:is|are)))?\W*$|^\W*(?:算了|那|不用了|还是|先|[，,\s])*(?:留着|留下|保留|别删|不删|不取消|不动|不用动|别动|不改|不用改|不变|照旧)(?:吧|了|它|好了)?\W*$", Loose),
        MeantWhatAbout = new(@"^\W*(?:(?:and|so|ok(?:ay)?|hm+|then)[,\s]+)*(?:what|how)\s+about\b|^\W*(?:那么?|[，,\s])*[^，,。？?]{1,10}呢[？?。\s]*$", Loose),
        MeantPartOfDay = new(@"\b(?:morning|afternoon|evening|night|noon|lunch(?:time)?)\b|早上|上午|中午|下午|傍晚|晚上", Loose),
        MeantCancelsOutside = new(@"^\W*(?:please\s+)?(?:cancel|end|stop)\s+(?:the|my|our)\s+(?:\w+\s+)?(?:subscription|membership|order|booking|contract|plan\s+with)\b|取消(?:这个|我的|那个)?(?:订阅|会员|订单|预订|自动续费)", Loose),
        MeantBeforeAfter = new(@"\b(?:before|after|earlier|later)\b|之前|之后|以前|以后|前面|后面|前吗|后吗|[早晚]于|哪个[早晚先]", Loose),
        // "can i skip the group meeting", 「小组会能不去吗」, "can i get one more day for it", 「能不能多给两天」
        MeantMayI = new(@"\b(?:can|could|may|should)\s+(?:i|we)\s+(?:just\s+)?(?:skip|miss|ditch|not\s+(?:go|come|attend)|give\s+.{2,30}\s+a\s+miss)\b|(?:能|可以|能不能|可不可以|可否)(?:不去|不上|逃|翘)[^，,。]{0,10}(?:吗|么|不|啊)?[？?。\s]*$"
            + @"|\b(?:can|could|may)\s+(?:i|we)\s+(?:get|have|ask\s+for|request)\s+(?:an?\s+|one\s+|two\s+|three\s+|\d+\s+|a\s+few\s+|some\s+)?(?:more|extra|additional|longer)\s+(?:days?|weeks?|time)\b|\b(?:get|ask\s+for|request|have)\s+an\s+extension\b"
            + @"|(?:能不能|可不可以|可以|能|可否)(?:再)?(?:多给|宽限|晚交|迟交|晚点交|晚(?:几|一|两)天交|延期|拖)[^，,。]{0,12}[？?。\s]*$", Loose),
        MeantOtherFree = new(@"\b(?:when\s+else|what\s+other|which\s+other|any\s+other|another)\b[^?.]{0,24}\b(?:free|available|open|time|times|slots?)\b|(?:还有|别的|其他|其它|另外)[^，,。？?]{0,8}(?:有空|空闲|时间|时段|空)(?:吗|么|没有?)?[？?。\s]*$", Loose),
        MeantAllDue = new(@"^\W*(?:(?:and|so|ok(?:ay)?|then|hey|hi|right)[,\s]+)*(?:(?:what|which)(?:['’]?s|\s+is|\s+are|\s+do\s+i\s+have)?\s+(?:all\s+|everything\s+|still\s+)?(?:due|(?:the\s+|my\s+)?deadlines?)|when(?:['’]?s|\s+is|\s+are)\s+(?:everything|all\s+(?:of\s+)?(?:it|them|my\s+\w+))\s+due)(?:\s+(?:now|soon|next|again))?\W*$"
            + @"|^\W*(?:那么?|还|都|我|现在|[，,\s])*(?:有(?:什么|哪些|啥)(?:东西|作业|任务)?要交的?|(?:都|全部|各自?)(?:是)?(?:什么时候|哪天|几号)(?:要?交|截止)|截止(?:日期)?都?(?:是)?(?:哪天|什么时候|几号))(?:啊|呢|呀)?[？?。\s]*$", Loose),
        MeantFirstOfThem = new(@"^\W*(?:(?:and|so|ok(?:ay)?|then)[,\s]+)*(?:which|what)\s+(?:one|of\s+(?:them|these|those|the\s+two))\s+(?:(?:is|comes?|goes|should\s+(?:i|we)\s+(?:do|start|finish)|do\s+i\s+(?:do|start)|to\s+do)\s+)?(?:first|earliest|soonest|sooner)\W*$|^\W*(?:那么?|所以|[，,\s])*(?:先做|先弄|先写)?哪(?:一)?(?:个|项|件)(?:要|该|得)?(?:先|最先|最急|最早|在前)(?:做|交|弄|写|到期)?(?:啊|呢|呀)?[？?。\s]*$", Loose),
        MeantOnlyEnd = new(@"^\W*(?:(?:and|so|maybe|like|ok(?:ay)?)[,\s]+)*(?:un)?till?\s+\S.{0,16}$|^\W*(?:一直|就|大概)?(?:到|开到|上到|玩到|弄到)[^，,。]{1,8}(?:点|半|分|刻|结束|为止)(?:吧|了|左右)?\W*$", Loose),
        MeantOnlyPlace = new(@"^\W*(?:(?:and|oh|so)[,\s]+)*(?:it['’]?s\s+|its\s+)?(?:at|in|on)\s+(?:the\s+|my\s+)?[A-Za-z][A-Za-z0-9 ]{1,28}\W*$|^\W*(?:地点|位置|地方)?(?:就|是|就是)?在[^，,。？?什么哪]{2,12}\W*$", Loose),
        MeantLead = new(@"^\W*(?:(?:and|so|ok(?:ay)?|then|also|well)[,\s]+|(?:那么?|还有|再|好的?|嗯)[，,\s]*)+", Loose),
        // two things in one sentence: 「下周哪天有空，我要复习」 is read with its second half
        MeantAlsoSays = new(@"[,，;；。.!！]\s*\S{3,}", Loose),
        MeantToDoEn = new(@"^\W*(?:(?:and|so|ok(?:ay)?|then|right)[,\s]+)*what(?:['’]?s|\s+is|\s+have\s+i|\s+do\s+i(?:\s+still)?(?:\s+have)?)?\s+(?:still\s+)?(?:left|remaining|not\s+done(?:\s+yet)?|to\s+do|undone)(?:\s+for\s+me)?(?:\s+to\s+(?:do|hand\s+in|finish))?(?:\s+(?:now|then))?\s*\??\s*$", Loose),
        MeantToDoZh = new(@"^\W*(?:(?:那么?|所以|现在|我)[，,\s]*)*(?:还)?(?:差|剩|有)(?:下)?(?:的)?(?:什么|啥|哪些)(?:事|任务|作业|东西)?(?:还)?(?:没做完?|没完成|没弄完?|没交|没搞定)?(?:啊|呢|吗|的)?[？?。\s]*$", RegexOptions.CultureInvariant),
        MeantWhichWeek = new(@"^\W*(?:(?:got\s+it|ok(?:ay)?|right|and|so|thanks?|cool)[,.!\s]+)*(?:in\s+)?(?:which|what)\s+week\s+(?:was|is|were|are)\s+(?:that|it|this|they|those)\b|^\W*(?:(?:懂了|知道了|明白了?|好的?|哦|那)[，,\s]*)*(?:这个?|那个?)?(?:是)?(?:在)?第几周(?:的)?(?:来着|啊|呢|讲的?)?\W*$", Loose),
        MeantComesOut = new(@"\b(?:come|comes|coming)\s+(?:out|up)\b|\b(?:tested|examined|examinable)\b|\bin\s+(?:the\s+)?(?:test|exam|quiz|midterm|mid-term|final)\b|会?考(?:到|不考|吗|么|不)|出(?:题|到)|在范围", Loose),
        MeantPlanSays = new(@"^Does\s+(?:the\s+)?plan(?:\s+of\s+[^?]+?)?\s+(?:say\s+anything\s+about|mention)\s+(?<t>.+?)(?:\s+in\s+week\s+\d{1,2})?\s*\??$|^(?:[^，,。？?]{0,24}的?)?计划(?:里|中)?(?:有没有)?(?:写|提到?)(?:了|到)?(?:关于)?(?<t>[^，,。？?]{2,20}?)(?:吗|没有)?[？?]?$", Loose),
        MeantTestIn = new(@"\b(?:Mid-?\s?term(?:\s+test|\s+exam)?|Final(?:\s+exam)?|Quiz\s*\d|Test\s*\d)\b|期中(?:考试)?|期末(?:考试)?|小测验?[一二三四\d]|测验[一二三四\d]", Loose),
        MeantCopied = new(@"还在等你确认|确认后才|still\s+waiting|要交的任务[：:]|Tasks\s+due\s*:|entr(?:y|ies)\s+in\s+your\s+calendar|日历里有\s*\d", Loose),
        MeantSameHour = new(@"\b(?:same|then|after|before|right|first|earliest|slot|free|still|that\s+time|when)\b|那个时间|那时|同一|同样|前|后|完|空|第一|最早|接着", Loose),
        MeantNextDay = new(@"第二天|隔天|次日|转天|\b(?:the\s+)?(?:next|following)\s+day\b|\bthe\s+day\s+after\b(?!\s+tomorrow)", Loose),
        MeantThatOne = new(@"那(?:次|场|个|节|回|一次|一场|一个|天的)|的那|\bone\b|\bthe\s+\w+day\b", Loose),
        MeantEndToo = new(@"\b(?:finish|end|knock\s+off|close)\w*\b[^.;]{0,30}\b(?:too|as\s+well|also)\b|\band\s+(?:finish|end)|(?:结束|下班|收工|散场|走)(?:的(?:点|时间|时候)|时间)?也|也(?:早|提前)[^，,。]{0,4}(?:结束|下班|收工|走)", Loose),
        MeantArrives = new(@"(?:提前|提早|早)[^，,。]{0,8}(?:到|来|去|过去|上班|到岗|开始|开工)(?!\s*[\d一二两三四五六七八九十])|\b(?:come|be\s+there|be\s+in|arrive|show\s+up|start|turn\s+up)\b[^,.]{0,24}\b(?:early|earlier)\b", Loose),
        MeantEndOf = new(@"^(?:Make|Set|Move|Change|Put)\s+the\s+end(?:ing)?(?:\s+time)?\s+of\s+(?<x>.+)$|^把(?<x>.+?)的?结束(?:的)?(?:时间)?(?:改|定|设)(?:到|成|为)?(?<h>.+)$", Loose);

    private static readonly Regex
        // "more than that", 「再晚呢」: how late, right after the rule was told
        MeantLaterStill = new(@"^\W*(?:(?:and|so|what|but|then)\s+)*(?:if\s+(?:it['’]?s\s+|i['’]?m\s+)?)?(?:even\s+)?(?:later|more|longer)(?:\s+than\s+that)?\s*\??\s*$|^\W*(?:那么?)?(?:要是|如果)?(?:再|更)(?:晚|久|迟)(?:一?点|几天|些)?(?:交)?(?:呢|会怎(?:么)?样|怎么办)?[？?。\s]*$", Loose),
        MeantCompares = new(@"\bworth\s+(?:more|less)\b|\bcounts?\s+(?:for\s+)?(?:more|less)\b|\b(?:more|less|bigger|higher)\b[^?]*\b(?:or|than)\b|哪(?:个|一个|项|一项|门)?[^，,]{0,6}(?:多|重|高|少|低)|比[^，,]{2,12}(?:多|重|高|少|低)", Loose),
        // it leans on what was said before
        MeantLeans = new(@"\b(?:it|its|that|this|those|these|they|them|he|she|him|her|there|then|too|also|as\s+well|else|same|other|another|one|ones|instead|plus)\b|^\W*(?:and|so|but|or|ok(?:ay)?|what\s+about|how\s+about|only|just)\b|它|这个|那个|那(?:天|次|场|节|门|里|边|就|么|我)|^\W*(?:那|还有?|再|也|就|只|所以|但是|不过|然后|要不|加上)|第二天|当天|呢[？?。\s]*$|其他|别的|另", Loose);

    // "whenever im free", 「越早越好」, to "which day?": when there is time is told, and the question stays
    private static readonly Regex
        MeantAskFree = new(@"\bfree\b|有空", Loose),
        MeantAnyFree = new(@"\b(?:free|possible|any\s*time|whenever|soonest|earliest)\b|有空|越早|尽早|尽快|随便|都行", Loose);

    private static readonly Regex
        MeantWhereThat = new(@"^\W*(?:(?:fine|ok(?:ay)?|so|and|then|well|alright|right|sure)[,\s]+)*(?:(?:which|what)\s+button|where(?:['’]?s|\s+is)\s+(?:the|that)\s+button)(?:\s+(?:is\s+(?:it|that)|do\s+i\s+(?:press|click|use)))?(?:\s+then)?\W*$|^(?:那|行|好吧?|嗯|[，,\s])*(?:是)?(?:点|按)?哪(?:个|一个)(?:按钮|键)(?:啊|呢)?[？?。\s]*$|^\W*(?:(?:and|so|ok(?:ay)?|but|oh)[,\s]+)*(?:where(?:['’]?s|\s+is|\s+do\s+i\s+(?:find|see|do))\s+(?:that|it|this|the\s+page)|where|how(?:\s+do\s+i(?:\s+(?:do|get\s+(?:to|there)))?(?:\s+(?:that|it|there))?)?)\s*\??\s*$|^\W*(?:那|是|在|这个?)*(?:哪(?:里|儿)?|怎么(?:弄|删|做|点|去|找)?)(?:啊|呢|呀)?[？?。\s]*$", Loose),
        MeantOnThePage = new(@"on\s+the\s+(?:Calendar|Tasks)\s+page|in\s+your\s+tasks\.\s+Delete|在日历页做|在「?任务」?(?:页|里)[^。]{0,12}删|di\s+halaman", Loose);

    // "help me write an email to Dr. Tan": a text to be written, and no question about the mail that came
    private static readonly Regex MeantWritesMail = new(@"\b(?:write|draft|compose|help\s+me\s+(?:with|to)|need|send)\b[^.?!\n]{0,24}\b(?:an?|the|my|short|quick|polite)\b[^.?!\n]{0,16}\b(?:e-?mail|mail|letter)\b|(?:写|拟|编|起草|回)[^，,。？?]{0,6}(?:邮件|信)|\b(?:tulis|karang)\w*\b[^.?!\n]{0,16}\b(?:emel|e-?mel|surat)\b", Loose);

    /// <summary>The answer to a sentence whose meaning was read and has passed the checks; null and it goes on as before.</summary>
    private async Task<ChatReply?> MeantAsync(string typed, ChatTurn? turn, CancellationToken ct)
    {
        var said = typed.Trim();
        if (_meant is null)   // SaidInFull.cs
        {
            _saidNow = (_turnNo, said);
            _leftTask = CurrentFrame is { Source: "typed", IsTask: true, Waiting: "due", StagedIds.Count: 0, Title.Length: > 1 } asked7 ? (asked7.Title, _turnNo) : null;   // TaskFlow.cs
            if (_changeWhen is not null && _turnNo - _changeWhenAt <= 1) _whenAskedAt = _turnNo;
            _askedOf = _changeWhen is { } open && (open.With is not null || open.Half is not null) && _turnNo - _changeWhenAt <= 1 ? (_turnNo, $"{open.With?.Said} {open.With?.DateWords} {open.Half}") : null;
        }

        if (CanUnderstand && _meant is null && ClassifyByModel && _letterAsked is null && (AsSaid(said) ?? OkSaid(said)) is { } asSaid)
        {
            _turnNo++;
            var letter = PlainLetter(asSaid);
            var route = new RouteTrace("chat", "letter", null, "", 0, [], null, true, false, null, null);
            NoteSaid(said);
            Remember(said, letter.Answer, withOwnNotes: false);
            RecordRequest(said, new Trace { Model = "program:letter" }, letter.Answer, route);
            _wrote = letter.Answer;
            return letter with { Route = route };
        }

        // "quiz me on transactions", 「给我出两道选择题」; and what is asked about questions just written (Pieces.cs)
        MeantTurn? ofPiece = null;
        if (CanUnderstand && _meant is null && ClassifyByModel && CurrentFrame is not { Waiting: not "none" })
        {
            _turnNo++;
            var ofIt = OfPiece(said);
            // "B A B" is of no language: the one the questions are in
            using var inTongue = PromptLanguage.AnswerIn(_piece is { Questions: true } asked0 && said.Length <= 40 && !Regex.IsMatch(said, @"[A-Za-z]{2}|\p{IsCJKUnifiedIdeographs}") ? asked0.Text.Any(SearchTerms.IsCjk) ? "zh" : "en" : AnswerLanguage.IsMalaySaid(said) ? "ms" : AnswerLanguage.Of(said) is "en" ? "en" : "zh", said);
            var piece = (AnswerOfPiece(said) ?? MarkedPiece(said)) is { } line ? Program(said, new ChatReply(line, []) { ByProgram = true }, "piece")
                : SubjectOfPiece(said) is { } withSubject ? await PieceAsync(withSubject, null, ExerciseAsked(_subjectAsked!.Value.Said), ct).ConfigureAwait(false)
                : MorePiece(said) ? await PieceAsync(said, null, _piece!.Questions, ct).ConfigureAwait(false)
                : !ofIt && ExerciseAsked(said) && !SaysDay(said) && NotesNotThere(said) is null ? await PieceAsync(said, null, true, ct).ConfigureAwait(false)
                : PieceByForm(said) ? await PieceAsync(said, null, false, ct).ConfigureAwait(false) : null;
            if (piece is null && AnswersPiece(said)) piece = await CheckedAnswersAsync(said, ct).ConfigureAwait(false);
            if (piece is not null)
            {
                NoteSaid(said);
                (_saidIn, _rawSaid) = (typed, typed);
                if (ofIt && _piece is { } talked) (_wrote, _piece) = (talked.Text, talked with { Turn = _turnNo });
                return piece;
            }

            _turnNo--;
            if (ofIt) ofPiece = new MeantTurn(new Meaning(MeaningReader.Know, string.Empty, [said]), said, false);
            else if (await OfTheTextAsync(said, ct).ConfigureAwait(false)) ofPiece = new MeantTurn(new Meaning(MeaningReader.Text, string.Empty, []), said, false);
            else if (MeantResolve.IsMatch(said)) ofPiece = new MeantTurn(new Meaning(MeaningReader.Chat, string.Empty, []), said, false);
        }

        MeantTurn? meant;
        _turnNo++;   // the turn that begins now: what was shown or asked just before belongs to the one before it
        try
        {
            // 「算了，下次是什么时候」, "never mind, when is the next one": the question that was open is over
            if (CurrentFrame is { Waiting: not "none", StagedIds.Count: 0 } && MeantForget.Match(said) is { Success: true } forgot && said[forgot.Length..].Trim() is { Length: > 3 } next1 && AsksByForm(next1)) (_frame, _changeAsk) = (null, null);
            // "What time?", "make it fun": a word back, and the question once more
            meant = ofPiece ?? (CurrentFrame is { Waiting: not ("none" or "title") } && MeantMakeIt.IsMatch(said) && !SaysWhen(said) && CanUnderstand && _meant is null ? new MeantTurn(new Meaning(MeaningReader.Chat, string.Empty, []), said, false)
                : await ReadMeaningAsync(said, ct).ConfigureAwait(false));
            // 「图书馆关门了」, "the library is closed", while the program waits for an hour: told, and no question about the library
            if (meant is { Read.Kind: MeaningReader.Ask or MeaningReader.Outside } && !(meant.Read.Kind == MeaningReader.Ask && meant.Read.Say.All(x => MeantAskFree.IsMatch(x)) && MeantAnyFree.IsMatch(said)) && CurrentFrame is { Waiting: not "none" } && !AsksByForm(said) && !said.EndsWith('?') && !said.EndsWith('？') && !MeantAskWords.IsMatch(said))
                meant = meant with { Read = new Meaning(MeaningReader.Chat, meant.Read.Lean, []) };
        }
        finally
        {
            _turnNo--;
        }

        if (meant is null) return null;
        var kept = meant.Read;
        NoteMeant($"{kept.Kind}{(kept.Kind == MeaningReader.Order && !meant.Orders ? " (shown only)" : string.Empty)} | {string.Join(" // ", kept.Say)}");
        NamedByReading(kept);
        LetGoOfOpen(kept);   // Doubt.cs
        _meant = meant;
        try
        {
            if (PieceWanted(said, kept) && !MeantForSomebody.IsMatch(said) && (_piece is { } made && _wrote == made.Text || !MeantForSomebody.IsMatch(kept.Say.FirstOrDefault() ?? string.Empty)))
            {
                _turnNo++;
                if (await PieceAsync(said, kept.Say.FirstOrDefault(), false, ct).ConfigureAwait(false) is { } piece)
                {
                    NoteSaid(said);
                    (_saidIn, _rawSaid) = (typed, typed);
                    return piece;
                }

                _turnNo--;
            }

            if (kept.Kind == MeaningReader.Text && (_wrote is not null || MeantForSomebody.IsMatch(said) || MeantForSomebody.IsMatch(kept.Say.FirstOrDefault() ?? string.Empty)) && await WholeTextAsync(meant, ct).ConfigureAwait(false) is { } text) return text;
            ChatReply? whole = null;
            whole = await AllOfAsync(CarriedOut(kept, said), turn, ct).ConfigureAwait(false);

            if (ofPiece is { Read.Kind: MeaningReader.Know } && _piece is { } talked) (_wrote, _piece) = (talked.Text, talked with { Turn = _turnNo });   // "another one" after it is still about those questions
            return whole;
        }
        finally
        {
            _meant = null;
        }
    }

    /// <summary>「加上截止是周日晚上」, 「别说生病」, "mention its for the quiz", right behind a text: what is to be in it or not, and no entry and no task.</summary>
    private async Task<bool> OfTheTextAsync(string said, CancellationToken ct)
    {
        if (_wrote is not { Length: > 0 } text || said.Length > 90 || said.Contains('\n') || AsksByForm(said) || SaysDay(said) && (HourSaid.IsMatch(said) || BareHourIn(said) is not null)) return false;
        var chinese = said.Any(SearchTerms.IsCjk);
        if ((chinese ? MeantInTextZh : MeantInTextEn).Match(said) is not { Success: true } part) return false;
        // 「删掉小组会」, after a message about something else: the entry
        var named = SaidWhole(said, await NamesThereAsync(ct).ConfigureAwait(false));
        return named.Count == 0 || named.Any(n => text.Contains(BareName(n), StringComparison.OrdinalIgnoreCase)) || !part.Groups["drop"].Success;
    }

    private static readonly Regex
        MeantInTextEn = new(@"^\W*(?:(?:and|also|oh|ok(?:ay)?|please|pls|but|maybe|btw|can\s+you|could\s+you)[,\s]+)*(?:ask\s+(?:him|her|them|when|if|what|how|why|where|whether|for)\b|tell\s+(?:him|her|them)\b|add\s+(?:that|in\s+that|an?\s+(?:line|sentence|thank|sorry|note|joke|bit))|mention|say\s+(?:that|its|it['’]s|it\s+is|i\b|im\b|we\b|sorry|thanks?)|include\s+(?:that|the|my|a)|put\s+in\s+that|don['’]?t\s+(?:mention|say|tell|write|use|include)|do\s+not\s+(?:mention|say|use)|leave\s+out|(?<drop>take\s+out|remove|delete|drop|cut)\s+(?:the\s+)?(?:part|line|last|first|bit|word|sentence|bye|greeting|name|subject)|without\s+(?:the|mentioning))\b", Loose),
        MeantInTextZh = new(@"^(?:再|也|还|对了|然后|顺便|记得|帮我|请|最后|开头|结尾|里面|[，,\s])*(?:问(?:一下|一声|问|他们?|她们?|清楚)(?=\S)|告诉(?:他们?|她们?)(?=\S)|加上|补上|补充(?:一下)?|写上|写明|加一?(?:句|段|行)|说一?下|说明|提一?下|提到|提提|强调|别说|别写|别提|别加|别用|不要说|不要写|不要提|不要加|不要用|不用说|不用提|不用写|(?<drop>去掉|删掉|删了|拿掉|把.{1,8}?(?:去掉|删掉|删了|拿掉)))(?=\S|$)", RegexOptions.CultureInvariant);

    private static readonly Regex
        MeantForSomebody = new(@"\b(?:messages?|msg|texts?|e-?mails?|mail|letter|note|reply|invitation|invite|wish(?:es)?|congrat\w*|dm|whatsapp|apolog\w*)\b|\b(?:tell|ask|remind|thank|let|inform)\s+(?!me\b|us\b)[A-Za-z]|消息|短信|信息|邮件|写(?:封|个)?信|祝福|贺卡|便条|字条|纸条|留言|通知|告诉|转告|问问|问一?下|回复|(?:给|跟|和|对|向)(?!我(?:写|说|发|出|来|做|列|编|拟|想))[^，,。]{1,8}?(?:写|说|发|道歉|请假|回)", Loose),
        // the whole of a piece of work that is handed in: not written for the student
        MeantHomework = new(@"\b(?:do|write|finish|complete|make)\s+(?:up\s+)?(?:my|the|this|our|all\s+(?:of\s+)?my)\s+(?:whole\s+|entire\s+)?(?:[\w]+\s+){0,2}?(?:homework|assignments?|lab\s+reports?|reports?|essays?|coursework|tutorials?|project)\b|(?:帮|替|给)我?[^，,。]{0,6}(?:写完?|做完?|完成|搞定)[^，,。]{0,6}(?:作业|实验报告|实验[一二三四五六]?报告|报告|论文|大作业|课设)|(?:把|将)[^，,。]{0,6}(?:作业|报告|论文)[^，,。]{0,4}(?:写|做)(?:了|完|好|掉)", Loose),
        MeantPartOfIt = new(@"\b(?:outline|plan|structure|title|intro\w*|opening|ideas?|start|part|section|summary|abstract|check|better|improve|look\s+at|how\s+to|help\s+me\s+(?:start|with))\b|提纲|大纲|结构|开头|题目|标题|思路|怎么写|怎么做|摘要|改|检查|看看|一段|哪些|时间|安排|计划|任务|截止|提醒", Loose);

    /// <summary>"can u just do my lab report for me": the whole of a piece of work that is handed in, and no part of it, no day and no reminder.</summary>
    private bool HomeworkAsked(string said) => said.Length <= 90 && !said.Contains('\n') && !MeantTimeKept.IsMatch(said) && MeantHomework.IsMatch(said) && !MeantDeclines.IsMatch(said) && !MeantPartOfIt.IsMatch(said) && !SaysWhen(said) && MeantDoItForMe.IsMatch(said);

    // 「那天下午帮我排两个小时写报告」, "block 2 hours for my essay": time for it, and nobody is to write it
    private static readonly Regex MeantTimeKept = new(@"(?:排|安排|留|抽|空出?|腾)(?:出)?[^，,。]{0,4}(?:小时|分钟|钟头|时间|上午|下午|晚上)|\b(?:block|schedule|set\s+aside|reserve|keep|plan|slot|put\s+in)\b[^.?!]{0,24}\b(?:hours?|minutes?|mins?|hrs?|time|morning|afternoon|evening)\b", Loose);

    // 「替我婉拒一下，同学让我帮他写作业」: a message, and no homework of the student's
    private static readonly Regex MeantDeclines = new(@"婉拒|拒绝|回绝|推掉他|推掉她|\bdeclin(?:e|ing)\b|\bsay(?:ing)?\s+no\b|\bturn\s+(?:him|her|them)\s+down\b|\brefuse\b", Loose);

    private static readonly Regex MeantDoItForMe = new(@"\bfor\s+me\b|\b(?:can|could|will|would)\s+(?:you|u|ya)\b|^\W*(?:please\s+|pls\s+|just\s+)*(?:do|write|finish|complete|make)\s+(?:up\s+)?(?:my|the|this)\b|帮我|替我|给我(?:写|做)|你(?:来)?(?:写|做)", Loose);

    /// <summary>A turn that writes a text, counted like any other.</summary>
    private async Task<ChatReply?> WholeTextAsync(MeantTurn meant, CancellationToken ct)
    {
        _turnNo++;
        if (await MeantTextAsync(meant, ct).ConfigureAwait(false) is { } text)
        {
            (_saidIn, _rawSaid) = (meant.Typed, meant.Typed);
            return text;
        }

        _turnNo--;
        return null;
    }

    // the first sentence of a talk is on its way through the rules; they left it over; they have had their turn
    private bool _rulesOnly, _leftOver, _rulesTried, _pagesOwn;
    private int _waitingAtHead;

    /// <summary>A later sentence that says everything itself: the rules read it first, and what they leave over is read by the model after all (12-27: such a sentence had moved the final exam by a guess of the rules).</summary>
    private bool _gated;

    /// <summary>The rules are reading, and this turn has put down, changed and asked nothing yet.</summary>
    private bool LeavesOver => _rulesOnly && !_pagesOwn && _atOnce.Count == 0 && Gate.Pending().Count == _waitingAtHead;

    /// <summary>Nothing was talked of before, or long ago, and a model is there that could be asked: the rules read it first.</summary>
    private bool StandsAtTheHead(string said) =>
        SaidThisTurn(said) && CanUnderstand && said.Trim() is { Length: > 1 and <= 260 } words && !words.Contains('\n') && CurrentFrame is not { Waiting: not "none" } && _wrote is null && !ExerciseAsked(words) && !PieceByForm(words) && !MeantResolve.IsMatch(words)
        && !_talkSoFar.Any(t => FrameClock() - t.At <= TimeSpan.FromMinutes(10)) && !MeantNotForRules.IsMatch(words) && !((ReadsBeside ?? TrainedReader) && (MeantOpen(words) || AdForReader(words))) && NotedAtHead(words);

    /// <summary>The words of the turn are kept as it begins, also where the rules read first and no reading is asked for (SaidInFull.cs). Always true.</summary>
    private bool SaidThisTurn(string said)
    {
        _saidNow = (_turnNo, said.Trim());
        return true;
    }

    // the turn in which the sentence was one that a reading is asked for (no answer to a question of the program, no button, no mail): what the rules do with it alone may be looked at once more (Doubt.cs)
    private int _wantedTurn = -1;

    private bool NotedAtHead(string words)
    {
        if (MeaningWanted(words)) _wantedTurn = _turnNo + 1;
        return true;
    }

    /// <summary>No rule answers it: the turn is taken back before a model is asked anything, and nothing has been written.</summary>
    private ChatReply LeftOver()
    {
        _leftOver = true;
        return ChatReply.Of(string.Empty);
    }

    // "ask Ben if he wants to swap shifts with me on sunday", 「不用交了，把那个任务删掉」: the rules saw a plan in it
    private static readonly Regex MeantNotForRules = new(@"我(?:就)?(?:说|答应|回|跟[他她]说)(?:了)?(?:行|可以|好|没问题|同意)(?:的|了|啊)?\W*$|\bi\s+(?:said|told\s+(?:him|her|them))\s+(?:it['’]?s\s+|that['’]?s\s+)?(?:yes|ok(?:ay)?|fine|sure|no\s+problem)\W*$|\bi\s+agreed\W*$|\b(?:slots?|openings?|vacanc(?:y|ies)|cancellation)\b[^?\n]*\b(?:take\s+(?:it|that)|i['’]?ll\s+take|grab\s+(?:it|that)|(?:book|go\s+for)\s+(?:it|that)|said\s+(?:yes|ok))\b|(?:空位|空档|有号|空号|名额)[^？?\n]*(?:要了|约了|就它|就这个|拿下|定了|就约|就去)|"
        + @"^\W*(?:(?:hey|hi|ok(?:ay)?|please|pls|can\s+you|could\s+you)[,\s]+)*(?:ask|tell|let|remind|thank|invite|write|draft|text|message|wish|congratulate)\s+(?!me\b|us\b)(?!.*\bby\s+(?:mon|tue|wed|thu|fri|sat|sun|tomorrow|tonight|the\s+\d|next\s|\d))[A-Za-z]|^\W*(?:(?:帮我|麻烦|请|你)\s*)*(?:给|跟|对)[^，,。\s]{1,8}?(?:写|发|回|编|留)(?:一?[句条段个封]|一下|消息|信息|话|言)|(?:不用|不要|取消)[^，,。]{0,8}了?[，,].*(?:删|去掉|取消)|帮我(?:问|告诉|跟)"
        // "she wants flowers, remind me the day before", 「只记值班就行」, 「得取消，记任务」 (12-27)
        + @"|^\W*(?!.*\b(?:exam|test|quiz|meeting|due)\b)[^,.]{4,50}[,.]\s*(?:so\s+)?(?:pls\s+|please\s+)?remind\s+me\s+(?:about\s+(?:it|that)\s+)?(?:the\s+(?:day|night)|a\s+day|one\s+day|\d+\s+days?)\s+before\W*$|^[^，,。]{2,20}[，,]\s*(?:前一天|提前一天|头一?天)(?:记得|再)?提醒我(?:一下|一声)?\W*$|只(?:要|用)?(?:记|加|放|写)[^，,。]{1,12}?(?:就行|就好|就可以|即可|就够)|取消[^，,。]{0,4}[，,]\s*(?:帮我)?(?:记|加|放)(?:个|一个|进|到|成)?(?:任务|待办)", Loose);

    // "i was going to ask for it to be moved to friday, but i have thought better of it", 「听说改周四 又听说没改」, "thurs or next tue, he not sure yet": the rules took these for changes and wrote three of
    // eight into the calendar; a trained reader hears them first. 「都」 and "both": two things at once, and the rules changed one of them (12-27, practice talks by three writers).
    private static readonly Regex MeantWonders = new(@"\bwonder(?:ing|s|ed)?\b|\bup\s+to\s+(?:me|you|us)\b|\bkeep\s+it\s+(?:on\s+)?(?:mon|tue|wed|thu|fri|sat|sun)|\bwants?\s+(?:my|our)\b|\bi['’]?d\s+(?:get|have)\b|在想|纠结|随我|看我", Loose),
        MeantStaysPut = new(@"还是|不[换改挪动调]了?|别[换改挪动调]|留在|\b(?:leave|stay|keep|remain)\b|\bnot\s+(?:mov|chang)", Loose),
        MeantRenames = new(@"^(?:把)?.{1,40}?(?:的名字)?(?:改成|改名|改叫|叫)(?!线上|网上|全天|单独|在线|半天|一天|整天|每)(?!.{0,3}\d|[半一两二三四五六七八九十俩仨]{1,3}个?半?(?:小时|钟头|分钟|刻钟|钟))|^(?:rename|call|change\s+the\s+name)\b", Loose),
        MeantNameSaid = new(@"名字|名称|改名|改叫|叫做?|标题|题目|\b(?:call(?:ed)?|name[ds]?|rename[ds]?|titled?)\b", Loose);

    /// <summary>
    /// The words leave it open whether it is so ("apparently", "maybe"), and no other part of them gives a plain order: "bus strike on tuesday apparently. move our meeting to thursday 3pm like normal".
    /// How many marks are lost at most when both quizzes go wrong is a sum, not something open (12-27).
    /// </summary>
    private static bool MeantOpen(string words) => MeantUnsettled.IsMatch(words) && !MeantMarksLost.IsMatch(words) && !MeantTouchNot.IsMatch(words) && !Regex.Split(words, @"(?<=[a-z0-9)][.!?;])\s+|[。！？；]", Loose).Any(p => MeantPlainOrder.IsMatch(p.Trim()) && !MeantUnsettled.IsMatch(p));

    private static readonly Regex
        MeantPlainOrder = new(@"^(?:so\s+|ok(?:ay)?\s+|then\s+|please\s+|pls\s+|can\s+(?:you|u)\s+)*(?:move|push|shift|put|add|make|set|cancel|delete|remove|rename|book|schedule)\s+\S+\s+\S|^(?:那|就|请|帮我|麻烦)*把.{1,20}(?:改|移|挪|换|推|提)", Loose),
        MeantTouchNot = new(@"别(?:动|改|挪)|不(?:用|要|必)(?:动|改|挪)|\b(?:do\s*n['’]?t|dont|no\s+need\s+to)\s+(?:touch|change|move)\b", Loose),
        MeantMarksLost = new(@"\bhow\s+(?:much|many)\b.*\b(?:lose|lost|marks?|points?|left|percent)\b|\b(?:lose|marks?)\b.*\bat\s+most\b|(?:丢|扣|损失|剩).{0,4}(?:多少|几)分?|最多.{0,6}分", Loose);

    private static readonly Regex MeantUnsettled = new(@"\b(?:maybe|perhaps|possibly|might|not\s+(?:sure|certain|decided|settled|confirmed|fixed)|unsure|undecided|haven['’]?t\s+decided|(?:was|were)\s+(?:going|gonna|about)\s+to|thought\s+better|i\s+hear[d]?|apparently|supposedly|rumou?rs?|whether|both)\b"
        + @"|\b(?:mon|tue|wed|thu|fri|sat|sun)[a-z]*\s+or\s+(?:next\s+)?(?:mon|tue|wed|thu|fri|sat|sun)|可能|也许|或许|说不定|不一定|不确定|没定|没说|没准|听说|据说|又说|本来(?:想|要|打算)|都(?:要|得|给我)?(?:改|挪|推|移|换|提前|延|往)", Loose);

    private static readonly Regex MeantOfMails = new(@"^\W*(?:(?:please|pls|can\s+you|could\s+you|just|now|ok|and|then)[,\s]+)*(?:show|read|open|check|find|list|look|get|fetch|search|summar\w*|add|put|save|import|mark|delete|forward|answer|reply|translate)\b[^.?!]{0,40}\b(?:e-?mails?|mails?|inbox|messages?)\b|\b(?:the|this|that|my|first|second|third|last|latest|new|unread)\s+(?:\w+\s+)?(?:e-?mails?|mails?)\b"
        + @"|(?:看|查|找|读|打开|列|收|拉|刷新|翻|总结|概括|翻译|加|放|存|记|导|标|删|回)[^，,。？?]{0,8}(?:邮件|来信|信箱|邮箱|[封这那]信|封)|(?:第.{1,2}|[这那上下几])封|邮件(?:里|说|写|的)|信(?:里|上)(?:说|写|的)", Loose);

    // 「顺便买个本子」, "also pick up the parcel": one more thing to do, said without a day
    private static readonly Regex MeantAlsoDo = new(@"^\W*(?:顺便|顺路|还要|还得|另外|对了|再)[，,\s]*(?:再|要|得|去|帮我)?(?:买|取|拿|寄|还|交|打|问|带|借|订|写|约|洗|剪|修|印|填|报|退|领|送)(?!了|过)[^，,。？?]{1,16}\W*$|^\W*(?:(?:and|also|oh|plus|then)[,\s]+)+(?:i\s+(?:need|have|got|gotta)\s+(?:to\s+)?)?(?:buy|pick\s+up|return|send|print|call|pay|book|order|fetch|collect|drop\s+off|submit|hand\s+in|borrow|post)\s+[^?,]{2,50}$", Loose);

    // 「我要多运动」, "i should drink more water": said of oneself, and no task with a last day
    private static readonly Regex MeantResolve = new(@"^\W*(?:(?:最近|以后|今后|新年|明年|从今天起)[,，]?)?我(?:以后|真的|最近|也)*(?:要|得|应该|想|需要|该)(?:多|少|早点儿?|早些|好好)(?!带|买|拿|交|准备|加|订)[^，,。\d]{1,8}\W*$|^\W*(?:(?:next\s+year|from\s+now\s+on|this\s+year)[,\s]+)?i\s+(?:(?:really|just|also)\s+)*(?:need|want|have|ought|should|must|gotta)\s*(?:to\s+)?(?:[a-z]+\s+){0,3}(?:more|less|earlier|better|healthier|harder)(?:\s+(?:water|exercise|sleep|vegetables|often|sugar|coffee|time\s+outside))?\W*$", Loose);

    /// <summary>
    /// A wording the program writes out in plainer words itself ("no wait dont", 「还是改吧」, "and both quizzes together", 「那下午我就空了吧」): on two sets of talks it had never seen these steps
    /// were right 26 times of 26, and a model that wrote the sentence anew lost some of them (12-26). Read without a trace: the turn stands as it stood.
    /// </summary>
    private async Task<string?> KnownWordingAsync(string said, CancellationToken ct)
    {
        if (said.Length > 160 || said.Contains('\n')) return null;
        if (FbTakesAlong.Match(said) is { Success: true } along && !FbPerson.IsMatch(along.Groups["x"].Value)) return null;   // 「带上U盘」 is no 「带上她妹妹」 (FromBefore.cs)
        var stood = StandsAt();
        if (CurrentFrame is { Waiting: not "none" } asking)
        {
            // 「那几天别给我排东西」, "and add his sister", while a question of the program waits (Worked.cs)
            var (name0, english0, date0, dateWords0) = (asking.Title, !said.Any(SearchTerms.IsCjk), asking.Date, asking.DateWords);
            try { return await WhileAskedAsync(PlainTimes(said, FrameClock()), asking, english0, ct).ConfigureAwait(false) is { } answers && (answers.Trim() != said.Trim() || asking.Title != name0) ? answers : null; }
            finally { (asking.Title, asking.Date, asking.DateWords) = (name0, date0, dateWords0); BackTo(stood); }
        }

        try
        {
            var known = await AheadOfAllAsync(DeedAsTask(said), ct).ConfigureAwait(false);
            // 「批改作业这件事给我排个计划吧」, 「台灯那件也挪到同一天好了」: another spelling of the name is no wording that is known, and "a plan" was taken for another day (12-27)
            if (known.Trim() != said.Trim() && (ReadsBeside ?? TrainedReader) && (TbPlanWords.IsMatch(said) || TbSameDay.IsMatch(said))) return null;
            if (known.Trim() != said.Trim() && NwReader && NwOnlyNamed(known, said, await NamesThereAsync(ct).ConfigureAwait(false))) return null;
            if (known.Trim() != said.Trim() && NwReader && FwCanMove.IsMatch(said)) return null;   // 「看房那个能不能提前到三点？房东刚说的」: "before three" was made of it (12-28)
            if (known.Trim() != said.Trim()) return known;
            var inEnglish = !said.Any(SearchTerms.IsCjk);
            return await StaysAsync(said, inEnglish, ct).ConfigureAwait(false) is not null ? "it stays" : await SameWayAsync(said, inEnglish, ct).ConfigureAwait(false) ?? OfThePlan(said, inEnglish);
        }
        finally
        {
            BackTo(stood);
        }
    }

    /// <summary>What the time is called that is kept for a thing: a task by its own name, an exam 「复习…」, "revise for the …", so that nobody takes it for the exam itself.</summary>
    private static string TimeFor(string name, bool task, bool english) => !task && (KindExam.IsMatch(name) || MeantExamName.IsMatch(name)) ? (english ? "revise for the " : "复习") + name : name;

    private static readonly Regex MeantExamName = new(@"\b(?:exams?|tests?|quiz(?:zes)?|finals?|mid-?terms?)\b|考试|测验|小测|期末|期中", Loose);

    /// <summary>The words as they stand for a day: 「周五」 of the week that was just looked at is that Friday (Follows.cs).</summary>
    private string InItsWeek(string said) => SaysDay(said) && !AsksToDelete(said) && !ChangeAsked.IsMatch(said) ? InWeekSpoken(said) : said;

    /// <summary>
    /// What was typed as the program reads it: in one spelling ("fri", 「明儿」, a full stop behind it, a space for a comma: OneSpelling.cs), with the days and hours as the rules read them
    /// ("thurs", 「差五分三点」). The model is given the words as they were typed.
    /// </summary>
    private async Task<string> AsReadAsync(string typed, CancellationToken ct)
    {
        _seTyped = typed;   // Series.cs
        _arThings = NwReader && typed.Length <= 260 && ArNeedsAll(OneSpelling.Of(typed)) ? await PaAllAsync(ct).ConfigureAwait(false) : [];   // Around.cs
        var names = await NamesThereAsync(ct).ConfigureAwait(false);
        // "I've got report 3 in the morning", of "Lab report 3": its number is no hour (12-28)
        return InItsWeek(PlainTimes(NoNumbers(OneSpelling.Of(typed, names), names, ","), FrameClock()).Trim());
    }

    // the names that readings gave to new things in this talk: "change clothes", 「换衣服」 begins like an order and is the thing's name all the same
    private readonly HashSet<string> _namedByReading = new(StringComparer.OrdinalIgnoreCase);

    private void NamedByReading(Meaning read)
    {
        if (read.Kind != MeaningReader.Order) return;
        foreach (var one in read.Say)
        {
            var (bare, chinese) = (Regex.Replace(one.Trim(), @"[.。]+$", string.Empty), one.Any(SearchTerms.IsCjk));
            if (VerbOf(bare, chinese) is "add" or "task" && NewName(bare, chinese) is { Length: > 1 } name) _namedByReading.Add(PlannerTools.SplitPlace(name).Title.Trim());
        }
    }

    /// <summary>The plain sentences of an order or a question in the same one spelling as the student's own words (「提前半个钟」, "to tmr"): what is carried out is read by the same rules.</summary>
    private async Task<Meaning> SpelledAsync(Meaning read, CancellationToken ct)
    {
        if (read.Kind is not (MeaningReader.Order or MeaningReader.Ask) || read.Say.Count == 0) return read;
        var names = await NamesThereAsync(ct).ConfigureAwait(false);
        return read with { Say = [.. read.Say.Select(one => OneSpelling.Of(one, names))] };
    }

    private static readonly Regex MeantDayThenRange = new(@"\sto\s+\S.*?\s(?<r>from\s+(?<a>\d{1,2})(?:[:.](?<am>\d{2}))?\s*(?<ap>am|pm)?\s+to\s+(?<b>\d{1,2})(?:[:.](?<bm>\d{2}))?\s*(?<bp>am|pm)?)\s*\.?\s*$", Loose);

    /// <summary>"from 8 to 10", "from 8 am to 10 am" as "from 08:00 to 10:00": the half of the day that was written, or the one whose start is nearer to the hour the thing has now.</summary>
    private static string? ClockRange(Match m, TimeOnly now)
    {
        if (!int.TryParse(m.Groups["a"].Value, out var a) || !int.TryParse(m.Groups["b"].Value, out var b) || a > 23 || b > 24) return null;
        var (am, bm) = (m.Groups["am"].Success ? m.Groups["am"].Value : "00", m.Groups["bm"].Success ? m.Groups["bm"].Value : "00");
        var (ap, bp) = (m.Groups["ap"].Success ? m.Groups["ap"].Value.ToLowerInvariant() : null, m.Groups["bp"].Success ? m.Groups["bp"].Value.ToLowerInvariant() : null);
        static int In(int h, string half) => half == "pm" ? h % 12 + 12 : h % 12;
        static string Other(string half) => half == "pm" ? "am" : "pm";
        bool Good((int From, int To) x) => x.To > x.From && x.To <= 24;
        (int From, int To) at;
        if (a > 12 || b > 12) at = (a, b);
        else if (ap is not null && bp is not null) at = (In(a, ap), In(b, bp));
        else if (bp is not null) at = Good((In(a, bp), In(b, bp))) ? (In(a, bp), In(b, bp)) : (In(a, Other(bp)), In(b, bp));
        else if (ap is not null) at = Good((In(a, ap), In(b, ap))) ? (In(a, ap), In(b, ap)) : (In(a, ap), In(b, Other(ap)));
        else
        {
            // no half of the day was written: before noon, after noon, or from before noon into the afternoon ("from 11 to 1"); the one whose start is nearer to the hour the thing has now
            var ways = new[] { (In(a, "pm"), In(b, "pm")), (In(a, "am"), In(b, "am")), (In(a, "am"), In(b, "pm")) }.Where(Good).ToList();
            if (ways.Count == 0) return null;
            at = ways.OrderBy(w => Math.Abs(w.Item1 - now.Hour)).First();
        }

        return Good(at) ? $"from {at.From:00}:{am} to {(at.To == 24 ? "23:59" : $"{at.To:00}:{bm}")}" : null;
    }

    private static readonly Regex EndsForMe = new(@"\bfor\s+me\s*[.!]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private async Task<MeantTurn?> ReadMeaningAsync(string asTyped, CancellationToken ct)
    {
        if (ArOwn(asTyped))
        {
            NoteMeant("the program's own words, and nobody is asked: " + _ownHead);
            // two orders in one: 「对调一下」 of two cards (EverydayMore.cs)
            return new MeantTurn(new Meaning(MeaningReader.Order, string.Empty, [.. asTyped.Split(" // ").Select(o => o.Trim().TrimEnd(ArDots) + (asTyped.Any(SearchTerms.IsCjk) ? "。" : "."))]), asTyped, true);
        }

        if (!MeaningWanted(asTyped)) return null;
        _wantedTurn = _turnNo;
        var asShown = InItsWeek(PlainTimes(asTyped, FrameClock()).Trim());   // the lines the model is shown are chosen by the words as they were typed: what it is given stays what it was
        var said = await AsReadAsync(asTyped, ct).ConfigureAwait(false);
        if (!_rulesTried && RulesFirst(said)) return null;
        if (!_rulesTried && !MeantNoNote.IsMatch(said) && !(NwReader && ArOnlyDays.IsMatch(said)) && await KnownWordingAsync(said, ct).ConfigureAwait(false) is { } known)
        {
            var forSomebody = known.Length > 6 && MeantForSomebody.IsMatch(known) && WorkNow.TextFor(known) is not null && !(_lastAtOnce is { } recent && _turnNo - recent.Turn <= 2) && !MeantTells(known, !known.Any(SearchTerms.IsCjk));
            // "write a thank you note to my groupmate who covered for me": only "for me" went off its end, and the whole was left to the tools (2B and 4B, 12-29)
            if (forSomebody || !(NwReader && WorkNow.WantsText(said) && EndsForMe.IsMatch(said) && said.Trim().StartsWith(known.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                NoteMeant("not asked, a wording the program knows: " + known);
                return forSomebody ? new MeantTurn(new Meaning(MeaningReader.Text, MeaningReader.KnownWish, [known]), asTyped, false) : null;
            }
        }
        var chinese = said.Any(SearchTerms.IsCjk);
        var before = _talkSoFar.Where(t => _turnNo - t.Turn <= 4 && FrameClock() - t.At <= TimeSpan.FromMinutes(10)).TakeLast(2).Select(t => (t.Said, t.Answer)).ToList();
        var lines = await MeaningLinesAsync(asShown, chinese, before, ct).ConfigureAwait(false);
        _meantNames = [.. lines.Select(l => l.Name).Distinct()];
        if (!_rulesTried && !(NwReader && (MeantOpen(said) || NwSaysMore(said, chinese, lines) || _seOf is not null || SeSeveral(said) || ArAsks(said))) && !MeantOnlyThat.IsMatch(said) && !MeantNoNote.IsMatch(said) && !(MeantCancels.IsMatch(said) && MeantAsTask.IsMatch(said)) && (SaysItself(said, chinese, lines, sure: true) || AsksItself(said, lines))) { NoteMeant("not asked: it says everything itself"); _gated = true; return null; }
        (_onlyShown, _byDayOnly) = (false, false);
        var shownIt = MeaningReader.User(chinese, FrameClock(), lines.Select(l => l.Text).ToList(), before, asTyped, MeaningExamples(chinese, asTyped, before.LastOrDefault().Answer));
        var raw = NwReader && _oneRaw is { } once9 && once9.Turn == _turnNo && once9.Typed == asTyped ? once9.Raw : await SmallAsync("meaning", MeaningSystem(chinese), shownIt, MeaningForm, ct, MeaningLimit, meaning: true).ConfigureAwait(false);
        var (one, sure, other) = MeaningReader.Forked(raw);
        if (MeaningReader.Parse(one) is not { } read) return null;
        _kindSure = sure;
        if (NwReader && read is { Kind: MeaningReader.Order, Say.Count: 1 } && OqDayWrong(said)) { NoteMeant("not used: the date and the weekday do not match, and that is asked"); return null; }   // OwnQuestions.cs
        if (NwReader) read = OqHours(read, said);   // OwnQuestions.cs
        if (NwReader && OqLost(read, said) is { } lost9) { NoteMeant("not used: " + lost9); return null; }   // OwnQuestions.cs
        if (NwReader && read is { Kind: MeaningReader.App } && OqOrders.IsMatch(said) && SaysDay(said)) { NoteMeant("not used: an order, by its words"); return null; }   // 「你能帮我把明天的会记下来吗」 (12-29)
        if (NwReader && ElOnlyTold(read, sure, other, said)) { NoteMeant("only told: nothing is put down"); (read, other) = (new Meaning(MeaningReader.Chat, read.Lean, []), null); }   // EverydayLast.cs
        // 「不对是让她帮我还」, right behind a message: heard as talk with a share of 0.78, and next as a change of the message (12-28)
        if (NwReader && read.Kind == MeaningReader.Chat && sure < 0.95 && other is { Kind: MeaningReader.Text, Say.Count: > 0 } && _wrote is not null && _talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 1 && _talkSoFar[^1].Answer.Contains(_wrote, StringComparison.Ordinal)) { NoteMeant($"a message stands there, and next it is heard as a change of it ({sure.ToString("0.00", CultureInfo.InvariantCulture)})"); (read, other) = (other, null); }
        if (NwReader && (GuessedOrder(read, said) || read.Kind == MeaningReader.Order && sure < 0.9 && SaLeft.IsMatch(said) && !ChangeAsked.IsMatch(said))) { NoteMeant($"a guessed order ({sure.ToString("0.00", CultureInfo.InvariantCulture)}), and no word orders anything: taken for talk"); read = new Meaning(MeaningReader.Chat, read.Lean, []); }
        // 「周二早上十点拍证件照，周四下午两点面试」, and only the first of them read: a day and an hour were left out, and the rules hold both (12-27)
        if (!_rulesTried && NwReader && read is { Kind: MeaningReader.Order, Say: [{ } only8] } && VerbOf(only8.Trim().TrimEnd('.', '。'), only8.Any(SearchTerms.IsCjk)) is "add" or "task" && AkDaysOf(said) is { Count: > 1 } days8 && AkDaysOf(only8) is [var day8] && days8.Contains(day8)
            && IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(said, FrameClock().Date), FrameClock().Date)) is { Count: > 1 } hours8 && hours8.Any(h => !SaidInFull.Minutes(only8).Any(m => m == SaidInFull.Minutes(h.Start).FirstOrDefault(-1)))
            && Clause.Split(said).Count(c => AkDaysOf(c).Count > 0 && (HourSaid.IsMatch(c) || IntentFrame.AllTimes(c).Count > 0)) > 1) { NoteMeant("not used: only one of two things was read"); return null; }
        // 「店里没位了」, read as "drop the card" with a share of 0.64: told, and the card stays (12-27)
        if (sure < 0.9 && read is { Kind: MeaningReader.Order, Say: [{ } drop9] } && MeantDropCard.IsMatch(drop9.Trim()) && !MeantDropsIt.IsMatch(said) && lines.Any(l => l.Card && drop9.Contains(l.Name, StringComparison.OrdinalIgnoreCase))) { NoteMeant($"not sure that the card is to go ({sure.ToString("0.00", CultureInfo.InvariantCulture)}): taken for talk"); read = new Meaning(MeaningReader.Chat, read.Lean, []); }
        // 「啊周三宿舍停电」 with a card for that evening: a card is not let go by a reading that is not sure of it (12-27)
        var letsGo = other is { Kind: MeaningReader.Order } && !MeantDropsIt.IsMatch(said) && other.Say.Any(o => VerbOf(o.Trim().TrimEnd('.', '。'), o.Any(SearchTerms.IsCjk)) is "delete" or "drop" && lines.Any(l => (l.Card || l.TaskCard) && l.Name.Length > 1 && o.Contains(l.Name, StringComparison.OrdinalIgnoreCase)));
        // "thats fine, still doing it tonight": it stays, and the second reading would move it
        var staysSo = other is { Kind: MeaningReader.Order } && Regex.IsMatch(said, @"\bstill\b", Loose) && !ChangeAsked.IsMatch(said) && other.Say.All(o => VerbOf(o.Trim().TrimEnd('.', '。'), o.Any(SearchTerms.IsCjk)) is "move");
        if (other is not null && read.Kind == MeaningReader.Chat && !letsGo && !staysSo && !WorthHearing(other, sure, said) && FtMaybeMoves(other, said) is { } maybe8) _ftMaybe = (maybe8, _sentenceFrom);
        if (other is null || letsGo || staysSo || !WorthHearing(other, sure, said)) return await KeptOfAsync(read, asTyped, said, chinese, lines, before, ct).ConfigureAwait(false);
        if (read.Kind == MeaningReader.Chat && FtMaybeMoves(other, said) is { } maybe9) _ftMaybe = (maybe9, _sentenceFrom);
        var (stood, flags) = (StandsAt(), (_onlyShown, _notUsed, _readHere, _meantHere));
        var first = await KeptOfAsync(read, asTyped, said, chinese, lines, before, ct).ConfigureAwait(false);
        if (first is { Read.Kind: not MeaningReader.Chat }) return first;
        var (after, flagsAfter) = (StandsAt(), (_onlyShown, _notUsed, _readHere, _meantHere));
        BackTo(stood);
        (_onlyShown, _notUsed, _readHere, _meantHere) = flags;
        if (await KeptOfAsync(other, asTyped, said, chinese, lines, before, ct).ConfigureAwait(false) is { Read.Kind: not MeaningReader.Chat } second)
        {
            NoteMeant($"not sure that it is talk ({sure.ToString("0.00", CultureInfo.InvariantCulture)}): the next kind is followed, and what it changes is only shown");
            return second with { Orders = false };
        }

        BackTo(after);
        (_onlyShown, _notUsed, _readHere, _meantHere) = flagsAfter;
        return first;
    }

    /// <summary>
    /// 12-27: what the reader would have read with the next kind, when it took the words for talk and was not sure. Tried on 578 sentences of talks nobody had asked before: 13 come out right that did
    /// not, two are asked or shown something they did not want. Followed are questions, what is to be called off (only the entry is named), and orders whose numbers were said; never a note, a task
    /// that is done, a text or a page of the guide: "上回那个做完了" may well be talk.
    /// </summary>
    private static readonly Regex MeantDropCard = new(@"^(?:drop\s+the\s+card|delete|cancel)\b|^(?:删掉|取消)|^不要.*卡片", Loose),
        NwDropsCard = new(@"^drop\s+the\s+card\b|^不要.*卡片", Loose),
        MeantDropsIt = new(@"\b(?:cancel\w*|delet\w*|remov\w*|drop\w*|scrap\w*|skip\w*|forget|ignore|never\s*mind|not\s+going|call(?:ed)?\s+off|get\s+rid)\b|取消|删|去掉|拿掉|不要|不去|不用|算了|别|撤|忽略|免了", Loose);

    private static bool WorthHearing(Meaning other, double sure, string said) => other.Kind switch
    {
        MeaningReader.Ask or MeaningReader.Outside => sure < 0.95,
        // 「啊周三宿舍停电」, of a card for that evening: the card is not dropped by a reading that is not sure of it (12-27)
        MeaningReader.Order when other.Say.Any(s => NwDropsCard.IsMatch(s.Trim())) && !MeantDropsIt.IsMatch(said) => false,
        MeaningReader.Order when other.Say.All(s => MeantCallsOff.IsMatch(s)) => sure < 0.95,
        // "hmm no undo that, he only said maybe", heard as talk with a share of 0.75
        MeaningReader.Order when other.Say is [{ } back9] && Regex.IsMatch(back9.Trim(), @"^(?:Undo\b|撤销)", Loose) && Regex.IsMatch(said, @"\bundo\b|撤销|撤回|改回|\bput\s+it\s+back\b|\brevert\b", Loose) => sure < 0.95,
        // "i need to print my cv before the interview", heard as talk with a share of 0.91 and next as a task: what one needs to do is put down, and it waits for 「确认」 (12-28)
        MeaningReader.Order when FtNeeds.IsMatch(said) && other.Say.All(s => Regex.IsMatch(s.Trim(), @"^(?:add\b|加(?!班))", Loose)) => sure < 0.95,
        // "don't change anything yet, just note it might move", "ugh ok then mark it done": asked for in so many words (12-28)
        MeaningReader.Order when other.Say.Count > 0 && (FwToTick.IsMatch(said) && !FwNoTick.IsMatch(said) && other.Say.All(s => FtMarks.IsMatch(s.Trim())) || FwToNote.IsMatch(said) && other.Say.All(s => MeantNotesOrDone.IsMatch(s) && !FtMarks.IsMatch(s.Trim()))) => sure < 0.95,
        // 「没事 先记着 四点才过去」: it is to be put down, whatever else the words sound like (12-28)
        MeaningReader.Order when ElPutDown.IsMatch(said) && other.Say.Count > 0 && other.Say.All(s => Regex.IsMatch(s.Trim(), @"^(?:add\b|加(?!班))", Loose)) => sure < 0.95,
        // 「AGM 那天晚上我可能晚十五分钟上线」, "swap to monday or tuesday, up to me": what is not settled is talk, however unsure the model was (12-27)
        MeaningReader.Order => sure < 0.9 && !(SaLeft.IsMatch(said) && !ChangeAsked.IsMatch(said)) && !MeantOpen(said) && !MeantOthersWish.IsMatch(said) && !MeantWonders.IsMatch(said) && !(other.Say.Any(s => MeantRenames.IsMatch(s)) && !MeantNameSaid.IsMatch(said)) && !other.Say.Any(s => MeantNotesOrDone.IsMatch(s)) && other.Say.All(s => NumbersIn(MeantWeekday.Replace(s, " ")).IsSubsetOf(NumbersIn(said))),
        _ => false,
    };

    /// <summary>What is left of a reading when it has been worked out, spelled out and checked; null when it cannot be used.</summary>
    private async Task<MeantTurn?> KeptOfAsync(Meaning read, string asTyped, string said, bool chinese, List<MeaningLine> lines, List<(string Said, string Answer)> before, CancellationToken ct) =>
        SeSpread(await KeptOnceAsync(read, asTyped, said, chinese, lines, before, ct).ConfigureAwait(false));   // Series.cs

    private async Task<MeantTurn?> KeptOnceAsync(Meaning read, string asTyped, string said, bool chinese, List<MeaningLine> lines, List<(string Said, string Answer)> before, CancellationToken ct)
    {
        read = await ScReadAsync(await SpelledAsync(read, ct).ConfigureAwait(false), said, lines, ct).ConfigureAwait(false);   // Scores.cs
        read = ArRemindTask(RelKept(WorkedOut(Related(read, said, lines), said, lines, before)), said);   // Relations.cs, WorkedOut.cs
        if ((ReadsBeside ?? TrainedReader) && TbAsBefore(read, said, lines) is { } asBefore) read = asBefore;   // TakenBack.cs
        // a plain order of the trained reader about one thing that is there, with nothing in it that was not said (Faithful.cs, 12-27)
        var stands = await AsItStandsAsync(read, said, lines, before, ct).ConfigureAwait(false);
        var bySelf = _onlyShown;
        _onlyShown = false;
        if (stands is not null) read = read with { Say = FaBefore(read.Say, stands.Say) };
        if (_seOwn != _sentenceFrom || _seOwn == 0) read = OrdersInUsualForm(ChangesInUsualForm(InUsualForm(read, said, _meantNames, string.Join("\n", before.Select(b => b.Said))), said, lines), said, lines);
        if (_arShow == _sentenceFrom && _arShow > 0) _onlyShown = true;   // Around.cs
        NoteLeaning(read, lines);
        var checkedRead = CheckedMeaning(read, said, chinese, lines, before);
        var kept = AskedOutright(read, checkedRead, said, asTyped, lines, before) ?? checkedRead;
        if ((kept ?? read) is { Kind: MeaningReader.Ask, Say: [var asks9] }) _dpRead = asks9.Trim();   // DayPicked.cs
        if (stands is not null && RatherAsItStands(stands, kept, said) is { } shown)
        {
            // carried out as it stands. It is written at once only when the checks have nothing against it either
            _meantHere = true;
            return new MeantTurn(stands, asTyped, !shown && !bySelf && !_onlyShown && _noonTaken != _turnNo && OrdersItself(said) && !AnotherDaySaid(stands, said, lines));
        }

        if (kept is not null)
        {
            _meantHere = true;
            // something new is put under To confirm and never written at once: 「记明天给学姐看我的 essay」, read as a new task and then taken for the task 「交换生 essay」, moved its last day (12-27)
            var allNew = kept.Say.All(one => VerbOf(one.TrimEnd('.', '。'), one.Any(SearchTerms.IsCjk)) is "add" or "task");
            var orders = !_onlyShown && _noonTaken != _turnNo && OrdersItself(said) && !AnotherDaySaid(kept, said, lines) && !allNew;
            if (kept.Kind == MeaningReader.Order && !orders && !allNew) NoteMeant("why only shown: " + (_onlyShown ? "the check was not sure" : Against(said) ?? (!SaysWhatChanges(said) ? "no day, hour or name in the words" : "another day was said")));
            return new MeantTurn(kept, asTyped, orders);
        }

        (_notUsed, _readHere) = (read, true);
        // "the library is closed", while the program waits for an hour, and read as "Delete study group.": told all the same, and the question comes once more
        return CurrentFrame is { Waiting: not "none" } && said.Length <= 60 && !AsksByForm(said) && !said.EndsWith('?') && !said.EndsWith('？') && !MeantAskWords.IsMatch(said) && !SaysWhen(said) && !HourSaid.IsMatch(said)
            && BareHourIn(said) is null && !PutsDown(said) && !ChangeAsked.IsMatch(said) && !AsksToDelete(said) ? new MeantTurn(new Meaning(MeaningReader.Chat, string.Empty, []), asTyped, false) : null;
    }

    /// <summary>
    /// A thing is moved by so much, or to an hour, and the day that stands in the sentence is not its day but the day of another thing: that other one may be meant, so the change is shown
    /// and not written (12-27: 「小北周二要考试，会往后放两天行不行，改一下」 moved the final exam of 8 January at once; the meeting that was meant is on that Tuesday). Where the new day is
    /// said, any other day in the sentence is the reason (「图书馆放假到3号，还书改成4号」).
    /// </summary>
    private bool AnotherDaySaid(Meaning kept, string said, List<MeaningLine> lines)
    {
        var today = FrameClock().Date;
        List<DateTime> DaysOf(string words) => [.. ImageEvents.DatesIn(IntentFrame.WithMonth(RelativeDates.SpelledOut(words, today), today), today).Select(d => d.Date.Date).Distinct()];
        var names = lines.Select(l => l.Name).Where(n => n.Length > 1).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(n => n.Length).ToList();
        var saidDays = DaysOf(names.Aggregate(said, (t, n) => t.Replace(n, " ", StringComparison.OrdinalIgnoreCase))).Where(d => d != today).ToList();
        if (saidDays.Count == 0) return false;
        if (kept.Say.Any(one => DaysOf(names.Aggregate(one, (t, n) => t.Replace(n, " ", StringComparison.OrdinalIgnoreCase))).Count > 0)) return false;
        foreach (var one in kept.Say)
        {
            if (VerbOf(one.Trim().TrimEnd('.', '。'), one.Any(SearchTerms.IsCjk)) != "move") continue;
            var its = lines.Where(l => l.Name.Length > 1 && l.Day is not null && one.Contains(l.Name, StringComparison.OrdinalIgnoreCase)).ToList();
            if (its.Count == 0) continue;
            if (saidDays.FirstOrDefault(d => !its.Any(l => l.Day == d) && lines.Any(l => l.Day == d && l.Name.Length > 1 && !its.Any(i => i.Name.Equals(l.Name, StringComparison.OrdinalIgnoreCase)))) is var other && other != default)
            {
                NoteMeant($"shown, the day that was said is the day of another thing: {other:yyyy-MM-dd} | {one}");
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// A sentence that says everything itself: which thing, and its day or its hour. The program's rules have read such sentences in thousands of cases, and written again by a model it can only lose
    /// something (12-26, 379 older talks with the 4B: 「把 ABC221 讲座改到四点」 came back as 14:00, 「小组会别改到四点」 as a change, a second dinner as a change of the lab report).
    /// </summary>
    /// <param name="sure">Before any model is asked: only what cannot be mere talk, so with both a day and an hour, or with a word that puts things down.</param>
    // "library book by sunday": every word beside the day stands in the name of the thing that is there
    private bool OnlyItsWords(string said, string name, bool chinese) => chinese
        ? OwnWords(said, true) is { Length: > 1 } own && name.Contains(own, StringComparison.Ordinal)
        : Regex.Matches(IntentFrame.WithoutDatesAndTimes(RelativeDates.SpelledOut(said, FrameClock().Date)), "[A-Za-z]{3,}").Select(m => m.Value).Where(w => !Regex.IsMatch(w, "^(?:and|also|the|for|now|then|due|until|till|before|but|plus|well|too)$", Loose)).ToList() is { Count: > 0 } words && words.Any(w => w.Length > 3) && words.All(w => name.Contains(w, StringComparison.OrdinalIgnoreCase));

    private bool SaysItself(string said, bool chinese, List<MeaningLine> lines, bool sure, IReadOnlyList<string>? read = null)
    {
        // 「周六晚上七点值班，周日早上补觉，只记值班就行」, 「我电影会员周二到期，得取消，记任务」
        if (!sure && read is { Count: > 0 } && (MeantOnlyThat.IsMatch(said) || MeantCancels.IsMatch(said) && MeantAsTask.IsMatch(said) && VerbOf(read[0].TrimEnd('.', '。'), chinese) is "add" or "task")) return false;
        if (!sure && read is { Count: 1 } && VerbOf(read[0].TrimEnd('.', '。'), chinese) is "add" or "task" && MeantDuty.IsMatch(said) && MeantCancels.IsMatch(said)) return false;
        if (MeantStartsAt.IsMatch(said)) return false;   // "start 7am": of the thing just put down, and no thing of its own
        // "due sunday la", read as the student card that was just talked of: its name stands nowhere in the sentence
        if (!sure && read is { Count: 1 } && VerbOf(read[0].TrimEnd('.', '。'), chinese) is "add" or "task" && NewName(read[0].TrimEnd('.', '。'), chinese) is { Length: > 1 } itsName && WordsOf(itsName, chinese).Where(w => w.Length > (chinese ? 1 : 2)).ToList() is { Count: > 0 } itsWords && !itsWords.Any(w => said.Contains(w, StringComparison.OrdinalIgnoreCase))) return false;
        if (said.Length > 200 || MeantLeans.IsMatch(MeantStaysSame.Replace(MeantThisDay.Replace(MeantLead.Replace(said, string.Empty), " "), " ")) || MeantNextDay.IsMatch(said) || MeantThatDay.IsMatch(said) || _talkSoFar.Count > 0 && MeantDayBefore.IsMatch(said) && !SaysDay(said)) return false;
        var asks = said.EndsWith('?') || said.EndsWith('？') || AsksByForm(said) && !MeantNicely.IsMatch(said) || MeantTag.IsMatch(said);
        if (!asks && said.Length <= 60 && !PutsDown(said) && !ChangeAsked.IsMatch(said) && _wrote is { Length: > 3 } wrote1 && _talkSoFar.Count > 0 && _turnNo - _talkSoFar[^1].Turn <= 1 && _talkSoFar[^1].Answer.Contains(wrote1[..Math.Min(12, wrote1.Length)], StringComparison.Ordinal)) return false;
        var hour = HourSaid.IsMatch(said) || IntentFrame.AllTimes(said).Count > 0 || BareHourIn(said) is not null;
        var day = SaysDay(said);
        if (!hour && !day && ShiftSaid(said) is null && (sure || MinutesSaid(said) is null || !ChangeAsked.IsMatch(said) && !LeanChanges.IsMatch(said))) return false;   // "my dentist will take an hour not half": the length, in the words of the model   // "my dentist will take an hour not half": how long, which the plain sentence of the model says better
        // "flight is at 8.15", right after the bus to the airport on 3 January: the day stands in the talk, and the model has found it
        if (!sure && !day && _talkSoFar.Count > 0 && read is { Count: 1 } && SaysDay(read[0]) && (PutsDown(said) || !lines.Any(l => l.Name.Length > 1 && SaidIn(said, l.Name)))) return false;
        var there = lines.Any(l => l.Name.Length > 1 && (SaidIn(said, l.Name) || Regex.Matches(l.Name, "[A-Za-z]{4,}").Any(m => Regex.IsMatch(said, $@"\b{Regex.Escape(m.Value)}(?:e?s)?\b", Loose))));
        // 「可以把小组会改到周六吗」, "can the group meeting be moved to Saturday?": which of them are orders and which only asked, the rules tell
        if (asks) return day && hour && MeantWish.IsMatch(said) && OwnWords(said, chinese).Length >= (chinese ? 2 : 3) || there && (hour || day) && (ChangeAsked.IsMatch(said) || LeanChanges.IsMatch(said) || MeantMoved.IsMatch(said));
        if (there && (ChangeAsked.IsMatch(said) || LeanChanges.IsMatch(said) || MeantStates.IsMatch(said) || AsksToDelete(said))) return true;
        // 「啊元旦人家放假，那下个周一」: a day and no thing of its own, read as the new day of what was talked of
        if (!sure && hour != day && !asks && !there && _talkSoFar.Count > 0 && read is { Count: 1 } && VerbOf(read[0].TrimEnd('.', '。'), chinese) == "move") return false;
        // "and library book by sunday", with "Return library book" there: its new day, and no new task
        if (day && !hour && !asks && !PutsDown(said) && _talkSoFar.Count > 0 && lines.Any(l => l.Name.Length > 1 && (SaidIn(said, l.Name) || OnlyItsWords(said, l.Name, chinese)))) return false;
        // 「健身八点，吃饭十二点半」, "gym at 8" with both of them there: an hour for a thing that is there, and no new thing without a day
        if (hour && !day && !PutsDown(said) && lines.Any(l => l.Name.Length > 1 && SaidIn(said, l.Name))) return false;
        if (!sure && hour && !day && _talkSoFar.Count > 0 && read is { Count: 1 } && VerbOf(read[0].TrimEnd('.', '。'), chinese) == "move") return false;
        if (!hour && !day || ChangeAsked.IsMatch(said) && !PutsDown(said) || MeantOthers.IsMatch(said) && !(day && MeantComes.IsMatch(said)) || RkRhetoric.IsMatch(said) || OwnWords(said, chinese).Length < (chinese ? 2 : 3)) return false;
        return !sure || hour && day || PutsDown(said) && (day || _talkSoFar.Count == 0);
    }

    /// <summary>"lab" of "Lab session", "train" of "Train to Leeds": a word of the name that stands in no other name of its sort (12-27).</summary>
    private static bool ByItsWord(string said, string name, IReadOnlyCollection<string> same)
    {
        if (name.Any(SearchTerms.IsCjk)) return false;
        foreach (Match w in Regex.Matches(name, "[A-Za-z]{3,}"))
        {
            if (CommonWord.IsMatch(w.Value)) continue;
            var word = new Regex($@"\b{Regex.Escape(w.Value)}(?:['’]?s)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (word.IsMatch(said) && same.Count(o => word.IsMatch(o)) <= 1) return true;
        }

        return false;
    }

    private static readonly Regex CommonWord = new(@"^(?:the|and|with|for|from|into|meetings?|class(?:es)?|exams?|tests?|reports?|sessions?|calls?|work|new|day|time|date|get|buy|send|book|one|two|out|off|check|group|project|team|week|home|room|first|last|next|finals?|appointment|practice|visit|trip|party|night|morning|evening|afternoon|my|our|his|her|plan|make|take|pick|hand|submit|return|read|write|study|finish|library|all|show|talk|thing|stuff|friday|monday|tuesday|wednesday|thursday|saturday|sunday|need|see|ask|help|back|run|end|start)$", Loose);

    /// <summary>When, where or how long, asked of a thing by its whole name.</summary>
    private bool AsksItself(string said, List<MeaningLine> lines) =>
        // "is 2pm fine for the dentist": asked of the dentist who is there, and no second one; 「看牙医也挪到下周」: the week is said, and the day is asked for
        said.Length <= 80 && !MeantLeans.IsMatch(said) && lines.Any(l => l.Name.Length > 2 && SaidWhole(said, l.Name))
            && (AsksByForm(said) && MeantFits.IsMatch(said) && (SaysWhen(said) || HourSaid.IsMatch(said) || BareHourIn(said) is not null) || ChangeAsked.IsMatch(said) && MeantToStretch.IsMatch(said) && !SaysDay(said))
        || said.Length <= 80 && MeantWhen.IsMatch(said) && !MeantLeans.IsMatch(said) && !ChangeAsked.IsMatch(said) && !SaysWhen(said) && lines.Any(l => l.Name.Length > 2 && SaidWhole(said, l.Name));

    /// <summary>What the sentence says besides days, hours, lengths and the words that carry no thing: empty for "no, 4 pm is better" and 「大概半小时」.</summary>
    private string OwnWords(string said, bool chinese) =>
        Regex.Replace((chinese ? MeantFillerZh : MeantFillerEn).Replace(ContentWords(said), chinese ? string.Empty : " "), chinese ? @"[\s\p{P}\p{S}\d]+" : @"(?<![A-Za-z])[A-Za-z]{1,2}(?![A-Za-z])|[^A-Za-z]+", string.Empty);

    private string ContentWords(string said) => HourSaid.Replace(IntentFrame.WithoutDatesAndTimes(RelativeDates.SpelledOut(said, FrameClock().Date)), " ");

    private static readonly Regex
        MeantFillerZh = new(@"等一?下|等等|来着|啥|中间|隔|算了|下一?次|上一?次|后面|前面|线上|线下|最近|大概|差不多|左右|可能|应该|开始|结束|小时|分钟|钟头|刻钟|全天|一整天|提前|推迟|延后|改到|改成|换到|换成|还是|不是|不行|可以|或者|时候|时间|早上|上午|中午|下午|傍晚|晚上|[一二两三四五六七八九十半几个点改换到晚早的在要想去来是不没有行好就都也再又那这吧啊呢吗哦嗯呀哈了着过我你他她它们说讲定约让给跟和与更最比较很太真]", RegexOptions.CultureInvariant),
        MeantFillerEn = new(@"\b(?:oops|whoops|apolog\w*|pardon|honestly|hey|hi|hello|alright|right|well|btw|fyi|bad|mean|meant|sry|nah|lol|haha|hmm|then|poster|sign|start(?:s|ing)?|from|until|till|end(?:s|ing)?|actually|maybe|about|around|earlier|later|better|best|sure|make|let['’]?s?|lets|say(?:s|ing)?|said|only|now|not|no|nope|yes|yeah|yep|the|and|for|but|can|can['’]?t|cannot|could|will|would|should|may|might|have|has|had|are|was|were|been|works?|good|fine|okay|instead|rather|hours?|hrs?|minutes?|mins?|days?|nights?|evenings?|mornings?|afternoons?|noon|midnight|please|pls|sorry|wait|just|online|in\s+person|in\s+between|next\s+time|last\s+time|gap|with|you|she|he|they|we|him|her|them|our|your|his|their|what|how|did|does|don['’]?t|do|go|going|get|got|gonna|want|wants|need|needs|think|guess|than|more|less|too|very|all|day)\b", Loose),
        MeantWhen = new(@"^\W*(?:(?:hey|hi|so|and|ok(?:ay)?|btw|sorry|erm?|um)[,\s]+)*(?:when|what\s+time|what\s+day|which\s+day|where|how\s+long|how\s+many\s+(?:days|weeks)|what\s+date)\b|几点|什么时候|啥时候|哪天|哪一天|几号|在哪|多久|多长时间|还有几[天周]|周几|星期几", Loose),
        // answers to an open question that hold no day, no hour and no name
        MeantNoDue = new(@"^\W*(?:(?:没有?|无|不设|不用|不需要)(?:截止|期限|deadline|ddl)(?:日期|时间)?|没定|不急|随时|(?:there['’]?s\s+|there\s+is\s+)?no\s+(?:(?:particular|specific|fixed|set|certain|real)\s+)?(?:deadline|due\s+date|date|day|rush|hurry)|none|any\s*time|whenever)\W*$|^\W*(?:那就|就|好|嗯|对)?[，,\s]*(?:都|全部?|每天都?|每条都?|两[个条天]都|三[个条天]都)(?:加|要|放|记|改)?(?:上|进去)?[吧了呀啊]*\W*$|^\W*(?:(?:yes|ok(?:ay)?|sure)[,\s]+)?(?:add\s+|put\s+)?(?:them\s+)?(?:all|both|every\s+(?:day|one)|each\s+(?:day|one)|everything)(?:\s+(?:of\s+(?:them|these|those)|in|down|days))*(?:\s+(?:please|pls))?\W*$", Loose),
        // what always happens is no order (「小组会每次都要拖半小时」)
        MeantWillDo = new(@"^\W*(?:行|好|好的|好吧|嗯|哦|ok|okay|知道了|明白)[，,。\s]*(?:那)?我(?:这就|现在|马上|自己|先|等下|待会儿?|回头|晚点)*(?:去|来)?(?:勾|点|按|看|试|弄|开|关|设|删|改)(?:上|一下|掉|看|试|好)?(?:了|吧|啦)?\W*$|^\W*(?:ok(?:ay)?|alright|sure|right|thanks|cool|great)[,\s]+i['’]?ll\s+(?:go\s+(?:and\s+)?)?(?:do|try|tick|click|press|check|turn|set|look)\b[^?]{0,24}$", Loose),
        MeantWhatsOn = new(@"\bwhat(?:['’]?s|\s+is)\s+(?:up|on|happening|going\s+on|planned|there)\b", Loose),
        // "my mum is coming on saturday": somebody else's doing, and a plan all the same
        MeantComes = new(@"\b(?:is|are|['’]s|['’]re)\s+(?:coming|visiting|arriving|here|staying|over|flying\s+in)\b|要来|会来|过来|来(?:找|看)我|到访", Loose),
        // 「周三中午一点我想去剪头发，来得及吗」: a plan with its day and hour, and whether it fits
        MeantWish = new(@"我(?:想|要|打算|准备|约了)(?!问|知道|看看)|\bi(?:['’]?m\s+(?:planning|going)\s+to|['’]?d\s+like\s+to|\s+(?:want|plan|need|have)\s+to|\s+wanna)\b", Loose),
        // "group meeting change to 4pm already is it", "moved to Friday ah?": asked, the way it is spoken here
        MeantTag = new(@"\b(?:is\s+it|isn['’]?t\s+it|right|or\s+not|or\s+what|ah|meh|hor|kan)\s*\??\s*$", Loose),
        MeantMoved = new(@"\b(?:moved|changed|postponed|shifted|rescheduled|pushed|brought\s+forward|delayed)\b|改了|改到|改成|挪到|推迟|延到", Loose),
        // "this Wednesday", 「这个星期三」: a day, and nothing the talk has to tell
        MeantThisDay = new(@"\b(?:this|that)\s+(?=(?:coming\s+)?(?:mon|tues?|wed(?:nes)?|thu(?:rs)?|fri|sat(?:ur)?|sun)(?:day)?\b|(?:week(?:end)?|month|morning|afternoon|evening|semester|year)\b)|这个?(?=周|星期|礼拜|月|学期)", Loose),
        MeantStaysSame = new(@"\binstead\s+of\b|[.;,]?\s*(?:the\s+)?(?:time|venue|place|day|date|room|everything(?:\s+else)?|rest)\s+(?:remains?|stays?|is|are)\s+(?:still\s+)?(?:the\s+)?(?:same|unchanged)\b|(?:时间|地点|日期|其他|其它|别的)(?:都)?(?:不变|照旧|一样)", Loose),
        // a new appointment of its own: 「那约他五点半在食堂见」
        MeantNewThing = new(@"约(?!了?吗|会改)[^，,。]{0,8}(?:见|吃|喝|看|打|去|玩|聊)|\b(?:meet(?:ing)?\s+(?:up\s+)?(?:him|her|them|with)|got\s+(?:a\s+)?(?:dinner|lunch|class|meeting)|(?:have|having)\s+(?:dinner|lunch|breakfast|coffee|drinks))\b", Loose),
        MeantFollows = new(@"完|然后|之后|再|接着|随后|\b(?:then|after|afterwards|next)\b", Loose),
        MeantNeverMind = new(@"\bnever\s?mind\b|\bnever\s+mind\b", Loose),
        MeantHabit = new(@"每次|每回|老是|总是|经常|一直都|\b(?:always|every\s+(?:single\s+)?time|keeps|keep\s+\w+ing|usually|never)\b", Loose),
        MeantSkips = new(@"^\W*(?:这个|这条|这项|剩下的?|其余的?|后面的?|其他的?|别的)?[^，,。]{0,3}(?:不加|不要|不用加|不用|跳过)(?:了)?(?:[，,]\s*(?:后面|剩下|其他|其余|别的)的?(?:都|全)?(?:加|要))?\W*$|^\W*(?:just\s+)?(?:skip|leave\s+out|drop)\s+(?:it|this(?:\s+one)?|that(?:\s+one)?|the\s+rest|the\s+others?)\W*$", Loose),
        // whether it was really done, how early to be reminded, to what hour to move: each has a rule of its own
        MeantRuled = new(@"^\W*(?:那|都|你)?(?:已经|真的?)?(?:加|改|写|放|记|删)(?:进去|上|好|掉|到日历(?:里)?|进日历)?了(?:吗|没|没有|么)\W*$|^\W*(?:did|have|is)\s+(?:you|it)\s+(?:really\s+|already\s+)?(?:add|move|change|put|delete|save|written|added|moved|changed|deleted|saved)\b[^?]{0,20}\?*\s*$|(?:提前|早)[^，,。？?]{0,8}(?:提醒|通知|叫)我|\bremind\s+me\b[^?.]{0,24}\b(?:before|earlier|early|in\s+advance)\b|(?:改|挪|推|换|调|放)到?(?:几点|什么时候|哪天|哪一天|几号)|\b(?:what\s+time|when|which\s+day|what\s+day)\s+(?:should|can|could|do)\s+(?:i|we)\s+(?:move|change|put|push|reschedule|shift)\b", Loose);

    /// <summary>What is handed on: the plain sentences of what is to be done or looked up; the student's own words for the rest, unless they only make sense with the talk before.</summary>
    private IReadOnlyList<string> CarriedOut(Meaning read, string said) => read.Kind switch
    {
        // "Move meet for the database project to thursday" was read as a meeting to add: the card put down last is "it"
        MeaningReader.Order => [.. read.Say.Select(s => MeantMoveVerb.Match(s) is { Success: true } m && LastPut() is { } put && put.Title.Equals(m.Groups["n"].Value.Trim(), StringComparison.OrdinalIgnoreCase) ? $"Change it to {m.Groups["w"].Value}" : MeantAddZh.Replace(s, "加一个"))],
        MeaningReader.Ask => [.. read.Say.Select(AsKnown)],
        MeaningReader.App => [MeantThisApp.Replace(read.Say[0], string.Empty).Trim() is { Length: > 3 } topic ? topic : said],
        MeaningReader.Text => [_wrote is null && !WorkNow.WantsText(said) && WorkNow.TextFor(said) is null && MailDraft.Read(said) is not { Kind: not (MailDraft.Kind.Other or MailDraft.Kind.Nothing) } ? read.Say[0] : said],
        _ => [said],
    };

    /// <summary>A question about the days or about what is due, put into the sentence the program answers by itself (AskForm.cs).</summary>
    private string AsKnown(string asked)
    {
        if ((AskForm.Of(asked, _meantNames) ?? asked) is var known0 && NtHoursAsked(known0.Trim()) is var known && known.Equals(asked.Trim(), StringComparison.OrdinalIgnoreCase)) return asked;
        NoteMeant("the question as the program knows it: " + known);
        return known;
    }

    private static readonly Regex MeantTagThenAsked = new(@"\b(?:isn['’]?t|aren['’]?t)\s+(?:it|that|they)\b[\s,]*(?:(?:so|and|then)\s+)?(?:when|whens|what|whats|where|wheres|which|how)\b", Loose);

    private static readonly Regex MeantMoveVerb = new(@"^Move\s+(?<n>(?:meet|call|buy|study|finish|do|write|read|pick|get|take|go|submit|print|pay|visit|clean|cook|practi[cs]e|prepare|review|revise|send|bring|make|return|ask)\b.{1,60}?)\s+to\s+(?<w>.+)$", Loose);

    private static readonly Regex MeantPlanAsked = new(@"\b(?:plan|planned|in\s+one\s+(?:night|go|day|sitting)|bit\s+by\s+bit|little\s+by\s+little|over\s+(?:a\s+few|several|\d)\s+days|in\s+chunks|break\s+(?:it|that|this)\s+(?:up|down)|schedul\w*|timetable|organi[sz]e|spread|split|arrange)\b|计划|安排|排|规划|分几天|分开(?:几天|做|写|弄)|一天一点|一晚上.{0,8}(?:赶|搞|做|写|弄|全)", Loose);

    // "my group wants to meet on thursday instead": what others would like is shown, and not written
    private static readonly Regex MeantOthersWish = new(@"\b(?:groups?|team(?:mates?)?|friends?|classmates?|(?:room|house|course|lab)mates?|they|she|he|mum|mom|dad|everyone|everybody|people|partner)\b(?:\s+\w+)?\s+(?:wants?|would\s+like|['’]d\s+like|prefers?|asks?|asked|suggest(?:s|ed)?|hopes?|wish(?:es)?)\b|(?:组员|同学|朋友|他们|她们|他|她|大家|室友|队友|搭档)们?(?:都|也|说|好像)?(?:想|希望|要求|建议|提议|问能不能|问可不可以)", Loose);

    private static readonly Regex MeantFirstWord = new(@"\b(?:first|earliest|soonest)\b(?!\s+(?:quiz|test|exam|half|part|week|time|year|sem\w*|chapter|name|assignment|topic))|第一(?!次|周|章|题|部分|学期|个?(?:小测|测验|考试))|最先|最早|排(?:在)?(?:最)?前", Loose);

    private static readonly Regex MeantNotYet = new(@"\b(?:haven['’]?t|have\s+not|hasn['’]?t|didn['’]?t|did\s+not|not\s+yet|not|still\s+(?:have|need))\b|还没|没有?|未", Loose);

    private static readonly Regex MeantOfName = new(@"名|叫|标题|题目|\b(?:name|rename|call|title)", Loose);

    private static readonly Regex MeantAddZh = new("^加(?!一?个|一条|任务|班|油)", RegexOptions.CultureInvariant);

    // "this app", 「这个程序里」: no topic of the guide is about these words
    private static readonly Regex MeantThisApp = new(@"\s*\bin\s+(?:this|the)\s+(?:app|program)\b|^在?(?:这个?|本)(?:程序|软件|应用)(?:里面?|中|上)?[，,]?\s*", Loose);

    /// <summary>Talk: a word or two back, with the line of the thing it was about. When the program's own question is still open, it is asked once more under them.</summary>
    private async Task<ChatReply> MeantTalkAsync(string message, CancellationToken ct)
    {
        // "the lunch might be half one instead, not sure": what the calendar still has (FromTalk.cs)
        if (_ftMaybe is var (thing9, maybeAt) && maybeAt == _sentenceFrom && CurrentFrame is not { Waiting: not "none" } && (await PaAllAsync(ct).ConfigureAwait(false)).Where(a => a.Name.Equals(thing9, StringComparison.OrdinalIgnoreCase)).Select(a => a.Line).ToList() is [var now9]) return Program(message, Listed(message, FrameMessages.T228([now9]), [now9]), "frame-day");
        if (FwNothingChanges(_meant?.Typed ?? message)) return Program(message, FrameReply(FrameMessages.T449()), "card-words");
        if (_tcNowhere is var (gone9, goneAt) && goneAt == _sentenceFrom) return Program(message, FrameReply(FrameMessages.T465(gone9)), "card-words");
        if (GwNotDownSaid(_meant?.Typed ?? message)) return Program(message, FrameReply(FrameMessages.T466()), "card-words");
        if (GwWaitsYet(_meant?.Typed ?? message) is var (waitsFor, waitsTo)) return Program(message, FrameReply(FrameMessages.T249(FrameMessages.Shown(waitsFor), waitsTo)), "card-words");
        var decision = new RouteDecision(RequestRoute.Chat, "small-talk", false, true, true);
        var asked = CurrentFrame is { Waiting: not "none" } || _changeWhen is not null ? _talkSoFar.LastOrDefault().Answer?.Split('\n').LastOrDefault(l => l.Contains('?') || l.Contains('？')) is { } line ? line[..(line.LastIndexOfAny(['?', '？']) + 1)].Trim() : null : null;
        if (asked is null && await SmallTalkAsync(message, decision, ct).ConfigureAwait(false) is { } small) return small;
        return await TalkReplyAsync(message, null, decision, ct, asked).ConfigureAwait(false);
    }

    /// <summary>"review moved to 4. half hour": two changes of one entry are told as one, from where it was to where it is now (12-27).</summary>
    private static string? ToldAsOne(string first, string more)
    {
        var parts = first.Split("\n\n");
        if (DoneLine.Match(parts[^1]) is not { Success: true } one || DoneLine.Match(more) is not { Success: true } two || one.Groups["head"].Value != two.Groups["head"].Value || one.Groups["now"].Value != two.Groups["was"].Value) return null;   // two of one name are two entries
        return string.Join("\n\n", [.. parts[..^1], two.Groups["head"].Value + two.Groups["now"].Value + two.Groups["mid"].Value + one.Groups["was"].Value + two.Groups["tail"].Value]);
    }

    private static readonly Regex DoneLine = new("^(?<head>已改好：「[^」]+」(?:的截止)?现在是 |Done: \"[^\"]+\" is now (?:on|due) |Sudah diubah: (?:tarikh akhir )?\"[^\"]+\" kini (?:pada )?)(?<now>[^\n]+?)(?<mid>（原来是 | \\(it was | \\(asalnya )(?<was>[^\n]+?)(?<tail>）。.*|\\)\\..*)$", RegexOptions.CultureInvariant | RegexOptions.Singleline);

    /// <summary>A second answer told under the first one.</summary>
    private static ChatReply ToldUnder(ChatReply first, ChatReply more) => more.Actions is not { Count: > 0 } && first.Answer.Split("\n\n").Contains(more.Answer) ? first   // two halves of one question with the same answer
        : first.ByProgram && more is { ByProgram: true, Actions: not { Count: > 0 } } && SoAlready.Match(more.Answer) is { Success: true } so && first.Answer.Contains(so.Groups["n"].Value.Trim(), StringComparison.Ordinal) && !first.Answer.Contains('?') && !first.Answer.Contains('？') ? first : more with
    {
        Answer = (first.ByProgram && more.ByProgram ? ToldAsOne(first.Answer, more.Answer) : null) ?? first.Answer + "\n\n" + more.Answer, Actions = first.Actions is { Count: > 0 } ? [.. first.Actions, .. more.Actions ?? []] : more.Actions, Choices = first.Choices ?? more.Choices,
        Cards = first.Cards is { Count: > 0 } ? [.. first.Cards, .. more.Cards ?? []] : more.Cards, ClashLine = first.ClashLine ?? more.ClashLine, WaitingNote = first.WaitingNote ?? more.WaitingNote,
        Sources = [.. first.Sources, .. more.Sources.Where(x => !first.Sources.Contains(x))], ByProgram = first.ByProgram && more.ByProgram,
    };

    private static readonly Regex SoAlready = new("^[\"“「](?<n>[^\"”」]{1,80}?)(?:（[^）]*）| \\([^)]*\\))?[\"”」](?: is already at |本来就是)[^\n]*$", RegexOptions.CultureInvariant);

    // ---- what the model is shown

    private const int MostMeaningEntries = 10;

    /// <summary>What the sentence can be about: the entries that are named or come next, the exams ahead, the open tasks, the cards that wait, and what the course plans hold.</summary>
    private async Task<List<MeaningLine>> MeaningLinesAsync(string said, bool chinese, IReadOnlyList<(string Said, string Answer)> before, CancellationToken ct)
    {
        static string Iso(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        static TimeOnly? At(string? clock) => TimeOnly.TryParse(clock, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;
        static string Hours(TimeOnly? a, TimeOnly? b) => a is { } from ? " " + from.ToString("HH:mm", CultureInfo.InvariantCulture) + (b is { } to ? "-" + to.ToString("HH:mm", CultureInfo.InvariantCulture) : string.Empty) : string.Empty;
        string Day(DateTime d) => chinese ? $"{d.Month}月{d.Day}日 周{"日一二三四五六"[(int)d.DayOfWeek]}" : d.ToString("ddd d MMM", CultureInfo.InvariantCulture);
        string Placed(string? place) => string.IsNullOrWhiteSpace(place) ? string.Empty : " | " + place.Trim();
        var today = FrameClock().Date;
        var told = string.Join("\n", before.Select(b => b.Said + "\n" + b.Answer));
        var spokenOf = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        bool Spoken(string name) => spokenOf.TryGetValue(name, out var known) ? known : spokenOf[name] = SaidIn(said, name) || told.Contains(name, StringComparison.OrdinalIgnoreCase);

        var entries = (await Schedule.ListRangeAsync(Iso(today), Iso(today.AddDays(200)), ct).ConfigureAwait(false))
            .Select(b => (Split: PlannerTools.TitleAndPlace(b.Title ?? string.Empty, b.Place), Read: DateTime.TryParse(b.Date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day), Day: day.Date, Start: At(b.Start), End: At(b.End)))
            .Where(e => e.Read && e.Split.Title.Trim().Length > 0 && !(_seOf is { } se9 && se9.Set.Any(i => !i.Waits && i.Day == e.Day && i.Title.Equals(e.Split.Title.Trim(), StringComparison.OrdinalIgnoreCase) && !SeSees(i.Id, reader: true)))).Select(e => (Name: e.Split.Title.Trim(), e.Split.Place, e.Day, e.Start, e.End)).OrderBy(e => e.Day).ThenBy(e => e.Start).ToList();
        // the new names that wait for 「确认」
        _nowCalled = [];
        foreach (var (item, thing) in CalendarWaiting.Moves(Gate.Pending(), DateOnly.FromDateTime(today), DateOnly.FromDateTime(today.AddDays(366))))
            if (thing.StartsWith(CalendarItem.Entry + ":", StringComparison.Ordinal) && long.TryParse(thing[(CalendarItem.Entry.Length + 1)..], CultureInfo.InvariantCulture, out var block0) && (await Schedule.ListRangeAsync(Iso(today), Iso(today.AddDays(200)), ct).ConfigureAwait(false)).FirstOrDefault(b => b.Id == block0) is { } old0
                && PlannerTools.TitleAndPlace(old0.Title ?? string.Empty, old0.Place).Title.Trim() is { Length: > 0 } was0 && PlannerTools.SplitPlace(item.Title).Title.Trim() is { Length: > 1 } now0 && !was0.Equals(now0, StringComparison.OrdinalIgnoreCase)) _nowCalled.Add((now0, was0));
        var kept = new List<(string Name, string? Place, DateTime Day, TimeOnly? Start, TimeOnly? End)>();
        int Of(string name) => kept.Count(k => k.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        kept.AddRange(entries.Where(e => Spoken(e.Name)).GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase).SelectMany(g => g.Take(3)).Take(8));
        foreach (var e in entries)
        {
            if (kept.Count >= MostMeaningEntries) break;
            if (!kept.Contains(e) && Of(e.Name) < 2 && (e.Day < today.AddDays(21) || TitleExam.IsMatch(e.Name))) kept.Add(e);
        }

        var lines = kept.OrderBy(e => e.Day).ThenBy(e => e.Start).Select(e => new MeaningLine(e.Name, $"{e.Name} | {Day(e.Day)}{Hours(e.Start, e.End)}{Placed(e.Place)}", e.Day, e.Start, e.End, false)).ToList();
        var tasks = (await Tasks.ListAsync(ct).ConfigureAwait(false)).Where(t => !t.Done && !string.IsNullOrWhiteSpace(t.Title))
            .Select(t => (Name: t.Title.Trim(), Dated: TaskDue.TryParse(t.Due, out var due, out var at), Due: due, At: at)).OrderBy(t => t.Dated ? 0 : 1).ThenBy(t => t.Due).ToList();
        lines.AddRange(tasks.Where((t, i) => i < 5 || Spoken(t.Name)).Take(8).Select(t => new MeaningLine(t.Name, (chinese ? $"任务：{t.Name}" : $"Task: {t.Name}")
            + (t.Dated ? chinese ? $" | {Day(t.Due.ToDateTime(TimeOnly.MinValue))}{Hours(t.At, null)} 截止" : $" | due {Day(t.Due.ToDateTime(TimeOnly.MinValue))}{Hours(t.At, null)}" : string.Empty), t.Dated ? t.Due.ToDateTime(TimeOnly.MinValue) : null, t.At, null, false, Due: true)));
        lines.AddRange(CalendarWaiting.Items(Gate.Pending().Where(p => !_notShownYet.Contains(p.Id) && SeSees(p.Id, reader: true)), DateOnly.FromDateTime(today), DateOnly.FromDateTime(today.AddDays(366))).TakeLast(4).Select(w =>
        {
            var (name, place) = PlannerTools.SplitPlace(w.Title);
            return new MeaningLine(name.Trim(), $"{(chinese ? "卡片：" : "Card: ")}{name.Trim()} | {Day(w.Day.ToDateTime(TimeOnly.MinValue))}{(w.Start is null && w.Kind != "task" ? chinese ? " 全天" : " all day" : Hours(w.Start, w.End))}{Placed(place)}", w.Day.ToDateTime(TimeOnly.MinValue), w.Start, w.End, true, TaskCard: w.Kind == "task");
        }));
        lines.AddRange(MeaningPlans(said + "\n" + told, chinese));
        return lines;
    }

    private static readonly Regex MeaningPlanLine = new(@"\d\s*%|\b(?:week|wk|w)\s*\d|第?\s*[\d一二三四五六七八九十]+\s*周|\b(?:late|lecturer|office|exam|credit)|迟交|晚交|老师|讲师|办公|考试|学分", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>What the course plans hold, in a few words each: enough to know what a part of a course is called. The answers come from the plans themselves.</summary>
    private IEnumerable<MeaningLine> MeaningPlans(string talk, bool chinese)
    {
        if (Knowledge is not SqliteKnowledgeBase kb) yield break;
        var plans = Plans(kb.Documents().Where(d => d.Kind != "review" && !d.Name.StartsWith("raw:", StringComparison.Ordinal) && kb.CanBeCited(d.Id)).ToList(), kb)
            .OrderByDescending(p => CodeOf(p.Document.Name) is { Length: > 0 } code && talk.Contains(code, StringComparison.OrdinalIgnoreCase)).Take(3).ToList();
        foreach (var (document, pages) in plans)
        {
            var rows = pages.SelectMany(h => (h.Text ?? h.Snippet).Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n')).Select(l => Regex.Replace(l, @"\s+", " ").Trim()).Where(l => l.Length > 1).ToList();
            var most = plans.Count == 1 ? 700 : 350;
            if (rows.Sum(r => r.Length + 2) > most) rows = rows.Where(r => MeaningPlanLine.IsMatch(r)).ToList();
            var text = string.Join("; ", rows);
            var name = Path.GetFileNameWithoutExtension(document.Name);
            yield return new MeaningLine(string.Empty, $"{(chinese ? "课程计划 " : "Course plan ")}{name}{(chinese ? "：" : ": ")}{(text.Length <= most ? text : text[..most])}", null, null, null, false);
        }
    }

    // ---- the checks

    private static bool SaidIn(string words, string name) => SaidWhole(words, name) || NamedIn(words, name, strict: false) > 0 || OtherTongue.Names(words, [name]) || SaidParted(words, name);

    /// <summary>「下午剪个头」 of 「剪头」, 「洗个澡」 of 「洗澡」, 「吃顿饭」 of 「吃饭」: a verb and its object, with the little words that stand between them (12-27).</summary>
    private static bool SaidParted(string words, string name) =>
        name.Length is >= 2 and <= 4 && name.All(ch => SearchTerms.IsCjk(ch)) && words.Contains(name[0]) && Regex.IsMatch(words, $"{Regex.Escape(name[..1])}(?:了?一?[个顿次场趟下]|了){Regex.Escape(name[1..])}", RegexOptions.CultureInvariant);

    /// <summary>
    /// "marking lab sheets" of "Mark lab sheets", "boardgames night at Bella's" of "boardgames night", 「和石头打乒乓」 of 「打乒乓球」, "Bank account appointment" of "Bank account appt": the one name that is
    /// nearly the same; null when none or several are (12-27: "no such thing" was said of cards that stood there).
    /// </summary>
    private static string? NearlyCalled(string called, IReadOnlyList<string> names)
    {
        static string Stem(string w) => Regex.Replace(w, "(?:ing|ed|es|s|e)$", string.Empty) is { Length: > 2 } s ? s : w;
        static List<string> Stems(string s) => [.. Regex.Matches(Respelled.Of(LocalEnglish.Plainly(s, []), []).ToLowerInvariant(), @"[a-z]{2,}|\d+").Select(m => Stem(m.Value)).Where(w => w is not ("the" or "my" or "our" or "at" or "with" or "for" or "of" or "to" or "in" or "on" or "and")).Distinct()];
        static int Common(string a, string b)
        {
            var most = 0;
            for (var i = 0; i < a.Length; i++)
                for (var n = most + 1; i + n <= a.Length && b.Contains(a.Substring(i, n), StringComparison.Ordinal); n++) most = n;
            return most;
        }

        if (called.Any(SearchTerms.IsCjk)) return names.Where(n => n.Any(SearchTerms.IsCjk) && Common(called, n) is var c && (c >= 3 && c * 10 >= Math.Min(called.Length, n.Length) * 6 || c >= 2 && c == Math.Min(called.Length, n.Length))).ToList() is [var onlyZh] ? onlyZh : null;
        var own = Stems(called);
        return own.Count > 0 && names.Where(n => !n.Any(SearchTerms.IsCjk) && Stems(n) is { Count: > 0 } its && (its.Count <= own.Count ? its.All(own.Contains) && (its.Count > 1 || its[0].Length > 4) : own.All(its.Contains) && (own.Count > 1 || own[0].Length > 4))).ToList() is [var only] ? only : null;
    }

    private static readonly Regex
        MeantOrderEn = new(@"^(?<verb>add\s+a\s+task\s*:|add|make\s+a\s+study\s+plan\s+for|move|start|make|set\s+the\s+place\s+of|rename|mark|delete|drop\s+the\s+card|undo)\b\s*(?<rest>.*)$", Loose),
        MeantMoves = new(@"\b(?:move[ds]?|moving|chang(?:e|ed|ing)|push(?:ed)?|shift(?:ed)?|swap(?:ped)?|switch(?:ed)?|bring|brought|put\s+(?:it|that)|make\s+(?:it|that|them)|reschedul\w*|postpon\w*|delay\w*|extend\w*|cut|shorten|instead|earlier|later|sooner|longer|shorter|now\s+(?:at|on|from)|is\s+(?:at|on)|starts?|begins?|ends?|over|extra|more(?=\W*$)|only\s+(?:do|has|have|can|free)|can\s+only|can['’]?t|cannot|won['’]?t|rather|better|runs?|takes?|lasts?)\b|改|(?<![交兑转变替])换(?![生算届季乘药汇])|挪|移|推|调|延|提前|早|晚|往[前后]|放到|只能|只有|不行|没空|来不了|变成|变了|多|少|缩|拖", Loose),
        MeantDrops = new(@"\b(?:cancel\w*|delet\w*|remov\w*|drop\w*|scrap\w*|off|clear|erase|get\s+rid|take\s+(?:it|that|this|them)?\s*(?:out|off|away)|no\s+longer|no\s+more|not?|never|don['’]?t|isn['’]?t|aren['’]?t|won['’]?t|forget|skip\w*|ignore|call(?:ed)?\s+off)\b|取消|删|去掉|拿掉|弄[走掉]|搞掉|划掉|加错|多余|重复|撤|(?<![赶跟看比来])不|没|别|算了|停|免了", Loose),
        MeantFinished = new(@"\b(?:done|finish\w*|complet\w*|submit\w*|hand(?:ed)?|sent|return\w*|paid|bought|got|did|in|off|tick\w*|check\w*|cross\w*|over|through|gave|given|wrote|written)\b|完|好了|好啦|交了|还了|买了|买好|付了|寄了|发了|搞定|弄好|弄完|勾|掉了|已经|过了|了", Loose),
        MeantTakesBack = new(@"\b(?:forget\s+(?:it|that)|scrap\s+(?:it|that)|undo|untick|uncheck|unmark|back|revert|restore|never\s*mind|wrong|mistake|didn['’]?t\s+mean|as\s+(?:it\s+was|before)|cancel|no)\b|撤|改回|放回|恢复|原来|弄错|搞错|刚才|不对|算了|取消|(?:别|先别|不)(?:打?勾|标)", Loose),
        MeantCalls = new(@"\b(?:call\w*|name[ds]?|renam\w*|titl\w*|say|says|spell\w*|word|instead|should\s+be|change\w*|not)\b|叫|名|改成|写成|标题|应该是|不是|打错|写错", Loose),
        // "she has choir at 8", 「她八点要看电视剧」: what somebody else does, and nothing in it asks for another time
        MeantOthers = new(@"^\W*(?:(?:but|and|because|cause|cos|since|oh|well|btw)\s+)?(?:she|he|they|(?:my|her|his|our)\s+\w+)(?:\s+(?:has|have|is|are|will|does|do|goes|needs?|wants?|likes?|loves?|gets?|works?|starts?|got)\b|['’](?:s|ll|re)\b)|^\W*(?:因为|不过|但是|可是|哦|对了)?[，,\s]*(?:她|他|他们|她们|我(?:妈|爸|姐|哥|弟|妹|奶奶|爷爷|外婆|外公|室友|同学|朋友))(?!说|让|叫|只)", Loose);

    /// <summary>The student's own words order a change: a word of change, or the day or hour alone right after a change was made or asked for.</summary>
    /// <summary>The student's own words order the change that was read from them, and it is written at once (the user's rule of 12-24: what they change themselves needs no second word).</summary>
    /// <remarks>
    /// Until 12-27 a word of change had to stand in the sentence as well ("move", 改, "instead", "is at … now" and some hundred more). Nobody can list them: of the changes that were read
    /// rightly in 20 sets nobody had seen, 58 in 100 were only put under To confirm, and in 191 of 342 such turns this list alone was the reason (「体检改去礼拜四上午九点」, "review got pushed back
    /// an hr", "tutor cant do tmr, shift it to thurs 5pm"). What keeps a wrong change out of the calendar is not that list. It is the check of the reading (the thing was spoken of,
    /// the day and the hour were said), that all that was said is in the change and nothing else is (SaidInFull.cs), and what speaks against it below.
    /// </remarks>
    private bool OrdersItself(string said) => Against(said) is null && SaysWhatChanges(said);

    /// <summary>What speaks against writing at once what the words say: they wonder, they ask how it stands, somebody else says or wishes it. Null when nothing does.</summary>
    /// <remarks>
    /// A question that asks whether it can be changed, and says to what, is a request: "can we do monday same time", 「组会能推到五点不」, "2.15?" (the answer keys of the two examinations have
    /// all of these changed at once). What asks whether it would do (<see cref="MeantWouldDo"/>) is answered with how it would be and a button, by the rules and by a reading alike (22a). What asks how
    /// it stands is none, whatever was read from it: see <see cref="AboutWhatIs"/>.
    /// </remarks>
    private string? Against(string said) =>
        _ftUnsure == _sentenceFrom ? "it could be another one as well"   // "swap driving and lunch", with two lunches; "the tuesday after" (FromTalk.cs)
        : !OrdersChange(said) ? "the words wonder, or ask which of two"
        : MeantOthers.IsMatch(said) && !ChangeAsked.IsMatch(said) && !OwnWordLast(said) ? "what somebody else does"
        : !MeantDoIt.IsMatch(said) && MoveAsked.Doubtful(said) ? "not certain"
        : (SaysAnother(said) || NwReader && GwFriendSays.IsMatch(said)) && !OwnWordLast(said) ? "said by somebody who does not decide on it"
        : (MeantOthersWish.IsMatch(said) || NwOthersWant.IsMatch(said)) && !OwnWordLast(said) ? "what somebody else wishes"
        : SaidByOther(said) && !OwnWordLast(said) ? "what somebody else said, and not that it is moved"
        : _changeWhen is null && !MeantDoIt.IsMatch(said) && MeantWouldDo.IsMatch(said) ? "it asks whether it would do"
        : !MeantNicely.IsMatch(said) && !MeantDoIt.IsMatch(said) && AboutWhatIs(OrderOf(said)) ? "it asks how it stands, or says how it is believed to stand"
        : null;

    /// <summary>「房东讲他周六在外地，礼拜天早上才得回来」, 「摄影师说典礼那天早上八点半补拍」: how it stands with somebody else. Which thing is to move for it, and to when, was the model's guess (12-27: six of
    /// thirty changes that were written at once and had not been asked for).</summary>
    /// <remarks>Asked of the words as they were typed: 「摄影师说典礼那天」 is a plain day in the words the rules read. "The day of the ceremony" names a day, and not what moves.</remarks>
    private bool SaidByOther(string said)
    {
        var words = _saidNow is { } now0 && _turnNo - now0.Turn <= 1 && now0.Words.Length > 0 ? now0.Words : said;
        if (MeantSaidBy.Match(words) is not { Success: true } by) return false;
        if (MeantAsksUs.IsMatch(words)) return true;
        return !SwChanges.IsMatch(words) && !MeantNamed(MeantThatDayOf.Replace(words[(by.Index + by.Length)..], " "));
    }

    private static readonly Regex
        MeantThatDayOf = new(@"[\u4e00-\u9fff]{1,6}[那当]天|\b(?:the\s+)?day\s+of\s+(?:the\s+)?[\w'’-]+", Loose),
        MeantSaidBy = new(@"(?:^|[，,。；;\s])(?!我|咱|你|您)[\u4e00-\u9fffA-Za-z]{1,8}?(?:说|讲|问|表示|回复?我|通知)(?!好|定|明白|清楚|一下|一声|的(?:是|对)|法|明)|^\W*(?:(?:so|and|oh|hey|ok(?:ay)?|btw|also)[,\s]+)*(?!(?:i|we|you)\b)(?:(?:my|the|our)\s+)?[A-Za-z]+(?:\s+[A-Za-z]+)?\s+(?:just\s+)?(?:says?|said|told\s+(?:me|us)|texted|messaged|wrote|reckons)\b", Loose),
        // 「中介说周六不行问周日下午可以不」: they ask, and nothing is agreed yet
        MeantAsksUs = new(@"问[^，,。；;]{0,14}(?:可以|行|方便|有空)(?:不|吗|么|没)?|\basks?\s+(?:if|whether)\b", Loose);

    /// <summary>"would friday be better for that", 「改成四点行不」, 「周五会不会更好」: whether it would do is asked, not that it is done. It is shown as it would be, with the button that does it (docs, 22a).</summary>
    private static readonly Regex MeantWouldDo = new(
        @"\b(?:would|will|wouldn['’]?t)\s+(?!(?:you|u|like|love|prefer|rather)\b)(?:[\w:.'’-]+\s+){1,5}?(?:be\s+(?:better|ok(?:ay)?|good|fine|easier|possible|too\s+\w+|a\s+problem)|work|suit|do|fit)\b"
        + @"|^(?!.*(?:把|帮|给我|能不能|可不可以|要不|干脆))(?=.*(?:\d|[点半号刻]|周[一二三四五六日天末]|星期|礼拜|[今明后]天|改|挪|推|换|移|调|提前|提早|晚|早|延)).{2,30}(?:行不行?|行吗|行么|好不好|好吗|合适[吗不]|怎么样|如何)[？?\s]*$|(?:会不会|是不是|会)(?:更|比较)(?:好|方便|合适)", Loose);

    /// <summary>"Sam says the lab runs until 3.15 so start it at 3.30", 「她四点才到那就四点开始」: what the other one says is why, and the hour at the end is the student's own word.</summary>
    /// <remarks>Without an hour or a day of its own ("I heard it moved to Saturday, please change it") what was heard is all there is, and it waits (AtOnce.cs, OrderBare).</remarks>
    private bool OwnWordLast(string said) => DoThat.IsMatch(said) || MeantOwnLast.Match(said) is { Success: true } own && (SaysWhen(own.Value) || HourSaid.IsMatch(own.Value) || BareHourIn(own.Value) is not null || SaidInFull.NumberAlone(own.Value) || Regex.IsMatch(own.Value, @"\bhalf\b|\bquarter\b|半|刻", Loose));

    private static readonly Regex MeantOwnLast = new(
        @"(?:^|[.!?;,])\s*[\w:' ]{1,24}\s+it\s+is(?:\s+then)?[.!\s]*$|\b(?:so|then)\s+(?:(?:pls|please|just|lets|let['’]?s|can\s+(?:you|u|we)|could\s+(?:you|u|we))\s+)*(?:make|move|push|shift|put|set|do|have|start|begin|end|finish|call|change)\b[^.!?;]{2,40}[.!\s]*$"
        + @"|(?:那(?![天个些边里儿么时位种次样])就?|所以就?)(?:把它?)?(?:改|挪|调|换|推|定|约)?[^，,。；;！!？?]{2,14}[吧了啊]?[。！!\s]*$", Loose);

    /// <summary>
    /// The words ask how it stands, or say how the student believes it stands: no order, whatever a model read from them. "the dentist is at 4?", "wait isnt it at 4", "i thought it was
    /// at 4", "at 4 or 5?", 「是十点吧」, 「我记得是十点」, 「十点还是十一点」. Until 12-27 a list of words of change had to be in the sentence and kept these out by the way; that list also
    /// kept out more than half of the orders, so it is gone, and what it was good for is said here by itself.
    /// </summary>
    /// <remarks>
    /// A part that ends in a question mark asks for the change when it says so ("can we", "instead", "ok", 「行吗」), and offers it when nothing but the hour or the day stands in it
    /// ("2.15?", "monday same time?"); with more in it ("haircut at 4?") it asks about that. A part behind it that says when puts the question right ("… earlier?? no wait, thursday").
    /// </remarks>
    private bool AboutWhatIs(string said)
    {
        if (MeantBelieved.IsMatch(said) || MeantOneOfTwo.IsMatch(said)) return true;
        if (said.Any(SearchTerms.IsCjk) ? MeantAsksZh.IsMatch(said) : MeantAsksHead.IsMatch(said) || MeantAsksTag.IsMatch(said)) return true;
        foreach (Match part in MeantAskedPart.Matches(said))
        {
            var behind = said[(part.Index + part.Length)..];
            if (SaysWhen(behind) || HourSaid.IsMatch(behind) || BareHourIn(behind) is not null) continue;
            var last = part.Value[(part.Value.LastIndexOfAny([',', '，']) + 1)..];
            if (!MeantAsksFor.IsMatch(last) && MeantOnlyWhen.Replace(last, " ").Any(char.IsLetter)) return true;
        }

        return false;
    }

    private static readonly Regex
        // how the student believes it stands
        MeantBelieved = new(@"\bthat(?:['’]?ll|\s+will|\s+would)\s+be\b|\bi\s+(?:thought|remember(?:ed)?|recall(?:ed)?|assumed|figured|swear|swore)\b(?!\s+(?:about|of|to)\b)|\b(?:pretty|quite|fairly|kinda)\s+sure\b|\bcould(?:['’]?ve|\s+have|a)\s+sworn\b|\b(?:afaik|iirc)\b|\bas\s+far\s+as\s+i\s+(?:know|remember|recall)\b"
            + "|我还?(?:记得|以为|记着)|印象[中里]|没记错|记错了?[吗吧没]|不是说", Loose),
        // one of two hours, or of two days; 「改周四还是八点」 is a day and "still at seven", and no choice
        MeantOneOfTwo = new(@"\d\s*(?:[ap]\.?m\.?)?\s+or\s+(?:(?:at|maybe|like)\s+)*\d|\b(?:mon|tues?|wed(?:nes)?|thu(?:rs?)?|fri|sat(?:ur)?|sun)(?:day)?\s+or\s+(?:(?:on|the|maybe|next)\s+)*(?:mon|tue|wed|thu|fri|sat|sun)|\b(?:morning|afternoon|evening|night|today|tomorrow|tonight)\s+or\s+(?:(?:in|the|maybe)\s+)*(?:morning|afternoon|evening|night|today|tomorrow|tonight)\b"
            + @"|(?:点半?|点钟|[刻分]|\d)\s*还是\s*(?:上午|下午|晚上|早上|中午)?\s*(?:\d{1,2}|[一二两三四五六七八九十]{1,3})\s*[点:：]|(?:周|星期|礼拜)[一二三四五六日天]\s*还是\s*下?个?(?:周|星期|礼拜)[一二三四五六日天]"
            + @"|(?:今天|明天|后天|[号日])\s*还是\s*(?:今天|明天|后天|大后天|\d{1,2}\s*[号日]|[一二三四五六七八九十]{1,3}[号日])|(?:上午|下午|晚上|早上|中午)\s*还是\s*(?:上午|下午|晚上|早上|中午)", Loose),
        // the order of words of a question, at the head of the sentence or of a part of it ("were going to the blue room" is "we're going")
        MeantAsksHead = new(@"(?:^|[,.;!?]\s+)\W*(?:(?:so|and|but|ok(?:ay)?|wait|hey|um+|oh|then|btw|hmm+|eh|hang\s+on|hold\s+on)[,\s]+)*(?:is|are|was|were(?!\s+(?:\w+ing|gonna|at|in|on|not|still|all|both|just|now|supposed)\b)|am|isn['’]?t|aren['’]?t|wasn['’]?t|weren['’]?t|does|doesn['’]?t|didn['’]?t|when|whens|when['’]s|what(?!\s+(?:about|abt|bout|if)\b)|whats|what['’]s|which|where|wheres|where['’]s|who|whose|why(?!\s+(?:not|don['’]?t|dont)\b)|how(?!\s+(?:about|abt|bout)\b)|(?:do|did|don['’]?t|have|has|had|haven['’]?t)\s+(?:i|we|you|u|they|he|she))\b", Loose),
        // a tag behind it that asks whether it is so
        MeantAsksTag = new(@"\b(?:right|correct|yeah|yea|ya|yes|no|huh|eh)\s*\?+\s*$|\b(?:innit|is\s*n['’]?t\s+it|isnt\s+it|is\s+it|or\s+not|or\s+what)\s*[?.!]*\s*$|,\s*(?:right|correct)\s*[.!]*\s*$", Loose),
        MeantAsksZh = new(@"是不是|有没有|对不对|对吧|是吧|是吗|对吗|没错吧|几点|什么时候|啥时候|几时|哪天|哪一天|多久|多长时间|几号|星期几|周几|礼拜几|哪个|哪里|哪儿|为什么|怎么(?!样)|来着|(?<!行|可以|好|能|成|中|可|这|那|怎|什|多)[吗么][？?]*\s*$", RegexOptions.CultureInvariant),
        // a part that ends in a question mark
        MeantAskedPart = new(@"[^.!?。！？;；]*[?？]+", RegexOptions.CultureInvariant),
        // it asks for it: whether it can be so
        MeantAsksFor = new(@"\b(?:can|could|may|shall|let['’]?s|lets|how\s+about|what\s+about|why\s+not|instead|rather|ok(?:ay)?|alright|fine|possible|works?|doable|pls|please|mind)\b|行不行|可不可以|好不好|能不能|可以|行吗|好吗|成吗|能[^，,。？?]{1,14}不|怎么样|如何|要不|不如|干脆|吧", Loose),
        // an hour or a day and the small words around it: all that an offer holds
        MeantOnlyWhen = new(@"\d+\s*(?:[ap]\.?m\b\.?)?|\b(?:[ap]\.?m\.?|noon|midday|mornings?|afternoons?|evenings?|nights?|tonight|today|tomorrow|tmr|tmrw|(?:mon|tues?|wed(?:nes)?|thu(?:rs?)?|fri|sat(?:ur)?|sun)(?:day)?)\b|\b(?:at|on|by|to|till|until|around|about|like|maybe|say|then|so|or|and|the|same|time|day|next|this|week|half|past|quarter|ish|oclock|o['’]clock|earlier|later|after|before|following|coming|weekend|in|morning)\b"
            + "|[一二两三四五六七八九十零点半分号日周天月上下午早晚今明后昨个星期礼拜钟整刻同样时间那就]", Loose);

    private bool SaysWhatChanges(string said) =>
        _changeWhen is not null || SaysWhen(said) || HourSaid.IsMatch(said) || BareHourIn(said) is not null || ShiftSaid(said) is not null || MinutesSaid(said) is not null || said.Any(char.IsDigit) || MeantLeans.IsMatch(said) || MeantNamed(said) || MeantSaysWhat.IsMatch(said);

    // 「会往后放两天行不行，改一下」: asked first, and then ordered
    // "career fair next week i wanna go", 「想去听那个急救课」, "i should get my resume checked": asked for its day (12-27)
    private static readonly Regex MeantWantsIt = new(@"\bi\s+(?:(?:really|also|still|kinda|probably)\s+)*(?:wanna|want\s+to|would\s+like\s+to|should|need\s+to|have\s+to|gotta|must)\b(?!\s+(?:sleep|cry|die|scream|quit|nap|rest|give\s+up|know|say|ask|see|think|be|stop|go\s+home)\b)|^(?:我|也|还|真|好)*(?:想去|想参加|想报|得去|该去|要去|打算去)(?!死)", Loose);

    private static readonly Regex MeantAhead = new(@"(?:后面|往后|后边)的?(?:这|那)?(?:一个?|几个?|两个?|三个?|\d+个?)?(?:周|礼拜|星期|月|天|日子)", RegexOptions.CultureInvariant);

    private static readonly Regex MeantWeekend = new(@"(?<!\b(?:next|last)\s)\bweekend\b|(?<!下个?)周末", Loose);

    private static readonly Regex
        MeantOwnHours = new(@"\d{1,2}(?:[:.]\d{2})?\s*(?:[ap]\.?m\.?)?\s*(?:to|-|–|till?|until)\s*\d{1,2}|[点半刻]\S{0,2}到\S{0,3}(?:\d{1,2}|[一二两三四五六七八九十])点", Loose),
        MeantPutItIn = new(@"(?:放|写|记|加|排)进去|\b(?:put|stick|add|pop)\s+(?:it|that|this)\s+(?:in|down)\b", Loose);

    // 「看完牙直接去图书馆，不用另外记」: told, and nothing is put down
    private static readonly Regex MeantNoNote = new(@"[，,]\s*(?:就)?(?:不用|不必|别|先别)(?:另外|再|单独|特意)?(?:记|加|写|放|存)(?:了|进去|下来|上)?[吧啊哦]?\W*$|(?:不用|不必)(?:另外|单独|特意|额外)(?:再)?(?:记|加|写|放|存)(?:了|进去|下来|上)?[吧啊哦]?\W*$|[,.]\s*(?:no\s+need\s+to|don['’]?t|dont)\s+(?:add|note|write|save|put)\b[^,.]{0,14}\W*$", Loose),
        // 「得取消，记任务」, "need to cancel it, as a task"
        MeantAsTask = new(@"(?:记|加|写|放|列|存)(?:个|一个|进|到|成|为)?(?:任务|待办)|\b(?:as|make\s+it|add)\s+(?:a\s+)?(?:task|to-?\s?do)\b", Loose);

    private static readonly Regex MeantDuty = new(@"\bi\s+(?:(?:still|also|really)\s+)?(?:need|have|got|gotta|must|should)\s+(?:to\s+)?|得去?|要去|需要|必须", Loose);
    private static readonly Regex MeantOnlyWeekday = new(@"^\W*(?:(?:ok(?:ay)?|yes|yeah|so|say|maybe|on|by|the|let['’]?s\s+say)[,\s]+)*(?:mon|tues?|wed(?:nes)?|thu(?:rs)?|fri|sat(?:ur)?|sun)(?:day)?(?:\s+(?:then|please|pls|is\s+fine|works))?\W*$|^\W*(?:那|就|嗯|好|[，,\s])*(?:周|星期|礼拜)[一二三四五六日天](?:吧|好了|就行|也行|前)?\W*$", Loose);

    private static readonly Regex MeantWakeName = new(@"^(?:起床|叫醒我?|wake\s+up|get\s+up)$", Loose), MeantWakes = new(@"叫我|叫醒|闹钟|喊我|睡到|\bwake\b|\balarm\b", Loose);

    private static readonly Regex MeantCancels = new(@"取消|退掉|退了|删|\b(?:cancel|delete|drop|quit|unsubscribe)\b", Loose);

    private static readonly Regex MeantOnlyThat = new(@"只(?:要|用)?(?:记|加|放|写|存)[^，,。]{1,12}?(?:就行|就好|就可以|即可|就够)|\b(?:just|only)\s+(?:add|note|put|save|write)\s+(?:down\s+)?the\b", Loose);

    // 「我周五考试几点」 with the exam on the Friday after next
    private static readonly Regex MeantBareWeekday = new(@"(?<![上下这本]个?)(?:周|星期|礼拜)[一二三四五六日天]|(?<!\b(?:next|last|this|coming)\s+)\b(?:mon|tues|wednes|thurs|fri|satur|sun)day\b", Loose),
        MeantFirstFree = new(@"\b(?:first|earliest|next)\s+(?:free|empty|open|clear)\b|第一个?(?:空|有空|没事)|最早(?:的)?(?:空|有空)", Loose),
        MeantDayBefore = new(@"(?:前|头)一?天|提前一天|(?:前|头)一?晚|前夜|(?<!\b(?:same|that|this)\s+)\b(?:the\s+)?(?<!\b(?:same|that|this)\s+)(?:day|night|evening)\s+before\b", Loose);

    private static string DayZh(int day) => (day >= 30 ? "三十" : day >= 20 ? "(?:二十|廿)" : day >= 10 ? "十" : string.Empty) + (day % 10 == 0 ? string.Empty : "一二三四五六七八九"[day % 10 - 1].ToString());

    private static string SmZh(int hour) => hour is >= 0 and <= 12 ? new[] { "零", "一", "[二两]", "三", "四", "五", "六", "七", "八", "九", "十", "十一", "十二" }[hour] : "零";

    private static readonly Regex MeantRepeats = new(@"每(?:个)?(?:月|天|日|年)|每两周|每隔一?周|\bevery\s+(?:month|day|year|other\s+week|two\s+weeks)\b|\b(?:monthly|daily|yearly|fortnightly)\b", Loose);

    private static readonly Regex MeantEveryTask = new(@"(?:两个|2个|三个|所有|全部|每个)的?(?:截止(?:日期|时间)?|任务|待办|ddl)|(?:截止|任务|ddl)(?:全部?|都)|\b(?:both|all|every)\s+(?:of\s+)?(?:(?:my|the)\s+)?(?:deadlines?|tasks?|due\s+dates?|to-?dos?)\b", Loose);

    private static readonly Regex MeantDoIt = new(@"(?:改一?下|帮我改|改了吧|改过来|就这么改)[吧了啊]?[。！!\s]*$|\b(?:change|move|fix)\s+it\s*(?:pls|please|then|for\s+me)?\W*$|\byes\s+(?:change|move)(?:\s+it)?\W*$", Loose),
        // 「医院说设备坏了，看牙只能下午两点四十」, 「报告老师收早了，28号就要」, "i mixed up, lab report is the 28th", "so lets do group meeting online": it is so now, and the calendar follows
        MeantFactNow = new(@"我(?:就)?(?:说|答应|回|跟[他她]说)(?:了)?(?:行|可以|好|没问题|同意)(?:的|了|啊)?\W*$|\bi\s+(?:said|told\s+(?:him|her|them))\s+(?:it['’]?s\s+|that['’]?s\s+)?(?:yes|ok(?:ay)?|fine|sure|no\s+problem)\b|\bi\s+agreed\b|(?:只能|只好|必须|得)(?=[^，,。？?]{0,8}(?:[\d一二两三四五六七八九十]{1,3}\s*[点:：]|(?:周|星期)[一二三四五六日天]|\d{1,2}[号日]))|收早了?|提前收|(?:[号日]|(?:周|星期)[一二三四五六日天])就要|[延宽续]到|\blet['’]?s\s+(?:do|have|make|hold)\b|\bput\s+(?:the|my|our)\s+\w|\b(?:extended|renewed)\b|\bmixed\s+(?:(?:it|them|that|those|these)\s+)?up\b", Loose);

    // "in the library", "online", "call it …", 「改线上」: a place or a name is said
    private static readonly Regex MeantItsDay = new(@"\b(?:the\s+)?same\s+day\b|\bthat\s+day\b|同一天|那天|当天", Loose);

    /// <summary>「老吴前面有实验，那12点45」, "he has class until quarter past, so half past": the hour is for what was talked of, and what stands in front is only why.</summary>
    private string WithoutReason(string said, bool chinese)
    {
        if (Clause.Split(said).Select(c => c.Trim()).Where(c => c.Length > 0).ToList() is not { Count: > 1 } clauses) return said;
        var last = clauses[^1];
        return last.Length <= (chinese ? 14 : 34) && (HourSaid.IsMatch(last) || BareHourIn(last) is not null || SaysDay(last)) && MeantSoThen.IsMatch(last) && OwnWords(MeantSoThen.Replace(last, " "), chinese).Length < 2 && !AsksByForm(last) ? last : said;
    }

    private static readonly Regex MeantSoThen = new(@"^\W*(?:(?:and\s+)?(?:so|then|ok(?:ay)?|let['’]?s\s+(?:say|do)|(?:better\s+)?make\s+it|better)[,\s]+)+(?:make\s+it\s+)?|^\W*(?:那么?|就|那就|所以|干脆|不如|还是|改成?|改到|[，,\s])+", Loose);

    private static readonly Regex MeantThingTo = new(@"^\W*(?:(?:and|also|then|ok(?:ay)?|plus)[,\s]+)*(?:the\s+|my\s+)?[A-Za-z][\w ]{2,30}?\s+to\s+\S|^\W*(?:还有|再把?|也把?|把|[，,\s])*[^，,。？?]{2,12}?也?(?:改|挪|移|换|调)?(?:到|成)\S", Loose);

    private static readonly Regex MeantSaysWhat = new(@"\b(?:in|at|on|online|zoom|teams|place|venue|room|call|name|rename|undo|back|deadline)\b|在|地点|地方|教室|线上|线下|图书馆|食堂|叫|名字|撤|回|截止", Loose);

    // "can you move the group meeting to thursday": no question, for all its form; "can we do 9 instead" is one
    private static readonly Regex MeantNicely = new(@"^\W*(?:(?:ok(?:ay)?|so|then|and|well|hey|hi|great|cool|thanks?)[,.!\s]+)*(?:can|could|would|will)\s+(?:you|u|ya)\s+(?:(?:please|pls|maybe|also|just|kindly)\s+)*(?:move|push|shift|bring|put|change|reschedule|postpone|delay|make|set|switch|swap|extend|shorten|rename|call|mark)\b(?!.*\b(?:if|or)\b)|^\W*(?:(?:那|好|嗯|哦|行)[，,\s]*)*(?:(?:能不能|可不可以|能|可以|可否)?(?:麻烦)?(?:你|您)?(?:帮我|替我|帮忙))[^？?]{0,40}(?:改|挪|推|移|换|调|延|提前)", Loose);

    // "the group meeting is at 4 now", 「看牙医要一个小时」: it is so already, and the calendar follows
    // "due date for the book is wrong, should be 29 dec", 「实验三报告的截止写错了，应该是31号」
    private static readonly Regex MeantCorrects = new(@"\b(?:is|was|are|were|got|its|it['’]s)\s+(?:the\s+)?wrong\b|\bshould\s+(?:be|have\s+been)\b|\bsupposed\s+to\s+be\b|(?:写|记|弄|搞|标|填|看|放|排)错了?|应该是|不是[^，,。]{1,10}[，,]?\s*是", Loose);
    private static readonly Regex MeantReason = new(@"^.{4,80}?(?:,\s*|\s+)(?:so|then|therefore|hence)\s+(?<o>(?:can|could|let|make|move|push|shift|change|put|do|we|i|its|it)\b.+)$|^[^，,]{2,40}[，,]\s*(?:所以|那就?|因此)(?<o>.+)$", Loose);
    private bool _onlyShown;   // the reading of this turn is used, and written only with the button

    // the thing a sentence was about, as the model read it: this turn's, and the one of the turns before (12-27)
    private (string Name, int Turn)? _leanedOn, _leansNow;

    private void NoteLeaning(Meaning read, List<MeaningLine> lines)
    {
        if (_leansNow is { } earlier && earlier.Turn < _turnNo) _leanedOn = earlier;
        if (LeansOn(read, lines) is { } thing) _leansNow = (thing, _turnNo);
    }

    private static string? LeansOn(Meaning read, List<MeaningLine> lines) =>
        lines.Select(l => l.Name).FirstOrDefault(n => n.Length > 1 && n.Equals(read.Lean.Trim(), StringComparison.OrdinalIgnoreCase))
        ?? (lines.Select(l => l.Name).Where(n => n.Length > 2 && read.Say.Any(s => s.Contains(n, StringComparison.OrdinalIgnoreCase))).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [var one] ? one : null);

    private static readonly Regex MeantStates = new(@"\bis\s+(?:now\s+)?(?:at|in|on)\s+[^,.?!]{2,40}\bnow\b|\bis\s+now\s+(?:at|in|on)\b|现在(?:是)?在|(?:地点|教室|地方)(?:现在)?(?:改|换|变)|\bwill\s+be\s+(?:held|at|in|on|moved)\b|\b(?:now|moved|changed)\b.*\d|\d.*\bnow\b|\b(?:will\s+)?(?:takes?|lasts?|runs?|needs?)\s+(?:only\s+|about\s+|until\s+|till\s+)?(?:an?\b|one|two|three|half|\d)|\b(?:starts?|begins?|ends?|finish(?:es)?)\s+(?:at|only|earlier|later|\d)|(?:要|得|只要|大概|一共)\s*[\d一二两三四五六半]+\s*(?:个半?小时|小时|分钟|个钟)|现在(?:是|在)|变成|变了", Loose);

    private static readonly Regex MeantAboutTime = new(@"\b(?:only|can['’]?t|cannot|instead|rather|better|moved?|chang\w*|earlier|later|free|busy|prefers?|wants?|asked|said|says|is\s+coming|joins?|at\s+\d|(?:half|quarter)\s+(?:past|to)|on\s+\w+day)\b|只|不行|来不了|没空|有空|改|换|提前|推迟|晚点|早点|说|问|想|要求|也来|一起", Loose);

    private static readonly Regex MeantOrdersWord = new(@"\b(?:make\s+(?:it|that|them)|put\s+(?:it|that|them)|bring\s+(?:it|that|them)|move|change|push|shift|swap|switch|reschedule|postpone|delay|extend|shorten|cut|set|start|call|rename|mark|tick|cross)\b|改|换|挪|移到|推[迟后到]|调|延|提前|往[前后]|放到|写上|写成|叫|标|勾", Loose);

    private static readonly Regex
        MeantStretch = new(@"\b(?:(?:this|next|that|the|coming)\s+)?(?:week(?:end)?|month)s?\b(?!\s*\d)|(?:这|那|下|上|本|整)个?(?:周末|周|星期|礼拜|月)(?![一二三四五六日天\d])|周末|月底|月初", Loose),
        MeantGetThere = new(@"赶|来得及|去得?了|到得了|能去|能到|够不够", RegexOptions.CultureInvariant),
        MeantCanIt = new(@"(?:能|可以|来得及|赶得上|赶得及)[^，,。？?！!]{0,16}(?:吧|吗|么|不|呢)\W*$|(?:来得及|赶得上|赶得及)", RegexOptions.CultureInvariant),
        MeantJustDone = new(@"(?:刚|已经|都)?[^，,。]{0,8}(?:还掉|还|交上去|交上|交出去|交|写完|做完|弄完|搞定|买好|解决|办好|填好|发出去|寄出去|洗好|修好)[了啦]|[写做弄看读填背洗浇寄修打扫整理]完[^，,。了]{1,6}了|\b(?:(?:finally|just|already|is|are)\s+(?:sent|submitted|done|in|finished|out(?=\s*(?:$|[,.;!])))|returned|submitted|(?:handed|turned|sent|gave|put)\s+(?:\w+\s+){0,4}in|finished|done\s+with|dropped\s+(?:\w+\s+){1,4}off|(?:gave|took|brought)\s+(?:\w+\s+){1,4}back)\b", Loose),
        MeantNothingOn = new(@"(?:今天|今晚|明天|明晚|后天|晚上|下午|上午|早上|周末|(?:周|星期|礼拜)[一二三四五六日天])[^，,。]{0,4}(?:没事|没什么事|没安排|没课|有空|空着|没别的)[^，,。]{0,3}(?:吧|吗|么)", RegexOptions.CultureInvariant),
        // 「票还没买呢」: no question, for all its 呢
        MeantStillZh = new(@"(?:还(?:没|不|有|在|是|早)|才|正|着|可)[^？?什么啥哪谁几怎多]{0,12}呢[。！!~～…]*$", RegexOptions.CultureInvariant),
        MeantDoesIt = new(@"^\W*(?:(?:ok(?:ay)?|alright|fine|good|great|cool|yes|yeah|sure|thanks?|right|got\s+it)[,.!\s]+)+(?:then\s+)?(?:i['’]?ll|i\s+will|let\s+me|i['’]?m\s+going\s+to|gonna)\b|^\W*(?:好的?|行|嗯+|哦+|可以|明白|懂了|知道了|收到|谢谢|成)[，,。！!\s]+(?:那)?我(?:自己)?(?:这就|马上|先|待会儿?|等下|一会儿?|回头|现在)?(?:去|来|试|看|弄|改|点|勾|设|找)", Loose),
        MeantPraises = new(@"^\W*(?:(?:the\s+)?(?:first|second|third|last|1st|2nd|3rd)(?:\s+one)?\s+(?:is|sounds|looks)\s+)?(?:(?:that|this|it)(?:['’]?s|\s+is|\s+sounds|\s+looks)\s+)?(?:pretty\s+|really\s+|very\s+|so\s+)?(?:nice|good|great|cool|perfect|funny|lovely)(?:\s+one)?\W*$|^\W*(?:第[一二三四五六]个|这个|那个|最后一个)?(?:名字)?(?:还|挺|很|真|蛮|都)?(?:不错|好听|好看|好玩|可以|挺好|很好|喜欢|有意思)(?:的|啊|呀|诶|哈|哦|了)*\W*$|^\W*我(?:还是)?(?:更|比较|最)?喜欢第?[一二三四五六]个", Loose),
        MeantAdvice = new(@"^\W*(?:(?:so|then|and|hm+|do\s+you\s+think)[,\s]+)*(?:should|shall)\s+(?:i|we)\b|(?:要不要|该不该|需不需要|用不用|应不应该)(?:给|跟|和|告诉|发|写|回)[^，,。]{0,14}\W*$", Loose),
        MeantOpinion = new(@"\b(?:(?:do\s+)?you\s+(?:think|reckon|recommend|suggest)|in\s+your\s+opinion|your\s+opinion|what\s+would\s+you)\b|你(?:觉得|看呢|认为|猜|说呢|推荐|建议)", Loose);

    /// <summary>The words of a name that were typed: "lunch" of "lunch with Mia" in "cancel the lunch".</summary>
    private static string SharedWith(string said, string name, bool chinese)
    {
        if (!chinese) return string.Join(' ', Regex.Matches(name, "[A-Za-z0-9]{3,}").Select(m => m.Value).Where(w => Regex.IsMatch(said, $@"\b{Regex.Escape(w)}\b", RegexOptions.IgnoreCase)));
        for (var length = name.Length; length >= 2; length--)
            for (var i = 0; i + length <= name.Length; i++)
                if (said.Contains(name.Substring(i, length), StringComparison.Ordinal)) return name.Substring(i, length);
        return string.Empty;
    }

    private static bool AsksItsDay(string said) => Regex.IsMatch(said, @"\b(?:when|what\s+(?:day|time|date))\b|几号|几点|什么时候|哪天", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>「不要把事情推到最后一天」, 「改成三点到五点就太长了」, "9 is too early": a change is spoken of, and none is asked for. Another clause may still order one (「别改到周五，改到周四」).</summary>
    private bool OrdersNothing(string said)
    {
        said = said.Replace("别的", "其他", StringComparison.Ordinal);   // 「那天别的都推掉」
        if (NwReader && _lastAtOnce is { } written0 && _turnNo - written0.Turn <= 1 && GwNotYet.IsMatch(said)) return false;   // "don't change first", behind a change: it is taken back
        if (_lastAtOnce is { } moved0 && _turnNo - moved0.Turn <= 1 && MeantStayAsItWas.IsMatch(said)) return false;
        // 「算了算了不能再拖了给我今天下午两点排一个小时写它」, 「我跟别人换班了我只值下午了一点开始」: an order without a comma behind what orders nothing
        if (MeantGiveMe.IsMatch(said)) return false;
        var clauses = Regex.Split(said, @"[，,。；;！!]+|\.\s+").Where(c => c.Trim().Length > 0).ToList();
        return clauses.Any(c => MeantNoOrder.IsMatch(c)) && !clauses.Where(c => !MeantNoOrder.IsMatch(c)).Any(c => MeantOrdersWord.IsMatch(c) || ChangeAsked.IsMatch(c) || SaysWhen(c) || HourSaid.IsMatch(c) || BareHourIn(c) is not null || AsksToDelete(c) || PutsDown(c));
    }

    /// <summary>「她一点才到」, "he can't do 11, 1 instead", right after that thing was put down or told: a new hour for it. A card takes it; an entry is only shown with it.</summary>
    private static bool MovesJustPut(Meaning read, string said, bool chinese, List<MeaningLine> lines, List<(string Said, string Answer)> before) =>
        read.Say is [var one] && (HourSaid.IsMatch(said) || BareHourIn(said) is not null || IntentFrame.AllTimes(said).Count > 0) && !RkRhetoric.IsMatch(said) && VerbOf(one, chinese) == "move" && before.Count > 0
        && lines.Any(l => l.Name.Length > 1 && one.Contains(l.Name, StringComparison.OrdinalIgnoreCase) && (l.Card || before[^1].Answer.Contains(FrameMessages.Shown(l.Name), StringComparison.OrdinalIgnoreCase)));

    private static readonly Regex MeantPutsRight = new(@"\bnot\s+(?:at\s+|on\s+)?(?:\d|mon|tue|wed|thu|fri|sat|sun)|^\W*(?:oh|wait|no|nope|sorry|oops|hm+|actually)\b|\bactually\b|不是|才对|其实|^(?:哦|啊|不对|等等|错了|诶)", Loose);
    private static readonly Regex MeantSwaps = new(@"让.{1,10}用.{1,12}的(?:时间|时段|那个点)?|\b(?:swap|switch|trade|exchange|flip)(?:s|ed)?\b|对调|互换|调换|对换|换一?下|调一?下(?:顺序|时间)?|调个(?=\W*$)|^换个.{1,8}(?:跟|和|同|与)", Loose),
        MeantGap = new(@"\bgap\b|\bin\s*between\b|\bbetween\s+(?:them|those|these|the\s+two)\b|中间|空档|空隙|空当", Loose);
    private static readonly Regex MeantAsksWhen = new(@"^(?:when|what\s+time|where|how\s+long)\b|(?:是什么时候|几点(?:开始|结束)|在哪|多久|多长时间|是哪天)[？?]?$", Loose);
    private int _knownAt = -9;   // the last turn that was answered from what the model knows
    private static readonly Regex MeantAlsoThere = new(@"也(?:有|能|可以|行|是|用|算)|呢[？?\s]*$|\b(?:too|also|as\s+well)\b|^\W*(?:and|so)\s+(?:on|in|for|what\s+about)\b|\bwhat\s+about\b", Loose);
    private static readonly Regex MeantThatsWhen = new(@"\b(?:that['’]?s|that\s+is|that\s+was|this\s+is|its|it['’]s)\s+(?:exactly\s+|just\s+)?(?:when|where|what|why|how|who)\b(?![^?]*\?)", Loose);

    private static readonly Regex MeantPutOff = new(@"再说|以后再|下次再|改天|先不(?!急)|暂时不|先放(?:一?放|着)|\b(?:another|some\s+other)\s+(?:time|day)\b|\bhold\s+off\b|\brain\s*check\b|\bwait\s+(?:till|until|for)\b|\bnot\s+(?:now|yet|this\s+(?:week|time))\b|\bput\s+(?:it|that)\s+off\b", Loose);

    private static readonly Regex MeantFallsThrough = new(@"都不来|都来不了|都鸽了|没人来|不搞了|不办了|\bbail(?:ing|s)?\b|\bdropp(?:ed|ing)\s+out\b|\bflaking\b|\b(?:no\s+one|nobody)(?:['’]?s|\s+is)?\s+coming\b|放.{0,3}鸽子|爽约|不来了|来不了|去不了|不去了|去不成|泡汤|黄了|取消了|没戏了|\b(?:cancel(?:l)?ed|bailed|flaked|stood\s+me\s+up|not\s+coming|can['’]?t\s+(?:make|come)|pulled\s+out|ditched)\b", Loose);
    private static readonly Regex MeantFromTo = new(@"\bfrom\s+\d[^,]{0,14}\s+to\s+\d|[点點:：半]\S{0,3}到\s*(?:[早上中下晚]\S)?[\d一二两三四五六七八九十]", Loose);

    private static readonly Regex MeantReschedules = new(@"改|挪|推|延|提前|换|\b(?:move|shift|push|change|reschedul|postpone|swap)", Loose);

    private static readonly Regex MeantStayAsItWas = new(@"\b(?:after\s+all|on\s+second\s+thoughts?|as\s+it\s+was|how\s+it\s+was|the\s+way\s+it\s+was|was\s+(?:fine|better|ok(?:ay)?)|leave\s+it\s+(?:as|where|how))\b|原样|(?:还是|保持|照|按|就)原来|别(?:挪|改|动)(?:了|啦|吧|它)?(?=\W*$)|不(?:挪|改|动)了", Loose);
    private static readonly Regex MeantNoOrder = new(@"^\W*i\s+(?:(?:really|always|often|usually|never|just|already|still|also|sometimes)\s+)*(?:move|change|shift|switch|cancel|postpone|reschedule)d?\b(?!\s+(?:it|that|this|these|those|them|the|my|our)\b)|^\W*我(?:总是|老是|经常|常常|一直|真的|老)(?:[^，,。]{0,4})(?:改|换|挪|推)|(?:(?<!要)不要|别|(?<!能)不能|(?<!该)不该|不应该|(?<!想)不想|(?<!用)不用|不必|没必要|不许|不准)(?!忘)[^，,。]{0,8}?(?:改|换|挪|移|推|拖|调|延|提前)|(?:改|换|挪|推|移|调|延|提前)[^，,。]{1,16}?就(?:太|会|来不及|赶不上|撞|没时间|不行|晚|迟)"
        + @"|\b(?:don['’]?t|do\s+not|never|shouldn['’]?t|should\s+not|won['’]?t|no\s+need\s+to)\s+(?!forget\b)(?:\w+\s+){0,2}?(?:move|change|push|shift|put|bring|leave|postpone|delay|reschedule|extend)\b|\b(?:is|would\s+be|will\s+be)\s+(?:way\s+|a\s+bit\s+)?too\s+(?:late|early|long|short|soon|tight)\W*$", Loose);

    /// <summary>The reading as it may be carried out, or null when it does not fit what was said: a name that was not spoken of, a change nobody asked for, a day or an hour from nowhere that nothing said can replace.</summary>
    private Meaning? CheckedMeaning(Meaning read, string said, bool chinese, List<MeaningLine> lines, List<(string Said, string Answer)> before)
    {
        // "what week is it": the program knows it by the words themselves, whatever was talked of
        if (WeekNowAsked(said)) return read with { Kind = MeaningReader.Ask, Lean = string.Empty, Say = [said] };
        // 「总结一下用例图」, read as 「怎么画思维导图？」 by the 2B (12-29): what is to be summed up stands in the materials unless it names a part of the program
        if (read.Kind == MeaningReader.App && SbSumsUp.IsMatch(said) && !NamesTheApp.IsMatch(said) && !SbAppPart.IsMatch(said)) return new Meaning(MeaningReader.Text, string.Empty, [said]);
        // 「行，我去勾上」, 「第二个不错」, "should I text him": nothing to look up, to write or to change
        if (read.Kind is MeaningReader.App or MeaningReader.Know or MeaningReader.Ask && (MeantDoesIt.IsMatch(said) || MeantPraises.IsMatch(said)) && !AsksByForm(said)) return AsTalk(read, 1);
        if (read.Kind is MeaningReader.Ask or MeaningReader.Know or MeaningReader.App && MeantTellThem.IsMatch(said) && !AsksByForm(said) && !said.EndsWith('?')) return new Meaning(MeaningReader.Text, read.Lean, [said]);
        if (read.Kind == MeaningReader.Outside && !AsksByForm(said) && !said.TrimEnd().EndsWith('?') && !said.TrimEnd().EndsWith('？') && !MeantWished.IsMatch(said) && !MeantAskWords.IsMatch(said) && MeantTellsOf.IsMatch(said)) return AsTalk(read, 2);
        if (read.Kind is MeaningReader.Outside or MeaningReader.App && _knownAt is var knew && _turnNo - knew is >= 1 and <= 2 && MeantAlsoThere.IsMatch(said) && !Regex.IsMatch(said, @"\b(?:this\s+(?:app|program)|you)\b|你|这个(?:软件|程序)", Loose)) read = read with { Kind = MeaningReader.Know };
        if (read.Kind == MeaningReader.Text && MeantAdvice.IsMatch(said)) return AsTalk(read, 3);
        // 「用讲义给我出两道选择题」, written as two questions about the group meeting: the words as they were typed (12-26)
        if (read is { Kind: MeaningReader.Text, Say: [{ } written, ..] } && lines.Select(l => l.Name).FirstOrDefault(n => n.Length > 1 && written.Contains(n, StringComparison.OrdinalIgnoreCase) && !SaidIn(said, n) && !before.Any(b => (b.Said + "\n" + b.Answer).Contains(n, StringComparison.OrdinalIgnoreCase))) is { } nobodySaid)
        {
            NoteMeant("not spoken of: " + nobodySaid);
            return read with { Lean = string.Empty, Say = [said] };
        }

        // "which one will take longer you think": what the model thinks of it, and no line of the calendar
        if (read.Kind == MeaningReader.Ask && MeantOpinion.IsMatch(said) && !SaysDay(said)) read = read with { Kind = MeaningReader.Know };
        // "so which one keeps students with no marks", behind "diff between inner join and left join": it goes on about what was just explained (12-28)
        if (NwReader && read.Kind == MeaningReader.Ask && _knownAt is var told9 && _turnNo - told9 is >= 0 and <= 1 && said.Length <= 90 && !SaysDay(said) && !HourSaid.IsMatch(said) && !MeantOwnThings.IsMatch(said) && !lines.Any(l => l.Name.Length > 1 && SaidIn(said, l.Name)))
        {
            NoteMeant("it goes on about what was just explained");
            return new Meaning(MeaningReader.Know, read.Lean, [said]);
        }

        // 「我要准备小测」: a thing to be done, whose day is asked; the two quizzes were taken for a quiz and the mid-term (4B, 12-26)
        if (read.Kind is MeaningReader.Know or MeaningReader.Ask && MeantStudyFor.IsMatch(said) && !AsksByForm(said)) { NoteMeant("not used: something to be done, and no question"); return null; }
        if (TalkGoesOn(read, said)) { NoteMeant("read as a question about the program, and it names nothing of it: the talk goes on"); read = new Meaning(MeaningReader.Chat, string.Empty, []); }
        if (read is { Kind: MeaningReader.Order, Say: [{ } plan9] } && AsksAdvice(said, plan9, lines)) { NoteMeant("advice is asked for, and no plan"); return new Meaning(MeaningReader.Know, string.Empty, [said]); }
        if (AdviceOfDays(read, said, lines)) { NoteMeant("advice is asked for, and not what is on"); return new Meaning(MeaningReader.Know, string.Empty, [said]); }
        if (read.Kind == MeaningReader.Chat)
        {
            // 「感觉自己啥都学不会」: heard as talk and sure of it, and 啥都 asks nothing (12-27)
            if (_kindSure >= 0.99 && SaIndefinite.IsMatch(said) && !said.EndsWith('?') && !said.EndsWith('？')) return read;
            // "add …", "move …", 「删掉…」 with a day, an hour or a name is no talk
            if (!RkRhetoric.IsMatch(said) && !MeantStillZh.IsMatch(said) && !(NwReader && (_kindSure >= 0.95 || MeantNoIdea.IsMatch(said) || FwWhichSure.IsMatch(said))) && (AsksInTheEnd(said) && !MeantThatsWhen.IsMatch(said) || said.EndsWith('?') || said.EndsWith('？') || MeantNothingOn.IsMatch(said) || SaysDay(said) && MeantWhatsOn.IsMatch(said) || MeantStretch.IsMatch(said) && MeantWhatsOn.IsMatch(said))) { NoteMeant("not used: a question read as talk"); return null; }
            if (ExerciseAsked(said)) { NoteMeant("not used: questions to practise with, and no talk"); return null; }
            if ((PutsDown(said) || ChangeAsked.IsMatch(said) || AsksToDelete(said)) && !AsksByForm(said) && (SaysWhen(said) || HourSaid.IsMatch(said)) && !MeantOthers.IsMatch(said) && !((ReadsBeside ?? TrainedReader) && MeantOpen(said))) { NoteMeant("not used: an order read as talk"); return null; }
            return read;
        }

        // "the later one can delete, i cancel already": a deletion is never done, so what was heard is answered with the entry and the place (12-28)
        if (read.Kind == MeaningReader.Order && OrdersNothing(said) && !(NwReader && _kindSure >= 0.9 && read.Say.All(x => VerbOf(x.TrimEnd('.', '。'), chinese) == "delete" && lines.Any(l => l.Name.Length > 1 && x.Contains(l.Name, StringComparison.OrdinalIgnoreCase)))) && !(_lastAtOnce is { } last5 && _turnNo - last5.Turn <= 2 && MeantBackAgain.IsMatch(said) && read.Say is [{ } back0] && VerbOf(back0.TrimEnd('.', '。'), chinese) == "undo")) { NoteMeant("not used: nothing is ordered"); return null; }
        if (read.Kind == MeaningReader.Order && _seOf is null && MeantHabit.IsMatch(MeantNeverMind.Replace(said, string.Empty)) && !PutsDown(said) && !ChangeAsked.IsMatch(said) && !(_lastAtOnce is { } moved2 && _turnNo - moved2.Turn <= 2 && (MeantStayAsItWas.IsMatch(said) || MeantBackAgain.IsMatch(said)))) { NoteMeant("not used: it says what always happens"); return null; }
        // read as an order, and it says everything itself: carried out as it was said
        if ((read.Kind == MeaningReader.Order || read.Kind == MeaningReader.Ask && !AsksByForm(said)) && !_rulesTried && !AboutAnother(read) && !(NwReader && (NwPutsDown(read.Say) || NwSaysMore(said, chinese, lines))) && SaysItself(said, chinese, lines, sure: false, read.Say)) { _itselfAt = _turnNo; NoteMeant("not used: it says everything itself"); return null; }
        if (read.Kind == MeaningReader.Order && MeantNoNote.IsMatch(said) && read.Say.All(x => VerbOf(x.TrimEnd('.', '。'), chinese) is "add" or "task" or "note" || NwReader && !MeantReschedules.IsMatch(said))) read = read with { Kind = MeaningReader.Chat, Say = [] };
        // 「行，我去勾上」, "ok i'll do that": what the student will do, and nothing for the program
        if (read.Kind == MeaningReader.Order && MeantWillDo.IsMatch(said)) read = read with { Kind = MeaningReader.Chat, Say = [] };
        read = ByItsForms(read, said);
        var mixed = read.Kind == MeaningReader.Order && read.Say.Count > 1 && read.Say.Any(AsksPlainly) && !read.Say.All(AsksPlainly);   // "did it already, whats next", 「昨天就交了 后面还有什么」
        if (read.Kind == MeaningReader.Order && !mixed && (said.EndsWith('?') || said.EndsWith('？') || said.EndsWith('吗') || said.EndsWith('么')) && AsksByForm(said) && !MeantNicely.IsMatch(said) && !ChangeAsked.IsMatch(said) && !LeanChanges.IsMatch(said) && !MeantMoves.IsMatch(said)
            && !SaysWhen(said) && !HourSaid.IsMatch(said) && BareHourIn(said) is null && ShiftSaid(said) is null && MinutesSaid(said) is null && !AsksToDelete(said) && !PutsDown(said)) { NoteMeant("not used: a question, and no order in it"); return null; }
        if (read.Kind == MeaningReader.Order && !(NwReader && read.Say.All(x => VerbOf(x.TrimEnd('.', '。'), chinese) == "add" && NtHasHour(x, FrameClock().Date))) && MeantCanIt.IsMatch(said) && !MeantFactNow.IsMatch(said) && !(read.Say is [{ } asked9] && VerbOf(asked9.TrimEnd('.', '。'), chinese) == "move" && !MeantGetThere.IsMatch(said) && (Regex.IsMatch(asked9, "推迟|提前", RegexOptions.CultureInvariant) || HourSaid.IsMatch(said) || SaysDay(said))) && !ChangeAsked.IsMatch(said) && !PutsDown(said) && ShiftSaid(said) is null && !(MinutesSaid(said) is not null && Regex.IsMatch(said, "[晚早](?!上|点|饭|会|安|餐|课)|推|提前|往后|往前", RegexOptions.CultureInvariant))) return new Meaning(MeaningReader.Ask, read.Lean, [said]);   // 「那十一点能赶去图书馆还书吧」
        // "actually thats a task i already have isnt it whens that due": the question comes behind the "isnt it" (12-27)
        if (read.Kind == MeaningReader.Ask && RkRhetoric.IsMatch(said) && !MeantTagThenAsked.IsMatch(said) && !(NwReader && _kindSure >= 0.95 && read.Say.Any(s => lines.Any(l => l.Name.Length > 1 && s.Contains(l.Name, StringComparison.OrdinalIgnoreCase))))) return AsTalk(read, 4);
        // 「图书馆的书我刚还掉了，周一还有别的事吗」: two things, and only one of them was read
        if (read.Kind == MeaningReader.Ask && MeantJustDone.IsMatch(said) && lines.Any(l => MeantTaskLine(l) && SaidIn(said, l.Name))) { NoteMeant("not used: something was done as well"); return null; }
        if (read.Kind is not (MeaningReader.Order or MeaningReader.Ask)) return read;
        // "and is that before or after the dentist", "is the dentist before lunch": written as "When is the dentist?" it lost what was asked
        if (read.Kind == MeaningReader.Ask && AsksByForm(said) && read.Say.Count < 2 && MeantBeforeAfter.IsMatch(MeantAhead.Replace(said, " ")) && !(_countedDays.Count > 0 && read.Say is [{ } upTo9] && QdDaysOf(upTo9) is not null) && !read.Say.Any(s => MeantBeforeAfter.IsMatch(s) || MeantOfTold.IsMatch(s))) { NoteMeant("not used: what it is compared with is gone"); return null; }
        // 「她八点要看电视剧」: what somebody else does is news, and no order; "she bailed on me", 「她又放我鸽子了」 of a card that waits: it may go, and the button is shown
        var fallsThrough = read is { Kind: MeaningReader.Order, Say: [{ } only0] } && VerbOf(only0.TrimEnd('.', '。'), chinese) is "drop" or "delete" && MeantFallsThrough.IsMatch(said) && lines.Any(l => l.Card && (only0.Contains(l.Name, StringComparison.OrdinalIgnoreCase) || MeantOfThing.Match(only0) is { Success: true } its0 && MeantNearest(its0.Groups["n"].Value.Trim(), [l.Name], chinese) is not null)) && before.Count > 0;
        if (read.Kind == MeaningReader.Order && !fallsThrough && !(NwReader && read.Say.All(x => VerbOf(x.Trim().TrimEnd('.', '。'), x.Any(SearchTerms.IsCjk)) == "delete")) && !(read.Say is [{ } drop9] && TcLetsGo(drop9, said, lines)) && !read.Say.Any(x => TcNote.IsMatch(x)) && _asItWas != _turnNo && !(NwReader && EvOwnWish(read, said)) && MeantOthers.IsMatch(said) && !lines.Any(l => l.Name.Length > 1 && SaidIn(said, l.Name)) && !MeantAboutTime.IsMatch(said) && !PutsDown(said) && !MovesJustPut(read, said, chinese, lines, before)
            && !Regex.Split(said, @"[，,。；;]|(?<=[a-z])[.!]\s+", RegexOptions.IgnoreCase).Skip(1).Any(c => c.Trim().Length > 1 && !MeantOthers.IsMatch(c) && (MeantTakesIt.IsMatch(c) || SaysWhen(c) || HourSaid.IsMatch(c) || BareHourIn(c) is not null || Regex.IsMatch(c, @"\bo['’ ]?clock\b", RegexOptions.IgnoreCase)))) return AsTalk(read, 5);   // "She has already replied, bless her. Two o'clock it is."
        var told = string.Join("\n", before.Select(b => b.Said + "\n" + b.Answer));
        var plain = new List<string>();
        (_sayCount, _saysAll, _partSays) = (read.Say.Count, read.Say, []);
        foreach (var one in read.Say)
        {
            (_onlyTold, _intoText, _asSaid, _noOrder, _isThere, _ownName) = (false, false, false, false, false, false);
            _otherSays = read.Say.Count > 1 ? read.Say.Where(x => !ReferenceEquals(x, one)).ToList() : [];
            if (CheckedSentence(one, read.Lean, read.Kind == MeaningReader.Order && !(mixed && AsksPlainly(one)), said, told, before, chinese, lines) is not { } kept)
            {
                // the student called the thing by other words (「第二科考试几点」, read 「Marketing exam是什么时候？」; 「考场在哪个中学」, read 「教资笔试在哪？」), and the question is one
                // that is answered from the calendar by its form: asked as it was read. In the typed words the thing has no name, and a model was left to answer them in 9 of the 11
                // such turns of the 36 sets (12-27). A question of its own about what it names (「小组会的时间片太大会怎样」) has no such form, and is still asked as it was typed
                if (_ownName && read is { Kind: MeaningReader.Ask, Say.Count: 1 } && AsksByForm(said) && !MeantLeans.IsMatch(MeantLead.Replace(said, string.Empty)) && DxAsksOf(one, lines.Select(l => l.Name)))
                {
                    NoteMeant("asked as it was read, about a thing that is there: " + one);
                    return read with { Lean = string.Empty, Say = [one] };
                }

                if (mixed && AsksPlainly(one)) { plain.Add(one); continue; }   // the question changes nothing, whatever it is about
                if (_isThere && read.Say.Count > 1) { NoteMeant("there already, left out: " + one); continue; }   // "form done photo not", with the photo in the calendar
                if (_asSaid && read.Say.Count > 1) { plain.Add(one); continue; }   // 「改两小时 还有2月21号10点我有抽血吧」
                // 「看牙医的医生换了。 // 把看牙医改到1月1号十点。」: what is only told orders nothing, and the order beside it stands (12-27: the whole reading went with it)
                if (_noOrder && read.Kind == MeaningReader.Order && read.Say.Count > 1 && !AsksPlainly(one) && read.Say.Any(x => !ReferenceEquals(x, one) && VerbOf(x.Trim().TrimEnd('.', '。'), x.Any(SearchTerms.IsCjk)) is not null)) { NoteMeant("only told, left out: " + one); continue; }
                return _asSaid ? null : read.Kind == MeaningReader.Ask && AsksByForm(said) && !MeantLeans.IsMatch(MeantLead.Replace(said, string.Empty)) ? new Meaning(MeaningReader.Ask, string.Empty, [said])
                : read.Kind == MeaningReader.Order && AsksByForm(said) && _noOrder ? new Meaning(MeaningReader.Know, read.Lean, [one]) : _intoText ? new Meaning(MeaningReader.Text, read.Lean, [said]) : _onlyTold && read.Say.Count == 1 ? OnlyTold(read) : null;
            }

            plain.Add(kept);
        }

        return plain.Count == 0 ? null : read with { Say = plain };
    }

    /// <summary>"wed and thurs, 5 to 6 both days", 「下个月的也先记上 二十号」, "sunday same time works for her": one more of the same, and no name of its own (12-27, talks by two other writers).</summary>
    private static bool OnlyAgain(string said, bool chinese)
    {
        var left = chinese
            ? Regex.Replace(said, @"(?:上|下|这|本|每)?个?(?:周|星期|礼拜|月)[一二三四五六日天末]?的?|[今明后大]+[天早晚]|早上|上午|中午|下午|傍晚|晚上|[\d一二两三四五六七八九十半]+\s*个?\s*(?:点钟?|号|日|月|刻钟?|分钟?|小时|钟头?|周|星期|礼拜|天)半?|\d{1,2}[:：]\d{2}|照旧|照样|一样|同样|老?时间|还是|先|帮我|给我|[记放加写补推挪改换移延]+|[上下去到至好吧啦了的呢啊哦嗯]|再|也|都|又|那|就|来|要|和|跟|往后|往前|提前|推迟|提早|平时|平常|原来|早|晚", string.Empty)
            : Regex.Replace(said, @"\b(?:mon|tue|tues|wed|weds|thu|thur|thurs|fri|sat|sun)(?:day|nesday|sday|rsday|urday)?s?\b|\b(?:both|all|each|every|days?|weeks?|weekend|also|too|again|same|times?|as|well|the|an?|other|another|one|ones|more|at|on|from|to|till|until|and|then|so|like|usual|normal|always|before|please|pls|put|add|in|it|its|that|this|next|tomorrow|today|tonight|tmr|am|pm|clock|half|past|ok|okay|yes|yep|works?|suits?|is|are|be|fine|good|better|free|for|her|him|them|me|us|she|he|they|we|says?|said|can|could|will|would|do|does|instead|hours?|minutes?|mins?)\b|[^A-Za-z]", string.Empty, Loose);
        return Regex.Replace(left, @"[\s\p{P}]+", string.Empty).Length < (chinese ? 2 : 3);
    }

    // "is at 12:30 now", "-> 9:00", 「才对」, 「写错了」: what stands there is put right
    // 「24号我去不了那节实验，后天可以」, "next monday is bad for the dentist, make it the 30th"
    private static readonly Regex CannotThen = new(@"(?:去不了|来不了|赶不上|参加不了|不能放|不能去|不行|没空|不方便|冲突|撞了).{0,14}[，,。；;\s].{0,10}(?:可以|行|吧|方便|有空|有时间|怎么样|如何)[。！!？?\s]*$|\b(?:can['’]?t|cannot|cant|doesn['’]?t|doesnt|won['’]?t|wont|bad|no\s+good|not\s+good|impossible|busy|clash(?:es)?)\b.{2,60}\b(?:works?|fine|better|instead|let['’]?s|lets|make\s+it|how\s+about|what\s+about|do|say|then)\b", Loose);

    private static readonly Regex PutsRight = new(@"->|=>|→|\bnow\b|\bwrong\b|\bmore\s+like\b|\bnot\b.{2,16}\b(?:but|it['’]?s)\b|\bgoes\s+(?:to|on)\b|\bnew\s+(?:deadline|date|time)\b|才对|[写记说搞弄看排]错|不对|不是.{1,10}是|现在是|就.{1,8}吧|换教室|以后", Loose);

    private static readonly Regex MeantWished0 = new(@"结束吧[。！!\s]*$|(?:周|星期|礼拜|号|日|天|点|半)(?:早上|上午|中午|下午|晚上)?吧[。！!\s]*$|\bplease\W*$|\bpls\W*$", Loose);

    private static bool AsksPlainly(string one) => one.TrimEnd().EndsWith('?') || one.TrimEnd().EndsWith('？') || AsksByForm(one);

    /// <summary>A word that asks to put something down. "book" in "book can stay", "the library book" is the thing and no such word (12-27: so in 8 of the 9 sentences of the sets that have it).</summary>
    private static bool PutsDown(string said) => RkPutsDown.IsMatch(MeantBookAsThing.Replace(said, " tome "));

    private static readonly Regex MeantBookAsThing = new(@"(?<=\b(?:the|a|my|this|that|library|borrowed|text|note|same)\s+)book\b|\bbooks\b|\bbook(?=\s+(?:can|is|was|has|stays?|due|back)\b)", Loose);

    /// <summary>
    /// A question and an order in one reading that the model put under "ask": each sentence is what its own form says. Under "ask" every sentence was only looked up, and the order beside the question
    /// was never carried out (12-27, talks the model had not seen: 「实验三报告做完了吗？ // 加跟石头看烟花，12月31号十一点。」). The kind is one word for the whole reading; the forms are said sentence by sentence.
    /// </summary>
    private Meaning ByItsForms(Meaning read, string said) =>
        read.Kind == MeaningReader.Ask && read.Say.Count > 1 && read.Say.Any(AsksPlainly) && !OrdersNothing(said)
        && read.Say.Any(x => !AsksPlainly(x) && VerbOf(x.Trim().TrimEnd('.', '。'), x.Any(SearchTerms.IsCjk)) is "add" or "task" or "move" or "done" or "note" or "place" or "rename") ? read with { Kind = MeaningReader.Order } : read;

    /// <summary>
    /// The day of a new thing was worked out from "the day before the exam" and stands in the sentence as a date: the words it was worked out from are no part of the new thing
    /// (12-27: 「加背公式，我1月7日考试前一天晚上7点到晚上8点」 was put down under the name 「考试前一天」).
    /// </summary>
    private static string WithoutDayBeforeWords(string s, bool chinese)
    {
        if (!chinese)
            return Regex.Replace(s, @"(?<d>\b\d{1,2}\s+[A-Za-z]{3,9}\b),?\s+(?:the\s+)?(?<w>day|night|evening)\s+before(?:\s+(?:the|my|our)\s+[^,.]{1,40}?)?(?=\s+(?:at|from)\b|[,.]|$)",
                m => m.Groups["d"].Value + (m.Groups["w"].Value.Equals("day", StringComparison.OrdinalIgnoreCase) ? string.Empty : " in the evening"), Loose);
        var cut = s.IndexOfAny(['，', ',']);
        return cut < 0 ? s : s[..(cut + 1)] + Regex.Replace(Regex.Replace(s[(cut + 1)..], @"(?<d>\d{1,2}月\d{1,2}[日号])\s*[^，,。\d]{0,12}?(?:前|头)一?天", "${d}"), @"^\s*我(?=\d{1,2}月)", string.Empty);
    }

    private static readonly Regex MeantBooks = new(@"\b(?:book|schedule|fit|squeeze|slot)\b|约|订|预约", Loose),
        MeantTaskWord = new(@"\b(?:task|to-?do|due|deadline|by|finish|hand\s+in|submit)\b|任务|待办|截止|之前|要交", Loose),
        MeantTimeFor = new(@"\b(?:keep|leave|block|set\s+aside|reserve|spend|give|put\s+aside|free\s+up|need|want)\b|留|腾|空出|安排|抽|花", Loose),
        MeantForIt = new(@"(?:再|先|也|就|我要?|帮我)*(?:给|为)(?:它|这个|那个|这件事?|那件事?|这|那)(?:再|先|多)?(?:留出?|空出?|腾出?|抽出?|安排|排|花)|\b(?:(?:can|could)\s+you\s+|please\s+|let['’]?s\s+)?(?:keep|leave|block(?:\s+(?:off|out))?|set\s+aside|reserve|put\s+aside|save|spend|give|put)\s+(?:(?:it|that|me)\s+)?(?<n>(?:about\s+|like\s+)?(?:an?|half\s+an|one|two|three|four|five|\d(?:\.5)?)\s+(?:hours?|hrs?|minutes?|mins?))(?:\s+(?:for|on|to)\s+(?:it|that|this|them))?", Loose),
        MeantWorkOn = new(@"\bwork\s+on\b|\b(?:do|finish|write|study|revise)\b|做|写|复习|准备|赶", Loose);

    // "write to Dr Tan: i need to ask about week 9", 「给谭老师写：我周二来不了」
    private static readonly Regex MeantToTeacherWith = new(@"^\W*(?:(?:please|pls|can\s+you|could\s+you|ok(?:ay)?|then)[,\s]+)*(?:write|send|draft|text|message|e-?mail|tell|ask)\s+(?:(?:an?|the)\s+(?:e-?mail|mail|message|note|letter|text)\s+)?(?:to\s+)?(?:my\s+)?(?:dr|prof(?:essor)?|mr|mrs|ms|miss|madam|sir|lecturer|tutor|teacher|supervisor)\b[^:]{0,30}:\s*\S|^\W*(?:请|麻烦|再|[，,\s])*(?:帮我)?(?:给|跟|向)[^，,：:]{0,8}(?:老师|教授|导师|讲师|博士)[^，,：:]{0,8}[：:]\s*\S", Loose);

    private static readonly Regex MeantStudyFor = new(@"^\W*(?:那么?|我|[，,\s])*(?:要|得|需要|该|必须|打算)(?:开始)?(?:准备|复习|学习|备考)[^，,。？?]{2,14}(?:了|啊)?\W*$|^\W*(?:(?:ok(?:ay)?|so|and|well)[,\s]+)*i\s+(?:need|have|want|got)\s+to\s+(?:study|revise|prepare|prep)\s+(?:for\s+)?[^,.?!]{3,40}\W*$", Loose);

    private static readonly Regex MeantTellThem = new(@"^\W*(?:(?:ok(?:ay)?|so|then|and|please|pls|can\s+you|could\s+you|help\s+me)[,\s]+)*(?:ask|tell|text|message|e-?mail|write\s+to)\s+(?!me\b|us\b|you\b|yourself\b|it\b)(?:(?:my|the|our)\s+)?[A-Za-z][A-Za-z.]*(?:\s+[A-Za-z]+)?\s+(?:about|if|whether|that|to|what|when|where|how|why|for)\b"
        + @"|^\W*(?:那么?|请|帮我|麻烦你?|[，,\s])*(?:问(?:一?下|问)?|告诉|通知)(?!我)[^，,。？?]{1,6}?(?:老师|教授|他们?|她们?|大家|组员|同学|导师|助教)[^？?]{2,40}$", Loose);

    // "and end 30 mins earlier", written as "Make the meeting 30 minutes shorter.": its end alone moves (12-27, a wrong change)
    private static readonly Regex MeantItsEnd = new(@"\b(?:shorter|longer|long|end|ends|finish)\b|缩短|延长|结束", Loose);

    private static readonly Regex MeantAnyNumber = new(@"\d|[一二两三四五六七八九十半]|\b(?:an?\s+(?:hour|half|quarter|bit|little|few|couple)|half|quarter|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|fifteen|twenty|thirty|forty|fifty|ninety|hour|minutes?|mins?)\b|小时|钟头|分钟|刻", Loose);

    private static readonly Regex MeantShift = new(@"(?:往后|往前|向后|向前|提前|提早|推迟|推后|延后|延迟|晚|早)(?:挪|推|移|延|改|调)?(?:了)?\s*[\d一二两三四五六七八九十半]+\s*(?:个)?\s*(?:半)?\s*(?:小时|分钟|钟头|刻钟|天|周|星期)|(?:往后|往前)?(?:挪|推|延)(?:后|前|迟)?\s*[\d一二两三四五六七八九十半]+\s*(?:个)?\s*(?:半)?\s*(?:小时|分钟|钟头|刻钟|天|周|星期)|\b(?:\d+|an?|one|two|three|four|five|half\s+an)\s+(?:hours?|minutes?|mins?|days?|weeks?)\s+(?:later|earlier|back|forward)\b", Loose);

    /// <summary>The last sentence that did not pass was only told, and asks for nothing.</summary>
    private bool _onlyTold, _intoText, _asSaid, _noOrder, _isThere;

    // the check put a question aside because the thing it names was called by other words, or not at all, in what was typed
    private bool _ownName;

    // "work on Lab report 3", 「写论文」: what is done with a thing that was named
    // "and before that i have to pick up a cake", "and the electricity", 「吃之前先去取蛋糕」, 「还有电费」
    private static readonly Regex MeantAddedTo = new(@"\b(?:before|after)\s+(?:that|it|this)\b|^\W*(?:and|also|plus|oh\s+and)\s+(?:also\s+)?(?:the|a|an|my|some|our)\s+[a-z][\w '-]{2,30}\W*$|之前先|前先|完了?再|^\W*(?:还有|再有|另外)[^，,。？?]{2,10}\W*$", Loose);
    private static readonly Regex MeantPlainWord = new("^(?:work(?:ing)?|stud(?:y|ying)|revis(?:e|ing|ion)|review|finish(?:ing)?|meet(?:ing)?|call|visit|appointment|session|time|trip|with|from|about|prepar(?:e|ing)|practi[cs]e)$|写|做|复习|准备|去|和|跟|与|见|开|会|的", Loose);

    private static readonly Regex MeantIntoCalendar = new(@"日历|日程|任务|待办|提醒我|记到|记上|记下|\b(?:calendar|task|to-?do|reminder|remind\s+me|schedule)\b", Loose),
        MeantSpanIn = new(@"(?:\bfrom\s+)?\b\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?\s*(?:to|-|–|until|till)\s*\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?\b", Loose),
        MeantDatedZh = new(@"(?<m>\d{1,2})\s*月\s*(?<d>\d{1,2})\s*[日号]\s*(?:（|\()?(?:周|星期|礼拜)(?<w>[一二三四五六日天])", RegexOptions.CultureInvariant),
        MeantDatedEn = new(@"\b(?<w>mon|tue|wed|thu|fri|sat|sun)[a-z]*\.?,?\s+(?<d>\d{1,2})(?:st|nd|rd|th)?\s+(?<m>jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\b", Loose);

    private bool StandsAlone(string said, bool chinese)
    {
        if (!SaysDay(said) || AsksByForm(said) || said.EndsWith('?') || said.EndsWith('？') || said.Length > 120) return false;
        var hours = IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(said, FrameClock().Date), FrameClock().Date));
        return (hours.Count == 1 || hours.Count == 0 && (BareHourIn(said) is not null || MeantLastDay.IsMatch(said))) && OwnTitle(said, !chinese).Length > (chinese ? 1 : 3);
    }

    /// <summary>That day in the words of a month: "22 may", "may 22nd", 5/22, 「5月22」.</summary>
    private static string NwMonthDay(DateTime d)
    {
        var m = d.ToString("MMM", CultureInfo.InvariantCulture);
        return $@"\b{d.Day}(?:st|nd|rd|th)?\s+(?:of\s+)?{m}[a-z]*\b|\b{m}[a-z]*\.?\s+(?:the\s+)?{d.Day}(?:st|nd|rd|th)?\b|(?<![\d./])(?:{d.Day}/{d.Month}|{d.Month}/{d.Day})(?![\d/])|(?<!\d){d.Month}\s*月\s*{d.Day}(?!\d)";
    }

    private static readonly Regex MeantWeekOn = new(@"\bnext\s+week\b|\ba\s+week\s+(?:later|after|on)\b|\bthe\s+week\s+after\b|\bfollowing\s+week\b|下(?:一?个)?(?:周|星期|礼拜)(?![一二三四五六日天])", Loose);

    private static bool SameDaySaid(string said) => Regex.IsMatch(said, @"\bsame\s+day\b|同一天|一样的?(?:日子|天)", Loose);

    /// <summary>The day that stands right in front of the one hour that was said, and that hour.</summary>
    private static bool ComesItself(string ahead, string who, bool chinese) => chinese
        ? ahead.TrimEnd().TakeLast(8).Any(c => SearchTerms.IsCjk(c) && who.Contains(c) && "的了我你他她".IndexOf(c) < 0)
        : Regex.Matches(who, "[A-Za-z]{2,}").Select(m => m.Value).LastOrDefault() is { } last && Regex.IsMatch(ahead, @"\b" + Regex.Escape(last) + @"\s*$", Loose);

    private (DateTime Day, string Hour)? DayAtTheHour(string typed, DateTime today)
    {
        var plain = RelativeDates.SpelledOut(typed, today);
        if (IntentFrame.AllTimes(IntentFrame.WithMonth(plain, today)) is not [var hour] || plain.IndexOf(hour.Text.Trim(), StringComparison.OrdinalIgnoreCase) is not (> 0 and var at)) return null;
        var front = Regex.Match(plain[..at], @"(?<d>(?:这|下下?)?个?(?:周|星期|礼拜)[一二三四五六日天]|今天|明天|大?后天|今晚|明晚|(?:(?:\d{1,2}|[一二三四五六七八九十]{1,2})\s*月\s*)?\d{1,2}[号日])\s*(?:早上|上午|中午|下午|傍晚|晚上)?\s*$|\b(?<d>(?:(?:next|this)\s+)?(?:mon|tue|wed|thu|fri|sat|sun)[a-z]*|today|(?:the\s+)?day\s+after\s+tomorrow|tomorrow|tonight|(?:(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\.?\s+)?the\s+\d{1,2}(?:st|nd|rd|th))\s*(?:morning|afternoon|evening|night)?\s*(?:at|from|,)?\s*$", Loose);
        // 「3月12号下午四点半小组展示」: the month belongs to the day (it was put on the 12th of January: "12号" alone was read, 12-29)
        return front.Success && OneDay(front.Groups["d"].Value) is { } day ? (day.Date, hour.Start) : null;
    }

    private static readonly Regex MeantGiveMe = new(@"(?:给我|帮我|替我)[^，,。]{0,16}?(?:排|安排|留|加|记|放|改到|挪到|推到)|(?<![到成为\d点:：一二两三四五六七八九十])(?:\d{1,2}|[一二两三四五六七八九十]{1,3})点(?:半|钟|\d+分?)?(?:就|才)?(?:开始|结束)", Loose),
        MeantAtItsEnd = new(@"\bends?\s+at\b|结束时间|(?:到|至).{1,8}结束", Loose);

    private static readonly Regex MeantUsualHour = new(@"\b(?:usual|normal|regular)\s+(?:time|hour)\b|\bas\s+(?:usual|always|normal)\b|(?:平时|平常|往常|照常)的?(?:时间|点)|照常开始", Loose);

    private static readonly Regex MeantExamWord = new(@"考|\b(?:exams?|tests?|finals?|quiz|midterms?)\b", Loose);

    private static readonly Regex MeantThatDay = new(@"那天|当天|那晚|当晚|同一天|\b(?:that|same)\s+(?:day|evening|night|morning|afternoon)\b|\bthe\s+day\s+of\b|\bon\s+the\s+day(?:\s+itself)?\b(?!\s+(?:before|after|of))|\bafter\s+(?:the|my)\b|完|\b(?:put|add|book|fit|squeeze|pencil)\b[^.?!]{2,40}?\bthere\b", Loose);

    private static readonly Regex MeantUntil = new(@"\b(?:to|till?|until|end\w*|finish\w*|over|done|out|off|leav\w+|by|wrap\w*|clos\w+)\b|到|结束|为止|下班|下课|放学|散|收(?:工|车|摊|档|市|队|场|尾|店|班)|闭(?:馆|店|幕)|歇|完|走|撤|搞定|弄好|忙好|打烊|关门|[-–—~～]", Loose);

    // 「我排到八点四十了」, 「改到三点」: the word before the hour is no "until" (12-27, a wrong change written at once)
    private static readonly Regex MeantToHour = new(@"(?:排|轮|改|挪|推|换|移|调|延|拖|约|定|放|安排|提前|提早|推迟)(?:到|至)|[提]到", RegexOptions.CultureInvariant);

    private static bool SaysUntil(string said) => MeantUntil.IsMatch(MeantToHour.Replace(said, " "));

    /// <summary>「周日 study room 延到六点」: drawn out until six, or put off until six. Where a trained reader heard the end in it, it stays the end (12-27).</summary>
    private static readonly Regex MeantDrawnOut = new(@"(?:延|拖|延长|加长|续|留)到|\bextend(?:ed|s)?\b", Loose);

    private static readonly Regex
        MeantNoonWord = new(@"\b(?:lunch(?:time)?|noon|midday)\b|午饭|午餐|中午|中饭", Loose),
        MeantSupper = new(@"\b(?:dinner|supper)\b|晚饭|晚餐", Loose),
        MeantBreakfast = new(@"\bbreakfast\b|早饭|早餐", Loose),
        MeantMidnight = new(@"\bmidnight\b|半夜|午夜|零点", Loose),
        MeantOpenTasks = new(@"^还有什么没做|^what\s+is\s+still\s+to\s+do", Loose),
        MeantLateBy = new(@"迟交|晚交|\bdays?\s+late\b", Loose);

    private static readonly Regex MeantLastDay = new(@"\bdue\b|\bdeadline\b|\bby\s+\S|\bremind\s+me\b|\bdon['’]?t\s+(?:let\s+me\s+)?forget\b|\btask\b|\bhand\s+in\b|截止|要交|提醒我|别(?:让我)?忘|记得|任务|之前", Loose);

    /// <summary>「12月27日 周四」 for a Sunday (4B, 12-26): the date was right, the day of the week is counted by the program.</summary>
    private static string RightWeekdays(string s, DateTime today, bool chinese)
    {
        DateTime? On(int month, int day)
        {
            foreach (var year in new[] { today.Year, today.Year + 1 })
                if (month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month) && new DateTime(year, month, day) is var at && (at - today).TotalDays is > -60 and < 310) return at;
            return null;
        }

        if (chinese) return MeantDatedZh.Replace(s, m => On(int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture), int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture)) is { } at
            ? m.Value.Remove(m.Groups["w"].Index - m.Index, 1).Insert(m.Groups["w"].Index - m.Index, "日一二三四五六"[(int)at.DayOfWeek].ToString()) : m.Value);
        return MeantDatedEn.Replace(s, m => Array.FindIndex(CultureInfo.InvariantCulture.DateTimeFormat.AbbreviatedMonthNames, x => x.StartsWith(m.Groups["m"].Value[..3], StringComparison.OrdinalIgnoreCase) && x.Length > 0) is >= 0 and var month
            && On(month + 1, int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture)) is { } at ? $"{at.ToString("ddd", CultureInfo.InvariantCulture)} {m.Groups["d"].Value} {m.Groups["m"].Value}" : m.Value);
    }

    /// <summary>Whether a bare hour is after noon, as the talk tells it: the part of the day that was named, or the thing on that day it comes right behind. Null when nothing tells.</summary>
    /// <summary>What stands beside the hour as a thing of its own; empty when there is none.</summary>
    private string MeantOther(string said, bool chinese)
    {
        var bare = MeantLead.Replace(ContentWords(said), string.Empty);
        if (chinese) return Regex.Match(bare, @"^(?:[\s\p{P}]|然后|接着|之后|后来|另外|顺便)*(?:去|来|要|还要|还有|再)?(?<x>[\u4e00-\u9fff]{2,10})[\s\p{P}]*$") is { Success: true } zh && OwnWords(said, true).Length >= 2 ? zh.Groups["x"].Value : string.Empty;
        return Regex.Match(bare, @"^\W*(?:add\s+|also\s+|then\s+)?(?<x>[a-z][a-z' ]{3,30}?)\s*(?:\b(?:at|from|on|by)\b)?\W*$", Loose) is { Success: true } en && OwnWords(said, false).Length >= 4 && !Regex.IsMatch(en.Groups["x"].Value, @"\b(?:because|cause|cos|my|if|when|after|before|only|maybe|start|end)\b", Loose) ? en.Groups["x"].Value.Trim() : string.Empty;
    }

    private static bool Touches(string words, string text, bool chinese) => chinese
        ? Enumerable.Range(0, Math.Max(0, words.Length - 1)).Any(i => text.Contains(words.Substring(i, 2), StringComparison.Ordinal))
        : Regex.Matches(words, "[A-Za-z]{4,}").Any(m => text.Contains(m.Value.Length > 5 ? m.Value[..5] : m.Value, StringComparison.OrdinalIgnoreCase));

    /// <summary>「五点半」, "7", "7.30": the hour and the minute that were said, with no half of the day.</summary>
    private Meaning OnlyTold(Meaning read) => AsTalk(read, 0);

    /// <summary>A reading that is taken for talk, and by which of the rules.</summary>
    private Meaning AsTalk(Meaning read, int rule)
    {
        NoteMeant($"taken for talk ({rule})");
        return read with { Kind = MeaningReader.Chat, Say = [] };
    }

    private static (int Hour, int Minute)? SaidClock(string said)
    {
        said = Regex.Replace(said.Trim(), @"^(?:at|to|by|from)\s+", string.Empty, Loose);
        if (Regex.Match(said, @"^(\d{1,2})(?:[:.](\d{2}))?(?:\s*o['’]?clock)?$", Loose) is { Success: true } digits)
            return int.Parse(digits.Groups[1].Value, CultureInfo.InvariantCulture) is >= 1 and <= 12 and var h ? (h, digits.Groups[2].Success ? int.Parse(digits.Groups[2].Value, CultureInfo.InvariantCulture) : 0) : null;
        if (Regex.Match(said, @"^(\d{1,2}|[一二两三四五六七八九十]{1,3})\s*[点时](?:钟)?\s*(半|一刻|三刻)?$") is not { Success: true } words) return null;
        var hour = int.TryParse(words.Groups[1].Value, out var n) ? n : SpokenTimes.NumberIn(words.Groups[1].Value) ?? 0;
        return hour is >= 1 and <= 12 ? (hour, words.Groups[2].Value switch { "半" => 30, "一刻" => 15, "三刻" => 45, _ => 0 }) : null;
    }

    private static readonly Regex MeantOfThing = new(@"^(?:move|make|mark|start|rename|drop\s+the\s+card|set\s+the\s+place\s+of|add\s+a\s+note\s+to|delete)\s+(?:the\s+card\s+)?(?<n>[^.?!:]{3,60}?)(?=\s+(?:to|as|end|every|\d|an?\s+hour|half\s+an)\b|\s*[.:]|$)|^(?:把|不要|删掉|撤掉)(?<n>[^，,。？?]{2,24}?)(?=改|推|提前|往|的|这张|移|挪|延|缩|$)|^(?<n>[^，,。？?]{2,24}?)(?=的(?:地点|备注|名字|标题)|做完了)", Loose);

    /// <summary>The one thing whose name shares most of its words with what the model wrote.</summary>
    private static string? MeantNearest(string called, List<string> names, bool chinese)
    {
        List<string> Words(string text) => chinese ? [.. text.Where(ch => SearchTerms.IsCjk(ch) && "的了和跟与去来在到把给我你他她它个一".IndexOf(ch) < 0).Select(ch => ch.ToString()).Distinct()]
            : [.. Regex.Matches(text.ToLowerInvariant(), "[a-z0-9]{3,}").Select(m => m.Value).Where(w => w is not ("the" or "and" or "with" or "for" or "from" or "card")).Distinct()];
        var own = Words(called);
        if (own.Count < 2) return null;
        var near = names.Select(n => (n, By: Words(n) is var its ? own.Count(its.Contains) : 0, Of: Words(n).Count)).Where(x => x.By >= 2 && x.By * 10 >= own.Count * 7 && x.By * 2 >= x.Of).OrderByDescending(x => x.By).ToList();
        return near.Count == 1 || near.Count > 1 && near[0].By > near[1].By ? near[0].n : null;
    }

    /// <summary>「明晚夜市，跟冬冬，七点」: the name the model made holds somebody or something that was said and that the rules leave out.</summary>
    private static bool MeantFuller(string? named, string own, string said, bool chinese) => named is { Length: > 1 } && (chinese
        ? Regex.Match(named, "[和跟与带陪](?<w>[\\u4e00-\\u9fff]{2})") is { Success: true } who && said.Contains(who.Groups["w"].Value, StringComparison.Ordinal) && (!own.Contains(who.Groups["w"].Value, StringComparison.Ordinal) || Regex.IsMatch(said, "[，,\\s][和跟与带陪]" + Regex.Escape(who.Groups["w"].Value) + "\\s*(?:[，,]|$)"))
        : Regex.Match(named, @"\bwith\s+(?<w>[A-Za-z]{3,})") is { Success: true } with && Regex.IsMatch(said, $@"\b{Regex.Escape(with.Groups["w"].Value)}\b", Loose) && (!own.Contains(with.Groups["w"].Value, StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(said, $@",\s*(?:and\s+)?with\s+{Regex.Escape(with.Groups["w"].Value)}\b", Loose)));

    /// <summary>"I've got report 3 in the morning": the number of "Lab report 3" is no hour, and is left out.</summary>
    private string NoNumbers(string words, IEnumerable<string> names, string? kept = null) => !NwReader ? words : MeantNumbered.Replace(words, m => names.Any(n => Regex.IsMatch(n, $@"(?:^|\s){Regex.Escape(m.Groups["w"].Value)}\s+{m.Groups["n"].Value}(?:\s|$)", Loose)) ? kept is null ? m.Groups["w"].Value : m.Value + kept : m.Value);

    private bool? HalfOfDay(string start, DateTime? day, string said, List<(string Said, string Answer)> before, List<MeaningLine> lines, List<MeaningLine> itself)
    {
        if (!int.TryParse(start.Split(':')[0], out var h) || h is 0 or > 12) return null;
        var minute = start.Split(':') is [_, var mm, ..] && int.TryParse(mm, out var read) ? read : 0;
        // "ok add review notes at 7 tonight"
        if (h == 12 && MeantLater.IsMatch(said) != MeantMorning.IsMatch(said)) return null;
        if (HalfSaidAt(said, h, minute) is { } saidSo) return saidSo;
        // the thing it is to come after, on that day
        var after = lines.Where(l => l.Name.Length > 1 && l.Start is not null && (day is null || l.Day == day) && !itself.Contains(l) && SaidIn(said, l.Name)).Select(l => l.End ?? l.Start!.Value).OrderBy(t => t).LastOrDefault();
        if (after != default && Regex.IsMatch(said, @"完|后|再|然后|\b(?:after|then|right\s+after|afterwards)\b", RegexOptions.IgnoreCase))
        {
            if (h < 12 && new TimeOnly(h, minute) >= after) return false;
            if (new TimeOnly(h % 12 + 12, minute) >= after) return true;
        }

        if (before.Count == 0) return null;
        if (itself.Count == 0 && day is { } on && !SaysDay(said) && lines.Where(l => l.Name.Length > 1 && l.Day == on && l.Start is not null && before[^1].Answer.Contains(FrameMessages.Shown(l.Name), StringComparison.OrdinalIgnoreCase)).Select(l => l.Start!.Value).OrderBy(x => x).FirstOrDefault() is var first && first != default
            && (first.Hour < 11 && h < 12 && new TimeOnly(h, minute) > first || MeantFollows.IsMatch(said)))
        {
            if (h < 12 && new TimeOnly(h, minute) > first) return false;
            if (new TimeOnly(h % 12 + 12, minute) > first) return true;
        }
        if (Regex.Match(before[^1].Answer, @"\bafter\s+(?<t>\d{2}:\d{2})\b|(?<t>\d{2}:\d{2})\s*以后") is { Success: true } from && TimeOnly.TryParse(from.Groups["t"].Value, CultureInfo.InvariantCulture, out var since))
        {
            if (h < 12 && new TimeOnly(h, minute) >= since) return false;
            if (new TimeOnly(h % 12 + 12, minute) >= since) return true;
        }

        var talk = before[^1].Said;
        // "moving boxes sat 9am, and sat night 7 potluck", then "storage place opens at 10": the night is the potluck's (12-27)
        if (itself.FirstOrDefault(l => l.Start is not null) is { } own && SegmentsOf(talk) is { Count: > 1 } pieces)
        {
            talk = pieces.FirstOrDefault(p => SaidIn(p, own.Name)) ?? string.Empty;
            // 「房东讲他周六在外地，礼拜天早上才得回来」, then 「那九点半签咯」: the morning is said of the new day, with no hour and of no other thing (it was written at half past nine in the evening, 12-27)
            if (!MeantLater.IsMatch(talk) && !MeantMorning.IsMatch(talk) && pieces.Where(p => MeantLater.IsMatch(p) || MeantMorning.IsMatch(p)).ToList() is [var halfPiece] && !HourSaid.IsMatch(halfPiece) && BareHourIn(halfPiece) is null && IntentFrame.AllTimes(halfPiece).Count == 0
                && !lines.Any(l => l.Name.Length > 1 && !l.Name.Equals(own.Name, StringComparison.OrdinalIgnoreCase) && SaidIn(halfPiece, l.Name))) talk = halfPiece;
            if (!MeantLater.IsMatch(talk) && !MeantMorning.IsMatch(talk))
            {
                var (early, late, was) = (new TimeOnly(h % 12, minute).ToTimeSpan(), new TimeOnly(h % 12 + 12, minute).ToTimeSpan(), own.Start!.Value.ToTimeSpan());
                return h % 12 < 6 && own.Start.Value.Hour >= 6 || !(h % 12 >= 10 && own.Start.Value.Hour < 19) && (early - was).Duration() > (late - was).Duration();
            }
        }

        if (MeantLater.IsMatch(talk)) return h is not (12 or 11 or 10) || Regex.IsMatch(talk, @"晚|night|evening", RegexOptions.IgnoreCase) ? true : null;
        return MeantMorning.IsMatch(talk) ? h is 12 or (>= 1 and <= 4) ? null : false : null;   // "so 3", of a "Morning run" at half past nine, is not three at night (12-28)
    }

    private static readonly Regex
        MeantLater = new(@"下午|午后|傍晚|晚上|晚间|[今明昨当]晚|夜|(?<=[一二三四五六日天号])晚(?![点些了一到于])|\b(?:afternoon|evening|tonight|tonite|night)\b", Loose),
        MeantMorning = new(@"早上|早晨|上午|一早|清早|\bmornings?\b", Loose),
        MeantNumbered = new(@"\b(?<w>[A-Za-z]{3,})\s+(?<n>\d{1,2})(?=\s+(?:in\s+the\s+(?:morning|afternoon|evening)|at\s+night|tonight|this\s+(?:morning|afternoon|evening))\b)", Loose),
        MeantHalfCut = new(@"\.\s+(?=\S)|[，,。；;！!？?\n]+", RegexOptions.CultureInvariant),
        MeantHalfZh = new(@"(?<half>凌晨|半夜|清早|一早|早上|早晨|上午|下午|傍晚|晚上|今晚)\s*(?<h>[一二两三四五六七八九十]{1,3}|\d{1,2})(?=\s*(?:点|[:：]\d{2}|时))(?<m>\s*点半|[:：]30)?", RegexOptions.CultureInvariant),
        MeantHalfEn = new(@"\b(?<h>\d{1,2})(?:[:.](?<m>\d{2}))?\s*(?<half>a\.?m\b\.?|p\.?m\b\.?|in\s+the\s+(?:early\s+)?(?:morning|afternoon|evening)|at\s+night|tonight)", Loose),
        MeantNightSaid = new(@"凌晨|半夜|深夜|夜里|通宵|熬夜|零点|\b(?:midnight|overnight|red-?eye|small\s+hours)\b|\b0?[0-5]:\d{2}\b|\b(?:[1-5]|12)(?:[:.]\d{2})?\s*a\.?m\b", Loose);

    /// <summary>
    /// The half of the day that the student's own words give to an hour: the word that stands at the hour, in its own clause or in the one before it (「看牙挪下午，三点半」, 「跨年夜十一点」,
    /// "7 tonight"); failing that the one kind of word the sentence holds. A morning that is said of something else makes no hour between one and five: "i'm working mon morning until 1 so
    /// dentist gotta be after that. 1.45?" was put at 01:45 (12-27, talks the model had not seen). True for after noon, null when the words give none.
    /// </summary>
    private static bool? HalfSaidAt(string said, int h, int minute)
    {
        if (h is < 1 or > 11) return null;
        var (later, morning) = (MeantLater.IsMatch(said), MeantMorning.IsMatch(said));
        bool? byAll = later && !morning ? true : morning && !later && h >= 6 ? false : null;
        var zh = h switch { 2 => "二|两", <= 10 => "一二三四五六七八九十".Substring(h - 1, 1), _ => "十" + "一二".Substring(h - 11, 1) };
        var hours = Regex.Matches(said, $@"(?<![\d:：.十])(?<!\b(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\s+)(?:0?{h}(?![\d号日月天个周次块元人年节])(?!\s*(?:分钟|小时|个|days?|weeks?|hours?|hrs?|minutes?|mins?|people|pax|st\b|nd\b|rd\b|th\b|jan|feb|mar|apr|may\b|jun|jul|aug|sep|oct|nov|dec))|(?:{zh})(?=\s*[点時时]))(?<m>[:：.]\d{{2}}|\s*点\s*(?:半|[一三]刻|[一二三四五六七八九十]{{1,3}}分?))?", Loose).ToList();
        if (minute > 0 && hours.Where(x => MinuteOf(x.Groups["m"].Value) == minute).ToList() is { Count: > 0 } exact) hours = exact;
        if (hours.Count == 0) return byAll;
        var spot = hours[^1];
        if (Regex.Match(said[(spot.Index + spot.Length)..], @"^\s*(?<ap>[ap])\.?m\b", Loose) is { Success: true } ap) return ap.Groups["ap"].Value is "p" or "P";
        var cuts = MeantHalfCut.Matches(said).Select(c => (From: c.Index, To: c.Index + c.Length)).ToList();
        var from = cuts.Where(c => c.To <= spot.Index).Select(c => c.To).DefaultIfEmpty(0).Max();
        var until = cuts.Where(c => c.From >= spot.Index + spot.Length).Select(c => c.From).DefaultIfEmpty(said.Length).Min();
        var (same, at) = (said[from..until], spot.Index - from);
        var near = MeantLater.Matches(same).Select(x => (x.Index, x.Length, Later: true)).Concat(MeantMorning.Matches(same).Select(x => (x.Index, x.Length, Later: false)))
            .Where(x => x.Index + x.Length <= at || x.Index >= at + spot.Length).Select(x => (x.Later, Gap: x.Index < at ? same[(x.Index + x.Length)..at] : same[(at + spot.Length)..x.Index])).OrderBy(x => x.Gap.Length).ToList();
        // a morning makes an hour between one and five only where it stands at the hour itself: 「早上五点」, "5 in the morning"
        // and 「搬家上午能搞完的吧那就两点」 says nothing of the two o'clock
        if (near.Count > 0) return near[0].Later ? true : h >= 6 || near[0].Gap.Length <= (near[0].Gap.Any(SearchTerms.IsCjk) ? 3 : 12) && !Regex.IsMatch(near[0].Gap, @"\d|[一二两三四五六七八九十]\s*点") ? false : null;
        var clauseBefore = from == 0 ? string.Empty : said[cuts.Where(c => c.To < from).Select(c => c.To).DefaultIfEmpty(0).Max()..from];
        var (lastLater, lastMorning) = (MeantLater.Matches(clauseBefore).Select(x => x.Index).DefaultIfEmpty(-1).Max(), MeantMorning.Matches(clauseBefore).Select(x => x.Index).DefaultIfEmpty(-1).Max());
        if (lastLater >= 0 || lastMorning >= 0) return lastLater > lastMorning ? true : h >= 6 ? false : null;
        return byAll;

        static int MinuteOf(string words) => Regex.Match(words, @"\d{2}") is { Success: true } two ? int.Parse(two.Value, CultureInfo.InvariantCulture) : words.Contains('半') ? 30 : words.Contains("一刻") ? 15 : words.Contains("三刻") ? 45
            : Regex.Match(words, "[一二三四五六七八九十]{1,3}(?=分?$)") is { Success: true } spoken ? SpokenTimes.NumberIn(spoken.Value) ?? 0 : 0;
    }

    /// <summary>
    /// The half of the day that the model wrote at an hour, against the one the student said: 「看牙挪下午，三点半」 came back as 「早上三点半」 and was written at 03:30 (12-27). What was said
    /// stands; and an hour of the night that nobody said, between midnight and six, is left open: it is asked, or taken from the hour the thing has.
    /// </summary>
    private string HalfAsSaid(string s, string said, string told, bool chinese, List<MeaningLine> lines)
    {
        if (!chinese) said = NoNumbers(said, lines.Select(l => l.Name));
        if ((chinese ? MeantHalfZh : MeantHalfEn).Match(s) is not { Success: true } m) return s;
        if (lines.Any(l => l.Name.Length > 1 && s.IndexOf(l.Name, StringComparison.OrdinalIgnoreCase) is >= 0 and var nameAt && m.Index >= nameAt && m.Index < nameAt + l.Name.Length)) return s;
        var h = int.TryParse(m.Groups["h"].Value, out var digits) ? digits : SpokenTimes.NumberIn(m.Groups["h"].Value) ?? 0;
        if (h is < 1 or > 12) return s;
        var (half, minute) = (m.Groups["half"], m.Groups["m"].Success ? chinese ? 30 : int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture) : 0);
        var later = Regex.IsMatch(half.Value, @"下午|傍晚|晚|^p|afternoon|evening|night", Loose);
        var saidSo = HalfSaidAt(said, h, minute);
        string kept;
        if (saidSo is { } other && other != later) kept = s.Remove(half.Index, half.Length).Insert(half.Index, chinese ? other ? "下午" : "上午" : other ? "pm" : "am");
        else if (saidSo is null && !later && h is 12 or <= 5 && !MeantNightSaid.IsMatch(said + "\n" + told)) kept = Regex.Replace(s.Remove(half.Index, half.Length), @"\s+(?=[.,]|$)|(?<=\s)\s+", string.Empty);
        // 「周三下了课跟组员碰一下 十点」, written as 「周三晚上十点」: nobody said the evening, and nothing in it is of the night
        else if (saidSo is null && later && h is 10 or 11 && VerbOf(s.Trim().TrimEnd('.', '。'), chinese) is "add" && !Regex.IsMatch(_ofWhole ?? said, @"\b(?:1[7-9]|2[0-3])[:：][0-5]\d\b") && !Regex.IsMatch((_ofWhole ?? said) + "\n" + told, @"晚|夜|\b(?:night|evening|tonight|late|pm)\b", Loose)
            && HalfByThing.Usual(NewName(s, chinese) ?? string.Empty, chinese ? m.Groups["h"].Value + "点" : "at " + m.Groups["h"].Value) is "上午" && HalfByThing.Of(NewName(s, chinese), chinese ? m.Groups["h"].Value + "点" : "at " + m.Groups["h"].Value) is null or "上午" or "早上")
            kept = Regex.Replace(s.Remove(half.Index, half.Length), @"\s+(?=[.,]|$)|(?<=\s)\s+", string.Empty);
        else return s;
        // 「早上九点，两个小时」, counted from nine in the evening: the end goes with it
        if (NwReader && saidSo is { } of9 && of9 != later) kept = GwWithEnd(kept, of9, h, chinese);
        NoteMeant("the half of the day as it was said: " + kept);
        return kept;
    }

    // "start fasting" for "fast from 10pm"
    private static readonly Regex MeantEnding = new("(?:ing|ed|es|s)$", Loose);

    // "same time as yoga", "right after lunch", "dunno yet", 「开会后一天」, 「吃完午饭就去」: the day or the hour of what is asked about, and no other thing
    private static readonly Regex MeantOtherWay = new(@"\b(?:same|after|before|when|whenever|dunno|don['’]?t\s+know|not\s+sure|no\s+idea|whatever|any\s*time|early|late|free|soon|possible|yet|later)\b|一样|同一|同时|一个点|后一天|前一天|之后|之前|以后|以前|[吃开上下看考写忙]完|不知道|不确定|没定|还没想|随便|都行|越早|越晚|有空", Loose);

    /// <summary>The line of a task, or of the card that adds one.</summary>
    // every thing the sentence names is in the calendar or among the tasks, none of them a card that waits, and none of them over
    private bool DeletesWhatIsToCome(string sentence, IReadOnlyList<MeaningLine> lines)
    {
        var now = FrameClock();
        var named = new List<string>();
        foreach (var n in lines.Select(l => l.Name).Where(n => n.Length > 1).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(n => n.Length))
            if (sentence.Contains(n, StringComparison.OrdinalIgnoreCase) && !named.Any(k => k.Contains(n, StringComparison.OrdinalIgnoreCase))) named.Add(n);
        return named.Count > 0 && named.All(n => lines.Where(l => l.Name.Equals(n, StringComparison.OrdinalIgnoreCase)).ToList() is var its && !its.Any(l => l.Card) && its.Any(ToCome));

        // a shift into the night ends on the next day
        bool ToCome(MeaningLine l) => MeantTaskLine(l) || l.Day is { } d && (d.Date > now.Date || d.Date == now.Date && ((l.End ?? l.Start) is not { } till || till.ToTimeSpan() > now.TimeOfDay || l.End < l.Start));
    }

    private static bool MeantTaskLine(MeaningLine l) => l.Text.StartsWith("任务：", StringComparison.Ordinal) || l.Text.StartsWith("Task: ", StringComparison.Ordinal) || l.Due;

    private static readonly Regex
        // "where is the first?", "first one's whereabouts": the one that was told first, and not which comes first
        MeantFirstOne = new(@"\bfirst\s+one\b|\bthe\s+first\b(?!\s+(?:thing|entry|on|in|of)\b)", Loose),
        // two things told of just before, one beside the other
        MeantOfTold = new(@"^How\s+(?:long|much\s+time)\s+is\s+(?:it\s+)?between\b|^Does\s+.+\s+clash\b|^Which\s+is\s+first\b|^Would\s+.+\s+clash\b|和.+之间(?:隔|有|差)|跟别的.{0,6}(?:撞|冲突)|(?:有冲突|撞)吗", Loose),
        // "stick with the old time", 「还是照旧」, 「弄回去」, right behind a change
        MeantBackAgain = new(@"\b(?:old|original|previous|first)\s+(?:time|day|date|place|one|slot|plan|hour)\b|\b(?:where|as|the\s+way|like|how)\s+it\s+was\b|\bstick\s+(?:with|to)\b|\bback\b|\bleav(?:e|ing)\s+it\b|照旧|照常|原样|原来|原先|原状|不变|没变|老时间|旧时间|别再?[动改变]|不[动改]了?|之前一样|还是之前|弄回|改回|放回|挪回|不算(?:数)?|维持", Loose),
        // when it is, nobody knows yet: something to be noted all the same
        MeantTimeOpen = new(@"(?:时间|几点|哪天|日子)(?:都|也)?(?:还|暂时)?(?:没|不)(?:定|知道|清楚|确定)|\b(?:no\s+(?:idea|clue)|not\s+sure|don['’]?t\s+know|dunno)\b.{0,24}\b(?:when|time|timing|day|date|yet)\b|\bwhen\?\s*no\s+(?:idea|clue)\b|\btime\s+(?:tbd|tba|unknown)\b", Loose);

    private static readonly Regex MeantHalfPast = new(@"\b(?:half|quarter)\s+(?:past|to)\b(?!\s*(?:\d|one\b|two\b|three\b|four\b|five\b|six\b|seven\b|eight\b|nine\b|ten\b|eleven\b|twelve\b))", Loose);

    private string? CheckedSentence(string sentence, string read0, bool order, string said, string told, List<(string Said, string Answer)> before, bool chinese, List<MeaningLine> lines)
    {
        string? No(string why) { NoteMeant($"not used, {why}: {sentence}"); return null; }
        // the answer of the rules is doubted and no other reading is left (Doubt.cs): where the check only asks whether the reading may be believed it passes, and what comes of it is shown, never written (12-27)
        // something new that is put down this way has its day or its hour in the sentence itself ("still an hour" is no word for a new entry at one o'clock)
        bool ForShow(string why)
        {
            if (!_forShow || VerbOf(sentence.Trim().TrimEnd('.', '。'), chinese) is "add" or "task" && !SaysWhen(said) && !HourSaid.IsMatch(said) && BareHourIn(said) is null) return false;
            // "ugh that means i gotta redo the cover letter before then": no day, no hour and no word of a change
            if (VerbOf(sentence.Trim().TrimEnd('.', '。'), chinese) is "move" && !SaysWhen(said) && !HourSaid.IsMatch(said) && BareHourIn(said) is null && MinutesSaid(said) is null && ShiftSaid(said) is null && !ChShifts.IsMatch(said) && !ChTimeWord.IsMatch(said)) return false;
            NoteMeant($"shown all the same, {why}: {sentence}");
            _onlyShown = true;
            return true;
        }
        var s = Regex.Replace(sentence, chinese ? @"(?:任务|卡片|日程)\s*[：:]\s*(?=\S)" : @"\b(?:task|card|entry)\s*:\s*", m => m.Index < 12 && Regex.IsMatch(sentence, chinese ? "^加个任务" : @"^add\s+a\s+task", RegexOptions.IgnoreCase) ? m.Value : string.Empty, RegexOptions.IgnoreCase).Trim().TrimEnd('.', '。', ' ');
        if (!chinese) said = Respelled.Of(said, lines.Select(l => l.Name).ToList());
        // 「礼拜六六点半」, 「提前半个钟」: the same everyday words as in what is typed
        if (chinese) s = AsUsual(s, FrameClock());
        // "Drop the haircut idea.", "Move the essay to wednesday at morning."
        if (!chinese) s = Regex.Replace(Regex.Replace(s, @"^drop\s+(?!the\s+card\b)(?:the\s+|my\s+)?(?<x>[^,;]{2,50}?)(?:\s+(?:idea|plan|thing))?(?<e>[.]?)$", "Delete ${x}${e}", Loose), @"\bat\s+(?=(?:morning|afternoon|evening)\b)", "in the ", Loose);
        if (!chinese && MeantHalfPast.Match(s) is { Success: true } halfPast && (Regex.Matches(MeantHalfPast.Replace(said, " "), @"\b(\d{1,2})[:.]\d{2}\b") is { Count: 1 } clock1 ? clock1[0].Groups[1].Value
                : lines.Where(l => l.Start is not null && s.Contains(l.Name, StringComparison.OrdinalIgnoreCase)).Select(l => l.Start!.Value.ToString("%h", CultureInfo.InvariantCulture)).Distinct().ToList() is [var onlyHour] ? onlyHour : (string?)null) is { } hourOfIt)
        {
            s = s.Insert(halfPast.Index + halfPast.Length, " " + hourOfIt);
            said = MeantHalfPast.Replace(said, m => m.Value + " " + hourOfIt, 1);
        }

        // "Add squash on tomorrow at 8.30 am", 「爬山的备注写带水」, "due this weekend", which is its last day
        // "What is on tomorrow?", a question, keeps its "on": cut down to "What is tomorrow?" nothing answered it ("whats tmr", 12-27)
        s = chinese ? Regex.Replace(Regex.Replace(s, "的备注写(?![：:，,])", "的备注写："), "(?:这个?|本)?周末(?:之前|前)?截止", "周日截止") : Regex.Replace(Regex.Replace(s, order ? @"\bon\s+(?=(?:today|tomorrow|tonight|tmr\w?|this|next)\b)" : @"(?<!\b(?:is|are|what['’]?s|whats|anything|something|nothing|much|else)\s)\bon\s+(?=(?:today|tomorrow|tonight|tmr\w?|this|next)\b)", string.Empty, Loose), @"\bdue\s+(?:by\s+|on\s+)?(?:this\s+|the\s+)?weekend\b", "due Sunday", Loose);
        var asWritten = s;
        if (!chinese) s = PlainTimes(Respelled.Of(LocalEnglish.Plainly(s, lines.Select(l => l.Name).ToList()), lines.Select(l => l.Name).ToList()), FrameClock());   // "due tmr"
        // a name stays as it is written in the calendar: "Gym w/ Marcus" came out of this as "Gym with Marcus", and the thing was not found by its name any more (12-27)
        if (!chinese && s != asWritten)
            foreach (var n in lines.Select(l => l.Name).Where(n => n.Length > 2 && asWritten.Contains(n, StringComparison.OrdinalIgnoreCase) && !s.Contains(n, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(n => n.Length).ToList())
                if (PlainTimes(n, FrameClock()) is { Length: > 1 } respelled && respelled != n && s.Contains(respelled, StringComparison.OrdinalIgnoreCase)) s = s.Replace(respelled, n, StringComparison.OrdinalIgnoreCase);
        // a question writes nothing. Looked at a second time because a model was left to answer, it is asked as it was read: the checks below ask who said its words, and that decides
        // what may be written (12-27: 「今天第一节几点来着」, read 「今天有什么安排？」, was put aside for not saying "first", and no one answered from the calendar)
        if (_forShow && !order) { NoteMeant("asked all the same, a question: " + s); return s; }
        // the day or the hour of one thing is asked, and another one is told: "and swimming at 7pm", 「晚上七点一起吃饭」
        if (order && CurrentFrame is { Waiting: "time" or "date", Title: { Length: > 1 } openFor } && !MeantOthers.IsMatch(said) && Regex.IsMatch(s, chinese ? "^加" : @"^add\b", Loose) && MeantOther(said, chinese) is { Length: > 1 } newThing
            && !Touches(newThing, openFor, chinese) && !Touches(newThing, s, chinese) && !(s.Contains(openFor, StringComparison.OrdinalIgnoreCase) && MeantOtherWay.IsMatch(said))) return No("another thing was named");
        // 「然后下午四点打羽毛球」, written as one more of the thing talked of before: what the student names is another (12-26)
        if (order && _seSure != _sentenceFrom && Regex.IsMatch(s, chinese ? "^加" : @"^add\b", Loose) && !MeantOthers.IsMatch(said) && NewName(s, chinese) is { Length: > 1 } asBefore && lines.Any(l => l.Name.Equals(asBefore, StringComparison.OrdinalIgnoreCase)) && !SaidIn(said, asBefore)
            && !OnlyAgain(said, chinese) && MeantOther(said, chinese) is { Length: > 1 } itsOwn && Regex.Replace(itsOwn, chinese ? "[加再来一个的条次件场那这就也还要了吧有点多同样时间]" : @"\b(?:another|one|ones|same|again|it|that|this|also|too|more|time|thing|add|put|and|the|for|with|ok|okay|then|please|pls|day|hour)\b|[^A-Za-z]", string.Empty, Loose).Length >= (chinese ? 2 : 3)
            && !Touches(itsOwn, s, chinese) && !WordsOf(itsOwn, chinese).Any(w => s.Contains(w, StringComparison.OrdinalIgnoreCase))) { if (!ForShow("another thing was named than the one before")) return No("another thing was named than the one before"); }
        // 「12月26日 周六一点」: an hour, and not "a little"; 「一点十分」 stays as it is written (12-27: it was put down for one o'clock)
        if (chinese) s = Regex.Replace(s, @"(?<=(?:周|星期|礼拜)[一二三四五六日天]|[日号天]|上午|下午|晚上|中午|早上)\s*一点(?![儿点一二三四五十])", "1点");
        var today = FrameClock().Date;
        var names = lines.Select(l => l.Name).Where(n => n.Length > 1).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(n => n.Length).ToList();
        var named = new List<string>();
        // "Drop the card rock climbing with Eddie and the gang", and the card says "with Eddie n gang"
        if (order && !names.Any(n => s.Contains(n, StringComparison.OrdinalIgnoreCase)) && MeantOfThing.Match(s) is { Success: true } ofThing && ofThing.Groups["n"].Value.Trim() is { Length: > 1 } calledSo && MeantNearest(calledSo, names, chinese) is { } nearest)
        {
            NoteMeant($"\"{calledSo}\" is {nearest}");
            s = s.Replace(calledSo, nearest, StringComparison.OrdinalIgnoreCase);
        }

        foreach (var n in names) if (s.Contains(n, StringComparison.OrdinalIgnoreCase) && !named.Any(k => k.Contains(n, StringComparison.OrdinalIgnoreCase))) named.Add(n);
        // 「还书改成今天吧」, "that library thing": of the task 「还图书馆的书」; a word of the name said now or just before is enough, for the model has found the rest
        bool Partly(string n)
        {
            var words = said + "\n" + string.Join("\n", before.Select(b => b.Said));
            if (n.Any(SearchTerms.IsCjk))
            {
                if (Enumerable.Range(0, Math.Max(0, n.Length - 2)).Any(i => n.Substring(i, 3) is var w && w.All(SearchTerms.IsCjk) && words.Contains(w, StringComparison.Ordinal))) return true;
                return Regex.Matches(said, "[\\u4e00-\\u9fff]{2,4}").SelectMany(m => Enumerable.Range(0, m.Value.Length - 1).Select(i => m.Value.Substring(i, 2)))
                    .Any(w => n.IndexOf(w[0]) is >= 0 and var a && n.IndexOf(w[1], a + 1) > a && "的了在是我你他她们这那有和跟去来要不".IndexOf(w[0]) < 0 && "的了在是我你他她们这那有和跟去来要不".IndexOf(w[1]) < 0);
            }

            return Regex.Matches(n, "[A-Za-z]{5,}").Any(w => w.Value.ToLowerInvariant() is not ("meeting" or "assignment" or "report" or "class" or "final") && Regex.IsMatch(words, $@"\b{Regex.Escape(w.Value)}s?\b", RegexOptions.IgnoreCase));
        }

        // "ok now actually move it", three turns after "tell my group that the meeting is now at 4"
        var wide = string.Join("\n", _talkSoFar.Where(x => _turnNo - x.Turn <= 5).Select(x => x.Said + "\n" + x.Answer));
        bool AllWordsIn(string n) => Regex.Matches(n, "[A-Za-z]{3,}") is { Count: > 1 } words1 && words1.All(w => Regex.IsMatch(wide, $@"\b{Regex.Escape(w.Value)}s?\b", RegexOptions.IgnoreCase));
        var daysHere = ImageEvents.DatesIn(IntentFrame.WithMonth(RelativeDates.SpelledOut(said, today), today), today).Select(d => d.Date.Date).Distinct().ToList();
        // "the restaurant for friday is the thai place": the one thing of that day
        // 「配眼镜四点吧」, and the card is called 「去配眼镜」
        bool WithoutVerb(string n) => n.Length > 2 && "去上开打看做吃见交练办".IndexOf(n[0]) >= 0 && said.Contains(n[1..], StringComparison.Ordinal);
        var dayCounts = true;
        bool OnThatDay(string n) => dayCounts && daysHere.Count is (1 or 2) && lines.Where(l => l.Day is { } d && d == daysHere[0] && !MeantTaskLine(l)).Select(l => l.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [var one] && one.Equals(n, StringComparison.OrdinalIgnoreCase);
        // "no one can do 3 on tuesday": the meeting of Tuesday at three, by its hour
        bool AtItsHour(string n) => daysHere.Count == 1 && lines.Any(l => l.Start is { } at0 && l.Day == daysHere[0] && l.Name.Equals(n, StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(said, chinese ? $@"(?<!\d){(at0.Hour > 12 ? at0.Hour - 12 : at0.Hour)}\s*点|(?<![一二三四五六七八九十]){SmZh(at0.Hour > 12 ? at0.Hour - 12 : at0.Hour)}点" : $@"(?<![\d:.]){(at0.Hour > 12 ? at0.Hour - 12 : at0.Hour)}(?!\d|[:.]\d)"));
        // "oh, it's lab at 1 pm, not 4": the lab session, for the lab report is a task and has no hour (12-27)
        bool ByWord(string n) => order && lines.FirstOrDefault(l => l.Name.Equals(n, StringComparison.OrdinalIgnoreCase)) is { } itsLine && ByItsWord(said, n, lines.Where(l => MeantTaskLine(l) == MeantTaskLine(itsLine)).Select(l => l.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList());
        // 「比赛其实是16:15」 of 排球赛, 「晚上七点，跳舞了」 of 街舞课: a character of the name, and no other thing has as many; what comes of it is only shown
        bool OneSign(string n)
        {
            if (!n.Any(SearchTerms.IsCjk)) return false;
            int Held(string x) => x.Where(SearchTerms.IsCjk).Distinct().Count(ch => "的了在是我你他她们这那有和跟去来要不会课周天月日上下点个一二三四五六七八九十吗吧呢什么时候几哪改换挪推到成把加做写看开完好新大小交还".IndexOf(ch) < 0 && said.Contains(ch));
            return Held(n) is >= 1 and var held1 && names.All(o => o.Equals(n, StringComparison.OrdinalIgnoreCase) || Held(o) < held1);
        }

        bool Spoken(string n) => SaidIn(said, n) || AtItsHour(n) || ByWord(n) || Partly(n) || OnlyOfItsKind(said, n, lines, today) || NounOf(said, n, names) || !n.Any(SearchTerms.IsCjk) && n.Length > 3 && !n.Contains(' ') && Regex.IsMatch(said, $@"\b{Regex.Escape(n)}['’]?s\b", RegexOptions.IgnoreCase) || OnThatDay(n) || WithoutVerb(n);
        // 「两个截止都往后挪两天」, "both deadlines 2 days later": every task there is
        var everyTask = order && MeantEveryTask.IsMatch(said);
        bool Evident(string n) => Spoken(n) || everyTask && lines.Any(l => l.Name.Equals(n, StringComparison.OrdinalIgnoreCase) && MeantTaskLine(l)) || _ofWhole is { } inAll && SaidIn(inAll, n) || wide.Contains(n, StringComparison.OrdinalIgnoreCase) || AllWordsIn(n) || Partly(n) || before.Any(b => SaidIn(b.Said, n)) || told.Contains(n, StringComparison.OrdinalIgnoreCase) || BareName(n) is { Length: > 1 } bare && told.Contains(bare, StringComparison.OrdinalIgnoreCase) || told.Length > 0 && OtherTongue.Names(told, [n])
            || _soft && MeantLeans.IsMatch(said) && before.Count > 0 && ImageEvents.DatesIn(IntentFrame.WithMonth(RelativeDates.SpelledOut(before[^1].Said, today), today), today).Select(d => d.Date.Date).Distinct().ToList() is [var toldOf] && lines.Where(l => l.Day == toldOf && !MeantTaskLine(l)).Select(l => l.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [var onlyOne] && onlyOne.Equals(n, StringComparison.OrdinalIgnoreCase)
            || _leanedOn is { } leaned0 && leaned0.Turn < _turnNo && _turnNo - leaned0.Turn <= 2 && leaned0.Name.Equals(n, StringComparison.OrdinalIgnoreCase)   // "note it down on that one"
            || CurrentFrame is { } f && f.Title.Equals(n, StringComparison.OrdinalIgnoreCase) || _lastAtOnce is { } last && last.Title.Contains(n, StringComparison.OrdinalIgnoreCase) || lines.Any(l => l.Card && l.Name.Equals(n, StringComparison.OrdinalIgnoreCase));
        // 「我最晚哪天要把书还了」, then 「提前一天还」: the one name that holds more of what was said than any other
        bool Hinted(string n)
        {
            if (!n.Any(SearchTerms.IsCjk)) return false;
            var talk = said + string.Concat(before.Select(b => b.Said));
            int Held(string x) => x.Where(SearchTerms.IsCjk).Distinct().Count(ch => "的了在是我你他她们这那有和跟去来要不会课周天月日上下点个一二三四五六七八九十".IndexOf(ch) < 0 && talk.Contains(ch));
            return Held(n) is >= 2 and var held0 && names.All(o => o.Equals(n, StringComparison.OrdinalIgnoreCase) || Held(o) < held0);
        }

        // 「验车也没记错吧」 of 车检, 「那浇花的没写错吧」 of 给花浇水: a question changes nothing, and the answer names the thing it is about
        bool Akin(string n)
        {
            if (Kindred(said, n)) return true;   // 「验车也没记错吧」 of 「车检」
            if (!order && named.Count == 2 && named.Any(o => !o.Equals(n, StringComparison.OrdinalIgnoreCase) && Evident(o))) return true;   // "which is due first, case study or registration": the other of the two
            if (order || named.Count != 1) return false;
            if (!n.Any(SearchTerms.IsCjk)) return Regex.Matches(n, "[A-Za-z]{4,}").Any(w => said.Contains(w.Value[..4], StringComparison.OrdinalIgnoreCase));
            int Shared(string x) => x.Where(SearchTerms.IsCjk).Distinct().Count(ch => "的了在是我你他她们这那有和跟去来要不会课周天月日上下点个一二三四五六七八九十吗吧呢什么时候几哪".IndexOf(ch) < 0 && said.Contains(ch));
            return Shared(n) is >= 1 and var mine && names.All(o => o.Equals(n, StringComparison.OrdinalIgnoreCase) || Shared(o) < mine);
        }

        // 「配制那个实践课改成早上了」 of "Compounding practical", "basketball on thursday" of 「篮球训练」: its name is in the other language, and no word of it can be in the sentence
        bool InOtherTongue(string n) => n.Any(SearchTerms.IsCjk) ? !said.Any(SearchTerms.IsCjk) && said.Any(char.IsAsciiLetter)
            : said.Any(SearchTerms.IsCjk) && n.Any(char.IsAsciiLetter) && !Regex.Matches(said, "[A-Za-z]{3,}").Any(w => n.Contains(w.Value, StringComparison.OrdinalIgnoreCase));
        if (named.FirstOrDefault(n => !Evident(n) && !Hinted(n) && !Akin(n) && !(_soft && told.Contains(n, StringComparison.OrdinalIgnoreCase))) is { } foreign && named.Count(n => !Evident(n) && !Hinted(n) && !Akin(n)) <= (order ? 1 : 2) && InOtherTongue(foreign) && SaidWhole(said, names).Count == 0
            && (!order || VerbOf(s, chinese) is "move" or "place" or "rename" or "drop" or "delete" or "done" or "weekly" or "note" || VerbOf(s, chinese) is "add" && (SaysWhen(said) || HourSaid.IsMatch(said) || BareHourIn(said) is not null)))
        {
            // no other thing of the calendar is named: what comes of it is only shown (12-27)
            NoteMeant("its name is in the other language: " + foreign);
            _onlyShown = _onlyShown || order;
        }
        else if (named.FirstOrDefault(n => !Evident(n) && !Hinted(n) && !Akin(n) && !(_soft && told.Contains(n, StringComparison.OrdinalIgnoreCase))) is { } stray)
        {
            // 「火车改10月13日吧」 of 「去苏州的高铁」, "the jab is at 12:30 now" of the vaccination: no other thing of the calendar is named, and the words change something
            if (!(_soft && !order && named.Count <= 2 && SaidWhole(said, names).Count < named.Count) && !(_soft && order && named.Count == 1 && VerbOf(s, chinese) is "move" or "place" or "rename" or "drop" or "delete" or "done" or "weekly" or "note" && SaidWhole(said, names).Count == 0
                && (OneSign(stray) || SaysChange(said) || AsksToDelete(said) || MeantJustDone.IsMatch(said) || SpActs.IsMatch(said) || PutsRight.IsMatch(said) || CannotThen.IsMatch(said) || MeantWished0.IsMatch(said)))) { if (!(NwReader && order && NwMayMean(s, chinese, SaidWhole(said, names).Count == 0)) && !ForShow(stray + " was not spoken of")) { _ownName = !order; return No(stray + " was not spoken of"); } }
            NoteMeant("another word for it: " + stray);
        }
        if (order && named.Count == 1 && OnThatDay(named[0]))
        {
            dayCounts = false;
            _byDayOnly = !Evident(named[0]) && !Hinted(named[0]) && !Akin(named[0]);
            dayCounts = true;
        }

        // the sentence names a thing itself, and what was read is about another one only
        var own = SaidWhole(said, names);
        // "ok ill drop it off before counselling then can you put that in as half twelve": counselling says when, and is not what is put in
        own = own.Where(n => !(said.IndexOf(n, StringComparison.OrdinalIgnoreCase) is >= 0 and var at8 && (Regex.IsMatch(said[..at8], @"\b(?:before|after|until|till|by|around|between)\s+(?:the\s+|my\s+|our\s+)?$", Loose) || Regex.IsMatch(said[(at8 + n.Length)..], @"^\s*(?:之前|以前|之后|以后|前|后|完|结束)", Loose)))).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // "does that run into yoga", asked of what was just moved: both are there, and the plain sentence has one of them
        if (own.Count > 0 && named.Count > 0 && !(NwReader && _sayCount > 1 && own.All(n => _saysAll.Any(o => o != sentence && o.Contains(n, StringComparison.OrdinalIgnoreCase)))) && !named.Any(own.Contains) && !named.Any(n => SaidIn(said, n)) && !(!order && MeantClash.IsMatch(s))
            && !(NwReader && order && MwOnlyThis.IsMatch(said) && MwDrops.IsMatch(s) && named.All(n => lines.Any(l => l.Card && l.Name.Equals(n, StringComparison.OrdinalIgnoreCase)) || TbWaiting(2).Its.Any(w => w.Title.Equals(n, StringComparison.OrdinalIgnoreCase))))) { if (!ForShow("the sentence names " + own.First())) return No("the sentence names " + own.First()); }

        if (!order && MeantCopied.IsMatch(s)) return No("a line of an answer, and no question");
        if (!order && _arFirst != _sentenceFrom && MeantFirstWord.IsMatch(said) && !MeantFirstOne.IsMatch(said) && !MeantFirstWord.IsMatch(s)) return No("which one is first was asked");
        // 「时间片太大会怎样」, right after a card of the group meeting, written as 「小组会的时间片…」: a whole question of its own is about what it names
        if (!order && !_soft && !(NwReader && named.Any(n => NwTouches(n, said))) && !MeantOfTold.IsMatch(s) && !MeantLeans.IsMatch(said) && named.Count > 0 && !named.Any(Spoken) && !named.Any(n => Kindred(said, n)) && MeantNoThing.Replace(OwnWords(MeantNoThing.Replace(said, " "), chinese), string.Empty).Trim().Length >= (chinese ? 4 : 10) && !named.Any(n => OtherTongue.Names(said, [n]))) { _ownName = true; return No("it names something of its own"); }
        // "Assignment 2", made of "Assignment 20%": no such number was said, and the plan has none
        if (Regex.IsMatch(s, @"\b(?:Assignment|Quiz|Test|Project|Lab|Report)\s+\d{1,2}\b|(?:作业|小测|测验|项目|实验)\s*\d{1,2}", RegexOptions.IgnoreCase))
        {
            var all = said + "\n" + told + "\n" + string.Join("\n", lines.Select(l => l.Text)) + "\n" + string.Join("\n", names);
            s = Regex.Replace(s, @"(?<k>\b(?:Assignment|Quiz|Test|Project|Lab|Report)|作业|小测|测验|项目|实验)(?<g>\s*)(?<n>\d{1,2})(?!\d|\s*(?:minutes?|mins?|hours?|hrs?|days?|weeks?|percent|[ap]\.?m\b|[%％]|[:：.]\d|分钟|个?小时|个?钟头|刻钟|天|个?星期|周|点|号|日|月))",
                m => Regex.IsMatch(all, $@"{Regex.Escape(m.Groups["k"].Value)}\s*{m.Groups["n"].Value}(?![\d.]|\s*[%％])", RegexOptions.IgnoreCase) ? m.Value : m.Groups["k"].Value, RegexOptions.IgnoreCase);
        }

        // "got it. which week was that": the thing it leans on was read right, and its place in the sentence was not
        if (!order && MeantWhichWeek.IsMatch(said) && read0.Trim() is { Length: > 1 and < 40 } leaned && !s.Contains(leaned, StringComparison.OrdinalIgnoreCase)) s = chinese ? $"{leaned}是第几周？" : $"Which week is {leaned}?";
        // "so joins will come out?", after the line of the mid-term: whether the test covers it
        if (!order && MeantComesOut.IsMatch(said) && MeantPlanSays.Match(s) is { Success: true } asksPlan && !(NwReader && NwPlanRule.IsMatch(asksPlan.Groups["t"].Value)) && (MeantTestIn.Match(said) is { Success: true } named1 ? named1 : before.Count > 0 ? MeantTestIn.Match(before[^1].Answer) : Match.Empty) is { Success: true } test)
            if (!asksPlan.Groups["t"].Value.Trim().TrimEnd('?', '？').Equals(test.Value.Trim(), StringComparison.OrdinalIgnoreCase)) s = chinese ? $"{test.Value}考{asksPlan.Groups["t"].Value.Trim()}吗？" : $"Does the {test.Value} cover {asksPlan.Groups["t"].Value.Trim()}?";
        // "what have i got next week" written as "… in the week of Fri 25 Dec": the stretch as it was said
        if (!order && MeantStretch.Match(said) is { Success: true } said1 && !Regex.IsMatch(said1.Value.Trim(), @"^(?:the\s+|that\s+)?(?:week|month|weekend)s?$|^那", RegexOptions.IgnoreCase))
            s = chinese ? Regex.Replace(s, @"[^，,？?]{2,16}?(?:那|这)一?(?:个)?(?:周|星期)(?![一二三四五六日天])", said1.Value.Trim()) : Regex.Replace(s, @"\bin\s+the\s+week\s+of\s+[^?]+", Regex.IsMatch(said1.Value, "weekend", RegexOptions.IgnoreCase) ? "on " + said1.Value.Trim() : said1.Value.Trim(), RegexOptions.IgnoreCase);
        if (!order && !said.Contains('%') && !said.Contains('％')) s = Regex.Replace(s, @"(?<=[A-Za-z\u4e00-\u9fff\d])\s+(?<n>\d{1,3})\s*[%％]", m => Regex.IsMatch(said, $@"(?<!\d){m.Groups["n"].Value}(?!\d)") ? " " + m.Groups["n"].Value : string.Empty);   // "to get 80 overall"
        bool ofCard(string n) => lines.Any(l => l.Card && l.Name.Equals(n.Trim(), StringComparison.OrdinalIgnoreCase));   // a waiting card may take another name: it still waits
        List<MeaningLine> its0() => lines.Where(l => l.Name.Length > 0 && named.Any(n => n.Equals(l.Name, StringComparison.OrdinalIgnoreCase))).ToList();
        if (!order && named.Count == 1 && before.Count > 0 && Regex.IsMatch(before[^1].Said, @"\bhow\s+(?:many\s+(?:more\s+)?days|long\s+(?:until|till|before|to))\b|几天|多少天", Loose) && MeantWhatAbout.IsMatch(said) && !AsksItsDay(said) && lines.Any(l => l.Day is not null && l.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase)))
            return chinese ? $"离{named[0]}还有几天？" : $"How many days until {named[0]}?";
        if (!order && s.Length > (chinese ? 48 : 130)) return No("too long for a question");
        string? verb = null, timeFor = null;
        var adds = false;
        if (order)
        {
            // "eye test 10.30 actly", "drummer is late, push to 5.30": read as a length, and an hour was said
            if (Regex.Match(s, chinese ? @"^把(?<a>.+?)改成(?<l>[^，,]*(?:小时|分钟|钟头|点)[^，,]*)$" : @"^make\s+(?<a>.+?)\s+(?<l>(?:\d|an?\s|half\b|one\b|two\b|three\b|ten\b|fifteen\b|twenty\b|thirty\b|forty|ninety)[^,]*?)\s+long$", RegexOptions.IgnoreCase) is { Success: true } asLong && MinutesSaid(said) is null && WayLong(said) is null
                && Regex.Matches(said, @"(?<![\d.:])(?<h>\d{1,2})[.:](?<m>[0-5]\d)(?![\d%])") is [var clockSaid]) s = chinese ? $"把{asLong.Groups["a"].Value}改到{clockSaid.Groups["h"].Value}:{clockSaid.Groups["m"].Value}" : $"Move {asLong.Groups["a"].Value} to {clockSaid.Groups["h"].Value}:{clockSaid.Groups["m"].Value}";
            if (chinese && Regex.Match(s, "^把(?<a>.+?)改(?:成|为|叫)(?<b>[^，,]+)$") is { Success: true } other && !Regex.IsMatch(other.Groups["a"].Value, "的(?:地点|教室|地方|名字|标题|备注|说明|时间|日期|日子|截止[^的]{0,3}|时长|长度)$") && !SaysWhen(other.Groups["b"].Value) && !HourSaid.IsMatch(other.Groups["b"].Value) && !other.Groups["b"].Value.StartsWith('每')
                && !Regex.IsMatch(other.Groups["b"].Value, @"\d|[一二两三四五六七八九十半]\s*个?(?:小时|钟头|分钟|刻钟|点|天)|全天|线上|网上"))
            {
                if (!MeantOfName.IsMatch(said) && !(_soft && other.Groups["b"].Value.StartsWith('每')) && !(ofCard(other.Groups["a"].Value) && WordsOf(other.Groups["b"].Value, true).Any(w => said.Contains(w, StringComparison.Ordinal)))) return No("no name was spoken of");
                s = $"把{other.Groups["a"].Value.Trim()}的名字改成{other.Groups["b"].Value.Trim()}";
            }

            if (MeantRepeats.IsMatch(s) && MeantRepeats.IsMatch(said) && named.Count == 1) return s;
            if (chinese) s = Regex.Replace(s, @"改到(?=(?:[\d.一二两三四五六七八九十半]+\s*个?半?\s*(?:小时|分钟|钟头|刻钟)(?:半)?)$)", "改成");
            // "actually make it 12.30", written as the end of it: nothing said was about its end
            if (MeantEndOf.Match(s) is { Success: true } endOf && !SaysUntil(said) && !((ReadsBeside ?? TrainedReader) && MeantDrawnOut.IsMatch(said)) && !EndGivenUp(s, said, named, lines) && !EndWasGivenUp(s, said, named) && named.Count == 1 && (HourSaid.IsMatch(said) || BareHourIn(said) is not null || Regex.IsMatch(said, @"\d")))
            {
                var to = chinese ? endOf.Groups["h"].Value.Trim() : Regex.Replace(endOf.Groups["x"].Value[(Math.Max(0, endOf.Groups["x"].Value.IndexOf(named[0], StringComparison.OrdinalIgnoreCase)) + named[0].Length)..], @"^\s*(?:to|at)\b", string.Empty, RegexOptions.IgnoreCase).Trim();
                if (to.Length > 0) s = chinese ? $"把{named[0]}改到{to}" : $"Move {named[0]} to {to}";
            }

            s = Regex.Replace(Regex.Replace(s, @",?\s*due\s+(?:in\s+|on\s+)?week\s+\d+\s*$|[，,]?\s*第\s*[\d一二三四五六七八九十]+\s*周(?:之?前)?截止$", string.Empty, RegexOptions.IgnoreCase), @"(?<=^add\s+a\s+task:\s*[^,]{2,40})\s+due\s*$", string.Empty, RegexOptions.IgnoreCase);
            // "ok book it for me" of a haircut, written as a task: it is booked for a day
            if (MeantBooks.IsMatch(said) && !MeantTaskWord.IsMatch(said)) s = Regex.Replace(s, @"^add\s+a\s+task:\s*", "Add ", RegexOptions.IgnoreCase).Replace("加任务：", "加", StringComparison.Ordinal).Replace("加个任务：", "加", StringComparison.Ordinal);
            if (!MeantTaskWord.IsMatch(said) && HourSaid.IsMatch(said) && !Regex.IsMatch(said, @"交|截止|\b(?:due|deadline|submit|hand\s+in|turn\s+in|by)\b", Loose) && MeantTaskLead.Match(s) is { Success: true } asTask && KindNouns.Where(k => k.What is "meeting" or "class" or "exam").Any(k => k.Said.IsMatch(s)))
                s = chinese ? "加" + s[asTask.Length..] : Regex.Replace("Add " + s[asTask.Length..], @",?\s+due\s+(?:on\s+)?", " on ", RegexOptions.IgnoreCase);
            verb = VerbOf(s, chinese);
            adds = verb is "add" or "task";
            // "Add car service on Thursday at 3", and the car service stands in the calendar, once: it is that one, on another day or at another hour. A model writes "add" where the student took
            // another hour ("the garage can do Thursday at 3 after all"), and a second card of the same name came of it. Where another one is wanted the words say so ("as well", "one more",
            // 再), or the first was said to be off before, or the reading adds two. It was not read as a change, so it is shown and waits
            if (adds && _sayCount <= 1 && ItIsThere(s, verb!, said, before, chinese, lines, today) is { } asChange)
            {
                (s, verb, adds, _onlyShown) = (asChange, VerbOf(asChange, chinese), false, true);
                NoteMeant("it is there already, once: a change of it, to be shown: " + s);
            }

            // 「明天上午给它留两个小时」, "keep 2 hours for it on Wednesday": time for the task, and its last day stays; time for an exam is time to revise
            // "give it an hour and a half", of something that has its hour: how long it is, and no other time for it
            if (named.Count == 1 && !(NwReader && Regex.IsMatch(s, @"\blong\W*$|改成[^，,。]*(?:小时|钟头|分钟|刻钟)\W*$", Loose) && lines.Any(l => l.Start is not null && l.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase))) && MinutesSaid(said) is not null && !MeantWorkOn.IsMatch(s) && (verb == "move" ? MeantForIt.IsMatch(said) && !ChangeAsked.IsMatch(said) : adds && MeantTimeFor.IsMatch(said))
                && lines.Where(l => l.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } itsLines)
            {
                var work = TimeFor(named[0], itsLines.All(MeantTaskLine), !chinese);
                // "keep 2 hours for it on sunday from 9am": the length behind the day, or it is read as a part of the name (12-27)
                s = verb == "move" ? (chinese ? "加" + work + "，" : "Add " + work + " ") + Regex.Replace(MeantForIt.Replace(MeantLead.Replace(said, string.Empty), m => chinese ? string.Empty : m.Groups["n"].Value).Trim(' ', '，', ',', '。', '.', '！', '!'),
                        @"^(?<n>(?:\d+(?:\.\d+)?|an?|one|two|three|four|five|six|half\s+an)\s*(?:hours?|hrs?|h|minutes?|mins?)(?:\s+and\s+a\s+half)?)\s+(?<w>(?:on|this|next|tomorrow|today|tonight|from|at|in)\b.+)$", "${w} for ${n}", RegexOptions.IgnoreCase)
                    : s.Replace(named[0], work, StringComparison.OrdinalIgnoreCase);
                named.Clear();
                (verb, adds, timeFor, _newThingTurn) = ("add", true, work, _turnNo);
                NoteMeant("time for it: " + s);
            }
            if (verb == "done" && named.Count == 1 && Regex.Split(said, @"[，,。；;]|\b(?:but|and|though|while)\b|但是?|不过|可是", RegexOptions.IgnoreCase).Where(c => c.Trim().Length > 0).ToList() is { Count: > 1 } parts0)
            {
                bool Of(string clause, string n) => SaidIn(clause, n) || (n.Any(SearchTerms.IsCjk) ? Enumerable.Range(0, Math.Max(0, n.Length - 1)).Any(i => clause.Contains(n.Substring(i, 2), StringComparison.Ordinal))
                    : Regex.Matches(n, "[A-Za-z]{4,}").Any(w => Regex.IsMatch(clause, $@"\b{Regex.Escape(w.Value[..Math.Min(5, w.Value.Length)])}", RegexOptions.IgnoreCase)));
                if (parts0.Any(c => MeantNotYet.IsMatch(c) && Of(c, named[0])))
                {
                    if (lines.Where(MeantTaskLine).Select(l => l.Name).FirstOrDefault(n => !n.Equals(named[0], StringComparison.OrdinalIgnoreCase) && parts0.Any(c => !MeantNotYet.IsMatch(c) && MeantJustDone.IsMatch(c) && Of(c, n))) is not { } finished) return No("that one is not done yet");
                    NoteMeant("the one that is done: " + finished);
                    return chinese ? $"{finished}做完了" : $"Mark {finished} as done";
                }
            }

            // 「推到十一点」, right after 「最先的是：…截止 还图书馆的书；10:00 看牙医」: an hour alone is the hour of what has one
            if (verb == "move" && named.Count == 1 && typedOnlyHour() && its0() is { Count: > 0 } onlyDue && onlyDue.All(MeantTaskLine) && before.Count > 0
                && lines.Where(l => l.Start is not null && l.Name.Length > 1 && before[^1].Answer.Contains(FrameMessages.Shown(l.Name), StringComparison.OrdinalIgnoreCase)).Select(l => l.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [var hasHour])
            {
                NoteMeant("the one with an hour: " + hasHour);
                s = s.Replace(named[0], hasHour, StringComparison.OrdinalIgnoreCase);
                named = [hasHour];
            }

            bool typedOnlyHour() => !SaysDay(said) && !SaidIn(said, named[0]) && !Partly(named[0]) && (HourSaid.IsMatch(said) || BareHourIn(said) is not null);
            if (verb is null && (chinese ? MaNoteZh : MaNoteEn).Match(s) is { Success: true } note && names.Any(n => SaidIn(note.Groups["x"].Value, n)) && WordsOf(note.Groups["n"].Value, chinese).Any(w => said.Contains(w, StringComparison.OrdinalIgnoreCase))) return s;
            // 「华乐团那个排练 这个星期改礼拜四晚上啦」 written as 「把华乐团排练改到这个星期晚上」: the one day that was typed stands in no sentence of the reading (12-27)
            if (NwReader && verb == "move" && _sayCount < 2 && named.Count == 1 && NwWeekOnly.Match(s) is { Success: true } weekOnly && !SaysDay(s.Replace(named[0], " ", StringComparison.OrdinalIgnoreCase)) && AkDaysOf(said.Replace(named[0], " ", StringComparison.OrdinalIgnoreCase)) is [var lostOn])
            {
                s = s[..weekOnly.Index] + (chinese ? "到" + DayText(lostOn, false) + weekOnly.Groups["h"].Value : " to " + DayText(lostOn, true) + (weekOnly.Groups["h"].Success ? " " + weekOnly.Groups["h"].Value : string.Empty));
                NoteMeant("the day that was said: " + s);
            }

            // "Remind me 2 hours before X.", 「把X往后推」, "Keep X.": a plain sentence the program answers from the thing itself (Direct.cs, 12-27)
            if ((verb is null || verb == "move" && !MeantShift.IsMatch(s)) && named.Count == 1 && s.Replace(named[0], " ", StringComparison.OrdinalIgnoreCase) is var rest0 && (!SaysDay(rest0) && !HourSaid.IsMatch(rest0) || LeadRequest.IsMatch(s)) && DxKnows(s, names)
                && (verb is null ? !LeadRequest.IsMatch(s) || Regex.IsMatch(before.Count > 0 ? before[^1].Said + "\n" + said : said, @"提醒|叫我|通知|\b(?:remind\w*|alert|notify|notification|ping|nudge|heads|pop-?ups?)\b", Loose) : !Regex.IsMatch(rest0, @"\d|[一二两三四五六七八九十半]"))) return s;
            if (verb is null) { _noOrder = true; return No("no order the program knows"); }
            if (verb == "undo" && named.Count == 1 && (ReadsBeside ?? TrainedReader)) _onlyBack = (named[0], _turnNo);
            // 「稿子不能拖，还是周一」, after the script and the review were both put off by one sentence: that one goes back, and the other stays (12-27)
            if (verb == "undo" && named.Count == 0 && _lastAtOnce is { } lastOne && _withLast.Count > 0 && !(NwReader && GwForgetsAll(said)) && TbNamed(said, [.. _withLast.Select(w => BareName(w.Title)).Append(BareName(lastOne.Title)).Distinct(StringComparer.OrdinalIgnoreCase)]) is [var onlyIt]) _onlyBack = (onlyIt, _turnNo);
            if (verb == "undo") return MeantTakesBack.IsMatch(said) || NwReader && GwNotYet.IsMatch(said) && _lastAtOnce is { } last0 && _turnNo - last0.Turn <= 1 || _asItWas == _turnNo || TbWaiting(2).Its.Count > 0 && (MeantStayAsItWas.IsMatch(said) || MeantBackAgain.IsMatch(said) || (ReadsBeside ?? TrainedReader) && MeantStaysPut.IsMatch(said)) || _lastAtOnce is { } last1 && _turnNo - last1.Turn <= 2 && (MeantStayAsItWas.IsMatch(said) || MeantBackAgain.IsMatch(said) || (ReadsBeside ?? TrainedReader) && MeantStaysPut.IsMatch(said) || SaysDay(said) && !ChangeAsked.IsMatch(said) && ImageEvents.DatesIn(IntentFrame.WithMonth(RelativeDates.SpelledOut(said, today), today), today).Any(d => this.OnThatDay(last1.Was, d.Date))) ? chinese ? "撤销刚才的改动" : "Undo the last change" : No("nothing said orders it");
            // a text was written, and this goes into it: 「加上截止时间，后天晚上」
            // "add practice 10 to 11": it has hours of its own, and goes into the calendar
            if (adds && _wrote is not null && !MeantIntoCalendar.IsMatch(said) && !(MeantOwnHours.IsMatch(said) && !Regex.IsMatch(said, @"\b(?:that|we|i|line|sentence|mention|say)\b|说|句|写", Loose)) && Regex.IsMatch(said, @"^\W*(?:(?:再|也|还)?加(?:上|一?句|个)|再写|补上?|(?:also\s+)?(?:add|say|mention|put|include|tell)\b)", RegexOptions.IgnoreCase)) { _intoText = true; return No("it goes into the text"); }
            // "Move Simulator slot to Tuesday from 8 to 10": behind the new day, the two hours are when it starts and ends there. Read once more by the older ways, 8 was the hour it stood at
            // and 10 the new one, "8 am to 10 am" as well (12-27). Written with all four digits they are read as they stand; with no half of the day, the one nearer to its hour now
            if (verb == "move" && !chinese && named.Count == 1 && MeantDayThenRange.Match(s) is { Success: true } hours && lines.LastOrDefault(l => l.Start is not null && l.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase))?.Start is { } startsNow
                && ClockRange(hours, startsNow) is { } clocks) s = s[..hours.Groups["r"].Index] + clocks + s[(hours.Groups["r"].Index + hours.Groups["r"].Length)..];
            // "make lab report 3 2 days longer": a deadline has no length
            if (verb == "move" && its0().Any(MeantTaskLine)) s = chinese ? Regex.Replace(s, "延长(?=.{0,4}天)", "推迟") : Regex.Replace(s, @"^make\s+(?<x>.+?)\s+(?<n>\d+|an?|one|two|three|four|five|six|seven)\s+(?<u>days?|weeks?)\s+longer$", "Move ${x} ${n} ${u} later", RegexOptions.IgnoreCase);
            if (named.Count == 1 && verb is "add" or "move" && !SaidIn(said, named[0]) && !(verb == "move" && (ByWord(named[0]) || OneSign(named[0]) || Kindred(said, named[0]))) && (chinese ? MeantAnotherZh : MeantAnotherEn).Match(said) is { Success: true } apart && !SaidIn(named[0], apart.Groups["x"].Value.Trim())
                && lines.LastOrDefault(l => l.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase))?.Day is { } sameDay)
            {
                NoteMeant("another thing on that day: " + apart.Groups["x"].Value);
                var when = apart.Groups["t"].Value.Trim();
                if (IntentFrame.AllTimes((chinese ? string.Empty : "at ") + when) is [{ AmPmUnclear: true } bare] && lines.LastOrDefault(l => l.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase))?.Start is { } first && int.TryParse(bare.Start.Split(':')[0], out var clock))
                {
                    // the bus at 05:30 and the flight at 8.15; the meeting at 15:00 and dinner at 7
                    var half = first.Hour < 12 && clock % 12 > first.Hour ? 1 : first.Hour >= 12 && clock % 12 + 12 > first.Hour ? 2 : 0;
                    if (half > 0) when = chinese ? (half == 1 ? "上午" : "下午") + when : when + (half == 1 ? " am" : " pm");
                }

                return chinese ? $"加{apart.Groups["x"].Value.Trim()}，{DayText(sameDay, false)}{when}" : $"Add {apart.Groups["x"].Value.Trim()} on {DayText(sameDay, true)} at {when}";
            }

            if (Regex.IsMatch(s, @"\b(?:reminder|alert|alarm)\b|提醒", RegexOptions.IgnoreCase) && Regex.IsMatch(said, @"\bremind(?:er|ers)?\b|\balerts?\b|\bnotif|提醒|叫我|通知", Loose) && MinutesSaid(said) is { } ahead1 && ahead1 > TimeSpan.Zero && Regex.IsMatch(said, @"\b(?:before|early|earlier|ahead|in\s+advance|prior)\b|提前|早|之?前", Loose))
            {
                var mins = (int)ahead1.TotalMinutes;
                return chinese ? $"提前{(mins % 60 == 0 ? $"{mins / 60}小时" : $"{mins}分钟")}提醒我" : $"remind me {(mins % 60 == 0 ? $"{mins / 60} hour{(mins == 60 ? string.Empty : "s")}" : $"{mins} minutes")} before";
            }

            var thisOne = named.Count == 1 ? named[0] : NewName(s, chinese) is { Length: > 1 } anew ? lines.LastOrDefault(l => l.Start is not null && Alike(l.Name, anew))?.Name : null;
            if (verb == "add" && thisOne is not null && !SaidIn(said, thisOne) && !MeantOneMore.IsMatch(said) && !Regex.IsMatch(said, @"\b(?:block|reserve|every|each|daily|set\s+aside|need|want)\b|\bthe\s+(?:day|night|evening|morning)\s+(?:before|after)\b|\b(?:hours?|minutes?|mins?|hrs?)\s+of\s+\w|每天|每个|每[早晚周]|留出|空出|前一[天晚]|后一天", Loose) && MeantSooner.IsMatch(said) && MinutesSaid(said) is { } by && by > TimeSpan.Zero && NewName(s, chinese) is { } itself && Alike(itself, thisOne)
                && lines.LastOrDefault(l => l.Name.Equals(thisOne, StringComparison.OrdinalIgnoreCase)) is { Start: { } begins, End: { } ends, Day: { } itsDay } itsLine)
            {
                var sooner = MeantSooner.Match(said).Groups["early"].Success;
                var starts = sooner ? begins.Add(-by) : begins.Add(by);
                NoteMeant("its start alone: " + thisOne);
                if (starts < ends) return chinese ? $"把{thisOne}改到{DayText(itsDay, false)}{starts:HH:mm}到{ends:HH:mm}" : $"Move {thisOne} to {DayText(itsDay, true)} {starts:HH:mm} to {ends:HH:mm}";
            }

            if (Regex.IsMatch(s, @"^(?:加|新增|记)(?:个|一个|一条)?(?:任务|待办|日程|事)?[：:，,\s]*$") || verb == "add" && NewName(s, chinese) is var bare0 && Regex.IsMatch(bare0 ?? string.Empty, @"^\W*(?:a\s+)?(?:task|entry|event|任务|待办|日程|事|事情)?\W*$", Loose)) return No("no name in it");
            // 「ABC221 考试」 for 「ABC221 期末考试」, "shopping with dan" for "shopping w dan", 「和小林的饭」 for 「和小林吃饭」
            if (!adds && verb is not ("plan" or "undo") && named.Count == 0 && NameOf(s, chinese) is { Length: > 1 } asCalled
                && (names.FirstOrDefault(n => SameCalled(n, asCalled)) ?? LooselyCalled(asCalled, names) ?? names.FirstOrDefault(n => n.Equals(read0.Trim(), StringComparison.OrdinalIgnoreCase) && Touches(asCalled, n, chinese)) ?? NearlyCalled(asCalled, names)) is { } inFull)
            {
                NoteMeant($"{asCalled} is {inFull}");
                var nameAt = s.IndexOf(asCalled, StringComparison.OrdinalIgnoreCase);
                s = s.Remove(nameAt, asCalled.Length).Insert(nameAt, inFull);
                named.Add(inFull);
            }

            // 「把实验三报告推迟多久？」 for 「报告往后推一推」: it is asked how far
            if (chinese && verb == "move" && Regex.Match(s, "(?:往后)?(?<v>推迟|推后|延后|提前|往前)(?:多久|多长时间|几天|一点|一些)?[？?]?$") is { Success: true } howFar && ShiftSaid(said) is null && !HourSaid.IsMatch(said) && !SaysDay(said) && named.Count == 1)
                return $"把{named[0]}往{(howFar.Groups["v"].Value is "提前" or "往前" ? "前" : "后")}挪一下";
            // "so change it or not? yes change", read once more as the move that is shown and waits: it is agreed to, and not counted a second time (12-27: 15 minutes earlier became 30)
            if (verb == "move" && named.Count == 1 && ShiftSaid(s) is not null && MeantYesDo.IsMatch(said) && !said.Any(char.IsAsciiDigit) && ShiftSaid(said) is null && SaidLength(said) is null)
            {
                if (_cardShown is { } shownOf && _turnNo - shownOf.Turn <= 2 && shownOf.Title.Contains(named[0], StringComparison.OrdinalIgnoreCase))
                {
                    NoteMeant("the change that is shown is agreed to");
                    return chinese ? "那就这么改" : "ok do that";
                }

                // and where it was written already, it stands as it is
                if (_lastAtOnce is { } doneOf && _turnNo - doneOf.Turn <= 2 && doneOf.Title.Contains(named[0], StringComparison.OrdinalIgnoreCase) && lines.FirstOrDefault(l => l.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase)) is { Start: { } standsAt })
                {
                    NoteMeant("the change is written already");
                    return chinese ? $"把{named[0]}改到{standsAt:HH:mm}" : $"Move {named[0]} to {standsAt:HH:mm}";
                }
            }


            // 「那就十一点去」, of a task: when it is done, and not its last day
            if (verb == "move" && named.Count == 1 && lines.Any(l => l.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase)) && lines.Where(l => l.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase)).All(MeantTaskLine) && MeantGoesAt.IsMatch(said) && !MeantByThen.IsMatch(said)
                && (HourSaid.IsMatch(said) || BareHourIn(said) is not null) && AfterName(s, named[0]) is { Length: > 1 } goesAt && Regex.Replace(goesAt, @"^(?:改到|挪到|放到|to\s+)", string.Empty, Loose) is var goesOn && SaysDay(goesOn))
                return RightWeekdays(chinese ? $"加一个{TimeFor(named[0], true, false)}，{goesOn}" : $"Add {TimeFor(named[0], true, true)} on {goesOn}", FrameClock().Date, chinese);
            // 「比赛在外校，六点半就得出发」 moved the match to half past six
            if (verb == "move" && MeantLeaves.IsMatch(said) && !MeantLeaveAsItIs.IsMatch(said) && !MeantAtItsEnd.IsMatch(s) && !ChangeAsked.IsMatch(said) && !named.Any(n => MeantLeaves.IsMatch(n) || MeantJourney.IsMatch(n))) return No("when to leave, and not when it starts");
            if (adds && (MeantNoName.IsMatch(NewName(s, chinese)) || chinese && NewName(s, true) is { Length: > 1 } onlyWhen && SaysWhen(onlyWhen) && OwnWords(Regex.Replace(onlyWhen, "^(?:在|于)", string.Empty), true).Length == 0)) return No("it has no name");
            // 「师傅说周日上午都行」, written as 「加修空调，周日上午」 while the day of 「叫人来修空调」 is asked for: it is the answer
            if (adds && CurrentFrame is { Waiting: not "none" and not "title", Title.Length: > 1 } openThing && NewName(s, chinese) is { Length: > 1 } newly9 && !newly9.Equals(openThing.Title.Trim(), StringComparison.OrdinalIgnoreCase)
                && (openThing.Title.Contains(newly9, StringComparison.OrdinalIgnoreCase) || newly9.Contains(openThing.Title.Trim(), StringComparison.OrdinalIgnoreCase) || NearlyCalled(newly9, [openThing.Title]) is not null)
                && AfterName(s, newly9) is { Length: > 1 } whenOfIt && SaysWhen(said) && (SaysWhen(whenOfIt) || HourSaid.IsMatch(whenOfIt)))
            {
                NoteMeant("an answer to what is asked: " + whenOfIt);
                if ((chinese ? OddNameZh : OddNameEn).IsMatch(openThing.Title) && openThing.Title.Contains(newly9, StringComparison.OrdinalIgnoreCase) && !(chinese ? OddNameZh : OddNameEn).IsMatch(newly9)) openThing.Title = newly9;   // 「叫人来修空调」 is asked about, and 「修空调」 is what it is called
                return chinese || Regex.IsMatch(whenOfIt, @"^(?:on|at|from)\b", Loose) ? whenOfIt : (SaysDay(whenOfIt) ? "on " : "at ") + whenOfIt;
            }

            // the thing whose day or hour is still asked for: "Move shopping with dan to 1 pm." is the answer to that question
            if (!adds && verb == "move" && named.Count == 0 && CurrentFrame is { Waiting: not "none" and not "title", Title.Length: > 1 } asked && s.IndexOf(asked.Title, StringComparison.OrdinalIgnoreCase) is >= 0 and var stands
                && Regex.Replace(s[(stands + asked.Title.Length)..], @"^\s*(?:to|until|by)\s+|^(?:的时间)?(?:改到|挪到|移到|推迟到|提前到|改成|改为|换到)", string.Empty, Loose).Trim(' ', '.', '。') is { Length: > 1 } answers && (SaysWhen(answers) || OneDay(answers) is not null || HourSaid.IsMatch(answers) || BareHourIn("at " + answers) is not null))
            {
                // 「放在合唱之前 6点」, asked for the hour of Monday, came back as "Saturday evening at 6" (2B, 12-28): a day nobody typed is not taken
                if (CurrentFrame is { Date: not null } && SaysDay(answers) && !SaysDay(said) && !CwDayWord.IsMatch(said) && IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(answers, today), today)) is [{ Start: { } onlyAt }]) answers = onlyAt;
                NoteMeant("an answer to what is asked: " + answers);
                // the value alone: "make it sunday" would change the card that was put down beside it
                // "landlord wants it sooner, 3rd": a day, and no hour (12-27: "at the 3rd" was asked whether it is morning)
                if (!SaysDay(answers) && !HourSaid.IsMatch(answers) && OneDay(answers) is { } theDay) return chinese ? DayText(theDay, false) : "on " + theDay.ToString("d MMMM", CultureInfo.InvariantCulture);
                return chinese || Regex.IsMatch(answers, @"^(?:on|at|from)\b", Loose) ? answers : (SaysDay(answers) ? "on " : "at ") + answers;
            }

            // "returned the book just now", and no such task is there: the program says so
            // 「先别弄，我问问晓晨」, "no leave it", while the day or the hour of it is asked: that question is dropped
            if ((verb is "drop" || verb is "delete" && named.Count == 0) && CurrentFrame is { Waiting: not "none", StagedIds.Count: 0, Title.Length: > 1 } openOne && s.Contains(openOne.Title, StringComparison.OrdinalIgnoreCase)) return chinese ? "算了" : "never mind";
            // "dinner with zara on saturday at 7, bring wine": the note is of what the same sentence puts down
            if (verb is "note" or "place" && named.Count == 0 && NwReader && _sayCount > 1 && _saysAll.Any(o => o != sentence && VerbOf(o.Trim().TrimEnd('.', '。'), chinese) is "add" or "task" && NewName(o.Trim().TrimEnd('.', '。'), chinese) is { Length: > 1 } own9 && s.Contains(own9, StringComparison.OrdinalIgnoreCase))) return s;
            if (!adds && verb is not ("plan" or "undo") && named.Count == 0) { if (_soft || NwReader && verb == "move" && ArUndated().Any(a => s.Contains(a.Name, StringComparison.OrdinalIgnoreCase)) || verb == "done" && MeantFinished.IsMatch(said) || verb == "delete" && NwReader && (AsksToDelete(said) || NwAllOf.IsMatch(s) || Regex.IsMatch(said, @"\bdel\w*|\bcanc\w*|\bremo\w*|\bscra\w*", Loose))) return s; return No("no such thing"); }
            // "eh later 6pm got dinner with Miro lah", written as a move of the lab report
            if (verb == "move" && named.Count == 1 && !SaidIn(said, named[0]) && MeantNewThing.IsMatch(said) && !ChangeAsked.IsMatch(said) && !told.Contains(MeantNewThing.Match(said).Value, StringComparison.OrdinalIgnoreCase)) return No("it is a new appointment");
            if ((!_soft || PutsDown(said) || MeantPutItIn.IsMatch(said)) && verb is "move" or "done" or "delete" && named.Count == 1 && !SaidIn(said, named[0]) && !Kindred(said, named[0]) && !WithoutVerb(named[0]) && !MeantLeans.IsMatch(said) && !MeantMoves.IsMatch(said) && HourSaid.IsMatch(said) && !ChangeAsked.IsMatch(said) && OwnWords(WithoutReason(said, chinese), chinese).Length >= (chinese ? 3 : 6) && !MeantOthers.IsMatch(said) && !PutsRight.IsMatch(said) && !Akin(named[0])) return No("it names something of its own");
            // 「往后挪一小时」, written with the hour it came to: how far is counted by the program
            if (verb == "move" && named.Count == 1 && !_cwRight && !NtCounted(s) && ShiftSaid(said) is not null && !HourSaid.IsMatch(said) && !SaysDay(said) && MeantShift.Match(said) is { Success: true } shift1 && !MeantShift.IsMatch(s) && !MeantItsEnd.IsMatch(s) && !(ChWrongWay.IsMatch(said) && IntentFrame.AllTimes(s).Count > 0))
                s = chinese ? $"把{named[0]}{shift1.Value}" : $"Move {named[0]} {shift1.Value}";
            // 「结束时间没变」, "finish time stays put", behind a move of its start: the reading says the end the thing has, or had before that change, and the words say that it stays.
            // Nothing of that needs saying, and the hour that was typed for the other sentence does not take its place ("bumped to half one but it still finishes the same time" ended at 1:30, 12-27)
            if (order && verb == "move" && named.Count == 1 && MeantItsEnd.IsMatch(s) && MeantEndStays.IsMatch(said) && !SaysDay(s) && IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(s, today), today)) is [var endsAt]
                && lines.Where(l => l.End is not null && l.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase)).Select(l => l.End!.Value.ToString("HH:mm", CultureInfo.InvariantCulture))
                    .Concat(_lastAtOnce is { } moved0 && _turnNo - moved0.Turn <= 3 && BareName(moved0.Title).Equals(named[0], StringComparison.OrdinalIgnoreCase) ? Regex.Matches(moved0.Was, @"\d{1,2}:\d{2}").Select(m => m.Value).TakeLast(1) : [])
                    .Any(e => SameClock(endsAt.Start, e)))
            {
                NoteMeant("the end stays: " + s);
                // 「小组会三点半开始」, and then 「结束时间照旧」: the student's own change of a moment ago had moved its end along, and that end is put right (12-27)
                if (NwReader && _lastAtOnce is { } own1 && _turnNo - own1.Turn <= 1 && BareName(own1.Title).Equals(named[0], StringComparison.OrdinalIgnoreCase) && Regex.Matches(own1.Was, @"\d{1,2}:\d{2}").Select(m => m.Value).LastOrDefault() is { } hadEnd && SameClock(endsAt.Start, hadEnd)
                    && !lines.Any(l => l.End is not null && l.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase) && SameClock(endsAt.Start, l.End!.Value.ToString("HH:mm", CultureInfo.InvariantCulture)))) _endPutRight = _turnNo;
                else _onlyShown = true;   // "stays" orders no change: it is shown, and a change of the same thing that still waits is not written with it
                return s;
            }

            // two sentences of one reading about one thing, and this one says the end the thing has: "also meet at 6 not 7" was read "Move Netball to 6" and "Make Netball end at 10", its end
            // as it stands. That needs no saying by the student, and the hour of the other sentence does not take its place ("Make Netball end at 6", 12-27). Where the end is the one of a
            // change that still waits, the whole is shown: what waits was never confirmed
            if (order && verb == "move" && named.Count == 1 && MeantItsEnd.IsMatch(s) && !SaysDay(s) && _sayCount > 1 && _saysAll.Any(o => o != sentence && o.Contains(named[0], StringComparison.OrdinalIgnoreCase))
                && lines.Where(l => l.End is not null && l.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase) && HourIsSaid(s.Replace(named[0], " ", StringComparison.OrdinalIgnoreCase), l.End!.Value)).ToList() is { Count: > 0 } sameEnd)
            {
                NoteMeant("the end stays: " + s);
                if (sameEnd.All(l => l.Card)) _onlyShown = true;
                return s;
            }

            var after = _changeWhen is not null || CurrentFrame is { } open && (open.Waiting != "none" || PendingStaged(open).Count > 0) || _lastAtOnce is { } made && _turnNo - made.Turn <= 2 || named.Any(n => before.Count > 0 && before[^1].Answer.Contains(n, StringComparison.OrdinalIgnoreCase));
            // 「周四买也行」, of the shoes that were talked of one sentence before
            after |= _leanedOn is { } lean9 && lean9.Turn < _turnNo && _turnNo - lean9.Turn <= 2 && named.Any(n => n.Equals(lean9.Name, StringComparison.OrdinalIgnoreCase));
            var value = SaysWhen(said) || HourSaid.IsMatch(said) || BareHourIn(said) is not null || ShiftSaid(said) is not null || Regex.IsMatch(said, @"\d|[一二两三四五六七八九十半]") || SameDaySaid(said) && before.Count > 0 && MeantWeekOn.IsMatch(before[^1].Said) || ChEndStays.IsMatch(said);
            // "and the gym to the same day": the day that was just told
            var toItsDay = (MeantItsDay.IsMatch(said) || MeantPutThere.IsMatch(said)) && before.Count > 0 && ImageEvents.DatesIn(s, today) is [var dayOfIt] && this.OnThatDay(before[^1].Answer, dayOfIt.Date);
            value |= toItsDay;
            var fits = verb switch
            {
                "move" => MeantMoves.IsMatch(said) || after && value,
                "delete" or "drop" => MeantDrops.IsMatch(said),
                "done" => MeantFinished.IsMatch(said),
                "undo" => MeantTakesBack.IsMatch(said) || MeantDrops.IsMatch(said),
                // 「给它起个名字」, written with 「<新名字>」 for a name: none was given
                "rename" => MeantCalls.IsMatch(said) && Regex.Match(s, chinese ? "的(?:名字|标题)改(?:成|为|叫)(?<n>.+)$" : @"\bto\s+(?<n>.+)$", Loose) is { Success: true } newly
                    && !Regex.IsMatch(newly.Groups["n"].Value, "[<>＜＞]|新名字|new\\s+name", Loose) && WordsOf(newly.Groups["n"].Value, chinese).Any(w => (said + "\n" + told).Contains(w, StringComparison.OrdinalIgnoreCase)),
                "plan" => MeantPlanAsked.IsMatch(said) || _turnNo - _planMadeAt <= 3,   // "i need to study for the quiz" asks for no plan
                "place" => PlaceIn(s, chinese) is { Length: > 1 } place && (!MeantANote.IsMatch(said) || MeantLikePlace.IsMatch(place)) && !Regex.IsMatch(place, @"\d{1,2}:\d{2}|\d\s*(?:am|pm|点)|(?:mon|tues|wednes|thurs|fri|satur|sun)day|[周星期][一二三四五六日天]", RegexOptions.IgnoreCase) && WordsOf(place, chinese).Any(w => (said + "\n" + told).Contains(w, StringComparison.OrdinalIgnoreCase)),
                _ => true,
            };
            // "tomorrow 7 group meeting", while a card of another thing waits: "ABC123 group discussion", which nobody spoke of, is not what is meant (12-29)
            if (verb == "move" && fits && !MeantMoves.IsMatch(said) && named.Count == 1 && !told.Contains(FrameMessages.Shown(named[0]), StringComparison.OrdinalIgnoreCase) && said.Length <= 40 && !AsksByForm(said) && !said.TrimEnd().EndsWith('?') && !said.TrimEnd().EndsWith('？')
                && !PutsRight.IsMatch(said) && !CannotThen.IsMatch(said) && !SaysChange(said)
                && (BareHourIn(said) is not null || HourSaid.IsMatch(said)) && OwnTitle(said, !chinese) is { Length: > 1 } newName && ImageEvents.DatesIn(IntentFrame.WithMonth(RelativeDates.SpelledOut(said, today), today), today) is [var sbOnDay]
                && !(chinese ? OddNameZh : OddNameEn).IsMatch(newName) && SbNewBeside(newName, named, sbOnDay.Date.Date, lines) && (Evident(named[0]) ? !chinese && SbAnother(newName, named[0]) : !Akin(named[0])))
            {
                NoteMeant("a day, an hour and a name of its own, and nobody spoke of the other: something new");
                _oneMoreAt = _turnNo;
                return SbAdds.IsMatch(said) ? said : (chinese ? "加" : "Add ") + said.TrimEnd('。', '.', '!', '！', ' ');
            }

            if (verb == "move" && !fits && value && named.Count == 1 && (PutsRight.IsMatch(said) || CannotThen.IsMatch(said))) (fits, _onlyShown) = (true, _onlyShown || !Spoken(named[0]) || CannotThen.IsMatch(said));
            // "finish tuesdays group meeting at half 4": to end or to begin a thing at an hour is an order in itself (12-27)
            if (verb == "move" && !fits && value && named.Count == 1 && NwReader && NwEndsAt.IsMatch(said) && (Evident(named[0]) || Akin(named[0]))) fits = true;
            if (_seSure == _sentenceFrom && _seSure > 0 || _seIds.ContainsKey(SeKey(sentence))) fits = true;   // Series.cs
            // "choir this week is sunday not friday", "table tennis on thurs this week not weds": what is denied is the day it stands on (12-27)
            if (verb == "move" && !fits && value && named.Count == 1 && NwReader && (Evident(named[0]) || Akin(named[0])) && NwDenies(said, named[0], lines)) fits = true;
            if (verb == "move" && !fits && value && named.Count == 1 && _ofWhole is not null && (Evident(named[0]) || Akin(named[0]))) (fits, _onlyShown) = (true, !(MeantFactNow.IsMatch(_ofWhole) && !MeantOthers.IsMatch(said) && MeantNamedLoosely(said)) && !(NwReader && MeantThingTo.IsMatch(said) && Evident(named[0]) && Against(_ofWhole) is null));   // "gym to june 14 and movies to next monday"
            if (verb == "move" && !fits && named.Any(Spoken) && (MeantStates.IsMatch(said) || MeantCorrects.IsMatch(said) || MinutesSaid(said) is not null && MeantLong.IsMatch(s))) fits = true;
            if (verb == "move" && !fits && value && named.Count == 1 && wide.Contains(FrameMessages.Shown(named[0]), StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(said, @"还是|那就|要不|\b(?:keep|let['’]?s|rather|still|back)\b", Loose)) fits = true;
            if (verb == "move" && !fits && value && named.Count == 1 && SaidWhole(said, named[0]) && said.Length <= named[0].Length + (chinese ? 8 : 14) && !AsksByForm(said) && !said.EndsWith('?') && !said.EndsWith('？')) fits = true;
            if (verb == "move" && !fits && value && named.Count == 1 && Clause.Split(said).Select(c => c.Trim()).Any(c => SaidWhole(c, named[0]) && (HourSaid.IsMatch(c) || IntentFrame.AllTimes(c).Count > 0 || SaysDay(c)) && c.Length <= named[0].Length + (chinese ? 10 : 20) && !AsksByForm(c))) fits = true;   // "And tutoring Clara 15:00 then, oh and …"
            if (verb == "move" && !fits && MeantSwaps.IsMatch(said)) fits = true;
            if (verb == "move" && !fits && toItsDay && named.Count == 1 && MeantThingTo.IsMatch(said) && Spoken(named[0])) fits = true;
            // a second look: a day alone moves what was talked of ("how about wednesday"); "meeting tomorrow", said of nothing before it, is something new
            // only the thing and a day; whatever else is said with it ("goes to thurs", "is bad for"), the reading is shown
            if (!fits && _soft && verb == "move" && !named.All(n => told.Contains(n, StringComparison.OrdinalIgnoreCase)) && !(value && named.Count == 1 && Spoken(named[0]) && (MeantPutsRight.IsMatch(said) || MeantPutThere.IsMatch(said))) && !(value && named.Count == 1 && OwnTitle(said, !chinese) is { Length: > 1 } wholeName && wholeName.Length > named[0].Length + 1 && LooselyCalled(wholeName, [named[0]]) is null))
            {
                if (SaysDay(said) && said.Length <= 40 && !AsksByForm(said) && !said.TrimEnd().EndsWith('?') && OwnTitle(said, !chinese) is { Length: > 1 } ownName && ImageEvents.DatesIn(IntentFrame.WithMonth(RelativeDates.SpelledOut(said, today), today), today) is [var newDay])
                {
                    // 「实习周五要七点半到」, 「我爸说周日才能到」: what is left of the sentence beside the day is no name for something new (「实习要到」). It says something of the thing
                    // the reading names, and the reading is shown as it is (12-27: both were put down as new things with these names)
                    if (!(chinese ? OddNameZh : OddNameEn).IsMatch(ownName) && BareHourIn(said) is null && !HourSaid.IsMatch(said)) return chinese ? $"加{ownName}，{newDay.Text}" : $"Add {ownName} on {DayText(newDay.Date, true)}";
                    if (!(chinese ? OddNameZh : OddNameEn).IsMatch(ownName) && SbNewBeside(ownName, named, newDay.Date.Date, lines))
                    {
                        NoteMeant("a day, an hour and a name of its own: something new");
                        return SbAdds.IsMatch(said) ? said : (chinese ? "加" : "Add ") + said.TrimEnd('。', '.', '!', '！', ' ');
                    }

                    NoteMeant("no name for something new, the reading is shown: " + ownName);
                    fits = true;
                }
                else if (!ForShow("nothing said orders it")) return No("nothing said orders it");
            }

            // the words order nothing the program knows, but the thing was spoken of and the new day or hour was said: shown with its button, and thrown away no more (12-26, a third of the wrong answers to talks nobody had seen)
            if (!fits && (!_soft || (ReadsBeside ?? TrainedReader)) && (verb == "move" && value && named.Any(n => (before.Count > 0 ? Spoken(n) : SaidIn(said, n) || AtItsHour(n)) || told.Contains(FrameMessages.Shown(n), StringComparison.OrdinalIgnoreCase)) || verb is "place" && named.Any(Spoken) || verb is "undo" && _lastAtOnce is { } undone && _turnNo - undone.Turn <= 2)) (fits, _onlyShown) = (true, !(verb == "move" && MeantFactNow.IsMatch(_ofWhole ?? said) && !MeantOthers.IsMatch(said) && MeantNamedLoosely(said)));
            // two orders the program wrote out itself, and 「阿杰来不了，就阿明那个」: the card goes (EverydayMore.cs)
            if (!fits && verb == "drop" && NwReader && (_seOwn == _sentenceFrom || EvTheOther.IsMatch(said) && TcLetsGo(s, said, lines))) fits = true;
            if (!fits && verb is "drop" or "delete" && MeantFallsThrough.IsMatch(said) && before.Count > 0 && lines.FirstOrDefault(l => l.Card && s.Contains(l.Name, StringComparison.OrdinalIgnoreCase)) is { } falls) return chinese ? $"{falls.Name}不要了" : $"drop {falls.Name}";
            if (!fits && verb is "drop" or "delete" && MeantPutOff.IsMatch(said) && before.Count > 0 && lines.LastOrDefault(l => l.Card) is { } putOff && s.Contains(putOff.Name, StringComparison.OrdinalIgnoreCase)) { NoteMeant("put off, no day said: " + putOff.Name); return chinese ? "算了" : "never mind"; }
            if (!fits && (verb == "weekly" || Regex.IsMatch(s, @"每周一次|每个?星期一次|\bweekly\b|\bevery\s+week\b", Loose)) && Regex.IsMatch(said, @"每周|每个?星期|每个?礼拜|\bevery\s+week\b|\bweekly\b", Loose)) fits = true;
            // "leo bailed", 「周日的班我请到假了」, "gym closed this thu", read as a deletion: why a thing falls through is said in any words, and no list has them (12-27: of the 111
            // deletions in 20 sets nobody had seen, 14 were left to a model). A deletion writes nothing: the program names the entry and says where it is deleted. So the reading is believed
            // where the thing is in the calendar and still to come. Of what is over nobody says that it is off ("i think i messed up the interview" is talk)
            if (!fits && TcLetsGo(s, said, lines)) { NoteMeant("a card that waits goes: heard with no doubt"); fits = true; }
            if (!fits && verb == "delete" && DeletesWhatIsToCome(s, lines)) { NoteMeant("a deletion of what is still to come: it writes nothing"); fits = true; }
            if (!fits && !(_soft && verb is "move" or "place" or "rename" or "done" or "delete" or "drop" or "weekly" or "note")) { if (!ForShow("nothing said orders it")) return No("nothing said orders it"); }   // a deletion is never done by the program: it names the entry and says where
            // "no i should go, my tooth still hurts", read as adding the dentist who stands there: the older rules know what is meant
            if (adds && named.Count == 1 && !SaysWhen(said) && !HourSaid.IsMatch(said) && !MeantOneMore.IsMatch(said) && !PutsDown(said) && !MeantTimeKept.IsMatch(said) && lines.Any(l => !l.Card && l.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase))) return named[0] is var stands1 && (HasHour(s) || Regex.IsMatch(NewName(s, chinese) ?? string.Empty, chinese ? "^(?:做|写|弄|准备|复习|赶|看)" : @"^(?:work(?:ing)?\s+on|do|finish|write|study|revise|prepare|time\s+for)\b", Loose) && !(NewName(s, chinese) ?? string.Empty).Equals(stands1, StringComparison.OrdinalIgnoreCase)) ? s : (_isThere = true) ? No("it is there already") : null;
            // 「老板让我提前半小时到」: the start alone moves
            if (verb == "move" && named.Count == 1 && MeantArrives.IsMatch(said) && !MeantEndToo.IsMatch(_ofWhole ?? said) && !Regex.IsMatch(s, @"\bthe\s+(?:mon|tues|wednes|thurs|fri|satur|sun)day\s", Loose) && Regex.Match(s, chinese ? @"(?:提前|提早)\s*(?<a>[\d一两二三四五六七八九十半]+\s*个?\s*半?\s*(?:分钟?|小时|钟头|刻钟))$" : @"\b(?<a>(?:\d{1,3}|an?|half\s+an)\s+(?:minutes?|mins?|hours?))\s+earlier$", RegexOptions.IgnoreCase) is { Success: true } sooner1
                && lines.Any(l => l.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase) && l.Start is not null) && !Gate.Pending().Any(p => EndGuessed(p.Payload) && p.Changes.Any(c => Field(c.Payload, "title") is { } t0 && PlannerTools.SplitPlace(t0).Title.Trim().Equals(named[0], StringComparison.OrdinalIgnoreCase)))) { NoteMeant("its start alone: " + named[0]); return chinese ? $"{named[0]}提前{sooner1.Groups["a"].Value}开始，结束不变" : $"Start {named[0]} {sooner1.Groups["a"].Value} earlier and keep the end"; }
            // "its my cousins wedding, i have to give a speech": told, and nothing to put down
            var ofDay0 = _soft && SpActs.IsMatch(said) && !AsksByForm(said) || before.Count > 0 && (_dayBefore is var (_, dayAt0) && _turnNo - dayAt0 <= 1 || _listedTurn >= _turnNo - 1 && _listedTurn > 0) && !AsksByForm(said) && !MeantOthers.IsMatch(said) && NewName(s, chinese) is { Length: > 1 } newThing0 && (WordsOf(newThing0, chinese).Any(w => said.Contains(w, StringComparison.OrdinalIgnoreCase)) || Regex.IsMatch(said, "空|free|clear", Loose));   // 「把招聘会放那儿」, 「那一整天看实验手册」
            // 「驾照考完马上回来补觉 一个半钟头」: the trained reader knows a remark from something to put down, and with its day and its hour it is a card that waits (12-27)
            if (adds && !ofDay0 && !(NwReader && Regex.IsMatch(s, @"^(?:Add\s+a\s+task\b|加个任务)", Loose) && FwPlainToDo(said, NewName(s, chinese))) && !(NwReader && (HasHour(s) && AkDaysOf(s).Count > 0 || (verb == "task" || HasHour(s) || AkDaysOf(s).Count > 0 || SaysDay(s) || NwFromNow.IsMatch(s) || Regex.IsMatch(s, @"\bweekend\b|周末", Loose)))) && !Follows() && !(NwReader && MinutesSaid(said) is not null && said.Length <= 60 && FwLong.IsMatch(s) && before.Count > 0) && !(MeantOnTheWay.IsMatch(said) && NewName(s, chinese) is { Length: > 1 } byTheWay && WordsOf(byTheWay, chinese).Any(w => said.Contains(w, StringComparison.OrdinalIgnoreCase))) && !(before.Count > 0 && MeantDayBefore.IsMatch(said)) && !MeantWantsIt.IsMatch(said) && !MeantTimeOpen.IsMatch(said) && !Regex.IsMatch(said, @"每|\b(?:every|weekly|daily)\b", Loose) && !SaysWhen(said) && !HourSaid.IsMatch(said) && ShiftSaid(said) is null && !PutsDown(said) && !(CurrentFrame is { Waiting: not "none" }) && !MeantWants.IsMatch(said) && BareHourIn(said) is null && !Regex.IsMatch(said, @"\d")
                && !MeantNewOne.IsMatch(said) && !(NewName(s, chinese) is { Length: > 1 } parted9 && SaidParted(said, parted9)) && !(_soft && MeantStretch.IsMatch(said) && NewName(s, chinese) is { Length: > 1 } ofStretch && WordsOf(ofStretch, chinese).Any(w => said.Contains(w, StringComparison.OrdinalIgnoreCase))) && !MeantPutIn.IsMatch(said) && !MeantAlsoDo.IsMatch(said) && !(before.Count > 0 && MeantAddedTo.IsMatch(said) && NewName(s, chinese) is { Length: > 1 } addedTo && WordsOf(addedTo, chinese).Any(w => said.Contains(w, StringComparison.OrdinalIgnoreCase))) && !(MeantPartOfDay.IsMatch(said) && (_soft || MeantArranged.IsMatch(said) || MeantGoesTo.IsMatch(said))) && !(_soft && MinutesSaid(said) is not null))
            {
                _onlyTold = true;
                return No("told, not asked for");
            }

            // "i need 2 hours for the lab report": a task has no length, and when it is to be worked on is asked
            if (verb == "move" && named.Count == 1 && MeantLong.IsMatch(s) && lines.Any(MeantTaskLine) && lines.Where(l => l.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } called1 && called1.All(MeantTaskLine)) return No("a task has no length");
            // "same journey so it gets in later by the same amount yeah", read as "2 hours 30 minutes later": how much was never said
            if (verb == "move" && ShiftSaid(s) is { } byHours && byHours.Time != TimeSpan.Zero && MeantShift.IsMatch(s) && !MeantAnyNumber.IsMatch(said) && !_talkSoFar.Where(x => _turnNo - x.Turn <= 2).Any(x => MinutesSaid(x.Said)?.Duration() == byHours.Time.Duration() || ShiftSaid(x.Said)?.Time.Duration() == byHours.Time.Duration())) return No("a shift nobody said");
            // 「可以改成九点吗」 read as a length: no length was said
            if (verb == "move" && MeantLong.IsMatch(s) && !MeantSpan.IsMatch(said)) return No("a length nobody said");
            // "no, two days later" counts from where the thing stood before the change just made: the words themselves say so
            if (verb == "move" && _lastAtOnce is { } shifted && _turnNo - shifted.Turn <= 1 && ShiftSaid(said) is not null && MeantNoFirst.IsMatch(said) && !HasHour(s) && !_cwRight) return No("a change taken back and made again");
            // it says everything itself: its day, its hour or its last day, and what it is. The rules have read such sentences for a long time, with who comes along and all (12-26)
            if (adds && !_soft && (!NwReader) && !MeantOnlyThat.IsMatch(said) && !(MeantCancels.IsMatch(said) && (MeantAsTask.IsMatch(said) || MeantDuty.IsMatch(said))) && !MeantLeans.IsMatch(said) && StandsAlone(said, chinese) && !MeantFuller(NewName(s, chinese), OwnTitle(said, !chinese), said, chinese) && (NewName(s, chinese) is not { Length: > 1 } itsName || WordsOf(itsName, chinese).Any(w => said.Contains(w, StringComparison.OrdinalIgnoreCase)))) { _asSaid = true; return No("it says everything itself"); }
            // something new is called what this sentence calls it, or what was spoken of
            if (adds && timeFor is null && NewName(s, chinese) is { Length: > 1 } called)
            {
                var ownName = (!NwReader) && lines.Any(l => l.Name.Equals(called, StringComparison.OrdinalIgnoreCase)) && !SaidIn(said, called) && !ChangeAsked.IsMatch(said) && !MeantOneMore.IsMatch(said) && OwnTitle(said, !chinese) is { } saidSo && saidSo.Length >= (chinese ? 4 : 8) && saidSo.Length <= 40
                    && Regex.IsMatch(saidSo, chinese ? "[带陪接送请和跟找给](?:他|她|它|他们|她们)[^，,]*(?:去|吃|看|打|见|聊|喝|逛|买|学|玩|跑|回|拿)|^(?:去|吃|看|打|见|聊|喝|逛|买|学|玩|跑)" : @"^(?:take|meet|pick|have|get|go|visit|buy|cook|eat|watch|call|bring|show|help|see)\b", Loose) ? saidSo : null;
                if (ownName is null && (named.Any(n => n.Equals(called, StringComparison.OrdinalIgnoreCase)) || lines.Any(l => l.Card && Alike(l.Name, called))) && !SaidIn(said, called) && !MeantLeans.IsMatch(said) && OwnTitle(said, !chinese).Length > (chinese ? 1 : 3) && !OnlyAgain(said, chinese) && !FbAgain.IsMatch(said) && !(CurrentFrame is { } waits && waits.Title.Equals(called, StringComparison.OrdinalIgnoreCase))) { if (!(NwReader && NwCalled(called, said)) && !ForShow("the sentence has a name of its own")) return No("the sentence has a name of its own"); }
                if (ownName is not null)
                {
                    NoteMeant("its name as it was said: " + ownName);
                    s = s.Replace(called, ownName, StringComparison.OrdinalIgnoreCase);
                    called = ownName;
                }

                // 「八点叫醒我」 is 起床, "wake me at 8" is "wake up"
                if (!(FreeName.IsMatch(called) && FreeSaid.IsMatch(said)) && !WordsOf(called, chinese).Any(w => (said + "\n" + told).Contains(w, StringComparison.OrdinalIgnoreCase) || !chinese && MeantEnding.Replace(w, string.Empty) is { Length: > 3 } stem && Regex.IsMatch(said + "\n" + told, @"\b" + Regex.Escape(stem), Loose)) && !(chinese && (called.Where(SearchTerms.IsCjk).All(ch => said.Contains(ch)) || called.Count(ch => SearchTerms.IsCjk(ch) && ch is not ('和' or '跟' or '与' or '去')) is > 1 and var many9 && called.Count(ch => SearchTerms.IsCjk(ch) && said.Contains(ch)) * 2 >= many9)
                    && !(MeantPutItIn.IsMatch(said) && _leanedOn is { } lean8 && _turnNo - lean8.Turn <= 2 && called.Equals(lean8.Name, StringComparison.OrdinalIgnoreCase))) && !(MeantWake.IsMatch(said) && MeantWake.IsMatch(called)) && !(NwReader && (NwHeard(called, said) || _seOwn == _sentenceFrom && EvOwnName.IsMatch(called)))) { if (!ForShow("nobody said " + called)) return No("nobody said " + called); }
                if (Regex.IsMatch(called, @"\.(?:pdf|docx?|pptx?|xlsx?|txt|md|png|jpe?g)$", RegexOptions.IgnoreCase)) return No("a file is no name");
                // 「加还水电费」 for 「1月4号要交宿舍水电费」 (4B, 12-26)
                var heard = said + "\n" + string.Join("\n", before.Select(b => b.Said));
                called = names.Where(n => n.Length > 1 && called.Contains(n, StringComparison.OrdinalIgnoreCase)).Aggregate(called, (t, n) => t.Replace(n, string.Empty, StringComparison.OrdinalIgnoreCase));   // 「写实验三报告」: what is done with a thing that is there
                // 「把数据发给组长」 for 「组长让我周四把数据发他」, "watch the match" for "theyre showing the match": most of it was said, and no name of somebody nobody spoke of
                var theirChars = MeantPlainWord.Replace(called, string.Empty).Where(ch => SearchTerms.IsCjk(ch) && "给把了的得在到用帮让她他它我".IndexOf(ch) < 0).ToList();
                var ownName9 = NwReader && _seOwn == _sentenceFrom && EvOwnName.IsMatch(called);   // "be there early", 「提前到场」: the program calls it so (EverydayMore.cs)
                if (chinese && !ownName9 && !told.Contains(called, StringComparison.Ordinal) && !(NwReader && (NwWorkOn.IsMatch(called) && NwCalled(NwWorkOn.Replace(called, string.Empty), said) || NwOnlyWork.IsMatch(called) && names.Any(n => n.Length > 1 && s.Contains(n, StringComparison.OrdinalIgnoreCase) && NwCalled(n, said)))) && theirChars.Count(ch => !heard.Contains(ch) && !told.Contains(ch)) * 2 > theirChars.Count && !(FreeName.IsMatch(called) && FreeSaid.IsMatch(said)) && !(MeantWakeName.IsMatch(called) && MeantWakes.IsMatch(said))) { if (!ForShow("not called so by anybody: " + called)) return No("not called so by anybody: " + called); }
                var theirWords = Regex.Matches(called, "[A-Za-z]{4,}").Select(m => m.Value).Where(w => !MeantPlainWord.IsMatch(w)).ToList();
                var unheard = theirWords.Where(w => !heard.Contains(w[..4], StringComparison.OrdinalIgnoreCase) && !told.Contains(w, StringComparison.OrdinalIgnoreCase)).ToList();
                if (!chinese && !ownName9 && !(NwReader && NwHeard(called, said)) && (unheard.Count * 2 > theirWords.Count || unheard.Any(w => char.IsUpper(w[0]) && called.IndexOf(w, StringComparison.Ordinal) > 0)) && !(FreeName.IsMatch(called) && FreeSaid.IsMatch(said)) && !(MeantWakeName.IsMatch(called) && MeantWakes.IsMatch(said))) { if (!ForShow("not called so by anybody: " + called)) return No("not called so by anybody: " + called); }
            }
        }

        // days: only those that were said, or that belong to the thing itself
        var its = lines.Where(l => l.Name.Length > 0 && named.Any(n => n.Equals(l.Name, StringComparison.OrdinalIgnoreCase))).ToList();
        // "lunch with Mei 12:30" is no 12 May: a name is no day
        var held = named.Concat(names).Where(n => n.Length > 2 && !n.Any(char.IsAsciiDigit)).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(n => n.Length).Take(40).ToList();
        string Masked(string text) { for (var i = 0; i < held.Count; i++) text = text.Replace(held[i], ((char)('\uE000' + i)).ToString(), StringComparison.OrdinalIgnoreCase); return text; }
        string Shown(string text) => Regex.Replace(text, "[\\uE000-\\uE0FF]", m => held[m.Value[0] - '\uE000']);
        List<DateTime> DaysOf(string text) => ImageEvents.DatesIn(IntentFrame.WithMonth(RelativeDates.SpelledOut(Holidays.Dated(text, today), today), today), today).Select(d => d.Date.Date).Distinct().ToList();
        // 「后天要更新简历，24号要上传作业」, "next fri is bad for my spanish class, make it the 11th": with both in one text only one of the two was read, and the right reading was "corrected" with it (12-26)
        List<DateTime> DaysIn(string text) => Masked(text) is var masked && (chinese ? SpCutZh : SpCutEn).Split(masked).Where(p => p.Trim().Length > 2).ToList() is { Count: > 1 } clauses ? [.. DaysOf(masked).Concat(clauses.SelectMany(DaysOf)).Distinct()] : DaysOf(masked);
        string WithDay(string text, DateTime old, DateTime now)
        {
            var spelled = IntentFrame.WithMonth(RelativeDates.SpelledOut(Masked(text), today), today);
            var was = ImageEvents.DatesIn(spelled, today).FirstOrDefault(d => d.Date.Date == old);
            var at = was.Text is { Length: > 0 } ? spelled.IndexOf(was.Text, StringComparison.OrdinalIgnoreCase) : -1;
            return at < 0 ? text : Shown(spelled.Remove(at, was.Text.Length).Insert(at, DayText(now, !chinese)));
        }

        // "Ken says he has class until 5.15 so make it half past": the class is the reason
        if (order && !adds && verb is not ("rename" or "weekly" or "note") && named.Count == 1 && WordsOf(named[0], chinese).Count(w => w.Length > 1 && said.Contains(w, StringComparison.OrdinalIgnoreCase)) < 2 && NamesOtherKind(MeantReason.Match(said) is { Success: true } so ? so.Groups["o"].Value : said, named[0])) return No("another kind of thing was named");
        if (order && MeantNoPlace.IsMatch(PlaceIn(s, chinese))) return No("no place was named");
        // "I've got exercise 3 in the morning, two hours": the number of "Coding exercise 3" is no hour (12-28)
        var typed = MeantDaysOff.Replace(Respelled.Of(LocalEnglish.Plainly(LocalMalay.Plainly(chinese ? said : NoNumbers(said, names.Concat(named)), names), names), names), "${d}day");
        var typedDays = DaysIn(typed);
        if (_ofWhole is not null && typedDays.Count > 0) _dayOfNext = typedDays.Count == 1 ? typedDays[0] : null;
        if (!order && !_soft && LostWord(said, s, chinese) is { } itsWord)
        {
            NoteMeant($"as typed, \"{itsWord}\" is not in: {s}");
            return MeantLead.Replace(said, string.Empty).Trim();
        }

        // 「在哪」 of the dentist, written as 「看牙医是什么时候」
        if (!order && named.Count == 1 && MeantAsksWhere.IsMatch(said) && !MeantAsksWhere.IsMatch(s) && !(NwReader && (_sayCount > 1 && _saysAll.Any(o => MeantAsksWhere.IsMatch(o)) || NwRange.IsMatch(s)))) s = chinese ? $"{named[0]}在哪？" : $"Where is {named[0]}?";
        // "can you push it back by an hour?" after the first thing on Monday was told, with yoga on Monday and on Friday: the one that was told
        if (order && verb is "move" && named.Count == 1 && typedDays.Count == 0 && !SaidIn(said, named[0]) && before.Count > 0 && DaysIn(s).Count == 0
            && lines.Where(l => l.Day is not null && !l.Card && l.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase)).Select(l => l.Day!.Value).Distinct().ToList() is { Count: > 1 } itsDays
            && itsDays.Where(d => before[^1].Answer.Contains(DayText(d, !chinese), StringComparison.OrdinalIgnoreCase) || DaysIn(before[^1].Answer).Contains(d)).ToList() is [var toldDay])
        {
            s = chinese ? s.Replace(named[0], DayText(toldDay, false) + "的" + named[0], StringComparison.Ordinal) : s.Replace(named[0], named[0] + " on " + DayText(toldDay, true), StringComparison.OrdinalIgnoreCase);
            NoteMeant("which one: " + s);
        }

        // "is the final on 6 January?" written as "When is the final?": yes or no is asked
        if (!order && named.Count == 1 && typedDays is [var askedDay] && MeantYesNo.IsMatch(said) && MeantWhenOnly.IsMatch(s)) s = chinese ? $"{named[0]}是{DayText(askedDay, false)}吗？" : $"Is {named[0]} on {DayText(askedDay, true)}?";
        if (order && named.Count == 1 && verb is "move" or "delete" or "drop" or "done" or "place" or "rename" && !MeantLeans.IsMatch(said) && !SaysDay(said) && !HourSaid.IsMatch(said) && BareHourIn(said) is null && !SaidWhole(said, named[0])
            && !_soft && _ftSwapped != _sentenceFrom && SharedWith(said, named[0], chinese) is { Length: > 1 } shared && lines.Where(l => !(verb == "move" && HasHour(s) && MeantTaskLine(l) && !its0().Any(MeantTaskLine))).Select(l => l.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count(n => shared.Split(' ').All(w => n.Contains(w, StringComparison.OrdinalIgnoreCase))) > 1) return No("two of that name: " + shared);
        // 「把讲座改到下午四点」, and two lectures stand there: the hour is where it goes, and tells nothing of which one it is (12-29, OwnQuestions.cs)
        if (order && named.Count == 1 && verb is "move" && OqEither(named[0], said, chinese, lines.Where(l => !(HasHour(s) && MeantTaskLine(l) && !its0().Any(MeantTaskLine))).Select(l => l.Name))) return No("two of that name, and only where it goes was said");
        if (order && verb is "delete" or "drop" or "done" && named.Count == 1 && typedDays is [var weekday] && Regex.IsMatch(typed, @"\b(?:mon|tues|wednes|thurs|fri|satur|sun)day\b|(?:周|星期|礼拜)[一二三四五六日天]", RegexOptions.IgnoreCase) && !lines.Any(l => l.Day == weekday && l.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase))
            && lines.Where(l => l.Day is { } d0 && d0.DayOfWeek == weekday.DayOfWeek && l.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase)).Select(l => l.Day!.Value).Distinct().ToList() is [var theirs])
        {
            typedDays = [theirs];
            if (DaysIn(s) is [var said0] && said0 != theirs) s = WithDay(s, said0, theirs);
        }

        if (typedDays is [var from, var until] && until > from && (until - from).TotalDays <= 31 && Regex.IsMatch(said, @"[到至~～]|\b(?:to|till|until|through|thru)\b|[-–—]", RegexOptions.IgnoreCase))
            typedDays = Enumerable.Range(0, (int)(until - from).TotalDays + 1).Select(i => from.AddDays(i)).ToList();
        var saidDays = before.SelectMany(b => DaysIn(b.Said)).Distinct().ToList();
        var spokenDays = lines.Where(l => l.Day is not null && l.Name.Length > 1 && SaidIn(said, l.Name)).Select(l => l.Day!.Value);   // 「小组会前一天晚上」
        var known = typedDays.Concat(saidDays).Concat(spokenDays).Concat(before.SelectMany(b => b.Answer.Split('\n').SelectMany(DaysIn))).Concat(its.Where(l => l.Day is not null).Select(l => l.Day!.Value)).ToHashSet();
        // "sundays off!!", then "brunch then. 11": the next Sunday
        foreach (Match every in Regex.Matches(string.Join("\n", before.Select(b => b.Said).Append(said)), @"\b(?<d>mon|tues|wednes|thurs|fri|satur|sun)days\b", Loose))
            known.Add(Enumerable.Range(0, 7).Select(i => today.AddDays(i)).First(d => d.DayOfWeek.ToString().StartsWith(every.Groups["d"].Value, StringComparison.OrdinalIgnoreCase)));
        // "can we do it next week?", then "same day same time"
        if (SameDaySaid(said) && before.Count > 0 && MeantWeekOn.IsMatch(before[^1].Said)) foreach (var l in its.Where(l => l.Day is not null)) known.Add(l.Day!.Value.AddDays(7));
        // 「周四值班跟小林换了」, written as a move to Friday, where another shift of that name stands: nobody said Friday (it was written at once, 12-27)
        if (verb == "move" && named.Count == 1 && its.Where(l => l.Day is not null).Select(l => l.Day!.Value.Date).Distinct().Count() > 1 && AfterName(s, named[0]) is { Length: > 1 } behindName && Regex.Match(behindName, @"^(?:.*?\s)?to\s+(?<t>.+)$|(?:[改挪移调换]|推迟|提前)(?:到|至|成)(?<t>.+)$", Loose) is { Success: true } goes9 && DaysIn(goes9.Groups["t"].Value) is [var to9]
            && !Regex.IsMatch(said, chinese ? $"(?:周|星期|礼拜){("日天,一,二,三,四,五,六".Split(',')[(int)to9.DayOfWeek] is var wd && wd.Length > 1 ? "[日天]" : wd)}" : $@"\b{to9.DayOfWeek.ToString()[..3]}", Loose) && !typedDays.Contains(to9) && !saidDays.Contains(to9) && !_countedDays.Contains(to9)
            && !before.Any(b => b.Answer.Split('\n').SelectMany(DaysIn).Contains(to9))) return No("a day nobody said");
        // 「二十八号啊那给我周日下午两点到五点留出来做」: of two days that were said, the one that stands at the hour
        if (order && adds && _otherSays.Count == 0 && !(NwReader && OqOneDay.IsMatch(typed)) && DaysIn(s) is [var dayRead] && typedDays.Contains(dayRead) && DayAtTheHour(typed, today) is var (dayAt, hourAt) && dayAt != dayRead && IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(s, today), today)) is [var hourRead] && SameClock(hourRead.Start, hourAt))
        {
            s = WithDay(s, dayRead, dayAt);
            NoteMeant("the day that stands at the hour: " + s);
        }

        // "friday", said on a Friday, is today or the one a week on: which of the two is read from the whole sentence (「礼拜五是元旦，我那天闲着吧」), and that is the reader's part
        var weekOn = typedDays is [var saidToday] && saidToday == today && MeantBareWeekday.IsMatch(said) ? today.AddDays(7) : (DateTime?)null;
        if (weekOn is { } aWeekOn) known.Add(aWeekOn);
        // "sunday", of a task just put down for this Sunday: that one, and not a week later (12-27)
        if (verb == "move" && named.Count == 1 && MeantOnlyWeekday.IsMatch(said) && DaysIn(s) is [var itsDay9] && its is [{ Day: { } stands9 }] && stands9.Date == itsDay9.Date) s = WithDay(s, itsDay9, itsDay9);
        // 「啊元旦人家放假，那下个周一」, of a thing of Monday the 28th for which the first of January was just shown
        if (verb == "move" && named.Count == 1 && DaysIn(s) is [var toDay] && its.Where(l => !l.Card).ToList() is [{ Day: { } itsOwnDay }] && itsOwnDay == toDay && !HourSaid.IsMatch(said) && BareHourIn(said) is null
            && _cardShown is { } shown8 && _turnNo - shown8.Turn <= 3 && shown8.Title.Equals(named[0], StringComparison.OrdinalIgnoreCase) && DaysOf(shown8.Now) is [.., var shownDay] && shownDay > toDay)
        {
            var behind = toDay;
            while (behind <= shownDay) behind = behind.AddDays(7);
            s = WithDay(s, toDay, behind);
            typedDays = [behind];
            known.Add(behind);
        }

        if (MeantWeekend.IsMatch(said))
        {
            var saturday = today.DayOfWeek == DayOfWeek.Sunday ? today.AddDays(-1) : today.AddDays(DayOfWeek.Saturday - today.DayOfWeek);
            known.UnionWith([saturday, saturday.AddDays(1)]);
        }

        if (_ofWhole is { } allOfIt) known.UnionWith(DaysIn(allOfIt));
        if (_workedDay is { } worked0) known.Add(worked0);   // the program itself counted it (WorkedOut.cs)
        known.UnionWith(_countedDays);                      // ... or it is the day of a thing, or the one before it (NextTo.cs)
        if (order && adds && typedDays.Count == 0 && MeantWakes.IsMatch(said)) known.UnionWith([today, today.AddDays(1)]);   // 「困死了睡一觉，下午五点半叫我，还有礼拜五…」: today, not Friday
        if (_ofWhole is not null && _dayOfPart is { } ofPart) known.Add(ofPart);
        // 「我周五考试几点，还有前一天晚上七点帮我留一个小时背公式」: the day before the exam, whatever day the model counted
        if (_ofWhole is not null && adds && _dayOfPart is { } partDay1 && typedDays.Count == 0 && MeantDayBefore.IsMatch(said))
        {
            var dayBefore = partDay1.AddDays(-1);
            known.Add(dayBefore);
            if (DaysIn(s) is [var counted] && counted != dayBefore) s = WithDay(s, counted, dayBefore);
            s = WithoutDayBeforeWords(s, chinese);
        }
        if (order && adds && typedDays.Count == 0 && before.Count > 0 && MeantFirstFree.IsMatch(said)) known.UnionWith(ImageEvents.DatesIn(IntentFrame.WithMonth(before[^1].Answer, today), today).Select(d => d.Date.Date));
        if (_ofWhole is null && order && adds && typedDays.Count == 0 && before.Count > 0 && MeantDayBefore.IsMatch(said) && lines.FirstOrDefault(l => l.Day is not null && l.Name.Equals(read0.Trim(), StringComparison.OrdinalIgnoreCase)) is { } beforeIt
            // 「前一天晚上值完班，我再留一个小时理理思路」, after the talk with the supervisor on Friday: the shift is itself the evening before, and the reader has counted already (12-27)
            && !(DaysIn(s) is [var counted2] && counted2 == beforeIt.Day!.Value.Date && lines.Any(l => l.Day?.Date == counted2.AddDays(1) && l.Name.Length > 1 && before.Any(b => SaidIn(b.Said, l.Name) || SaidIn(b.Answer, l.Name)))))
        {
            var dayBefore1 = DaysIn(s) is [var read5] && WoDaysOf(read0.Trim(), lines).Contains(read5.AddDays(1)) ? read5 : (WoMovedTo(read0.Trim()) ?? beforeIt.Day!.Value).AddDays(-1);
            known.Add(dayBefore1);
            if (DaysIn(s) is [var counted1] && counted1 != dayBefore1) s = WithDay(s, counted1, dayBefore1);
            s = WithoutDayBeforeWords(s, chinese);
        }

        if (!order && typedDays.Count == 0) known.UnionWith(lines.Where(l => l.Day is not null).Select(l => l.Day!.Value));   // "what do i have before the training": the day of the training
        // 「考场在哪个中学」, then 「八点一刻出门 记上」: the day of what was just talked of; the card shows it (12-27)
        if (order && adds && _ofWhole is null && typedDays.Count == 0 && before.Count > 0 && DaysIn(s) is [var itsOwnDay2] && lines.Any(l => l.Day == itsOwnDay2 && l.Name.Length > 1 && l.Name.Equals(read0.Trim(), StringComparison.OrdinalIgnoreCase))) known.Add(itsOwnDay2);
        // "the night before the clinic thing remind me to …", 「走的那天早上顺手把宿舍钥匙给班长」: the reader has counted from a thing of the calendar, and it stands there (12-27)
        if (order && adds && (ReadsBeside ?? TrainedReader) && DaysIn(s) is [var counted9] && !known.Contains(counted9)
            && lines.Any(l => l.Day is { } its8 && l.Name.Length > 1 && (MeantDayBefore.IsMatch(said) && its8.Date == counted9.AddDays(1) || MeantNextDay.IsMatch(said) && its8.Date == counted9.AddDays(-1) || MeantThatDay.IsMatch(said) && its8.Date == counted9)
                && (l.Name.Equals(read0.Trim(), StringComparison.OrdinalIgnoreCase) || SharedWith(said, l.Name, l.Name.Any(SearchTerms.IsCjk)).Length > (l.Name.Any(SearchTerms.IsCjk) ? 0 : 3)))) known.Add(counted9);
        if (MeantThatDay.IsMatch(said) && lines.FirstOrDefault(l => l.Day is not null && l.Name.Length > 1 && l.Name.Equals(read0.Trim(), StringComparison.OrdinalIgnoreCase)) is { } leant) known.Add(leant.Day!.Value);
        // 「考完那天下午三点剪个头去」: the day of an exam
        if (MeantThatDay.IsMatch(said) && MeantExamWord.IsMatch(said)) foreach (var exam in lines.Where(l => l.Day is not null && (TitleExam.IsMatch(l.Name) || MeantExamName.IsMatch(l.Name)))) known.Add(exam.Day!.Value);
        // "the day before", "the week after": a day beside one that was spoken of may be worked out (12-26: "what about the day before" lost its day)
        if (MeantBeside.IsMatch(said)) foreach (var d in known.ToList()) foreach (var by in new[] { -7, -2, -1, 1, 2, 7 }) known.Add(d.AddDays(by));
        if (!order && !_soft && !named.Any(Spoken) && !MeantTheWeekOf.IsMatch(said) && MeantStretch.Match(said) is { Success: true } stretch && !MeantStretch.IsMatch(s) && !MeantOpenTasks.IsMatch(s) && !Regex.IsMatch(s, @"第\s*[\d一二三四五六七八九十]+\s*周|\bweek\s+\d|(?:周|星期|礼拜)六.{0,6}(?:周|星期|礼拜)[日天]|\bsat(?:urday)?\b.{0,12}\bsun(?:day)?\b", RegexOptions.IgnoreCase)) return No("it asks about " + stretch.Value);
        // 「周天交是吧」, read as when the report is due: its line tells the day, whatever the student took it for (12-27)
        var tellsWhen = (ReadsBeside ?? TrainedReader) && !order && DaysIn(s).Count == 0 && Regex.IsMatch(s, @"^when\b|^what\s+(?:time|day)\b|什么时候|哪一?天|几点", Loose) && lines.Any(l => l.Name.Length > 1 && s.Contains(l.Name, StringComparison.OrdinalIgnoreCase));
        if (!order && !tellsWhen && typedDays.Count > 0 && !MeantLateBy.IsMatch(s) && DaysIn(s) is var askedDays && !(_workedDay is { } worked1 && askedDays.Contains(worked1)) && !typedDays.Any(askedDays.Contains) && !(weekOn is { } on7 && askedDays is [var asked7] && asked7 == on7) && !MeantBeside.IsMatch(said) && !its.Any(l => l.Day is { } itsOwn && (typedDays.Contains(itsOwn) || typedDays.Count == 1 && typedDays[0].DayOfWeek == itsOwn.DayOfWeek && MeantBareWeekday.IsMatch(said))))
        {
            // "so monday is totally free now?", written as "Am I free on Mon 4 Jan?" after the dentist was moved there (4B, 12-26)
            var plainly1 = IntentFrame.WithMonth(RelativeDates.SpelledOut(s, today), today);
            if (typedDays.Count != 1 || askedDays.Count != 1 || ImageEvents.DatesIn(plainly1, today) is not [var wrong] || plainly1.IndexOf(wrong.Text, StringComparison.Ordinal) is not (>= 0 and var at0)) return _sayCount > 1 ? s : No("the day that was asked about is not in it");
            s = Regex.Replace(plainly1.Remove(at0, wrong.Text.Length).Insert(at0, "\u0001"), @"(?:\b(?:mon|tue|wed|thu|fri|sat|sun)[a-z]*,?\s+)?\u0001(?:\s*(?:周|星期)[一二三四五六日天])?", DayText(typedDays[0], !chinese), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            NoteMeant("the day that was asked about: " + s);
        }

        // "after class on sun i have photo shoot", "the 31st 10 for breakfast": the day of the reading stands there in the same words, though the program could not read it there
        // and in the sentence before, as long as nothing else was said: 「以后改成每周日晚上」, then 「七点」 (12-27, a wrong change)
        var alsoBefore = typedDays.Count == 0 && before.Count > 0 && order && verb == "move" ? said + "\n" + before[^1].Said : said;
        foreach (var d in DaysIn(s).Where(d => !known.Contains(d)).ToList())
            if (Regex.IsMatch(alsoBefore, NwMonthDay(d), RegexOptions.IgnoreCase) || Regex.IsMatch(alsoBefore, chinese ? $@"(?<!\d){d.Day}[号日]|(?<![一二三四五六七八九十]){DayZh(d.Day)}[号日]|(?:周|星期|礼拜){"日一二三四五六"[(int)d.DayOfWeek]}{(d.DayOfWeek == DayOfWeek.Sunday ? "|(?:周|星期|礼拜)天" : string.Empty)}" : $@"(?<!\d){d.Day}(?:st|nd|rd|th)\b|\b{d.DayOfWeek.ToString()[..3]}(?:{Regex.Escape(d.DayOfWeek.ToString()[3..])}|s|rs?|nes)?\b", RegexOptions.IgnoreCase) && Math.Abs((d - today).Days) < 70) known.Add(d);
        if (order && NwReader) NwTakenOver(sentence, said, lines, known);
        // the one day that was typed is the day, whatever other the lines hold ("the 27th", read as the 31st)
        // 「周一十点」, said on a Monday, or right behind "it is put off until next week", and read as the Monday of the week that comes: the reader knows which one, today is not meant (12-27)
        if (order && NwReader && typedDays is [var named7] && DaysIn(s) is [var read7] && read7 > named7 && read7 <= named7.AddDays(14) && read7.DayOfWeek == named7.DayOfWeek && MeantBareWeekday.IsMatch(said)
            && (named7 == today || _talkSoFar.TakeLast(2).Any(t => _turnNo - t.Turn <= 2 && NwNextWeek.IsMatch(t.Said)))) { known.Add(read7); _countedDays.Add(read7); }
        if (order && typedDays is [var only] && DaysIn(s) is [var other1] && other1 != only && !MeantBeside.IsMatch(said) && !its.Any(l => l.Day == only) && !(other1.Day == only.Day && Regex.IsMatch(said, @"下个?月|\bnext\s+month\b", RegexOptions.IgnoreCase))
            // "friday as in new years day", of a card that stands on Friday the first: the weekday that was said is the day the thing has, in whatever week the words alone would put it (12-27)
            && !(other1.DayOfWeek == only.DayOfWeek && MeantBareWeekday.IsMatch(said) && its.Any(l => l.Day == other1))
            // "history essay got extended until wednesday": the Wednesday behind its last day, counted by the program (12-27)
            && !_seDays.Contains(other1)   // Series.cs
            && !(_countedDays.Contains(other1) && (other1.DayOfWeek == only.DayOfWeek || NwReader && FtWithin.IsMatch(said) && (other1 - today).TotalDays is >= 1 and <= 14))) known.Remove(other1);   // … and 「两天之内要交」 beside the day of another thing
        // 「第二天中午再跟爸妈吃个饭」, written with the day of the thing before it
        if (order && MeantNextDay.IsMatch(said) && DaysIn(s) is [var sameDay1] && typedDays.Count == 0 && lines.LastOrDefault(l => l.Day is not null && (l.Name.Equals(read0.Trim(), StringComparison.OrdinalIgnoreCase) || l.Card)) is { } beside && beside.Day == sameDay1)
        {
            s = WithDay(s, sameDay1, sameDay1.AddDays(1));
            known.Add(sameDay1.AddDays(1));
            NoteMeant("the day after: " + s);
        }

        // 「周四那次改八点吧」, with one on Tuesday and one on Thursday: the day says which, and is not where it moves to
        // (a sentence about its end says its day as it is, and is carried out as it stands: "Make it on Thursday end at 8:30" was moved to half past eight)
        if (verb == "move" && named.Count == 1 && typedDays is [var onDay] && MeantThatOne.IsMatch(said) && lines.Count(l => l.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase)) > 1 && lines.Any(l => l.Day == onDay && l.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase))
            && !Regex.IsMatch(s, @"\bend\s+at\b|结束时间", Loose)
            && IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(typed, today), today)) is [var toHour])
        {
            NoteMeant("which one: the one of " + DayText(onDay, true));
            return chinese ? $"把{DayText(onDay, false)}的{named[0]}改到{toHour.Text.Trim()}" : $"Move the {DayText(onDay, true)} {named[0]} to {toHour.Text.Trim()}";
        }

        // "ok book it for me", after a week with five free days was shown: which of them is asked, and not the first one taken (4B, 12-26)
        if (order && adds && typedDays.Count == 0 && saidDays.Count == 0 && _dayBefore is ({ Free: true, Days.Count: > 1 }, var rangeAt) && _turnNo - rangeAt <= 2 && !MeantThatDay.IsMatch(said) && !MeantFirstFree.IsMatch(said) && DaysIn(s) is [var picked] && !lines.Any(l => l.Day == picked && l.Name.Length > 1 && l.Name.Equals(read0.Trim(), StringComparison.OrdinalIgnoreCase))) known.Remove(picked);
        if (order && adds && NwReader && DaysIn(s) is [var ofReading] && !known.Contains(ofReading) && NwDayStands(ofReading, said, typedDays, read0.Trim(), lines)) known.Add(ofReading);
        // "thurs or next tue, he not sure yet", and then "ok he choose tue": the Tuesday of the sentence before (12-27)
        if (order && NwReader && DaysIn(s) is [var ofBefore] && !known.Contains(ofBefore) && typedDays.Any(d => d.DayOfWeek == ofBefore.DayOfWeek) && _talkSoFar.Where(t => _turnNo - t.Turn <= 2).TakeLast(2).Any(t => AkDaysOf(OneSpelling.Of(t.Said)).Contains(ofBefore))) known.Add(ofBefore);
        // "move the deadline to the 5th also no point, exam day, leave it 4th": of two days that were said the one that was heard (12-28: the first of them was written)
        if (NwReader && DaysIn(s) is [var heard9] && (heard9.Date - today).TotalDays is >= 0 and <= 45 && !known.Contains(heard9) && Regex.Matches(said, @"(?<![\d:.])(?<n>\d{1,2})(?:st|nd|rd|th)\b|(?<n>\d{1,2})\s*[号日]", Loose).Any(m => int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture) == heard9.Day)) known.Add(heard9);
        if (DaysIn(s).Any(d => !known.Contains(d)))
        {
            var spelled = IntentFrame.WithMonth(RelativeDates.SpelledOut(Masked(s), today), today);
            var wrong = ImageEvents.DatesIn(spelled, today).Where(d => !known.Contains(d.Date.Date)).ToList();
            // "fri 1 jan … thurs": read as "on fri", and the first of January is that Friday
            var instead = typedDays is [var typedDay] ? typedDay : typedDays.Count > 1 && DaysIn(s).Where(d => !known.Contains(d)).ToList() is [var readDay] && typedDays.Where(d => d.DayOfWeek == readDay.DayOfWeek).ToList() is [var sameName] ? sameName : typedDays.Count == 0 && order && adds && saidDays.Count > 0 ? saidDays[^1] : (DateTime?)null;
            foreach (var w in wrong)
            {
                var at = spelled.IndexOf(w.Text, StringComparison.OrdinalIgnoreCase);
                if (at < 0) return No("a day nobody said");
                spelled = instead is { } day ? spelled.Remove(at, w.Text.Length).Insert(at, DayText(day, !chinese)) : Regex.Replace(spelled.Remove(at, w.Text.Length).Insert(at, "\u0001"), @"[，,]?\s*(?:\b(?:on|to|due|by|before|until)\s+)?(?:\b(?:mon|tue|wed|thu|fri|sat|sun)[a-z]*,?\s+)?\u0001(?:\s*(?:周|星期)[一二三四五六日天])?", " ", RegexOptions.IgnoreCase);
                instead = null;
            }

            s = Shown(Regex.Replace(spelled, @"\s+", " ").Trim());
            if (order && verb == "move" && !Regex.IsMatch(s, chinese ? @"\d|[一二两三四五六七八九十半]" : @"\d|\b(?:noon|midnight|hour|minutes?)\b", RegexOptions.IgnoreCase)) return No("a day nobody said");
            NoteMeant("the day as it was said: " + s);
        }

        // "then lunch, half an hour", 「收完马上量尺寸 半个钟」: its hours are those at which another thing ends or begins
        // the hours of this sentence were counted by the program from the thing beside it (NextTo.cs)
        bool Counted() => _workedHours.Count > 0 && IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(s, today), today)) is [var at8, ..] && _workedHours.Contains(at8.Start);
        bool Follows() => Counted() || MeantBesideHour.IsMatch(said) && IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(s, today), today)) is [var at9, ..] && CountedFromAThing(at9.Start, at9.End);

        bool CountedFromAThing(string from, string? until)
        {
            if (!MeantBesideHour.IsMatch(said) || !TimeOnly.TryParse(from, CultureInfo.InvariantCulture, out var a0)) return false;
            var by = MinutesSaid(said) is { } span && span > TimeSpan.Zero && span < TimeSpan.FromHours(13) ? (int)span.TotalMinutes : 0;
            var onDay2 = AkDaysOf(s);
            // "Move Vaccination clinic to 17:00", "straight after path lab": on the day it has (12-27)
            if (onDay2.Count == 0 && verb == "move" && lines.Where(l => l.Day is not null && named.Contains(l.Name, StringComparer.OrdinalIgnoreCase)).Select(l => l.Day!.Value.Date).Distinct().ToList() is [var itsOne]) onDay2 = [itsOne];
            // 「接着吃饭，半个钟头」, "study hall right after it for 2h": for something new any thing of that day will do, what the same sentence has put down or moved as well (12-27)
            var whole9 = _ofWhole ?? said;
            bool OnIt(MeaningLine l) => onDay2.Count == 0 || l.Day is not { } d2 || onDay2.Contains(d2);
            var marks = lines.Where(l => l.Start is not null && !MeantTaskLine(l) && (adds && l.Name.Length > 1 && SaidIn(whole9, l.Name) || OnIt(l) && (adds && onDay2.Count > 0 || named.Contains(l.Name, StringComparer.OrdinalIgnoreCase) || SaidIn(said, l.Name) || l.Name.Equals(read0.Trim(), StringComparison.OrdinalIgnoreCase))))
                .SelectMany(l => new[] { l.Start!.Value, l.End ?? l.Start!.Value }.SelectMany(t => by > 0 ? new[] { t, t.AddMinutes(-by), t.AddMinutes(by) } : [t])).ToHashSet();
            // a thing whose change waits begins and ends where the change would have it
            foreach (var card9 in Gate.Pending().SelectMany(p => p.Changes))
                if (DateTime.TryParse(Field(card9.Payload, "date"), CultureInfo.InvariantCulture, out var cardDay9) && onDay2.Contains(cardDay9.Date))
                    foreach (var edge8 in new[] { Field(card9.Payload, "start"), Field(card9.Payload, "end") })
                        if (TimeOnly.TryParse(edge8, CultureInfo.InvariantCulture, out var e8)) marks.UnionWith(by > 0 ? [e8, e8.AddMinutes(-by), e8.AddMinutes(by)] : [e8]);
            foreach (var beside9 in _saysAll.Concat(_partSays).Where(o => o != sentence && o != s))
                foreach (var its9 in IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(beside9, today), today)))
                    foreach (var edge9 in new[] { its9.Start, its9.End })
                        if (TimeOnly.TryParse(edge9, CultureInfo.InvariantCulture, out var e9)) marks.UnionWith(by > 0 ? [e9, e9.AddMinutes(-by), e9.AddMinutes(by)] : [e9]);
            // 「那车是三十号下午五点的…去车站提前一个钟头出发」: counted from the hour that was said (12-27)
            if (by > 0) foreach (var hour9 in IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(said, today), today))) if (TimeOnly.TryParse(hour9.Start, CultureInfo.InvariantCulture, out var t9)) marks.UnionWith([t9.AddMinutes(-by), t9.AddMinutes(by)]);
            bool Marked(TimeOnly t) => marks.Contains(t) || t.Hour < 12 && marks.Contains(t.AddHours(12));
            return Marked(a0) && (until is null || !TimeOnly.TryParse(until, CultureInfo.InvariantCulture, out var b0) || Marked(b0) || Math.Abs(((b0.ToTimeSpan() - a0.ToTimeSpan()).TotalMinutes + 1440) % 720 - by) < 1 || (b0.ToTimeSpan() - a0.ToTimeSpan()).TotalMinutes is 60);
        }

        // hours: the ones that were typed, in the student's own words
        // "Ken has class until 5.15 so make it half past": the first hour is the reason
        var hoursIn = order && !adds && MeantReason.Match(said) is { Success: true } why1 && (ChangeAsked.IsMatch(why1.Groups["o"].Value) || Regex.IsMatch(why1.Groups["o"].Value, @"^(?:let['’]?s\s+)?(?:make|do|say)\b|^(?:就|改|换|挪|定)", Loose)) ? Respelled.Of(LocalEnglish.Plainly(LocalMalay.Plainly(why1.Groups["o"].Value, names), names), names) : typed;
        var typedTimes = IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(hoursIn, today), today));
        // both the hours that stand and the ones that were said: 「把小组会改到1月5日 周二 15:00-16:00 两点到四点」 (4B, 12-26)
        var bareSpan = typedTimes.Count == 0 && MeantBareSpan.Match(said) is { Success: true } span && s.Contains(span.Value.Trim(), StringComparison.OrdinalIgnoreCase);
        if (order && verb == "move" && (typedTimes.Count == 1 || bareSpan) && IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(s, today), today)) is { Count: > 0 } twice && (bareSpan || twice.Count > 1 && twice.Any(t => said.Contains(t.Text.Trim(), StringComparison.OrdinalIgnoreCase))))
        {
            foreach (var old in twice.Select(t => t.Text.Trim()).Where(t => t.Length > 0 && !said.Contains(t, StringComparison.OrdinalIgnoreCase) && !(bareSpan && MeantBareSpan.Match(said).Value.Trim() is { Length: > 2 } itsSpan && t.Contains(itsSpan, StringComparison.OrdinalIgnoreCase))))
                if (s.IndexOf(old, StringComparison.Ordinal) is >= 0 and var oldAt) s = s.Remove(oldAt, old.Length);
            s = Regex.Replace(s, " {2,}", " ").Trim();
            NoteMeant("only the hour as it was said: " + s);
        }

        // "noon instead of 3 pm": the hour of the reading was said as well
        bool SaidToo(string clock)
        {
            if (clock.Split(':') is not [var hh, var mm] || !int.TryParse(hh, out var h)) return false;
            if (mm == "00" && (h == 12 && MeantNoonWord.IsMatch(said) || h % 24 == 0 && MeantMidnight.IsMatch(said))) return true;
            var (a, b) = (h % 12 == 0 ? 12 : h % 12, h);
            return mm == "00" ? Regex.IsMatch(said, $@"(?<![\d:.]|\d\s*月)(?:{a}|{b})(?!\d|[:.]\d|st|nd|rd|th|[号日月周]|\s*(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec))", RegexOptions.IgnoreCase) : Regex.IsMatch(said, $@"(?<!\d)(?:{a}|{b})\s*[:.点]\s*{mm}(?!\d)");
        }

        // "bumped to half one but it still finishes the same time", written as a move to 1:30 and an end at 5 pm: one hour was typed, and the other sentence has it already
        bool TakenByAnother(string clock) => _otherSays.Any(x => IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(x, today), today)).Any(t => SameClock(t.Start, clock)) || BareHourIn(x) is { } bare3 && SaidClock(bare3) is var (h3, m3) && SameClock($"{h3:00}:{m3:00}", clock));

        // "say ten til half eleven", written as "from 10 to 11:30": the hour that was typed in full is its end
        bool EndsThen(string clock) => IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(s, today), today)) is [{ EndAssumed: false, End: { Length: > 0 } itsEnd9 }] && SameClock(itsEnd9, clock);

        // "they cancelled the ten past four one, ive rebooked the five forty": the hour that was read stands there in words
        bool InWords(string clock) => clock.Split(':') is [var hh9, var mm9] && int.TryParse(hh9, out var h9) && int.TryParse(mm9, out var m9) && m9 > 0 && NumbersIn(said) is var n9 && n9.Contains(m9) && (n9.Contains(h9) || n9.Contains(h9 % 12 == 0 ? 12 : h9 % 12));

        // one of several sentences, and the one hour that was typed is the hour of another of them: it is not put into this one as well
        bool OfAnother(string clock) => _sayCount > 1 && _saysAll.Any(o => o != sentence && (IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(o, today), today)).Any(x => SameClock(x.Start, clock))
            || TimeOnly.TryParse(clock, CultureInfo.InvariantCulture, out var bare1) && HourIsSaid(lines.Aggregate(o, (x, l) => l.Name.Length > 1 ? x.Replace(l.Name, " ", StringComparison.OrdinalIgnoreCase) : x), bare1)));
        if (!Counted() && typedTimes is [var t0] && !TakenByAnother(t0.Start) && !OfAnother(t0.Start) && !EndsThen(t0.Start) && !(IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(s, today), today)) is [var inWords] && InWords(inWords.Start)) && !HoursTyped(said, s) && !(IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(s, today), today)) is [var own0] && (SaidToo(own0.Start) || NwReader && NwHourHeard(own0.Start, _ofWhole ?? said))) && IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(s, today), today)) is [var t1] && !SameClock(t0.Start, t1.Start) && s.Contains(t1.Text.Trim(), StringComparison.Ordinal) && !(adds && CountedFromAThing(t1.Start, null)))
        {
            s = s.Replace(t1.Text.Trim(), t0.Text.Trim(), StringComparison.Ordinal);
            NoteMeant("the hour as it was said: " + s);
        }

        // one hour was typed, and the sentence has another (「周四那次改八点吧」 read as 19:00-20:00): the typed one
        // one bare hour was typed (「那就五点吧」, "then dinner with Miro at 7"), and the sentence has another: the typed one
        if (order && !Counted() && typedTimes.Count == 0 && BareHourIn(hoursIn == typed ? said : hoursIn) is { } bareSaid && Regex.Replace(bareSaid.Trim(), @"^(?:at|to|by|from)\s+", string.Empty, Loose) is { Length: > 0 } typedBare && SaidClock(typedBare) is var (bareHour, bareMinute) && !TakenByAnother($"{bareHour:00}:{bareMinute:00}") && !OfAnother($"{bareHour:00}:{bareMinute:00}")
            && (IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(s, today), today)) is [var otherHour] ? (otherHour.Text, otherHour.Start) : BareHourIn(s) is { } itsBare && SaidClock(itsBare) is var (h0, m0) ? (itsBare, $"{h0:00}:{m0:00}") : default) is ({ Length: > 0 } otherText, { Length: > 0 } otherStart)
            && !(NwReader && NwHourHeard(otherStart, _ofWhole ?? said)) && TimeOnly.TryParse(otherStart, CultureInfo.InvariantCulture, out var otherClock) && !(otherClock.Hour % 12 == bareHour % 12 && otherClock.Minute == bareMinute) && !NumbersIn(said).Any(n => n is > 0 and < 24 && n % 12 == otherClock.Hour % 12) && !EndsThen($"{bareHour:00}:{bareMinute:00}") && s.LastIndexOf(otherText.Trim(), StringComparison.Ordinal) is >= 0 and var otherAt)
        {
            var english1 = !chinese && Regex.IsMatch(otherText.Trim(), @"^(?:at|to|by|from)\s+", Loose);
            s = s.Remove(otherAt, otherText.Trim().Length).Insert(otherAt, english1 ? "at " + typedBare : typedBare);
            NoteMeant("the hour as it was said: " + s);
        }

        if (order && !Counted() && typedTimes is [var one] && !TakenByAnother(one.Start) && !OfAnother(one.Start) && !EndsThen(one.Start) && !HoursTyped(said, s) && !(IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(s, today), today)) is [var own1a] && (SaidToo(own1a.Start) || NwReader && NwHourHeard(own1a.Start, _ofWhole ?? said))) && IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(s, today), today)) is [var has] && !SameClock(one.Start, has.Start) && !(has.End is { } hasEnd && SameClock(one.Start, hasEnd) && MeantUntil.IsMatch(said)) && !(adds && CountedFromAThing(has.Start, null)) && s.LastIndexOf(has.Text.Trim(), StringComparison.Ordinal) is >= 0 and var where)
        {
            s = s.Remove(where, has.Text.Trim().Length).Insert(where, one.Text.Trim());
            NoteMeant("the hour as it was said: " + s);
        }

        if (order && typedTimes.Count > 1)
            foreach (var bare2 in IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(s, today), today)).Where(x => x.AmPmUnclear && x.End is null).ToList())
                if (typedTimes.Where(x => !x.AmPmUnclear && x.Start.Split(':') is [var th, var tm] && bare2.Start.Split(':') is [var bh, var bm] && int.Parse(th, CultureInfo.InvariantCulture) % 12 == int.Parse(bh, CultureInfo.InvariantCulture) % 12 && tm == bm).ToList() is [var full]
                    && s.LastIndexOf(bare2.Text.Trim(), StringComparison.Ordinal) is >= 0 and var at2)
                {
                    s = s.Remove(at2, bare2.Text.Trim().Length).Insert(at2, full.Text.Trim());
                    NoteMeant("the half of the day as it was said: " + s);
                }

        // "put two hours tomorrow evening for that from seven", written as "from 7 for two hours": the evening that was said
        if (order && (adds || verb == "move") && Regex.Match(s, chinese ? "(?<![上下晚早中午晨\\d十])(?<h>[一二两三四五六七八九十]{1,3}|\\d{1,2})点(?<m>半)?(?=到)" : @"\bfrom\s+(?<h>\d{1,2})(?:[:.](?<m>\d{2}))?(?=\s*(?:to|till?|until|for|-|–)\b|\s*[-–])", Loose) is { Success: true } stretchFrom
            && (chinese ? SpokenTimes.NumberIn(stretchFrom.Groups["h"].Value) ?? (int.TryParse(stretchFrom.Groups["h"].Value, out var inFigures) ? inFigures : 0) : int.Parse(stretchFrom.Groups["h"].Value, CultureInfo.InvariantCulture)) is >= 1 and <= 11 and var from9
            && !Regex.IsMatch(s, @"\d\s*[ap]\.?m\b", Loose) && HalfSaidAt(said, from9, stretchFrom.Groups["m"].Value is "半" ? 30 : int.TryParse(stretchFrom.Groups["m"].Value, out var minutes9) ? minutes9 : 0) is { } halfOf)
        {
            s = chinese ? s.Insert(stretchFrom.Index, halfOf ? from9 >= 6 ? "晚上" : "下午" : "早上") : s.Insert(stretchFrom.Index + stretchFrom.Length, halfOf ? " pm" : " am");
            NoteMeant("the half of the day as it was said: " + s);
        }

        // "return the book the same day as the dentist": a last day, and the hour is the dentist's
        if (order && verb == "move" && typedTimes.Count == 0 && BareHourIn(said) is null && !HourSaid.IsMatch(said) && its.Count > 0 && its.All(MeantTaskLine) && HasHour(s) && SaysDay(s))
            s = Regex.Replace(chinese ? HourSaid.Replace(s, string.Empty) : s, @"[,\s]+(?:at|by|from)\s+\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?(?:\s*(?:to|-|–)\s*\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?)?|\s+\d{1,2}[:：]\d{2}", string.Empty, Loose).Trim();
        // "it starts at 2 right?", written as "When does it start?": the hour that was asked about has to be in it, or in the line of the thing
        // 「下午两点，不撞吧」 about the thing that is at two: the hour that was said is the hour the thing has, and the question about the thing holds it
        var itsOwnHour = named.Count == 1 && typedTimes.Count > 0 && typedTimes.All(x => lines.Any(l => l.Start is { } st && l.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase) && SameClock(x.Start, st.ToString("HH:mm", CultureInfo.InvariantCulture))));
        if (!order && !_soft && !itsOwnHour && !(named.Count == 1 && MeantAsksWhen.IsMatch(s) && lines.Any(l => l.Start is not null && l.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase))) && (typedTimes.Count > 0 || BareHourIn(said) is not null || Regex.IsMatch(said, @"\bat\s+\d{1,2}\b|\d\s*点", Loose)) && !HasHour(s)) return No("the hour that was asked about is not in it");
        bool Meal(int h) => h is 12 or 13 or 14 && MeantNoonWord.IsMatch(said) || h is 18 or 19 or 20 && MeantSupper.IsMatch(said) || h is 7 or 8 or 9 && MeantBreakfast.IsMatch(said) || h is 0 or 12 && MeantMidnight.IsMatch(said);
        // "a little later in the day", written as 16:00: no hour was said, and none can be known
        if (order && verb == "move" && !(NwReader && _seOwn == _sentenceFrom) && typedTimes.Count == 0 && BareHourIn(said) is null && !HourSaid.IsMatch(said) && !MeantSameHour.IsMatch(said) && !ChEndStays.IsMatch(said) && !MeantSwaps.IsMatch(said) && !MeantHalfPast.IsMatch(said) && !Regex.IsMatch(said, @"\d|[一二两三四五六七八九十半]|\b(?:one|two|three|four|five|six|seven|eight|nine|ten|half|an\s+hour)\b", RegexOptions.IgnoreCase)
            && !(_ofWhole is { } wholeSaid && (HourSaid.IsMatch(wholeSaid) || BareHourIn(wholeSaid) is not null || Regex.IsMatch(wholeSaid, @"\d")))
            && IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(s, today), today)) is [var guessed] && !its.Any(l => l.Start is { } own1 && SameClock(guessed.Start, own1.ToString("HH:mm", CultureInfo.InvariantCulture)))
            && !(int.TryParse(guessed.Start.Split(':')[0], out var guessedHour) && NumbersIn(string.Join("\n", _talkSoFar.Where(x => _turnNo - x.Turn <= 5).Select(x => x.Said))) is var once && (once.Contains(guessedHour) || once.Contains(guessedHour % 12) || Meal(guessedHour)))) return No("an hour nobody said");
        // "and begin at the usual time", written with the hour it is to end at: the usual one is the hour it has
        if (order && verb == "move" && MeantUsualHour.IsMatch(said) && !(_lastAtOnce is { } usual9 && _turnNo - usual9.Turn <= 3) && typedTimes.Count == 0 && BareHourIn(said) is null && !HourSaid.IsMatch(said) && IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(s, today), today)) is [var notUsual]
            && its.Any(l => l.Start is not null) && !its.Any(l => l.Start is { } own2 && SameClock(notUsual.Start, own2.ToString("HH:mm", CultureInfo.InvariantCulture)))) return No("another hour than the usual one");
        if (adds && typedTimes.Count == 0 && BareHourIn(said) is null && !HourSaid.IsMatch(said) && !MeantSameHour.IsMatch(said) && MinutesSaid(said) is not null && HasHour(s) && SaysDay(said) && !Follows()
            && !(IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(s, today), today)) is [var spelt] && int.TryParse(spelt.Start.Split(':')[0], out var speltHour) && Regex.IsMatch(said, @"\bat\s+(?:one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve)\b(?!\s+(?:hours?|minutes?))", Loose) && NumbersIn(said).Any(x => x is > 0 and <= 12 && x % 12 == speltHour % 12))
            && !(IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(s, today), today)) is [var spelt9] && TimeOnly.TryParse(spelt9.Start, CultureInfo.InvariantCulture, out var at9) && FbHourIn(said, at9) == at9)) { _asSaid = true; return No("only how long was said, and no hour"); }
        // "2pm to 2.30" written as "from 2 to 2.30": as it was typed
        if (order && typedTimes is [{ End: not null, EndAssumed: false, AmPmUnclear: false } whole1] && !HoursTyped(said, s) && IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(s, today), today)) is not [{ End: not null, AmPmUnclear: false }] && MeantSpanIn.Match(s) is { Success: true } spanned) s = s.Remove(spanned.Index, spanned.Length).Insert(spanned.Index, (chinese ? string.Empty : "from ") + Regex.Replace(whole1.Text.Trim(), "^from\\s+", string.Empty, RegexOptions.IgnoreCase));
        // and those only said before: by their numbers
        // "ok put 2 hours on wednesday morning", written "from 9 to 11", the hours of the exam: an hour of another thing is none of a new one, unless the words lean on it
        var ofNamed = NumbersIn(string.Join("\n", lines.Where(l => l.Start is not null && l.Name.Length > 1 && SaidIn(said, l.Name)).Select(l => l.Start!.Value.ToString("HH:mm", CultureInfo.InvariantCulture) + " " + l.End?.ToString("HH:mm", CultureInfo.InvariantCulture))));   // "same time as yoga"
        var numbers = adds && !MeantSameHour.IsMatch(said) ? NumbersIn((HourSaid.IsMatch(said) ? said : MeantSpan.Replace(said, " ")) + "\n" + string.Join("\n", before.Select(b => b.Said))) : NumbersIn(said + "\n" + told + "\n" + string.Join("\n", _talkSoFar.Where(x => _turnNo - x.Turn <= 5).Select(x => x.Said)) + "\n" + string.Join("\n", its.Select(l => l.Text)));
        if (_ofWhole is { } allHours) numbers = [.. numbers, .. NumbersIn(allHours)];
        foreach (var said9 in typedTimes) if (int.TryParse(said9.Start.Split(':')[0], out var h9)) numbers.Add(h9);   // "quarter to 7" is 6:45
        foreach (var hour in IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(s, today), today)))
        {
            if (!int.TryParse(hour.Start.Split(':')[0], out var h) || _workedHours.Contains(hour.Start)) continue;
            // "Training 9-11 Dec 15", written "from 15:00 to 17:00": the 15 is the day
            if (h > 12 && typedDays.Any(d => d.Day == h) && !numbers.Contains(h % 12) && Regex.Matches(said, $@"(?<!\d){h}(?!\d)").Count <= 1 && !Regex.IsMatch(said, $@"(?<!\d){h}[:.：][0-5]\d(?!\d)")) return No("the hour is the number of the day");
            if (numbers.Contains(h) || numbers.Contains(h % 12) || h % 12 == 0 && numbers.Contains(12) || ofNamed.Contains(h) || ofNamed.Contains(h % 12)) continue;
            // "right after lunch", 「吃完午饭就去」, "at noon", 「我说的是中午」
            if (Meal(h)) continue;
            // "what do i have before the training": the hour of the training, and nothing is written
            if (!order && lines.Any(l => l.Start is { } st && st.Hour == h || l.End is { } en && en.Hour == h)) continue;
            // "put thesis writing in the gap", 「中间那段改简历」: from the end of one thing to the start of the next
            if (adds && MeantGap.IsMatch(said) && DaysIn(s) is [var gapDay] && lines.Any(l => l.Day == gapDay && (l.Start is { } gs && gs.Hour == h || l.End is { } ge && ge.Hour == h))) continue;
            // "set up is 2 hours before it opens", 「上台前一个半小时试音」, "coffee right after, 30 min": counted from the thing it leans on (12-27)
            if ((adds || verb == "move" && MeantAfterThing.IsMatch(said)) && CountedFromAThing(hour.Start, hour.End)) continue;
            // "an hour earlier not later": counted by the program from where the thing stood before
            if (verb == "move" && ChWrongWay.IsMatch(said) && ShiftSaid(said) is not null) continue;
            // "swap them": the hours of the one for the other
            if (verb == "move" && MeantSwaps.IsMatch(said) && lines.Any(l => l.Start is { } sw && sw.Hour == h)) continue;
            // 「收工也提前两小时」, written as its end at three: counted from the hour the thing has, by a length that was said (12-27)
            if (verb == "move" && TimeOnly.TryParse(hour.Start, CultureInfo.InvariantCulture, out var counted) && SaidInFull.LengthsOf(said).Any(by1 => its.Any(l => new[] { l.Start, l.End }.Any(own2 => own2 is { } o2 && (o2.AddMinutes(by1) == counted || o2.AddMinutes(-by1) == counted))))) continue;
            // "at 3 for an hour and a half" was spelled out as "from 3 to 4:30": the end is counted from the hour that was said
            if (TimeOnly.TryParse(hour.Start, CultureInfo.InvariantCulture, out var endOf) && SaidInFull.LengthsOf(s).Any(by2 => endOf.AddMinutes(-by2) is var from2 && (numbers.Contains(from2.Hour) || numbers.Contains(from2.Hour % 12)))) continue;
            return No("an hour nobody said");
        }

        if (adds && chinese && NewName(s, true) is { Length: > 3 } wordy && Regex.Replace(wordy, "(?:的安排|的日程|这件事|的事情?|的计划)$", string.Empty) is { Length: > 1 } shortName && shortName.Length < wordy.Length) s = s.Replace(wordy, shortName, StringComparison.Ordinal);
        if (named.Count == 0 && !adds && names.Count > 0)
        {
            foreach (Match run in Regex.Matches(s, chinese ? @"[A-Za-z]{2,4}\s?\d{3}\s*(?:考试|会|课)|(?<=离|^)[\u4e00-\u9fff]{2,8}(?=还有|是什么时候|什么时候|在哪|几点)" : @"\b[A-Za-z]{2,4}\s?\d{3}\s+(?:exam|test|final)\b|(?<=until\s+|when\s+is\s+|where\s+is\s+)(?:my\s+|the\s+)?[a-z][a-z ]{3,24}(?=\??$)", RegexOptions.IgnoreCase))
                if (LooselyCalled(run.Value.Trim(), names) is { Length: > 1 } whole && !s.Contains(whole, StringComparison.OrdinalIgnoreCase))
                {
                    NoteMeant($"{run.Value.Trim()} is {whole}");
                    s = s.Remove(run.Index, run.Length).Insert(run.Index, (run.Value.StartsWith(' ') ? " " : string.Empty) + whole);
                    break;
                }
        }

        if (!order) return s;
        // 「还有英语听写，也是那天」 after a task: one more task, and no entry whose hour is missing
        if (verb == "add" && !HourSaid.IsMatch(said) && IntentFrame.AllTimes(s).Count == 0 && !(NwReader && MinutesSaid(s) is { TotalMinutes: >= 15 }) && MeantOneMore.IsMatch(said) && read0 is { Length: > 0 } leans && lines.Any(l => l.Name.Equals(leans, StringComparison.OrdinalIgnoreCase) && MeantTaskLine(l)) && NewName(s, chinese) is { Length: > 1 } oneMore
            && AfterName(s, oneMore) is { Length: > 1 } dueOn)
            return chinese ? $"加任务：{oneMore}，{dueOn}截止" : $"Add a task: {oneMore}, due {dueOn}";
        // an hour or a day of the sentence that got lost
        bool HasHour(string text) => IntentFrame.AllTimes(text).Count > 0 || HourSaid.IsMatch(text) || Regex.IsMatch(text, @"\b(?:at|from)\s+\d{1,2}\b|\d{1,2}[:：]\d{2}|[\d一二两三四五六七八九十]\s*点|\bnoon\b", RegexOptions.IgnoreCase);
        if (verb == "add" && !HasHour(s) && IntentFrame.AllTimes(said).Count == 0 && BareHourIn(said) is { Length: > 0 } hourOnly && !(NwReader && _sayCount > 1 && _saysAll.Any(o => o != sentence && HasHour(o))))   // "task for friday: get a gift. lab tour on saturday at 3": the hour is of the tour
            s = chinese ? $"{s}，{hourOnly.Trim()}" : $"{s} at {Regex.Replace(hourOnly.Trim(), @"^at\s+", string.Empty, Loose)}";
        if (verb == "add" && !HasHour(s) && typedTimes is [var lost] && !(NwReader && OfAnother(lost.Start))) s = chinese ? $"{s}，{lost.Text.Trim()}" : lost.Text.Trim() is var lostText && Regex.IsMatch(lostText, "^(?:at|from)\\b", RegexOptions.IgnoreCase) ? $"{s} {lostText}" : $"{s} at {lostText}";
        if (verb is "add" or "move" or "task") s = HalfAsSaid(s, said, told, chinese, lines);
        // 「改中午了…十一点半」, "do lunch instead, 11.30": at noon (it had been put at 23:30, near the evening it was moved from, 12-27)
        if (verb is "add" or "move" && typedTimes.Count <= 1 && (chinese ? said.Contains("中午") : Regex.IsMatch(said, @"\b(?:noon|midday|lunch(?:time)?)\b", Loose)) && !Regex.IsMatch(said, @"晚|夜|\b(?:night|evening|tonight|dinner)\b", Loose)
            && (chinese ? Regex.Match(s, @"(?<![\d一二两三四五六七八九十午晚上早])(?<h>十一|十二|11|12|一|1)\s*[点:：]") : Regex.Match(s, @"\b(?:at|to)\s+(?<h>11|12)(?:[:.]\d{2})?(?!\s*(?:am|pm)\b|[:.]?\d|\s*(?:-|to|until|till)\s*\d)", RegexOptions.IgnoreCase)) is { Success: true } atNoon)
            s = chinese ? s.Insert(atNoon.Index, atNoon.Groups["h"].Value is "十一" or "11" ? "上午" : atNoon.Groups["h"].Value is "一" or "1" ? "下午" : "中午") : s.Insert(atNoon.Index + atNoon.Length, atNoon.Groups["h"].Value == "11" ? " am" : " pm");
        // "thursday afternoon at three", written "on thursday at 3": the half of the day was said, and nothing is guessed
        if (!chinese && verb is "add" or "move" && typedTimes is [{ AmPmUnclear: false } clearly] && IntentFrame.SaysHalfOfDay(clearly.Text) && TimeOnly.TryParse(clearly.Start, CultureInfo.InvariantCulture, out var clearAt)
            && Regex.Match(s, @"\b(?:at|to)\s+(?<h>\d{1,2})(?:[:.](?<m>\d{2}))?(?!\s*(?:am|pm)\b|[:.]?\d|\s*(?:-|to|until|till)\s*\d)", RegexOptions.IgnoreCase) is { Success: true } bareAt
            && int.Parse(bareAt.Groups["h"].Value, CultureInfo.InvariantCulture) is >= 1 and <= 12 and var bareH && bareH % 12 == clearAt.Hour % 12 && (bareAt.Groups["m"].Success ? int.Parse(bareAt.Groups["m"].Value, CultureInfo.InvariantCulture) : 0) == clearAt.Minute)
            s = s.Insert(bareAt.Index + bareAt.Length, clearAt.Hour < 12 ? " am" : " pm");
        // "am i free on monday afternoon", then "coffee with Ravi at 3"; 「看完牙去剪头发，十一点」 with the dentist until half past ten
        var hoursNow = IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(s, today), today));
        var openHour = hoursNow is [{ AmPmUnclear: true } unclear] ? (Start: unclear.Start, Text: unclear.Text.Trim()) : hoursNow.Count == 0 && BareHourIn(s) is { Length: > 0 } bareOne ? (Start: Regex.Match(bareOne, @"\d{1,2}").Value is { Length: > 0 } digits ? digits : (SpokenTimes.NumberIn(Regex.Match(bareOne, "[一二两三四五六七八九十]{1,3}").Value) ?? 0).ToString(CultureInfo.InvariantCulture), Text: bareOne.Trim()) : default;
        // "breakfast on Friday at ten" is in the morning whatever was spoken of before (it was put at ten in the evening after a "Spanish evening class", 12-27)
        if (verb is "add" or "move" && openHour.Text is { Length: > 0 } && HalfByThing.Of(s, openHour.Text) is null && HalfOfDay(openHour.Start, DaysIn(s) is [var thatDay] ? thatDay : null, said, before, lines, verb == "move" ? its : []) is { } afterNoon && !(afterNoon && openHour.Start.Split(':')[0] is "10" or "11" && !Regex.IsMatch(said + "\n" + told, @"晚|夜|\b(?:night|tonight|evening|late|pm)\b", RegexOptions.IgnoreCase)) && s.LastIndexOf(openHour.Text, StringComparison.Ordinal) is >= 0 and var spot
            // 「下周四晚上8点到12点」 has its half already: it became 「晚上下午8点」, and nothing was put down (12-29)
            && !(chinese && Regex.IsMatch(s[..spot], @"(?:上午|早上|早晨|清早|下午|晚上|中午|凌晨|傍晚|夜里|半夜|[今明昨当][晚早])\s*$")))
        {
            var hourText = openHour.Text;
            if (Regex.Match(s[(spot + hourText.Length)..], @"^[.:]\d{2}(?!\d)") is { Success: true } minutesToo) hourText += minutesToo.Value;   // "at 8.15"
            // "10 to 12" in the morning ends at noon
            var both = chinese || afterNoon ? Match.Empty : Regex.Match(hourText, @"^(?<a>(?:from\s+)?\d{1,2}(?:[:.]\d{2})?)\s*(?:to|-|–|until|till)\s*(?<b>\d{1,2})(?<m>[:.]\d{2})?$", RegexOptions.IgnoreCase);
            s = s.Remove(spot, hourText.Length).Insert(spot, chinese ? (afterNoon ? "下午" : "上午") + hourText
                : both.Success ? $"{both.Groups["a"].Value} am to {both.Groups["b"].Value}{both.Groups["m"].Value} {(int.Parse(both.Groups["b"].Value, CultureInfo.InvariantCulture) is var until12 && (until12 == 12 || until12 < int.Parse(Regex.Match(both.Groups["a"].Value, @"\d{1,2}").Value, CultureInfo.InvariantCulture)) ? "pm" : "am")}"
                : hourText + (afterNoon ? " pm" : " am"));
            NoteMeant("the half of the day from the talk: " + s);
        }
        // "study session tomorrow 2-4, and dinner at 7": the day of the part before it
        if (_ofWhole is not null && verb is "move" or "place" or "rename" && typedDays.Count == 0 && DaysIn(s).Count == 0 && lines.FirstOrDefault(l => l.Day is not null && l.Name.Length > 1 && s.Contains(l.Name, StringComparison.OrdinalIgnoreCase)) is { } movedLine) _dayOfNext = movedLine.Day;
        if (verb == "add" && DaysIn(s).Count == 0 && typedDays.Count == 0 && _dayOfPart is { } partDay && HasHour(s)) s = chinese ? $"{s}，{DayText(partDay, false)}" : $"{s} on {DayText(partDay, true)}";
        if (adds && DaysIn(s).Count == 0 && typedDays is [var lostDay] && !(NwReader && _sayCount > 1 && _saysAll.Any(o => o != sentence && DaysIn(o).Contains(lostDay)))) s = verb == "task" ? chinese ? $"{s}，{DayText(lostDay, false)}截止" : $"{s}, due {DayText(lostDay, true)}" : chinese ? $"{s}，{DayText(lostDay, false)}" : $"{s} on {DayText(lostDay, true)}";
        // "my mum is coming on saturday", put down as "mum": what they do belongs to it
        // ("my flatmate's parents are visiting, … can you put cleaning the flat on monday": it is not the flat that is visiting)
        if (adds && MeantComes.Match(said) is { Success: true } comes && NewName(s, chinese) is { Length: > 1 } who && who.Length < 24 && ComesItself(said[..comes.Index], who, chinese) && !MeantComesIn.IsMatch(who) && s.IndexOf(who, StringComparison.OrdinalIgnoreCase) is >= 0 and var whoAt)
            s = s.Insert(whoAt + who.Length, chinese ? comes.Value is "到访" ? "到访" : "过来" : " " + Regex.Replace(comes.Value.Trim(), "^['’](?<s>s|re)", m => m.Groups["s"].Value == "s" ? "is" : "are", RegexOptions.IgnoreCase));
        // 「周日也一样」, "and wednesday too": one more of it, and the one that stands stays where it is
        if (verb == "move" && !MeantThingTo.IsMatch(said) && named.Count == 1 && typedDays is [var alsoOn] && typedTimes.Count == 0 && BareHourIn(said) is null && _sayCount == 1 && !MeantLong.IsMatch(s) && MeantAlsoDay.IsMatch(said) && !ChangeAsked.IsMatch(said) && !MeantNotMore.IsMatch(said)
            && lines.LastOrDefault(l => l.Start is not null && l.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase)) is { } like && !lines.Any(l => l.Start is not null && l.Day == alsoOn && l.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase)))
        {
            var (from1, until1) = (like.Start!.Value.ToString("HH:mm", CultureInfo.InvariantCulture), IntentFrame.AllTimes(like.Text) is [{ End: { Length: > 0 } stops }, ..] ? stops : null);
            _oneMoreAt = _turnNo;
            NoteMeant("one more of it: " + named[0]);
            return RightWeekdays(chinese ? $"加一个{named[0]}，{DayText(alsoOn, false)} {from1}{(until1 is null ? string.Empty : "到" + until1)}" : $"Add {named[0]} on {DayText(alsoOn, true)} {(until1 is null ? "at " + from1 : $"from {from1} to {until1}")}", today, chinese);
        }

        // the thing whose day or hour is being asked, or whose card waits, is not put down a second time
        if (adds && NewName(s, chinese) is { Length: > 1 } again && !MeantOneMore.IsMatch(said) && !(Regex.IsMatch(said, @"\bsame\b|一样|同样|同一", Loose) && !ChangeAsked.IsMatch(said)) && !(Regex.IsMatch(said, @"^\W*and\b", Loose) && typedDays.Count == 1 && typedTimes.Count == 0 && BareHourIn(said) is null))
        {
            if (CurrentFrame is { Waiting: not "none" and not "title", Title.Length: > 1 } asks && Alike(asks.Title, again) && !(NwReader && EvForIt(again, asks.Title))) return AfterName(s, again) is { Length: > 1 } rest ? RightWeekdays(rest, today, chinese) : No("no answer to the question");
            // "add pick up mum at 3", with "mum" waiting: the words of the order name more than the card does
            var more = PutsDown(said) ? WordsOf(again, chinese).Where(w => said.Contains(w, StringComparison.OrdinalIgnoreCase)).ToList() : [];
            if (lines.LastOrDefault(l => l.Card && !(NwReader && EvForIt(again, l.Name)) && !(NwReader && l.TaskCard && !again.Contains("reminder", StringComparison.OrdinalIgnoreCase) && MeantFromTo.IsMatch(s)) && Alike(l.Name, again) && MwReminderOf.IsMatch(again) == MwReminderOf.IsMatch(l.Name) && !(again.Contains(l.Name, StringComparison.OrdinalIgnoreCase) && more.Any(w => !l.Name.Contains(w, StringComparison.OrdinalIgnoreCase)))) is { } card && AfterName(s, again) is { Length: > 1 } other && before.Count > 0 && before[^1].Answer.Contains(card.Name, StringComparison.OrdinalIgnoreCase))
                return RightWeekdays(chinese ? $"把{card.Name}改到{other}" : $"Move {card.Name} to {other}", today, chinese);
        }

        return RightWeekdays(s, today, chinese);
    }

    // "they emailed, moved to tmr same time", "cant do that week at all. 5 jan, 10 also": the one that stands moves, and there is no second one
    private static readonly Regex MeantNotMore = new(@"\b(?:moved|changed|shifted|pushed|postponed|rescheduled|can['’]?t|cant|cannot|won['’]?t|wont|no\s+longer)\b|改|挪|换|不行|去不了|来不了|没空", Loose);

    private static readonly Regex
        MeantLong = new(@"\blong$|改成[^，,到至]{0,4}(?:小时|分钟|个钟|钟头)$", Loose),
        MeantSpan = new(@"\b(?:hours?|hrs?|minutes?|mins?|half|long(?:er)?|short(?:er)?|until|till|ends?|finish\w*)\b|小时|分钟|钟头|个钟|刻钟|半|长|短|到|完|结束", Loose);

    private static readonly Regex
        MeantPutIn = new(@"\b(?:stick|pop|chuck|slot|throw|jot|pencil|squeeze|whack|shove)\s+(?:it|that|this|them)\s+(?:in|on|down)\b|就(?:排|加|放|记|写)(?:上|进去)?\W*$|(?:放|写|加|记|存|排)(?:进|到|上|入)(?:去|日历|日程|任务)?|(?:帮我|给我|替我)(?:约|订|定|排|安排)(?:上|一下|好)?|\b(?:put|add|save|write|book|get)\s+(?:it|that|this|them)\b", Loose),
        MeantArranged = new(@"约了|约好|约的|定了|订了|定好|说好|有(?:个|一?场|一?节)|\b(?:got|have|has|there['’]?s|booked|arranged|planned|meeting|going\s+(?:to|for))\b", Loose);

    private static readonly Regex MeantSooner = new(@"(?<early>提前|提早|早)|晚|迟|推迟|\b(?<early>early|earlier|sooner|before)\b|\b(?:late|later)\b", Loose);

    // the day after tomorrow and 「后天」 are days of their own, and no neighbour of one (12-29)
    private static readonly Regex MeantBeside = new(@"\b(?:before(?!\s+yesterday)|after(?!\s+tomorrow)|next|following|previous|later|earlier|other)\b|前(?!天)|后(?!天)|隔天|次日|第二天|下一|上一", Loose);

    private static readonly Regex
        MeantWants = new(@"\b(?:add|put|note|remind|write\s+(?:it|that)\s+down|save|need\s+to|have\s+to\s+(?:buy|pay|return|bring|call|hand)|gotta|must|don['’]?t\s+let\s+me|dont\s+forget|list|task|todo|to-do|then|instead|also|too|same)\b|加|记|提醒|别忘|得|要|那就|也|再|任务|清单", Loose),
        MeantNoFirst = new(@"^\W*(?:no|nope|wait|sorry|actually|not|不对|不|错了|等等|哎不)\b?", Loose);

    private static readonly Regex
        MeantAnotherEn = new(@"^\W*(?:(?:and|oh|btw|also|ok(?:ay)?|but)[,\s]+)*(?:the\s+|my\s+|our\s+)?(?<x>(?!(?:it|that|this|he|she|they|we|which|what|when|time|start|end|new|day|and|oh|btw|also|ok|okay|but|so|then|now|still|just|only|actually)\b)[a-z][a-z' -]{2,28}?)\s+(?:is|starts|begins|leaves|departs|opens)\s+(?:at\s+)?(?<t>\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?|noon)\W*$", Loose),
        MeantAnotherZh = new(@"^\W*(?:(?:还有|对了|哦|那|另外)[，,\s]*)*(?<x>(?!改|换|还是|那就|就|时间|开始|结束|推|提|挪|大概|应该|最好|地点|不对|不是|错|等等|等下|其实|哦|嗯)(?:(?![改换挪推延])[\u4e00-\u9fff]){2,8}?)(?:是|在)(?<t>(?:早上|上午|中午|下午|傍晚|晚上|凌晨)?\s*(?:\d{1,2}|[一二两三四五六七八九十]{1,3})(?:[:：]\d{2}|点(?:半|一刻|三刻|[\d一二三四五六七八九十]{1,3}分?)?))\s*(?:的|开始|起飞|开|出发)?\W*$", Loose);

    /// <summary>
    /// The part of the course, the lecture or the "last" that a whole question names, and that the plain sentence of the model has not: 「那作业一什么时候交」 written with 小组汇报, "what is lecture 3
    /// about" with week 3, "what's the last thing tomorrow" as what comes after 13:30 (4B, 12-26). The question is then read as it was typed.
    /// </summary>
    /// <summary>「期末」 and "Final recital", "midterm" and 「期中考试」: the part is there, in the other language (12-27).</summary>
    private static bool InTheOther(string word, string sentence) =>
        new (string Zh, string En)[] { ("期末", @"\bfinals?\b"), ("期中", @"\bmid"), ("小测|测验|小考", @"\bquiz|\btest"), ("作业", @"\bassignments?|\bhomework|\bproblem\s+sets?|\bworksheets?"), ("实验", @"\blab|\bpractical"), ("报告", @"\breports?|\bessay"), ("考试", @"\bexams?|\btests?|\bfinals?|\bmid"), ("项目", @"\bproject"), ("论文", @"\bessay|\bpaper|\bthesis|\breview"), ("演讲|展示|汇报", @"\bpresentation") }
            .Any(p => Regex.IsMatch(word, p.Zh) && Regex.IsMatch(sentence, p.En, RegexOptions.IgnoreCase) || Regex.IsMatch(word, p.En, RegexOptions.IgnoreCase) && Regex.IsMatch(sentence, p.Zh));

    private static string? LostWord(string said, string sentence, bool chinese)
    {
        var plain = MeantLead.Replace(said, string.Empty);
        if (MeantLeans.IsMatch(plain) || !(plain.EndsWith('?') || plain.EndsWith('？') || AsksByForm(plain) || MeantAsksWord.IsMatch(plain))) return null;
        if (MeantUnit.Match(plain) is { Success: true } unit && !(unit.Value.StartsWith("第一", StringComparison.Ordinal) && Regex.IsMatch(sentence, "最早|第一", RegexOptions.CultureInvariant)) && !MeantUnit.Matches(sentence).Any(u => u.Groups["n"].Value == unit.Groups["n"].Value && u.Value[..1].Equals(unit.Value[..1], StringComparison.OrdinalIgnoreCase))) return unit.Value;
        if (MeantLastOf.Match(plain) is { Success: true } last && !MeantLastOf.IsMatch(sentence)) return last.Value;
        var parts = MkKind.Matches(plain).Select(m => m.Value.Trim()).ToList();
        // "midterm" and "Mid-term test", 「实验报告」 and 「实验三报告」 are the same, written in full
        if (parts.Count == 1 && (Regex.IsMatch(parts[0], "^(?:exams?|考试)$", Loose) && Regex.IsMatch(sentence, @"\bfinals?\b|\bmid-?\s?terms?\b|期末|期中|考", Loose) || Regex.IsMatch(parts[0], "^(?:测验|小考|小测验?|tests?|quiz(?:zes)?)$", Loose) && Regex.IsMatch(sentence, @"小测|测验|小考|\bquiz|\btest", Loose))) return null;
        return parts.Count == 1 && !sentence.Contains(parts[0], StringComparison.OrdinalIgnoreCase) && PlanTable.KindIn(parts[0]) is { } kind && PlanTable.KindIn(sentence) is { } other && kind != other && !MkKind.Matches(sentence).Any(m => PlanTable.KindIn(m.Value) == kind)
            && !InTheOther(parts[0], sentence) && !(parts[0].Any(SearchTerms.IsCjk) && Regex.IsMatch(sentence, string.Join(".{0,2}", parts[0].Where(SearchTerms.IsCjk).Select(ch => Regex.Escape(ch.ToString()))))) ? parts[0] : null;
    }

    private static readonly Regex
        MeantAsksWord = new(@"什么|哪|几|多少|怎么|吗|\b(?:what|when|where|which|who|how)\b", Loose),
        MeantUnit = new(@"\b(?:lecture|chapter|unit|tutorial|lab|section|slides?|lesson)\s*(?<n>\d{1,2})\b|第\s*(?<n>[\d一二三四五六七八九十]{1,3})\s*(?:讲|章|节|课|单元)", Loose),
        MeantLastOf = new(@"\b(?:last|final|latest)\s+(?:thing|one|class|meeting|appointment|event|item|entry)\b|最后(?:一)?(?:件|个|节|场|项|条)", Loose),
        MeantAsksWhere = new(@"\b(?:where|what\s+(?:room|place|venue)|which\s+(?:room|place|venue|building))\b|在哪(?!天|一天|个?(?:周|星期|月))|哪里|哪儿|什么地方|哪个(?:教室|地方|房间)", Loose);

    // 「帮我在小组会里写上带电脑」 became the place 「带电脑」, written at once (12-26)
    private static readonly Regex MeantANote = new(@"(?:写|记|备注|注明)(?:上|着|一?下|个)?(?!在)|\b(?:note|write|jot|remark|bring|remember)\b", Loose);

    // how many plain sentences this one was read as
    private int _sayCount = 1;

    // the other sentences of the reading that is being looked at: an hour that was typed once belongs to one of them
    private IReadOnlyList<string> _otherSays = [];

    // "sundays off!!": the coming one
    private static readonly Regex MeantDaysOff = new(@"\b(?<d>mon|tues|wednes|thurs|fri|satur|sun)days(?=\s+(?:off|free|out|gone|cancel\w*|now|is|are|at|\d)\b)(?<!\b(?:on|every|all|most|these|usually)\s+\w+)", Loose);

    // and those sentences, as they were read
    private IReadOnlyList<string> _saysAll = [], _partSays = [];

    // 「结束时间没变」, "finish time stays put", "but it still finishes the same time": the end of it is the one it has, or had before its start was moved
    private static readonly Regex MeantEndStays = new(@"\b(?:ends?|end\s+time|finish(?:es|ing)?|finish\s+time|closing|done|over)\b[^.;!?]{0,30}\b(?:same|as\s+before|unchanged|stays?|still|no\s+change)\b|\b(?:still|same)\b[^.;!?]{0,25}\b(?:ends?|finish(?:es|ing)?)\b"
        + "|(?:结束|收工|下班|放学|散会|散场|完事|收摊|收(?=的?(?:时间|时候|钟点)))(?:的?(?:时间|时候|钟点))?[^，,。；;]{0,6}(?:不变|没变|照旧|一样|不动|没改|不改)|(?:还是|照旧|仍然|依旧)[^，,。；;]{0,8}(?:结束|收工|下班|放学|散)", Loose);

    /// <summary>One of several: "Add football training on thursday from 5 to 7." of "football training thurs 5-7, sunday match at 8am". Its hours stand in what was typed, and no other hour takes their place.</summary>
    private bool HoursTyped(string said, string sentence)
    {
        if (_sayCount < 2) return false;
        var numbers = IntentFrame.AllTimes(sentence).Select(t => t.Text).SelectMany(t => Regex.Matches(t, @"\d{1,2}(?=(?:[:.]\d{2})?(?!\d))|[一二两三四五六七八九十]{1,3}(?=点)").Select(m => m.Value)).Concat(MeantHourSpan.Match(sentence) is { Success: true } span ? [span.Groups["a"].Value, span.Groups["b"].Value] : [])
            .Select(v => int.TryParse(v, out var n) ? n : SpokenTimes.NumberIn(v) ?? -1).Where(n => n >= 0).Distinct().ToList();
        return numbers.Count > 0 && numbers.All(NumbersIn(said).Contains);
    }

    private static readonly Regex MeantHourSpan = new(@"\bfrom\s+(?<a>\d{1,2})(?:[:.]\d{2})?\s+to\s+(?<b>\d{1,2})|(?<a>[\d一二两三四五六七八九十]{1,3})点(?:半)?到(?:上午|下午|晚上)?(?<b>[\d一二两三四五六七八九十]{1,3})点", Loose);

    // "the lab is closed next week", 「下周实验室不开门」: somebody tells something; "log in to the portal" is still a wish
    private static readonly Regex MeantTellsOf = new(@"^\W*(?:(?:so|and|btw|oh|hey|also|ugh)[,\s]+)*(?:the|my|our|we|they|he|she|it|its|it['’]s|there|this|that|i|i['’]m|im)\b(?!\s+(?:want|need|would|wanna|d\b))|(?:不|没|关|停|坏|满|取消|放假|延期|推迟|改|结束|开始)", Loose);

    private static readonly Regex MeantWished = new(@"帮|请|替我|给我|想|要|能|麻烦|订|买|打印|发给|查|搜|看看|告诉我|\b(?:please|pls|can|could|would|will|need|want|like|print|send|buy|order|book|pay|call|check|look\s+up|find|search|get|show|tell|submit|register|renew|google)\b", Loose);

    private static readonly Regex FreeName = new(@"^(?:空出来|留空|空着|空|休息|keep\s+(?:it\s+)?free|free|free\s+day|day\s+off|rest)$", Loose),
        FreeSaid = new(@"空|别排|不排|什么都别|都别排|别安排|不安排|没安排|没排|别添|留白|休息|\bfree\b|\bclear\b|\bnothing\b|\bno\b.{0,12}\bplans?\b|\bskip\b|\bsleep(?:ing)?\b|\brest(?:ing)?\b|\bday\s+off\b|\b(?:don['’]?t|do\s+not|dont)\s+(?:put|plan|add|schedule|book|give)\b", Loose);
    private static readonly Regex MeantWake = new(@"叫醒|起床|叫我|喊我|闹钟|\b(?:wake|get\s+up|alarm|out\s+of\s+bed)\b", Loose);

    // "Add a task: 3 jan 2pm, due 3 jan", 「加个任务：明天下午三点」: a day and an hour, and nothing that is to be done
    private static readonly Regex MeantNoName = new(@"^\W*(?:(?:on\s+|at\s+)?\d{1,2}(?:st|nd|rd|th)?\s+(?:jan|feb|mar|apr|may|june?|july?|aug|sept?|oct|nov|dec)[a-z]*(?:\s+(?:at\s+)?\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?)?|(?:today|tomorrow|tonight|(?:mon|tues|wednes|thurs|fri|satur|sun)day)(?:\s+(?:at\s+)?\d{1,2}(?:[:.]\d{2})?\s*(?:am|pm)?)?|(?:a\s+|an\s+|the\s+)?(?:task|event|entry|something|it|this|that)|任务|日程|安排|事情?|这个|那个|它|(?:今天|明天|后天|大后天|(?:这|下)?(?:周|星期)[一二三四五六日天]|\d{1,2}月\d{1,2}[号日])?(?:早上|上午|中午|下午|傍晚|晚上)?(?:[\d一二两三四五六七八九十]{1,3}点(?:半|\d{1,2}分?)?)?)\W*$", Loose);

    private static readonly Regex MeantGoesAt = new(@"(?:去|过去|再去)(?:吧|好了|行吗|可以吗)?[。！!？?\s]*$|\b(?:go|going|pop\s+(?:in|by|over)|drop\s+by|do\s+(?:it|that))\b", Loose);
    private static readonly Regex MeantByThen = new(@"截止|之前|以前|交|due|deadline|\bby\b|\bbefore\b|hand", Loose);

    // "leave it at one hour": nobody leaves; and a visit, a flight, 「去机场」 starts when one leaves (12-27)
    private static readonly Regex MeantLeaveAsItIs = new(@"\bleav(?:e|ing)\s+(?:(?:it|that|this|them|(?:the|my|our)\s+[a-z]+(?:\s+[a-z]+)?)\s+)?(?:at|as|alone|where|how)\b|\bleav(?:e|ing)\s+(?:it|that|this|them|(?:the|my|our)\s+[a-z]+(?:\s+[a-z]+)?)\s+(?:on|for|to|until|till|actually|be)\b|\bleave\s+it\b", Loose),
        MeantJourney = new(@"\b(?:trip|visit|bus|flight|ferry|train|tour|excursion|drive|ride|airport|pick\s?-?up|drop\s?-?off|hike|cruise)\b|^(?:去|接|送)|车|船|飞机|航班|高铁|机场|旅行|旅游|郊游|参观|徒步|爬山|回家|返校", Loose),
        MeantPutThere = new(@"\b(?:put|stick|slot|squeeze|fit|move|have|do)\b.{1,40}\b(?:there|then|in)\b|(?:放|排|塞|挪|安排)(?:到|在|进)?(?:那儿?|那里|那天|那时)", Loose),
        MeantNewOne = new(@"^\W*(?:a\s+)?(?:new|another|one\s+more)\s+(?:one|thing|entry|event|item)?\s*[:：]|^\W*(?:新的?|再一个|另一个|还有一个|新加一个)\s*[：:]", Loose),
        MeantTakesIt = new(@"\b(?:take|grab|use|get|book|want|have)\s+(?:it|that|this|the)(?:\s+(?:one|slot|time))?\b|就(?:它|那个|这个|要它|约它|约那个|要那个)|[要约订用]那个", Loose),
        MeantBesideHour = new(@"\b(?:before|after|afterwards?|early|earlier|ahead|then|once|follow(?:s|ing)?|straight|directly|immediately)\b|前|之后|以后|后面|完|提早|紧接着|接着|然后|顺便|顺路|顺手|顺道|就去|连着", Loose),
        MeantAfterThing = new(@"\b(?:after|before|follow(?:s|ing)?|straight|directly|once)\b|之后|以后|后面|完(?:了)?(?:就|再|马上|直接|接着)?|前面|紧接着|接着", Loose),
        MeantOnTheWay = new(@"顺便|顺路|顺手|顺道|顺带|\bwhile\s+i(?:['’]?m|\s+am)\s+(?:at\s+it|there|out)\b|\bon\s+(?:the|my)\s+way\b", Loose);

    private static readonly Regex MeantLeaves = new(@"出发|出门|动身|\b(?:leave|leaving|set(?:ting)?\s+off|head(?:ing)?\s+out)\b", Loose);

    private static readonly Regex MeantLikePlace = new(@"[堂室楼馆厅院店场园区校家站房所部处层座栋]|中心|食堂|线上|腾讯|会议|宿舍|\b(?:room|hall|library|lab|cafe|campus|building|block|floor|centre|center|office|online|zoom|teams|meet|home|house|station|canteen|theatre|studio|gym|park|street|dk|lt)\b|[A-Z]{1,3}\s?\d", Loose);

    private static readonly Regex MeantGoesTo = new(@"带|去|见|约|吃|看|打球|开会|上课|集合|出发|接|送|买|\b(?:tak(?:e|ing)|go(?:ing)?|meet(?:ing)?|see(?:ing)?|pick(?:ing)?|drop(?:ping)?|bring(?:ing)?|hav(?:e|ing)|watch(?:ing)?|play(?:ing)?|dinner|lunch|breakfast|class|call|visit(?:ing)?)\b", Loose);

    // the thing a plain order is about: "Move X to 4", 「把X改到四点」
    private static readonly Regex
        NameOfEn = new(@"^(?:Move|Delete|Mark|Rename|Set\s+the\s+place\s+of|Start|Make|Drop\s+the\s+card)\s+(?:the\s+|my\s+)?(?<n>.+?)(?:\s+(?:to|as|end)\b.*|\s+(?:an?|half|one|two|three|four|five|\d+)\s*(?:and\s+a\s+half\s+)?(?:hours?|minutes?|days?|weeks?|mins?|hrs?)\b.*|\s*)$", Loose),
        NameOfZh = new(@"^把(?<n>.+?)(?:改到|改成|提前|推迟|挪到|延到|的(?:名字|地点|标题)).*$|^删掉(?<n>.+)$|^(?<n>.+?)(?:做完了|完成了|的(?:名字|地点|标题).*)$|^不要(?<n>.+?)这?张?卡片了?$", RegexOptions.CultureInvariant);

    private static string? NameOf(string s, bool chinese) => (chinese ? NameOfZh : NameOfEn).Match(s.Trim().TrimEnd('.', '。')) is { Success: true } m && s.Contains(m.Groups["n"].Value.Trim(), StringComparison.OrdinalIgnoreCase) ? m.Groups["n"].Value.Trim() : null;

    private static bool SameCalled(string a, string b)
    {
        static string Plain(string t) => Regex.Replace(Regex.Replace(Regex.Replace(t, @"\bw\/?\s", "with ", Loose), @"\b(?:the|my|a|an)\s+", string.Empty, Loose), @"[\s\p{P}的]+", string.Empty).ToLowerInvariant();
        return Plain(a) == Plain(b);
    }

    private static readonly Regex MeantTaskLead = new(@"^add\s+a\s+task:\s*|^加(?:一?个)?任务[：:]\s*", Loose);

    private static readonly (string What, Regex Said)[] KindNouns =
    [
        ("work", new(@"报告|作业|论文|作文|大纲|幻灯片?|海报|\b(?:reports?|assignments?|essays?|papers?|homework|slides|projects?|posters?|presentations?)\b", Loose)),
        ("exam", new(@"考试|测验|小测|期[中末](?!报告|作业|论文|项目|汇报)|\b(?:exams?|tests?|quiz(?:zes)?|mid-?terms?|finals?(?!\s+(?:reports?|projects?|papers?|essays?|presentations?|assignments?|year)))\b", Loose)),
        ("meeting", new(@"会(?!计|员|话|不|让|是|有|要|去|来|议室)|\b(?:meetings?|discussions?)\b", Loose)),
        ("class", new(@"课(?!本|程计划)|讲座|\b(?:class(?:es)?|lectures?|tutorials?)\b", Loose)),
    ];

    /// <summary>「期末报告」 is not 「期末考试」: the words name one kind of thing, and what the model found is of another.</summary>
    private static bool NamesOtherKind(string said, string name)
    {
        var words = KindNouns.SelectMany(k => k.Said.Matches(said).Select(m => (k.What, m.Value))).ToList();
        var its = KindNouns.Where(k => k.Said.IsMatch(name)).Select(k => k.What).ToList();
        return words.Count > 0 && its.Count > 0 && !words.Any(w => its.Contains(w.What) || name.Contains(w.Value, StringComparison.OrdinalIgnoreCase));
    }

    private static readonly Regex
        MeantNoPlace = new(@"^(?:(?:at|in)\s+)?(?:the\s+)?(?:same|usual|old|original)(?:\s+(?:one|place|room|venue|location))?$|^(?:在)?(?:原来的?|老|同一个?|一样的?|不变|原)(?:地方|教室|地点|位置|房间|地)?$|^(?:the\s+|that\s+|this\s+|a\s+)?(?:(?:bigger|other|same|new|another)\s+)?(?:room|place|venue|hall|location|there|here|it)$|^(?:那个?|这个?|别的|大一?点的)?(?:房间|教室|地方|那里|那边|这里|地点|场地)$", Loose),
        MeantYesNo = new(@"^\W*(?:(?:and|so|ok(?:ay)?|wait|but|oh)[,\s]+)*(?:is|was|are|isn['’]?t|does|do)\s|(?:吗|么)[？?。\s]*$|是不是", Loose),
        MeantWhenOnly = new(@"^when\s+(?:is|are|does|do)\b|(?:什么时候|哪天|几号|几月几号)", Loose),
        MeantClashTold = new(@"^会撞上|：会撞上|\boverlaps?\s+with\b", Loose),
        MeantAndPart = new(@"^\W*(?:(?:and|so|ok(?:ay)?|then|what\s+about|how\s+about)[,\s]+)+(?:the\s+|my\s+)?[a-z][a-z0-9 -]{2,28}\??\s*$|^\W*(?:那么?|[，,\s])*[^，,。？?]{1,10}呢[？?。\s]*$", Loose),
        MeantHowGraded = new(@"^\W*(?:(?:and|so|ok(?:ay)?|then)[,\s]+)*how\s+(?:are|is|do)\s+(?:we|the\s+(?:marks?|course|grades?|class|scores?)|marks?|they\s+(?:grade|mark)\s+(?:us|it))\s*(?:graded|marked|assessed|distributed|split|made\s+up|worked\s+out|calculated|divided)?\s*\??\s*$|^\W*(?:那么?|[，,\s])*(?:这门?课的?|总)?(?:成绩|分数|总评|总分)(?:是)?(?:怎么|如何)(?:算|分配|组成|构成|分|来)的?(?:呢|啊)?[？?。\s]*$", Loose);

    /// <summary>「老记不住周二几点开会」, 「周二那个会帮我标一下」, "how early is the exam": of the one thing of that kind, on the day that was said if one was (12-26).</summary>
    private static bool OnlyOfItsKind(string said, string name, List<MeaningLine> lines, DateTime today)
    {
        // "and the task too", after an entry was to go: the only task there is
        if (MeantTaskWord.IsMatch(said) && lines.Where(MeantTaskLine).Select(l => l.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [var task] && task.Equals(name, StringComparison.OrdinalIgnoreCase)) return true;
        foreach (var kind in KindNouns)
        {
            if (LastKind(name) != kind.What || !kind.Said.IsMatch(said)) continue;
            var on = ImageEvents.DatesIn(IntentFrame.WithMonth(RelativeDates.SpelledOut(said, today), today), today).Select(d => d.Date.Date).Distinct().ToList();
            var alike = lines.Where(l => l.Name.Length > 1 && LastKind(l.Name) == kind.What && (l.Day is not null || kind.What == "work")).ToList();
            if (on is [var day] && alike.Any(l => l.Day == day)) alike = alike.Where(l => l.Day == day).ToList();
            if (alike.Select(l => l.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is [var only] && only.Equals(name, StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }

    // 「书我还了」, 「书的没错吧」, 「牙看完了」: a noun of one character that stands in the name of one thing only
    private static readonly Regex MeantOneNoun = new("(?<=^|[，,。\\s的把那这本张份个条]|关于)(?<n>[书报表信药票卷稿费衣鞋车球琴画歌舞剧展证件箱牙饭租])(?=的|我|了|还|那|要|是|呢|什么|几|哪|得|该|看|交|给|能|也|都|在|到|没|不|[，,。？?！!\\s]|$)|(?<=[还交取拿买看借寄修付])(?<n>[书报表信药票卷稿费衣鞋车牙租])(?=的|了|那|是|呢|完|好|吧|[，,。？?！!\\s]|$)", RegexOptions.CultureInvariant);

    private static bool NounOf(string said, string name, List<string> names) =>
        said.Any(SearchTerms.IsCjk) && MeantOneNoun.Matches(said).Select(m => m.Groups["n"].Value).Distinct().Any(n => name.Contains(n, StringComparison.Ordinal) && names.Count(o => o.Contains(n, StringComparison.Ordinal)) == 1);

    // words that name nothing: "how much time do i have right after", 「你给我留了多久」
    private static readonly Regex MeantNoThing = new(@"\b(?:do|i|it|is|are|on|to|me|my|we|how|much|many|long|time|have|has|got|get|there|right|after|before|until|till|left|starts?|begins?|does|which|what|when|that|this|again|still|more|days?|hours?|need|leave|same|between|then|next|and|the|for|from|with|you|your|did|can|could|will|would|should|about|okay|please|enough|make|made|thing|things|anything|something|everything|free|busy|any|some|be|been|was|were|if|so|not|going|go|off|over|out|up|now|already|just|really|exactly|actually|everyone|everybody)\b|来得及|来不及|赶得上|赶得及|赶不上|吃饭|你给我|给我|留了|多久|多长|时间|开始|结束|之前|之后|前面|后面|还有|什么|哪天|几点|几天|前|后|再|还", Loose);

    /// <summary>The place in "Set the place of dinner to the thai place", 「把项目会的地点写在咖啡厅」.</summary>
    private static string PlaceIn(string s, bool chinese) =>
        (chinese ? Regex.Match(s, "的地点(?:写在|写成|写|改成|改到|是|在)(?<p>.+)$") : Regex.Match(s, @"^set\s+the\s+place\s+of\s+.+?\s+to\s+(?<p>.+)$", RegexOptions.IgnoreCase)) is { Success: true } m ? m.Groups["p"].Value.Trim() : string.Empty;

    private static readonly Regex MeantOneMore = new(@"\b(?:another|also|again|one\s+more|second|as\s+well|too)\b|再|另|又|也|多", Loose);

    private static bool Alike(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase) || a.Length > 2 && b.Contains(a, StringComparison.OrdinalIgnoreCase) || b.Length > 2 && a.Contains(b, StringComparison.OrdinalIgnoreCase);

    /// <summary>What stands behind the name in "Add yoga on thursday at 6": the day and the hour alone.</summary>
    private static string AfterName(string s, string name) =>
        s.IndexOf(name, StringComparison.OrdinalIgnoreCase) is >= 0 and var at ? Regex.Replace(s[(at + name.Length)..].Trim(' ', ',', '，', '.', '。'), @"^(?:on|due|at)\s+(?=[a-z\d])|截止$", string.Empty, RegexOptions.IgnoreCase).Trim() is var rest ? Regex.IsMatch(rest, @"^\d{1,2}(?:[:.]\d{2})?$") ? "at " + rest : rest : string.Empty : string.Empty;

    /// <summary>
    /// 「九点改成八点啦」, and the thing ends at eight: the hour that is given up is its end, so its end is what is spoken of. The reading said so, the check made it a move of the start because no
    /// word of the sentence speaks of an end, and it was written at once, from seven to eight (12-27, talks nobody had mended the program on).
    /// </summary>
    private static bool EndGivenUp(string s, string said, List<string> named, List<MeaningLine> lines) =>
        named.Count == 1 && lines.Where(l => l.End is not null && l.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase)).Select(l => l.End!.Value).Distinct()
            .Any(e => HourIsSaid(said, e) && !HourIsSaid(s.Replace(named[0], " ", StringComparison.OrdinalIgnoreCase), e)
                && !lines.Any(x => x.Start is { } starts && x.Name.Equals(named[0], StringComparison.OrdinalIgnoreCase) && starts.Hour % 12 == e.Hour % 12 && starts.Minute == e.Minute));

    /// <summary>The same of the end it had until the change that was just written at once: 「提早半小时结束」 was written (18:00–19:30), and 「九点改成八点啦」 says it once more.</summary>
    private bool EndWasGivenUp(string s, string said, List<string> named) =>
        named.Count == 1 && _lastAtOnce is { } last && _turnNo - last.Turn <= 3 && BareName(last.Title).Equals(BareName(named[0]), StringComparison.OrdinalIgnoreCase)
        && Regex.Matches(last.Was, @"(?<!\d)(\d{1,2}):(\d{2})(?!\d)") is [var from, var till, ..] && from.Value != till.Value
        && new TimeOnly(int.Parse(till.Groups[1].Value, CultureInfo.InvariantCulture) % 24, int.Parse(till.Groups[2].Value, CultureInfo.InvariantCulture)) is var end
        && HourIsSaid(said, end) && !HourIsSaid(s.Replace(named[0], " ", StringComparison.OrdinalIgnoreCase), end)
        && !(int.Parse(from.Groups[1].Value, CultureInfo.InvariantCulture) % 12 == end.Hour % 12 && from.Groups[2].Value == till.Groups[2].Value);

    /// <summary>The hour stands in the words, in digits or in Chinese numbers, whatever its half of the day.</summary>
    private static bool HourIsSaid(string said, TimeOnly t)
    {
        var (a, b) = (t.Hour % 12 == 0 ? 12 : t.Hour % 12, t.Hour);
        var zh = a switch { 2 => "二|两", <= 10 => "一二三四五六七八九十".Substring(a - 1, 1), _ => "十" + "一二".Substring(a - 11, 1) };
        const string front = @"(?<![\d:：.十]|\d\s*月)";
        return t.Minute == 0
            ? Regex.IsMatch(said, $@"{front}(?:(?:0?{a}|{b})(?!\d|\s*点|[:：.]\d|st|nd|rd|th|[号日月周个]|\s*(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec|hours?|hrs?|minutes?|mins?|days?|weeks?))|(?:0?{a}|{b}|{zh})\s*点(?:钟|整)?(?![\d半一二三四五六七八九十零]))", Loose)
            : Regex.IsMatch(said, $@"{front}(?:0?{a}|{b}|{zh})(?:\s*[:：.点]\s*{t.Minute:00}(?!\d){(t.Minute == 30 ? @"|\s*点半" : string.Empty)})", Loose);
    }

    private static bool SameClock(string a, string b) =>
        a.Split(':') is [var h1, var m1] && b.Split(':') is [var h2, var m2] && int.TryParse(h1, out var x) && int.TryParse(h2, out var y) ? x % 12 == y % 12 && m1 == m2 : a == b;

    private static string? VerbOf(string s, bool chinese)
    {
        if (chinese)
        {
            if (s.StartsWith("加个任务", StringComparison.Ordinal)) return "task";
            if (s.Contains("的备注写", StringComparison.Ordinal) || !s.StartsWith('加') && !s.StartsWith('把') && NtNoteZh.IsMatch(s)) return "note";
            if (MeantWeekly.IsMatch(s)) return "weekly";
            if (MeantOffPlan.IsMatch(s)) return "plan";
            if (s.StartsWith("撤销", StringComparison.Ordinal)) return "undo";
            if (s.StartsWith("删掉", StringComparison.Ordinal)) return "delete";
            if (s.StartsWith("不要", StringComparison.Ordinal) && s.Contains("卡片", StringComparison.Ordinal)) return "drop";
            if (s.StartsWith('加')) return "add";
            if (Regex.IsMatch(s, "^给.+排个?学习计划")) return "plan";
            if (Regex.IsMatch(s, "做完了$|完成了$")) return "done";
            if (Regex.IsMatch(s, "的(?:名字|标题)改(?:成|为|叫)")) return "rename";
            if (Regex.IsMatch(s, "的地点(?:写|改成|是)")) return "place";
            return Regex.IsMatch(s, "^把.+(?:改到|改成|提前|推迟|挪到|延长|缩短)|提前.+开始") ? "move" : null;
        }

        if (MeantWeekly.IsMatch(s)) return "weekly";
        if (MeantOffPlan.IsMatch(s)) return "plan";
        if (Regex.IsMatch(s, @"^add\s+a\s+note\s+to\b", RegexOptions.IgnoreCase)) return "note";
        return MeantOrderEn.Match(s) is { Success: true } m ? Regex.Replace(m.Groups["verb"].Value.ToLowerInvariant(), @"\s+", " ") switch
        {
            "add" => "add", "undo" => "undo", "delete" => "delete", "drop the card" => "drop", "rename" => "rename", "mark" => "done", "set the place of" => "place", "make a study plan for" => "plan",
            "move" or "start" or "make" => "move", _ => "task",
        } : null;
    }

    // "Make yoga every week.", 「瑜伽每周都加。」; "Leave Sunday out of the study plan.", 「学习计划里周日不排。」
    private static readonly Regex
        MeantWeekly = new(@"^(?:make|repeat|set)\s+(?<x>.+?)\s+(?:repeat\s+)?every\s+week$|^(?:把|让)?(?<x>.+?)(?:以后)?每(?:周|个?星期|个?礼拜)(?:都|也)?(?:加|有|放|重复|来|排)(?:上|一次|一遍)?$", Loose),
        MeantOffPlan = new(@"^leave\s+(?<d>.+?)\s+out\s+of\s+the\s+(?:study\s+)?plan$|^(?:学习)?计划(?:里|中)?(?:不要?排|别排)?(?<d>[^，,。]{2,10}?)(?:不要?排|别排|不学)?$", Loose);

    /// <summary>
    /// The sentence that adds a thing, as a change of the one thing of that name and of that kind that is still to come or waits as a card; null where it is a new thing. An hour for a
    /// task is time to work on it, so a task is only changed by a task and an entry by an entry. Only what this sentence itself says is changed: a day it did not say, and the thing does
    /// not have, was made up by the reading; and where it says only how long, the day and the hour stay.
    /// </summary>
    private string? ItIsThere(string s, string verb, string said, List<(string Said, string Answer)> before, bool chinese, List<MeaningLine> lines, DateTime today)
    {
        var name = NewName(s, chinese);
        if (name.Length < 2 || lines.Where(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && (l.Card || l.Day is not { } on || on >= today)).ToList() is not [var it]) return null;
        var task = MeantTaskLine(it) || it.TaskCard;
        if ((verb == "task" || MeantTaskLead.IsMatch(s)) != task) return null;
        // "saturday morning like half nine to half ten put it as a proper thing", with the task of that name waiting: time for it in the calendar, from one hour to another
        if (NwReader && task && MeantFromTo.IsMatch(s)) return null;
        // "one more of them this week", and the day comes in the next sentence: still one more. A card that waits was made by the sentence before, whatever that one said of more
        // 「店长让我今天顶班，下午两点到六点，帮我加上」, with tomorrow's shift in the calendar: "add" is said, and a new one is put down
        if (PutsDown(said) && !it.Card) return null;
        if (MeantSecondOne.IsMatch(said) || NwReader && ArLikeIt.IsMatch(said) || !it.Card && before.Count > 0 && MeantSecondOne.IsMatch(before[^1].Said) || before.Any(b => MeantNoneDeleted.IsMatch(b.Answer))) return null;
        if (s.IndexOf(name, StringComparison.OrdinalIgnoreCase) is not (>= 0 and var at)) return null;
        List<DateTime> DaysOf(string words) => [.. ImageEvents.DatesIn(IntentFrame.WithMonth(RelativeDates.SpelledOut(words, today), today), today).Select(d => d.Date.Date).Distinct()];
        var saidDays = DaysOf(said);
        var clockSaid = IntentFrame.AllTimes(IntentFrame.WithMonth(RelativeDates.SpelledOut(said, today), today)).Count > 0;
        if (!task && saidDays.Count == 0 && !clockSaid && MinutesSaid(said) is { } howLong && howLong > TimeSpan.Zero && howLong < TimeSpan.FromHours(13))
        {
            var minutes = (int)howLong.TotalMinutes;
            return chinese ? $"把{it.Name}改成{(minutes % 60 == 0 ? $"{minutes / 60}个小时" : $"{minutes}分钟")}" : $"Make {it.Name} {(minutes % 60 != 0 ? $"{minutes} minutes" : minutes == 60 ? "1 hour" : $"{minutes / 60} hours")} long";
        }

        var rest = Regex.Replace(s[(at + name.Length)..].Trim(' ', ',', '，', '.', '。'), chinese ? "截止$" : @"^(?:on|at|by|due(?:\s+on)?)\s+", string.Empty, RegexOptions.IgnoreCase).Trim();
        if (rest.Length == 0 || Regex.IsMatch(rest, @"^(?:from\b|all\s+day\b|全天)", RegexOptions.IgnoreCase)) return null;
        // "due the 28th now": the number of the day was said, also where the words around it are none that a date is read from
        var numbers = NumbersIn(said);
        if (saidDays.Count == 0 && !clockSaid && BareHourIn(said) is null && numbers.Count == 0) return null;
        if (DaysOf(rest).Any(d => !saidDays.Contains(d) && !numbers.Contains(d.Day) && it.Day?.Date != d)) return null;
        return chinese ? $"把{it.Name}改到{rest}" : $"Move {it.Name} to {rest}";
    }

    private static readonly Regex
        MeantSecondOne = new(@"\b(?:another|one\s+more|more|also|too|as\s+well|again|extra|second|additional|both|other)\b|再|也|又|还[有要得]|另|多[一加个]|加一", Loose),
        // the answer to a deletion that was asked for (FrameFlow.cs, DeleteOnCalendar and its kin)
        MeantNoneDeleted = new(@"没有删任何|not\s+deleted\s+anything|tidak\s+memadam", Loose);

    /// <summary>What a new thing is called in a plain sentence of the known form.</summary>
    private static string NewName(string s, bool chinese)
    {
        if (chinese) return Regex.Match(s, "^加(?:个任务\\s*[：:]|一个(?!人))?\\s*(?<n>[^，,]+)") is { Success: true } z ? z.Groups["n"].Value.Trim() : string.Empty;
        return Regex.Match(s, @"^add\s+(?:a\s+task\s*:\s*)?(?<n>.+?)(?:,\s*(?:due|all\s+day)\b|\s+(?:on|at|from|due|by)\s+(?=\S*\d|mon|tue|wed|thu|fri|sat|sun|(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\.?\s+\d|tomorrow|today|tonight|next|this|the\s+(?:\d|(?:first|second|third|fourth|fifth|sixth|seventh|eighth|ninth|tenth|last|day|same|weekend|morning|afternoon|evening|night)\b)|noon)|\s+(?:tomorrow|today|tonight|(?:this|next)\s+(?:mon|tue|wed|thu|fri|sat|sun)\w*)\b|$)", RegexOptions.IgnoreCase) is { Success: true } e ? Regex.Replace(e.Groups["n"].Value.Trim(), @"\s+(?:on|at|(?:some\s?time\s+)?(?:next|this|the)\s+(?:week|month)|some\s?time)$", string.Empty, Loose) : string.Empty;
    }

    private static IEnumerable<string> WordsOf(string name, bool chinese) => chinese && name.Any(SearchTerms.IsCjk)
        ? Enumerable.Range(0, Math.Max(1, name.Length - 1)).Select(i => name.Substring(i, Math.Min(2, name.Length - i)))
        : Regex.Matches(name, "[A-Za-z0-9]{3,}").Select(m => m.Value).DefaultIfEmpty(name);

    private static readonly Dictionary<string, int> NumberWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10, ["eleven"] = 11, ["twelve"] = 12, ["noon"] = 12, ["midday"] = 12, ["midnight"] = 12, ["lunch"] = 12,
    };

    /// <summary>Every number said, in digits or in words.</summary>
    private static HashSet<int> NumbersIn(string text)
    {
        var found = Regex.Matches(text, @"\d{1,4}").Select(m => int.Parse(m.Value, CultureInfo.InvariantCulture)).ToHashSet();
        foreach (Match m in Regex.Matches(text, "[A-Za-z]+")) if (NumberWords.TryGetValue(m.Value, out var n)) found.Add(n);
        foreach (Match m in Regex.Matches(text, "[零一二两三四五六七八九十]{1,3}")) if (SpokenTimes.NumberIn(m.Value) is { } n) found.Add(n);
        if (Regex.IsMatch(text, "中午|半夜|零点")) found.Add(12);
        return found;
    }
}

public static partial class FrameMessages
{
    /// <summary>12-26: something only the web, an office or the student can do or know, that no other line names.</summary>
    public static string T340() => PromptLanguage.A("这件事我在这里办不到，也查不到：我只用这台电脑上的日历、任务和资料。你自己办好或问到以后告诉我，我可以帮你记下来。",
        "I can't do that or look it up from here: I only work with the calendar, tasks and files on this computer. Once you have done it or found out, tell me and I can note it down for you.",
        "Saya tidak dapat melakukannya atau menyemaknya dari sini: saya hanya menggunakan kalendar, tugas dan fail pada komputer ini. Setelah anda selesai atau mendapat tahu, beritahu saya dan saya boleh mencatatkannya untuk anda.");

    /// <summary>12-26: a whole piece of work that is to be handed in.</summary>
    public static string T344() => PromptLanguage.A(
        "整份作业、报告我不替你写，交上去的要是你自己的东西。我可以帮你列提纲、想思路，也可以看你写好的部分：把那一段贴过来就行。",
        "I won't write a whole assignment or report for you: what you hand in has to be your own work. I can help with an outline or ideas, or look at a part you have written: paste it here.",
        "Saya tidak akan menulis keseluruhan tugasan atau laporan untuk anda: apa yang diserahkan mestilah kerja anda sendiri. Saya boleh bantu dengan rangka atau idea, atau melihat bahagian yang sudah anda tulis: tampalkannya di sini.");
}
