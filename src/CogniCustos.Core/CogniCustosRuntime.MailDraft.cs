using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>F9 (12-24): a message to somebody is written at once when what it is to say was said; the program asks only when it was not.</summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>The request the program has just asked "what should it say?" about; the next sentence may answer it, any other ends it.</summary>
    private string? _letterAsked;

    /// <summary>This turn's message for somebody else whose words stand elsewhere than behind "说" or "saying"; the model writes it (R4).</summary>
    private (string Message, (string Request, string Text) Parts)? _letter;

    /// <summary>Null: no letter, or one the model writes, and the turn goes on.</summary>
    /// <param name="before">What the turn before asked about (<see cref="_letterAsked"/>).</param>
    /// <param name="wrote">The text of the turn before: "再短一点" after the question is still about that one.</param>
    private async Task<ChatReply?> LetterAskedAsync(string message, string? before, string? wrote, CancellationToken ct)
    {
        if (CurrentFrame is { Waiting: "title" } && !MailDraft.AsksMe(message)) return null;   // it is the name that was asked for
        // 「把小组会改到周四，帮我通知一下组员」: the move comes first (12-25)
        if (WorkNow.OrderFirst(message) && ThenTells.Match(message) is { Success: true } both && TellsOthers.IsMatch(both.Groups["b"].Value)) return null;
        var whole = before is null ? message : MailDraft.GoesOn(before, message) ?? message;
        if (MailDraft.Read(whole) is not { } letter)
        {
            if (!ReferenceEquals(whole, message) && WorkNow.TextFor(whole) is { } told) _letter = (message, told);
            return null;
        }

        // a reason the program has no English words for is put into English by a model big enough, and the letter stays the program's: asked for the whole of it, the 3B gave
        // the one sentence back ("The pipes in my house burst, so I cannot go to class on Monday.", 12-25); the smallest one leaves it out, so there it stays a blank
        string? reason = null;
        if (letter is { InEnglish: true, Kind: MailDraft.Kind.Leave or MailDraft.Kind.Later } && CanAskWhere && MailDraft.WhyUnknown(letter) is { } unknown
            && await TranslateAnswerAsync(unknown, "en", ct: ct).ConfigureAwait(false) is { } put && MailDraft.IsReason(put)) reason = put.Trim();
        switch (letter.Kind)
        {
            case MailDraft.Kind.Nothing:
                _letterAsked = whole;
                _wrote = wrote;
                return LetterReply(message, WorkNow.Sends(letter.Request) ? FrameMessages.CannotDo(OutsideAsk.Deed.Send) : FrameMessages.T160(), []);
            case MailDraft.Kind.Other:
                _letter = (message, (letter.Request, letter.Says));
                return null;
            case var _ when LetterLacks(letter, message) && LeavesOver: return LeftOver();
            default:
                var text = MailDraft.Write(letter, FrameClock().Date, reason);
                Log?.Invoke($"a letter written by the program: {letter.Kind}{(reason is null ? string.Empty : ", its reason put into English by the model")}");
                var reply = LetterReply(message, text, [FrameMessages.T161(text.Contains(MailDraft.Blank, StringComparison.Ordinal))]);
                _wrote = text;   // "再短一点" is about it
                return reply;
        }
    }

    /// <summary>
    /// The letter of the program would have a blank for the reason, and more was said than that somebody wants leave: 「帮我写条消息跟小组长请假 周二要去医院复查」 (12-28). What was heard has it, and the
    /// trained writer writes it.
    /// </summary>
    private bool LetterLacks(MailDraft.Letter letter, string said)
    {
        if (!NwReader || letter is not { Kind: MailDraft.Kind.Leave or MailDraft.Kind.Later, Says.Length: 0 }) return false;
        var rest = System.Text.RegularExpressions.Regex.Replace(ContentWords(said.Replace(letter.Request, " ", StringComparison.Ordinal)),
            @"请(?:个|一天|半天)?[病事]?假|缺席|延期|晚交|不去|不能|去不了|\b(?:leave|day\s+off|absent|miss|class(?:es)?|extension|late|off|take|i|we|want|need|to|will|be|the|a|an|my|on|for|from|please|cannot|can['’]?t|not)\b|[\s\p{P}想要我的了吧在那天]", string.Empty,
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return rest.Length >= (said.Any(SearchTerms.IsCjk) ? 2 : 4);
    }

    private ChatReply LetterReply(string message, string answer, IReadOnlyList<string> notes)
    {
        if (CurrentFrame is { } idle) idle.Idle++;
        var route = new RouteTrace("chat", "letter", null, "", 0, [], null, true, false, null, null);
        Remember(message, answer, withOwnNotes: false);
        RecordRequest(message, new Trace { Model = "program:letter" }, answer, route);
        return new ChatReply(answer, notes) { ByProgram = true, Route = route };
    }

    /// <summary>No model wrote it: the student's own words with a greeting and a place for the name, instead of "that did not come out right".</summary>
    private static ChatReply PlainLetter((string Request, string Text) parts)
    {
        if (!parts.Text.Any(SearchTerms.IsCjk)) parts = (parts.Request, Tidied(parts.Text));   // "im sick" is "I'm sick" on paper
        // a text message to a friend is one line (C59, 12-24), and no letter with a greeting, thanks and lines between them
        var text = WorkNow.IsLetter(parts.Request) ? MailDraft.Plain(parts.Request, parts.Text, MailDraft.Recipient(parts.Request), true)
            : MailDraft.IsToAFriend(parts.Request) ? MailDraft.Greeted(MailDraft.ToThem(MailDraft.Plain(parts.Request, parts.Text, string.Empty, false)), parts.Request, parts.Text)
            : MailDraft.Plain(parts.Request, parts.Text, MailDraft.Recipient(parts.Request), false);
        var notes = new List<string> { FrameMessages.T161(text.Contains(MailDraft.Blank, StringComparison.Ordinal)) };
        if (MailDraft.NotAsAsked(parts.Request, text))
            notes.Insert(0, PromptLanguage.A("这是你自己的话，还没有写成你要的语言：这一次没有模型写出来。", "These are your own words, not yet in the language you asked for: no model wrote it this time.",
                "Ini kata-kata anda sendiri, belum dalam bahasa yang anda minta: tiada model yang menulisnya kali ini."));
        // "beritahu mereka mesyuarat ditukar ke hari Khamis": a greeting in the language of the words
        if (AnswerLanguage.IsMalaySaid(parts.Text) && text.StartsWith("Hi! ", StringComparison.Ordinal)) text = "Hai! " + text[4..];
        if (text.Length > 4 && text.StartsWith("Hi! ", StringComparison.Ordinal) && char.IsLower(text[4])) text = text[..4] + char.ToUpperInvariant(text[4]) + text[5..];
        return new ChatReply(text, notes) { ByProgram = true };
    }
}
