using System.Text.RegularExpressions;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>Design 41, R5: the days a mail question is about; the names say them in the answer ("最近 7 天", "in the last 7 days").</summary>
public sealed record MailRange(DateTime Since, DateTime Until, string Zh, string En, bool Said)
{
    public string Name => PromptLanguage.A(Zh, En, Ms);

    /// <summary>The same days in Malay (design 49, 5-2 R2).</summary>
    public string Ms => MalayDates.MailRange(En, Since);
}

/// <summary>Design 41, R2–R4: what the program makes of a sentence that may be about the student's mail.</summary>
public enum MailJudgement
{
    /// <summary>Not about the student's mail; the turn goes on as usual.</summary>
    None,

    /// <summary>R3: plainly asks to read it; the program answers.</summary>
    Read,

    /// <summary>R4: the program cannot tell; the model on this computer answers read, write or other.</summary>
    Ask,
}

/// <summary>
/// Design 41: a question about the mail the student received, answered by the program from the mail ledger, never by a model.
/// Pure functions: whether the sentence names mail at all (R2), whether the program can tell on its own that it asks to read the
/// student's mail (R3), and the one word the model on this computer may answer when it cannot (R4).
/// </summary>
public static class MailQuestion
{
    /// <summary>R2: the sentence names mail.</summary>
    private static readonly Regex MailWord = new(
        @"邮件|电邮|来信|收件箱|邮箱|(?<![A-Za-z])(?:e-?mails?|mails?|inbox(?:es)?|e-?mels?)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// R3: words that mean writing, answering, sending, drafting or translating one. "发来", "发给我" and "给我发" are R3's own words
    /// for mail received, so they are taken out first; "写" stays ("老师发给我的邮件写了什么" goes to R4, as R3 says).
    /// </summary>
    private static readonly Regex WriteWord = new(
        @"写|回|发|起草|翻译|(?<![A-Za-z])(?:write|writing|reply|replies|replying|respond|send|sending|draft|drafting|compose|translate|forward)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex ReceivedForms = new(@"发来|发给我|给我发", RegexOptions.CultureInvariant);

    /// <summary>R3: the time words.</summary>
    private static readonly Regex TimeWord = new(
        @"最近|新|刚|今天|昨天|这周|这个?星期|这礼拜|上周|上个?星期|(?<![A-Za-z])(?:latest|recent|recently|new|newest|today|yesterday|this\s+week|last\s+(?:week|e-?mails?|mails?))(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// R2, R3, read 12-17: a sentence that names a sender but no mail asks about mail only when something was sent to the student or
    /// a letter is named ("Dr Lim 发来的信讲什么", "Dr Lim 那封信讲了啥"); "图书馆几点关门", "USM 的期末考试什么时候" or "Ahmad 今天来上课吗"
    /// with such a sender in the ledger are not about mail, and no model is asked.
    /// </summary>
    private static readonly Regex SentWord = new(
        @"发来|发给我|给我发|寄来|(?:封|的)信(?![息用心号任念仰誉封])|(?<![A-Za-z])(?:sent|send)\s+(?:me|us|to\s+me|to\s+us)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>R3, read 12-17, the asking half of <see cref="DoubtWord"/>: how, why, a way, a difference.</summary>
    private const string AskWords = @"怎么|怎样|如何|为什么|为啥|办法|区别|(?<![A-Za-z])(?:how|why|difference)(?![A-Za-z])";

    /// <summary>R3, read 12-17, the account half of <see cref="DoubtWord"/>: the mailbox's password, login and settings.</summary>
    private const string AccountWords = @"密码|登录|登入|设置|(?<![A-Za-z])(?:password|passwords|log\s*in|login|sign\s*in|set\s*up|setup|settings?)(?![A-Za-z])";

    /// <summary>
    /// R3, read 12-17: asking how, why, for a way, for a difference, or about the mailbox's password, login and settings is not plain
    /// ("我的邮箱密码忘了怎么办", "my email password is wrong"); R4 decides. The two halves are kept apart for R8 (Fable 12-19, pending
    /// list line 1251): <see cref="Pointed"/> lets the asking half through when the sentence names one mail.
    /// </summary>
    private static readonly Regex DoubtWord = new(AskWords + "|" + AccountWords, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex AskWord = new(AskWords, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex AccountWord = new(AccountWords, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>R3: the words for mail received.</summary>
    private static readonly Regex ReceivedWord = new(
        @"收到|发来|发给我|给我发|有没有|有什么|我的|(?<![A-Za-z])(?:received|got|any|my)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// R5: words of a sender's name that name nobody in particular: titles, roles and the common words of an office's name, so that
    /// "help me with deadlock" is not read as naming "IT Help Desk".
    /// </summary>
    private static readonly HashSet<string> NoNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "admin", "noreply", "no", "reply", "do", "not", "info", "support", "team", "office", "mail", "email", "service",
        "services", "notification", "notifications", "system", "student", "students", "staff", "dr", "mr", "mrs", "ms", "prof",
        "sir", "madam", "miss", "and", "of", "for", "to", "in", "on", "at", "it", "hr", "ict", "help", "desk", "affairs", "center",
        "centre", "school", "university", "college", "library", "department", "dept", "faculty", "course", "courses", "news",
        "newsletter", "update", "updates", "account", "accounts", "security", "alert", "alerts", "unit", "division", "portal",
        "online", "learning", "academic", "registrar", "registry", "admission", "admissions", "finance", "career", "careers",
        "event", "events", "club", "society", "union", "group", "my", "your", "new", "pusat", "jabatan", "bahagian", "sistem",
    };

    /// <summary>
    /// Fable 12-17 on 41-1 ③: words asking to be told or shown. With R3's direct reading they list mail even where the rules sorted
    /// the sentence to the guide ("能不能告诉我最近的邮件说了什么"); "告诉我邮件怎么设置" asks how, so R3 never reads it directly.
    /// </summary>
    private static readonly Regex ShowWord = new(
        @"告诉我|给我看|看看|列出|念一下|(?<![A-Za-z])(?:tell\s+me|show\s+me|read\s+me)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>41-1 ②, read by line C: a request to write, draft or reply to a mail ("帮我写一封邮件告诉老师我的报告晚交").</summary>
    private static readonly Regex DraftAsk = new(
        @"(?:帮我|请|麻烦你?|给我)\s*(?:写|起草|草拟|拟|回复|回)|(?:写|起草|草拟|回复)\s*(?:一)?[封个条]|^\s*(?:写|起草|草拟|回复)"
        + @"|(?<![A-Za-z])(?:write|draft|compose|reply\s+to|answer)\s+(?:an?\s+|the\s+|my\s+|this\s+|that\s+)?(?:e-?mails?|mails?|letters?|messages?|reply)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex LatinWord = new(@"[A-Za-z][A-Za-z'\-]*", RegexOptions.CultureInvariant);
    private static readonly Regex HanRun = new(@"[一-鿿]{2,}", RegexOptions.CultureInvariant);

    /// <summary>R2: the sentence names mail, or a sender found in the ledger.</summary>
    public static bool Entry(string? message, IEnumerable<string> senders) =>
        !string.IsNullOrWhiteSpace(message) && (MailWord.IsMatch(message) || NamedSenders(message, senders).Count > 0);

    /// <summary>41-1 ③: the sentence asks to be told or shown something.</summary>
    public static bool AsksToShow(string? message) => !string.IsNullOrWhiteSpace(message) && ShowWord.IsMatch(message);

    /// <summary>
    /// Fable 12-17 on 41-1 ②, read by line C: when R4 cannot answer (a time-out, a failure, no model on this computer), a sentence
    /// that names mail and one of R3's marks of the student's own mail (a time word or a date, a word for mail received, a sender of
    /// the ledger or of the important list), and asks neither how, why or about the mailbox itself nor for one to be written, lists
    /// the ledger: an answer made up about the student's mail ("没有 Dr Lim 的邮件") is worse than a slow one. "What is email
    /// spoofing?" and "帮我写一封邮件给老师请假" have no such mark and go on as before.
    /// </summary>
    public static bool AboutOwnMail(string? message, IEnumerable<string> senders, IEnumerable<string> important, DateTime today)
    {
        if (string.IsNullOrWhiteSpace(message) || !MailWord.IsMatch(message) || DoubtWord.IsMatch(message) || DraftAsk.IsMatch(message)) return false;
        return TimeWord.IsMatch(message) || ImageEvents.DatesIn(message, today).Count > 0 || ReceivedWord.IsMatch(message)
               || NamedSenders(message, senders).Count > 0 || NamedSenders(message, important).Count > 0;
    }

    /// <summary>R3: the program decides on its own that the sentence asks to read the student's mail.</summary>
    public static bool Direct(string? message, IEnumerable<string> senders, IEnumerable<string> important, DateTime today) =>
        Judge(message, senders, important, today) == MailJudgement.Read;

    /// <summary>
    /// R2–R4: not about the student's mail; plainly asks to read it (R3); or the model on this computer is asked (R4). R3: it names
    /// mail or a sender, says nothing of writing one, and has a time word or a date the program reads, a word for mail received, or
    /// a sender from the ledger or the list of important senders. Read 12-17: a sentence that asks how, why, for a way or about the
    /// mailbox itself is left to R4; a sender named without any mail needs a word for something sent or a letter, or it is not
    /// about mail at all ("Did Dr Lim send me anything?" has one, and a word for writing too: R4).
    /// </summary>
    public static MailJudgement Judge(string? message, IEnumerable<string> senders, IEnumerable<string> important, DateTime today)
    {
        if (string.IsNullOrWhiteSpace(message)) return MailJudgement.None;
        // 12-24 (E30): one the student is to send is no mail received, whatever "my" or a sender's name stands in the sentence
        if (WorkNow.OwnLetter(message)) return MailJudgement.None;
        var named = NamedSenders(message, senders);
        var mail = MailWord.IsMatch(message);
        if (!mail && named.Count == 0) return MailJudgement.None;
        var unclear = WriteWord.IsMatch(ReceivedForms.Replace(message, " ")) || DoubtWord.IsMatch(message);
        if (!mail) return !SentWord.IsMatch(message) ? MailJudgement.None : unclear ? MailJudgement.Ask : MailJudgement.Read;
        if (unclear) return MailJudgement.Ask;
        return TimeWord.IsMatch(message) || ImageEvents.DatesIn(message, today).Count > 0 || ReceivedWord.IsMatch(message)
               || named.Count > 0 || NamedSenders(message, important).Count > 0
            ? MailJudgement.Read
            : MailJudgement.Ask;
    }

    /// <summary>
    /// R5: the senders the sentence names, by word: a Chinese name of two characters or more, or one whole Latin word of the name
    /// that is not a title or a role ("the", "admin", "noreply", "Dr"…). An address counts only written out in full, so that "lim"
    /// in "lim x→0" does not name lim.wh@….
    /// </summary>
    public static IReadOnlyList<string> NamedSenders(string? message, IEnumerable<string> senders)
    {
        var text = message ?? string.Empty;
        var found = new List<string>();
        foreach (var sender in senders)
        {
            if (string.IsNullOrWhiteSpace(sender) || found.Contains(sender, StringComparer.OrdinalIgnoreCase)) continue;
            if (sender.Contains('@'))
            {
                if (text.Contains(sender.Trim(), StringComparison.OrdinalIgnoreCase)) found.Add(sender);
                continue;
            }

            var name = sender;
            var named = HanRun.Matches(name).Any(m => text.Contains(m.Value, StringComparison.Ordinal))
                        || LatinWord.Matches(name).Select(m => m.Value.Trim('\'', '-'))
                            .Where(w => w.Length >= 2 && !NoNames.Contains(w))
                            .Any(w => SaysWord(text, w));

            if (named) found.Add(sender);
        }

        return found;
    }

    /// <summary>A name's word written as a whole word; a capitalised name ("Lim") only when the sentence writes it capitalised too.</summary>
    private static bool SaysWord(string text, string word) =>
        Regex.Matches(text, @"(?<![A-Za-z])" + Regex.Escape(word) + @"(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
            .Any(m => !char.IsUpper(word[0]) || char.IsUpper(m.Value[0]));

    // ---------- R5: which mails ----------

    private static readonly Regex TodayWord = new(@"今天|今日|(?<![A-Za-z])today(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex YesterdayWord = new(@"昨天|昨日|(?<![A-Za-z])yesterday(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ThisWeekWord = new(@"这周|本周|这个?星期|这礼拜|(?<![A-Za-z])this\s+week(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex LastWeekWord = new(@"上周|上个?星期|上礼拜|(?<![A-Za-z])last\s+week(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>R5: the days the sentence asks about, or the last 7 days; <see cref="MailRange.Said"/> when the sentence named them.</summary>
    public static MailRange RangeOf(string message, DateTime today)
    {
        today = today.Date;
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        if (TodayWord.IsMatch(message)) return new MailRange(today, today, "今天", "today", true);
        if (YesterdayWord.IsMatch(message)) return new MailRange(today.AddDays(-1), today.AddDays(-1), "昨天", "yesterday", true);
        if (LastWeekWord.IsMatch(message)) return new MailRange(monday.AddDays(-7), monday.AddDays(-1), "上周", "last week", true);
        if (ThisWeekWord.IsMatch(message)) return new MailRange(monday, today, "这周", "this week", true);
        // a day after today is what a mail is about ("说明天考试的邮件"), not when it came
        if (ImageEvents.DatesIn(message, today).Select(d => d.Date.Date).Where(d => d <= today).ToList() is [var day, ..])
            return new MailRange(day, day, AnswerDates.Date(day, today, "zh"), "on " + AnswerDates.Date(day, today, "en"), true);
        return new MailRange(today.AddDays(-6), today, "最近 7 天", "in the last 7 days", false);
    }

    private static readonly Regex AssignmentWord = new(
        @"作业|要交|交的|提交|截止|(?<![A-Za-z])(?:assignments?|homework|due|deadlines?|submit|submission)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex ExamWord = new(
        @"考试|测验|小测|期中|期末|(?<![A-Za-z])(?:exams?|quiz(?:zes)?|tests?|midterms?)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex ChangeWord = new(
        @"改时间|改期|调课|换教室|换课室|延期|推迟|改到|(?<![A-Za-z])(?:reschedul\w*|postpon\w*|moved|venue\s+change|change\s+of\s+venue|time\s+change)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>R5: the kind of mail the sentence asks for (the ledger's imp_topic: assignment, exam, change), or null.</summary>
    public static string? CategoryOf(string message) =>
        AssignmentWord.IsMatch(message) ? "assignment" : ExamWord.IsMatch(message) ? "exam" : ChangeWord.IsMatch(message) ? "change" : null;

    /// <summary>R5: the kind's name in the answer's language.</summary>
    public static string CategoryName(string category) => category switch
    {
        "assignment" => PromptLanguage.A("作业", "assignments"),
        "exam" => PromptLanguage.A("考试", "exams"),
        _ => PromptLanguage.A("改时间", "time changes"),
    };

    /// <summary>R5: the same subject from the same sender is listed once, the newest (the rows come newest first).</summary>
    public static IReadOnlyList<MailFacts> Newest(IEnumerable<MailFacts> rows) => rows
        .GroupBy(r => (Subject: r.Subject.Trim().ToLowerInvariant(), Sender: r.SenderAddress.Trim().ToLowerInvariant()))
        .Select(g => g.First())
        .OrderByDescending(r => r.SentAt)
        .ToList();

    /// <summary>R5: a mail from one of the senders the sentence named (by the ledger's name or address).</summary>
    public static bool From(MailFacts mail, IReadOnlyCollection<string> named) =>
        named.Any(n => string.Equals(n, mail.SenderName, StringComparison.OrdinalIgnoreCase)
                       || string.Equals(n, mail.SenderAddress, StringComparison.OrdinalIgnoreCase));

    // ---------- R6, R8: one mail ----------

    /// <summary>R6: the card the mail made, as it is now; null when it made none.</summary>
    public static string? CardState(ProposalStatus? status, bool undone = false) => status switch
    {
        ProposalStatus.Rejected when undone => PromptLanguage.A("写进日历后又撤销了", "added to the calendar, then undone"), // design 48, 4-3
        ProposalStatus.Pending => PromptLanguage.A("还在待确认里", "still under To confirm"),
        ProposalStatus.Approved => PromptLanguage.A("已写进日历", "written to the calendar"),
        ProposalStatus.Rejected => PromptLanguage.A("已忽略", "ignored"),
        _ => null,
    };

    /// <summary>
    /// R6: one mail in the answer: when it came, who sent it, its subject (as written, never translated); the AI summary or the
    /// first 80 characters; what the program found in it (design 28, R21: date, time, place) and the card's state.
    /// </summary>
    public static string Entry(int number, MailFacts mail, string? card, DateTime today)
    {
        var sent = mail.SentAt is { } at ? AnswerDates.Stamp(at.LocalDateTime, today) : PromptLanguage.A("日期不明", "no date");
        var sender = string.IsNullOrWhiteSpace(mail.SenderName) ? mail.SenderAddress : mail.SenderName.Trim();
        var lines = new List<string> { $"{number}. {sent} · {sender} · {OneLine(mail.Subject)}" };
        lines.Add(mail.Summary is { Length: > 0 } summary
            ? "   " + PromptLanguage.A("AI 摘要：", "AI summary: ") + OneLine(summary)
            : "   " + PromptLanguage.A("开头：", "Opening: ") + Cut(OneLine(mail.Preview), 80));
        var found = new List<string>();
        if (DateTime.TryParseExact(mail.FoundDate, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var day))
            found.Add(mail.FoundClock is { Length: > 0 } clock ? AnswerDates.When(day, clock, mail.FoundEnd, false, today) : AnswerDates.Day(day, today));
        else if (mail.FoundClock is { Length: > 0 } clockOnly) found.Add(AnswerDates.Range(clockOnly, mail.FoundEnd));
        if (mail.FoundPlace is { Length: > 0 } place) found.Add(OneLine(place));
        if (card is not null) found.Add(card);
        // the mail report's own words for this line (Mail.Facts.Label: 程序抽出的 / Extracted by the app)
        if (found.Count > 0) lines.Add("   " + PromptLanguage.A("程序抽出的：", "Extracted by the app: ") + string.Join(" · ", found));
        return string.Join("\n", lines);
    }

    /// <summary>R8: one mail in full: R6, then its links' host names, its attachments' names and all of its opening text.</summary>
    public static string Detail(int number, MailFacts mail, string? card, DateTime today)
    {
        var lines = new List<string> { Entry(number, mail, card, today) };
        if (mail.LinkHosts.Count > 0) lines.Add("   " + PromptLanguage.A("链接（只写主机名）：", "Links (host names only): ") + string.Join(PromptLanguage.A("、", ", "), mail.LinkHosts));
        if (mail.Attachments.Count > 0) lines.Add("   " + PromptLanguage.A("附件：", "Attachments: ") + string.Join(PromptLanguage.A("、", ", "), mail.Attachments.Select(OneLine)));
        if ((mail.Summary is { Length: > 0 } && OneLine(mail.Preview).Length > 0) || OneLine(mail.Preview).Length > 80)
            lines.Add("   " + PromptLanguage.A("开头全文：", "Opening text: ") + OneLine(mail.Preview));
        return string.Join("\n", lines);
    }

    private static readonly Regex Spaces = new(@"\s+", RegexOptions.CultureInvariant);

    /// <summary>R10, 3: the ledger's words are shown as words on one line, nothing more.</summary>
    private static string OneLine(string? text) => Spaces.Replace(text ?? string.Empty, " ").Trim();

    private static string Cut(string text, int max)
    {
        var info = new System.Globalization.StringInfo(text);
        return info.LengthInTextElements <= max ? text : info.SubstringByTextElements(0, max) + "…";
    }

    // ---------- R8, R9: the next sentence about the mails just listed ----------

    // read 12-17: "第二封" always; "第二个" / "第二条" only when nothing follows it or what follows is about the mail
    // ("第二个详细说说", "第二条加进日历"), so "第二个星期的作业" is not the second mail
    private static readonly Regex OrdinalZh = new(
        @"第\s*([一二三四五1-5])\s*(?:封|(?:个|條|条)(?=$|[\s，。,.!?！？、]|呢|吗|是|的|详细|具体|说|讲|写|加|放|记|内容|什么|啥|邮件|信|那|这))",
        RegexOptions.CultureInvariant);
    private static readonly Regex OrdinalEn = new(
        @"(?<![A-Za-z])(first|second|third|fourth|fifth|1st|2nd|3rd|4th|5th)\s+(?:one|e-?mail|mail|message)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex LastOne = new(@"最后(?:一|那)封|(?<![A-Za-z])the\s+last\s+(?:one|e-?mail|mail|message)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>R8: the place in the list the sentence names ("第二封", "the 2nd one", "最后一封"), 1-based, or null.</summary>
    public static int? Ordinal(string message, int count)
    {
        if (LastOne.IsMatch(message)) return count > 0 ? count : null;
        var zh = OrdinalZh.Match(message);
        var word = zh.Success ? zh.Groups[1].Value : OrdinalEn.Match(message) is { Success: true } en ? en.Groups[1].Value.ToLowerInvariant() : null;
        return NumberOf(word) is { } k && k <= count ? k : null;
    }

    private static int? NumberOf(string? word) => word switch
    {
        "一" or "1" or "first" or "1st" => 1,
        "二" or "2" or "second" or "2nd" => 2,
        "三" or "3" or "third" or "3rd" => 3,
        "四" or "4" or "fourth" or "4th" => 4,
        "五" or "5" or "fifth" or "5th" => 5,
        _ => null,
    };

    private static readonly Regex CalendarAdd = new(
        @"(?:加|放|写|记)(?:进|到|入)?(?:我的)?(?:日历|日程|行事历)|(?<![A-Za-z])(?:add|put)\b.{0,30}\b(?:calendar|schedule)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex MailNamed = new(@"封|邮件|信|(?<![A-Za-z])(?:e-?mails?|mails?|messages?)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>R8: the sentence itself says it is about a mail ("第二封", "那封信", "the second email").</summary>
    public static bool NamesMail(string message) => MailNamed.IsMatch(message);

    /// <summary>R9: the sentence asks to put a listed mail's matter into the calendar.</summary>
    public static bool AddsToCalendar(string message) => CalendarAdd.IsMatch(message);

    // design 61, R6: the knowledge base is where something should go ("把第二个收进知识库", "add the second one to my knowledge base");
    // a sentence about what is in it ("知识库里有第二个吗") is not one, nor one that says not to
    private static readonly Regex KnowledgeAdd = new(
        @"(?:收录|添加|保存|导入|上传|收|加|放|存|导|传)(?:进|到|入|进去|在)?(?:我的|我)?(?:知识库|资料库)"
        + @"|(?:往|向|给)(?:我的|我)?(?:知识库|资料库)(?:里面|里|中)?(?:添|收|加|放|存|导|传)"
        + @"|(?<![A-Za-z])(?:add|put|import|save|move|upload|copy)\b.{0,60}\bknowledge\s*base(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex KnowledgeNot = new(
        @"(?:不要|不用|不想|不必|别|先不).{0,16}(?:知识库|资料库)|(?<![A-Za-z])(?:don['’]?t|do\s+not|never)\b.{0,60}\bknowledge\s*base",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // review 12-23: "第二个存在知识库里吗", "已经加到知识库了吗", "did you add it to my knowledge base" ask whether it is there
    private static readonly Regex KnowledgeAsked = new(
        @"^(?!.*(?:帮|麻烦|请|能不能|可不可以|能|可以|好吗|行吗)).*(?:吗|没有|没|了没)\s*[?？。]*\s*$|^\s*(?:did|has|have|is|are|was|were)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Design 61, R6: the sentence asks for something to go into the knowledge base.</summary>
    public static bool AddsToKnowledge(string message) => KnowledgeAdd.IsMatch(message) && !KnowledgeNot.IsMatch(message) && !KnowledgeAsked.IsMatch(message);

    private static readonly Regex PlaceZh = new(@"第\s*([一二三四五1-5])\s*(?:封|个|個|条|條|份|行)", RegexOptions.CultureInvariant);
    private static readonly Regex PlaceEn = new(
        @"(?<![A-Za-z])(first|second|third|fourth|fifth|1st|2nd|3rd|4th|5th)\s+(?:one|e-?mail|mail|message|file|attachment|document)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex PlaceLast = new(
        @"最后(?:一|那)(?:封|个|個|条|條|份|行)|(?<![A-Za-z])the\s+last\s+(?:one|e-?mail|mail|message|file|attachment|document)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Design 61, R6: the place such a sentence names. Where it should go is said, so any counted thing is a place in the list
    /// ("第二个收进…", "the second file"), where <see cref="Ordinal"/> needs a word that shows the sentence is about a mail.
    /// </summary>
    public static int? KnowledgePlace(string message, int count)
    {
        if (PlaceLast.IsMatch(message)) return count > 0 ? count : null;
        var zh = PlaceZh.Match(message);
        var word = zh.Success ? zh.Groups[1].Value : PlaceEn.Match(message) is { Success: true } en ? en.Groups[1].Value.ToLowerInvariant() : null;
        return NumberOf(word) is { } k && k <= count ? k : null;
    }

    private static readonly Regex ThisOne = new(
        @"它|这个|這個|那个|那個|这份|那份|这封|那封|这些|那些|(?<![A-Za-z])(?:it|this|that|these|those|them)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Design 61, R6: "把它收进知识库": the one just shown, when only one was.</summary>
    public static bool SaysThisOne(string message) => ThisOne.IsMatch(message);

    /// <summary>R8: 「怎么说」「怎么写」「怎么讲」, which ask what a mail says (Fable 12-17, pending list line 744).</summary>
    private static readonly Regex SaysHow = new(@"怎么(?:说|写|讲)", RegexOptions.CultureInvariant);

    /// <summary>
    /// R8, Fable 12-19 (pending list line 1251): the words that name one mail of the list: 那封, 这封, 第 N 封, 信里, 邮件里, "that
    /// email", "this message", "that one", "in the email", "the second one".
    /// </summary>
    private static readonly Regex PointWord = new(
        @"那封|这封|第\s*[一二三四五六七八九十0-9]+\s*封|信里|邮件里"
        + @"|(?<![A-Za-z])(?:(?:that|this)\s+(?:e-?mail|mail|message|one)|in\s+(?:the|that|this)\s+(?:e-?mail|mail|message)"
        + @"|the\s+(?:first|second|third|fourth|fifth|1st|2nd|3rd|4th|5th|last)\s+(?:one|e-?mail|mail|message))(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>R8, Fable 12-19 (pending list line 1251): asking how to answer a mail ("这封信怎么回", "how do I reply to that email").</summary>
    private static readonly Regex ReplyHow = new(
        @"(?:怎么|怎样|如何)\s*(?:回(?!事)|答复)|(?<![A-Za-z])how\s+(?:(?:do|should|can|could|would)\s+(?:i|we)\s+|to\s+)(?:reply|respond|answer|write\s+back)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex MailRef = new(@"封|邮件|信|(?<![A-Za-z])(?:one|e-?mails?|mails?|messages?)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex AboutIt = new(
        @"封|邮件|信|那个|这个|那条|这条|呢|说了?什么|讲了?什么|写了?什么|讲了?啥|说了?啥|内容|详细|具体|(?<![A-Za-z])(?:one|e-?mails?|mails?|messages?|say|says|said|details?|more)(?![A-Za-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// R8: the listed mails the sentence points at by sender or by a word of the subject: a Latin word of three letters or more
    /// that names something (not "the", "your"…), or three Chinese characters in a row from the subject (two when the sentence
    /// also says 封, 邮件 or 信). Read 12-17: only when the sentence is about a mail or its words ("那封", "呢", "说了什么", "details");
    /// "Ahmad 今天来上课吗" right after Ahmad's mail was listed goes on as usual. Empty when it points at none.
    /// Fable 12-17 (closing table 52, 1.1 item 6; pending list line 744): a sentence about the mailbox's password, login or settings
    /// points at none, even when it names a mail ("how do I change my email password" right after the list was taken as the mail
    /// "ABC123 Quiz 2 venue change"; "那封邮件的密码是多少"). Fable 12-19 (pending list line 1251): a sentence that asks how, why, for a
    /// way or a difference points at none unless it names one mail ("那封", "信里", "in that email"): "Lab 5 那封里说怎么交" and
    /// "why did the venue change in that email" open the mail; "为什么收不到邮件" does not. A question how to answer one ("这封信怎么回")
    /// asks for a reply, not for the mail, and still points at none. 「怎么说」「怎么写」「怎么讲」 ask what a mail says and do not
    /// count as asking how.
    /// </summary>
    public static IReadOnlyList<int> Pointed(string message, IReadOnlyList<MailFacts> listed)
    {
        var hits = new List<int>();
        var plain = SaysHow.Replace(message, " ");
        if (AccountWord.IsMatch(plain) || !AboutIt.IsMatch(message)) return hits;
        if (AskWord.IsMatch(plain) && (!PointWord.IsMatch(message) || ReplyHow.IsMatch(message) || DraftAsk.IsMatch(message))) return hits;
        var refers = MailRef.IsMatch(message);
        for (var i = 0; i < listed.Count; i++)
        {
            var mail = listed[i];
            var bySender = NamedSenders(message, [mail.SenderName, mail.SenderAddress]).Count > 0;
            var latin = LatinWord.Matches(mail.Subject).Select(m => m.Value.Trim('\'', '-'))
                .Where(w => w.Length >= 3 && !NoNames.Contains(w) && !CommonWords.Contains(w))
                .Any(w => Regex.IsMatch(message, @"(?<![A-Za-z])" + Regex.Escape(w) + @"(?![A-Za-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
            var han = HanRun.Matches(mail.Subject).Any(m => SharesHan(m.Value, message, refers ? 2 : 3));
            if (bySender || latin || han) hits.Add(i + 1);
        }

        return hits;
    }

    private static readonly HashSet<string> CommonWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "your", "you", "are", "was", "were", "with", "from", "this", "that", "will", "has", "have", "all", "any", "about", "re", "fw",
        "fwd", "reminder", "dear", "please", "today", "tomorrow", "week", "class", "notice", "important", "urgent", "can", "not",
    };

    private static bool SharesHan(string run, string message, int length)
    {
        for (var i = 0; i + length <= run.Length; i++)
            if (message.Contains(run.Substring(i, length), StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>R4: the three answers the model on this computer may give.</summary>
    public static readonly IReadOnlyList<string> Kinds = ["read", "write", "other"];

    /// <summary>R4: one of three words, held to that shape; the prefix is not kept (design 40, 10.2).</summary>
    public static ConstrainedOutput KindOutput { get; } = new(
        "root ::= \"read\" | \"write\" | \"other\"",
        """{"type":"string","enum":["read","write","other"]}""",
        4);

    /// <summary>R4: the model's word, or null when it gave anything else.</summary>
    public static string? ParseKind(string? raw)
    {
        var word = (raw ?? string.Empty).Trim().Trim('"', '\'', '`', '.', '。', ' ').ToLowerInvariant();
        return Kinds.Contains(word) ? word : null;
    }
}
