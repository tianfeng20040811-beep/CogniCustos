using System.Globalization;
using System.Text.Json;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>Design 22, R19: a button under an answer; pressing it sends <see cref="Id"/> back, the bubble shows <see cref="Label"/>.</summary>
public sealed record ChatAction(string Label, string Id);

/// <summary>Design 22, R8: the request being put together across turns (memory only, one per conversation).</summary>
public sealed class OpenFrame
{
    /// <summary>As it stands now, for a turn that may be taken back.</summary>
    /// <summary>Its lists are its own as well: a card that the first look had made, and that was taken back, was still counted as this thing's when the second one began (12-27).</summary>
    internal OpenFrame Copy()
    {
        var copy = (OpenFrame)MemberwiseClone();
        (copy.StagedIds, copy.StagedPicks, copy.Queue, copy.SentPicks) = ([.. StagedIds], [.. StagedPicks], [.. Queue], [.. SentPicks]);
        (copy.DateOptions, copy.TimeOptions, copy.ManyDates, copy.ManyTimes) = ([.. DateOptions], [.. TimeOptions], [.. ManyDates], [.. ManyTimes]);
        return copy;
    }

    public required int Id { get; init; }
    public required string Source { get; init; }   // typed / image / text
    /// <summary>12-29: the list of a picture was put aside: something else was spoken of. Its buttons and "add the second one" still take from it.</summary>
    public bool Aside { get; set; }

    /// <summary>The turn in which the items of the picture were told of, without a question.</summary>
    public int ToldTurn { get; set; } = -9;

    public string? Notice { get; init; }   // design 48, 4-4: the words of the picture or the pasted notice the candidates are of
    public List<ImageEventCandidate> Candidates { get; init; } = [];
    public string Title { get; set; } = string.Empty;
    public DateTime? Date { get; set; }
    public string? DateWords { get; set; }
    public string? Start { get; set; }
    public string? End { get; set; }
    public bool EndAssumed { get; set; }

    /// <summary>「四点」 was said before the name was: whether it is morning or afternoon is asked once the thing has a name.</summary>
    public bool HalfOpen { get; set; }

    /// <summary>12-27: no half of the day was said for the hour, and the program took this one; the answer says so (T408).</summary>
    public string? HalfTaken { get; set; }

    /// <summary>The turn in which the program last asked for what is missing.</summary>
    public int AskedAt { get; set; }

    /// <summary>How many minutes the thing takes, said before its hour was ("2 hours of revision on Saturday").</summary>
    public int? Takes { get; set; }
    public string? TimeWords { get; set; }
    public string? Weekly { get; set; }   // 12-23: the weekday said as every week's; only the next one is put down (T87)
    public bool Daily { get; set; }   // 12-24: "每天", with its hour: only the next one is put down (T107)
    public string? Half { get; set; }   // 12-23: the half of the day said before the hour ("这周六上午", then "十点")
    public string? Place { get; set; }
    public bool AllDay { get; set; }
    public bool PastAccepted { get; set; }
    public bool YearAsked { get; set; }   // 22a D3 (C02): T30 was answered for this date
    public DateClash? Clash { get; set; }
    public string? EndWords { get; set; }   // 22a K4 (C03): only an end was said ("到五点"), waiting for the start (T25)
    public bool Backwards { get; set; }   // 22a K5 (C03): the end is not after the start and says no next day, waiting for T26
    public string? KeptOver { get; set; }   // 待定 607 (C05): a kept or said length that runs past midnight: where it would end ("00:30")
    public string? Overnight { get; set; }   // 22a K5 (C03): the said end on the next day ("02:00"); the card ends at 23:59   // 22a D4 (C02): the written date and its weekday disagree, waiting for T10
    public string Waiting { get; set; } = "none";  // none / title / date / time / which / sent / conflict / past / passed / mismatch / ampm / backwards / due
    public List<int> SentPicks { get; set; } = [];   // design 48, 4-9: the candidates (0-based) waiting for the day their message was sent
    public bool SentPastLeftOut { get; set; }
    public List<string> StagedIds { get; private set; } = [];
    public HashSet<int> StagedPicks { get; private set; } = [];   // design 22a, M11: the candidates (0-based) already put under To confirm
    public int Idle { get; set; }
    public DateTime LastUsed { get; set; }
    public string Language { get; init; } = "zh";
    public string Said { get; set; } = string.Empty;
    public List<(string Text, DateTime Date)> DateOptions { get; set; } = [];

    /// <summary>The days to choose from follow one another ("1月5号到7号"): T108.</summary>
    public bool InARow { get; set; }
    public List<(string Text, string Start, string End, bool EndAssumed)> TimeOptions { get; set; } = [];
    public PendingRevision? PendingChange { get; set; }   // 22a (a') (line F 12-10 17:20): a change waiting for "which card"
    public bool Either { get; set; }   // 22a N1 (C04): the options are one or the other; no 都加（N）
    public List<(string Text, DateTime Date)> ManyDates { get; set; } = [];   // 22a N3 (C04): 都加 was pressed on these days
    public List<(string Text, string Start, string End, bool EndAssumed)> ManyTimes { get; set; } = [];   // ... or at these times
    public List<string> Queue { get; private set; } = [];   // 22a N2 (C04): the things of the sentence still to do, one at a time (I2)
    public bool Queued { get; set; }   // 22a N2 (C04): the thing being filled came from the queue and has no card yet
    public ImageEventCandidate? Item { get; set; }   // 22a P5, P6, K2 (C06): the picture's item the frame is asking about; staged as it is
    public bool IsTask { get; set; }   // C17 (design 22, step 17): a task typed in the chat; asks for its due date and stages tasks.add
    public bool NoDue { get; set; }   // C17: 「不设截止」 was pressed or said
    public int? Guess { get; set; }   // FB-08 follow-up (Fable 12-16): the item T8 or T35 asked about (0-based); "是的" next adds it; T7 clears it; -1 after T80: every item
}

/// <summary>22a (a'): what a sentence changes on a card, kept while the student picks which card it is for.</summary>
public sealed record PendingRevision(string Said, DateTime? Date, string? DateWords, string? Start, string? End, bool EndAssumed, string? TimeWords,
    string? Overnight = null, string? Place = null)
{
    /// <summary>The new date and the weekday said with it disagree: T10 asks (22a D4).</summary>
    public DateClash? Clash { get; init; }

    /// <summary>The other thing the sentence asks for ("…，再加一个周日下午三点的小组会"): the answer says it is not done.</summary>
    public string? Rest { get; init; }

    /// <summary>Only a half of the day was said for the new hour ("改到上午"): T109 asks which hour.</summary>
    public string? Half { get; init; }

    /// <summary>Only the end moves ("half an hour shorter", 「延长到九点」).</summary>
    public CogniCustosRuntime.NewEnd? Ends { get; init; }
}

/// <summary>Design 22, 4.2: the program's sentences, in the language of the student's sentence (PromptLanguage.A).</summary>
public static partial class FrameMessages
{
    // design 25, S4: the dates of these sentences are AnswerDates' (R10, R11)
    public static string Day(DateTime d) => AnswerDates.Day(d);

    public static string When(DateTime d, string? start, string? end, bool allDay) => AnswerDates.When(d, start, end, allDay);

    public static string T1(string title) => PromptLanguage.A($"「{title}」是哪一天？", $"Which day is \"{title}\"?", $"\"{title}\" pada hari apa?");
    public static string T2(string title, DateTime d) => PromptLanguage.A($"「{title}」，{Day(d)}。几点？没定可以先记成全天。", $"\"{title}\", {Day(d)}. What time? It can be all day for now.", $"\"{title}\", {Day(d)}. Pukul berapa? Buat masa ini entri ini boleh ditetapkan sepanjang hari.");
    public static string T3() => PromptLanguage.A("这件事叫什么？", "What should I call it?");
    public static string T4() => PromptLanguage.A("放进待确认了。点下面的「确认」就写进日历。", "Put under To confirm. Click Confirm below to write it.");

    // W15 (12-24): the notes of the Today page
    public static string T90(string note) => PromptLanguage.A($"记在今天页的笔记里了：{NoteOf(note)}", $"Written in the notes on the Today page: {NoteOf(note)}",
        $"Sudah dicatat dalam nota di halaman Hari ini: {NoteOf(note)}");
    public static string T91(string note) => PromptLanguage.A($"今天页的笔记里已经有这一条：{NoteOf(note)}", $"The notes on the Today page already have this one: {NoteOf(note)}",
        $"Catatan ini sudah ada dalam nota di halaman Hari ini: {NoteOf(note)}");
    public static string T92() => PromptLanguage.A("要记什么？请和内容一起说，比如「记一条笔记：图书馆二楼的插座最多」。",
        "What should it say? Give it in the same sentence, for example \"Take a note: the second floor of the library has the most sockets\".");
    public static string T93() => PromptLanguage.A("没有写进笔记：保存的时候出错了。请再说一次。", "It was not written into the notes: saving failed. Say it once more.");
    public static string T94() => PromptLanguage.A("这句话里像是有密码或者证件号。笔记没有加密，所以没有写进去；要留着的话，请在今天页的笔记卡片上点加号自己写。",
        "That looks like a password or an ID number. The notes are not encrypted, so it was not written; to keep it anyway, write it yourself with the plus on the notes card of the Today page.");
    private static string NoteOf(string note) => WorkNow.OneLine(note, 120);

    public static string T31() => PromptLanguage.A("这句话里的安排有点多，请一次说一到三件。什么都没加。",
        "That is a lot at once. Give one to three items at a time. Nothing was added.");

    public static string AddAll(int n) => PromptLanguage.A($"都加（{n}）", $"Add all ({n})", $"Tambah semua ({n})");

    public static string T5(int n) => PromptLanguage.A($"放进待确认 {n} 条，每条确认后才写进日历。", $"{n} items put under To confirm; each is written once confirmed.", $"{n} item diletakkan di Pengesahan; setiap satu ditulis ke dalam kalendar selepas disahkan.");
    public static string T6(string when) => PromptLanguage.A($"已改成 {when}，还在待确认里。", $"Changed to {when}; still waiting to be confirmed.", $"Ditukar kepada {when}; masih menunggu untuk disahkan.");
    public static string T9(DateTime d) => PromptLanguage.A($"{Day(d)}已经过去了。还要加吗？", $"{Day(d)} has passed. Add it anyway?", $"{Day(d)} sudah lepas. Tambah juga?");
    // 12-16 Fable on C04 item 2: after 都加, every day that has passed in one question
    public static string T9(IReadOnlyList<DateTime> days) => days.Count == 1 ? T9(days[0]) : PromptLanguage.A(
        $"{string.Join("、", days.Select(Day))}已经过去了。还要加吗？", $"{AndList(days.Select(Day))} have passed. Add them anyway?", $"{AndList(days.Select(Day))} sudah lepas. Tambah juga?");
    // 22a P5 (C06): the picture's own date. C06 ruling 5 (Fable 12-17): a pasted notice asks the same way and says 原文 / "The
    // text's", as its card does (review T9: pasted text is not a picture)
    public static string T10(string written, string isDay, string saidDay, string from = "typed") => from switch
    {
        "image" => PromptLanguage.A($"图里写的 {written} 是{isDay}，不是{saidDay}。按哪个？", $"The picture's {written} is a {isDay}, not a {saidDay}. Which one?", $"{written} dalam gambar ialah hari {isDay}, bukan {saidDay}. Yang mana satu?"),
        "text" => PromptLanguage.A($"原文写的 {written} 是{isDay}，不是{saidDay}。按哪个？", $"The text's {written} is a {isDay}, not a {saidDay}. Which one?", $"{written} dalam teks ialah hari {isDay}, bukan {saidDay}. Yang mana satu?"),
        _ => PromptLanguage.A($"你写的 {written} 是{isDay}，不是{saidDay}。按哪个？", $"{written} is a {isDay}, not a {saidDay}. Which one?", $"{written} ialah hari {isDay}, bukan {saidDay}. Yang mana satu?"),
    };
    // 12-17 line A (line B's 1.5B run of C04): with days to choose from, "several times" read as clock times in English; the
    // English names what the buttons are (days or times). The Chinese 几个时间 already covers both.
    public static string T11(bool days = false) => PromptLanguage.A("你说了几个时间，按哪个加？",
        days ? "You gave more than one day. Which one?" : "You gave more than one time. Which one?",
        days ? "Anda menyebut lebih daripada satu hari. Yang mana satu?" : "Anda menyebut lebih daripada satu masa. Yang mana satu?");
    /// <summary>22a D2: "next Friday" while this Friday is still to come was one day said, not two.</summary>
    public static string T11Next(string said) => PromptLanguage.A($"「{said}」可能是下面两天里的一天，按哪个加？", $"\"{said}\" can mean either of these days. Which one?",
        $"\"{said}\" boleh bermaksud salah satu daripada dua hari ini. Yang mana satu?");
    /// <summary>12-24: "1月5号到7号去槟城玩": days in a row, not a choice of two.</summary>
    public static string T108(string title, string first, string last, int days) => PromptLanguage.A($"「{title}」从 {first} 到 {last}，一共 {days} 天。每天都加一条，还是只加其中一天？",
        $"\"{title}\" runs from {first} to {last}, {days} days in all. Add an entry for every day, or for only one of them?",
        $"\"{title}\" berlangsung dari {first} hingga {last}, {days} hari semuanya. Tambah entri untuk setiap hari, atau untuk satu hari sahaja?");
    public static string T13() => PromptLanguage.A("全天的日程没有到点提醒。要提醒请告诉我几点。", "An all-day entry has no timed reminder. Tell me a time if you want one.");
    public static string T14() => PromptLanguage.A("这句话我没看懂，什么都没写入。要加日程，请说哪天、几点、什么事。", "I could not follow that; nothing was written. To add something, say the day, the time and what it is.");
    public static string T15() => PromptLanguage.A("这条已经写进日历了，要改请到日历页。", "This is already in your calendar. Change it on the Calendar page.");
    public static string T15(string title, string when) => PromptLanguage.A($"「{Shown(title)}」（{when}）已经写进日历了，要改请到日历页。", $"\"{Shown(title)}\" ({when}) is already in your calendar. Change it on the Calendar page.",
        $"\"{Shown(title)}\" ({when}) sudah ada dalam kalendar anda. Ubah di halaman Kalendar.");
    /// <summary>12-24: the entry a card became was moved or deleted since; T15 had still said it was there.</summary>
    public static string T200(string title, string when) => PromptLanguage.A($"「{Shown(title)}」原来写在 {when}，现在日历里那个时间已经没有它了，所以这次没有改。它现在在哪一天，请到日历页看。",
        $"\"{Shown(title)}\" was in your calendar on {when}, but it is not there any more, so nothing was changed. Look on the Calendar page for where it is now.",
        $"\"{Shown(title)}\" ada dalam kalendar anda pada {when} sebelum ini, tetapi sudah tiada di situ, jadi tiada apa-apa diubah. Lihat kedudukannya sekarang di halaman Kalendar.");
    public static string T16() => PromptLanguage.A("好，没有加。", "OK, nothing was added.");
    // 12-17 Fable on V14 (b): the intent frame was not read in time; nothing was written. English without "Please" (as T31)
    /// <summary>22a S7: a day in an answer from the materials that they do not say.</summary>
    public static string T64(string day) => PromptLanguage.A($"回答里的「{day}」在资料里没有找到，可能不对，以资料为准。",
        $"\"{day}\" in the answer is not in your materials, so it may be wrong. Go by the materials.",
        $"\"{day}\" dalam jawapan ini tiada dalam bahan anda, jadi maklumat ini mungkin salah. Rujuk bahan anda.");

    /// <summary>22a Q1: what the calendar has on the days asked about.</summary>
    /// <param name="exams">Only the exams were looked for.</param>
    public static string T66(DayAsked asked, int entries, bool exams = false)
    {
        var (first, last) = (asked.Days[0], asked.Days[^1]);
        var row = asked.Days.Count > 2 && (last - first).Days == asked.Days.Count - 1;
        var zh = (asked.Days.Count == 1 ? Day(first) : row ? $"{Day(first)}到{Day(last)}" : string.Join("、", asked.Days.Select(Day))) + asked.Part?.Zh;
        var en = (asked.Days.Count == 1 ? Day(first) : row ? $"{Day(first)} to {Day(last)}" : string.Join(", ", asked.Days.Select(Day))) + asked.Part?.En;
        var ms = (row ? $"{Day(first)} hingga {Day(last)}" : string.Join(", ", asked.Days.Select(Day))) + asked.Part?.En switch
        {
            " morning" => " pagi", " around noon" => " sekitar tengah hari", " afternoon" => " petang", " evening" => " malam",
            { } clock => clock.Replace(" at ", ", pukul "),
            _ => string.Empty,
        };
        if (exams) return entries > 0
            ? PromptLanguage.A($"{zh}，日历里的考试有 {entries} 场：", $"{en}: {(entries == 1 ? "1 exam" : entries + " exams")} in your calendar.", $"{ms}: {entries} peperiksaan dalam kalendar anda.")
            : PromptLanguage.A($"{zh}，日历里没有考试。", $"{en}: no exam in your calendar.", $"{ms}: tiada peperiksaan dalam kalendar anda.");
        return entries > 0
            ? PromptLanguage.A($"{zh}，日历里有 {entries} 条：", $"{en}: {(entries == 1 ? "1 entry" : entries + " entries")} in your calendar.",
                $"{ms}: {entries} entri dalam kalendar anda.")
            : asked.Free ? PromptLanguage.A($"{zh}，日历里没有安排，有空。", $"{en}: nothing in your calendar, so you are free.", $"{ms}: tiada apa-apa dalam kalendar anda, jadi anda lapang.")
            : PromptLanguage.A($"{zh}，日历里没有安排。", $"{en}: nothing in your calendar.", $"{ms}: tiada apa-apa dalam kalendar anda.");
    }

    public static string DayLine(DateTime? day, string? start, string? end, string title)
    {
        var hours = string.IsNullOrEmpty(start) ? PromptLanguage.A("全天", "all day") : AnswerDates.Range(start, end);
        return (day is { } d ? Day(d) + PromptLanguage.A(" ", ", ") : string.Empty) + hours + " " + Shown(title);
    }

    /// <summary>
    /// Fable 12-19 (pending list line 1294): a stored title in a line the program builds for an answer, with its fixed
    /// formats in the answer's language (StoredTitles). Only the shared line functions use it (DayLine, CardLabel and the day
    /// answer's lists); a sentence that names one title keeps it as stored.
    /// </summary>
    public static string Shown(string title) => StoredTitles.Show(title, PromptLanguage.AnswerMalay ? "ms" : PromptLanguage.AnswerCode);

    /// <summary>12-24: the name alone, for a sentence that says when or where the entry is now: 「测验一」现在是…, not 「测验一（地点：DK1）」现在是….</summary>
    public static string Bare(string title) => Shown(PlannerTools.SplitPlace(title).Title);

    public static string T66Open(IEnumerable<DateTime> days) => PromptLanguage.A("没有安排的日子：" + string.Join("、", days.Select(Day)), "Days with nothing on: " + string.Join(", ", days.Select(Day)), "Hari yang tidak ada apa-apa: " + string.Join(", ", days.Select(Day)));
    public static string T66Due(IEnumerable<string> titles) => PromptLanguage.A("要交的任务：" + string.Join("、", titles), "Tasks due: " + string.Join("; ", titles), "Tugas yang tarikh akhirnya tiba: " + string.Join("; ", titles));
    public static string T66Waiting(IEnumerable<string> cards) => PromptLanguage.A("待确认里还有，确认后才进日历：" + string.Join("、", cards), "Still under To confirm, not in the calendar yet: " + string.Join("; ", cards),
         "Masih di Pengesahan, belum dalam kalendar: " + string.Join("; ", cards));

    /// <summary>22a S8: the model says it changed how the program looks or what it shows; nothing in a chat does that.</summary>
    public static string T65() => PromptLanguage.A("这个我不能替你改，什么都没有动。能改的都在「设置」里；那里没有的，程序里还不能改。",
        "I can't change that for you, and nothing was changed. What can be changed is under Settings; anything not there can't be changed yet.");

    public static string T60() => PromptLanguage.A("这次电脑太慢，没来得及读懂你这句话，什么都没有写入。再发一次就行。",
        "The computer was too slow to read that sentence this time, so nothing was written. Sending it again should work.");

    /// <summary>Design 59, R12: the model did not find the answer in the notice. It may be there all the same, so it is not said to be missing.</summary>
    public static string T77() => PromptLanguage.A("这段文字里没有找到答案。再看一眼原文，或者换个说法问。",
        "I did not find that in the text. Have another look at it, or ask in other words.");

    /// <summary>Fable 12-19 (pending list line 1244): twice the model wrote the marks of its own template into the text, so no text is given.</summary>
    /// <summary>12-23: one weekday every week; the calendar has no entries that repeat.</summary>
    public static string T87(DateTime day, string? start) => PromptLanguage.A($"每周重复现在还做不了，先放最近的一次：{Day(day)}{(start is null ? "" : " " + start)}。下周的到时候再说一声。", $"Weekly repeats are not possible yet. This is the next one only: {Day(day)}{(start is null ? "" : ", " + start)}. Say so again next week.",
        $"Pengulangan mingguan belum boleh dibuat. Ini hanya untuk kali yang terdekat: {Day(day)}{(start is null ? "" : ", " + start)}. Beritahu saya sekali lagi minggu depan.");
    public static string T87Daily() => PromptLanguage.A("每天重复现在还做不了，先放一天。", "Daily repeats are not possible yet. Start with one day.");
    /// <summary>12-24: the same with an hour said ("提醒我每天晚上十点吃药"): the next one is put down.</summary>
    public static string T107(DateTime day, string start) => PromptLanguage.A($"每天重复现在还做不了，先放最近的一次：{Day(day)} {start}。之后的到时候再说一声。", $"Daily repeats are not possible yet. This is the next one only: {Day(day)}, {start}. Say so again for the days after.",
            $"Pengulangan harian belum boleh dibuat. Ini hanya untuk kali yang terdekat: {Day(day)}, {start}. Beritahu saya sekali lagi untuk hari-hari selepasnya.");
    /// <summary>12-23: "那第二件是在哪儿" with nothing it could mean.</summary>
    public static string T88() => PromptLanguage.A("你说的是哪件事？说一下它的名字，或者是哪一天的，我来查。", "Which one do you mean? Say its name or its day, and I'll look it up.");
    public static string T88Line(string line) => PromptLanguage.A($"是这一条：{line}。", $"That is this one: {line}.",
        $"Maksudnya entri ini: {line}.");
    /// <summary>Asked whether a thing was moved (12-24): where it stands now, moved or not.</summary>
    public static string StandsNow(string line, bool task = false) => task ? PromptLanguage.A($"现在是：{line}。", $"Right now: {line}.", $"Sekarang: {line}.")
        : PromptLanguage.A($"日历里现在是：{line}。", $"The calendar has: {line}.", $"Dalam kalendar: {line}.");

    /// <summary>Behind it, when another day or hour was asked about (design 63, A1): how it is said.</summary>
    public static string T239(string title, string when) => PromptLanguage.A($"要改的话，说「把{Bare(title)}改到{when}」。", $" To change it, say \"move {Bare(title)} to {when}\".", $" Untuk mengubahnya, taip \"tukar {Bare(title)} ke {when}\".");
    public static string T88Fewer(int n) => PromptLanguage.A($"刚才只列了 {n} 条。你说的是哪件事？", n == 1 ? "There was only one in that list. Which one do you mean?" : $"There were only {n} in that list. Which one do you mean?",
        n == 1 ? "Hanya ada satu dalam senarai itu. Yang mana satu?" : $"Hanya ada {n} dalam senarai itu. Yang mana satu?");
    /// <summary>12-23: "不是让你记日程，是让你帮我发邮件".</summary>
    public static string T89(bool send) => send
        ? PromptLanguage.A("好，没有记成日程。我不能替你发；把要说的话告诉我，我写好，你复制过去发。", "OK, nothing was put in the calendar. I can't send it for you. Tell me what it should say, and I'll write it for you to copy and send.")
        : PromptLanguage.A("好，没有记成日程。想让我做什么，直接说就行。", "OK, nothing was put in the calendar. Tell me what you'd like instead.");

    public static string T78() => PromptLanguage.A("这一次没有写好。再发一次，或者换个说法。",
        "That did not come out right. Send it again, or say it another way.");

    /// <summary>22a P8 (Fable 12-17): hours and days a pasted notice has that are in none of its items.</summary>
    public static string T63(IReadOnlyList<string> words) => PromptLanguage.A($"原文里还提到 {string.Join("、", words)}，没有算进来。要加的话告诉我是什么事。",
        $"The text also mentions {string.Join(", ", words)}, which {(words.Count == 1 ? "is" : "are")} not included. Tell me what it is if you want it added.",
        $"Teks itu juga menyebut {string.Join(", ", words)}, yang tidak disertakan. Beritahu saya perkaranya jika anda mahu menambahnya.");

    /// <summary>F9 (12-24): a message is to be written and nothing was said about whom it is for or what it says.</summary>
    public static string T160() => PromptLanguage.A("写给谁、想说什么？告诉我，我把草稿写好，你看过再自己发。", "Who is it for, and what should it say? Tell me and I'll write a draft for you to read and send yourself.");

    /// <summary>F9: under a letter written for the student; <paramref name="blanks"/>: some of it is left for them to fill in.</summary>
    public static string T161(bool blanks) => blanks
        ? PromptLanguage.A("我不能替你发。请把 ____ 的地方填上，看过一遍，再复制过去自己发。", "I can't send it for you. Fill in each ____, read it through, then copy it and send it yourself.")
        : PromptLanguage.A("我不能替你发。请看过一遍，再复制过去自己发。", "I can't send it for you. Read it through, then copy it and send it yourself.");

    /// <summary>12-24: a picture of a week's timetable: its classes have a weekday and no date. Design 48, 4-2: the calendar page takes the whole table, with the first and the last day.</summary>
    public static string T159() => PromptLanguage.A($"图里是一周的课表，上面没有每节课的日期。到「{InterfaceNames.Calendar}」页点「{InterfaceNames.CalendarMore}」，选「{InterfaceNames.CalendarTimetable}」，再选这张图和学期的第一天、最后一天，就能加整学期的课。",
        $"The picture shows a weekly timetable. Its classes have no dates. On the \"{InterfaceNames.Calendar}\" page, click \"{InterfaceNames.CalendarMore}\", then \"{InterfaceNames.CalendarTimetable}\"; choose this picture and the first and last day to add the whole semester.",
        $"Gambar ini menunjukkan jadual waktu mingguan. Tarikh kelas tidak dinyatakan. Di halaman \"{InterfaceNames.Calendar}\", klik \"{InterfaceNames.CalendarMore}\", kemudian \"{InterfaceNames.CalendarTimetable}\"; pilih gambar ini serta hari pertama dan hari terakhir untuk menambah kelas bagi seluruh semester.");

    /// <summary>12-24: a notice or a picture whose every item is called off.</summary>
    public static string T158(IReadOnlyList<string> items) => PromptLanguage.A($"上面写的是取消：{string.Join("；", items)}。没有放进待确认。日历里要是有，到「{InterfaceNames.Calendar}」页可以删掉。",
        $"This says it is cancelled: {string.Join("; ", items)}. Nothing was put under To confirm. If it is on your calendar, you can delete it on the \"{InterfaceNames.Calendar}\" page.",
        $"Teks ini menyatakan pembatalan: {string.Join("; ", items)}. Tiada apa-apa diletakkan di Pengesahan. Jika entri itu ada dalam kalendar anda, anda boleh memadamnya di halaman \"{InterfaceNames.Calendar}\".");

    /// <summary>12-24: the days of a picture with no hour, beside items that have one: they get no button, so they are said (T63 for a pasted text).</summary>
    public static string T151(IReadOnlyList<string> words) => PromptLanguage.A($"图里还提到 {string.Join("、", words)}，没写几点，没有算进来。要加的话告诉我是什么事。",
        $"The picture also mentions {string.Join(", ", words)} with no time, which {(words.Count == 1 ? "is" : "are")} not included. Tell me what it is if you want it added.",
        $"Gambar ini juga menyebut {string.Join(", ", words)} tanpa masa, dan perkara itu tidak disertakan. Beritahu saya perkaranya jika anda mahu menambahnya.");

    // C06 ruling 4 (Fable 12-17, 22a 9.3): after 都加, one line each for what was not taken as it stood, under T5
    public static string T57(int n) => PromptLanguage.A($"没写几点的 {n} 条记成全天。", $"{n} without a time: added as all-day.", $"{n} item tanpa waktu: ditambah sebagai entri sepanjang hari.");

    public static string T58(IReadOnlyList<(string Title, string Start)> items)
    {
        var shown = items.Take(3).Select(i => $"{i.Title} {i.Start}").ToList();
        return PromptLanguage.A(
            $"没写上午还是下午的 {items.Count} 条，按下午记：{string.Join("，", shown)}{(items.Count > 3 ? "等" : "")}。",
            $"{items.Count} with no am or pm, taken as afternoon: {string.Join(", ", shown)}{(items.Count > 3 ? " and more" : "")}.",
            $"{items.Count} item tidak menyatakan pagi atau petang, jadi dianggap petang: {string.Join(", ", shown)}{(items.Count > 3 ? " dan lain-lain" : "")}.");
    }

    public static string T59(IReadOnlyList<string> titles) => titles.Count == 1
        ? PromptLanguage.A($"「{titles[0]}」的日期和星期对不上，没有加。按它的按钮选哪一天。",
            $"The date and the weekday of \"{titles[0]}\" do not match, so it was not added. Press its button to choose the day.",
            $"Tarikh dan hari bagi \"{titles[0]}\" tidak sepadan, jadi item ini tidak ditambah. Klik butangnya untuk memilih hari.")
        : PromptLanguage.A($"这 {titles.Count} 条的日期和星期对不上，没有加。按各自的按钮选哪一天。",
            $"The dates and the weekdays of these {titles.Count} do not match, so they were not added. Press each one's button to choose the day.",
            $"Tarikh dan hari bagi {titles.Count} item ini tidak sepadan, jadi tidak ditambah. Klik butang setiap satu untuk memilih hari.");
    // 12-16 Fable on C04 (FB-01 ②): 「不加」 or a cancel while one thing of the sentence is asked about drops that thing only (T55);
    // with 都 / 剩下 / all / the rest, all that was still to come (T56). T16 stays for when nothing went under To confirm
    public static string T55(string title) => PromptLanguage.A($"「{title}」没有加。", $"\"{title}\" was not added.", $"\"{title}\" tidak ditambah.");
    public static string T56(int n) => PromptLanguage.A($"剩下的没有加。待确认里还有 {n} 条。", $"The rest was not added. Still under To confirm: {n}.", $"Yang lain tidak ditambah. Masih di Pengesahan: {n}.");
    public static string T19(bool task = false) => PromptLanguage.A($"这条还在等你确认：点卡片上的「{InterfaceNames.Confirm}」才写进{(task ? "任务" : "日历")}。", $"Still waiting: click \"{InterfaceNames.Confirm}\" on the card to write it.",
         $"Masih menunggu: klik \"{InterfaceNames.Confirm}\" pada kad untuk menulisnya.");
    public static string T19Written() => PromptLanguage.A("这条已经写进日历了。", "It is in your calendar already.", "Entri ini sudah ada dalam kalendar anda.");
    /// <summary>12-27: an hour said without its half of the day, and which half was taken.</summary>
    public static string T408(string clock, bool morning) => PromptLanguage.A($"没说上午还是下午，先按{clock}记的。不对就说「{(morning ? "晚上" : "上午")}」。",
        $"You did not say morning or afternoon, so I took {clock}. If that is wrong, say \"{(morning ? "evening" : "morning")}\".",
        $"Anda tidak menyatakan pagi atau petang, jadi saya ambil pukul {clock}. Jika salah, katakan \"{(morning ? "malam" : "pagi")}\".");
    public static string T20(string name, string span) => PromptLanguage.A($"「{name}」：「{span.Trim()}」是上午还是下午？", $"\"{name}\": is \"{span.Trim()}\" in the morning or the afternoon?", $"\"{name}\": \"{span.Trim()}\" pada waktu pagi atau petang?");
    public static string T20(string span) => PromptLanguage.A($"「{span.Trim()}」是上午还是下午？", $"Is \"{span.Trim()}\" in the morning or the afternoon?", $"\"{span.Trim()}\" pada waktu pagi atau petang?");
    // 40 R29 (C05): one card waiting has its own 「忽略这一条」 below; two or more have two buttons (DropLast, DropAll)
    public static string T21(int waiting = 1) => waiting > 1
        ? PromptLanguage.A("要撤掉，点下面的按钮。", "To drop them, use the buttons below.")
        : PromptLanguage.A($"要撤掉，点下面的「{InterfaceNames.IgnoreOne}」。", $"To drop it, press \"{InterfaceNames.IgnoreOne}\" below.",
            $"Untuk membatalkannya, klik \"{InterfaceNames.IgnoreOne}\" di bawah.");
    // action buttons follow the interface language (40 Q5, 25 4.4)
    public static string DropLast(string title) => PromptLanguage.L($"忽略「{title}」", $"Ignore \"{title}\"", $"Abaikan \"{title}\"");
    public static string DropAll(int n) => PromptLanguage.L($"全部忽略（{n}）", $"Ignore all ({n})", $"Abaikan semua ({n})");
    public static string T22() => PromptLanguage.A("没改成，待确认里那条没变。", "That could not be changed; the waiting item is as it was.");
    public static string T23(string span, DateTime d) => PromptLanguage.A($"日期按你说的「{span}」记成 {Day(d)}。", $"The date follows your words \"{span}\": {Day(d)}.", $"Tarikh ini mengikut perkataan anda \"{span}\": {Day(d)}.");
    public static string T24(DateTime today, string span, DateTime d) => PromptLanguage.A($"按今天（{Day(today)}）算，「{span}」是 {Day(d)}。", $"Counting from today ({Day(today)}), \"{span}\" is {Day(d)}.", $"Dikira dari hari ini ({Day(today)}), \"{span}\" ialah {Day(d)}.");
    public static string Expired(bool change = false) => change
        ? PromptLanguage.A("这个问题已经过期了，日历没有变。请重新说一遍要改什么。", "That question has expired, and your calendar is as it was. Say again what to change.")
        : PromptLanguage.A("这个问题已经过期了，请重新说一遍要加什么。", "That question has expired. Say again what to add.");
    public static string OldButtons() => PromptLanguage.A("这是前面那次的按钮，已经不管用了，什么都没有改。还没决定的都在待确认里，到那里确认或忽略。",
        "That button belongs to an earlier answer and no longer works; nothing was changed. What you have not decided yet is under To confirm; confirm or ignore it there.");

    // design 22a
    public static string T7(int n) => PromptLanguage.A($"认出 {n} 条安排，要加哪条？", $"{n} items found. Which should I add?", $"{n} item ditemui. Yang mana satu perlu saya tambah?");
    // FB-08 follow-up (Fable 12-16): design 22's T8, word for word; the one item, and the student named another kind of thing
    public static string T8(string line, string span) => PromptLanguage.A($"只认出一条：{line}。你说的是「{span}」。加这一条吗？",
        $"Only one item was found: {line}. You said \"{span}\". Add it?", $"Hanya satu item ditemui: {line}. Anda menyebut \"{span}\". Tambah item ini?");
    public static string T28(string old, string now) => PromptLanguage.A($"这里写的是改期：原来 {old}，改到 {now}。加哪个？", $"This moves it: from {old} to {now}. Which one?", $"Ini mengubah masanya: daripada {old} kepada {now}. Yang mana satu?");
    // 22a D3, D4 (C02)
    // "5号10点看牙医" on the 24th: it is this month's 5th that has passed, not the year's (12-24)
    public static string T30(string span, DateTime d) => System.Text.RegularExpressions.Regex.IsMatch(span, @"^\s*(?:the\s+)?\d{1,2}\s*(?:[号日]|st|nd|rd|th)\s*$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
        ? PromptLanguage.A($"「{span}」这个月已经过去了。是说 {AnswerDates.Date(d, TurnClock.Today, "zh", true)} 吗？", $"\"{span}\" has passed this month. Do you mean {AnswerDates.Date(d, TurnClock.Today, "en", true)}?",
            $"\"{span}\" sudah lepas bulan ini. Adakah anda maksudkan {AnswerDates.Date(d, TurnClock.Today, "en", true)}?")
        : PromptLanguage.A(
        $"「{span}」今年已经过去了。是说 {AnswerDates.Date(d, TurnClock.Today, "zh", true)} 吗？",
        $"\"{span}\" has passed this year. Do you mean {AnswerDates.Date(d, TurnClock.Today, "en", true)}?",
        $"\"{span}\" sudah lepas tahun ini. Adakah anda maksudkan {AnswerDates.Date(d, TurnClock.Today, "en", true)}?");
    public static string Yes() => PromptLanguage.A("是", "Yes");   // 40 R4 (C02): T30 already says the date
    public static string UseDay(DateTime d) => PromptLanguage.A($"按 {Day(d)}", $"Use {Day(d)}", $"Gunakan {Day(d)}");
    public static string WeekdayOf(DateTime d) => PromptLanguage.A(RelativeDates.ZhWeekdays[(int)d.DayOfWeek], d.DayOfWeek.ToString(), MalayDates.Weekday(d.DayOfWeek));
    // 22a K4, K5, K6 (C03)
    public static string T25(string title) => PromptLanguage.A($"「{title}」几点开始？", $"What time does \"{title}\" start?", $"Pukul berapa \"{title}\" bermula?");
    public static string T26(string span) => PromptLanguage.A($"「{span}」的结束比开始早。只记开始吗？", $"\"{span}\" ends before it starts. Keep only the start?", $"\"{span}\" tamat sebelum bermula. Simpan masa mula sahaja?");
    public static string KeepStart() => PromptLanguage.A("只记开始", "Only the start");
    private delegate string InLanguage(string zh, string en, string? ms = null);

    // 40 R11: T44, word for word
    public static string Overnight(string end, bool interfaceLanguage = false) => (interfaceLanguage ? (InLanguage)PromptLanguage.L : PromptLanguage.A)(
        $"原话到第二天 {end}；日历一天一条，先记到 23:59。",
        $"You said until {end} the next day; one entry covers one day, so it ends at 23:59.",
        $"Anda menyebut hingga {end} pada keesokan harinya; satu entri hanya meliputi satu hari, jadi entri ini tamat pada pukul 23:59.");
    /// <summary>待定 607 (C05): a new start whose kept (or said) length runs past midnight; the card ends at 23:59 (22a K5).</summary>
    public static string KeptOvernight(string end, bool interfaceLanguage = false) => (interfaceLanguage ? (InLanguage)PromptLanguage.L : PromptLanguage.A)(
        $"算下来到第二天 {end}；日历一天一条，先记到 23:59。",
        $"That runs until {end} the next day; one entry covers one day, so it ends at 23:59.",
         $"Entri ini berlanjutan hingga {end} pada keesokan harinya; satu entri hanya meliputi satu hari, jadi entri ini tamat pada pukul 23:59.");
    /// <summary>12-24 ruling: the 12 o'clock of a night is on the next day.</summary>
    public static string T101(string span, DateTime next, string time, bool interfaceLanguage = false) => (interfaceLanguage ? (Func<string, string, string?, string>)PromptLanguage.L : PromptLanguage.A)(
        $"「{span}」算到 {AnswerDates.Day(next, TurnClock.Today, interfaceLanguage ? PromptLanguage.Code : null)} {(time == "00:00" ? "零点" : time)}。",
        $"\"{span}\" is {time} on {AnswerDates.Day(next, TurnClock.Today, interfaceLanguage ? PromptLanguage.Code : null)}.",
         $"\"{span}\" ialah pukul {time} pada {AnswerDates.Day(next, TurnClock.Today, interfaceLanguage ? PromptLanguage.Code : null)}.");
    /// <summary>40 R12 (C03): a start and the end said before it, as one span for T20 and T26 ("三点到五点", "3 to 5").</summary>
    public static string Span(string start, string end) => PromptLanguage.A($"{start}到{end}",
        $"{System.Text.RegularExpressions.Regex.Replace(start, @"^\s*(?:at|from)\s+", string.Empty, System.Text.RegularExpressions.RegexOptions.IgnoreCase)} to {end}", $"{System.Text.RegularExpressions.Regex.Replace(start, @"^\s*(?:at|from)\s+", string.Empty, System.Text.RegularExpressions.RegexOptions.IgnoreCase)} hingga {end}");
    public static string T9At(DateTime d, string start) => PromptLanguage.A(
        $"{AnswerDates.When(d, start, null, false)} 已经过去了。还要加吗？", $"{AnswerDates.When(d, start, null, false)} has passed. Add it anyway?",
        $"{AnswerDates.When(d, start, null, false)} sudah lepas. Tambah juga?");
    // design 22a, section 9 (line F, 12-10): only the model named an item → ask, no card; the tool loop's time notes; M11
    public static string T35(string title, string day) => PromptLanguage.A($"没完全对上。你说的是「{title} {day}」吗？", $"That did not quite match. Did you mean \"{title} {day}\"?", $"Padanannya tidak begitu tepat. Adakah anda maksudkan \"{title} {day}\"?");
    // Fable 12-19 (pending list line 1381): only the model read "all of them" → ask, no card (R25 (c) for "all")
    public static string T80(int n) => PromptLanguage.A($"这 {n} 条都加吗？", n == 2 ? "Should I add both items?" : $"Should I add all {n} items?",
         n == 2 ? "Perlukah saya tambah kedua-duanya?" : $"Perlukah saya tambah kesemua {n} item?");
    public static string T36(string span, string start, string end) => PromptLanguage.A($"时间按你说的「{span}」记成 {start}–{end}。", $"The time follows your words \"{span}\": {start}–{end}.", $"Masa ini mengikut perkataan anda \"{span}\": {start}–{end}.");
    public static string T37() => PromptLanguage.A("结束时间没说，先按 1 小时。", "No end time was given, so it is one hour for now.");
    public static string T38(int n) => PromptLanguage.A($"待确认里有 {n} 张卡，要改哪一张？", $"{n} cards are waiting. Which one should change?", $"{n} kad sedang menunggu. Yang mana satu perlu diubah?");
    /// <summary>12-17: what a changed card says of its new place, behind the day and the hour in T6 and T39.</summary>
    public static string AtPlace(string? place) => string.IsNullOrEmpty(place) ? string.Empty : PromptLanguage.A($"，地点 {place}", $", {PlaceEn(place)}", $", di {place}");

    /// <summary>"at the library", "on Zoom", "online".</summary>
    public static string PlaceEn(string place) => place.Equals("online", StringComparison.OrdinalIgnoreCase) ? "online" : System.Text.RegularExpressions.Regex.IsMatch(place, @"^(?:zoom|(?:ms |microsoft )?teams|google meet|webex|discord|skype)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase) ? "on " + place : "at " + place;
    /// <summary>A task's due day, and its hour when it has one; a day is no "all day" here.</summary>
    public static string DueWhen(DateTime day, string? at) => Day(day) + (string.IsNullOrEmpty(at) ? string.Empty : " " + at);
    public static string T39Due(string title, string when) => PromptLanguage.A($"「{Shown(title)}」的截止已改成 {when}，还在待确认里。", $"The deadline of \"{Shown(title)}\" changed to {when}; still waiting to be confirmed.",
         $"Tarikh akhir \"{Shown(title)}\" ditukar kepada {when}; masih menunggu untuk disahkan.");
    public static string T39(string title, string when) => PromptLanguage.A($"「{Shown(title)}」已改成 {when}，还在待确认里。", $"\"{Shown(title)}\" changed to {when}; still waiting to be confirmed.",
         $"\"{Shown(title)}\" ditukar kepada {when}; masih menunggu untuk disahkan.");
    public static string CardLabel(string title, string when) => $"{Shown(title)} {when}";
    // 22a C1 (line F 12-10 18:20); numbered T40–T42 here because T38 and T39 were already (a')'s "which card" and "changed to"
    public static string T40(string thing) => PromptLanguage.A($"日历和待确认里都没有找到「{thing}」，所以没有改。要新加一条吗？",
        $"\"{thing}\" is not in your calendar or under To confirm, so nothing was changed. Add it as a new entry?",
        $"\"{thing}\" tiada dalam kalendar anda atau di Pengesahan, jadi tiada apa-apa diubah. Tambah sebagai entri baharu?");
    /// <summary>12-24: nothing of that name on the day said, but on another one.</summary>
    public static string OnOtherDays(string day, string thing, int n, string title, string when) => n == 1
        ? PromptLanguage.A($"{day}没有「{thing}」，找到的是「{Shown(title)}」，{when}。要改的是它吗？", $"There is no \"{thing}\" on {day}. What there is: \"{Shown(title)}\", {when}. Is that the one to change?",
            $"Tiada \"{thing}\" pada {day}. Yang ada: \"{Shown(title)}\", {when}. Adakah entri ini yang perlu diubah?")
        : PromptLanguage.A($"{day}没有「{thing}」，别的日子有 {n} 条。要改哪一条？", $"There is no \"{thing}\" on {day}, but there are {n} on other days. Which of them should change?",
            $"Tiada \"{thing}\" pada {day}, tetapi ada {n} entri pada hari lain. Yang mana satu perlu diubah?");
    /// <summary>C1, 12-17: the one found is only close to what the sentence names.</summary>
    public static string T67(string thing) => thing.Length == 0 ? PromptLanguage.A("日历和待确认里没有完全对得上的，最接近的是下面这条。要改它吗？", "Nothing matches that exactly. This is the closest one. Change it?",
        "Tiada yang benar-benar sepadan. Ini yang paling hampir. Ubah yang ini?") : PromptLanguage.A($"日历和待确认里没有和「{thing}」完全对上的，最接近的是下面这条。要改它吗？",
        $"Nothing matches \"{thing}\" exactly. This is the closest one. Change it?",
         $"Tiada yang benar-benar sepadan dengan \"{thing}\". Ini yang paling hampir. Ubah yang ini?");
    /// <summary>A thing that is there is named with another day, hour or length: the student says whether it is the one meant. <paramref name="another"/>: it may be a new one as well.</summary>
    public static string PerhapsThat(string title, string was, bool task, bool another) => PromptLanguage.A(
        $"{(task ? "任务" : "日历")}里已经有「{Shown(title)}」，{(task ? "截止是 " : string.Empty)}{was}。要照你说的改这一条{(another ? "，还是另加一条？" : "吗？")}",
        $"\"{Shown(title)}\" is already {(task ? "one of your tasks, due" : "in your calendar,")} {was}. Change that one as you said{(another ? ", or add another?" : "?")}",
        $"\"{Shown(title)}\" sudah ada dalam {(task ? "tugas anda, tarikh akhirnya" : "kalendar anda,")} {was}. Ubah yang itu seperti yang anda sebut{(another ? ", atau tambah satu lagi?" : "?")}");
    /// <summary>F6: "周五那个" said of the very one that was changed.</summary>
    public static string ThatOne(string title, string was) => PromptLanguage.A($"改的就是「{title}」{was} 这一条。", $"\"{title}\", {was}, is the one being changed.", $"Memang \"{title}\", {was}, yang sedang diubah.");

    /// <summary>F8: what had been changed was the wrong one, and is as it was.</summary>
    public static string PutBack(string title, string was) => PromptLanguage.A($"「{Bare(title)}」已改回 {was}。", $"\"{Bare(title)}\" is back to {was}.", $"\"{Bare(title)}\" dikembalikan kepada {was}.");

    public static string T41(int n, string thing) => PromptLanguage.A($"找到 {n} 条「{thing}」，要改哪一条？", $"{n} entries match \"{thing}\". Which of them should change?", $"{n} entri sepadan dengan \"{thing}\". Yang mana satu perlu diubah?");
    // design 50, B4–B5 (Fable 12-23 23:35 for the words): a calendar entry or a task changed from the chat
    public static string T52(string title, string was, string now, bool task = false) => task
        ? PromptLanguage.A($"已放进待确认：把「{Bare(title)}」的截止改到 {now}（原来是 {was}）。确认以后任务才会变，原来那条归档，不删除。",
            $"To confirm: move the deadline of \"{Bare(title)}\" to {now} (it was {was}). The task changes only after you confirm; the old one is archived, not deleted.",
            $"Untuk disahkan: ubah tarikh akhir \"{Bare(title)}\" kepada {now} (asalnya {was}). Tugas itu hanya berubah selepas anda mengesahkannya; yang lama diarkibkan, tidak dipadam.")
        : PromptLanguage.A($"已放进待确认：把「{Bare(title)}」改到 {now}（原来是 {was}）。确认以后日历才会变，原来那条归档，不删除。",
            $"To confirm: move \"{Bare(title)}\" to {now} (it was {was}). Your calendar changes only after you confirm; the old entry is archived, not deleted.",
            $"Untuk disahkan: alihkan \"{Bare(title)}\" ke {now} (asalnya {was}). Kalendar anda hanya berubah selepas anda mengesahkannya; entri lama diarkibkan, tidak dipadam.");
    /// <summary>12-24: only the place is another one ("switch my Wednesday meeting to the library"): "改到 12月30日 15:00（原来是 12月30日 15:00）" said nothing.</summary>
    public static string T52Place(string title, string when, string place) => PromptLanguage.A($"已放进待确认：把「{Bare(title)}」的地点改成 {place}，时间不变（{when}）。确认以后日历才会变，原来那条归档，不删除。",
        $"To confirm: move \"{Bare(title)}\" to another place, {place}. The time stays the same ({when}). Your calendar changes only after you confirm; the old entry is archived, not deleted.",
        $"Untuk disahkan: tukar tempat \"{Bare(title)}\" kepada {place}. Masanya kekal sama ({when}). Kalendar anda hanya berubah selepas anda mengesahkannya; entri lama diarkibkan, tidak dipadam.");
    public static string T53(string title, string? was) => (was is null
            ? PromptLanguage.A($"「{Shown(title)}」现在没有截止日期。", $"\"{Shown(title)}\" has no deadline now.", $"\"{Shown(title)}\" tidak mempunyai tarikh akhir sekarang.")
            : PromptLanguage.A($"「{Shown(title)}」现在是 {was}。", $"\"{Shown(title)}\" is on {was} now.", $"\"{Shown(title)}\" kini pada {was}."))
        + PromptLanguage.A("要改到什么时候？直接说日子或钟点就行，比如「周六下午三点」。", " When should it move to? Just say the day or the time, for example \"Saturday 3 pm\".",
            " Hendak dialihkan ke bila? Sebut sahaja hari atau masanya, contohnya \"Sabtu 3 petang\".");
    /// <summary>12-24: moved to a half of the day it is not in, with no hour said.</summary>
    public static string T109(string title, string was, string half, string? waiting = null)
    {
        var (en, hour, enHour, msHalf, msHour) = half switch { "下午" or "傍晚" => ("afternoon", "三点", "3 pm", "petang", "3 petang"), "中午" => ("middle of the day", "十二点半", "12:30 pm", "tengah hari", "12:30 tengah hari"), "晚上" => ("evening", "七点", "7 pm", "malam", "7 malam"), "凌晨" => ("early morning", "一点", "1 am", "awal pagi", "1 pagi"), _ => ("morning", "九点", "9 am", "pagi", "9 pagi") };
        return PromptLanguage.A($"「{Shown(title)}」现在是 {was}{(waiting is null ? "" : $"，待确认里要改到 {waiting}")}。改到{half}几点？直接说钟点就行，比如「{hour}」。", $"\"{Shown(title)}\" is on {was} now{(waiting is null ? "" : $", and a change to {waiting} is waiting")}. What time in the {en}? Just say the time, for example \"{enHour}\".",
            $"\"{Shown(title)}\" kini pada {was}{(waiting is null ? "" : $", dan perubahan ke {waiting} sedang menunggu")}. Pukul berapa ({msHalf})? Sebut masanya sahaja, contohnya \"{msHour}\".");
    }
    public static string T54(string title, string when) => PromptLanguage.A($"「{Shown(title)}」本来就是 {when}，没有改。", $"\"{Shown(title)}\" is already at {when}. Nothing changed.", $"\"{Shown(title)}\" memang pada {when}. Tiada apa-apa yang berubah.");
    public static string T54Back(string title, string when) => PromptLanguage.A($"「{Shown(title)}」还是 {when}，刚才那张改动卡撤掉了，日历没有变。",
        $"\"{Shown(title)}\" stays at {when}. The change that was waiting is taken away, and your calendar is as it was.",
         $"\"{Shown(title)}\" kekal pada {when}. Perubahan yang menunggu tadi dibatalkan, dan kalendar anda tidak berubah.");
    /// <summary>T81 (12-19 ruling, 待定 1558): a change onto a day already gone; T9 stays for adding.</summary>
    public static string T81(DateTime d) => PromptLanguage.A($"{Day(d)}已经过去了。还要改到这一天吗？", $"{Day(d)} has already passed. Change it to that day anyway?", $"{Day(d)} sudah lepas. Ubah ke hari itu juga?");
    public static string ChangeAnyway(DateTime d) => PromptLanguage.A($"仍改到 {Day(d)}", $"Change to {Day(d)} anyway", $"Tetap ubah ke {Day(d)}");
    /// <summary>12-24: a change and another request in one sentence: the change is done, the rest is said to be not done.</summary>
    public static string T124(string rest) => PromptLanguage.A($"「{rest}」这一件还没有做，单独再说一遍就行。", $"\"{rest}\" is not done yet. Say it again on its own.", $"\"{rest}\" belum dibuat. Sebut sekali lagi secara berasingan.");
    public static string DontChange() => PromptLanguage.A("不改", "Don't change");
    public static string T42(string title) => PromptLanguage.A($"「{title}」没有改成，日历没有变。要改请到日历页。",
        $"\"{title}\" was not changed; your calendar is as it was. Change it on the Calendar page.",
            $"\"{title}\" tidak diubah; kalendar anda tidak berubah. Anda boleh mengubahnya di halaman Kalendar.");
    public static string T42Gone(string title) => PromptLanguage.A($"「{Shown(title)}」已经不在日历里了，所以没有改成。", $"\"{Shown(title)}\" is no longer in your calendar, so it was not changed.",
        $"\"{Shown(title)}\" sudah tiada dalam kalendar anda, jadi entri itu tidak diubah.");
    // 22a S6-3 (line F 12-10 19:10)
    public static string T43() => PromptLanguage.A("这一轮没有改动日历和待确认。", "Nothing in your calendar or To confirm changed this time.");

    // C13 (design 22, 10.3): a delete is listed and led to the Calendar page; nothing is deleted
    public static string DeleteFound(int total, int shown, string what, bool named) => (named, total > shown) switch
    {
        (true, true) => PromptLanguage.A($"日历里找到 {total} 条「{what}」，先列出 {shown} 条：", $"{total} calendar entries match \"{what}\"; here are {shown} of them:",
            $"{total} entri kalendar sepadan dengan \"{what}\"; berikut {shown} daripadanya:"),
        (true, false) => PromptLanguage.A($"日历里找到 {total} 条「{what}」：", total == 1 ? $"1 calendar entry matches \"{what}\":" : $"{total} calendar entries match \"{what}\":",
            $"{total} entri kalendar sepadan dengan \"{what}\":"),
        (false, true) => PromptLanguage.A($"{what} 的日历里有 {total} 条，先列出 {shown} 条：", $"{what} has {total} calendar entries; here are {shown} of them:", $"{total} entri kalendar pada {what}; berikut {shown} daripadanya:"),
        _ => PromptLanguage.A($"{what} 的日历里有 {total} 条：", total == 1 ? $"{what} has 1 calendar entry:" : $"{what} has {total} calendar entries:",
            $"{total} entri kalendar pada {what}:"),
    };

    public static string DeleteOnCalendar() => PromptLanguage.A("删除要在日历页做，我没有删任何东西。", "Deleting is done on the Calendar page. I have not deleted anything.");
    public static string DeleteNone(string what, bool named) => named
        ? PromptLanguage.A($"日历里没有找到「{what}」。删除要在日历页做，我没有删任何东西。", $"No calendar entry matches \"{what}\". Deleting is done on the Calendar page. I have not deleted anything.",
            $"Tiada entri kalendar yang sepadan dengan \"{what}\". Pemadaman dilakukan di halaman Kalendar. Saya tidak memadam apa-apa.")
        : PromptLanguage.A($"{what} 的日历里没有日程。我没有删任何东西。", $"{what} has nothing in the calendar. I have not deleted anything.", $"Tiada apa-apa dalam kalendar pada {what}. Saya tidak memadam apa-apa.");
    public static string DeleteWaiting(string title, bool task = false) => PromptLanguage.A($"「{Shown(title)}」还在待确认里，没有{(task ? "加进任务" : "进日历")}。要撤掉，点下面的「{InterfaceNames.IgnoreOne}」。",
        $"\"{Shown(title)}\" is still under To confirm, not in your {(task ? "tasks" : "calendar")}. To drop it, press \"{InterfaceNames.IgnoreOne}\" below.",
         $"\"{Shown(title)}\" masih di Pengesahan, belum ditulis ke {(task ? "tugas" : "kalendar")} anda. Untuk membatalkannya, klik \"{InterfaceNames.IgnoreOne}\" di bawah.");
    /// <summary>C13, 12-17: what is to go is a task, or the sentence says it is one and there is none.</summary>
    public static string DeleteTask(IReadOnlyList<string> titles) => PromptLanguage.A($"任务里有{string.Concat(titles.Select(t => $"「{Shown(t)}」"))}。要删，到任务页点那一条的「{InterfaceNames.DeleteTask}」；做完了就点「{InterfaceNames.MarkDone}」。我没有删任何东西。",
        $"{string.Join(", ", titles.Select(t => $"\"{Shown(t)}\""))} {(titles.Count == 1 ? "is" : "are")} in your tasks. Delete it there with \"{InterfaceNames.DeleteTask}\", or press \"{InterfaceNames.MarkDone}\" when it is done. I have not deleted anything.",
         $"{string.Join(", ", titles.Select(t => $"\"{Shown(t)}\""))} ada dalam tugas anda. Padam di halaman Tugas dengan \"{InterfaceNames.DeleteTask}\", atau klik \"{InterfaceNames.MarkDone}\" apabila sudah selesai. Saya tidak memadam apa-apa.");
    public static string DeleteNoTask(string what) => PromptLanguage.A($"任务里没有找到「{what}」。我没有删任何东西。", $"No task matches \"{what}\". I have not deleted anything.", $"Tiada tugas yang sepadan dengan \"{what}\". Saya tidak memadam apa-apa.");
    /// <summary>12-17: "不要了", "never mind" with nothing open.</summary>
    public static string T68() => PromptLanguage.A("好，什么都没有改。", "OK. Nothing was changed.");
    /// <summary>12-17: "把那个删掉" with nothing it could mean.</summary>
    public static string T69() => PromptLanguage.A($"没听出要删哪一条，我没有删任何东西。说一下它的名字；日历里的也可以到日历页删，待确认里的点卡片上的「{InterfaceNames.Ignore}」。",
        $"I couldn't tell which one, so nothing was deleted. Say its name, or delete it on the Calendar page; for one under To confirm, click \"{InterfaceNames.Ignore}\" on its card.",
        $"Saya tidak dapat menentukan yang mana satu, jadi tiada apa-apa dipadam. Sebut namanya, atau padam di halaman Kalendar; bagi item di Pengesahan, klik \"{InterfaceNames.Ignore}\" pada kadnya.");
    public static string OpenThisDay() => PromptLanguage.A("去日历页看这一天", "Open this day in the calendar");
    public static string OpenDay(DateTime d) => PromptLanguage.A($"去日历页看 {Day(d)}", $"Open {Day(d)} in the calendar", $"Buka {Day(d)} dalam kalendar");
    public static string OnCalendar(DateTime d) => PromptLanguage.A($"在日历页看 {Day(d)}，要改、要删都在那里。", $"{Day(d)} on the Calendar page: change or delete the entry there.", $"{Day(d)} di halaman Kalendar: ubah atau padam entri itu di situ.");
    public static string T43Reason(bool noDate) => noDate
        ? PromptLanguage.A("没有读出是哪一天；要加请说哪天、几点、什么事。", " No date could be read; to add something, say the day, the time and what it is.")
        : PromptLanguage.A("要加或要改，请说清楚是哪件事、哪天、几点，也可以到日历页改。", " To add or change something, say which item, the day and the time, or use the Calendar page.");
    public static string AddAsNew() => PromptLanguage.A("新加一条", "Add as new");
    public static string NoNeed() => PromptLanguage.A("不用", "No need");
    public static string AlreadyStaged() => PromptLanguage.A("这一条已经在待确认里。", "That one is already under To confirm.");
    public static string YesThisOne() => PromptLanguage.A("是，加这一条", "Yes, add this one");
    public static string NotStaged(string title) => PromptLanguage.A($"「{title}」没有放成，待确认里没有这一条。请再说一遍，或到日历页手动添加。", $"\"{title}\" could not be put under To confirm. Say it again, or add it on the Calendar page.",
         $"\"{title}\" tidak dapat diletakkan di Pengesahan. Sebut sekali lagi, atau tambah sendiri di halaman Kalendar.");
    public static string Written(string when, string title) => PromptLanguage.A($"已写进日历：{when} {title}。", $"Written to your calendar: {when} {title}.", $"Sudah ditulis ke dalam kalendar anda: {when} {title}.");
    public static string NotWritten(string title, string reason) => PromptLanguage.A($"「{title}」没有写成：{reason}。这一条还在待确认里，可以到「{InterfaceNames.ToConfirm}」页再试。", $"\"{title}\" was not written: {reason}. It is still under To confirm; you can try again there.",
         $"\"{title}\" tidak ditulis: {reason}. Item ini masih di Pengesahan; anda boleh mencuba lagi di situ.");
    public static string Dropped(string title) => PromptLanguage.A($"已忽略「{title}」，日历没有变。", $"\"{title}\" was ignored; your calendar is unchanged.", $"\"{title}\" telah diabaikan; kalendar anda tidak berubah.");
    public static string NothingWaiting() => PromptLanguage.A("这几条已经处理过了，待确认里没有要动的。", "These were already handled; nothing is waiting.");

    // C17 (design 22, step 17): a task typed in the chat
    public static string AskDue() => PromptLanguage.A("什么时候截止？", "When is it due?");
    public static string NoDue() => PromptLanguage.A("不设截止", "No deadline");   // the interface's own word (Tasks.Group.NoDate), as the design 25 T5 word list asks
    public static string TaskAdded(string title, DateTime? due, string? time)
    {
        if (due is not { } d) return PromptLanguage.A($"已加进任务：{title}，没有截止。", $"Added to your tasks: {title}, no deadline.", $"Ditambah ke tugas anda: {title}, tiada tarikh akhir.");
        var when = time is null ? Day(d) : When(d, time, null, false);   // a due date alone is a day, not "全天"
        return PromptLanguage.A($"已加进任务：{title}，截止 {when}。", $"Added to your tasks: {title}, due {when}.", $"Ditambah ke tugas anda: {title}, tarikh akhir {when}.");
    }

    public static string TaskDropped(string title) => PromptLanguage.A($"已忽略「{title}」，任务没有变。", $"\"{title}\" was ignored; your tasks are unchanged.", $"\"{title}\" telah diabaikan; tugas anda tidak berubah.");
    public static string TooLong() => PromptLanguage.A("这段话太长，这个模型一次读不完，所以这次没有回答，也没有改动任何东西。请分成几段发，或者到「设置」里换一个大一点的模型。",
        "That is too long for this model to read at once, so there is no answer and nothing was changed. Send it in parts, or choose a larger model in Settings.");
    public static string PartRead() => PromptLanguage.A("这段话太长，这个模型只读了开头和最后几行，中间没有读到，上面的回答里也就没有。可以分成几段发。",
        "That was too long for this model: it read the beginning and the last lines only, so the middle is not in the answer. You can send it in parts.");
    public static string CutShort() => PromptLanguage.A("回答写到了这个模型一次能写的长度，后面没有写完。可以分几段来要，比如先要开头，再要后面。",
        "The answer reached the length this model can write at once, so the end is missing. You can ask for it in parts, the beginning first.");
    /// <summary>12-24: what the program cannot do outside itself, and what it can do instead.</summary>
    public static string CannotDo(OutsideAsk.Deed deed) => deed switch
    {
        OutsideAsk.Deed.Send => PromptLanguage.A("我不能替你发送东西，这一步要你自己来。要写的话，把想说的告诉我，我写好，你复制过去发。",
            "I can't send anything for you, so that is left to you. If it needs writing, tell me what it should say, and I'll write it for you to copy and send."),
        OutsideAsk.Deed.HandIn => PromptLanguage.A("我不能替你交作业、提交文件，这一步要你自己来。怕忘的话，把截止时间告诉我，我放进「待确认」，你确认后写进日历。",
            "I can't hand in or submit anything for you, so that is left to you. If you tell me when it is due, I'll put it under To confirm for your calendar."),
        OutsideAsk.Deed.Print => PromptLanguage.A("我不能替你打印，这一步要你自己来。", "I can't print anything for you, so that is left to you."),
        OutsideAsk.Deed.Meet => PromptLanguage.A("我不能替你去约，这一步要你自己来。约好以后把日期和时间告诉我，我放进「待确认」，你确认了才写进日历。",
            "I can't arrange a meeting for you, so that is left to you. Once it is set, tell me the date and time: I put it under To confirm, and it goes into the calendar after you confirm."),
        OutsideAsk.Deed.Phone => PromptLanguage.A("我不能打电话，这一步要你自己来。要的话，我可以先帮你列好要说的几点。", "I can't make phone calls, so that is left to you. If it helps, I can list what to say first."),
        _ => PromptLanguage.A("我不能替你预订、买票或者点东西，这一步要你自己来。定好以后把日期和时间告诉我，我放进「待确认」，你确认后写进日历。",
            "I can't book, buy or order anything for you, so that is left to you. Once it is booked, tell me the day and time, and I'll put it under To confirm for your calendar."),
    };

    /// <summary>The same as a note under an answer or a card.</summary>
    public static string LeftToYou(OutsideAsk.Deed deed) => deed switch
    {
        OutsideAsk.Deed.Send => PromptLanguage.A("我不能替你发，到时候要你自己发。", "I can't send it for you; you need to send it yourself."),
        OutsideAsk.Deed.HandIn => PromptLanguage.A("我不能替你交，到时候要你自己交。", "I can't hand it in for you; you need to do it yourself."),
        OutsideAsk.Deed.Print => PromptLanguage.A("我不能替你打印，到时候要你自己打印。", "I can't print it for you; you need to print it yourself."),
        OutsideAsk.Deed.Meet => PromptLanguage.A("我不能替你去约，要你自己约。", "I can't arrange it with them for you; you need to do that yourself."),
        OutsideAsk.Deed.Phone => PromptLanguage.A("我不能打电话，到时候要你自己打。", "I can't make the call for you; you need to call yourself."),
        _ => PromptLanguage.A("我不能替你预订或者买票，要你自己来。", "I can't book or buy it for you; you need to do it yourself."),
    };

    public static string NotSent() => PromptLanguage.A("我不能替你发送、提交或者下载东西，这一步还没有做，要你自己来。", "I can't send, hand in or download anything for you, so that has not been done. You need to do it yourself.");
    public static string TaskThere(string title) => PromptLanguage.A($"任务里已经有「{Shown(title)}」，没有再提。", $"\"{Shown(title)}\" is already in your tasks.", $"\"{Shown(title)}\" sudah ada dalam tugas anda.");
    public static string TaskNotStaged(string title) => PromptLanguage.A($"「{title}」没有放成，待确认里没有这一条。请再说一遍，或到任务页手动添加。",
        $"\"{title}\" could not be put under To confirm. Say it again, or add it on the Tasks page.",
        $"\"{title}\" tidak dapat diletakkan di Pengesahan. Sebut sekali lagi, atau tambah sendiri di halaman Tugas.");

    // design 48, 4-9 (T150 to T156): the day a screenshot's message was sent
    public static string T150(IReadOnlyList<string> words) => PromptLanguage.A($"图里写的{string.Concat(words.Take(4).Select(w => $"「{w}」"))}，那条消息是哪天发的？",
        $"The picture says {AndList(words.Take(4).Select(w => $"\"{w}\""))}. Which day was that message sent?",
        $"Gambar ini menyebut {AndList(words.Take(4).Select(w => $"\"{w}\""))}. Pada hari apakah mesej itu dihantar?");
    /// <summary>R4: the message's own time has a date and a weekday that disagree.</summary>
    public static string T152(string row) => PromptLanguage.A($"图里那条消息的时间写的是「{row}」，日期和星期对不上。它是哪天发的？",
        $"The date and the weekday of the message's own time, \"{row}\", do not match. Which day was it sent?",
        $"Tarikh dan hari pada masa mesej itu, \"{row}\", tidak sepadan. Pada hari apakah mesej itu dihantar?");
    public static string T153(DateTime example) => PromptLanguage.A($"按下面的一天。更早的直接写日期，比如「{AnswerDates.Date(example, TurnClock.Today, "zh")}」。",
        $"Press a day below. For an earlier one, type its date, such as \"{AnswerDates.Date(example, TurnClock.Today, "en")}\".",
        $"Tekan satu hari di bawah. Untuk hari yang lebih awal, taip tarikhnya, contohnya \"{AnswerDates.Date(example, TurnClock.Today, "en")}\".");
    public static string T154() => PromptLanguage.A("没听出是哪一天。", "I could not tell which day.", "Saya tidak dapat menentukan harinya.");
    public static string T155(DateTime day) => PromptLanguage.A($"{Day(day)}还没到，消息不会是那天发的。", $"{Day(day)} is still to come, so the message was not sent then.",
        $"{Day(day)} belum tiba, jadi mesej itu tidak mungkin dihantar pada hari itu.");
    public static string T156(int n) => PromptLanguage.A($"从那天算，这 {n} 条都已经过去了，没有加。", $"Counted from that day, all {n} have passed, so nothing was added.",
        $"Dikira dari hari itu, kesemua {n} item sudah lepas, jadi tiada apa-apa ditambah.");
    /// <summary>R3: a pasted picture that shows no time is counted as sent today, and the answer says so.</summary>
    public static string T157() => PromptLanguage.A("图里没写消息是哪天发的，按今天发的算。如果是更早的消息，点「修改」改日期。",
        "The picture does not show when the message was sent, so it is counted from today. If it is older, change the date under \"Edit\".",
        "Gambar ini tidak menunjukkan bila mesej itu dihantar, jadi tarikhnya dikira dari hari ini. Jika mesej itu lebih lama, tukar tarikhnya di \"Sunting\".");
    public static string OtherDay() => PromptLanguage.A("选日期", "Another day", "Hari lain");
    public static string SentOn(DateTime day, DateTime today) => (today - day).Days switch
    {
        0 => PromptLanguage.A($"今天（{Day(day)}）", $"Today ({Day(day)})", $"Hari ini ({Day(day)})"),
        1 => PromptLanguage.A($"昨天（{Day(day)}）", $"Yesterday ({Day(day)})", $"Semalam ({Day(day)})"),
        _ => Day(day),
    };

    /// <summary>4-9: an item's day as a listing and a button say it: the picture's own word ("明天") while the day of its message is not known.</summary>
    internal static string DayOf(ImageEventCandidate c) => c.Sent is null ? Day(c.Date) : c.Words;

    /// <summary>The same with its hours.</summary>
    internal static string WhenOf(ImageEventCandidate c, bool saidEnd = false, DateTime? today = null)
    {
        var end = saidEnd && c.EndAssumed ? null : c.End;
        return c.Sent is null ? AnswerDates.When(c.Date, c.Start, end, false, today)
            : c.Start.Length == 0 ? c.Words : $"{c.Words} {AnswerDates.Range(c.Start, end)}";
    }

    /// <summary>Design 22a, G1: what was read from the picture, shown under the answer (the first 600 characters).</summary>
    public static string PictureText(string text)
    {
        var shown = text.Length <= 600 ? text : text[..600] + "…";
        return PromptLanguage.A("图里读到的字：\n", "Text read from the picture:\n") + shown;
    }

    public static string AllDay() => PromptLanguage.A("记成全天", "All day");
    public static string Morning() => PromptLanguage.A("上午", "Morning");
    public static string Afternoon() => PromptLanguage.A("下午", "Afternoon");
    public static string Evening() => PromptLanguage.A("晚上", "Evening");
    public static string T222(string title, string hour) => PromptLanguage.A($"「{title}」改到{hour}，是上午还是晚上？", $"\"{title}\" at {hour}: in the morning or in the evening?", $"\"{title}\" pada pukul {hour}: pagi atau malam?");
    public static string AddAnyway(DateTime d) => PromptLanguage.A($"仍按{Day(d)}加", $"Add on {Day(d)} anyway", $"Tetap tambah pada {Day(d)}");
    public static string AddAnyway(IReadOnlyList<DateTime> days) => days.Count == 1 ? AddAnyway(days[0])
        : PromptLanguage.A($"仍按{string.Join("、", days.Select(Day))}加", $"Add on {AndList(days.Select(Day))} anyway", $"Tetap tambah pada {AndList(days.Select(Day))}");
    // 12-16 Fable on C04 item 2: the two buttons when later days are among them
    public static string AddPastToo(int n) => PromptLanguage.A("过去的也加", n == 1 ? "Add it too" : "Add them too", "Tambah juga");
    public static string OnlyLater() => PromptLanguage.A("只加后面的", "Only the later ones");

    private static string AndList(IEnumerable<string> items)
    {
        var all = items.ToList();
        return all.Count < 2 ? string.Concat(all) : string.Join(", ", all.Take(all.Count - 1)) + (PromptLanguage.AnswerMalay ? " dan " : " and ") + all[^1];
    }
    public static string DontAdd() => PromptLanguage.A("不加", "Don't add", "Jangan tambah");
}

public sealed partial class CogniCustosRuntime
{
    private OpenFrame? _frame;
    private int _frameSeq;

    /// <summary>Design 22, R9: the clock the frame's ten minutes are measured on (tests set it).</summary>
    public Func<DateTime> FrameClock { get; set; } = () => DateTime.Now;

    /// <summary>Design 22, R9: the open frame, for tests and the command line; null when none.</summary>
    public OpenFrame? CurrentFrame => _frame is { } f && Alive(f) ? f : null;

    private bool Alive(OpenFrame f) => f.Idle < 6 && FrameClock() - f.LastUsed <= TimeSpan.FromMinutes(10)
        && !(f.Waiting != "none" && f.StagedIds.Count == 0 && f.AskedAt > 0 && _lastAtOnce is { } did && did.Turn > f.AskedAt && _turnNo - f.AskedAt >= 2 && !did.Title.Equals(f.Title, StringComparison.OrdinalIgnoreCase));

    /// <summary>Course codes as they are written: ABC123, CAT 304, CPT111A.</summary>
    private static readonly System.Text.RegularExpressions.Regex CourseCode = new(@"\b[A-Z]{2,5} ?\d{3,4}[A-Z]?\b", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// Real-window 12-10 rulings 1, 3, 4 (coordinator 22:25, corrected later the same night): a class typed or pasted in the assistant goes through the same link code as the picture and
    /// mail path (design 26, R7, R11). A place that only says "online via Webex" gives way to the online place ("线上（Webex）"); a
    /// course code in the student's words that the model left out of the title is put back in front.
    /// </summary>
    internal static ImageEventCandidate PastedClass(ImageEventCandidate item, string said)
    {
        if (item.Place is { Length: > 0 } place && MeetingLinks.Platform(place) is not null && !place.Any(char.IsDigit)) item = item with { Place = string.Empty };
        item = ImageEvents.WithLink(item, said);
        // coordinator 12-10 (ruling 3, narrowed): only a code written right before the title's own words; the prompt is not changed
        var at = item.Title.Length > 0 ? said.IndexOf(item.Title, StringComparison.OrdinalIgnoreCase) : -1;
        if (at > 0 && CourseCode.Match(said[..at].TrimEnd()) is { Success: true } code && code.Index + code.Length == said[..at].TrimEnd().Length
            && !item.Title.Replace(" ", "").Contains(code.Value.Replace(" ", ""), StringComparison.OrdinalIgnoreCase))
            item = item with { Title = code.Value + " " + item.Title };
        return item;
    }

    /// <summary>A task whose last day was still asked for when another thing was put down: it is not lost, both are asked about (12-27: "add detergent too", and the first one was gone without a word).</summary>
    private (string Title, int Turn)? _leftTask;

    private OpenFrame NewFrame(string source, string message, string? language = null, string? notice = null)
    {
        _frame = new OpenFrame
        {
            Id = ++_frameSeq, Source = source, LastUsed = FrameClock(), Said = message, Notice = notice, Weekly = _weekly.Once == message ? _weekly.Day : null, Takes = source == "typed" ? _takes : null,
            Language = language ?? (AnswerLanguage.Of(message) == "en" ? "en" : "zh"),
        };
        return _frame;
    }

    /// <summary>
    /// The buttons of the last answer. The window shows them through <see cref="ChatReply.Choices"/> and sends a pressed button's
    /// label back as the next message; <see cref="ChatReplyAsync(string, ChatTurn?, CancellationToken)"/> finds the action by that label.
    /// </summary>
    private IReadOnlyList<ChatAction>? _lastActions;

    private ChatReply FrameReply(string answer, IReadOnlyList<ChatAction>? actions = null)
    {
        if (_lastActions is { } before) _olderActions = _olderActions.Concat(before).TakeLast(40).ToList();
        (_lastActions, _actionsTurn) = (actions, _turnNo);
        if (actions?.Any(a => a.Id.Contains(":c1:pick:", StringComparison.Ordinal)) == true) _whichActions = (actions, _turnNo);
        return new(answer, []) { ByProgram = true, Actions = actions, Choices = actions?.Select(a => a.Label).ToList() };
    }

    /// <summary>The action of the last answer's button with this label, when the message is exactly that label.</summary>
    private ChatAction? Pressed(string message) =>
        _lastActions?.FirstOrDefault(a => string.Equals(a.Label, (message ?? string.Empty).Trim(), StringComparison.Ordinal));

    /// <summary>The buttons of answers before the last one: they stay on the screen when the student typed something else instead.</summary>
    private List<ChatAction> _olderActions = [];

    /// <summary>
    /// 12-24: a button of an older answer pressed now comes back as its label, and "仍改到 12月9日 周三" was read as a new sentence about whatever is
    /// open. One that opens a page still does; one that answered a question says the question has expired. Null when the words may as well be typed.
    /// </summary>
    private ChatReply? PressedLate(string message)
    {
        var label = (message ?? string.Empty).Trim();
        if (_olderActions.LastOrDefault(a => string.Equals(a.Label, label, StringComparison.Ordinal)) is not { } old) return null;
        if ((CalendarDayPressed(old.Id) ?? SettingsPressed(old.Id)) is { } opened) return opened;
        if (!old.Id.Contains(":c1:", StringComparison.Ordinal) || label.Length < 6 || !label.Any(char.IsDigit)) return null;
        return ChatReply.Of(FrameMessages.Expired(true)) with { ByProgram = true };   // what is asked now stays asked
    }

    private static readonly System.Text.RegularExpressions.Regex LeadRequest = new(
        @"提前\s*[\d一二两三四五六七八九十半]+\s*个?\s*半?\s*(?:分钟|小时|钟头|天)[^。！？\n]{0,8}?(?:提醒|通知|叫我)"
        // "小组会开始前一个小时提醒我一下", "开会前半小时叫我", "小组会一小时前提醒我" (12-24)
        + @"|(?:(?:开始|上课|开会|出发|截止)?(?:之前|以前|前)\s*(?:的)?\s*[\d一二两三四五六七八九十半]+\s*个?\s*半?\s*(?:分钟|小时|钟头)|[\d一二两三四五六七八九十半]+\s*个?\s*半?\s*(?:分钟|小时|钟头)\s*(?:之前|以前|前))\s*(?:的时候)?\s*(?:记得|再|就|要|帮我|给我)?\s*(?:提醒|通知|叫)(?:一下|一声)?我?(?:一下|一声)?"
        // 「小组会开始的时候提醒我」, "remind me when the meeting starts" (12-25)
        + @"|(?:一)?(?:开始|到点|到时间|上课|开会)(?:的)?(?:时候|时)\s*(?:记得|再|就|要|帮我|给我)?\s*(?:提醒|通知|叫)(?:一下|一声)?我?(?:一下|一声)?|(?:remind|notify|alert|tell)\s+me\s+when\s+(?=(?:it|(?:the|my|our)\s[^,.;?!\n]{2,40}?)\s+(?:starts?|begins?|is\s+about\s+to\s+(?:start|begin))\b)"
        + @"|(?:remind|notify|alert)\s+me\s+(?:(?:about|of)\s+(?:it|that)\s+)?(?:\d+|an?|half an?|one|two)\s*(?:minutes?|mins?|hours?|days?)\s+(?:before(?:hand)?|early|earlier|ahead|prior)(?:\s+(?:of|to))?(?:\s+time)?"
        + @"|\b(?:do|put|give\s+me|make|get|need|want)\s+(?:me\s+)?(?:an?\s+|the\s+)?(?:reminder|alert|notification|heads[-\s]?up|nudge|ping)\s+(?:for\s+(?:it|that|this)\s+)?(?:for\s+)?(?:\d+|an?|half\s+an?|one|two)\s*(?:minutes?|mins?|hours?|days?)\s+(?:before(?:hand)?|early|earlier|ahead|prior)"
        + @"|(?:give|send)\s+me\s+an?\s+(?:reminder|heads[- ]?up|nudge|shout)\s+(?:\d+|an?|half an?|one|two)\s*(?:minutes?|mins?|hours?)\s+(?:before|early|earlier|ahead|prior)(?:\s+(?:of|to))?",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Design 22a, S3: a reminder lead cannot be set for one entry; the answer that staged something says so, with the lead that is set.</summary>
    internal ChatReply LeadNote(string message, ChatReply reply) =>
        reply.Actions?.Any(a => a.Id.EndsWith(":ok", StringComparison.Ordinal)) == true && LeadRequest.Match(message ?? string.Empty) is { Success: true } m
            ? reply with { Answer = reply.Answer + "\n" + (LeadNow() is var now && now == LeadMinutes(m.Value) ? FrameMessages.T32Same(now) : FrameMessages.T32(m.Value.Trim(), now)) }
            : reply;

    internal const int MostDaysInARow = 14;

    private string Act(OpenFrame f, string what) => $"f{f.Id}:{what}";

    /// <summary>R13: what is open is dropped: the one asked about, or the button for what already waits under To confirm.</summary>
    private async Task<ChatReply> DropOpenAsync(OpenFrame open, string message, CancellationToken ct)
    {
        // 12-16 Fable on C04 (FB-01 ②): one thing of the sentence is being asked about: only it is dropped (T55) and the next one
        // is taken up; "剩下的都不要了", "skip the rest" drop it and all after it (T56)
        if (open.Queued && open.Waiting != "none") return await DropQueuedAsync(open, DropsTheRest(message), ct).ConfigureAwait(false);
        // 22a M5 (C05): T21 with the card's own "忽略" button; only the press drops it (a model reads a sigh as cancel too)
        var waiting = PendingStaged(open).Count;
        // 40 R29 (C05): two or more waiting: 「忽略「{the last one put under To confirm}」」 and 「全部忽略（N）」
        if (waiting > 0) return FrameReply(FrameMessages.T21(waiting), waiting == 1 ? [ConfirmActions(open, 1)[^1]] : DropActions(open, waiting));
        // a change that was asked about (which one, that day anyway): nothing was to be added, so T68, and the question is over
        var ofChange = _changeAsk is { Targets.Count: > 0 } asking && asking.FrameId == open.Id;
        (_frame, _changeAsk) = (null, null);
        return FrameReply(ofChange ? FrameMessages.T68() : FrameMessages.T16());
    }

    /// <summary>The hour is read in the words it is said in: "改成四点" after an English notice was not read at all.</summary>
    private static bool InEnglish(OpenFrame f, string words) => (f.Language == "en" || words.TrimStart().StartsWith("jam ", StringComparison.OrdinalIgnoreCase) || words.TrimStart().StartsWith("pukul ", StringComparison.OrdinalIgnoreCase)) && !words.Any(SearchTerms.IsCjk);

    /// <summary>
    /// Design 22, R10, R14, R17, R13: a typed request with the frame filled in. Asks for what is missing, one thing at a time, and
    /// stages once title, date and time (or all day) are known. Never a value the program did not read from the student's words.
    /// </summary>
    internal async Task<ChatReply> TypedFlowAsync(IntentFrameValue frame, string message, CancellationToken ct)
    {
        var today = FrameClock().Date;
        var open = CurrentFrame;
        if (IntentFrame.SaysWholeDay(frame.TitleText)) frame = frame with { TitleText = IntentFrame.WithoutWholeDay(frame.TitleText) };
        var read = IntentFrame.Read(frame, message, today);
        var newValue = read.Date is not null || read.Start is not null || read.TimeUnread || frame.TitleText.Length > 0 || ShiftSaid(message) is not null || read.AmPmUnclear && ChangeAsked.IsMatch(message);

        // R13: cancel
        if (frame.Act == "cancel" && open is not null) return await DropOpenAsync(open, message, ct).ConfigureAwait(false);

        // 12-16 Fable on C04 item 2: 「都加」 (「两个都要」, "both") typed while T11 offers 都加（N） does what the button does
        if (open is { Waiting: "conflict", Source: "typed", Either: false } && OfferedCount(open) is > 1 and var t11Offers && AsksForAll(message, t11Offers)
            && TakeAllOffered(open))
            return await NextStepAsync(open, open.Said, ct).ConfigureAwait(false);

        // design 48, 4-9: what answers "which day was it sent" was read before this; the rest is a thing of its own, never the item's day
        if (open is { Waiting: "sent" }) open = null;

        // C17: a task under To confirm is changed by ChangeWhenAsync and ChangeMissingAsync (12-24), before this; the next sentence is a thing of its own
        if (open is { StagedIds.Count: > 0, Waiting: "none" } && (open.IsTask || PendingStaged(open) is { Count: > 0 } hand && hand.All(c => c.Proposal.Target == BuiltinTools.TargetTasksAdd))) open = null;

        // 22a (a') (line F 12-10 17:20): a change word, but the sentence names another thing than the cards staged ("把明天的讲座改到周五"
        // with 小组会 staged): the cards stay as they are and the sentence goes the way it would with nothing staged
        if (open is { StagedIds.Count: > 0, Waiting: "none" } && (ChangeForOther(message, StagedTitles(open)) || await NamedBetterThereAsync(message, open, ct).ConfigureAwait(false))) open = null;

        // 12-17: a place said for what is waiting ("地点改到 DK2", "it's in Dewan Kuliah 3"); the answer was that the card is still waiting, and the
        // place was lost without a word
        var place = open is { IsTask: false, StagedIds.Count: > 0, Waiting: "none" } && PendingStaged(open).Count > 0 ? PlaceSaid(message, frame.PlaceText) : null;
        if (place is not null && read.Date is null && read.Start is null && !read.TimeUnread && OnlyPlace(message, place))
        {
            open!.LastUsed = FrameClock();
            return PendingStaged(open) is { Count: > 1 } more ? ReviseOneOf(open, more, message, read, place)
                : ReviseCard(PendingStaged(open)[0].Id, new PendingRevision(message, null, null, null, null, false, null, Place: place));
        }

        // R17: already staged, nothing new in this sentence
        // F7: nor are several days for something else nothing new ("28号到30号回老家" with a card confirmed)
        if (open is { StagedIds.Count: > 0 } && !newValue && !FbNewTask.IsMatch(message) && frame.Act is "add" or "supply" or "change"
            && !((read.Dates.Count > 0 || read.Times.Count > 0 || IntentFrame.DaysInARow(message, today)) && !ChangesCard(message, open)))
        {
            open.LastUsed = FrameClock();
            var pending = open.StagedIds.Any(id => Gate.Get(id)?.Status == ProposalStatus.Pending);
            // F17: when it reminds is said only to one who speaks of being reminded
            if (!SpeaksOfReminder.IsMatch(message)) return FrameReply(pending ? FrameMessages.T19() : FrameMessages.T19Written());
            var tail = open.AllDay ? FrameMessages.T13() : pending ? FrameMessages.T12(LeadNow()) : FrameMessages.T12Written(LeadNow());
            return FrameReply(pending ? FrameMessages.T19() + "\n" + tail : tail);
        }

        // 22a M8 (line F 12-10, 9.1): once a card is staged, a sentence changes that card only when (a) it has a change word, (b) nothing
        // of two characters or more is left once dates, times, particles, acknowledgements and negations are out, or (c) it names the
        // card's title. Anything else is a new thing: a new frame whose title the program takes from the sentence (T3 when it finds
        // none), and the staged card stays. The model's act (supply, change) does not override this
        // "Add Lin's birthday reminder on 3 January", right behind the card "Lin's birthday": the plain form of a new thing with a name of its own (12-28)
        var another = open is { StagedIds.Count: > 0, Waiting: "none" } && (!ChangesCard(message, open) || SePlainAdd.IsMatch(message) && ArNewName(message) is { Length: > 1 } its9 && its9.Length > open.Title.Length && its9.Contains(open.Title, StringComparison.OrdinalIgnoreCase) && (NwReader && _meant is { Read.Kind: MeaningReader.Order } || MwReminderOf.IsMatch(its9)));
        // R9: a sentence that fills what the frame waits for (or changes a staged one) is a supply, whatever act the model wrote
        var supply = open is not null && !another && (frame.Act == "supply"
            || open.Waiting != "none" && newValue && !(frame.TitleText.Length > 0 && read.Date is not null && open.Waiting != "title")
            // an hour with no half of the day ("改成四点") is read off the card below, so it counts as said
            || open.StagedIds.Count > 0 && (read.Date is not null || read.Start is not null || (read.TimeUnread || read.AmPmUnclear) && ChangeAsked.IsMatch(message)) && (frame.TitleText.Length == 0 || SharesWord(frame.TitleText, open.Title)));
        // 22a N2 (C04): several things in one sentence, each with its own title and date or time: split by clause, each done as one
        // thing, one question at a time; more than three: T31 and nothing is put under To confirm
        // "1月3号回家，早上七点四十的火车" is one thing, and its name is in the clause with the day
        string? oneThing = null, dayClause = null;
        // 12-24: "…，还有周日之前要把实验报告交了", "…, and I need to hand in the essay by Sunday": one of several things may be a hand-in, and it is a task among them
        bool IsHandIn(string clause) => DueOnDay(clause) || DueAtHour(clause);
        if (!supply && frame.Act is "add" or "supply" && Things(message) is { Count: > 0 } all
            && (!(frame is { Act: "add", Kind: "task" }) || all.Count > 1 && all.Any(IsHandIn) && (!all.All(IsHandIn) || all.All(SaysDay))))
        {
            var before = all.Count;
            var things = WithItsHour(all, out dayClause);
            // one thing on four days is still one thing (12-25)
            if (things.Count > 7 || things.Select(t => TitleFromSentence(t)).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 3) return FrameReply(FrameMessages.T31());
            if (things.Count > 1)
            {
                var many = NewFrame("typed", message);
                many.Queue.AddRange(things);
                return await QueueAsync(many, [], 0, ct).ConfigureAwait(false);
            }

            if (before == 1 && dayClause is null && HourBeside(things[0], message)) dayClause = things[0];   // "周六晚上看电影，八点开始": 晚上 is of that hour
            if (before > 1 || dayClause is not null) oneThing = things[0];
            if (frame.PlaceText.Length == 0 && _whereOf.TryGetValue(things[0], out var there)) frame = frame with { PlaceText = there };
        }

        var f = supply ? open! : NewFrame("typed", message);
        f.LastUsed = FrameClock();
        f.Idle = 0;
        if (!supply) f.IsTask = frame is { Act: "add", Kind: "task" };   // C17
        // 22a N1, N3, N4 (C04): a new thing offers every date or time it said; 或 makes them a choice (no 都加)
        if (!supply)
        {
            read = IntentFrame.Read(frame, message, today, fresh: true);
            f.Either = IntentFrame.Either(message) || read.Choice;
        }

        // 22a (a'): several cards waiting and the sentence changes one of them: the one it names, else the student picks; no guess
        var shifted = read.Date is null && read.Start is null && !read.AmPmUnclear && !read.TimeUnread && ShiftSaid(message) is not null;   // "往后挪一个小时"
        // "gym sat 10am and lunch with mia sunday 1pm", then "move gym to 11am": each of them has a frame of its own, and the lunch was moved (12-26)
        if (open is { StagedIds.Count: > 0, Waiting: "none" } && !(open.IsTask) && (read.Date is not null || read.Start is not null || shifted || read.AmPmUnclear || read.TimeUnread) && (frame.Act is "change" or "supply" || ChangeAsked.IsMatch(message) || shifted)
            && (CardNamedElsewhere(open, message) ?? (read.AmPmUnclear || read.TimeUnread ? OneCardNamed(open, message) : null)) is { } other)
        {
            _frame = open;
            open.LastUsed = FrameClock();
            // "move gym to 11am" comes here as "change gym to 11:00": which half of the day it is, the card says
            return ReviseOneOf(open, [other], message, read.AmPmUnclear || read.TimeUnread ? read with { Start = null, End = null, EndAssumed = false, TimeWords = read.TimeWords is { Length: > 0 } itsHour ? itsHour : frame.TimeText } : read, place);
        }

        if (supply && !f.Queued && (read.Date is not null || read.Start is not null || shifted) && !read.AmPmUnclear && PendingStaged(f) is { Count: > 1 } cards)
            return ReviseOneOf(f, cards, message, read, place);
        if (supply && !f.Queued && shifted && PendingStaged(f) is [var alone])
            return ReviseCard(alone.Id, new PendingRevision(message, null, null, null, null, false, null, Place: place));

        // 40 R26, R28 (C05): the card may have been changed on To confirm (修改) since it was put there: what this sentence does not
        // say, and M3's half of the day and length, come from the card as it is now, not from the table
        if (supply && !f.Queued && f.StagedIds.Count > 0 && Gate.Get(f.StagedIds[^1]) is { Status: ProposalStatus.Pending } card)
            FromCard(f, card.Payload);

        if (another) f.Title = NameFromSentence(message, frame.PlaceText);
        else if (NameIn(ApartFromCalendar(TitleApartFromDay(frame.TitleText, message, read.DateWords), message)) is { Length: > 0 } named && (!supply || f.Title.Length == 0)) f.Title = WithoutOrder(named, message, frame.PlaceText);
        // 22a L2 (C05): no title from the model (none, or one that is not in the sentence): the words the program has left
        // (not for the button under a question about a day: its words are a question, not a name; T3 asks, Fable 12-19 11:17)
        else if (!supply && !_chipAsked && f.Title.Length == 0 && NameFromSentence(DatedLine(message) ?? message, frame.PlaceText) is { Length: >= 2 } left && !OnlyAsksToAdd(left)) f.Title = left;
        else if (f.Waiting == "title" && f.Title.Length == 0)
        {
            // 「周一上午十点帮我加个补课」 typed while the name is asked for is a whole request, and its name is 补课
            var rest = SaysWhen(message) && HourSaid.IsMatch(message) && NameFromSentence(message, frame.PlaceText) is { Length: >= 2 } own && !OnlyAsksToAdd(own) ? own : IntentFrame.WithoutDatesAndTimes(message);
            if (rest.Length > IntentFrame.MaxSpan) rest = rest[..IntentFrame.MaxSpan];
            if (rest.Length > 0 && !OnlyAsksToAdd(rest)) f.Title = rest;
        }

        if (!supply)
        {
            // "周六九点半，图书馆讨论室2，和小组对PPT": two clauses, and one of them is the place the model read
            if (f.Title.Length == 0 && !_chipAsked && frame.PlaceText.Length > 1 && NameFromSentence(message.Replace(frame.PlaceText, " ", StringComparison.OrdinalIgnoreCase)) is { Length: >= 2 } beside && !OnlyAsksToAdd(beside)) f.Title = beside;
            if (oneThing is not null && !oneThing.Contains(f.Title.Length > 0 ? f.Title : "\n", StringComparison.Ordinal) && TitleFromSentence(oneThing) is { Length: > 0 } its) f.Title = its;
            if (dayClause is not null) f.Title = HalfLead.Replace(f.Title, string.Empty);
            (f.Title, f.Place) = NameApart(f.Title, frame.PlaceText, message);
            if (!f.IsTask && oneThing is null && read.TimeWords is { Length: > 0 } && NameOfHour(message, f.Title) is { } ofHour) f.Title = ofHour;
        }

        if (!supply && !f.IsTask && oneThing is null) f.Title = FullerName(f.Title, dayClause ?? message, frame.PlaceText);

        // "去图书馆自习" with the place taken out of it is the shorter "自习": the student's own words are the name
        if (!supply && !f.IsTask && frame.PlaceText.Length > 1 && f.Title.Length is > 0 and <= 4 && f.Title.All(SearchTerms.IsCjk) && message.Contains("去" + frame.PlaceText + f.Title, StringComparison.Ordinal)) f.Title = "去" + frame.PlaceText + f.Title;
        if (f.IsTask) f.Title = TaskTitle(f.Title, today);   // C17: "记个任务：" and the date words are not the task's name
        // "book the train by Sunday" as a task: what is to be done with it is the point
        if (f.IsTask && f.Title.Length > 1 && System.Text.RegularExpressions.Regex.Match(message, $@"(?<!\w)(?:book|order|reserve)\s+(?:(?:the|a|an|my|our|some)\s+)?{System.Text.RegularExpressions.Regex.Escape(f.Title)}(?!\w)", Loose) is { Success: true } booked) f.Title = booked.Value;
        if (frame.PlaceText.Length > 0 && !IntentFrame.IsTheThing(frame.PlaceText, f.Title)) f.Place = frame.PlaceText;
        // "ABC123 quiz 2 on 29 December 9am, DK1" (12-24): the built-in model and the 7B left the room out
        else if (!supply && !f.IsTask && string.IsNullOrEmpty(f.Place) && (RoomClause(message, f.Title) ?? PlaceInWords(message, f.Title)) is { } room && !IntentFrame.IsTheThing(room, f.Title)) f.Place = room;
        // "2/1 2.30pm-4pm 补课 DK B" (12-25): the room right behind the name, with nothing between them
        if (!supply && !f.IsTask && string.IsNullOrEmpty(f.Place) && ImageEvents.RoomIn(f.Title) is { } behind && BareRoom.IsMatch(behind) && f.Title.EndsWith(behind, StringComparison.Ordinal)
            && f.Title[..^behind.Length].Trim(' ', ',', '，', '@') is { Length: >= 2 } nameAlone) (f.Title, f.Place) = (nameAlone, behind);
        // "tutorial at DK A" with the place DK A beside it (built-in)
        if (!supply && !f.IsTask && f.Place is { Length: > 1 } its2 && BareRoom.IsMatch(its2) && System.Text.RegularExpressions.Regex.Replace(f.Title, @"\s*(?:\b(?:at|in)\s+|@\s*|在\s*)" + System.Text.RegularExpressions.Regex.Escape(its2) + @"\s*$", string.Empty, Loose) is { Length: >= 2 } nameOnly) f.Title = nameOnly;
        var eachDay = !supply && !f.IsTask && f.Date is null && EachDaySaid(message, read, f);   // design 64, B2
        // 「周一周三周五晚上六点」 said on a Friday: with Monday and Wednesday beside it, that Friday is the one after them
        if (eachDay && read.Dates.Any(d => d.Date.Date > today)) read = read with { Dates = [.. read.Dates.Select(d => d.Date.Date == today && RelativeDates.WeekdayNamed(d.Text) is not null ? (d.Text, d.Date.AddDays(7)) : d)] };
        if (read.SeveralDates && f.Date is null) (f.DateOptions, f.InARow) = (read.Dates.Take(read.InARow ? MostDaysInARow : eachDay ? 4 : 3).ToList(), read.InARow);
        // F16: "周末两天都去图书馆自习": Saturday and Sunday
        else if (!supply && !f.IsTask && f.Date is null && read.Date is null && read.Clash is null && f.DateOptions.Count == 0 && WeekendDays(message, today) is { } weekend) f.DateOptions = weekend;
        if (!supply && !f.IsTask) f.Title = WeekendLead.Replace(f.Title, string.Empty);
        if (!supply) f.Title = RemindLead.Replace(f.Title, string.Empty);   // 「叫我去拿快递」 (3B)
        if (!supply) f.Title = IntentFrame.WithoutArticle(IntentFrame.WithoutLead(f.Title, message));
        if (!supply && _typedMalay is { } inMalay && LocalMalay.InOwnWords(f.Title, inMalay) is { } ownWords) f.Title = ownWords;
        if (!supply && AnswerLanguage.IsMalaySaid(_typedMalay ?? message)) f.Title = LocalMalay.WithoutHour(f.Title);
        // 「周六一整天都在图书馆复习」 was asked what time it is (3B, 12-24)
        if (!supply && !f.IsTask && read is { Start: null, TimeUnread: false, EndOnly: null } && IntentFrame.SaysWholeDay(oneThing ?? message)) f.AllDay = true;
        if (read.Clash is { } clash) (f.Clash, f.Date, f.DateWords) = (clash, null, null);
        if (read.SeveralTimes && f.Start is null) f.TimeOptions = read.Times.Take(3).ToList();
        // 12-16 Fable on C04 item 2: 「8号到12号开会，都加」: the sentence that offers the days says 都加 in a clause of its own, which is
        // the button pressed at once (T11 is not asked)
        if (!supply && f is { Source: "typed", Either: false } && OfferedCount(f) is > 1 and var sentenceOffers && (eachDay || SaysAllInAClause(message, sentenceOffers) || f.DateOptions.Count > 1 && EachOfThem.IsMatch(message)))
            TakeAllOffered(f);
        // 「改到周六」 of a card on Friday next week: the Saturday after it (12-25)
        if (supply && !f.Queued && f.Date is { } had && read is { Date: { } saidDay, DateWords: { } byWord }) read = read with { Date = WithDay(new PendingRevision(message, saidDay, byWord, null, null, false, null), had).Date };
        var dateChanged = read.Date is not null && read.Date != f.Date;
        if (read.Date is { } d) (f.Date, f.DateWords, f.PastAccepted, f.YearAsked, f.Clash) = (d, read.DateWords, f.PastAccepted && !dateChanged, f.YearAsked && !dateChanged, null);
        // 22a M3 (C05): "改成三点" on a card that is waiting: the card's half of the day, and its length (an end that was a guess
        // stays a guess, an hour on); an all-day card still asks (T20)
        if (supply && f.StagedIds.Count > 0 && !f.AllDay && f.Start is { } was && (read.TimeUnread || read.AmPmUnclear)
            && (read.TimeWords ?? frame.TimeText) is { Length: > 0 } words
            && IntentFrame.LikeBefore(words, was, InEnglish(f, words)) is { } kept)
        {
            // the 12-16 ruling on C05: an end said in the sentence ("改成三点到四点") is used as said; else a length said, else the card's
            var (end, guess, over) = kept.EndAssumed ? KeptEnd(kept.Start, kept.End, message, was, f.End, f.EndAssumed, f.Overnight) : (kept.End, false, null);
            read = read with { Start = kept.Start, AmPmUnclear = false, TimeUnread = false, TimeWords = words, End = end, EndAssumed = guess };
            f.KeptOver = over;
        }
        // 40 R28 and the 12-16 ruling on C05: "改成下午三点" goes through the same rule (14:00–16:00 → 15:00–17:00); an end or a
        // length said in the sentence is used as said ("改成下午三点到四点", "改成下午三点，一个小时")
        else if (supply && !f.Queued && f.StagedIds.Count > 0 && !f.AllDay && f.Start is { } cardStart && read.Start is { } newStart
                 && !read.AmPmUnclear && read.EndAssumed)
        {
            var (end, guess, over) = KeptEnd(newStart, read.End, message, cardStart, f.End, f.EndAssumed, f.Overnight);
            read = read with { End = end, EndAssumed = guess };
            f.KeptOver = over;
        }

        // real window, 12-23: 「这周六上午」, then 「十点吧」: 上午 was said already and is not asked again (T20); 「下午吧」 typed at T20 answers it
        var half = IntentFrame.HalfAlone(oneThing is null ? message : dayClause, read.DateWords);   // "1月3号早上回家，七点四十的火车"
        f.Half = half ?? f.Half;
        var hour = read.TimeUnread || read.AmPmUnclear ? read.TimeWords ?? frame.TimeText : half is not null && f is { Waiting: "ampm", Start: null } ? f.TimeWords : null;
        if (f.Half is { } kept2 && hour is { Length: > 0 } && IntentFrame.WithHalf(hour, kept2, InEnglish(f, hour), half is not null) is { } at)
            read = read with { Start = at.Start, End = at.End, EndAssumed = at.EndAssumed, AmPmUnclear = false, TimeUnread = false, TimeWords = hour };

        if (read.Start is not null && !read.AmPmUnclear)
        {
            (f.Start, f.End, f.EndAssumed, f.TimeWords, f.AllDay) = (read.Start, read.End, read.EndAssumed, read.TimeWords, false);
            (f.Backwards, f.Overnight) = (read.Backwards, read.Overnight);
            if (supply && !f.Queued && f.StagedIds.Count > 0) f.KeptOver ??= read.Overnight;   // 「改成晚上十点半，两个小时」: the answer says where that would end
            if (!read.EndAssumed) f.EndWords = null;   // a whole span replaces an end said alone; a start alone goes with it (K4)
        }
        else if (read.EndOnly is { } endOnly)
            (f.EndWords, f.Start, f.End, f.Backwards, f.Overnight, f.AllDay) = (endOnly, null, null, false, null, false);
        else if (read.TimeUnread || read.AmPmUnclear)
        {
            f.TimeWords = frame.TimeText.Length > 0 ? frame.TimeText : read.TimeWords;
            f.Start = null;
            f.Waiting = "ampm";
        }

        // R14: a staged frame is changed in place
        if (supply && !f.Queued && f.StagedIds.Count > 0 && (read.Date is not null || read.Start is not null))
            return await ReviseStagedAsync(f, message, place, ct).ConfigureAwait(false);

        return await NextStepAsync(f, message, ct).ConfigureAwait(false);
    }

    /// <summary>Design 22, R6 step 3: any of these makes the sentence worth a frame.</summary>
    internal bool NeedsFrame(string message, RouteDecision? ruled) =>
        CurrentFrame is not null
        || SplitAttached(message) is not null
        || ImageEvents.DatesIn(message, FrameClock().Date).Count > 0
        || IntentFrame.AllTimes(message).Count > 0
        || IsChangeRequest(message) || MayChange(message) || PlansAnHour(message) || _taskLead == _turnNo
        || ruled is null;

    /// <summary>
    /// Design 22, R5–R7: one typed turn through the frame. Returns the program's reply when the program handled it, or the route for
    /// the usual path (ask, chat, change, task), or neither when no frame was needed.
    /// </summary>
    /// <summary>「期中考试前一天晚上…」, "the evening before the midterm": the day is said by the name of another entry (<see cref="DayOfThatAsync"/> finds it).</summary>
    private static readonly System.Text.RegularExpressions.Regex ByItsDay = new(@"[前后][一两二三]天|那天|当天|\b(?:day|night|evening|morning)\s+(?:before|after|of)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex BareRoom = new(@"^(?:(?:DK|Dk|dk|LT|BT|BK)[A-Z]?\s?(?:\d{1,3}[A-Z]?|[A-Z])|(?:讲堂|教室|课室|会议室|实验室|报告厅|礼堂|机房)\s?[A-Za-z0-9]{1,4})$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>"… and tell me if anything clashes", 「…，看看有没有冲突」 behind a change or a new entry: the program looks after every change, and says so when there is nothing.</summary>
    private static readonly System.Text.RegularExpressions.Regex ClashTail = new(
        @"[，,。；;\s]*(?:顺便|然后|再|并且?|也)?\s*(?:帮我|给我)?\s*(?:看看|看一?下|告诉我|说一?下|查一?下|检查一?下|提醒我)\s*(?:会不会|有没有|是不是|是否|有无|会否)\s*(?:会|有)?(?:跟|和|与)?\s*(?:别的|其他的?|其它的?|什么)?(?:事情?|安排|东西|日程)?\s*(?:有|会|时间)?\s*(?:冲突|撞(?:上|到|车|期)?|重叠)(?:了)?(?:别的|其他的?|其它的?|什么)?(?:事情?|安排|东西|日程|课)?(?:的|了)?\s*[吗呢啊]?\s*[。？?！!]*\s*$"
        // "…, that doesn't clash with badminton, right?", 「…，不会跟羽毛球冲突吧」 (12-24)
        + @"|[，,。；;]\s*(?:应该|这样|那样|到时候|那|这|它)*\s*(?:(?:跟|和|与)\s*[^，,。？?]{1,14}?)?\s*(?:不会|会不会|没有?|有没有|会|不)\s*(?:(?:跟|和|与)\s*[^，,。？?]{1,14}?)?\s*(?:有|时间)?\s*(?:冲突|撞(?:上|到|车|期)?|重叠)(?:[^，,。？?吧吗么]{0,10})?\s*(?:了)?\s*(?:吧|吗|么|[，,]?\s*(?:对吧|是吧|对吗|是吗))\s*[？?。]*\s*$"
        + @"|\s*[,;.]\s*(?:and\s+|but\s+|so\s+)?(?:(?:that|it|this|which)\s+)?(?:(?:doesn|won|wouldn|shouldn|isn)['’]?t|(?:does|will|would|should|is)(?:\s+not)?|not)\s+(?:(?:it|that|this)\s+)?(?:be\s+)?(?:clash(?:ing)?|overlap(?:ping)?|conflict(?:ing)?|collid(?:e|ing))(?:\s+with\s+[^,.?!]{2,40}?|\s+anything)?\s*,?\s*(?:right|does\s+it|will\s+it|is\s+it|would\s+it|correct|yes|ok(?:ay)?)?\s*\?+\s*$"
        // "…, no clash with badminton right?" (12-25)
        + @"|\s*[,;.]\s*(?:and\s+|but\s+|so\s+)?(?:there(?:['’]?s|\s+(?:is|are|will\s+be))\s+)?no\s+(?:clash(?:es)?|overlaps?|conflicts?)(?:\s+with\s+[^,.?!]{2,40}?)?\s*,?\s*(?:right|correct|yes|ok(?:ay)?|is\s+there|are\s+there)?\s*\?+\s*$"
        + @"|[,;]?\s+(?:and|then)\s+(?:also\s+)?(?:please\s+)?(?:tell\s+me|let\s+me\s+know|check|see|warn\s+me)\s+(?:if|whether)\s+(?:(?:it|that|this|anything|something|there['’]?s|there\s+(?:is|are|will\s+be))\s+)*(?:(?:anything|any|something|an?)\s+)?(?:clash(?:es|ing)?|overlaps?|conflicts?|collides?)(?:\s+with\s+[^,.?!]{2,30})?\s*[.?!]*\s*$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>「…，来得及吗」, "…, can I make it?" behind what is to be put down or moved: whether something else is there then.</summary>
    private static readonly System.Text.RegularExpressions.Regex FitsTail = new(
        @"[，,。；;]\s*(?:那|这样|到时候|我|时间|还)*\s*(?:来得及|来不来得及|来不及|赶得[上及]|赶不赶得[上及]|赶不上)\s*了?(?:吗|吧|么|嘛|不)?\s*[？?]*\s*$"
        + @"|[,;.]\s*(?:and\s+|so\s+)?(?:(?:will|can|could|would|do)\s+I\s+(?:still\s+)?(?:make\s+it|have\s+(?:enough\s+)?time(?:\s+for\s+(?:it|that))?)|is\s+there\s+(?:enough\s+)?time(?:\s+for\s+(?:it|that))?)(?:\s+(?:then|in\s+time))?\s*\??\s*$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private async Task<(ChatReply? Handled, RouteDecision? Decision)?> ClashTooAsync(string message, CancellationToken ct)
    {
        if (message.Contains('\n') || (ClashTail.Match(message) is { Success: true } asked ? asked : FitsTail.Match(message)) is not { Success: true, Index: > 3 } tail || message[..tail.Index] is not { } main || !SaysWhen(main) && BareHourIn(main) is null || AsksByForm(main) && !OrdersChange(main) && !IsOutrightRequest(main)) return null;
        var (before, written) = (WaitingNow(), _atOnce.Count);
        // 「小组会改到周五上午十点，跟羽毛球不冲突吧」, with badminton on this Friday and the meeting next Wednesday: the Friday badminton is on (12-25)
        var today = FrameClock().Date;
        if (ImageEvents.DatesIn(main, today) is [var on] && RelativeDates.IsWeekday(on.Text.Trim())
            && (await AheadAsync(ct).ConfigureAwait(false)).Where(a => a.Day.DayOfWeek == on.Date.DayOfWeek && NamedIn(tail.Value, a.Title, strict: false) > 0).Select(a => a.Day.Date).Distinct().ToList() is [var its])
            main = main.Replace(on.Text, DayText(its, !main.Any(SearchTerms.IsCjk)), StringComparison.Ordinal);
        var (handled, _) = await FrameTurnAsync(main, ct).ConfigureAwait(false);
        if (handled is null) return null;
        // 「跟羽毛球不冲突吧」 asks about one thing by its name: that is what is answered
        var asks = tail.Value.Trim(' ', '，', ',', '。', '.', ';', '；');
        if (handled.ClashLine is null && ClashOf(asks) && await ClashAskedAsync(asks, ct).ConfigureAwait(false) is { } about)
            return (handled with { Answer = handled.Answer.TrimEnd() + "\n" + about.Answer }, null);
        var quiet = handled.ClashLine is null && (_atOnce.Count > written || WaitingNow() is var after && after.Any(w => !before.ContainsKey(w.Key)) && await ClashLineAsync(before, after, ct).ConfigureAwait(false) is null);
        return (quiet ? handled with { Answer = handled.Answer.TrimEnd() + "\n" + FrameMessages.T235() } : handled, null);
    }

    private static readonly System.Text.RegularExpressions.Regex Hail = new(@"^\s*(?:(?:hey(?:\s+there)?|hi(?:\s+there)?|hello|yo|heya|btw|by\s+the\s+way|any\s?ways?|anyhow|嗨|嘿|哈[喽啰罗]|你好|您好|对了|诶|欸|哎|话说)\s*[,，!！~。.]+\s*)+(?=\S)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    // "ok and what about Sunday"
    private static readonly System.Text.RegularExpressions.Regex WhatAboutLead = new(@"^\s*(?:(?:ok(?:ay)?|alright|cool|great|thanks?|and|so|then)[,.!\s]+)+(?=(?:what|how)\s+about\b)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private async Task<(ChatReply? Handled, RouteDecision? Decision)> FrameTurnAsync(string message, CancellationToken ct)
    {
        if (await ClashTooAsync(message, ct).ConfigureAwait(false) is { } looked) return looked;
        (_weekly, _typed, _takes, _perhapsTo) = (default, message, null, null);
        try
        {
            // "hey, group meeting tomorrow at 3pm" (3B, 12-25)
            if (!message.Contains('\n') && Hail.Match(message) is { Success: true } hail && SaysWhen(message[hail.Length..])) message = message[hail.Length..];
            (var step0, message) = AnswersMore(message);   // "2pm is fine", "2 hours from 10am"
            if (step0 is not null) return (Program(_typed ?? message, step0, "frame"), null);
            (var step, message) = await AnsweredPlainlyAsync(message, ct).ConfigureAwait(false);   // 「每天都加」, "only the first day", 「没定」, "in the afternoon", "same time as the dentist"
            if (step is not null) return (Program(_typed ?? message, step, "frame"), null);
            if (await OfferTakenAsync(message, ct).ConfigureAwait(false) is { } taken) return taken;
            if (CurrentFrame is { Waiting: "past" or "passed", Title.Length: > 1 } gone && SomethingElse(message, gone.Title)) _frame = null;
            if (CurrentFrame is not { Waiting: not "none" } && ToldOfPast(message))
            {
                // 「昨天我把实验报告交了」: a task of theirs is done
                if (await TaskDoneAskedAsync(message, ct).ConfigureAwait(false) is { } done) return (Program(message, done, "frame-done"), null);
                if (HourSaid.IsMatch(message)) return (Program(message, new ChatReply(FrameMessages.T261(), []), "frame-day"), null);
                return (null, new RouteDecision(RequestRoute.Chat, "small-talk", false, true, true));
            }
            if (CurrentFrame is not { Waiting: not "none" } && OthersTime(message)) return (null, new RouteDecision(RequestRoute.Chat, "small-talk", false, true, true));
            if (AbleAsked(message) is { } able) return (Program(message, able, "howto-app"), null);
            message = await TellMeIfAsync(message, ct).ConfigureAwait(false);
            if (await OfAnEntryAsync(message, ct).ConfigureAwait(false) is var (ofIt, talk) && (talk || ofIt is not null))   // 「小组会的报告推迟到周五交」
                return ofIt is not null ? (Program(message, ofIt, "frame"), null) : (null, new RouteDecision(RequestRoute.Chat, "small-talk", false, true, true));
            message = await FollowsAsync(AfterToWhat(Courtesy.Without(WhatAboutLead.Replace(message, string.Empty), SaysWhen)), ct).ConfigureAwait(false);   // "badminton too", 「那就周五下午两点复习」
            (var mixed, message) = await MixedAsync(message, ct).ConfigureAwait(false);   // 「算了，不删了」, "the book is returned", "only the dentist"
            if (mixed is not null) return (Program(_typed ?? message, mixed, "own-days"), null);
            if ((await JustDoneAsync(message, ct).ConfigureAwait(false) ?? await ToWhatAsync(message, ct).ConfigureAwait(false)) is { } told) return (Program(_typed ?? message, told, "own-days"), null);
            if (await ComesLateAsync(message, ct).ConfigureAwait(false) is { } comes) return (Program(_typed ?? message, comes, "own-days"), null);
            message = BfHalfApart.Replace(message, "${w}${h}${t}");
            message = ClCanBe.Match(message) is { Success: true } canBe && !message.Any(SearchTerms.IsCjk) ? MoveSpoken.Order(canBe.Groups["c"].Value.Trim()) : message;
            message = ClCanWe.Replace(message, m => $"move {m.Groups["x"].Value} {(m.Groups["back"].Success ? "back" : "forward")} by {m.Groups["amt"].Value}");
            message = WithoutDayInName(OrderInFront(LastClauseDrops(message)), await NamesThereAsync(ct).ConfigureAwait(false));
            if (await NextAfterAsync(message, ct).ConfigureAwait(false) is { } following) return (Program(_typed ?? message, following, "own-days"), null);
            if (await AroundItAsync(message, ct).ConfigureAwait(false) is { } around) return (Program(_typed ?? message, around, "own-days"), null);   // 「开完会以后呢」
            message = await SameTooAsync(await PutToAsync(message, ct).ConfigureAwait(false), ct).ConfigureAwait(false);   // 「小组会放到四点吧」, 「…，实验报告也一样」
            (var there, message) = await StandsThereAsync(message, ct).ConfigureAwait(false);   // 「小组会在日历里吗」
            if (there is not null) return (Program(_typed ?? message, there, "own-days"), null);
            message = await AskedOfAsync(message, ct).ConfigureAwait(false);   // 「小组会的时间」, "the deadline of the lab report"
            if (await HowLongAsync(message, ct).ConfigureAwait(false) is { } length) return (Program(_typed ?? message, length, "own-days"), null);
            (var pointed, message) = await InFocusAsync(message, ct).ConfigureAwait(false);
            if (pointed is not null) return (Program(_typed ?? message, pointed, "own-days"), null);
            message = await WithoutLeadAsync(message, ct).ConfigureAwait(false);
            if (await DueAskedAsync(message, ct).ConfigureAwait(false) is { } dueThen) return (Program(_typed ?? message, dueThen, "own-days"), null);
            message = await DueIsAsync(message, ct).ConfigureAwait(false);
            (message, var either) = await DotHourAsync(message, ct).ConfigureAwait(false);
            if (either is not null) return (Program(_typed ?? message, either, "own-days"), null);
            if (await WhatFirstAsync(message, ct).ConfigureAwait(false) is { } first) return (Program(_typed ?? message, first, "own-days"), null);
            // "gruop meeting to tmr"; "Quiz next Tue 2pm", "两周后的周四", "at half past six"; "三点，不对，四点"
            if ((message.Any(char.IsAsciiLetter) || message.Any(SearchTerms.IsCjk)) && await NamesThereAsync(ct).ConfigureAwait(false) is var known)
            {
                message = SameSoundNames(Respelled.Of(LocalEnglish.Plainly(LocalMalay.Plainly(message, known), known), known), known);
                if (!WorkNow.WantsText(message) && !AsksByForm(message)) message = EntryForm.Plainly(NamedAgain(message), FrameClock().Date);
                // 「ABC101 期中考试是哪天」 of an entry called "ABC101 Midterm Exam"
                if (!ByItsDay.IsMatch(message) && (AsksByForm(message) || ChangeAsked.IsMatch(message) || AsksToDelete(message) || DeleteWord.IsMatch(message) && message.Length <= 40)) message = OtherTongue.Of(message, known);
            }

            message = SelfCorrected(RelativeDates.SpelledOut(RelativeDates.FromNow(MoveSpoken.Plainly(message), FrameClock()), FrameClock().Date), FrameClock().Date);
            if (_heldBack is var (kept, turn) && _turnNo - turn <= 3 && Anyway.IsMatch(message))
            {
                _heldBack = null;
                return await OneAsync(kept, ct).ConfigureAwait(false);
            }

            if (HalfPicked(message) is { } half && await ChangeChoiceAsync(half, ct).ConfigureAwait(false) is { } settled) return (Program(_typed ?? message, settled, "frame"), null);
            if (await HourOfCardAsync(message, ct).ConfigureAwait(false) is { } hourly) return (Program(_typed ?? message, hourly, "frame"), null);
            message = WithoutTheLength(AskedFirst(WithoutNoteColon(await LeansAsync(message, ct).ConfigureAwait(false))));
            if (await GapBetweenAsync(message, ct).ConfigureAwait(false) is { } gap) return (Program(_typed ?? message, gap, "own-days"), null);
            (var whole, message) = await EverythingOfAsync(message, ct).ConfigureAwait(false);   // "can we move everything on Monday to Wednesday"
            if (whole is not null) return (Program(_typed ?? message, whole, "own-days"), null);
            if (await AllOfDayAsync(message, ct).ConfigureAwait(false) is { } all) return (Program(_typed ?? message, all, "own-days"), null);
            message = InARow(HalfByThing.Each(DayForBoth(message)));
            (var part, message) = await BitByBitAsync(message, ct).ConfigureAwait(false);
            if (part is not null) return (Program(_typed ?? message, part, "frame"), null);
            (var bit, message) = await BitsAsync(message, ct).ConfigureAwait(false);
            if (message != _typed) Log?.Invoke("read as: " + message);
            if (bit is not null) return (Program(_typed ?? message, bit, "own-days"), null);
            if (WithoutNoSuchDay(message, FrameClock().Date) is (var kept2, { } noDay)) return await NoSuchDayAsync(message, kept2, noDay, ct).ConfigureAwait(false);
            if (await LeadAskedAsync(message, ct).ConfigureAwait(false) is { } lead) return (Program(message, lead, "own-days"), null);
            (var held, message) = await UnderConditionAsync(message, ct).ConfigureAwait(false);
            if (held is not null) return (Program(message, held, "frame"), null);
            if (await OnlySpokenAsync(message, alone: false, ct).ConfigureAwait(false) is { } spoken) return spoken;
            if (await MovedThenToldAsync(message, ct).ConfigureAwait(false) is { } movedFirst) return (movedFirst, null);
            if (await SeveralAsync(message, ct).ConfigureAwait(false) is { } several) return several;
            if (AsksByForm(message) || IntentFrame.WeeklyAsOnce(message) is not var (once, day)) return await OneAsync(message, ct).ConfigureAwait(false);
            // "every Friday at 3pm", said on a Friday evening: the next one is a week away
            if (ImageEvents.TimeOf(once) is { AmPmUnclear: false } passed && RelativeDates.WeekdayNamed(day) == FrameClock().DayOfWeek && string.CompareOrdinal(passed.Start, FrameClock().ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)) <= 0 && once.IndexOf(day, StringComparison.Ordinal) is >= 0 and var dayAt)
                once = once[..dayAt] + (day.Any(SearchTerms.IsCjk) ? "下" : "next ") + once[dayAt..];
            _weekly = (message, once, day);
            _weeklyAt = _turnNo;
            return await FrameTurnOnceAsync(once, ct).ConfigureAwait(false);
        }
        finally
        {
            _typed = null;
        }
    }

    /// <summary>"2月30号上午十点体检": the note that there is no such day in front of what the rest of the sentence gets ("「体检」是哪一天？").</summary>
    private async Task<(ChatReply? Handled, RouteDecision? Decision)> NoSuchDayAsync(string message, string kept, string note, CancellationToken ct)
    {
        if (AsksByForm(message) || ContentOf(IntentFrame.WithoutDatesAndTimes(kept)).Length < 2 || ImageEvents.DatesIn(kept, FrameClock().Date).Count > 0) return (Program(message, FrameReply(note), "frame"), null);
        var (reply, decision) = await OneAsync(kept, ct).ConfigureAwait(false);
        return reply is null ? (Program(message, FrameReply(note), "frame"), null) : (reply with { Answer = note + PromptLanguage.A("", " ") + reply.Answer }, decision);
    }

    /// <summary>This turn's sentence with a weekday of every week, and as it is read: that weekday once.</summary>
    private (string? Said, string? Once, string? Day) _weekly;

    /// <summary>12-23: "不是让你记日程，是让你帮我发邮件": what was taken for an entry is none. The 1.5B asked 「「不是让你记日程」是哪一天？」.</summary>
    private static readonly System.Text.RegularExpressions.Regex NotAnEntry = new(
        @"^\s*(?:我)?\s*(?:不是|没有?)\s*(?:让|叫|要|想让|想要)你?\s*(?:帮我)?\s*(?:记|加|排|放|添|写进|安排|建)|^\s*(?:no,?\s+)?I(?:['’]m|\s+am|\s+was)?\s*(?:not\s+asking|didn['’]?t\s+ask|not\s+want(?:ing)?|don['’]?t\s+want)\s+(?:you\s+)?(?:to\s+)?(?:add|put|schedule|record|make\s+an?\s+(?:entry|event))\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private async Task<(ChatReply? Handled, RouteDecision? Decision)> FrameTurnOnceAsync(string message, CancellationToken ct)
    {
        _frameTitle = string.Empty; // [C09] R20
        if (NotAnEntry.IsMatch(message) && (CurrentFrame is not { } waits || PendingStaged(waits).Count == 0))
        {
            _frame = null;
            return (Program(message, FrameReply(FrameMessages.T89(WorkNow.Sends(message))), "frame-cancel"), null);
        }

        if (await TbUndoAsync(message, ct).ConfigureAwait(false) is { } unshown) return (Program(message, unshown, "frame-cancel"), null);
        if (TakesBackLast(message) is { } taken) return (Program(message, taken, "frame-cancel"), null);   // the user's rule of 12-24
        if (CurrentFrame is { Waiting: not "none" } && NotYetWanted(message)) message = message.Any(SearchTerms.IsCjk) ? "先别加" : "don't add it";   // 「时间还没定呢，先别加了」 to "what time?"
        // design 50, B4: the last answer asked when an entry should move to, or put its change under To confirm; this sentence may say it (within ten minutes)
        // F6, F8: "周五那个", "不是这个，我说的是小组会" say which one, not when
        if (await OtherThingAsync(message, ct).ConfigureAwait(false) is { } other) return (Program(message, other, "frame-c1"), null);
        // F17: "make it 11 instead", "actually 2pm", "不对，是11点" with a card just put down
        if (_changeWhen is { } again && SaysOtherTime(message))
        {
            _changeWhen = again with { Asked = FrameClock(), Half = null };
            return (Program(message, FrameReply(FrameMessages.T53(again.Target.Title, WhenShown(again.Target))), "frame-c1"), null);
        }

        if (_changeWhen is null && WantsOtherTime(message) && await AskWhenOfCardAsync(ct).ConfigureAwait(false) is { } toWhen) return (Program(message, toWhen, "frame-c1"), null);
        message = PlainChange(message);
        if (_changeWhen is null && await ChangeCardAsync(message, ct).ConfigureAwait(false) is { } ofEntry) return (Program(message, ofEntry, "frame-c1"), null);
        if (_changeWhen is { } asked)
        {
            _changeWhen = null;
            var first = _lastChange;
            if (FrameClock() - asked.Asked <= TimeSpan.FromMinutes(10) && await ChangeWhenAsync(asked, WhenMeant(message), ct).ConfigureAwait(false) is { } moved)
            {
                if (first is not null && first.Thing.Length > 0) _lastChange = first with { Target = first.Target ?? _lastChange?.Target, Card = _lastChange?.Card ?? first.Card, With = message, Turn = _turnNo };
                return (Program(message, moved, "frame-c1"), null);
            }
        }

        if (await PastAnsweredAsync(message, ct).ConfigureAwait(false) is { } past) return (Program(message, past, "frame-c1"), null);   // T81
        // 12-24: "Undo the last thing you added", 「撤销刚才那一步」: nothing undoes it from here; the program says where the student does
        if (StagedTruth.AsksToUndoLast(message))
        {
            // the card just put under To confirm has its own button for that, and a question of ours is dropped, as for "算了"
            if (!StagedTruth.AsksTheWay(message) && CurrentFrame is { } last && (last.Waiting != "none" || PendingStaged(last).Count > 0))
                return (Program(message, await DropOpenAsync(last, message, ct).ConfigureAwait(false), "frame-cancel"), null);
            return (Program(message, FrameReply(StagedTruth.PlainNo(message)), "frame-cancel"), null);
        }

        // 12-24: "I finished the outline, tick it off": the program finds the task and puts "mark as done" under To confirm
        if (await TaskDoneAskedAsync(message, ct).ConfigureAwait(false) is { } ticked) return (Program(message, ticked, "frame-done"), null);
        if (CurrentFrame is null && RefusesOnly(message) && await DoneRefusedAsync(ct).ConfigureAwait(false) is { } untick) return (Program(message, untick, "frame-done"), null);
        // 12-24: "the dentist moved me to 3pm", 「对进度那个改成三点了」: only a change, of a thing that is there under that name; no model is asked
        if (await MovedAlreadyAsync(message, ct).ConfigureAwait(false) is { } stands) return (Program(message, stands, "frame-day"), null);
        if (await PerhapsButAsync(message, ct).ConfigureAwait(false) is { } rumour) return (Program(message, rumour, "frame-day"), null);
        if (await PlaceAloneAsync(message, ct).ConfigureAwait(false) is { } spot) return (Program(message, spot, "frame-c1"), null);
        if (await PlaceSaidAsync(message, ct).ConfigureAwait(false) is { } placed) return (Program(message, placed, "frame-c1"), null);
        if (await RoomSaidAsync(message, ct).ConfigureAwait(false) is { } otherRoom) return (Program(message, otherRoom, "frame-c1"), null);
        if (_newThingTurn != _turnNo && await SaidMovedAsync(message, ct).ConfigureAwait(false) is { } saidMoved) return (Program(message, saidMoved, "frame-c1"), null);
        if (await NoMoreAsync(message, ct).ConfigureAwait(false) is { } noMore) return (Program(message, noMore, "frame-c13"), null);
        if (await DayAskedAsync(message, ct).ConfigureAwait(false) is { } ofTheDay) return (Program(message, ofTheDay, "frame-day"), null);   // 22a Q1
        // 12-17: nothing is open and the sentence only says no ("不要了", "never mind"), or asks to delete and names nothing ("把那个删掉"): the program
        // answers. The 3B said "let's add a meeting with Professor Smith at 2 pm" to the first
        if (CurrentFrame is null && RefusesOnly(message)) return (Program(message, SbLetsBe() ?? FrameReply(FrameMessages.T68()), "frame-cancel"), null);
        // "actually forget it", 「算了」 with a card waiting: the card has its button for that
        if (CurrentFrame is { Waiting: "none" } notWanted && RefusesOnly(message) && PendingStaged(notWanted).Count > 0) return (Program(message, await DropOpenAsync(notWanted, message, ct).ConfigureAwait(false), "frame-cancel"), null);
        // 12-24: "yes", 「好的」 after a card was put down. The 7B asked "What should I call it?"; a card is confirmed with its button
        if (CurrentFrame is { Waiting: "none" } agreed && AgreesOnly.IsMatch(message) && PendingStaged(agreed).Count > 0)
        {
            agreed.LastUsed = FrameClock();
            return (Program(message, FrameReply(FrameMessages.T19(agreed.IsTask)), "frame-supply"), null);
        }

        if (CurrentFrame is null && DeletesNothingNamed(message)) return (Program(message, FrameReply(FrameMessages.T69()), "frame-cancel"), null);
        if (ClosesOnly(message, _textBefore) is { } closing) { _wrote = _textBefore; return (Program(message, closing, "small-talk"), null); }   // design 64, 1.4
        var ruled = RequestClassifier.ByRules(message, q => Manual.SearchGuide(q));
        if (ruled?.Route is RequestRoute.Command or RequestRoute.StudyPlan or RequestRoute.HowTo || !NeedsFrame(message, ruled))
        {
            if (ruled?.Route is not RequestRoute.StudyPlan && await LeanTurnAsync(message, CurrentFrame, ct).ConfigureAwait(false) is { } leant) return leant;   // design 64, F2
            if (CurrentFrame is { } idle) idle.Idle++;
            return (null, null);
        }

        // R26: on a slow computer only the sentences that really need it are read. W17 (real window, 12-24): "后天考线性代数" is one of them; sent to
        // the chat it was answered with a tool's name, and the plan was lost
        if (FrameLight && CurrentFrame is null && SplitAttached(message) is null && !IsChangeRequest(message) && !MayChange(message) && !TellsOfPlan(message))
            // [C09] R26: the basis is frame-light whatever the rules sorted it as
            return (null, ruled is null ? new RouteDecision(RequestRoute.Chat, "frame-light", false, true, false) : ruled with { Basis = "frame-light" });

        // T63 asked what an hour left over is: the answer that names it ("8:40 入场也加上") means the day of that notice
        var (leftOver, _leftOver0) = (_leftHours, _leftHours = null);
        if (leftOver is { } rest && ImageEvents.DatesIn(message, FrameClock().Date).Count == 0 && ImageEvents.TimeOf(message) is { } named
            && rest.Hours.FirstOrDefault(h => h.Said == named.Start) is { Spoken.Length: > 0 } hour)
            message = rest.DateWords + " " + (named.AmPmUnclear || !IntentFrame.SaysHalfOfDay(message) ? message.Replace(named.Text.Trim(), hour.Spoken) : message);
        // design 57, R3: another notice pasted while a question is open is a new thing, not an answer to it
        if (NewNotice(message)) _frame = null;
        // a text to be written is that, whatever waits (12-23: the notice about Friday's discussion moved the card of it)
        var open = WorkNow.TextFor(message) is not null || WorkNow.WantsText(message) && WorkNow.ForStudent(message) ? null : CurrentFrame;
        // 「哦已经买好啦」 to "what time?" of the thing to be bought: it is over, and so is the question
        if (OverBeforeAdded(open, message)) return (Program(message, await DropOpenAsync(open!, message, ct).ConfigureAwait(false), "frame-cancel"), null);
        // 「每周都有」 while the hour is asked: kept (T87 stands under the card), and the question again
        if (open is { IsTask: false, Waiting: not "none" and not "title", Date: not null, Weekly: null, DateWords.Length: > 0 } && message.Length <= 40 && TrWeekly.IsMatch(message))
        {
            open.Weekly = open.DateWords;
            return (Program(message, await NextStepAsync(open, message, ct).ConfigureAwait(false), "frame-supply"), null);
        }

        // C17: "不设截止" / "no due date" typed while a task waits for its due date is read by the program; the model is not asked
        if (open is { IsTask: true, Waiting: "due" } && NoDueSaid.IsMatch(message))
        {
            (open.NoDue, open.LastUsed, open.Idle) = (true, FrameClock(), 0);
            return (Program(message, await NextStepAsync(open, open.Said, ct).ConfigureAwait(false), "frame-supply"), null);
        }

        if (open is { Waiting: "sent" }) open = null;   // design 48, 4-9: its answer was read before this
        // 12-23: T20 asks 上午 or 下午, and the answer typed is one of them ("下午吧", "afternoon"): read by the program; only the button's own words were
        if (open is { Waiting: "ampm", Start: null, TimeWords: { Length: > 0 } words } && HalfAnswered(message, words, InEnglish(open, words)) is { } half
            && IntentFrame.WithHalf(words, half, InEnglish(open, words), true) is { } clock)
        {
            (open.Start, open.End, open.EndAssumed, open.Half, open.Waiting, open.LastUsed, open.Idle) = (clock.Start, clock.End, clock.EndAssumed, half, "none", FrameClock(), 0);
            return (Program(message, await NextStepAsync(open, open.Said, ct).ConfigureAwait(false), "frame-supply"), null);
        }

        var staged = open is { IsTask: false, StagedIds.Count: > 0 } && open.Date is { } sd
            ? $"{open.Title}｜{FrameMessages.Day(sd)}｜{(open.AllDay ? "全天" : open.Start + "–" + open.End)}" : null;
        // F11, F03: the program's own question is answered with a day or an hour alone, or a card waits and the student only wants to be reminded: no model is asked
        var value = OnlyValue(open, message);
        if (value is not null) message = value;
        var waiting = open?.Waiting switch { "title" => "标题", "date" or "due" => "哪一天", "time" or "ampm" => "几点", "which" => "选哪条", _ => null };
        var no = value is null && SaysNo(open, message);
        // a Malay sentence is put into the words the rules read (LocalMalay): a small model takes "tambah mesyuarat kumpulan esok pukul 3 petang" for a question (3B, 12-26). So is one that a rule before has
        // worded as a task or as a thing without its name (「给周五加个任务」 became a task called 「周五加任务」)
        var must = _typedMalay is not null || AnswerLanguage.IsMalaySaid(_saidIn ?? message) || _taskLead == _turnNo || _onlyWhen || _twoDays == _turnNo;
        // what was asked is known already, and nobody has to be asked whether it is something to put down (Meaning.cs)
        var asksOnly = value is null && !no && _meant is { Read.Kind: MeaningReader.Ask or MeaningReader.Know or MeaningReader.App or MeaningReader.Outside or MeaningReader.Text };
        var formed = asksOnly ? new IntentFrameValue("ask", "event", [], false, string.Empty, string.Empty, string.Empty, string.Empty)
            : (must || FormFirst && ClassifyByModel) && value is null && !no && !OnlyRemind(open, message) ? await ByFormAsync(message, open, ct).ConfigureAwait(false) : null;
        var byItsForm = formed;
        if (formed is not null && !must && !asksOnly && !await ReadsForSureAsync(formed, open, message, ct).ConfigureAwait(false)) formed = null;
        // 「周五下午两点交流会，周六小组会，周日下午三点讲座」: every piece has a day and a name of its own; 「每天背单词背到考试」: what repeats is told about by the rules
        if (formed is null && byItsForm?.Act == "add" && LeavesOver && (DayInEveryPiece(message) || !AsksByForm(message) && (PpEveryZh.IsMatch(message) || PpEveryEn.IsMatch(message)))) formed = byItsForm;
        // "any tests next week", 「下周有考试吗」: the calendar says so, or says that there is none (DayAsked.cs)
        if (formed is null && LeavesOver && value is null && !no && ExamsThen.IsMatch(message) && (SaysDay(message) || StretchSaid.IsMatch(message))) formed = new IntentFrameValue("ask", "event", [], false, string.Empty, string.Empty, string.Empty, string.Empty);
        // 「帮我加个日程」, "add meeting": an order, and nothing more. A page of the guide on how it is done came instead (12-29)
        if (formed is null && LeavesOver && value is null && !no && open is not { Waiting: not "none" } && OqBareAdd(message)) formed = new IntentFrameValue("add", OqTaskWord.IsMatch(message) ? "task" : "event", [], false, string.Empty, string.Empty, string.Empty, string.Empty);
        if (formed is null && value is null && !no && open is not { Waiting: not "none" }) formed = FrameOfMeant(message);
        if (formed is not null) Log?.Invoke($"intent frame: by the form of the sentence, no model asked: {formed.Act}/{formed.Kind}");
        // design 64, F2: before a model that sees nothing of the talk is asked
        else if (LeavesOver && value is null && !no && !OnlyRemind(open, message)) return (LeftOver(), null);
        else if (value is null && !no && await LeanTurnAsync(message, open, ct).ConfigureAwait(false) is { } leaned) return leaned;
        var ofReading = formed is null && value is null && !no && open is not { Waiting: not "none" } && !OnlyRemind(open, message) ? FrameOfReading(message) : null;
        if (ofReading is not null) Log?.Invoke($"intent frame: as the model read it: {ofReading.Act}/{ofReading.Kind}");
        if (formed is null && value is null && !no) _frameOfModel = _turnNo;
        var call = (formed ?? ofReading) is { } read0 ? new FrameCall(string.Empty, read0, 0, null, null) : value is null && !no && !OnlyRemind(open, message) ? await FrameAsync(message, waiting, [], false, staged, FrameClock().Date, ct).ConfigureAwait(false)
            : new FrameCall(string.Empty, new IntentFrameValue(no ? "cancel" : "supply", open!.IsTask ? "task" : "event", [], false, string.Empty, string.Empty, string.Empty, string.Empty), 0, null, null);
        if (call.Frame is null && await ByFormAsync(message, open, ct).ConfigureAwait(false) is { } byForm)
        {
            Log?.Invoke($"intent frame: read by the form of the sentence as {byForm.Act}/{byForm.Kind}, the model gave nothing ({call.Failure})");
            call = call with { Frame = byForm };
        }

        if (call.Frame is null)
        {
            // E49 (12-24): on a busy computer the 1.5B's reading ran out of time, and "The New Year dinner is at 7 now, not 8" was said back to the student. What the program finds
            // by itself still holds: a thing that is there and now has another time, or one that is off
            // with a card waiting for something else as well (12-25: 「小组会不开了」 after 「小组会之后去喝咖啡」)
            var off = open is not { Waiting: not "none" } && !AsksByForm(message) ? await DroppedAsync(message, ct).ConfigureAwait(false) : null;
            var unread = new IntentFrameValue(off is not null || SaysCancelled(message) || AsksToDelete(message) ? "cancel" : "chat", "event", [], false, string.Empty, string.Empty, string.Empty, string.Empty)
                with { TitleText = off ?? string.Empty };
            if ((open is null || off is not null) && (unread.Act == "cancel" ? await DeleteAskedAsync(unread, message, open, ct).ConfigureAwait(false) : await PerhapsMovedAsync(unread, message, ct).ConfigureAwait(false)) is { } found)
                return (Program(message, found, unread.Act == "cancel" ? "frame-c13" : "frame-c1", call.Model), null);
            if (call.Failure == NoLocalModel) return (null, null);   // nothing to ask: sorted by the rules, and the answer says what works without a model
            // R5: a failure never writes; a move goes the old way, a change request or an open question gets T14, the rest is chat
            // 12-24, the 1.5B on a busy computer: when the time ran out the old way takes another minute and asked "请学生告诉我具体的开始和结束时间": a change says so too
            if (MoveWords.IsMatch(message) && !(call.Failure == "timeout" && IsChangeRequest(message))) return (null, ruled ?? new RouteDecision(RequestRoute.Planner, "frame-failed", false, false, false));
            // 12-17 Fable on V14 (b): a frame call that ran out of time says so (T60); other failures stay T14
            // W17: so does a day with a test or a hand-in ("后天考线性代数"): sent to the chat, the student would not hear that it was not put down
            // 12-24, the 1.5B on a busy computer: a day and an hour too ("我答应小陈明天中午十二点一起吃火锅" was answered "好的，我明天中午12点和你一起去吃火锅")
            if (open is { Waiting: not "none" } && !OnlyFeels(message) || IsChangeRequest(message) || TellsOfPlan(message) && (WorkNow.PlanByForm(message) || DueAtHour(message) || DueOnDay(message)
                    || !message.Contains('\n') && (IntentFrame.AllTimes(message).Count > 0 || SpokenTimes.NightTwelve(message) is not null || SaysDay(message) && BareClock.IsMatch(message))))
                return (Program(message, FrameReply(call.Failure == "timeout" ? FrameMessages.T60() : FrameMessages.T14()), "frame-failed"), null);
            return (null, new RouteDecision(RequestRoute.Chat, "frame-failed", false, true, false) { ClassifierModel = call.Model });
        }

        var frame = IntentFrame.Check(call.Frame, message, 0);
        // design 64, 4.1: 「救命」 read as a cancel, "sleep in then lol" as an answer: there is nothing to act on
        if (formed is null && frame.Act is "cancel" or "supply" or "pick" or "add" or "change" or "ask" && await TalkAloneAsync(message, ct).ConfigureAwait(false)) return (null, new RouteDecision(RequestRoute.Chat, "small-talk", false, true, true) { ClassifierModel = call.Model });
        // F14: "举个例子说明先来先服务" was read as picking one of a list that was never shown
        if (open is null && frame.Act is "pick" or "supply" && !SaysWhen(message) && await InMaterialsAsync(message, ct).ConfigureAwait(false)) frame = frame with { Act = "ask" };
        // 12-17: a notice whose only day stands in one line, between a greeting and thanks, was taken for talk and read back to the student
        // ("初稿请在12月23日前发到群里", 3B): that line is read alone
        if (open is null && frame.Act is "ask" or "chat" && OnlyPasted(message) && SaysNoClass(message)) frame = frame with { Act = "cancel" };
        else if (open is null && frame.Act is "ask" or "chat" && OnlyPasted(message) && DatedLine(message) is { } dated
            && (await FrameAsync(dated, null, [], false, null, FrameClock().Date, ct).ConfigureAwait(false)).Frame is { } alone
            && IntentFrame.Check(alone, dated, 0) is { Act: not ("ask" or "chat") } line)
        {
            (_where, _dated) = ((dated, false), (dated, message));
            (message, frame) = (dated, line.Act is "cancel" or "change" ? line : line with { Act = "add" });
            if (frame.Act != "cancel" && SaysNoClass(dated)) frame = frame with { Act = "cancel" };
        }

        // 12-17: a notice on one line, under its own label, is one whatever the model called it ("教务处通知：12月24日下午2点数据库讲座，一楼报告厅", 7B)
        // "老师通知：明天的小测取消，下周再说" is one of something called off
        if (open is null && !AsksByForm(message) && !WorkNow.AsksForIt(message) && NoticeLine.IsMatch(message))
        {
            if (SaysCancelled(message)) (_where, frame) = ((message, false), frame with { Act = "cancel" });
            else if (ImageEvents.Find(message, FrameClock().Date, "text").First is not null)
                (_where, frame) = ((message, false), frame.Act is "add" or "change" ? frame : frame with { Act = "add", Kind = "event" });
        }

        // C06 (Fable 12-17, 22a P11): with a notice pasted, only the student's own words ask to add ("Please add this to your
        // calendar." written in the notice is the notice's). Words that ask about the notice itself (a summary, a translation, what
        // it means) are answered from the pasted text, not looked up in the knowledge base, whatever act the model read. The model's
        // add is read as chat only when the student's own words ask something else (a question, a summary); words that are the
        // notice itself (a notice on one line, or one with no request) keep the model's act, as before (line C 12-17: a one-line
        // Webex notice lost its card)
        if (open is null && SplitAttached(message) is { } pasted && !IsChangeRequest(pasted.Words) && !NamesAction(pasted.Words))
        {
            if (AboutTheNotice.IsMatch(pasted.Words))
                return (null, new RouteDecision(RequestRoute.Chat, "frame-notice", false, true, false) { ClassifierModel = call.Model, FrameAct = frame.Act });
            if (frame.Act == "add" && AsksSomethingElse(pasted.Words)) frame = frame with { Act = "chat" };
        }

        var (setting, asks, when) = (LeadRequest.IsMatch(message), AsksByForm(message), SaysWhen(message) || WeekendDays(message, FrameClock().Date) is not null);
        var ahead = (when || IntentFrame.DaysInARow(message, FrameClock().Date)) && !OnlyPast(message) && !OverNow.IsMatch(message);   // "28号到30号回老家": days said by their numbers alone
        // 12-25: "30 Dec 1030 to 1130 consultation" was only said back while the card of something else was waiting (built-in model)
        var better = await NamedBetterThereAsync(message, open, ct).ConfigureAwait(false);
        var free = open is null || open is { Waiting: "none", StagedIds.Count: > 0 } && (better || !ChangesCard(message, open));
        bool PlainPlan() => free && ahead && !asks && !setting && !message.Contains('\n') && NamesEvent(message) && (ImageEvents.TimeOf(message) is not null || BareHourIn(message) is not null)
                 && TellsOfPlan(message) && !WorkNow.WantsText(message) && !WorkNow.BringsText(message) && !ViewOrExplain.IsMatch(message) && !AskingForm.IsMatch(message)
                 && !IsOutrightRequest(message) && !NamesAction(message) && !ChangesSomething(message) && !AboutAThingThere(message)
                 // "meeting tomorrow at 3 pm, draft an agenda" wants the agenda
                 && Clause.Split(message).Where(c => c.Trim().Length > 0).All(c => SaysWhen(c) || BareHourIn(c) is not null || OnlyAPlace(c) || OnlyAsksForEntry(c)
                     // 「好累，明天早上十点还得去实验室开会」 (12-25): the 3B promised to make an entry and the 1.5B turned the hour into figures; a card waits to be confirmed or ignored. A hand-in with 「我好慌」 stays talk
                     || Feels.IsMatch(c) && !DueAtHour(message) && !DueOnDay(message));
        // "remind me to revise paging on Saturday at 10am" read as a change (built-in, 12-25) was answered that nothing was changed, and was not put down
        if (frame.Act is "change" or "ask" or "chat" && open is null && ahead && !asks && !setting && !message.Contains('\n') && RemindsToDo.IsMatch(message) && !AboutAThingThere(message)) frame = frame with { Act = "add" };
        if (frame is { Act: "ask", TitleText.Length: > 0 } && open is null && ahead && !asks && !setting && !WorkNow.AsksForIt(message) && !WorkNow.BringsText(message)
            && await PlanAfterAllAsync(message, ct).ConfigureAwait(false))
            frame = frame with { Act = "add" };
        // the built-in 1.5B cannot be asked the two questions; a day and a test or a hand-in is what the student has to do, whatever it was read as
        // ("后天考线性代数" got a made-up revision plan, acceptance of design 57, 12-24)
        else if (frame.Act is "ask" or "chat" && free && ahead && !asks && !CanAskWhere && WorkNow.PlanByForm(message)) frame = frame with { Act = "add" };
        // so is a named thing with a day and an hour on one line ("Final exam for Statistics: 12 January, 9 am, Hall 3" as ask was only said back)
        else if (frame is { Act: "ask", TitleText.Length: > 0 } && free && ahead && !asks && !setting && !CanAskWhere && !message.Contains('\n') && ImageEvents.TimeOf(message) is not null
                 && !IsOutrightRequest(message) && !NamesAction(message) && !WorkNow.AsksForIt(message) && !WorkNow.BringsText(message)) frame = frame with { Act = "add" };
        // 12-24 (built-in 1.5B): "dentist on the 5th at 10" was answered "You have a dentist appointment …": a day to come and an hour with no question and nothing to
        // be told or written is a plan, whatever it was read as. "帮我约周四下午两点的导师见面" is put down too, and the answer says that arranging it is left to the student
        else if (frame.Act is "ask" or "chat" && free && ahead && !asks && !setting && !message.Contains('\n') && !WorkNow.AsksForIt(message) && !WorkNow.BringsText(message)
                 && !ViewOrExplain.IsMatch(message) && !AskingForm.IsMatch(message) && !AboutAThingThere(message) && !Clause.Split(message).Any(Feels.IsMatch)
                 && (OutsideAsk.Read(message, FrameClock().Date) is { Deed: OutsideAsk.Deed.Meet }
                     || frame.Act == "ask" && !CanAskWhere && (ImageEvents.TimeOf(message) is not null || BareHourIn(message) is not null || IntentFrame.DaysInARow(message, FrameClock().Date)) && !IsOutrightRequest(message) && !NamesAction(message))) frame = frame with { Act = "add" };
        // 「…，报告也拖到周四」: of 实验报告, that is there (built-in 1.5B read a new entry, 12-25)
        else if (_sureChange && open is null && frame.Act is "add" or "ask" or "chat" && AlsoMoved.IsMatch(message)) frame = frame with { Act = "change" };
        // 「我赶不上羽毛球了」 calls nothing off (3B, 12-25)
        else if (frame.Act == "cancel" && CantMakeIt.IsMatch(message) && !Dropped.IsMatch(message) && !DeleteAsk.IsMatch(message)) frame = frame with { Act = "chat" };
        // evaluation C13 (12-24): "今晚八点线上开小组会" was read as a question and answered from the guide (3B): the day, the hour and the kind of event are all said,
        // and nothing is asked, so it is a plan for every model
        else if (frame.Act is "ask" or "chat" && (PlainPlan() || (_sureAdd || _besideTurn == _turnNo) && open is null) || frame.Act != "add" && _newThingTurn == _turnNo && open is null) frame = frame with { Act = "add" };
        if (open is null && frame.Act is "ask" or "chat" or "add" && PlainWholeDay(message)) frame = frame with { Act = "add", Kind = "event" };
        // evaluation E21, C22 (12-24): "Scrap badminton on Friday", "网络实验课今天不上了": the words say that it will not be, and the calendar has it
        var moves = false;
        if (open is not { Waiting: not "none" } && frame.Act != "cancel" && !asks && await DroppedAsync(message, ct).ConfigureAwait(false) is { } dropped) frame = frame with { Act = "cancel", TitleText = dropped };
        else if (frame.Act != "cancel" && !asks && DropsCard(message, open)) frame = frame with { Act = "cancel" };
        else if (open is null && frame.Act == "add" && BesidesDropped(message) is { } besides) message = besides;
        // calendar cases B06, B11, B29, H29, H30, H57 on real models (12-24): "把晨跑改到六点", "ABC123 讲座提前半小时" read as a question were answered from the guide
        else if (open is null && frame.Act is "ask" or "chat" or "change" && !AsksHow.IsMatch(message) && ShiftsAtEnd.Replace(message, "move $1") is var shift
                 && await MovedAsync(shift, ct).ConfigureAwait(false) is { } moved) (frame, message, moves) = (frame.Act == "change" ? frame : frame with { Act = "change", TitleText = moved }, shift, true);
        // X01: "明天下午三点开会" said twice was read as a cancellation the second time (3B): no word of it takes anything away
        if (frame.Act == "cancel" && open is not { Waiting: not "none" } && !asks && ahead && NamesEvent(message) && !message.Contains('\n') && (ImageEvents.TimeOf(message) is not null || BareHourIn(message) is not null)
            && !ChangesSomething(message) && !Dropped.IsMatch(message) && !Refuses.IsMatch(message) && TellsOfPlan(message)) frame = frame with { Act = "add" };
        // "withdraw some money on 26 December at 2:30 pm" (built-in, 12-25) was read as taking the last card back
        else if (frame.Act == "cancel" && open is not { Waiting: not "none" } && !asks && ahead && !message.Contains('\n') && ImageEvents.DatesIn(message, FrameClock().Date).Count > 0 && ImageEvents.TimeOf(message) is not null
                 && !TakesNothing.IsMatch(message) && !ChangesSomething(message) && !Dropped.IsMatch(message) && !Refuses.IsMatch(message) && !DeleteWord.IsMatch(message) && !SaysCancelled(message) && !AsksToDelete(message)
                 && SaidWhole(message, await NamesThereAsync(ct).ConfigureAwait(false)).Count == 0) frame = frame with { Act = "add", Kind = "event" };
        // D05f: "今天开会" and nothing more is a plan with its hour left out, and the hour is asked
        if (open is null && frame.Act is "ask" or "chat" && ahead && !asks && !setting && OnlyDayAndThing(message)) frame = frame with { Act = "add", Kind = "event" };
        // "No maths class this Friday" typed alone says what a pasted notice of it says
        if (open is null && frame.Act is "ask" or "chat" && !asks && NoClassAlone.IsMatch(message) && SaysNoClass(message)) frame = frame with { Act = "cancel" };

        // 「下周一晚上七点到八点瑜伽，下周四……」 read as pick (3B, 12-25) with nothing to pick from: several things to put down
        if (frame.Act == "pick" && !asks && (open is null || open is { Waiting: "none" } && NamesItsOwnThing(message, StagedTitles(open))) && Things(message).Count > 1) frame = frame with { Act = "add" };
        // design 22a, section 9 (S01, line F 12-10): a clock time the program reads in the sentence makes it an event, whatever kind
        // the model gave ("明天晚上8点提醒我交作业"); a task is a date with no time and a hand-in or deadline word
        // "初稿请在12月23日前发到群里", "the lab report is due on 21 December": a task due that day, not an entry that still wants an hour
        if ((open is null || open is { Waiting: "none" } && NamesItsOwnThing(message, StagedTitles(open))) && frame.Act is "supply" or "pick" or "ask" or "chat"
            && HandInToPutDown(message, frame.Act, loose: !CanAskWhere)) frame = frame with { Act = "add" };
        // "老师说作业延到周日晚上十一点五十九": what is due when, whatever it was read as; a task that is there gets the new day (ChangeMissingAsync)
        if (open is null && !asks && frame.Act != "cancel" && WorkMoved.IsMatch(message) && (DueAtHour(message) || DueOnDay(message))) frame = frame with { Act = "add", Kind = "task" };
        // "The project report is due on Wed instead of Mon": the other day is the old one, so it is a change, whatever it was read as
        if (open is null && !asks && ahead && frame.Act is not ("change" or "cancel") && InsteadOf.IsMatch(message) && !WorkNow.BringsText(message)) frame = frame with { Act = "change" };
        // "周日之前把图书馆的书还了" read as a change (built-in 1.5B, 12-24): no word of it changes anything, so it is what the student has to do
        if (open is null && frame.Act == "change" && !asks && ahead && !message.Contains('\n') && !ChangesSomething(message)
            && (DueAtHour(message) || DueOnDay(message) || (ImageEvents.TimeOf(message) is not null || SpokenTimes.Backwards(message) is not null) && !IsOutrightRequest(message) && !NamesAction(message))   // not "帮我把明天的日程理一下"
            && TellsOfPlan(message)) frame = frame with { Act = "add" };
        if (frame.Act == "add" && (DueAtHour(message) || DueOnDay(message))) frame = frame with { Kind = "task" };
        else if (frame is { Act: "add", Kind: "task" } && (ImageEvents.TimeOf(message) is not null || IntentFrame.RepeatsDaily(message) && RemindAsk.IsMatch(message))) frame = frame with { Kind = "event" };
        // design 56, R7: nothing is open and the sentence says no date or time, so there is nothing to fill in or pick, and nothing to add or
        // move without a name either. The small models still wrote supply or add for "懒得打字，能不能直接说" and the program asked "是哪一天？":
        // of 93 questions about the app the 1.5B read 42 that way, the 3B 37, the 7B 18. An outright request ("帮我记一件事") goes on as it
        // did, but for one that only says how early to remind ("能不能提前一个小时提醒我上课"): that is a setting, not an entry. So does a
        // statement read as a change or a cancellation ("组会改时间了", "讲座不去了"): the program looks for the thing
        // with a day in it, a question read as an answer to a question nobody asked ("今天图书馆几点关门" as supply, 3B), or with no name in it
        // ("if I just tell you I have a quiz on Monday, does it get saved"); in an add with a name the question word may stand inside a plan
        // ("周四讲座讲怎么写简历")
        // design 57, R3: a notice pasted with no word of the student's asks nothing, whatever question stands in it
        var bare = OnlyPasted(message);
        // 「看牙医要带两张照片」, "Quiz 2 has 30 questions in 2 hours" (12-25): told about a thing that is there
        if (!bare && !moves && open is not { Waiting: not "none" } && await RemarkOnAsync(message, ct).ConfigureAwait(false) is var (standing, study, fact) && (fact && !Dropped.IsMatch(message) || frame.Act != "cancel"))
        {
            _remark = (standing, _turnNo);
            if (study) frame = frame.Act is "ask" or "chat" ? frame : frame with { Act = "ask", TitleText = string.Empty };
            else if (frame.Act is not ("ask" or "chat")) return (Program(message, Listed(message, FrameMessages.T258(standing), [standing]), "frame-day", call.Model), null);
            else if (fact) return (null, new RouteDecision(RequestRoute.Chat, "small-talk", false, true, true) { ClassifierModel = call.Model, FrameAct = frame.Act });   // no page of the guide is picked for it
        }

        // "we have a race on Sunday, how much water should I drink" is the question it ends in, whatever name the frame found in it (7B, 12-17)
        var question = !bare && open is null && (when ? asks && !IsChangeRequest(message) && (frame.Act is "supply" or "pick" || frame is { Act: "add", TitleText.Length: 0 } || WorkNow.EndsInQuestion(message))
                       : setting || asks && !IsChangeRequest(message));
        // design 57, R1: what is no question by its form may still be work for the answer: the frame took "帮我写个请假条", "split thirty
        // people into four groups" and, on the 7B, half of what was asked about the materials for entries or changes. The model on this
        // computer says where it goes, in the answer now or into the plans; with a day to come or an hour in it two things have to agree
        // (ForNowAsync); a cancellation is not asked about. R2, second version: where it cannot be asked, a sentence with no day and no hour that
        // has no word of something to keep is work for the answer, whatever act was read: with 帮我 taken for a request to add, the built-in 1.5B asked
        // "是哪一天？" of 17 of 60 things to do now (line C, 12-17); with a day, only words that ask for it now
        var nothingToDo = question;
        if (!question && !moves && open is null && formed is null && frame.Act is not ("ask" or "chat" or "cancel"))   // the calendar has what is to be moved: that is something to do
            nothingToDo = ahead && (WorkNow.ToAGroup(message) || OutsideAsk.ArrangesMeeting(message)) || PlainPlan() ? false   // C13 again: read as an add, and then taken for work to answer (3B)
                : ahead && !WorkNow.BringsText(message) ? await ForNowAsync(message, ct).ConfigureAwait(false) ?? WorkNow.AsksForIt(message)
                : !ahead && WorkNow.WritesFewWords(message) ? true
                // 12-23, the 1.5B: 「把数学辅导课删了」, 「辅导课往后挪一个小时」 name no day, and went to a chat that said it had not proposed anything
                : await InTheReplyAsync(message, ct).ConfigureAwait(false) ?? !ahead && !WorkNow.SaysPlan(message) && !AsksToDelete(message) && !(ShiftSaid(message) is not null && NamesEvent(message));
        _forPlans = nothingToDo || frame.Act is "ask" or "chat" ? null : message;
        // a text asked for is one whatever the frame called the sentence ("帮我写个请假条" read as ask, 3B: it asked for the reason and wrote nothing)
        _workNow = nothingToDo && !question || frame.Act is "ask" or "chat" && !asks && !WorkNow.BringsText(message)
            && (WorkNow.WantsText(message) || WorkNow.ForStudent(message) && await InTheReplyAsync(message, ct).ConfigureAwait(false) == true) ? message : null;
        if (nothingToDo && frame.Act is not ("ask" or "chat")) frame = frame with { Act = "ask" };
        // 12-25: with a card waiting, 「给小林写两句生日祝福」 was taken for the same thing said again, and the answer was that the card is waiting
        if (open is { Waiting: "none" } && frame.Act is "add" or "supply" && !ahead && !SaysWhen(message) && (WorkNow.WantsText(message) || WorkNow.WritesFewWords(message)))
        {
            frame = frame with { Act = "ask" };
            _workNow = message;
        }

        // R1, third version: nothing is open and no day is said, so supply and pick have nothing to fill in, and "which day is …?" is a poor answer
        // to a sentence about the program ("keep this on top while I watch a lecture", 7B, 3 of 3 on 12-17). The guide is asked first
        else if (!question && open is null && !when && formed is null && !HasToStudy.IsMatch(message) && (frame.Act is "supply" or "pick" || frame.Act == "add" && !WorkNow.SaysPutDown(message)) && CanPickGuide
                 && await WithGuideAsync(message, new RouteDecision(RequestRoute.Chat, "frame-ask", false, true, false) { ClassifierModel = call.Model, FrameAct = frame.Act }, ct)
                     .ConfigureAwait(false) is { Route: RequestRoute.HowTo } guide)
            return (null, guide);

        // 「时间片太大会怎样」 with a card waiting, read as add (3B, 12-24), was told that the card is still waiting: a question that speaks of no card, day or hour is for the talk
        if (open is { StagedIds.Count: > 0, Waiting: "none" } && frame.Act is "add" or "supply" or "change" or "pick" && AsksOfElse(message, StagedTitles(open))) frame = frame with { Act = "ask", TitleText = string.Empty };
        // design 22a, 9.1 (M8, line F 12-10): with a card staged and nothing asked, the program decides whether the sentence changes that
        // card or is a new thing, whatever act the model gave. A change the model read always goes through M8 (all three tiers read
        // "改成下午四点" as change, which reached the planner's tool loop and staged other cards); a question or a chat goes there only
        // when it changes the card by (a), (b) or (c) and says a date or time ("周六吧", read as ask by the 1.5B). A task the model read
        // with no clock time in the sentence keeps its route (S01). TypedFlowAsync then changes the card (R14) or opens a new frame
        if (open is { IsTask: false, StagedIds.Count: > 0, Waiting: "none" } && frame.Act is "change" or "ask" or "chat"
            && !(frame.Kind == "task" && ImageEvents.TimeOf(message) is null)
            && !better && !ChangeForOther(message, StagedTitles(open))   // 22a (a'): a change for another thing goes on as with nothing staged
            && (frame.Act == "change" || ChangesCard(message, open) && (SaysWhen(message) || ShiftSaid(message) is not null)))
            frame = frame with { Act = "supply", Kind = "event" };
        // "don't let me forget the poster printing on Tuesday" was read as a cancel (3B, 12-17): words for keeping it in mind, and nothing is to go
        if (frame.Act == "cancel" && open is null && WorkNow.KeepsInMind(message) && !AsksToDelete(message)) frame = frame with { Act = "add", Kind = "event" };
        // 「考试是12月20日吗」 read as a cancel: a question without a word that calls anything off is one
        if (frame.Act == "cancel" && open is not { Waiting: not "none" } && AsksByForm(AskedPolitely.Replace(message, string.Empty)) && !DeleteWord.IsMatch(message) && !Dropped.IsMatch(message) && !SaysCancelled(message) && !CallsOffOwnThing(message)) frame = frame with { Act = "ask" };
        // a notice that something is called off is no plan: the 7B read "Our lab session on 22 December is cancelled" as add and asked what time it is
        if (frame.Act is "add" or "supply" or "change" && open is null && (SaysCancelled(message) || bare && SaysNoClass(message))) frame = frame with { Act = "cancel" };
        // C13: "把明天的小组会删掉" read as a change went into the tool loop, which put down a task "删除明天的小组会" (3B, 2 of 15 cases, 12-17)
        // "把小组会删了" with its card waiting was read as supply and answered "待确认里已经有这一条" (3B)
        // "把数学辅导课删了" as a question or as talk (1.5B, 12-23): the form of the sentence says what it asks for
        if (open is not { Waiting: not "none" } && !AddsByMeaning && (frame.Act is "change" or "add" or "supply" or "pick" ? AsksToDelete(message) || CallsOffOwnThing(message) || OnlyDeletes(message)
                : frame.Act is "ask" or "chat" && AsksToDelete(message) && !AsksByForm(AskedPolitely.Replace(message, string.Empty))))
            // H60: with something to add behind it, the name the model gave may be the other thing's
            frame = AnotherAsk.Match(message) is { Success: true, Index: > 0 } next && DeleteContent(message[..next.Index]) is { Length: >= 2 } gone
                ? frame with { Act = "cancel", TitleText = gone, DateText = string.Empty, TimeText = string.Empty } : frame with { Act = "cancel" };
        // "羽毛球删了吧，顺便加个周日下午两点的电影": the name has no word for a kind of event, and the calendar has it
        else if (frame.Act != "cancel" && open is not { Waiting: not "none" } && await DeletesFirstAsync(message, ct).ConfigureAwait(false) is { } first) frame = frame with { Act = "cancel", TitleText = first, DateText = string.Empty, TimeText = string.Empty };
        // "把最后一句删掉" is about the text just written, not about the calendar
        if (frame.Act is "change" or "cancel" or "supply" && open is not { Waiting: not "none" } && PartOfText.IsMatch(message) && DeleteWord.IsMatch(message) && !when) frame = frame with { Act = "chat" };
        // "别再弹那么多通知了" was read as a change or a cancel and looked for in the calendar (3B, 12-17). With no day and no kind of event in the
        // sentence the guide is asked first, as for supply and pick
        // not where a thing of the calendar is named (「把看牙医删了」 got the page on old versions of notes, 3B, 12-26), or a time it is to be moved to (「改到半夜」)
        if (frame.Act is "change" or "cancel" && open is null && !when && !NamesEvent(message) && !CallsOffOwnThing(message) && CanPickGuide && !MovesInTime.IsMatch(message) && !await NamesAThingThereAsync(message, ct).ConfigureAwait(false)
            && await WithGuideAsync(message, new RouteDecision(RequestRoute.Chat, "frame-ask", false, true, false) { ClassifierModel = call.Model, FrameAct = frame.Act }, ct)
                .ConfigureAwait(false) is { Route: RequestRoute.HowTo } page)
            return (null, page);
        // design 48, 4-4: a pasted notice that something is moved, called off or put off is about an entry the calendar has (R3 to R6). The
        // student's own sentence is not one: "把明天的小组会取消" still leads to the Calendar page (C13, design 38, 7.2)
        if (open is null && !nothingToDo && OnlyPasted(message) && await NoticeChangeAsync(BroughtBy(message)?.Text ?? message, "text", null, ct).ConfigureAwait(false) is { } told)
            return (Program(message, await RestOfPasteAsync(BroughtBy(message)?.Text ?? message, told, ct).ConfigureAwait(false), "frame-notice", call.Model), null);
        // 22a C1 (line F 12-10 18:20): a change of a thing that is not a card of this frame is looked for in the calendar and under
        // To confirm first; found nowhere or in several places, the program answers (no tool loop, no card)
        // design 56, R7: nor is it looked for when there is nothing to do ("老是忘记上课，能不能提前叫我一声" got "没有找到「课」")
        // 12-17: "Old time: …" and "New time: …" on lines of their own are a move as well; the tool loop made up an end and a task of it (3B, 7B)
        // design 50, A8: "怎么把明天的会改到周五" asks how when the frame read a question: the guide answers and nothing is moved. Read as a change it is done
        if (open is null && frame.Act is "ask" or "chat" && RequestClassifier.AsksHowTo(message))
            return (null, HowToChange(message, RequestClassifier.FromFrame(frame with { Act = "ask" }, message, q => Manual.SearchGuide(q), call.Model)));
        var move = open is null ? ImageEvents.AsMove(BroughtBy(message)?.Text ?? message, FrameClock().Date) : null;
        if (!nothingToDo && _newThingTurn != _turnNo && (frame.Act != "cancel" || move is not null) && await ChangeMissingAsync(move?.Sentence ?? message, open, ct, move?.Name, readAsChange: frame.Act == "change" || frame.Act is "add" or "supply" && ToldMoved.IsMatch(message)).ConfigureAwait(false) is { } missing
            && (open is not null || frame.Act is not ("ask" or "chat") || await InTheReplyAsync(message, ct).ConfigureAwait(false) != true))
            return (Program(message, missing, "frame-c1", call.Model), null);
        // 12-24: no words the program knows for a change, or the model took it for something else, but a thing that is there is named with another time: is that the one?
        if (open is null && move is null && await PerhapsMovedAsync(frame, message, ct).ConfigureAwait(false) is { } perhaps)
            return (Program(message, perhaps, "frame-c1", call.Model), null);
        // C13 (design 40, section 10): a cancel with no question open that names a thing (or a day, with a delete word): the program
        // lists what the calendar has and leads the way to the Calendar page; nothing is deleted. This chat's cards stay with M5 (T21)
        if (frame.Act == "cancel" && await DeleteAskedAsync(frame, message, open, ct).ConfigureAwait(false) is { } listed)
            return (Program(message, listed, "frame-c13", call.Model), null);
        if (TurnWords.AddsRefusedFor is not null) return (null, new RouteDecision(RequestRoute.Planner, "frame-c1-one", false, false, false) { ClassifierModel = call.Model });
        // C17 (design 22, step 17; 22a S01): a task with no clock time goes through the program's flow as well: the title from
        // title_text, the due date from the student's words, asked for when not said. Only a sentence that says it is a task, a
        // hand-in or a deadline, or the answer to the task's own question: "帮我写一封邮件给老师请假", which all three tiers read as
        // add/task, goes on the old way, and so does any request to write a mail, a letter or a message (Fable, open item 620)
        var taskTurn = frame is { Act: "add", Kind: "task" } && (open is { IsTask: true, Waiting: not "none" } || TaskTurnSaid(message) || DueAtHour(message));
        // design 57, R9 (22a S01): a thing to do with no hour and no word of a hand-in ("备忘：明天带电脑", "提醒我带学生证") went to the planner's tool
        // loop, where the 7B gave it an hour of its own and nothing was staged. With a day to come, and not work to do now (R1), the program
        // does it: a task when its day is the last one ("周五前", "by Friday"), else an entry on that day. With no day the model on this computer
        // says whether it belongs in the plans; said to want an answer now, or not asked, it goes on as before
        if (!taskTurn && !nothingToDo && open is null && frame.Act is "add" or "supply" && frame.Kind != "task" && ImageEvents.TimeOf(message) is null && DueBy(message))
            (taskTurn, frame) = (true, frame with { Act = "add", Kind = "task" });
        if (!taskTurn && !nothingToDo && open is null && frame is { Act: "add", Kind: "task" }
            && (ahead || await InTheReplyAsync(message, ct).ConfigureAwait(false) == false))
        {
            taskTurn = DueBy(message);
            if (!taskTurn) frame = frame with { Kind = "event" };
        }

        if (open is null && (bare && frame.Act != "cancel" || !nothingToDo && frame.Act is "add" or "supply" or "pick")
            && await PastedPlanAsync(message, frame.TitleText, ct).ConfigureAwait(false) is { } put)
            return (Program(message, put, "frame-add", call.Model), null);
        if (frame.Act is "add" && frame.Kind == "event" || taskTurn || frame.Act is "supply" or "pick" || frame.Act == "cancel" && open is not null)
        {
            var reply = LeadNote(message, await TypedFlowAsync(frame, message, ct).ConfigureAwait(false));
            return (Program(message, reply, "frame-" + (frame.Act == "cancel" ? "cancel" : frame.Act), call.Model), null);
        }

        // design 64, 3.7: a change or a cancel of a thing whose name was said in part goes the program's way, with the name in it, and never into the tool loop
        if (frame.Act is "change" or "cancel" && await TouchedOrderAsync(frame.Act, message, ct).ConfigureAwait(false) is { } touchedOrder) return touchedOrder;
        if (open is not null) open.Idle++;
        _frameTitle = frame.TitleText; // [C09] R20: the checked title, for the chip
        // design 56, R4: the frame says it is a question, not what about; shared words alone took "讲多久" to 《到点提醒》. A model that can be
        // held to a form says whether it is about the app (WithGuideAsync); only without one do the words decide
        return (null, RequestClassifier.FromFrame(frame, message, q => CanPickGuide ? [] : Manual.SearchGuide(q), call.Model));
    }

    /// <summary>
    /// 12-26: of 1,511 talks asked on the 3B 87 went wrong, and three quarters of these had one root: the program had read the sentence right by itself (it does so with no model at all), asked the model
    /// all the same, and let a wrong act of the model carry the sentence off: a page of the guide for 「把看牙医删了」, a task nobody spoke of, a Malay plan taken for a question. So what the program reads by
    /// the form of the sentence is not asked about; the model reads what is left: questions, talk, and what names no day, no hour and nothing that is there. Off only in tests of what a wrong act does.
    /// </summary>
    public bool FormFirst { get; set; } = true;

    private static readonly System.Text.RegularExpressions.Regex
        BirthdayName = new(@"(?:生日|诞辰|纪念日)$|\b(?:birthday|anniversary)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant),
        BirthdayParty = new(@"派对|聚|饭|餐|蛋糕|礼物|晚会|唱歌|电影|\b(?:party|dinner|lunch|brunch|breakfast|cake|gifts?|presents?|cards?|celebrat\w*|surprise|meal|drinks?|movie)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>The reading by form has something to hold on to: the program's own question, a day or an hour to come, or a thing that is there.</summary>
    private async Task<bool> ReadsForSureAsync(IntentFrameValue formed, OpenFrame? open, string message, CancellationToken ct)
    {
        if (message.Contains('\n') || message.Length > 160 || SplitAttached(message) is not null) return false;   // a pasted notice is read as before
        // to the question that is open: only what answers it. "who else is coming?" while the hour is asked was taken for the answer, and the question came again (12-26)
        if (open is { Waiting: not "none" }) return formed.Act == "supply" && message.Length <= 60 && (open.Waiting switch
        {
            "date" or "due" => SaysDay(message),
            "time" or "ampm" => HourSaid.IsMatch(message) || HourSaid.IsMatch("at " + message.TrimStart()) || BareHourIn(message) is not null || HalfOnly.IsMatch(message),
            "title" => !AsksByForm(message) && !AsksWithWord.IsMatch(message),
            _ => !AsksByForm(message),
        });
        if (formed.Act == "add" && _dayBefore is ({ Free: true }, var freeAsked) && _turnNo - freeAsked <= 2 && LastPut() is null && SaysOnlyWhen(message)) return true;   // "ok 4pm": what it is for is asked
        // "and wednesday too same time", "and brunch next day at 11": it leans on what was said before (design 64, E)
        if (formed.Act == "add" && !message.Contains('\n') && (message.Any(SearchTerms.IsCjk) ? LeanHeadZh.IsMatch(message) || LeanLikeZh.IsMatch(message) : LeanHeadEn.IsMatch(message) || LeanLikeEn.IsMatch(message))
            && (OwnTitle(message, !message.Any(SearchTerms.IsCjk)).Length < 2 || LeanNextDay.IsMatch(message) && _talkSoFar.Count > 0)) return false;
        // "its due tomorrow right", 「是明天交对吧」 asks; it became a task called "it's right" (12-26)
        if (formed.Act == "add" && message.Length <= 60 && MeantRightTag.IsMatch(message)) return false;
        // "the essay is due monday and the slides are due wednesday", 「周一交作文，周三交幻灯片」: each piece is a hand-in with its own day and name (12-26)
        if (formed.Act == "add" && SeveralDue(message)) return true;
        // 「论文今晚12点前交，我好慌」: whether that is talk is for the model to say
        if (formed.Act == "add") return !Clause.Split(message).Any(c => c.Trim().Length > 0 && Feels.IsMatch(c)) && SaysWhen(message) && NameFromSentence(message, null) is { Length: > 1 } name && (name.Any(SearchTerms.IsCjk) ? name.Length <= 14 : name.Split(' ').Length <= 7);
        return formed.Act is "change" or "cancel" && await NamesAThingThereAsync(message, ct).ConfigureAwait(false);
    }

    /// <summary>Two pieces or more, and each of them says its day and something of its own.</summary>
    private bool DayInEveryPiece(string message)
    {
        var pieces = Clause.Split(message).Select(c => c.Trim()).Where(c => c.Length > 0).ToList();
        // 「周日上午九点健身，上午十一点洗衣服，晚上八点给妈妈打电话」: the day in front counts for the hours behind it
        return pieces.Count is >= 2 and <= 6 && !AsksByForm(message) && SaysDay(pieces[0]) && pieces.All(c => (SaysDay(c) || HourSaid.IsMatch(c) && IntentFrame.SaysHalfOfDay(c)) && !Feels.IsMatch(c) && IntentFrame.WithoutDatesAndTimes(c).Count(char.IsLetter) >= 2);
    }

    private static readonly System.Text.RegularExpressions.Regex AsksWithWord = new(@"[?？]|什么|怎么|为何|几点|哪|多少|[吗呢]\W*$|^\s*(?:what|who|why|how|when|where|which|whose|is|are|do|does|did|can|could|will|should)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private async Task<bool> NamesAThingThereAsync(string message, CancellationToken ct) =>
        await NamesThereAsync(ct).ConfigureAwait(false) is { Count: > 0 } names && (SaidWhole(message, names).Count > 0 || OtherTongue.Names(message, names));

    private static readonly System.Text.RegularExpressions.Regex MovesInTime = new(@"(?:改|挪|推|移|调|换|提前|延|拖)(?:到|至)\s*(?:今|明|后天|当天|早上|上午|中午|下午|傍晚|晚上|半夜|凌晨|午夜|夜里|(?:这|下)?个?(?:周|星期|礼拜|月)|月底|年底|第二天|那天)|\b(?:move|change|push|shift|put)\s+(?:it|that)\s+(?:to|until|till)\s+(?:midnight|noon|the\s+(?:morning|afternoon|evening|weekend)|next\s+week|later)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>「我要准备小测」, "I need to study for the quiz": what the student has to do, and no question about the program (3B, 12-26).</summary>
    private static readonly System.Text.RegularExpressions.Regex HasToStudy = new(@"^(?:那么?|现在|今天|[，,\s])*我们?(?:还)?(?:要|得|需要|想|打算|该)(?:去|先|开始)?(?:准备|复习|学|预习|背|练|写|做|交)(?!.*(?:怎么|如何|什么|吗))|^\s*(?:(?:so|and|ok(?:ay)?|well)[,\s]+)*(?:i|we)(?:['’]ve)?\s+(?:still\s+|really\s+)?(?:need|have|got|want|must|should)\s+(?:to\s+)?(?:prepare|study|revise|review|practi[sc]e|write|finish|do|hand\s+in|submit)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex AskedPolitely = new(
        @"^\s*(?:(?:你|能不能|可不可以|能否|可以|麻烦你?|请|帮我|帮忙)\s*)+|\s*(?:可以|好|行)?吗?\s*[?？]\s*$|^\s*(?:can|could|would)\s+you\s+(?:please\s+)?",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex HalfOnly = new(
        @"^\s*(?:(?:当然|肯定|必须|应该|是|就|那就|都|嗯|哦|it['’]?s|definitely|obviously|of\s+course|in\s+the|at|the|um|oh)[，,\s]*)*(?:凌晨|早上|早晨|上午|中午|下午|傍晚|晚上|今晚|明晚|明早|morning|afternoon|evening|tonight|night|noon|(?<ap>[ap])\.?m)(?![A-Za-z])\s*(?:吧|的|啊|呢|哦|咯|[，,]?\s*(?:当然|please|obviously|of\s+course|thanks|one))*\s*[。.！!]*\s*$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>The half of the day in the answer to T20: "pm", 「下午吧」, or the hour itself with its half ("3pm", 「下午三点」); the end said before stays.</summary>
    private static string? HalfAnswered(string message, string asked, bool english)
    {
        if (HalfOnly.Match(message) is { Success: true } only) return only.Groups["ap"].Success ? only.Groups["ap"].Value is "p" or "P" ? "下午" : "上午" : IntentFrame.HalfAlone(message, null);
        if (message.Length > 24 || !HourSaid.IsMatch(message) || ImageEvents.TimeOf(message) is not { AmPmUnclear: false, EndAssumed: true, Start.Length: 5 } t || ContentOf(HourSaid.Replace((english ? "at " : string.Empty) + message, " ")).Length > 1) return null;
        var late = string.CompareOrdinal(t.Start, "12:00") >= 0;
        return IntentFrame.WithPeriod(asked, late, english) is { } its && its.Start == t.Start ? late ? "下午" : "上午" : null;
    }

    /// <summary>
    /// Design 56, R7: a question by its form, whatever it is about: a question word or mark, the Chinese "X不X" ("能不能", "会不会",
    /// "可不可以"), or the English and Malay order that puts the verb first ("can it …", "does this …", "boleh tak").
    /// </summary>
    public static bool AsksByForm(string sentence)
    {
        sentence = WithoutUnknown(sentence);
        if (TalkedOver.Match(sentence) is { Success: true } matter && (ImageEvents.TimeOf(sentence[..matter.Index]) is not null || ToRemind.IsMatch(sentence))) sentence = sentence[..matter.Index];
        return IsQuestionForm(Stated.Replace(sentence, " ")) || VerbNotVerb.IsMatch(sentence) || VerbFirst.IsMatch(sentence) || EndsWithNot.IsMatch(sentence);
    }

    private static readonly System.Text.RegularExpressions.Regex EndsWithNot = new("(?:能|可以|会|行|够|有空|有|是|去得了|来得及)[^，,。；;？?！!\\n不]{1,12}不[？?\\s]*$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>「周五下午三点小组讨论选哪个题目」, "group meeting on Friday at 3pm to decide which topic to take": what will be talked over asks nothing now.</summary>
    private static readonly System.Text.RegularExpressions.Regex TalkedOver = new(
        @"(?:讨论|商量|决定|确定|投票|定一?下)(?:一?下)?(?:[^，,。；;！!？?\n]{1,6}?(?:哪|什么|几|多少|谁)|怎么|如何|是否|要不要|哪)[^，,。；;！!？?\n]*[。！!\s]*$"
        + @"|\b(?:discuss|decide|talk\s+about|go\s+over|agree\s+on|figure\s+out)\s+(?:how|what|which|who|when|where|whether|if)\b[^,;!?\n]*[.!\s]*$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant),
        ToRemind = new(@"提醒|记得|别忘|\b(?:remind|remember|don['’]?t\s+forget)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>A verb after its subject states something: "Assignment 2 is due on 22 December" was taken for a question (12-17).</summary>
    private static readonly System.Text.RegularExpressions.Regex Stated = new(@"(?<=[\p{L}\p{N})]\s+)(?:is|are|did|does)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Design 56, R9: a question answered by yes or no ("能不能 …", "… 吗", "can it …", "boleh tak …").</summary>
    public static bool AsksYesOrNo(string sentence) => VerbNotVerb.IsMatch(sentence) || VerbFirst.IsMatch(sentence) || EndsInMa.IsMatch(sentence);

    private static readonly System.Text.RegularExpressions.Regex EndsInMa = new(@"[吗嘛][\s？?。.！!~～]*$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex VerbNotVerb = new(@"(\p{IsCJKUnifiedIdeographs})不\1|能否|有没有|(?<![没不])多(?:久|长|远|大|高|重|贵|早|晚)",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex VerbFirst = new(
        @"(?:^|[,.;:!?？]\s*)(?:(?:can|could|does|is|are|will|would|did|should|may|has)\s+(?:i|it|this|that|these|those|you|we|they|he|she|the|my|your|our|their|its|any\w*|every\w*|some\w*|all|there)"
        + @"|do\s+(?:i|you|we|they|these|those|any\w*|all))\b|\bboleh\s+tak\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Design 57, R9: a day of the sentence is the last one for the thing: "周五前", "下周一之前", "by Friday", "before the 20th".</summary>
    private bool DueBy(string message) => ImageEvents.DatesIn(message, FrameClock().Date).Select(d => System.Text.RegularExpressions.Regex.Escape(d.Text))
        .Any(day => System.Text.RegularExpressions.Regex.IsMatch(message, day + @"\s*(?:之前|以前|前(?![天面后端排期夕]))|\b(?:by|before|until)\s+(?:the\s+)?" + day,
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant));

    /// <summary>Design 57, R1: every date the sentence says has passed ("复习一下昨天讲的内容").</summary>
    private bool OnlyPast(string message) => ImageEvents.DatesIn(message, FrameClock().Date) is { Count: > 0 } dates && dates.All(d => d.Date < FrameClock().Date);

    /// <summary>22a 9.1: the sentence says a date or a clock time the program reads.</summary>
    private bool SaysWhen(string message) =>
        SaysDay(message) || IntentFrame.AllTimes(message).Count > 0 || SpokenTimes.NightTwelve(message) is not null;   // "31号晚上跨年，七点半集合": a day said alone counts (12-24)

    /// <summary>
    /// 12-24: what the form of a sentence says, for a computer whose small model ran out of time (the 1.5B on a slow laptop), or that has none. The steps after the frame correct
    /// whatever act a small model reads, so a plain act is enough: a plan, a hand-in, a change, a thing that is off, or the answer to the program's own question. What it puts down
    /// waits for the student like any other. Null: a question, a text to write or to work on, or talk.
    /// </summary>
    private async Task<IntentFrameValue?> ByFormAsync(string message, OpenFrame? open, CancellationToken ct)
    {
        if (_onlyWhen || _twoDays == _turnNo) return new IntentFrameValue("add", "event", [], false, string.Empty, string.Empty, string.Empty, string.Empty);
        if (LeadRequest.Replace(message, " ").Trim(' ', '，', ',', '。', '.') is { Length: > 3 } noLead) message = noLead;   // "…，提前一小时提醒我" moves nothing
        var moves = DoneEarly.Replace(message, " ");   // "help him move on Sunday" moves nothing either
        var act = _newThingTurn == _turnNo && open is null || _taskLead == _turnNo && open is not { Waiting: not "none" } ? "add"
            : open is { Waiting: not "none" } && !OnlyFeels(message) && !AsksElse(message) ? "supply"   // 「今天好累」 is no answer to 「几点？」
            : AsksByForm(message) || WorkNow.AsksForIt(message) || WorkNow.BringsText(message) || WorkNow.WantsText(message) || PartOfText.IsMatch(message) ? null
            : !AddsByMeaning && (AsksToDelete(message) || SaysCancelled(message) || CallsOffOwnThing(message) || DropsCard(message, open))
              || DeleteAsk.IsMatch(message) && (TaskWord.IsMatch(message) || await InCalendarAsync(DeleteContent(message), ct).ConfigureAwait(false)) ? "cancel"
            : AboutAThingThere(message) || ChangeAsked.IsMatch(moves) || IsMoved.IsMatch(moves) || WorkMoved.IsMatch(moves) || ShiftSaid(message) is not null ? "change"
            : _besideTurn == _turnNo && SaysDay(message) || PlansAnHour(message) || open is null && SeveralDue(message) ? "add"
            : IsChangeRequest(message) && SaysWhen(message) || PlainWholeDay(message) || TellsOfPlan(message) && (WorkNow.PlanByForm(message) || DueAtHour(message) || DueOnDay(message)
                || !message.Contains('\n') && (IntentFrame.AllTimes(message).Count > 0 || SpokenTimes.NightTwelve(message) is not null || SaysDay(message) && (BareClock.IsMatch(message) || HourSaid.IsMatch(message)))) ? "add"
            : null;
        return act is null ? null : new IntentFrameValue(act, DueAtHour(message) || DueOnDay(message) || _taskLead == _turnNo && act == "add" ? "task" : "event", [], false, string.Empty, string.Empty, string.Empty, string.Empty);
    }

    private static readonly System.Text.RegularExpressions.Regex AddsOnDay = new(@"^\W*(?:(?:请|帮我|麻烦你?|再|还|也|那么?|就|好的?|嗯)[，,\s]*)*(?<a>添加|新增|加上?|记上)(?!班|油|入|载|强|快|急|热|倍|到|进|起|错|完|好|了|得|住|这|那|它|个|一)[^，,。？?！!\d]{2,12}[，,\s]+[^，,。？?]{2,12}[。！!\s]*$"
        + @"|^\W*(?:那么?|好的?|嗯|[，,\s])*(?:今天|明天|后天|大后天|(?:这|下)?个?(?:周|星期|礼拜)[一二三四五六日天]|\d{1,2}月\d{1,2}[号日])(?:上午|下午|晚上|中午|早上)?(?:再|要|帮我)?(?<a>添加|新增|加上?|记上)(?!班|油|入|载|强|快|急|热|倍|到|进|起|错|完|好|了|得|住|这|那|它|个|一)[^，,。？?！!\d]{2,12}[。！!\s]*$",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>"the essay is due monday and the slides are due wednesday", 「周一交作文，周三交幻灯片」: hand-ins only, each with its own day and name.</summary>
    private bool SeveralDue(string message) => message.Length <= 160 && !message.Contains('\n') && !AsksByForm(message) && !AboutAThingThere(message) && Things(message) is { Count: > 1 and <= 6 } dues && dues.All(d => DueOnDay(d) || DueAtHour(d))
        && dues.All(d => TaskTitle(TitleFromSentence(d), FrameClock().Date) is { Length: > 1 and <= 40 });

    /// <summary>「看牙医不去了」 while its card waits (12-25): the card is what it drops.</summary>
    private bool DropsCard(string message, OpenFrame? open) => open is { Waiting: "none", StagedIds.Count: > 0 } && message.Length <= 60 && !NewTime.IsMatch(message) && !OnlyWished.IsMatch(message) && !PartOfText.IsMatch(message)
        && Dropped.Match(message) is { Success: true } word && !AnotherAsk.IsMatch(message, word.Index + word.Length) && PendingStaged(open).Any(c => c.Title.Length > 0 && NamesTitle(WithoutDrop(message), c.Title));

    /// <summary>
    /// W17: the sentence says a day to come or an hour, and neither asks anything nor wants something written or done now. "26号前交选课表" and
    /// "圣诞节和室友吃饭" say a day too, which only the reader of questions about a day takes for one.
    /// </summary>
    private bool TellsOfPlan(string message)
    {
        // "我周五下午三点有个面试，帮我放进去，顺便告诉我那天还有没有别的事" asks something as well, and still wants the entry (built-in 1.5B on a busy computer, 12-24)
        var entry = Clause.Split(message).Any(c => WorkNow.SaysPutDown(c) && OnlyAsksForEntry(c));
        if (OnlyPast(message) || OverNow.IsMatch(message) || !entry && (AsksByForm(message) || WorkNow.AsksForIt(message))) return false;   // 「今天考试结束了」: it has been
        if (!entry && message.Length <= 60 && SlThey.IsMatch(message) && !SaysDay(message)) return false;   // "she lands at 3pm": told of somebody, with no day and nothing to put down (12-26)
        if (SaysWhen(message)) return true;
        var (said, between) = DayAsked.Plain(DayAsked.Shorten(message), FrameClock().Date);
        return between.Count > 0 || ImageEvents.DatesIn(said, FrameClock().Date).Count > 0;
    }

    /// <summary>"论文今晚12点前交，我好慌": a part that only says how the student feels, so the sentence is talk when the model took it for talk.</summary>
    private static readonly System.Text.RegularExpressions.Regex Feels = new(
        @"^\s*(?:(?:我|真的?|现在|今天|最近|感觉|觉得|心里)\s*){0,3}(?:(?:好|很|太|有点儿?|真|超|特别|非常|挺|快要?|都)\s*){0,2}(?:慌|紧张|焦虑|害怕|怕|累|烦|困|难过|崩溃|头疼|头大|发愁|愁|着急|急|担心|压力(?:好|很|太|真)?大|没信心|撑不住)(?:死了?|了|啊|呀|哦|呢|啦|极了|得不行|得要命|哭了)*\W*$"
        + @"|^\s*(?:(?:and|but|so)\s+)?i(?:['’]?m|\s+am|\s+feel)\s+(?:(?:so|really|very|a\s+bit|a\s+little|kind\s+of|getting|totally|pretty|quite)\s+){0,2}(?:nervous|stressed(?:\s+out)?|panicking|panicked|worried|scared|tired|exhausted|anxious|freaking\s+out|overwhelmed|terrified)\b[^,.;]{0,30}\W*$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static bool OnlyFeels(string message) => Clause.Split(message).Where(c => c.Trim().Length > 0).ToList() is { Count: > 0 } said && said.All(Feels.IsMatch);

    private static readonly System.Text.RegularExpressions.Regex NoClassAlone = new(@"^\s*(?:(?:we\s+have|there(?:'s|\s+is|\s+will\s+be))\s+)?no\s+[^,.;?!\n]{3,60}[.!]?\s*$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex InsteadOf = new(
        @"\b(?:due|is|are|will\s+be|held|now)\b[^.?!\n]{1,40}\b(?:instead\s+of|rather\s+than)\s+(?:on\s+|at\s+)?(?:\d|(?:this\s+|next\s+)?(?:mon|tues|wednes|thurs|fri|satur|sun)day\b|today\b|tomorrow\b)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>"今天考试结束了", "the exam today is over": it has been, and nothing is to be put down.</summary>
    private static readonly System.Text.RegularExpressions.Regex OverNow = new(@"(?:结束|考完|开完|上完)(?:了|啦)\W*$|\b(?:is|are|was|were)\s+(?:finally\s+)?(?:over|finished|done)\W*$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>The sentence has a word of moving, calling off or taking away something.</summary>
    private bool ChangesSomething(string message) =>
        MayChange(message) || DoneEarly.Replace(message, " ") is var moves && (ChangeAsked.IsMatch(moves) || IsMoved.IsMatch(moves) || WorkMoved.IsMatch(moves) || Moved.IsMatch(moves)) || ShiftSaid(message) is not null
        || SaysCancelled(message) || AsksToDelete(message) || CallsOffOwnThing(message);

    public bool TellsOfPlanForTests(string message) => TellsOfPlan(message);

    private static readonly System.Text.RegularExpressions.Regex NoticeLine = new(
        @"^\s*[【\[（(]?\s*(?:[^\s：:，,。？?]{0,10}(?:通知|公告|预告)|(?:温馨|重要)?提醒|(?:[\w&-]+\s+){0,3}(?:notice|announcement|reminder)|makluman|pengumuman|notis)\s*[】\]）)]?\s*[:：]",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>The line of a pasted notice that was read in its place, and the notice.</summary>
    private (string? Line, string Whole) _dated;

    /// <summary>12-17: the one line of a notice that has a day to come, when no line has an hour; null otherwise.</summary>
    private string? DatedLine(string notice)
    {
        var (today, lines) = (FrameClock().Date, WorkNow.Lines(notice));
        return lines.Count > 1 && lines.Where(l => ImageEvents.DatesIn(l, today).Any(d => d.Date >= today)).ToList() is [{ Length: <= 120 } one] && lines.All(l => ImageEvents.TimeOf(l) is null) ? one : null;
    }

    /// <summary>R21: a turn the program answered is recorded, never added to the model's conversation.</summary>
    private ChatReply Program(string message, ChatReply reply, string basis, string? model = null)
    {
        // only what still waits: right after 「全部确认」 the line under an answer said "3 条提议待确认" (walk of 1.1.2, 12-25)
        var waiting = CurrentFrame?.StagedIds.Distinct().Count(id => Gate.Get(id)?.Status == ProposalStatus.Pending) ?? 0;
        var route = new RouteTrace("planner", basis, model, reply.Answer.Length > 0 && waiting > 0 ? "proposals" : "", waiting, [], null, true, false, null, null);
        RecordRequest(_dated.Line == message ? _dated.Whole : message, new Trace { Model = "program:frame" }, reply.Answer, route);
        return reply with { ByProgram = true, Route = route };
    }

    /// <summary>22a M8 (a): words asking to change the staged card (line F's list, 12-10 9.1).</summary>
    /// <summary>"swap Tuesday's test to the morning", "switch my Wednesday meeting to the library": to a day, an hour, or, for a kind of event, a place.</summary>
    private const string SwitchWords =
        @"(?:\b(?:swap|switch)|(?:^\s*|\bplease\s+|\byou\s+)shift)\b(?=[^.?!,;]{1,60}\bto\s+(?:the\s+|next\s+|this\s+)?(?:\d|(?:mon|tues|wednes|thurs|fri|satur|sun)day|morning|afternoon|evening|tomorrow)\b)"
        + @"|\b(?:swap|switch|shift)\b(?=[^.?!,;]{0,40}\b(?:lecture|class|tutorial|lab|quiz|test|exam|midterm|meeting|seminar|workshop|presentation|discussion|session|talk|interview|lunch|dinner)s?\b[^.?!,;]{0,30}\bto\s+(?:the\s+|our\s+|my\s+)?(?:[\w']+\s+){0,2}?(?:" + EnPlaceKind + @"|zoom|teams|online)\b)";

    internal static readonly System.Text.RegularExpressions.Regex SwitchAsked = new(SwitchWords,
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex ChangeAsked = new(
        // 改革开放史, 换届大会, 挪威语课, 提前批面试, "change management class" are names (12-25)
        @"改(?!革)|(?<![交兑转变替])换(?![届生算季乘药汇])|挪(?!威)|推迟|推后|推到|移到|延到|提前(?!批)|延后|延期|[往向][后前]\s*(?:推|移|延|调|拖|放|错)|\bchange\b(?!\s+management\b)|\bmove\b|\breschedul|\binstead\b|\bpostpone\b|\bdelay\b(?=[^.?!,;]{1,60}\bby\b)|\bpush\b(?=[^.?!,;]{1,60}\bback\b)|" + SwitchWords + "|"
        // F5: "push it to the 28th at 4pm", to a day or an hour; "push the code to 3 branches" is not
        + @"\bpush\b(?=[^.?!,;]{1,60}\b(?:to|till|until)\s+(?:(?:the|next|this)\s+)?(?:tomorrow|tonight|noon|(?:mon|tues?|wed(?:nes)?|thu(?:rs)?|fri|sat(?:ur)?|sun)(?:day)?\b|\d{1,2}(?:st|nd|rd|th|:\d{2}|\s*[ap]\.?m\b|\s+(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec))))|"
        // "bring your matric card and we look forward to seeing you" moves nothing
        + @"\bbring\b(?=(?:(?!\blook(?:ing)?\b|\band\b)[^.?!,;]){1,60}\bforward\b)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// 22a M8 (b): words that name no thing. Line F's list (particles, acknowledgements, 不行, 不对, 算了, 那就) and, read the same
    /// way by line A (12-10, in 待定), the bare request to add or to be reminded, thanks and the pointing words.
    /// </summary>
    private static readonly System.Text.RegularExpressions.Regex NoThing = new(
        @"不行|不对|不是|算了|那就|还是|要不|或者|好的|是的|对的|没问题|收到|知道了|明白了?|谢谢|多谢|"
        + @"也帮我|再帮我|帮我|帮忙|麻烦你?|请你?|也加上|加上|加进去|加进日历|加到日历|放进去|放进日历|记上|记下来|记下|记一下|记得|别忘了|"
        + @"提醒我|提醒一下|提醒|叫我|到时候|那个|这个|那条|这条|那件|这件|"
        + @"\b(?:ok(?:ay)?|yes|yeah|yep|sure|fine|no|not|then|thanks|thank you|please|just|make it|let's|how about|what about|remind me|don't forget|add it|it|that one|this one|that|this)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Characters that name no thing only where they stand alone ("好，四点", "那周六吧"): "旅行" keeps its 行.</summary>
    private static readonly System.Text.RegularExpressions.Regex NoThingAlone = new(@"(?<=^|[\s\p{P}])(?:嗯|好|行|对|是|也|再|就|那|请)+(?=$|[\s\p{P}])");

    private static readonly System.Text.RegularExpressions.Regex Particles = new(@"(?:吧|呀|啊|哦|呢|嘛|啦|了|喔|噢|哈|哇)+(?=$|[\s\p{P}])");

    /// <summary>A clock time with no period or date word (「三点不行，四点」), taken out here whether or not the frame's reader takes it.</summary>
    private static readonly System.Text.RegularExpressions.Regex BareClock = new(
        @"(?:[上下]午|早上|晚上|中午|傍晚|凌晨)?\s*[\d一二两三四五六七八九十]{1,3}\s*(?:点|:|：)\s*(?:半|一刻|三刻|" + SpokenTimes.MinuteWords + @"|[\d一二三四五六七八九十]{1,2}\s*分?)?|\b\d{1,2}(?::\d{2})?\s*(?:am|pm)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>22a M8 (b): what the sentence says besides dates, times and the words above, without spaces and punctuation.</summary>
    internal static string ContentOf(string message)
    {
        var t = BareClock.Replace(IntentFrame.WithoutDatesAndTimes(message ?? string.Empty), " ");
        t = NoThingAlone.Replace(Particles.Replace(NoThing.Replace(t, " "), " "), " ");
        return System.Text.RegularExpressions.Regex.Replace(t, @"[\s\p{P}\p{S}]", string.Empty);
    }

    /// <summary>22a M8: the staged cards' own titles (from their payloads), which (c) looks for in the sentence: the cards still
    /// waiting, else the last one staged, else the frame's title.</summary>
    private IReadOnlyList<string> StagedTitles(OpenFrame f)
    {
        var waiting = PendingStaged(f).Select(c => c.Title).Where(t => t.Length > 0).ToList();
        if (waiting.Count > 0) return waiting;
        if (f.StagedIds.Count == 0 || Gate.Get(f.StagedIds[^1]) is not { } p) return [f.Title];
        return [Field(p.Payload, "title") is { Length: > 0 } t ? t : f.Title];
    }

    private static string Field(string payload, string name)
    {
        try
        {
            using var doc = JsonDocument.Parse(payload);
            return doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }

    /// <summary>22a (a'): the frame's cards still waiting under To confirm, in the order they were staged.</summary>
    /// <summary>Of several cards put down by one sentence, the one that is named.</summary>
    private (string Id, Proposal Proposal, string Title)? OneCardNamed(OpenFrame open, string message)
    {
        var said = LeadRequest.Replace(message, " ");
        var cards = PendingStaged(open);
        var named = cards.Count < 2 ? [] : cards.Where(c => c.Title.Length > 0 && NamesTitle(said, c.Title)).ToList();
        if (named.Count > 1 && named.Where(c => said.Contains(BareName(c.Title), StringComparison.OrdinalIgnoreCase)).ToList() is [var whole]) named = [whole];
        return named is [var one] ? one : null;
    }

    /// <summary>The waiting card the sentence names, when it is none of those put down by this frame.</summary>
    private (string Id, Proposal Proposal, string Title)? CardNamedElsewhere(OpenFrame open, string message)
    {
        var said = LeadRequest.Replace(message, " ");
        if (PendingStaged(open).Any(c => c.Title.Length > 0 && NamesTitle(said, c.Title))) return null;
        var others = Gate.Pending().Where(p => !open.StagedIds.Contains(p.Id) && p.Target is PlannerTools.TargetScheduleAdd or BuiltinTools.TargetTasksAdd).Select(p => (p.Id, Proposal: p, Title: Field(p.Payload, "title"))).Where(c => c.Title.Length > 0 && NamesTitle(said, c.Title)).ToList();
        if (others.Count > 1 && others.Where(c => said.Contains(BareName(c.Title), StringComparison.OrdinalIgnoreCase)).ToList() is [var whole]) others = [whole];
        return others is [var one] ? one : null;
    }

    /// <summary>The card already under To confirm that the last item staged turned out to be; null when it was a new one.</summary>
    private string? _twin;

    private List<(string Id, Proposal Proposal, string Title)> PendingStaged(OpenFrame f) =>
        f.StagedIds.Distinct().Select(id => (Id: id, Proposal: Gate.Get(id)))
            .Where(c => c.Proposal is { Status: ProposalStatus.Pending })
            .Select(c => (c.Id, c.Proposal!, Field(c.Proposal!.Payload, "title"))).ToList();

    /// <summary>22a M8: (a), (b) or (c) holds; false means the sentence is about a new thing.</summary>
    /// <summary>As ChangesStaged, but what the model read as something new, with a name of its own, changes no card (12-27: the flowers for the cousin moved the cousin's graduation).</summary>
    private bool ChangesCard(string message, OpenFrame open) => !(_meant is { Read: { Kind: MeaningReader.Order, Say: [{ } only] } } && VerbOf(only.TrimEnd('.', '。'), only.Any(SearchTerms.IsCjk)) is "add" or "task"
        && NewName(only, only.Any(SearchTerms.IsCjk)) is { Length: > 2 } named && !StagedTitles(open).Any(t => SaidWhole(named, PlannerTools.SplitPlace(t).Title.Trim()) || SaidWhole(t, named))) && ChangesStaged(message, StagedTitles(open));

    internal static bool ChangesStaged(string message, IReadOnlyList<string> stagedTitles)
    {
        // "提前半小时提醒我" asks for a reminder lead (S3, T32): it does not move the card
        var said = LeadRequest.Replace(message ?? string.Empty, " ");
        // (a), and (a') of line F's 17:20 ruling: a change word changes a card unless the sentence names another thing
        if (ChangeAsked.IsMatch(said)) return !ChangeForOther(said, stagedTitles);
        var rest = ContentOf(said);
        if (rest.Length < 2) return true;
        return !StandsAlone(said) && stagedTitles.Any(t => t.Length > 0 && SaysTitle(said, rest, t));
    }

    /// <summary>
    /// Real window, 12-24: "12月30日下午两点小组会，图书馆" after "下周一下午三点小组会" is a second meeting, and it moved the first one, which was in the calendar already. A sentence with a
    /// day, an hour and the name, and with no word that corrects, stands alone; so does one that says 再加一个. "小组会周日吧" and "不对，小组会是周六下午三点" are still about the card.
    /// </summary>
    private static bool StandsAlone(string said) =>
        AnotherOne.IsMatch(said) || AddsAnew.IsMatch(said) && (ImageEvents.TimeOf(said) is not null || BareHourIn(said) is not null) && ImageEvents.DatesIn(said, DateTime.Today).Count > 0 || !Corrects.IsMatch(said) && ImageEvents.TimeOf(said) is not null && ImageEvents.DatesIn(said, DateTime.Today).Count > 0;

    /// <summary>12-26: "add lunch with Ben on Sunday at 1" while "lunch with Mia" waits is a second lunch; it had moved the first one.</summary>
    private static readonly System.Text.RegularExpressions.Regex AddsAnew = new(
        @"^\s*(?:(?:and|also|then|ok(?:ay)?|please|pls|now|so|can\s+you|could\s+you)[,\s]+)*(?:add|schedule|create|book|plan)\s+(?!(?:it|that|this|them|those|these|one|to|in|on|at)\b|(?:an?|one|two|three|half|\d+)\s+(?:more\s+|extra\s+)?(?:an?\s+)?(?:hours?|hrs?|minutes?|mins?|reminder|note|place|location|day|days)\b|(?:the\s+)?(?:place|location|time|end|note|reminder|name)\b)\S"
        + @"|^(?:那么?|再|也|然后|帮我|请|给我|好的?|[，,\s])*(?:加|添|新增|安排|记|约)(?:上|一?下)?(?:一?(?:个|场|次|条|顿|节))(?!\s*(?:半\s*)?(?:小时|钟头|分钟|钟|刻|提醒|备注|地点|月|星期|礼拜))",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex AnotherOne = new(
        @"(?:再|另外?|多|又)\s*(?:帮我|给我)?\s*(?:加|来|约|排|定|订|安排|设|添|建|有|记)?\s*(?:上|了)?\s*(?:[一两二三]\s*)?(?:个|场|次|条|节)(?!\s*(?:半\s*)?(?:小时|钟头|分钟|钟|刻|月|星期|礼拜))|还有\s*(?:[一两二三]\s*)?(?:个|场|次|条|节)|\b(?:another|one\s+more|a\s+second|an\s+extra)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex Corrects = new(
        @"不对|不是|不行|错|应该|应当|其实|更正|抱歉|是|吧(?=\W*$)|\b(?:actually|sorry|not|no|should|is|are|was|wait|mean|meant|correction|instead)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>22a M8 (c), as line A wrote it for 9.1: a word of the title in the sentence, or the sentence's words inside the title.</summary>
    private static bool SaysTitle(string said, string rest, string stagedTitle)
    {
        var plain = IntentFrame.Normalize(BareClock.Replace(IntentFrame.WithoutDatesAndTimes(said), " "));
        foreach (System.Text.RegularExpressions.Match w in TitleWord.Matches(stagedTitle))
        {
            var word = w.Value.ToLowerInvariant();
            // a word of letters is looked for as a word: "Monday the 4th" and "one day later" named the card "Club photo day" (12-29)
            if (word.All(char.IsDigit) || TitleStop.Contains(word) || OnlyADay(word, stagedTitle)) continue;
            if (word[0] < 0x3400 ? System.Text.RegularExpressions.Regex.IsMatch(said, $@"(?<![A-Za-z0-9]){System.Text.RegularExpressions.Regex.Escape(word)}s?(?![A-Za-z0-9])", Loose) : plain.Contains(word, StringComparison.Ordinal)) return true;
        }

        // "小测周六吧": what the sentence says besides the date is part of the title
        return rest.Length > 0 && IntentFrame.Normalize(stagedTitle).Contains(rest.ToLowerInvariant(), StringComparison.Ordinal);
    }

    public static bool ChangesStagedForTests(string message, string stagedTitle) => ChangesStaged(message, [stagedTitle]);

    /// <summary>
    /// 22a (a') (line F 12-10 17:20): the sentence asks for a change, names a thing, and that thing is none of the staged cards
    /// ("把明天的讲座改到周五" with 小组会 staged). With no title to compare, it is not.
    /// </summary>
    internal static bool ChangeForOther(string message, IReadOnlyList<string> stagedTitles)
    {
        var said = LeadRequest.Replace(message ?? string.Empty, " ");
        // "the lecture was moved to 3pm" is told in the passive (12-25)
        if (!ChangeAsked.IsMatch(said) && !IsMoved.IsMatch(said) || !NamesThing(said) || stagedTitles.All(t => t.Length == 0)) return false;
        var rest = ContentOf(said);
        return !stagedTitles.Any(t => t.Length > 0 && (NamesTitle(said, t) || SaysTitle(said, rest, t)));
    }

    public static bool ChangeForOtherForTests(string message, params string[] stagedTitles) => ChangeForOther(message, stagedTitles);

    /// <summary>
    /// 22a (a'): the sentence names a thing: the object of 把/将 … 改 or of "move / change … to" (not 它, 时间, it, the time), or a
    /// kind of event (讲座, 课, quiz, meeting). Dates and clock times are out first.
    /// </summary>
    private static bool NamesThing(string said)
    {
        var plain = BareClock.Replace(IntentFrame.WithoutDatesAndTimes(said), " ");
        if (BaObject.Match(plain) is { Success: true } ba && ObjectContent(ba.Groups[1].Value).Length >= 2) return true;
        if (EnObject.Match(plain) is { Success: true } en && ObjectContent(en.Groups[1].Value).Length >= 2) return true;
        return KindWord.IsMatch(plain) || ReportOf.IsMatch(plain);
    }

    private static readonly System.Text.RegularExpressions.Regex DaysBeside = new(@"^\s*(?:和|跟|与|及|以及|还有|、|,|，|/|&|\band\b|\bon\b|\bthe\b|\s)*\s*$", Loose);

    /// <summary>Design 64, B2: 「周二和周四晚上七点去健身」, "gym on Monday and Wednesday at 6pm": the days stand in one list and share one hour, so each of them is meant and "which one?" is no question.</summary>
    private static bool EachDaySaid(string message, FrameReading read, OpenFrame f)
    {
        if (f.Either || read.Choice || read.InARow || read.Dates.Count is < 2 or > 4 || read.Start is null || read.AmPmUnclear || read.TimeUnread || read.SeveralTimes) return false;
        if (read.Dates.Select(d => d.Date.Date).Distinct().Count() != read.Dates.Count || read.Dates is [var one, var two] && (IntentFrame.NextDayIn(message) is not null && two.Date - one.Date == TimeSpan.FromDays(7) || Holidays.TwoWays(message, TurnClock.Today) is not null)) return false;
        var at = 0;
        for (var i = 0; i < read.Dates.Count; i++)
        {
            if (read.Dates[i].Text is not { Length: > 0 } words || message.IndexOf(words, at, StringComparison.OrdinalIgnoreCase) is not (>= 0 and var here)) return false;
            if (i > 0 && !DaysBeside.IsMatch(message[at..here])) return false;
            at = here + words.Length;
        }

        return true;
    }

    /// <summary>Which of the days said: one "next Friday" read two ways is asked about by its words.</summary>
    private static string DaysAsked(OpenFrame f) => f.DateOptions is [var a, var b] && b.Date - a.Date == TimeSpan.FromDays(7) && IntentFrame.NextDayIn(f.Said) is { } next
        ? FrameMessages.T11Next(next)
        : f.DateOptions.Count == 2 && Holidays.TwoWays(f.Said, TurnClock.Today) is { } holiday ? FrameMessages.T11Next(holiday.Said) : FrameMessages.T11(days: true);

    private static string ObjectContent(string words) => ContentOf(ObjectGlue.Replace(words, " "));

    private static readonly System.Text.RegularExpressions.Regex BaObject = new(@"(?:把|将)\s*(.+?)\s*(?:改|换|挪|推迟|推后|提前|延后|延期|[往向][后前]\s*(?:推|挪|移|延|调))");

    private static readonly System.Text.RegularExpressions.Regex EnObject = new(
        @"\b(?:move|change|reschedule|push|shift|swap|switch|postpone|delay|bring)\s+(?:(?:back|forward)\s+)?(.+?)(?:\s+(?:to|till|until|for|by|back|forward|earlier|later)\b|$)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex ObjectGlue = new(
        @"的|它|时间|日期|一下|同一|一样|[从由]\s*$|\b(?:venue|place|location|room|time|date|day)\s+(?:of|for)\b|\b(?:the|my|our|a|an|time|date|it|one|them|day|on|in|calendar)\b"
        // "move it half an hour earlier": how far is no thing (12-25)
        + @"|\b(?:(?:half|quarter|couple|few|\d+(?:\.5)?|two|three|four|five|ten|fifteen|twenty|thirty)\s+(?:(?:an?|of)\s+)?|\ban?\s+)?(?:hours?|hrs?|minutes?|mins?|days?|weeks?)\b|[半一两二三四五六七八九十\d]+\s*个?\s*(?:半\s*)?(?:小时|钟头|分钟|刻钟|天|星期|礼拜|周(?!年))",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex KindWord = new(
        @"讲座|(?:实验|辅导|复习|习题|体育|选修|补)课|(?:小组|班|例|组|晨|座谈|交流|分享|年)会|(?<!下)课(?!后|间)|测验|小测|考试|期中|期末|作业|会议|组会|例会|开会|班会|讨论|展示|报告|实验|辅导|答辩|面试|活动|比赛"
        + @"|\b(?:lecture|class|tutorial|lab|quiz|test|exam|midterm|meeting|seminar|workshop|presentation|assignment|essay|session|talk|interview|study\s+group)s?\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Design 57, R2: the sentence names a kind of event, a hand-in or a deadline.</summary>
    internal static bool NamesEvent(string sentence) => KindWord.IsMatch(sentence) || TaskSaid.IsMatch(sentence);

    /// <summary>
    /// 22a (a'): the sentence names this title: a course code, an English word or a pair of Chinese characters of it, with the small
    /// table of Chinese and English title words (R25) on the sentence's side.
    /// </summary>
    internal static bool NamesTitle(string said, string title)
    {
        (said, title) = (Unsplit(said), Unsplit(title));
        var s = WithTitleEquivalents(said.ToLowerInvariant());
        foreach (System.Text.RegularExpressions.Match m in NameToken.Matches(title))
        {
            var v = m.Value.ToLowerInvariant();
            if (v[0] >= 0x3400)
            {
                for (var k = 0; k + 1 < v.Length; k++)
                    if (s.Contains(v.Substring(k, 2), StringComparison.Ordinal)) return true;
            }
            else if (!TitleStop.Contains(v) && !StopWords.Contains(v) && !OnlyADay(v, title)
                     && System.Text.RegularExpressions.Regex.IsMatch(s, $@"(?<![a-z0-9]){System.Text.RegularExpressions.Regex.Escape(v)}(?![a-z0-9])"))
                return true;
        }

        return false;
    }

    /// <summary>"day" in a name that has more words ("Club photo day", "Sports day") does not name it by itself.</summary>
    private static bool OnlyADay(string word, string title) => word is "day" or "days" && NameToken.Matches(title).Any(m => m.Value.ToLowerInvariant() is not ("day" or "days") and var other && !TitleStop.Contains(other) && !StopWords.Contains(other));

    /// <summary>12-23: "碰个头", "开个会", "吃了个饭" are 碰头, 开会, 吃饭 with a count in the middle: one name either way.</summary>
    private static string Unsplit(string words) => SplitVerb.Replace(words, string.Empty);

    private static readonly System.Text.RegularExpressions.Regex SplitVerb = new(@"(?<=[碰开见看吃聊打跑散请理考补])(?:了|过)?一?[个次场](?=[头会面牙饭天球步假发试课病医])", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    public static bool NamesTitleForTests(string said, string title) => NamesTitle(said, title);

    private static readonly System.Text.RegularExpressions.Regex NameToken = new(
        @"[A-Za-z]{2,5}\s?\d{3,4}[A-Za-z]?|[A-Za-z]{2,}|\p{IsCJKUnifiedIdeographs}{2,}", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex TitleWord = new(@"\p{IsCJKUnifiedIdeographs}{2,}|[A-Za-z0-9]{2,}");

    private static readonly HashSet<string> TitleStop = new(StringComparer.Ordinal) { "the", "and", "for", "with", "week", "of", "to", "in", "on", "at", "my", "an" };

    /// <summary>
    /// 22a M8 (line F 12-10, 9.1): a new thing's title, taken from the sentence by the program: the one clause left once dates,
    /// times, the reminder lead and the request words are out ("明天晚上8点提醒我交作业" → 交作业, "周三下午三点还有个小组会，也加上"
    /// → 小组会). Empty when no clause or more than one is left; the frame then asks T3.
    /// </summary>
    internal static string TitleFromSentence(string message, string? place = null) => AddBeforeLatin.Replace(SameTimeSaid.Replace(MeInFront.Replace(ArrangeInFront.Replace(WithoutItsHalf(TitleOfSentence(message, place), message), string.Empty), string.Empty), string.Empty), string.Empty);

    /// <summary>「加KTV」, 「加ABC221 期末考试提醒」: the word for adding is no part of a name that begins with letters (12-28).</summary>
    private static readonly System.Text.RegularExpressions.Regex AddBeforeLatin = new("^(?:再)?(?:添加|新增|加上?)(?=[A-Za-z0-9]{2})", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>"add gym at the same time tomorrow" with nothing it could be the same as: the hour is asked for, and the words are no part of the name.</summary>
    private static readonly System.Text.RegularExpressions.Regex SameTimeSaid = new(@"(?<=\S)\s+(?:at\s+)?(?:about\s+)?(?:the\s+)?same\s+(?:time|hour)(?=\s|$)|(?<=[\u4e00-\u9fff])(?:在)?(?:同一?个?|同样的?|一样的?|相同的?)(?:时间|钟点)$|^(?:在)?(?:同一?个?|同样的?|一样的?|相同的?)(?:时间|钟点)(?=[\u4e00-\u9fff]{2})", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>The day behind that the end of a night is said with: no part of the name.</summary>
    private static readonly System.Text.RegularExpressions.Regex NextDaySaid = new(@"(?<=[到至—～~-]\s*)(?:第二天|次日|隔天|翌日)(?:的)?\s*(?=早|上午|凌晨|清晨|中午|天亮|\d|[一二两三四五六七八九十]{1,3}[点时])|(?<=\d\s*(?:[ap]\.?m\.?)?|noon)\s+(?:on\s+)?(?:the\s+)?(?:next|following)\s+(?:day|morning)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>"I study every night at 9pm", "we go to the gym every Monday at 6pm": who does it is no part of the name.</summary>
    private static readonly System.Text.RegularExpressions.Regex MeInFront = new(@"^(?:[Ii]|[Ww]e)(?:['’](?:ll|m|re|d|ve))?\s+(?:(?:am|are|will|shall|must|should|be|going\s+to|gonna|usually|always|also|normally)\s+)*(?=[a-z]{2})", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    // 「那周三下午两点安排复习」 is 复习; 「安排座位」 is a thing to do
    private static readonly System.Text.RegularExpressions.Regex ArrangeInFront = new(@"^(?:我)?(?:想要?|打算|准备|计划)(?=(?:跟|和|去|约|找|请|陪|睡|吃|喝|看|玩|打|练|学|复习|休息|锻炼|跑|游|洗|剪|买)\S)|^我(?:也|还)?(?:有|要|得)(?:一?[个场节次])?(?=[^点空事课会了的]\S)|^安排(?:一?下|个|一个|一次|一场)?(?=(?:复习|学习|预习|自习|看书|健身|运动|锻炼|跑步|游泳|打球|打羽毛球|打篮球|开会|小组会|组会|讨论|见面|练|写|做|准备|面试|聚餐|吃饭|休息))", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex AddInFront = new(@"^(?:再)?(?:添加|新增|加上?)(?:[一个条项场次]+)?(?=\S{2})(?!班|油|入|载|强|快|急|热|倍|到|进|起|错|完|好|了|得|住|冰|餐|湿|固|装|速|减|法|权|税|盖|工|薪|分|水|深|大|盟|拿|州|勒|沙)", System.Text.RegularExpressions.RegexOptions.CultureInvariant),
        AddBehindWhen = new(@"(?:[点半刻分号日天午晚]|[周期拜][一二三四五六日天])\s*(?:再)?(?:添加|新增|加上?)", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex HalfInFront = new(@"^(?:早上|上午|中午|下午|傍晚|晚上|夜里)(?![的茶好班场课]|自习|活动)(?=\S{2})", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>「提醒我周日晚上给妈妈打电话」 with no hour yet was called 「晚上给妈妈打电话」 (12-25): the half of the day behind a day is no part of the name.</summary>
    private static string WithoutItsHalf(string title, string? message) =>
        // 「明天下午五点加理发」: the word of the order stands behind the hour, and is no part of the name
        AddBehindWhen.IsMatch(message ?? string.Empty) && AddInFront.Match(title) is { Success: true } adds ? title[adds.Length..] : HalfInFront.Match(title) is { Success: true } half
        && System.Text.RegularExpressions.Regex.IsMatch(message ?? string.Empty, @"(?:(?:周|星期|礼拜)[一二三四五六日天]|今天|明天|后天|昨天|\d\s*[日号])\s*" + half.Value, System.Text.RegularExpressions.RegexOptions.CultureInvariant)
            ? System.Text.RegularExpressions.Regex.Replace(title[half.Length..], @"^(?:再)?[加添]一?[个条项](?=\S{2})", string.Empty, System.Text.RegularExpressions.RegexOptions.CultureInvariant) : title;   // 「周六上午留三个小时写报告」

    private static string TitleOfSentence(string message, string? place) =>
        // 「我答应陪妈妈[周六上午十点]去医院」: where the day stood there is no gap in the name; a space the student typed stays
        BareName2.Replace(TypedGap.Replace(TitleWithGaps(message, place), m => (message ?? string.Empty).Contains(m.Value, StringComparison.Ordinal) ? m.Value : string.Concat(m.Value.Where(c => !char.IsWhiteSpace(c)))), string.Empty);

    // "lunch with max at 1" is lunch with max, "haircut for me" a haircut, "task: return the book" the book
    private static readonly System.Text.RegularExpressions.Regex BareName2 = new(@"(?<=[\u4e00-\u9fffA-Za-z\d]{2})(?:截止|到期)$|(?<=[A-Za-z]{2})\s+(?:at|from|around|about|by)\s+\d{1,2}(?:[:.]\d{2})?$|(?<=[A-Za-z]{3})\s+for\s+(?:me|myself)$|^(?:task|reminder|event|entry)\s*:\s*(?=\S{3})|^(?:任务|日程|事项)\s*[：:]\s*(?=\S{2})|\s*\.{1,3}$|^(?:再)?(?:添加|新增|加)(?=[\u4e00-\u9fff]{2})(?!班|油|入|载|强|快|急|热|倍|到|进|起(?!床)|错|完|好|了|得|住|冰|餐|湿|固|装|速|减|法|权|税|盖|工|薪|分|水|深|大|盟|拿|州|勒|沙)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex TypedGap = new(@"\p{IsCJKUnifiedIdeographs}\s+(?=\p{IsCJKUnifiedIdeographs})", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>"Join: https://…": neither the link nor the word in front of it is the name of anything (it became one of two things in the sentence once English names could be longer).</summary>
    private static readonly System.Text.RegularExpressions.Regex LinkSaid = new(@"(?:\b(?:join(?:\s+(?:here|at|via|us|the\s+meeting))?|link|url|zoom|webex|teams|google\s+meet|meeting\s+link)\b|(?:会议|上课|入会)?链接|加入)?\s*[:：]?\s*(?:https?://|www\.)\S+",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex Appointment = new(@"\b(?:meeting|class|lecture|talk|seminar|workshop|webinar|briefing|rehearsal|session|exam|test|quiz|presentation|conference|ceremony|interview|training|tutorial|festival|competition|symposium)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex
        ThenBehindWhen = new(@"(?<=\b(?:morning|afternoon|evening|night|noon|tomorrow|today|tonight|(?:mon|tues|wednes|thurs|fri|satur|sun)day|\d|\d\s?[ap]m))\s+then(?=\s*(?:[,.!;]|$))", Loose),
        IsBeforeWhen = new(@"(?<=[a-z]{3})\s+(?:is|are|will\s+be)\s+(?=(?:on\s+|at\s+|from\s+)?(?:\d|(?:mon|tues|wednes|thurs|fri|satur|sun)day\b|(?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)[a-z]*\s+\d|tomorrow\b|today\b|tonight\b|next\s+(?:week|month|mon|tues|wednes|thurs|fri|satur|sun)|this\s+(?:morning|afternoon|evening|week|mon|tues|wednes|thurs|fri|satur|sun)))", Loose);

    private static readonly System.Text.RegularExpressions.Regex OnlyHalfSaid = new(@"^\s*(?:在|是|就)?(?:大概|大约)?(?:早上|早晨|清晨|上午|中午|正午|下午|傍晚|晚上|夜里|凌晨|(?:in\s+the\s+|at\s+)?(?:morning|afternoon|evening|night|noon))(?:吧|的时候)?\s*[。.！!]*\s*$", Loose);

    private static string TitleWithGaps(string message, string? place)
    {
        message = Reported.Replace(LinkSaid.Replace(message ?? string.Empty, " "), string.Empty);
        message = NextDaySaid.Replace(message, string.Empty);   // 「夜班，晚上十一点到第二天早上七点」 was called 「到第二天」 (12-28)
        message = System.Text.RegularExpressions.Regex.Replace(message, @"在(?=(?:\d{1,2}月)?\d{1,2}[号日](?:之|以)?前|(?:下|这)?个?(?:周|星期|礼拜)[一二三四五六日天](?:之|以)?前|(?:今|明|后)天(?:之|以)?前|月底前)", string.Empty);
        message = System.Text.RegularExpressions.Regex.Replace(IsBeforeWhen.Replace(ThenBehindWhen.Replace(message, string.Empty), " "), @"^\s*(?:(?:so|and|also|oh|btw)[,\s]+)*got\s+(?:an?|my|the|some)\s+(?=[a-z]{3})|^\s*(?:(?:great|nice|cool|perfect|awesome|good|ok(?:ay)?|alright|sure|fine|so|then)[,\s]+)+(?:i['’]?ll|i\s+will|i['’]?m\s+(?:going\s+to|gonna)|let\s+me)\s+(?=[a-z]{2})", string.Empty, Loose);   // "ill do the report on sunday afternoon then", "my flight home is on 2 january at 11.40am from penang"
        var t = BareClock.Replace(IntentFrame.WithoutDatesAndTimes(NoWhen(LeadRequest.Replace(IntentFrame.WithoutDayOnly(IntentFrame.WithoutHoursBeside(message ?? string.Empty)), " "))), " ");
        // "ok just put train home 2 Jan 9am": the words of the order are no part of the name
        if (LeadOfOrder.Match(t) is { Success: true } order) t = (OrderVerb.IsMatch(order.Value) ? IcTail.Replace(t, " ", 1) : t)[order.Length..];   // "please put dinner with Aina in the calendar": where it goes went with the verb
        // "lunch on Sunday at 1 with Mia": the hour in the middle has its own field
        t = System.Text.RegularExpressions.Regex.Replace(t, @"\s+(?:at|around|about)\s+(?:1[0-2]|[1-9])(?=\s+(?:with|and|for)\s+[a-z])", " ", Loose);
        t = System.Text.RegularExpressions.Regex.Replace(t, @"\s+(?:until|till|til)\s+(?:1[0-2]|[1-9])\s*[.!]*\s*$", " ", Loose);   // "Meeting tomorrow until 5"
        var clauses = System.Text.RegularExpressions.Regex.Split(t, ClauseEnd).Select(c => HandedInLast.Replace(PutBeforeWhen.Replace(c, string.Empty), "交$1")).Select(c => OnlyHalfSaid.IsMatch(c) ? string.Empty : c).ToList();
        if (OneName(clauses, place, (message ?? string.Empty).Any(SearchTerms.IsCjk) ? 20 : Appointment.IsMatch(message ?? string.Empty) ? 110 : 60) is { Length: > 0 } one) return one;
        // "老妈周六到，我十点去机场接她", "mum lands on Saturday, picking her up from the airport at 10am": the clause with the hour says what is to be done
        var typed = System.Text.RegularExpressions.Regex.Split(message ?? string.Empty, ClauseEnd);
        if (clauses.Count is not (> 1 and < 5) || typed.Length != clauses.Count || Enumerable.Range(0, typed.Length).Where(i => HourSaid.IsMatch(CountsPoints.Replace(typed[i], " "))).ToList() is not [var at]) return string.Empty;
        var its = OneName([MeSaid.Replace(clauses[at], string.Empty)], place, typed[at].Any(SearchTerms.IsCjk) ? 20 : 40);
        // 「明天下午三点开会，主要讲三点」, "Quiz next Tue 2pm, room B302, covers weeks 1 to 5": the clause with the day and the hour is the thing, the others tell more of it
        return typed.Where((c, i) => i != at).Any(c => ImageEvents.DatesIn(c, TurnClock.Today).Count > 0) || ImageEvents.DatesIn(typed[at], TurnClock.Today).Count > 0 && !HourOfIt.IsMatch(its) ? its : string.Empty;
    }

    /// <summary>"the lecturer said the assignment is due on 12 March", 「老师说作业3月12号交」: who said it is no part of the name.</summary>
    private static readonly System.Text.RegularExpressions.Regex Reported = new(
        @"^\s*(?:医生|牙医|大夫|护士|诊所|医院|校医)(?:今天|昨天|刚刚?|刚才|又|也|都)*(?:说|讲|通知|让我?|叫我?|要我?|告诉我|提醒我)(?:了|过)?[，,：:\s]*(?=\S{2})|^\s*(?:(?:the|my|our)\s+)?(?:lecturers?|teachers?|tutors?|professors?|profs?|instructors?|supervisors?|ta|course\s+rep|class\s+rep|leader|office|school|faculty|doctors?|dentists?|nurse|clinic|hospital|(?:dr|prof|mr|mrs|ms|miss|madam|sir)\.?\s+[a-z]+(?:\s+[a-z]+)?|he|she|they)\s+(?:(?:has|have|just|also)\s+)*(?:said|says|say|told|tells|mentioned|announced|reminded|confirmed|wrote|emailed|posted)\s+(?:(?:us|me|everyone|the\s+class|the\s+group|everybody)\s+)?(?:that\s+)?(?:(?:the|our|my|a|an)\s+)?(?=\S{3})"
        // 12-26: anybody else as well ("mum told me we have dinner at grandma's", 「妈妈说明天晚上七点吃饭」 became a card 「妈妈说吃饭」)
        + @"|^\s*(?:我)?听(?:说|讲)(?:了)?[，,\s]*(?=\S{2})|^\s*i\s+(?:just\s+)?heard\s+(?:that\s+)?(?:there\s*['’]?s\s+|there\s+is\s+)?(?:(?:the|our|a|an)\s+)?(?=\S{3})"
        + @"|^\s*(?:(?:the|my|our|a)\s+)?(?!what\b|when\b|who\b|which\b|how\b|if\b|as\b|like\b|i\s+never\b)[a-z]{2,12}(?:\s+[a-z]{2,12})?\s+(?:(?:has|have|just|also)\s+)*(?:said|says|told\s+(?:me|us)|texted(?:\s+(?:me|us))?|messaged(?:\s+(?:me|us))?)\s+(?:that\s+)?(?:(?:we|i|you)(?:['’]?ve|\s+have)?\s+(?:got\s+)?|there\s*['’]?s\s+|there\s+is\s+)?(?:(?:the|our|my|a|an)\s+)?(?=\S{3})"
        + @"|^\s*(?:我)?(?:妈妈?|爸爸?|爸妈|老妈|老爸|哥哥?|姐姐?|弟弟|妹妹|奶奶|爷爷|外婆|外公|阿姨|叔叔|家里|同学|朋友|室友|舍友|组员|队友|老板|经理|教练|房东|有人|他们?|她们?|小[\u4e00-\u9fff]|[A-Za-z]{2,12}\s?)(?:今天|昨天|刚刚?|刚才|又|也|都|在群里)*(?:说|讲|通知|(?:告诉|提醒)(?:我们?|大家)?)(?:了|过)?[，,：:\s]*(?=\S{2})"
        + @"|^\s*(?:[\u4e00-\u9fffA-Za-z.]{0,6}\s?(?:老师|教授|导师|助教|班长|组长|辅导员)|学校|学院|系里|办公室)(?:今天|昨天|刚刚?|刚才|又|也|都|在群里)*(?:说|讲|通知|宣布|(?:告诉|提醒|要求|让|叫)(?:我们?|大家)?)(?:了|过)?[，,：:\s]*(?=\S{2})",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    // 「和小陈、小林吃饭」: the 、 between two people ends nothing (12-25)
    private const string ClauseEnd = @"[，,。;；！!？?\n]+|(?<!(?:和|跟|与|约|同)(?:[^，,。、的\s]{1,3}、)*[^，,。、的\s]{1,3})、+";

    private static readonly System.Text.RegularExpressions.Regex MeSaid = new(@"^\s*(?:我们?|咱们?)(?=\S{2})", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>"作业 周五交".</summary>
    private static readonly System.Text.RegularExpressions.Regex HandedInLast = new(@"^\s*(\S{2,12})\s+(?:要|得)?交\s*$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>What is left in front of a name once the day behind it is out: 「帮我加[明天下午三点]开会」 was called 「加 开会」; 「然后」, "- " and "(" in front of it are no part of it either.</summary>
    private static readonly System.Text.RegularExpressions.Regex PutBeforeWhen = new(@"^\s*(?:(?:[-–—•·*(（)）:：]|从(?=\s)|然后|另外|(?:和\s+)?都\s*(?=还?有|要|得)|(?:还有|有(?![机氧趣效限声色丝]|关(?!于)|线(?![代性上下])))(?:一?[个场节次件](?=\S{2})|(?!一?[个场节次件]\S?\s*$)(?=\S{2}))|对了|顺便|(?:and|then|also)\s)\s*)*(?:(?:帮我|请|给我)?\s*(?:加|记|添|排|安排|放|写)(?:一下|上|个|一?条)?\s+(?=\S{2})|(?=\S))",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static string NoWhen(string text) => LeadsToWhen.Replace(WithoutWhen(text, TurnClock.Today), " ").Replace('\u0001', ' ');

    /// <summary>"Put Test 2 to Monday 9am in LT1" left "Test 2 to in LT1" (12-24), "dinner with the team on 28 December in the evening at 8" left "dinner with the team in" (12-25): the word that leads to the day or the hour goes with it.</summary>
    private static readonly System.Text.RegularExpressions.Regex LeadsToWhen = new(@"(?<=^|[\s\u0001])(?:(?:in|during)\s+the\s+(?:early\s+|late\s+)?(?:morning|afternoon|evening)\s+of|to|at|from|until|till|on|for|in(?:\s+the)?)\s*(?=\u0001)|从\s*(?=\u0001)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// The one name the clauses hold. Real window, 12-24 (W1): "周五下午四点半要跟组员碰个头，在三楼休息区，帮我记一下" and "每周四晚上七点上瑜伽课，帮我排上" were asked what they
    /// are called: beside the name there stood where it is, or a word that asks for the entry. Those are left out when more than one clause is left.
    /// </summary>
    private static string OneName(IEnumerable<string> clauses, string? place, int most)
    {
        var named = clauses.Select(c => (Said: c.Trim(), Name: TitleCore(EachWeek.Replace(c, " ")))).Where(c => c.Name.Length > 0).DistinctBy(c => c.Name).ToList();
        named = named.Where(c => !OnlyDue.IsMatch(c.Name)).ToList();   // 「作业一，1月8号晚上11点截止」 was called 截止
        if (named.Count > 1) named = named.Where(c => !OnlyAsksForEntry(c.Said) && !OnlyAPlace(c.Said, place) && !AsksForAll(c.Said)).ToList();
        if (named.Count != 1 || named[0].Name.Length > most) return string.Empty;
        var (said, name) = named[0];
        name = WillBeHeld.Replace(IWant.Replace(ThereIs.Replace(LetUs.Replace(name, string.Empty), string.Empty), string.Empty), string.Empty);   // 「我想去剪头发」 is 去剪头发, "Week 12 class will be conducted online via Webex" is "Week 12 class"
        name = ApartFromCalendar(name, said);
        return name[0] is '把' or '将' && said.Contains(name + "了", StringComparison.Ordinal) ? name + "了" : name;   // "把图书馆的书还" is no name
    }

    private static readonly System.Text.RegularExpressions.Regex OnlyDue = new(@"^(?:截止|到期|要?交|提交|要?截止|截止(?:日期|时间)|(?:the\s+)?(?:deadline|due(?:\s+date)?)|is\s+due)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>"there's badminton with Sam", 「有羽毛球」; not 「有机化学」.</summary>
    private static readonly System.Text.RegularExpressions.Regex ThereIs = new(@"^(?:there(?:['’]?s|\s+is|\s+are|\s+will\s+be|['’]?ll\s+be)|i(?:['’]ve\s+got|\s+have(?:\s+got)?|\s+got))\s+(?:a\s+|an\s+|the\s+|my\s+|some\s+)?(?=\S{2})|^(?:还|又)?有(?![机氧趣效限声色空没时些点]|关(?!于)|线(?![代性上下]))(?:个|一[个场节次])?(?=[\u4e00-\u9fff]{2})",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>"lets meet for the database project" is "meet for the database project", "let's have lunch with Mia" is "lunch with Mia".</summary>
    private static readonly System.Text.RegularExpressions.Regex LetUs = new(@"^let(?:['’]?s|\s+us)\s+(?:(?:all|just|also)\s+)?(?:have\s+(?:a\s+|an\s+|our\s+|some\s+)?|do\s+(?:a\s+|an\s+|our\s+|some\s+))?(?=\S{3})",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex WillBeHeld = new(@"(?<=\S{3})\s+(?:(?:will|shall)\s+(?:now\s+)?(?:be\s+)?|(?:is|are)\s+(?:now\s+|going\s+)?(?:to\s+be\s+)?|to\s+be\s+)(?:conducted|held|delivered|carried\s+out|run|taking\s+place|take\s+place)\b.*$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex IWant = new(@"^(?:我们?|咱们?)(?:想要?|打算|准备|计划|决定)\s*(?=[\u4e00-\u9fff]{2})", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>"每周四", "every Thursday": how often it is, no part of its name (its day and hour have been taken out already).</summary>
    private static readonly System.Text.RegularExpressions.Regex EachWeek = new(
        @"^\s*(?:每个?\s*(?:周|星期|礼拜)(?:\s*[一二三四五六日天末](?:\s*[到至、和]\s*(?:周|星期)?[一二三四五六日天])?)?|每[天日晚早])\s*(?:的\s*)?|\bevery\s+(?:other\s+)?(?:week|day|morning|afternoon|evening|night|(?:mon|tues|wednes|thurs|fri|satur|sun)day)s?(?=$|\s)|^\s*every(?=\s)|\bevery(?=\s*$|\s+(?:at|from|in|on|for|with|to|until|till|by|starting|beginning|and)\b)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>A clause that only says where: "在三楼休息区", "地点是图书馆二楼", "在老地方见", "at the sports centre", or the place the frame has already read.</summary>
    internal static bool OnlyAPlace(string clause, string? place = null)
    {
        var c = AtPlace.Replace(clause.Trim(), string.Empty);
        var led = c.Length < clause.Trim().Length || MeetAt.IsMatch(c);   // "学校门口集合" needs no 在
        c = MeetThere.Replace(c, string.Empty).Trim();
        if (c.Length == 0) return false;
        return ImageEvents.OnlySaysWhere(clause) || BareRoom.IsMatch(c) || PlaceInName.IsPlace(c) || place is { Length: > 1 } && c.Length > 1 && (place.Contains(c, StringComparison.OrdinalIgnoreCase) || c.Contains(place, StringComparison.OrdinalIgnoreCase) && c.Length <= place.Length + 3)
               || (led ? PlaceEnd : FloorOnly).IsMatch(c);
    }

    /// <summary>The clause that is a room and nothing else, by its form ("DK1", 「在图书馆三楼」); null when there is none, or more than one.</summary>
    private string? RoomClause(string message, string? title = null) =>
        // 「图书馆，周五下午三点，小组会」: in front it is where only beside another name
        message.Contains('\n') ? null : Clause.Split(message).Where((c, i) => c.Trim().Length > 0 && !SaysWhen(c) && (i > 0 || title is { Length: > 1 } && PlaceInName.IsPlace(c) && !c.Contains(title, StringComparison.OrdinalIgnoreCase))).Select(c => AtPlace.Replace(c.Trim(), string.Empty).Trim())
            .Where(c => !c.Contains(':') && !c.Contains('：') && (ImageEvents.OnlySaysWhere(c) || BareRoom.IsMatch(c) || PlaceInName.IsPlace(c))).ToList() is [var room] ? room : null;

    /// <summary>"dinner with Miro tomorrow at 7pm in the cafeteria" (3B, 12-25): the model left out where it is. In a sentence of one clause the words behind the name tell it.</summary>
    private static string? PlaceInWords(string message, string title)
    {
        if (message.Contains('\n') || Clause.Split(message).Count(c => c.Trim().Length > 0) != 1) return null;
        var rest = System.Text.RegularExpressions.Regex.Replace(BareClock.Replace(IntentFrame.WithoutDatesAndTimes(NoWhen(message)), " "), @"\s+", " ").Trim(' ', '.', '。', '!', '！');
        return PlaceInName.Split(rest).Place is { Length: > 1 } place && !title.Contains(place, StringComparison.OrdinalIgnoreCase) ? place : null;
    }

    private static readonly System.Text.RegularExpressions.Regex AtPlace = new(
        @"^(?:(?:集合|上课|开会|见面|碰面)?(?:地点|地方|位置|教室)\s*(?:还是|就?在|是|定在|改在|[:：])?|(?:还是|就|都|约|定|是)?在|@)\s*"
        + @"|^(?:(?:it['’]?s|it\s+is|it\s+will\s+be|we(?:['’]re|\s+are)?\s+meet(?:ing)?|meet(?:ing)?(?:\s+up)?|location\s*:?|venue\s*:?|place\s*:?)\s+)?(?:at|in|@)\s+",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex MeetAt = new(@"^(?![^，,。]*[去到和跟与])[^\s，,。]{2,12}(?:见面?|集合|碰面|汇合|会合)$");

    private static readonly System.Text.RegularExpressions.Regex MeetThere = new(@"\s*(?:那边|那里|那儿)?\s*(?:见面?|集合|碰面|碰头|汇合|会合|等|举行|进行|上课?|开会?)$");

    /// <summary>How a place ends, behind 在 or "at": no verb after it ("在家复习" is something to do, "在家" is where).</summary>
    private static readonly System.Text.RegularExpressions.Regex PlaceEnd = new(
        @"^[^\s，,。]{0,14}(?:[楼层室厅馆堂院园场店吧区校站路街处边里角亭房屋寓舍城港岛]|门口?|中心|教室|家|公司|宿舍|咖啡店?|餐厅|地方|位置|线上|网上|外面|附近|对面|[A-Za-z]{0,4}\s?\d{1,4}[A-Za-z]?\s*[号室]?|zoom|teams|腾讯会议|会议|(?:讲堂|教室|课室|会议室|实验室|报告厅|礼堂|机房|自习室|活动室)\s?[A-Za-z0-9一二三四五六七八九十]{1,4})$"
        + @"|^(?:(?:the|my|our|a|an|level|floor|room|block|lab|hall)\s+)?(?!.*\b(?:to|for|with|and)\b)(?:[A-Za-z0-9'’.-]+\s*){1,5}$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>The same without 在: a floor, with or without the building before it and the room behind it ("图书馆三楼讨论室"). "去三楼打印" is something to do.</summary>
    private static readonly System.Text.RegularExpressions.Regex FloorOnly = new(
        @"^(?![^，,。]*[去到搬扫爬修找拿取交领还借])[\u4e00-\u9fffA-Za-z]{0,8}\s*[一二三四五六七八九十\d]{1,3}\s*[楼层](?:[\u4e00-\u9fff]{0,5}[区室厅角房口])?$|^老(?:地方|位置)$",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>A clause that only asks to have it put down: "帮我排上", "记得提醒我", "别让我忘了", "put it in for me", "don't let me forget".</summary>
    internal static bool OnlyAsksForEntry(string clause) =>
        System.Text.RegularExpressions.Regex.Replace(AddWords.Replace(EntryWords.Replace(clause, " "), " "), @"[\s\p{P}\p{S}]", string.Empty).Length == 0;

    private static readonly System.Text.RegularExpressions.Regex EntryWords = new(
        @"[帮替](?:我们?|忙)?|麻烦你?|到时候?|记得|提醒(?:一下|下)?|叫我|别(?:让我)?忘(?:了|记)?|不要忘(?:了|记)?|怕忘(?:了|记)?|排(?:上去|上|好|一下)?|记(?:上|着|住|一笔|个|一?下)?|写(?:上|下来?)|标(?:上|一下)|登记|存档|占个?位|先|给|我|就行|就好|好了?|了"
        + @"|\b(?:remind(?:er)?|note|jot|down|pencil|write|log|record|keep|track|let|forget|don['’]?t|do|not|so|i|we|and|set|up|there|just|also|would|will|make|sure|an?|get|stick|pop|enter|block|of|want|to|be|reminded|about|have|need|as|well|too|help|me|or|maybe|perhaps|either|possibly|probably)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    public static string TitleFromSentenceForTests(string message) => TitleFromSentence(message);

    public static string NameFromSentenceForTests(string message) => NameFromSentence(message);

    /// <summary>
    /// 22a L2 (12-17): the one clause of a sentence as a name. English needs more letters for the same thing ("return the library book", "collect my
    /// new matric card"), so there 40 of them are no sentence yet; which clauses are things of their own (N2) is still told by 20.
    /// </summary>
    internal static string NameFromSentence(string message, string? place = null)
    {
        if (TitleFromSentence(message, place) is { Length: > 0 } name || WorkNow.InChinese(message)) return TitleFromSentence(message, place);
        var t = BareClock.Replace(IntentFrame.WithoutDatesAndTimes(NoWhen(LeadRequest.Replace(message ?? string.Empty, " "))), " ");
        return OneName(System.Text.RegularExpressions.Regex.Split(t, @"[,.;:!?\n]+"), place, 40);
    }

    /// <summary>
    /// 22a L2 (3B, 12-17): the name the model copied, without the word for a note, the day it stands behind and the words that only ask to be
    /// reminded: "备忘：明天带电脑" is 带电脑, "明天要买打印纸" is 买打印纸, "提醒我" is no name. A name that has none of these stays as it was copied.
    /// </summary>
    internal static string NameIn(string title)
    {
        if (title.Length == 0 || ContentOf(title).Length == 0) return string.Empty;
        title = ImageEvents.WithoutPlanLead(LetUs.Replace(AddLead.Replace(title, string.Empty), string.Empty));
        var name = MemoLead.Replace(title, string.Empty);
        foreach (var day in ImageEvents.DatesIn(name, TurnClock.Today).Select(d => d.Text))
            if (name.StartsWith(day, StringComparison.Ordinal) && HaveTo.Match(name[day.Length..]) is { Success: true } must) name = name[(day.Length + must.Length)..];
        if (name.Length == title.Length) return title;
        // what is left opens with the day ("备忘：明天带电脑"): it has its own field
        foreach (var day in ImageEvents.DatesIn(name, TurnClock.Today).Select(d => d.Text))
            if (name.StartsWith(day, StringComparison.Ordinal)) name = name[day.Length..];
        name = name.Trim(' ', '，', ',', '。', '：', ':');
        return ContentOf(name).Length < 2 ? string.Empty : name;
    }

    public static string NameInForTests(string title) => NameIn(title);

    /// <summary>
    /// 12-26, 3B: "put gym", "book study group", 「安排复习」, 「我收拾行李」, 「大礼堂有个讲座」: the model took the words of the order into the name. When what stands behind them is the name the program reads itself,
    /// that one it is. "remember the group meeting" was cut to "group meeting", which stands in the calendar already: the whole of it is what is to be done.
    /// </summary>
    private static string WithoutOrder(string named, string message, string? place)
    {
        if (System.Text.RegularExpressions.Regex.Match(message, @"\bremember\s+(?:the|my|our)\s+" + System.Text.RegularExpressions.Regex.Escape(System.Text.RegularExpressions.Regex.Replace(named, @"^(?:the|my|our)\s+", string.Empty, Loose)) + @"\b", Loose) is { Success: true } whole) return whole.Value;
        // "remind me until Friday": the words of the request are no name, and it is asked for
        if (OnlyRemindWords.IsMatch(named) || named.Trim() is "个会" or "节课" || named.Trim() is "会" or "课" or "事" && message.Contains("的" + named.Trim(), StringComparison.Ordinal)) return string.Empty;   // 「你能帮我把明天的会记下来吗」: which one is asked
        // "lunch saturday from 12 to 1 with sam": the day and the hours have their own fields
        if (IntentFrame.WithoutDatesAndTimes(IntentFrame.WithoutDayOnly(named)) is { Length: > 1 } plain && plain.Length < named.Trim().Length - 1 && NameFromSentence(message, place) is { Length: > 1 } its && Bare(its) == Bare(plain)) return its;
        if (OrderInName.Match(named) is not { Success: true } order || named[order.Length..].Trim() is not { Length: > 1 } rest || ContentOf(rest).Length < 2) return named;
        return NameFromSentence(message, place) is { Length: > 1 } own && own.Trim().Equals(rest, StringComparison.OrdinalIgnoreCase) ? rest : named;

        static string Bare(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"\b(?:on|at|from|in|the|a|an)\b|[\s\p{P}]+", string.Empty, Loose).ToLowerInvariant();
    }

    private static readonly System.Text.RegularExpressions.Regex OrderVerb = new(@"\b(?:put|add|schedule|note)\b", Loose);

    private static readonly System.Text.RegularExpressions.Regex LeadOfOrder = new(@"^\s*(?:(?:ok(?:ay)?|alright|actually|then|so|and|also|now|please|pls)[,\s]+)+(?:just\s+)?(?:(?:put(?:\s+(?:in|down))?|add|schedule|note(?:\s+down)?)\s+)?(?=[a-z])|^\s*just\s+(?:put(?:\s+(?:in|down))?|add|schedule|note(?:\s+down)?)\s+(?=[a-z])",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex OnlyRemindWords = new(@"^\s*(?:please\s+)?remind(?:er)?(?:\s+me)?(?:\s+(?:to|about|of|again))?\s*$|^(?:再|请|帮我)?提醒(?:一下)?我?(?:一下)?$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex OrderInName = new(@"^\s*(?:(?:actually|ok(?:ay)?|then|so|and|also|now|please|pls|just|maybe|can\s+you|could\s+you)\s+)*(?:(?:book|put(?:\s+in)?|schedule|add|set(?:\s+up)?|arrange|plan|pencil\s+in|remind\s+me\s+to|reminder\s+to)\s+)?(?:(?:an?|the|my|our)\s+)?"
        + @"|^(?:帮我|请|再)?(?:安排|加|放|排|记)(?:一?[下个场次节])?(?=\S{2})|^我(?:要|想|得|需要|会|打算)*(?=\S{2})|^[^，,。]{1,8}有(?:一?[个场次节])(?=\S{2})",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// 12-23: the model copied the day, and the hour behind it, into the name ("29号下午三点约了室友打球", "明天线上开会"): the day has its own field. Only the word
    /// the day was read from, where the name begins with that very word of the sentence; 「明天会更好」 sung tomorrow keeps its name.
    /// </summary>
    internal static string TitleApartFromDay(string title, string message, string? day)
    {
        if (string.IsNullOrEmpty(day) || !title.StartsWith(day, StringComparison.Ordinal) || message.IndexOf(title, StringComparison.Ordinal) != message.IndexOf(day, StringComparison.Ordinal)) return title;
        var rest = title[day.Length..];
        while (ImageEvents.TimeOf(rest) is { Text.Length: > 0 } t && rest.TrimStart().StartsWith(t.Text, StringComparison.Ordinal)) rest = rest.TrimStart()[t.Text.Length..];
        rest = rest.Trim(' ', '，', ',', '的', '：', ':');
        return ContentOf(rest).Length < 2 ? title : rest;
    }

    /// <summary>"Add a seminar", "加一个讲座": the words that ask for the entry. "Book a room", "make a poster" are what is to be done.</summary>
    private static readonly System.Text.RegularExpressions.Regex AddLead = new(
        @"^\s*(?:please\s+)?(?:add|schedule)\s+(?:an?|the|another|my)\s+(?=\S{3})|^\s*(?:请|帮我)?(?:添加|新增|加)\s*一?(?:个|场|节|次|门)\s*(?=\S{2})",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>The word for a note at the head of a sentence, with the mark or the space behind it ("备忘：", "备忘 ", "memo:", "note to self,").</summary>
    private static readonly System.Text.RegularExpressions.Regex MemoLead = new(
        @"^\s*(?:(?:备忘录?|备注|记事|待办|提醒)\s*[：:，,]\s*|(?:备忘录?|待办)\s+|(?:memo|note(?:\s+to\s+self)?|reminder|to-?do)(?:\s*[:：,，]\s*|\s+-\s+))",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>"要", "得", "需要" between the day and what is to be done on it; "要点", "得奖" are words of a name.</summary>
    private static readonly System.Text.RegularExpressions.Regex HaveTo = new(
        @"^\s*(?:我)?\s*(?:要(?![点素闻求害])|得(?![到分奖主])|需要|必须|应该|打算)\s*(?=\S{2})", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>C04: how many days (or else times) T11 offers with 都加（N）; 0 when it offers none.</summary>
    private static int OfferedCount(OpenFrame f) =>
        f.DateOptions.Count > 1 && f.Date is null ? f.DateOptions.Count : f.TimeOptions.Count > 1 && f.Start is null ? f.TimeOptions.Count : 0;

    /// <summary>22a N3 (C04): 都加（N） on a typed thing: every day (or time) offered, one card each. False when none is offered.</summary>
    private static bool TakeAllOffered(OpenFrame f)
    {
        if (f.DateOptions.Count > 1 && f.Date is null)
        {
            (f.ManyDates, f.Date, f.DateWords) = (f.DateOptions.ToList(), f.DateOptions[0].Date, f.DateOptions[0].Text);
            if (f is { InARow: true, Start: null, TimeWords: null }) f.AllDay = true;   // a stay of three days has no hour
        }
        else if (f.TimeOptions.Count > 1 && f.Start is null)
            (f.ManyTimes, f.Start, f.End, f.EndAssumed, f.TimeWords) = (f.TimeOptions.ToList(), f.TimeOptions[0].Start, f.TimeOptions[0].End, f.TimeOptions[0].EndAssumed, f.TimeOptions[0].Text);
        else return false;
        f.Waiting = "none";
        return true;
    }

    /// <summary>C04 item 2: a clause of the sentence is nothing but "all" ("都加", "两个都要", "add both").</summary>
    private static bool SaysAllInAClause(string message, int offered) =>
        System.Text.RegularExpressions.Regex.Split(message, @"[，,；;。!！?？\n]+").Any(c => c.Trim().Length > 0 && AsksForAll(c.Trim(), offered));

    private static readonly System.Text.RegularExpressions.Regex BoxedLabel = new(@"^\s*[【\[（(]\s*(?:[^】\])）]{0,8}(?:通知|公告|预告|提醒)|(?:\w+\s+){0,2}(?:notice|reminder|announcement))\s*[】\]）)]\s*",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);   // "【通知】12月25日放假一天"

    /// <summary>「[12月30日]中午约了学姐吃饭，十二点」, 「[周六和周日]都要去实习」: the half of the day and the word for both days are no part of the name.</summary>
    private static readonly System.Text.RegularExpressions.Regex HalfOrBothLead = new(@"^(?:(?:上午|下午|早上|晚上|中午|傍晚|凌晨)\s*(?=(?:约|和|跟|与|去|要|有|在|到|回|开|上|做|看|吃|打|见|交|考)\S)|(?:这?两天\s*)?都(?:要|得)?\s*(?=[去和跟在到回来上做打看]\S))+",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static string TitleCore(string clause)
    {
        var c = AsksFirst.Replace(BoxedLabel.Replace(System.Text.RegularExpressions.Regex.Replace(clause, @"\s+", " ").Trim(), string.Empty), string.Empty);
        c = System.Text.RegularExpressions.Regex.Replace(PromisedTo.Replace(c, "和$1"), @"^(?:我们?|咱们?)?\s*(?:已经|都)?(?:答应|说好|约好)(?:了|过)?\s*(?=[帮替给陪教带送]\S)", string.Empty);
        c = System.Text.RegularExpressions.Regex.Replace(c, @"^(?:我们?|咱们?) (?=\S{2})", string.Empty);   // "我周五下午两点开会"
        c = System.Text.RegularExpressions.Regex.Replace(ImageEvents.WithoutPlanLead(c), @"^want(?:ed)?\s+to\s+(?=[a-z])", string.Empty, System.Text.RegularExpressions.RegexOptions.IgnoreCase);   // "wanna go for lunch with Ben"
        c = System.Text.RegularExpressions.Regex.Replace(c, @"^(?:另外|此外|对了)?\s*(?:还有|还要|再有)\s*(?:一?[个场节次门条])?\s*的?\s*(?=\S{2})", string.Empty);   // "还有[周三下午三点]的小组会也加上" was called "有 的小组会"
        c = System.Text.RegularExpressions.Regex.Replace(c, @"(?<=^(?:坐|乘|搭|赶))\s*的\s*(?=\S)", string.Empty);   // "坐早上七点四十的火车回家"
        if (AsksBehind.Match(c) is { Success: true, Index: > 0 } behind) c = c[..behind.Index];
        c = System.Text.RegularExpressions.Regex.Replace(c, @"^[到至]\s+", string.Empty);   // "晚上10点到2点复习" with its hours taken out
        if (PutInto.Match(c) is { Success: true } put) c = put.Groups[1].Value;
        if (HasOne.Match(c) is { Success: true } one) c = one.Groups[1].Value;
        else if (RemindTo.Match(c) is { Success: true } to) c = to.Groups[1].Value;
        for (var i = 0; i < 3; i++)
        {
            var before = c;
            c = TitleTail.Replace(TitleLeadEn.Replace(TitleLeadZh.Replace(HalfOrBothLead.Replace(c, string.Empty), string.Empty), string.Empty), string.Empty).Trim();
            c = PromisedTo.Replace(EdgeJoin.Replace(c, string.Empty).Trim(), "和$1");   // 「中午约了学姐吃饭」, with its half of the day gone
            if (c == before) break;
        }

        // "add 30 minutes on Monday for revision": what the time is for is the name
        c = System.Text.RegularExpressions.Regex.Replace(c, @"^for\s+(?:the\s+|my\s+)?(?=[a-z]{3})", string.Empty, System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        // 22a L2 (12-17): words of the request still in it, so it is not a name ("把 的实验课"); the frame asks T3
        return ContentOf(c).Length < 2 || StillAsks.IsMatch(c) ? string.Empty : c;
    }

    /// <summary>
    /// 12-17 line B (C04 on the built-in 1.5B): a joining word left alone at an edge once the dates and times are taken out is no
    /// part of a name: "周一和周三下午两点开会" leaves "和 开会", "meeting Monday and Wednesday at 2 pm" leaves "meeting and",
    /// and its clause "Wednesday at 2 pm" leaves "at" (so it is no thing of its own, 22a N2). One standing inside a name stays
    /// ("和导师见面", "Q and A session").
    /// </summary>
    private static readonly System.Text.RegularExpressions.Regex EdgeJoin = new(
        @"^(?:和|与|跟|及|以及|或者|或|还是)\s+|\s+(?:和|与|跟|及|以及|或者|或|还是|and|or|&|to|at|from|until|till)$|^(?:和|与|跟|及|以及|或者|或|还是|and|or|&|at|on|in|from|to|by)$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>"明天的航班帮我记一下": the request stands behind the name (calendar case M01 on the 1.5B, 12-24).</summary>
    private static readonly System.Text.RegularExpressions.Regex AsksBehind = new(
        @"\s*(?:[，,]\s*)?(?:请|麻烦)?你?(?:帮(?:我|忙)|给我|替我)\s*(?:都|也|先)?\s*(?:记录?|添加|加|排|安排|放|写|标|登记|存)(?:一?下来?|一笔|一条|上去?|好|进去|[进到]日[历程](?:里面?|上)?)?\s*(?:吧|好吗|可以吗|行吗|谢谢)?$");

    /// <summary>"你能", "可以", "能不能" before a request; the same characters that start a name ("会议") stay.</summary>
    private static readonly System.Text.RegularExpressions.Regex AsksFirst = new(
        @"^[你您]?\s*(?:能不能|可不可以|能否|可否|可以|能)\s*(?=帮|给我|替我|请|麻烦|把|将|记|加|存|添|放|排|安排)");

    /// <summary>"把 的牙医预约存一下", "把小组会加进日历好吗": what stands between 把 and the verb.</summary>
    private static readonly System.Text.RegularExpressions.Regex PutInto = new(
        @"(?:把|将)\s*(?:(?:上午|下午|早上|晚上|中午|傍晚)\s*(?=的))?(?:的\s*)?(.+?)\s*(?:也|都|给我)?\s*(?:添加|安排|加|放|写|记|存|排|添)"
        + @"(?:一下|下来|下|进去|进来|上去|进|到|入|在|上|去)*\s*(?:我的)?\s*(?:日历|日程表?|课表|待办|任务)?(?:里面|里|中|上|去)?\s*(?:好吗|好不好|可以吗|行吗|吗|吧|呀|啊|哦)?$");

    private static readonly System.Text.RegularExpressions.Regex StillAsks = new(@"^(?:把|将)\s|帮我|能不能|可不可以|记下来|[加放写]进日历");

    /// <summary>"还有个小组会", "明天有一节实验课": what follows 有 and a measure word.</summary>
    private static readonly System.Text.RegularExpressions.Regex HasOne = new(@"有\s*(?:一\s*)?(?:个|场|节|次|门|项|堂)\s*(.+)$");

    private static readonly System.Text.RegularExpressions.Regex RemindsToDo = new(@"^\s*(?:(?:please|pls|plz|can\s+you|could\s+you|also|and|hey)[,\s]+)*remind\s+me\s+(?:to|about|of|that)\b|^\s*(?:请|麻烦你?|帮我|到时候?|记得|顺便|另外|那|[，,\s])*提醒我(?!提前|早)|\bingatkan\s+saya\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex RemindLead = new(@"^\s*(?:到时候?|记得)?(?:提醒|叫|喊|通知)我(?:一下|一声)?(?:要|该|得|记得|别忘了)?\s*(?=\S{2})", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex RemindTo = new(@"(?:提醒我|提醒一下|叫我|\bremind me(?: to)?\b)\s*(.+)$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>「我答应小陈明天中午十二点一起吃火锅」 was called 「我答应小陈 一起吃火锅」; "I promised Ali I'd help with his poster" kept the promise in the name.</summary>
    private static readonly System.Text.RegularExpressions.Regex PromisedTo = new(
        @"^(?:我们?|咱们?)?\s*(?:(?:已经|刚刚?|都|早就?)\s*)?(?:答应|约|约好|说好|讲好)(?:了|好了?|过)?\s*(?:和|跟|与)?\s*(?![的好了过个在帮替给陪教请带送把让])([^\s，,。的要会去和跟与]{1,5}?)\s*(?=一起|一块儿?|去|来|吃|喝|看|打|逛|聊|见面|碰面|开会|写|复习|自习|练|唱|玩|爬|跑|讨论|拍|排练|对)",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    // 「明天下午四点还书」 (12-25) was asked for its name: 还 is "also" only in front of 有, 要, 得 …; the same with 再 and 再生能源
    // 「给我妈打电话」, 「帮我爸买药」: the one it is done for belongs to the name (12-27)
    private const string TitleKin = "(?!(?:[妈爸哥姐弟妹爷奶舅姑姨叔伯嫂]|家[里人]|老[师板婆公]|导师|室友|同[学事]|朋友|[男女]朋?友|女儿|儿子|[表堂][哥姐弟妹]|外[公婆]|领导|房东|组[长员]|班长|队友|学[长姐弟妹]))";

    private static readonly System.Text.RegularExpressions.Regex TitleLeadZh = new(
        @"^(?:也帮我|再帮我|帮我" + TitleKin + "|帮忙|麻烦你?|请你?(?!假|客)|给我" + TitleKin + @"|也|再(?![生见版造保])|还(?=\s*(?:[有要得需应该想会能可在没加记定订安设也]|是要)))?\s*(?:(?:设置?|安排|添加|加|记|定|订)\s*(?:一\s*)?(?:个|场|节|次|门|项|堂|下)\s*)?(?:(?:上午|下午|早上|晚上|中午|傍晚)\s*(?=的))?(?:(?:大约|大概|差不多)\s+)?(?:约\s*(?=的)|约\s+(?=[和跟与]))?(?:的\s*)?(?:(?:得|要|需要|必须|应该|该)\s*(?=[把将])|(?:得|需要|必须|应该|该)\s*(?=[去交做写买还给跟和找见参复准取拿送接看上开]\S))?");

    private static readonly System.Text.RegularExpressions.Regex TitleLeadEn = new(
        @"^(?:(?:also|and|please)\s+)*(?:(?:I|we)(?:['’]ve|\s+have)?\s+(?:already\s+)?(?:promised|told)\s+(?:my\s+)?\w+\s+(?:that\s+)?(?:(?:I|we)(?:['’](?:d|ll)|\s+(?:would|will|can|could))|to)\s+(?=[a-z]))?(?:(?:I|we)(?:'ve|\s+have|'m|\s+am)?\s+(?:also\s+|still\s+|really\s+)?(?:(?:need|have|got|going|want)\s+to|must|should)\s+)?"
        + @"(?:(?:I|we)(?:['’]ve|\s+(?:also\s+|still\s+)?have)(?:\s+(?:also\s+)?got)?\s+(?=(?:an?|the|my|our|another)\s|(?!to\b|no\b|not\b|never\b|been\b|done\b|just\b|already\b|\w+ed\b)[a-z][\w-]+(?:\s|$))|(?:I['’]m|I\s+am|we['’]re|we\s+are)\s+(?:also\s+)?(?=[a-z]{3,}ing\b)|(?:there['’]s|there\s+is)\s+(?=(?:an?|another)\s)|(?:(?:I|we)\s+)?(?:might|may(?!\s+day\b)|could)\s+(?:also\s+)?(?=[a-z]{2}))?"
        + @"(?:(?:memo|note(?:\s+to\s+self)?|reminder|to-?do)(?:\s*[:,]\s*|\s+-\s+))?(?:(?:add|put|set up|schedule|book(?!\s+(?:club|fair|review|sale|launch|talk|report|signing|swap|exchange|store|shop|festival)\b)|(?:note|jot|write)\s+down)\s+)?(?:['’]s\s+)?(?:(?:an?|the|my|another|one more)\s+)?",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex TitleTail = new(
        @"(?:\s*(?:也加上|也加进去|加上|加进去|加进日历|放进去|放进日历|记下来|记下|一下|好吗|可以吗|行吗|吗|吧|呀|啊|哦|呢|嘛|啦|了|的))+$|(?:\s+(?:at|on|in|from|to|by|too|both|as well|please|for me))+$|\s+(?:(?:has|have|needs?|got)\s+to|must|should)\s+be\s+(?:all\s+)?(?:done|finished|ready|written|complete(?:d)?|printed|sent(?:\s+off)?|uploaded|handed\s+in|submitted|in)(?:\s+(?:by|before))?$|(?<=^(?!when\b|what\b|where\b|who\b|how\b)[^,.;:?!]{3,40})\s+(?:starts?|begins?|is|are|runs|lasts|goes|will\s+be)$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static bool SharesWord(string a, string b)
    {
        var wa = SearchTerms.ForQuery(a).ToHashSet(StringComparer.Ordinal);
        return SearchTerms.ForQuery(b).Any(wa.Contains);
    }

    /// <summary>R10, R15: what is still missing, asked in this order; when nothing is, the item is staged.</summary>
    /// <summary>The frame's next step; once its thing is on a card, the next thing of the sentence (22a N2, C04).</summary>
    private static readonly System.Text.RegularExpressions.Regex OnlyLastDay = new(@"最晚|最迟|之前|以前|截止|到期|\b(?:by|latest|due|deadline|no\s+later)\b|(?<!\b(?:day|night|evening|morning|week|weekend)\s)\bbefore\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private async Task<ChatReply> NextStepAsync(OpenFrame f, string message, CancellationToken ct)
    {
        var before = f.StagedIds.Count;
        var reply = await StepAsync(f, message, ct).ConfigureAwait(false);
        if (f.Waiting != "none" || f.Queue.Count == 0) return reply;
        return await QueueAsync(f, [reply.Answer], f.StagedIds.Count - before, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// 22a N2 (C04): the things of the sentence one after another. Each one with all it needs goes under To confirm; the first one
    /// that lacks something is asked about, and the rest wait for it (I2). T5 when two or more went under To confirm.
    /// </summary>
    private async Task<ChatReply> QueueAsync(OpenFrame f, List<string> said, int added, CancellationToken ct)
    {
        while (f.Waiting == "none" && f.Queue.Count > 0)
        {
            var clause = f.Queue[0];
            f.Queue.RemoveAt(0);
            BeginThing(f, clause);
            var before = f.StagedIds.Count;
            var step = await StepAsync(f, clause, ct).ConfigureAwait(false);
            said.Add(step.Answer);
            added += f.StagedIds.Count - before;
            if (f.Waiting == "none") continue;
            if (added > 1) said.Insert(said.Count - 1, FrameMessages.T5(added));
            return FrameReply(string.Join("\n", said), step.Actions);
        }

        if (added > 1) said.Add(FrameMessages.T5(added));
        var pending = f.StagedIds.Count(id => Gate.Get(id)?.Status == ProposalStatus.Pending);
        return FrameReply(string.Join("\n", said), pending > 0 ? ConfirmActions(f, pending) : null);
    }

    // 12-16 Fable on C04: a word for the rest (都, 全, 剩下, 后面, all, rest, everything) and a word for not adding in one clause;
    // "这个不加，后面的都加" keeps the later ones
    private static readonly System.Text.RegularExpressions.Regex RestWord = new(
        @"都|全(?!天)|剩下|后面|(?<![A-Za-z])(?:all(?!\s*day)|rest|everything)(?![A-Za-z])",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex NotAdding = new(
        @"不要|不加|别加|不用|算了|取消|去掉|删|(?<![A-Za-z])(?:skip|drop|forget|cancel|remove|ignore|none|no|not|don'?t|never\s*mind)(?![A-Za-z])",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>The whole of what was said is that nothing is wanted ("都不要", "先不加了", "no thanks"); "第二个不要" names one.</summary>
    internal static bool Declines(string words) => NotAdding.IsMatch(words)
        && System.Text.RegularExpressions.Regex.Replace(NotAdding.Replace(RestWord.Replace(words, " "), " "),
            @"谢谢|多谢|[\s\p{P}了吧啦呢的也先就这那些几一两个条项哪现在]|\b(?:of|the|them|these|those|thanks|thank|you|any|either|add|it|please|now|for|i|want|do)\b", string.Empty,
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant).Length == 0;

    internal static bool DropsTheRest(string? message) =>
        System.Text.RegularExpressions.Regex.Split(message ?? string.Empty, @"[，,；;。.!！?？\n]+")
            .Any(c => RestWord.IsMatch(c) && NotAdding.IsMatch(c));

    /// <summary>
    /// 12-16 Fable on C04 (FB-01 ②): 「不加」 pressed, or a cancel said, while one thing of the sentence is asked about. Only that thing
    /// is dropped and the next is taken up (T55); with <paramref name="rest"/> all that was still to come goes too (T56, with the
    /// 「忽略」 buttons of what is waiting). T16 when nothing of the sentence is under To confirm and nothing is left to ask.
    /// </summary>
    private async Task<ChatReply> DropQueuedAsync(OpenFrame f, bool rest, CancellationToken ct)
    {
        var title = f.Title;
        (f.Waiting, f.Queued, f.Item) = ("none", false, null);
        if (rest) f.Queue.Clear();
        var waiting = PendingStaged(f).Count;
        if (f.Queue.Count == 0 && waiting == 0)
        {
            _frame = null;
            return FrameReply(FrameMessages.T16());
        }

        if (rest) return FrameReply(FrameMessages.T56(waiting), waiting == 1 ? [ConfirmActions(f, 1)[^1]] : DropActions(f, waiting));
        return await QueueAsync(f, [FrameMessages.T55(title)], 0, ct).ConfigureAwait(false);
    }

    private static readonly System.Text.RegularExpressions.Regex WithSomebody = new("(?:和|跟|与|同|约)[^，,。、的]{1,4}$");

    // 22a N2: the clause breaks (comma, semicolon, full stop, 、, a new line, 还有, 然后, 另外, and, then, also)
    private static readonly System.Text.RegularExpressions.Regex ThingBreak = new(
        @"[，,；;。、\n]+|还有|然后|另外|(?<![A-Za-z])(?:and|then|also|plus(?=\s+(?:an?|my|the|another|one)\b))(?![A-Za-z])",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>「四点结束」, "ends at 4", 「四点前到」: about the thing of the clause before it.</summary>
    private static readonly System.Text.RegularExpressions.Regex WhenItEnds = new(@"结束|散场|下课|完事|之?前到|(?:叫|提醒)我|\b(?:ends?|ending|finish(?:es)?|over|until|till|remind)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>22a N2 (C04): the clauses of the sentence that each name a thing and say a date or a time of it.</summary>
    internal List<string> Things(string message)
    {
        var today = FrameClock().Date;
        // "帮我加进日历：12月23日下午两点导师见面；12月24日上午十点小组会": the request in front is no part of the first thing
        if (LabelColon(message ?? string.Empty) is > 0 and var colon && OnlyAsksToAdd(message![..colon])) message = message[(colon + 1)..];
        var (clauses, whole, from, between) = (new List<string>(), ImageEvents.Unfold(message ?? string.Empty, today), 0, string.Empty);
        foreach (System.Text.RegularExpressions.Match cut in ThingBreak.Matches(whole))
        {
            Take(whole[from..cut.Index]);
            (from, between) = (cut.Index + cut.Length, cut.Value.Trim().ToLowerInvariant());
        }

        Take(whole[from..]);
        // "yoga next Monday and Thursday from 7pm to 8pm, plus …" (12-25): the two days stay together, and T11 asks about them with 都加; the second one had been left out
        void Take(string part)
        {
            if (part.Trim() is not { Length: > 0 } c) return;
            if (c.StartsWith("plus ", StringComparison.OrdinalIgnoreCase) && clauses.Count > 0) c = c[5..].TrimStart();
            if (clauses.Count > 0 && between is "and" or "、" && ImageEvents.DatesIn(c, today).Count > 0 && ImageEvents.DatesIn(clauses[^1], today).Count > 0 && OmNameless(c) && !OmNameless(clauses[^1])
                && !(IntentFrame.AllTimes(c).Count > 0 && IntentFrame.AllTimes(clauses[^1]).Count > 0)) clauses[^1] += (between == "、" ? "和" : " and ") + c;
            // "dinner with Sam and Lin on Monday at 7pm, yoga …" was a dinner without a day, left out, and "Lin" on Monday
            else if (clauses.Count > 0 && between is "and" or "、" && !SaysWhen(clauses[^1]) && !OmDayFirst.IsMatch(c) && HourSaid.Match(c) is not { Success: true, Index: 0 } && !OmAdds.IsMatch(c) && SaysWhen(c)) clauses[^1] += (between == "、" ? "、" : " and ") + c;
            // 「明天下午一点和小陈、小林吃饭」
            else if (clauses.Count > 0 && between == "、" && WithSomebody.IsMatch(clauses[^1]) && !SaysWhen(c)) clauses[^1] += "、" + c;
            else clauses.Add(c);
        }

        // 「早上九点有课，八点看电影」: an hour with no half of the day, beside one that has it, is of a thing of its own; it is asked about
        bool Bare(string c) => BareHourIn(c) is not null && !HourOfIt.IsMatch(TitleFromSentence(c)) && !WhenItEnds.IsMatch(c) && clauses.Any(o => o != c && IntentFrame.AllTimes(o).Count > 0 && TitleFromSentence(o).Length > 0);
        return clauses
            .Where(c => TitleFromSentence(c).Length > 0 && !OnlyAsksToAdd(TitleFromSentence(c))
                && (ImageEvents.DatesIn(c, today).Count > 0 || IntentFrame.DayOnly(c, today) is not null || IntentFrame.AllTimes(c).Count > 0 || Bare(c)))
            .ToList();
    }

    /// <summary>22a N2 (C04): the frame takes up the next thing of the sentence; a thing with no date has the date of the one before.</summary>
    private void BeginThing(OpenFrame f, string clause)
    {
        var (earlier, earlierWords) = (f.Date, f.DateWords);
        (f.Date, f.DateWords, f.Start, f.End, f.EndAssumed, f.TimeWords, f.Place, f.AllDay) = (null, null, null, null, false, null, null, false);
        (f.PastAccepted, f.YearAsked, f.Clash, f.EndWords, f.Backwards, f.Overnight, f.Waiting) = (false, false, null, null, false, null, "none");
        (f.DateOptions, f.TimeOptions, f.ManyDates, f.ManyTimes, f.Said, f.Queued, f.Item) = ([], [], [], [], clause, true, null);
        f.IsTask = DueOnDay(clause) || DueAtHour(clause);
        f.Title = f.IsTask ? TaskTitle(TitleFromSentence(clause), FrameClock().Date) : TitleFromSentence(clause);
        var read = IntentFrame.Read(new IntentFrameValue("add", f.IsTask ? "task" : "event", [], false, string.Empty, string.Empty, string.Empty, string.Empty),
            clause, FrameClock().Date, fresh: true);
        f.Either = IntentFrame.Either(clause) || read.Choice;
        f.Half = IntentFrame.HalfAlone(clause, read.DateWords);
        if (read.SeveralDates) (f.DateOptions, f.InARow) = (read.Dates.Take(read.InARow ? MostDaysInARow : 3).ToList(), read.InARow);
        if (read.SeveralTimes) f.TimeOptions = read.Times.Take(3).ToList();
        f.Clash = read.Clash;
        // "essay due monday, slides due wednesday, survey due friday", said on a Friday: the list runs on, so the last one is not today (12-26)
        if (read.Date is { } d) (f.Date, f.DateWords) = (d.Date == FrameClock().Date && earlier > d && OnlyWeekday.IsMatch(read.DateWords ?? string.Empty) ? d.AddDays(7) : d, read.DateWords);
        else if (!read.SeveralDates && read.Clash is null && earlier is { } day) (f.Date, f.DateWords) = (day, earlierWords);
        if (read.Start is not null && !read.AmPmUnclear)
            (f.Start, f.End, f.EndAssumed, f.TimeWords, f.Backwards, f.Overnight) = (read.Start, read.End, read.EndAssumed, read.TimeWords, read.Backwards, read.Overnight);
        else if (read.EndOnly is { } endOnly) f.EndWords = endOnly;
        else if (read.TimeUnread || read.AmPmUnclear) (f.TimeWords, f.Waiting) = (read.TimeWords, "ampm");
        else f.AllDay = !f.IsTask && IntentFrame.SaysWholeDay(clause);
        if (!f.IsTask && _whereOf.TryGetValue(clause, out var there)) f.Place = there;
    }

    private static readonly System.Text.RegularExpressions.Regex OnlyWeekday = new(@"^\s*(?:on\s+|by\s+)?(?:mon|tues?|wed(?:nes)?|thu(?:rs?)?|fri|sat(?:ur)?|sun)(?:day)?\s*$|^\s*(?:周|星期|礼拜)[一二三四五六日天]\s*$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>「周六一整天都在图书馆」, "hackathon the whole day on Sunday": a day to come taken up by one thing. Not 「我今天一整天都没精神」.</summary>
    private bool PlainWholeDay(string message) =>
        !message.Contains('\n') && IntentFrame.SaysWholeDay(message) && ImageEvents.DatesIn(message, FrameClock().Date) is { Count: > 0 } days && days.All(d => d.Date > FrameClock().Date)
        && !AsksByForm(message) && !ChangesSomething(message) && !Clause.Split(message).Any(Feels.IsMatch) && !WorkNow.WantsText(message) && !WorkNow.BringsText(message) && TellsOfPlan(message);

    /// <summary>T11's buttons: one per option, and 都加（N） when the options are not a choice (22a N3; N1 has none).</summary>
    private List<ChatAction> OptionActions(OpenFrame f, IReadOnlyList<string> labels, string kind)
    {
        // days in a row (T108): all of them first; of many only the two ends stand beside it
        var actions = labels.Select((t, i) => new ChatAction(t, Act(f, kind + i))).Where((_, i) => labels.Count <= 4 || i == 0 || i == labels.Count - 1).ToList();
        if (f.InARow && !f.IsTask)
            return [new ChatAction(FrameMessages.AddAll(labels.Count), Act(f, "all")), .. actions];
        if (f.Source == "typed" && !f.Either && !f.IsTask && labels.Count > 1) actions.Add(new ChatAction(FrameMessages.AddAll(labels.Count), Act(f, "all")));   // C17: one task, one due date
        return actions;
    }

    /// <summary>The card whose half of the day was the program's guess, so that 「上午」, "no, in the morning" right behind it puts that right.</summary>
    private (string Id, string Start, string? End, int Turn)? _halfGuess;

    private static string HalfTakenSaid(string half, string at, string? words) => FrameMessages.T408(PromptLanguage.A(half + (words is { Length: > 0 } && words.Any(SearchTerms.IsCjk) ? words.Trim() : at), Plainly(TimeOnly.ParseExact(at, "HH:mm", CultureInfo.InvariantCulture), true)), half == "上午");

    /// <summary>The hour with the half of the day it has when nobody said it: the only one still to come today, else the usual one (<see cref="HalfByThing.Usual"/>; Taken says that it is a guess).</summary>
    private (string Start, string End, bool EndAssumed, string? Taken)? UsualHalf(OpenFrame f, string hourOnly)
    {
        if (HalfByThing.Hour(hourOnly) is not (>= 1 and <= 11 and var h)) return null;
        var english = InEnglish(f, hourOnly);
        if (f.Date is { } day && day.Date == FrameClock().Date && IntentFrame.WithHalf(hourOnly, "上午", english, true) is { } early && IntentFrame.WithHalf(hourOnly, h <= 5 ? "下午" : "晚上", english, true) is { } late
            && FrameClock().ToString("HH:mm", CultureInfo.InvariantCulture) is var now && string.CompareOrdinal(early.Start, now) <= 0 && string.CompareOrdinal(late.Start, now) > 0) return (late.Start, late.End, late.EndAssumed, null);
        if (f.IsTask && h >= 10) return null;   // a deadline at ten can well be at night
        // 「周六上午看牙」, 「三点」: the two do not go together, so it is asked
        return HalfByThing.Usual($"{f.Title}\n{f.Said}", hourOnly, f.EndWords) is { } usual && !(f.Half is { } told && Early(told) != Early(usual)) && IntentFrame.WithHalf(hourOnly, usual, english, true) is { } likely ? (likely.Start, likely.End, likely.EndAssumed, usual) : null;
    }

    private static bool Early(string half) => half is "上午" or "早上" or "凌晨" or "早晨";

    /// <summary>When a thing of just that name begins, and how long it is: an entry or a card that is there already.</summary>
    private async Task<(TimeOnly Start, int Minutes)?> SameThingAsync(string title, CancellationToken ct)
    {
        if (_meant is null || title.Trim().Length < 2) return null;   // only for a sentence the model has understood: "one more of it" (12-27)
        var its = (await PaAllAsync(ct).ConfigureAwait(false)).Where(a => !a.Task && a.At.Start.Length > 0 && a.Name.Equals(title.Trim(), StringComparison.OrdinalIgnoreCase)).Select(a => (a.At.Start, a.At.End)).Distinct().ToList();
        return its is [var (from, to)] && TimeOnly.TryParse(from, CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) ? (start, TimeOnly.TryParse(to, CultureInfo.InvariantCulture, DateTimeStyles.None, out var end) && end > start ? (int)(end - start).TotalMinutes : 0) : null;
    }

    private async Task<ChatReply> StepAsync(OpenFrame f, string message, CancellationToken ct)
    {
        if (f.IsTask) return await TaskStepAsync(f, message, ct).ConfigureAwait(false);   // C17
        var today = FrameClock().Date;
        if (f.StagedIds.Count == 0) f.Title = WholeName(f.Title);   // 「周日读书会」 on a Tuesday
        if (f.Title.Length == 0)
        {
            f.HalfOpen |= f is { Waiting: "ampm", Start: null, TimeWords: not null };
            return Wait(f, "title", FrameMessages.T3());
        }

        if (f.HalfOpen)
        {
            f.HalfOpen = false;
            if (f is { Waiting: "title", Start: null, AllDay: false, TimeWords: not null }) f.Waiting = "ampm";
        }

        // 「体育馆，明天晚上八点，羽毛球」: the 3B took the place for the name and the name for the place (12-25)
        if (f.StagedIds.Count == 0 && f.Place is { Length: > 1 } swapped && PlaceInName.IsPlace(f.Title) && !PlaceInName.IsPlace(swapped) && !BareRoom.IsMatch(swapped)) (f.Title, f.Place) = (swapped, f.Title);
        if (!string.IsNullOrEmpty(f.Place) && (f.StagedIds.Count == 0 || f.Queued)) f.Title = PlaceInName.Trimmed(f.Title);
        // 「小组会在图书馆」, "dentist appointment at Block C" (12-25): where it is goes to its own field, and is found again when the student asks where
        if ((f.StagedIds.Count == 0 || f.Queued) && PlaceInName.Split(f.Title) is { Place: { } spot } cut && (string.IsNullOrEmpty(f.Place) || f.Place.Contains(spot, StringComparison.OrdinalIgnoreCase) || spot.Contains(f.Place, StringComparison.OrdinalIgnoreCase)))
            (f.Title, f.Place) = (cut.Title, f.Place is { Length: > 0 } already && already.Length >= spot.Length ? already : spot);
        else if ((f.StagedIds.Count == 0 || f.Queued) && ImageEvents.SplitRoom(f.Title) is { Place: { } hall } split && (string.IsNullOrEmpty(f.Place) || f.Place.Equals(hall, StringComparison.OrdinalIgnoreCase)))
            (f.Title, f.Place) = (split.Title, hall);
        if (f.DateOptions.Count > 1 && f.Date is null)
            return Wait(f, "conflict", f.InARow ? FrameMessages.T108(f.Title, f.DateOptions[0].Text, f.DateOptions[^1].Text, f.DateOptions.Count) : DaysAsked(f), OptionActions(f, f.DateOptions.Select(o => o.Text).ToList(), "date:"));
        if (f.TimeOptions.Count > 1 && f.Start is null && !f.AllDay)
            return Wait(f, "conflict", FrameMessages.T11(), OptionActions(f, f.TimeOptions.Select(o => o.Text).ToList(), "time:"));
        if (f.Date is null && (f.Clash ?? (RelativeDates.WeekdayMismatch(f.Said) ? MismatchOf(f.Said, today) : null)) is { } mm)
        {
            // 22a D4 (C02): 「按 12月18日 周五」「按 12月17日 周四」, the second the day nearest the written one with the weekday said
            f.Clash = mm;
            return Wait(f, "mismatch", FrameMessages.T10(mm.Written, FrameMessages.WeekdayOf(mm.Date), mm.SaidDay, f.Item is null ? "typed" : f.Source == "text" ? "text" : "image"),
                [new ChatAction(FrameMessages.UseDay(mm.Date), Act(f, "mm:date")), new ChatAction(FrameMessages.UseDay(mm.ByWeekday), Act(f, "mm:weekday"))]);
        }

        // "提醒我每天十点吃药": morning or evening first, then the next one
        if (f.Date is null && f.Item is null && f is { Waiting: "ampm", Start: null, TimeWords: { } hourSaid } && IntentFrame.RepeatsDaily(f.Said))
            return Wait(f, "ampm", FrameMessages.T20(hourSaid), [new ChatAction(FrameMessages.Morning(), Act(f, "ampm:am")), new ChatAction(FrameMessages.Afternoon(), Act(f, "ampm:pm"))]);
        NextOfDaily(f);
        if (f.Date is null) return Wait(f, "date", (IntentFrame.RepeatsDaily(f.Said) ? FrameMessages.T87Daily() + PromptLanguage.A("", " ") : string.Empty) + FrameMessages.T1(f.Title));
        // 「退货」是哪一天？, and then 「最晚30号，不然退不了」, "by the 30th at the latest": a last day and no hour is a task (12-28)
        if (f is { IsTask: false, Source: "typed", Item: null, Start: null, Waiting: "date" } && f.ManyDates.Count < 2 && f.Queue.Count == 0 && (_meant?.Typed ?? _rawSaid ?? message) is { Length: > 0 } inWords && OnlyLastDay.IsMatch(inWords) && f.Said != inWords && IntentFrame.AllTimes(message).Count == 0 && !HourSaid.IsMatch(message))
        {
            f.IsTask = true;
            f.Waiting = "none";
            return await TaskStepAsync(f, message, ct).ConfigureAwait(false);
        }

        // 12-16 Fable on C04 item 2: after 都加, the days that have passed are asked about once, all of them listed, never one by one
        // and never skipped without a word. With later days among them, those fix the month and year, so T30 is not asked, and
        // the buttons are 过去的也加 / 只加后面的: no press drops the later days
        var mixed = f.ManyDates.Count > 1 && f.ManyDates.Any(d => d.Date < today) && f.ManyDates.Any(d => d.Date >= today);
        var gone = f.ManyDates.Count > 1 && !f.PastAccepted ? f.ManyDates.Where(d => d.Date < today).Select(d => d.Date).ToList() : [];
        if (mixed && gone.Count > 0)
            return Wait(f, "past", FrameMessages.T9(gone),
                [new ChatAction(FrameMessages.AddPastToo(gone.Count), Act(f, "past:yes")), new ChatAction(FrameMessages.OnlyLater(), Act(f, "past:later"))]);
        // 22a D3 (C02): a written date without a year that has passed this year: asked, never moved to next year without a word
        if (!mixed && !f.YearAsked && IntentFrame.PassedNext(f.DateWords, f.Date.Value, today) is { } next)
            return Wait(f, "passed", FrameMessages.T30(f.DateWords!, next),
                [new ChatAction(FrameMessages.Yes(), Act(f, "py:yes")), new ChatAction(FrameMessages.DontAdd(), Act(f, "no"))]);
        // C04 item 2: every day has passed (and T30 did not ask): the old buttons, the days listed
        if (gone.Count > 1)
            return Wait(f, "past", FrameMessages.T9(gone),
                [new ChatAction(FrameMessages.AddAnyway(gone), Act(f, "past:yes")), new ChatAction(FrameMessages.DontAdd(), Act(f, "no"))]);
        if (f.Date < today && !f.PastAccepted)
            return Wait(f, "past", FrameMessages.T9(f.Date.Value),
                [new ChatAction(FrameMessages.AddAnyway(f.Date.Value), Act(f, "past:yes")), new ChatAction(FrameMessages.DontAdd(), Act(f, "no"))]);
        // 40 R12 (C03): after T25, a start with no half of the day follows the end said before it ("到下午五点", then "三点" is 15:00);
        // when neither says it, T20 asks once about both and its button settles both
        if (f.Waiting == "ampm" && f.Start is null && !f.AllDay && f.TimeWords is { } bare && f.EndWords is { } endSaid
            && IntentFrame.StartBefore(bare, endSaid, InEnglish(f, bare)) is { } follows)
            (f.Start, f.End, f.EndAssumed, f.Waiting) = (follows, IntentFrame.HourOn(follows), true, "none");
        // "dinner with Miro tomorrow at 7" (12-25): the thing itself tells the half of the day
        if (f.Waiting == "ampm" && f.Start is null && !f.AllDay && f.EndWords is null && f.TimeWords is { } hourBare && HalfByThing.Of($"{f.Title}\n{f.Said}", hourBare) is { } told
            && IntentFrame.WithHalf(hourBare, told, InEnglish(f, hourBare), true) is { } tells)
            (f.Start, f.End, f.EndAssumed, f.Waiting) = (tells.Start, tells.End, tells.EndAssumed, "none");
        // one more of a thing that is always at seven in the evening (12-27)
        if (f is { Waiting: "ampm", Start: null, AllDay: false, Item: null } && f.ManyTimes.Count < 2 && f.TimeWords is { } hourAgain && await SameThingAsync(f.Title, ct).ConfigureAwait(false) is { } same && HalfByThing.Hour(hourAgain) is { } hourOf && same.Start.Hour % 12 == hourOf % 12
            && IntentFrame.WithHalf(hourAgain, same.Start.Hour < 12 ? "上午" : same.Start.Hour < 18 ? "下午" : "晚上", InEnglish(f, hourAgain), true) is { } again)
            (f.Start, f.End, f.EndAssumed, f.Waiting) = (again.Start, again.End, again.EndAssumed, "none");
        // 12-27: 「四点，图书馆讲座」 is in the afternoon. The card waits for 「确认」 anyway, and the answer says how the hour was taken
        if (f is { Waiting: "ampm", Start: null, AllDay: false, Item: null } && f.ManyTimes.Count < 2 && f.TimeWords is { } hourOnly && UsualHalf(f, hourOnly) is { } likely)
            (f.Start, f.End, f.EndAssumed, f.Waiting, f.HalfTaken) = (likely.Start, likely.End, likely.EndAssumed, "none", likely.Taken);
        if (f.Waiting == "ampm" && f.Start is null && f.TimeWords is { } words)
        {
            var unclear = f.EndWords is { } endBare && !IntentFrame.SaysHalfOfDay(endBare) ? FrameMessages.Span(words, endBare) : words;
            return Wait(f, "ampm", _namedWhileAsked == _turnNo && f.Title is { Length: > 1 } renamed ? FrameMessages.T20(renamed, unclear) : FrameMessages.T20(unclear),
                [new ChatAction(FrameMessages.Morning(), Act(f, "ampm:am")), new ChatAction(FrameMessages.Afternoon(), Act(f, "ampm:pm"))]);
        }
        // 22a K4 (C03): only the end was said: ask for the start, never work it back
        if (f.Start is null && !f.AllDay && f.EndWords is not null)
            return Wait(f, "time", FrameMessages.T25(f.Title));
        if (f.Start is null && !f.AllDay && (_hourUnknown || f is { InARow: true, TimeWords: null, Half: null })) f.AllDay = true;   // "几点还不知道，先记一下"; one day of a stay has no hour
        // a birthday has no hour: 「记一下我妈生日，3月3号」 (12-26); a party for one has
        if (f is { Start: null, AllDay: false, IsTask: false, TimeWords: null, Half: null, Title: { } dayOf } && BirthdayName.IsMatch(dayOf) && !BirthdayParty.IsMatch(dayOf + " " + f.Said)) f.AllDay = true;
        if (f.Start is null && !f.AllDay)
            return Wait(f, "time", FrameMessages.T2(f.Title, f.Date.Value), [new ChatAction(FrameMessages.AllDay(), Act(f, "allday"))]);
        if (!f.AllDay && f.EndWords is { } endWords)
        {
            if (IntentFrame.EndAfter(endWords, f.Start!, InEnglish(f, endWords)) is { } said) (f.End, f.EndAssumed) = (said, false);
            // 「周六夜班，晚上十一点到七点」: from late in the evening to a bare hour of the morning is a night (12-28)
            else if (NwReader && MinutesOf(f.Start!) >= 20 * 60 && !IntentFrame.SaysHalfOfDay(endWords) && ArBareMorning(endWords) is { } morning && MinutesOf(morning) + 24 * 60 - MinutesOf(f.Start!) <= 12 * 60)
                (f.End, f.EndAssumed, f.Overnight) = ("23:59", false, endWords);
            else
            {
                // 40 R12, R13 (C03): the end said before is not after the start: T26; 只记开始 keeps the start and an hour, a guess
                (f.End, f.EndAssumed, f.Backwards, f.Overnight) = (IntentFrame.HourOn(f.Start!), true, true, null);
                f.TimeWords = FrameMessages.Span(f.TimeWords ?? f.Start!, endWords);
            }

            f.EndWords = null;
        }

        if (f is { Takes: { } takes, AllDay: false, EndAssumed: true, Start.Length: 5, Backwards: false } && f.ManyTimes.Count < 2 && MinutesOf(f.Start) + takes is < 24 * 60 and var ends)
            (f.End, f.EndAssumed) = ($"{ends / 60:00}:{ends % 60:00}", false);
        else if (f is { AllDay: false, EndAssumed: true, Start.Length: 5, Backwards: false, Takes: null, StagedIds.Count: 0 } && f.ManyTimes.Count < 2 && await SameThingAsync(f.Title, ct).ConfigureAwait(false) is { Minutes: > 0 and var asLong } && asLong != 60 && MinutesOf(f.Start) + asLong is < 24 * 60 and var until1)
            f.End = $"{until1 / 60:00}:{until1 % 60:00}";
        // 22a K5 (C03): an end before the start with no word for the next day
        if (!f.AllDay && f.Backwards && NwReader && f.Start is { Length: 5 } late9 && MinutesOf(late9) >= 20 * 60 && f.TimeWords is { } span9 && ArUntil.Match(span9) is { Success: true } until9 && !IntentFrame.SaysHalfOfDay(until9.Groups["e"].Value)
            && ArBareMorning(until9.Groups["e"].Value) is { } dawn && MinutesOf(dawn) + 24 * 60 - MinutesOf(late9) <= 12 * 60)
            (f.End, f.EndAssumed, f.Backwards, f.Overnight) = ("23:59", false, false, until9.Groups["e"].Value.Trim());
        if (!f.AllDay && f.Backwards)
            return Wait(f, "backwards", FrameMessages.T26(f.TimeWords ?? f.Start!),
                [new ChatAction(FrameMessages.KeepStart(), Act(f, "k5:start")), new ChatAction(FrameMessages.DontAdd(), Act(f, "no"))]);
        // 12-24 ruling: "今晚12点" is 00:00 of the next day; the day said stays in the table until the card is made
        var night = !f.AllDay && f.ManyTimes.Count < 2 && f.Item is null && SpokenTimes.NightTwelve(f.TimeWords) is { Before: false } said12 && said12.Time == f.Start ? said12 : null;
        // 22a K6 (C03): today, and the start has passed: X2's question
        if (night is null && !f.AllDay && f.Date == today && !f.PastAccepted && f.Start is { } begins
            && string.CompareOrdinal(begins, FrameClock().ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)) < 0)
        {
            // "a quiz on friday at 10am", said on a Friday afternoon: the next one (12-26)
            if (f.Item is null && OnlyWeekday.IsMatch(f.DateWords ?? string.Empty)) f.Date = f.Date.Value.AddDays(7);
            else
                return Wait(f, "past", FrameMessages.T9At(f.Date.Value, begins),
                    [new ChatAction(FrameMessages.AddAnyway(f.Date.Value), Act(f, "past:yes")), new ChatAction(FrameMessages.DontAdd(), Act(f, "no"))]);
        }

        f.Waiting = "none";
        f.Queued = false;
        // 22a N3 (C04): after 都加（N）, one card for each day (or each clock time) the sentence said
        List<(string Text, DateTime Date)> days = f.ManyDates.Count > 1 ? f.ManyDates : [(f.DateWords ?? string.Empty, f.Date.Value)];
        List<(string Text, string Start, string End, bool EndAssumed)> clocks = f.ManyTimes.Count > 1 && !f.AllDay ? f.ManyTimes
            : [(f.TimeWords ?? string.Empty, f.AllDay ? string.Empty : f.Start!, f.AllDay ? string.Empty : f.End!, f.EndAssumed)];
        (f.ManyDates, f.ManyTimes) = ([], []);
        var lines = new List<string>();
        var added = 0;
        foreach (var day in days)
        foreach (var clock in clocks)
        {
            // 22a P5, P6, K2 (C06): a picture's item keeps all it had (place, link, title); only the date and times answered change
            var moved = f.Item is { Basis: "row" or "told" or "pasted" } counted && counted.Date.Date != day.Date.Date && day.Text.Length > 0;
            var item = f.Item is { } held
                // design 48, 4-9: the day chosen by the weekday beside 「明天」 is no longer counted from the message's day
                ? held with { Date = day.Date, Basis = moved ? "said" : held.Basis, Words = moved ? day.Text : held.Words, Start = clock.Start, End = clock.End, EndAssumed = clock.EndAssumed, AmPmUnclear = false,
                    EndNextDay = clock.Start == held.Start && clock.End == held.End ? held.EndNextDay : null }   // a new hour said for it has its own end
                : PastedClass(new ImageEventCandidate(night is null ? day.Date : SpokenTimes.OnNight(night, day.Date).Day, clock.Start, clock.End, f.Title, f.Place,
                    string.Join(" ", new[] { SbAsTyped(day.Text, day.Date), clock.Text }.Where(w => !string.IsNullOrEmpty(w))), "said", today,
                    false, false, clock.EndAssumed, false, message), f.Said == message ? message : f.Said + "\n" + message);
            // 40 R11 (C03): the said end on the next day is kept in the payload (from.endNextDay). A typed card has no picture
            // origin and keeps the line in its summary; a picture's or a paste's card shows it among its caution lines
            var nextDay = clocks.Count == 1 && !f.AllDay ? f.Overnight : null;
            if (nextDay is not null) item = item with { EndNextDay = nextDay };
            var (sentence, id) = await StageItemAsync(item, f.Item is null ? "typed" : f.Source == "text" ? "text" : "image", ct,
                nextDay is not null && f.Item is null ? FrameMessages.Overnight(nextDay, true)
                : night is null ? null : FrameMessages.T101(night.Text, day.Date.AddDays(1), night.Time, true)).ConfigureAwait(false);
            // design 22a, S1: said only once the proposal reads back as waiting
            if (id is not null && Gate.Get(id)?.Status != ProposalStatus.Pending) sentence = FrameMessages.NotStaged(f.Title);
            else if (id is not null)
            {
                f.StagedIds.Add(id);
                added++;
                if (night is not null) sentence += "\n" + FrameMessages.T101(night.Text, day.Date.AddDays(1), night.Time);
            }
            else if (_twin is { } twin && !f.StagedIds.Contains(twin)) f.StagedIds.Add(twin);

            lines.Add(sentence);
        }

        f.Item = null;
        if (added > 0 && f.HalfTaken is { } taken && f.Start is { Length: 5 } takenAt && !(NwReader && _arHoursOf == _sentenceFrom && _arHours.Contains(takenAt)))
        {
            lines.Add(HalfTakenSaid(taken, takenAt, f.TimeWords));
            _halfGuess = (f.StagedIds[^1], takenAt, f.EndAssumed ? null : f.End, _turnNo);
        }


        f.HalfTaken = null;
        if (added == 1 && f.Weekly is { } weekday && f.Date is { } onlyDay && days[0].Text.Contains(weekday, StringComparison.OrdinalIgnoreCase)) lines.Add(FrameMessages.T87(onlyDay, f.AllDay ? null : f.Start));
        if (added == 1 && f is { Daily: true, Date: { } nextDay2, Start: { } at2, AllDay: false }) lines.Add(FrameMessages.T107(nextDay2, at2));
        if (added > 1) lines.Add(FrameMessages.T5(added));
        var waiting = f.StagedIds.Count(id => Gate.Get(id)?.Status == ProposalStatus.Pending);
        return FrameReply(string.Join("\n", lines), waiting > 0 ? ConfirmActions(f, waiting) : null);
    }

    /// <summary>
    /// 40 R28 and the 12-16 ruling on C05: the end of a card that gets a new start and no end. A length said in the sentence gives it;
    /// otherwise the card's own length is kept, and a card whose end was a guess keeps an hour, still a guess.
    /// </summary>
    /// <remarks>
    /// 待定 607 (C05): a card that runs to 23:59 for an end said on the next day (<paramref name="oldNextDay"/>, 40 R11) keeps its
    /// whole length ("晚上10点到2点" is four hours). A new end past midnight is 23:59 (22a K5) and <c>Over</c> says where it would end.
    /// </remarks>
    private static (string? End, bool Guess, string? Over) KeptEnd(string start, string? hourOn, string said, string? oldStart, string? oldEnd, bool oldGuess,
        string? oldNextDay = null)
    {
        if (SaidLength(said) is { } length) return Ending(start, length);
        if (oldStart is null || oldEnd is null || oldGuess) return (hourOn, true, null);
        var was = Clock(oldEnd) - Clock(oldStart);
        if (was < TimeSpan.Zero && Clock(oldEnd) <= TimeSpan.FromHours(6)) was += TimeSpan.FromHours(24);   // a shift from six in the evening to one
        if (oldEnd == "23:59" && oldNextDay is { Length: > 0 } nextDay) was = TimeSpan.FromHours(24) - Clock(oldStart) + Clock(nextDay);
        return was <= TimeSpan.Zero ? ("23:59", false, null) : Ending(start, was);
    }

    private static TimeSpan Clock(string time) => TimeOnly.ParseExact(time, "HH:mm", CultureInfo.InvariantCulture).ToTimeSpan();

    /// <summary>The start plus a length; past midnight the end is 23:59 (22a K5: the calendar keeps one day) and Over is the end on the next day.</summary>
    private static (string End, bool Guess, string? Over) Ending(string start, TimeSpan length)
    {
        var end = Clock(start) + length;
        if (end < TimeSpan.FromHours(24)) return (TimeOnly.FromTimeSpan(end).ToString("HH:mm", CultureInfo.InvariantCulture), false, null);
        var over = TimeOnly.FromTimeSpan(TimeSpan.FromTicks((end - TimeSpan.FromHours(24)).Ticks % TimeSpan.TicksPerDay));
        return ("23:59", false, over.ToString("HH:mm", CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// The 12-16 ruling on C05: a length said with the new start ("一个小时", "一个半小时", "半小时", "1.5小时", "90 分钟", "an hour",
    /// "2 hours", "an hour and a half"). A reminder lead ("提前一小时提醒我") is not a length.
    /// </summary>
    public static TimeSpan? SaidLengthForTests(string message) => SaidLength(message);

    private static TimeSpan? SaidLength(string message)
    {
        var m = LengthSaid.Match(LeadRequest.Replace(message ?? string.Empty, " "));
        if (!m.Success) return null;
        if (m.Groups["half"].Success && !m.Groups["n"].Success || m.Value.StartsWith("half", StringComparison.OrdinalIgnoreCase)) return TimeSpan.FromMinutes(30);
        if ((m.Groups["m"].Success ? m.Groups["m"] : m.Groups["em"]) is { Success: true } minutes)
            return EnglishNumber(minutes.Value) is > 0 and <= 720 and var n ? TimeSpan.FromMinutes(n) : null;
        var count = (m.Groups["n"].Success ? m.Groups["n"].Value : m.Groups["en"].Value).ToLowerInvariant();
        var hours = count switch
        {
            "一" => 1.0, "两" or "二" => 2, "三" => 3, "四" => 4, "五" => 5, "六" => 6,
            _ => EnglishNumber(count),
        };
        if (m.Groups["n"].Success && m.Groups["half"].Success || m.Groups["enhalf"].Success) hours += 0.5;
        return hours is > 0 and <= 12 ? TimeSpan.FromHours(hours) : null;
    }

    /// <summary>A number of an English length, in figures or in words; 0 for anything else.</summary>
    private static double EnglishNumber(string said) => said.ToLowerInvariant().Replace("-", string.Empty, StringComparison.Ordinal).Replace(" ", string.Empty, StringComparison.Ordinal) switch
    {
        "a" or "an" or "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "seven" => 7, "eight" => 8, "nine" => 9, "ten" => 10,
        "eleven" => 11, "twelve" => 12, "fifteen" => 15, "twenty" => 20, "thirty" => 30, "forty" => 40, "fortyfive" => 45, "ninety" => 90,
        var v => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : 0,
    };

    private static readonly System.Text.RegularExpressions.Regex LengthSaid = new(
        @"(?<n>\d+(?:\.\d+)?|[一两二三四五六])?\s*个?\s*(?<half>半)?\s*个?\s*(?:小时|钟头)|(?<m>\d+)\s*分钟"
        + @"|(?<![A-Za-z])(?<en>an?|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|\d+(?:\.\d+)?)\s*(?:hours?|hrs?)(?<enhalf>\s+and\s+a\s+half)?(?![A-Za-z])"
        + @"|half an hour|(?<![A-Za-z])(?<em>\d+|five|ten|fifteen|twenty|thirty|forty-?\s?five|forty|ninety)\s*(?:minutes?|mins?)(?![A-Za-z])",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// 40 R26 (C05): the table takes the waiting card's date and times as they are now (To confirm's 修改 may have changed them); the words
    /// it kept for a date or times the card no longer has are dropped, and times set by hand are no guess.
    /// </summary>
    private static void FromCard(OpenFrame f, string payload)
    {
        if (!DateTime.TryParse(Field(payload, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return;
        if (f.Date != day.Date) (f.Date, f.DateWords) = (day.Date, null);
        var (start, end) = (Field(payload, "start"), Field(payload, "end"));
        var allDay = start.Length == 0;
        if (allDay != f.AllDay || !allDay && (start != f.Start || end != (f.End ?? string.Empty)))
            (f.AllDay, f.Start, f.End, f.EndAssumed, f.TimeWords, f.Overnight, f.Backwards) = (allDay, allDay ? null : start, allDay || end.Length == 0 ? null : end, false, null, null, false);
        f.Overnight = allDay ? null : NextDayOf(payload);   // 40 R11 (C03): the end on the next day the card has now
    }

    /// <summary>40 R27 (C05): the card's own "the end is a guess" mark (from.endAssumed).</summary>
    private static bool EndGuessed(string payload)
    {
        try
        {
            using var doc = JsonDocument.Parse(payload);
            return doc.RootElement.TryGetProperty("from", out var from) && from.ValueKind == JsonValueKind.Object
                   && from.TryGetProperty("endAssumed", out var v) && v.ValueKind == JsonValueKind.True;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>40 R11 (C03): the card's said end on the next day (from.endNextDay, "02:00"), or null.</summary>
    private static string? NextDayOf(string payload)
    {
        try
        {
            using var doc = JsonDocument.Parse(payload);
            return doc.RootElement.TryGetProperty("from", out var from) && from.ValueKind == JsonValueKind.Object
                   && from.TryGetProperty("endNextDay", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>40, R29 (C05): two or more cards waiting: drop the last one put under To confirm, or all of them.</summary>
    private List<ChatAction> DropActions(OpenFrame f, int count)
    {
        var last = PendingStaged(f)[^1];
        return [new ChatAction(FrameMessages.DropLast(last.Title), Act(f, "droplast")), new ChatAction(FrameMessages.DropAll(count), Act(f, "drop"))];
    }

    private ChatReply Wait(OpenFrame f, string slot, string question, IReadOnlyList<ChatAction>? actions = null)
    {
        (f.Waiting, f.AskedAt) = (slot, _turnNo);
        return FrameReply(question, actions);
    }

    /// <summary>R15c: the written date and the weekday said with it ("12月18日周四" when the 18th is a Friday).</summary>
    private static DateClash? MismatchOf(string message, DateTime today)
    {
        // 40 R6 (C23): the weekday in Chinese, English (whole or short: "18/12 Thu") or Malay ("18/12 (Khamis)"); the date is read
        // with that word taken out, and R7's other day is the nearest one with the weekday
        var word = System.Text.RegularExpressions.Regex.Matches(message, @"(?:周|星期|礼拜)[一二三四五六日天]|[A-Za-z]{3,9}")
            .Select(m => (Text: m.Value, Day: RelativeDates.WeekdayNamed(m.Value))).FirstOrDefault(w => w.Day is not null);
        if (word.Day is not { } day) return null;
        var written = ImageEvents.DatesIn(message.Replace(word.Text, " ", StringComparison.Ordinal), today)
            .FirstOrDefault(d => System.Text.RegularExpressions.Regex.IsMatch(d.Text, @"\d"));
        if (written.Text is null) return null;
        var byWeekday = Enumerable.Range(-3, 7).Select(n => written.Date.AddDays(n)).First(x => x.DayOfWeek == day);
        return byWeekday == written.Date ? null : new DateClash(written.Text, written.Date, word.Text, byWeekday);
    }

    /// <summary>R14: the staged item gets the new date and time; the card keeps its Id.</summary>
    private async Task<ChatReply> ReviseStagedAsync(OpenFrame f, string said, string? place, CancellationToken ct)
    {
        var over = f.KeptOver;   // 待定 607 (C05): set by M3 for this sentence only
        f.KeptOver = null;
        var id = f.StagedIds[^1];
        var proposal = Gate.Get(id);
        if (proposal?.Status == ProposalStatus.Approved) return await ConfirmedAsync(proposal, said, ct).ConfigureAwait(false);
        // ignored or taken away: that card is done with (coordinator 12-23, over design 22 R14's "a new add"): 看牙 just ignored came back on another day
        // with hours nobody said, for a sentence about something else
        if (proposal is null || proposal.Status == ProposalStatus.Rejected) return FrameReply(FrameMessages.NothingWaiting());

        if (f.Date is null || f.Start is null && !f.AllDay) return await NextStepAsync(f, f.Said, ct).ConfigureAwait(false);
        // 22a X1 (C05): the same thing said again changes nothing; it is already waiting
        var (day, from, to) = (Field(proposal.Payload, "date"), Field(proposal.Payload, "start"), Field(proposal.Payload, "end"));
        if (place == Field(proposal.Payload, "place")) place = null;
        var (on, night) = NightDay(f.Date.Value, f.AllDay ? null : f.Start, said, ImageEvents.DatesIn(said, FrameClock().Date).Count > 0, from);
        // 「改到周一上午吧」 of a card at three in the afternoon: which hour of the morning (12-28: "Monday 15:00" was written on the card)
        if (place is null && !f.AllDay && from.Length > 0 && from == f.Start && IntentFrame.HalfAlone(said, f.DateWords) is { } half0 && DateTime.TryParse(day, CultureInfo.InvariantCulture, DateTimeStyles.None, out var stood0)
            && AskHourOf(new ChangeTarget(id, Field(proposal.Payload, "title"), stood0.Date, from, to), new PendingRevision(said, on, f.DateWords, null, null, false, null) { Half = half0 }) is { } whichHour) return whichHour;
        if (place is null && day == on.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) && from == (f.AllDay ? string.Empty : f.Start) && to == (f.AllDay ? string.Empty : f.End))
            return FrameReply(ImageMessages.AlreadyPending() + (f.Overnight is { Length: 5 } nextDay ? "\n" + FrameMessages.Overnight(nextDay) : string.Empty));
        return WithNote(Revise(id, proposal, on, f.AllDay ? null : f.Start, f.AllDay ? null : f.End, f.EndAssumed,
            string.Join(" ", new[] { f.DateWords, f.TimeWords }.Where(w => !string.IsNullOrEmpty(w))), said, null, f.AllDay ? null : f.Overnight,
            f.AllDay ? null : over, place), night);
    }

    /// <summary>
    /// 22a (a') (line F 12-10 17:20): with several cards waiting, the card the sentence names changes; when it names none (or more than
    /// one), the program asks which, with a button per card, and keeps the change until one is pressed.
    /// </summary>
    private ChatReply ReviseOneOf(OpenFrame f, List<(string Id, Proposal Proposal, string Title)> cards, string message, FrameReading read, string? place = null)
    {
        var change = new PendingRevision(message, read.Date, read.DateWords, read.Start, read.End, read.EndAssumed, read.TimeWords, read.Overnight, place);
        // 「周四改八点吧」: the hour has no half of the day and is that of the card (FY09, 12-26)
        if (change is { Date: not null, Start: null, TimeWords: null or "" } && HourSaid.Match(message) is { Success: true } bareHour) change = change with { TimeWords = bareHour.Value.Trim() };
        var said = LeadRequest.Replace(message, " ");
        var named = cards.Where(c => c.Title.Length > 0 && NamesTitle(said, c.Title)).ToList();
        // 「和小林吃饭挪到周三」, and 「和小陈打羽毛球」 waits as well: the one whose whole name is said
        if (named.Count > 1 && named.Where(c => said.Contains(BareName(c.Title), StringComparison.OrdinalIgnoreCase)).ToList() is [var whole]) named = [whole];
        // "and make it 2 hours", right behind "move gym to 11am": the gym
        if (named.Count == 0 && cards.Count > 1 && _lastRevised is { } justNow && _turnNo - justNow.Turn <= 1 && !(_lastMade is { } newer && newer.Turn > justNow.Turn) && NthOne.Match(message) is not { Success: true } && cards.Where(c => c.Id == justNow.Id).ToList() is [var same]) named = [same];
        if (named.Count == 1) return ReviseCard(named[0].Id, change is { Start: null, TimeWords.Length: > 0 } ? WithHour(change, Field(named[0].Proposal.Payload, "start")) : change);
        // 「周三改到七点」, "make Wednesday 7pm" of a card on Monday and one on Wednesday: the day says which, and it stays there
        if (change is { Date: { } onDay } && (change.Start is not null || change.TimeWords is { Length: > 0 }) && !TrToThatDay.IsMatch(said) && CardOfDay(cards, onDay, change.DateWords ?? string.Empty) is { } ofDay) return ReviseCard(ofDay.Id, WithHour(change with { Date = null, DateWords = null }, Field(ofDay.Proposal.Payload, "start")));
        // 「第二个挪到周三」 of the two just put down: in the order they were said (12-25)
        if (named.Count == 0 && NthOne.Match(message) is { Success: true } nth && NthOf(nth) is var at && (at < 0 ? cards.Count + at : at) is var i && i >= 0 && i < cards.Count) return ReviseCard(cards[i].Id, change);
        var ask = named.Count > 1 ? named : cards;
        f.PendingChange = change;
        return FrameReply(FrameMessages.T38(ask.Count),
            ask.Select(c => new ChatAction(FrameMessages.CardLabel(c.Title, WhenOf(c.Proposal.Payload)), Act(f, "card:" + f.StagedIds.IndexOf(c.Id)))).ToList());
    }

    /// <summary>T15 with the entry's name and day, and the button that opens the day: the card was confirmed, so a chat no longer changes it.</summary>
    private ChatReply Confirmed(Proposal proposal) =>
        DateTime.TryParse(Field(proposal.Payload, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? FrameReply(FrameMessages.T15(Field(proposal.Payload, "title"), WhenOf(proposal.Payload)),
                [new ChatAction(FrameMessages.OpenThisDay(), CalendarDayAction + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))])
            : FrameReply(FrameMessages.T15());

    private static string WhenOf(string payload)
    {
        var (date, start, end) = (Field(payload, "date"), Field(payload, "start"), Field(payload, "end"));
        return DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? FrameMessages.When(d, start.Length == 0 ? null : start, end.Length == 0 ? null : end, start.Length == 0)
            : date;
    }

    /// <summary>22a (a'): one card of several takes the date and the time the sentence said; what it did not say stays as it was.</summary>
    private ChatReply ReviseCard(string id, PendingRevision change)
    {
        var proposal = Gate.Get(id);
        if (proposal?.Status == ProposalStatus.Approved) return Confirmed(proposal);
        if (proposal is null || proposal.Status != ProposalStatus.Pending) return FrameReply(FrameMessages.T22());
        if (proposal.Target == BuiltinTools.TargetTasksAdd) return ReviseTaskCard(proposal, change);
        // "make it tue morning" of a card at three in the afternoon: which hour of the morning, and not "Tuesday 15:00" (12-28)
        if (change is { Start: null, TimeWords: null or "" } && IntentFrame.HalfAlone(change.Said, change.DateWords) is { } half0 && DateTime.TryParse(Field(proposal.Payload, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var on0)
            && AskHourOf(new ChangeTarget(id, Field(proposal.Payload, "title"), on0.Date, Field(proposal.Payload, "start"), Field(proposal.Payload, "end")), change with { Half = half0, TimeWords = null }) is { } whichHour) return whichHour;
        if (DateTime.TryParse(Field(proposal.Payload, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var stood)) change = WithDay(change, stood.Date);
        var byLength = change is { Date: null, Start: null, Place: null };
        if (byLength)
        {
            // nothing to move it to but how far ("往后挪一个小时"): from the card's own start, its length kept; past the end of the day, or with no hour on the
            // card, it is not guessed. Before, "已改成" was said with the old hours
            if (ShiftSaid(change.Said) is not { } shift || shift.Days != 0 && shift.Time != TimeSpan.Zero) return FrameReply(FrameMessages.T22());
            if (shift.Days != 0)
            {
                if (!DateTime.TryParse(Field(proposal.Payload, "date"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var cardDay)) return FrameReply(FrameMessages.T22());
                change = change with { Date = cardDay.AddDays(shift.Days), DateWords = change.Said.Trim() };
            }
            else if (Field(proposal.Payload, "start") is not { Length: > 0 } from || Clock(from) + shift.Time is var to && (to < TimeSpan.Zero || to >= TimeSpan.FromHours(24)))
                return FrameReply(FrameMessages.T22());
            else change = change with { Start = TimeOnly.FromTimeSpan(to).ToString("HH:mm", CultureInfo.InvariantCulture), End = Ending(TimeOnly.FromTimeSpan(to).ToString("HH:mm", CultureInfo.InvariantCulture), TimeSpan.FromHours(1)).End, EndAssumed = true, TimeWords = change.Said.Trim() };
        }

        var oldDate = Field(proposal.Payload, "date");
        if (change.Date is not { } date && !DateTime.TryParse(oldDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
            return FrameReply(FrameMessages.T22());
        var (oldStart, oldEnd) = (Field(proposal.Payload, "start") is { Length: > 0 } s ? s : null, Field(proposal.Payload, "end") is { Length: > 0 } e ? e : null);
        // 40 R27 (C05): a change of the date alone keeps the card's times and its "the end is a guess" mark
        var (start, end, guess, over) = (oldStart, oldEnd, oldStart is not null && EndGuessed(proposal.Payload), (string?)null);
        if (change.Start is { } newStart)
        {
            (start, end, guess) = (newStart, change.End, change.EndAssumed);
            // 40 R28 (C05): a new start with no end keeps the card's length (or a length the sentence said)
            if (change.EndAssumed)
                (end, guess, over) = KeptEnd(newStart, change.End, byLength ? string.Empty : change.Said, oldStart, oldEnd, oldStart is not null && EndGuessed(proposal.Payload), NextDayOf(proposal.Payload));
        }

        // "add hiking on friday", said on a Friday evening, and then "at 7am": the Friday to come, and no hour that has passed
        if (change.Date is null && change.Start is not null && start is not null && date.Date == FrameClock().Date && TimeOnly.TryParse(start, CultureInfo.InvariantCulture, out var newHour) && newHour <= TimeOnly.FromDateTime(FrameClock())
            && WordsOf(proposal.Payload) is { } came && System.Text.RegularExpressions.Regex.IsMatch(came, @"(?:周|星期|礼拜)[一二三四五六日天]|\b(?:mon|tue|wed|thu|fri|sat|sun)[a-z]*\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
            && !System.Text.RegularExpressions.Regex.IsMatch(came, @"今天|今晚|今早|\b(?:today|tonight)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) date = date.AddDays(7);
        // the words the card came from stay, so its old date (or time) is still found in them (S5)
        var words = string.Join(" ", new[] { WordsOf(proposal.Payload), change.DateWords, change.TimeWords }.Select(w => w?.Trim()).Where(w => !string.IsNullOrEmpty(w)));
        // 40 R11 (C03): a change of the date alone keeps the said end on the next day; new times keep only their own
        var (on, night) = NightDay(date, change.Start, change.Said, change.Date is not null, oldStart);
        return WithNote(Revise(id, proposal, on, start, end, guess, words, change.Said, Field(proposal.Payload, "title"),
            change.Start is null ? NextDayOf(proposal.Payload) : change.Overnight, over, change.Place), night);
    }

    /// <summary>The place a sentence gives: the last room in it ("from DK1 to DK2"), else the one the frame read, when the sentence has those words.</summary>
    private static string? PlaceSaid(string message, string read) =>
        ImageEvents.RoomIn(message) ?? (read.Length > 1 && PlaceGlue.Replace(read, string.Empty).Trim().Length > 1 && message.Contains(read, StringComparison.OrdinalIgnoreCase) ? read : PlaceAfterComma(message));

    /// <summary>The sentence says where and nothing else, so it is about what is waiting and no thing of its own.</summary>
    private static bool OnlyPlace(string message, string place) =>
        ContentOf(PlaceGlue.Replace(message.Replace(place, " ", StringComparison.OrdinalIgnoreCase), " ")).Length < 2;

    private static readonly System.Text.RegularExpressions.Regex PlaceGlue = new(
        @"地点|地方|地址|位置|教室|场地|时间|其他|不变|照旧|改[到成为在至]?|换[到成为在至]?|[在是到去个的]"
        + @"|\b(?:it'?s|it|is|the|in|at|to|venue|location|place|room|move|moved|change|changed|now|instead|same|time|will|be|held|tempat|di|ke|tukar)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static string WordsOf(string payload)
    {
        try
        {
            using var doc = JsonDocument.Parse(payload);
            return doc.RootElement.TryGetProperty("from", out var from) && from.ValueKind == JsonValueKind.Object
                   && from.TryGetProperty("words", out var w) && w.ValueKind == JsonValueKind.String ? w.GetString() ?? string.Empty : string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }

    /// <summary>R14: the waiting card takes the new date and times; its title and summary follow (22a 9.1). A start of null is all day.</summary>
    /// <param name="endNextDay">40 R11 (C03): the said end on the next day the card now has, or null (from.endNextDay is then removed).</param>
    /// <param name="over">待定 607 (C05): where a kept or said length would end on the next day; the answer and the card say so.</param>
    private ChatReply Revise(string id, Proposal proposal, DateTime date, string? start, string? end, bool endAssumed, string words, string said, string? sayTitle,
        string? endNextDay, string? over = null, string? place = null)
    {
        var allDay = start is null;
        var payload = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(proposal.Payload) ?? [];
        var changed = payload.ToDictionary(p => p.Key, p => (object?)p.Value);
        changed["date"] = date.ToString("yyyy-MM-dd");
        changed["start"] = allDay ? string.Empty : start;
        changed["end"] = allDay ? string.Empty : end;
        if (place is not null) changed["place"] = place;
        if (payload.TryGetValue("from", out var from) && from.ValueKind == JsonValueKind.Object)
        {
            var fromMap = JsonSerializer.Deserialize<Dictionary<string, object?>>(from.GetRawText()) ?? [];
            fromMap["words"] = words;
            fromMap["endAssumed"] = endAssumed;
            if (endNextDay is { Length: > 0 } nextDay) fromMap["endNextDay"] = nextDay;
            else fromMap.Remove("endNextDay");
            changed["from"] = fromMap;
        }

        // 22a 9.1 (line F 12-10): the proposal's title and summary change with the card, so To confirm shows what it now holds
        string Was(string name) => payload.TryGetValue(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;
        var oldWhen = $"{Was("date")} {Was("start")}-{Was("end")}";
        var newWhen = $"{changed["date"]} {changed["start"]}-{changed["end"]}";
        var title = proposal.Title.Contains(oldWhen, StringComparison.Ordinal) ? proposal.Title.Replace(oldWhen, newWhen, StringComparison.Ordinal) : null;
        var when = FrameMessages.When(date, start, end, allDay);
        var stamp = AnswerDates.Stamp(DateTime.Now, code: PromptLanguage.Code);   // design 25, R11 (C11)
        var note = PromptLanguage.L($"改成 {when}{(place is null ? string.Empty : $"，地点 {place}")}（{stamp}）：{said}", $"Changed to {when}{(place is null ? string.Empty : $", at {place}")} ({stamp}): {said}",
            $"Ditukar kepada {when}{(place is null ? string.Empty : $", di {place}")} ({stamp}): {said}")
                   + (over is null ? string.Empty : "\n" + FrameMessages.KeptOvernight(over, true));
        var result = ((ApprovalGate)Gate).Revise(id, [new Change(proposal.Target, JsonSerializer.Serialize(changed))], title, note);
        if (!result.Ok) return FrameReply(FrameMessages.T22());
        if (DateTime.TryParseExact(Was("date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var wasDay))   // 「撤销」 gives the card this time again
            _lastRevised = (id, Was("title"), FrameMessages.When(wasDay, Was("start") is { Length: > 0 } s ? s : null, Was("end") is { Length: > 0 } e ? e : null, Was("start").Length == 0) + (place is null ? string.Empty : FrameMessages.AtPlace(Was("place") is { Length: > 0 } old ? old : null)),
                proposal.Payload, title is null ? null : proposal.Title, _turnNo);
        var now = when + FrameMessages.AtPlace(place);
        // 「小组会 7 点」 of a card at three: that it is 19:00 is a guess, so it is said, and 「上午」 right behind it puts it right (12-29, the walk through the demo)
        var took = string.Empty;
        if (start is { Length: 5 } && Was("start") is { Length: 5 } stoodAt && HourLeftOpen(said, start) is { } hourWords)
        {
            _halfGuess = (id, start, endAssumed ? null : end, _turnNo);
            // near the hour it had, the guess needs no word (「小组会 7 点」 of a card at half past six)
            if ((Clock(start) - Clock(stoodAt)).Duration() > TimeSpan.FromMinutes(150)) took = "\n" + HalfTakenSaid(Clock(start) < TimeSpan.FromHours(12) ? "上午" : "晚上", start, hourWords);
        }

        return FrameReply((sayTitle is { Length: > 0 } t ? FrameMessages.T39(t, now) : FrameMessages.T6(now))
                          + (over is null ? string.Empty : "\n" + FrameMessages.KeptOvernight(over)) + took);
    }

    /// <summary>The hour from seven to eleven that is meant by <paramref name="start"/>, in the words it was said with, when they leave the half of the day open; null when they do not.</summary>
    internal static string? HourLeftOpen(string said, string start)
    {
        if (IntentFrame.SaysHalfOfDay(said) || LeadingZero.IsMatch(said) || start.Length != 5 || Clock(start).Hours % 12 is not (>= 7 and var hour)) return null;
        foreach (System.Text.RegularExpressions.Match m in OpenHour.Matches(said))
            if ((m.Groups["z"].Success ? SpokenTimes.NumberIn(m.Groups["z"].Value) : int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture)) == hour) return m.Groups["w"].Success ? m.Groups["w"].Value : m.Value.Trim();
        return null;
    }

    private static readonly System.Text.RegularExpressions.Regex OpenHour = new(
        @"(?<w>(?<n>(?<![\d:：.])(?:7|8|9|10|11))\s*(?:点(?!心)(?:半|一刻|三刻|\s*\d{1,2}\s*分?)?|[:：]\d{2}(?!\d)))|(?<w>(?<z>(?<![一二三四五六七八九十\d])(?:七|八|九|十一?))点(?!心)(?:半|一刻|三刻)?)|\b(?:at|to|from|around|about|by|make\s+(?:it|that)|till?|until)\s+(?<n>7|8|9|10|11)(?:[:.]\d{2}|\s*o['’]?clock)?(?!\s*(?:[:.]?\d|[ap]\.?m|days?|hours?|hrs?|min|weeks?|people|%))\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// Design 22, R19: a button pressed under an answer. No model is asked. A button of a frame that is gone answers the expired sentence.
    /// </summary>
    private async Task<ChatReply> ChatChoiceTurnAsync(string actionId, string label, CancellationToken ct = default)
    {
        using var clock = TurnClock.Use(FrameClock());   // design 22a, G9
        using var answerIn = PromptLanguage.AnswerIn(_frame?.Language ?? AnswerLanguage.Of(label));
        _lastActions = null;
        // design 22a, G7.3: the two ways on after a picture that was not read; the program answers, nothing is written
        if (actionId == "img:paste") return Done(ChatReply.Of(ImageMessages.PasteAnswer()) with { ByProgram = true });
        if (actionId == "img:manual") return Done(ChatReply.Of(ImageMessages.ManualAnswer()) with { ByProgram = true });
        // 「换一种方式重读」 is a picture turn of its own and is recorded there
        if (actionId == "img:reread") return await RereadAsync(ct).ConfigureAwait(false);
        // which day, the student's or the picture's: the label is what the answer has always been
        if (actionId is SaidDay or SourceDay && await AnswerDateChoiceAsync(label, ct).ConfigureAwait(false) is { } onDay) return Done(onDay);
        // [C09] R20: the fallback chip
        if (actionId.StartsWith("chip:", StringComparison.Ordinal)) return Done(await PressChipAsync(actionId, ct).ConfigureAwait(false));
        // C13: a day of the calendar; the window opens it, the command line prints the sentence
        if (CalendarDayPressed(actionId) is { } opened)
        {
            // what the last answer offered beside it (新加一条, 不用) is over once the student goes to the calendar
            if (_changeAsk is { OwnFrame: true }) _frame = null;
            _changeAsk = null;
            return Done(opened);
        }
        if (SettingsPressed(actionId) is { } settings) return Done(settings);

        if (await TaskDonePressedAsync(actionId, ct).ConfigureAwait(false) is { } marked) return Done(marked);
        var parts = actionId.Split(':', 2);
        var f = CurrentFrame;
        if (f is null || parts.Length < 2 || parts[0] != $"f{f.Id}")
            // 确认 or 忽略 under an older answer: what it stood for may still be waiting; "say again what to add" would make a second one (12-23)
            return Done(FrameReply(parts is [_, "ok" or "drop"] ? Gate.Pending().Count > 0 ? FrameMessages.OldButtons() : FrameMessages.NothingWaiting() : FrameMessages.Expired()));
        f.LastUsed = FrameClock();
        var what = parts[1];
        switch (what)
        {
            case "no":
                // 12-16 Fable on C04: one thing of the sentence being asked about: only it is dropped, the next one is asked (T55)
                if (f.Queued && f.Waiting != "none") return Done(await DropQueuedAsync(f, false, ct).ConfigureAwait(false));
                _frame = null;
                _changeAsk = null;
                return Done(FrameReply(FrameMessages.T16()));
            case "allday":
                f.AllDay = true;
                f.Start = f.End = null;
                break;
            case "nodue":   // C17
                f.NoDue = true;
                break;
            case "past:yes":
                f.PastAccepted = true;
                break;
            case "k5:start":
                f.Backwards = false;   // the start stays, the end is the start plus an hour (K3)
                break;
            case "py:yes":
                if (f.Date is { } said && IntentFrame.PassedNext(f.DateWords, said, FrameClock().Date) is { } next)
                {
                    (f.Date, f.YearAsked, f.PastAccepted) = (next, true, false);
                    // C04 item 2: after 都加 every day moves the way the first one does, not only the first (each had passed)
                    // 12-24: days in a row stay in a row ("7号到9号" is 7, 8 and 9 January)
                    if (f.ManyDates.Count > 1)
                        f.ManyDates = f.InARow ? f.ManyDates.Select(d => (d.Text, next.AddDays((d.Date - said).Days))).ToList() : f.ManyDates.Select(d => (d.Text, IntentFrame.PassedNext(d.Text, d.Date, FrameClock().Date) ?? d.Date)).ToList();
                }
                else return Done(FrameReply(FrameMessages.Expired()));
                break;
            case "past:later":
            {
                // 12-16 Fable on C04 item 2: 只加后面的: the days that have passed are left out, the later ones go on
                var later = f.ManyDates.Where(d => d.Date >= FrameClock().Date).ToList();
                if (later.Count == 0) return Done(FrameReply(FrameMessages.Expired()));
                (f.ManyDates, f.Date, f.DateWords) = (later.Count > 1 ? later : [], later[0].Date, later[0].Text);
                break;
            }
            case "ampm:am" or "ampm:pm":
                if (f.TimeWords is { } words && IntentFrame.WithPeriod(words, what.EndsWith("pm", StringComparison.Ordinal), InEnglish(f, words)) is { } t)
                    (f.Start, f.End, f.EndAssumed, f.Waiting) = (t.Start, t.End, t.EndAssumed, "none");
                else
                {
                    f.Waiting = "time";
                    return Done(FrameReply(FrameMessages.T2(f.Title, f.Date ?? FrameClock().Date), [new ChatAction(FrameMessages.AllDay(), Act(f, "allday"))]));
                }

                break;
            case var single when single.StartsWith("dropone:", StringComparison.Ordinal):
            {
                // design 64, B2: the card of one day, of several of one name
                if (!int.TryParse(single[8..], out var place0) || place0 < 0 || place0 >= f.StagedIds.Count || Gate.Get(f.StagedIds[place0]) is not { Status: ProposalStatus.Pending } card0) return Done(FrameReply(FrameMessages.NothingWaiting()));
                var name0 = CogniCustosRuntime.Field(card0.Payload, "title");
                var gone0 = Gate.Reject(f.StagedIds[place0]);
                return Done(FrameReply(gone0.Ok ? FrameMessages.Dropped(name0) : FrameMessages.NotWritten(name0, gone0.Content)));
            }

            case "ok" or "drop" or "droplast":
            {
                // design 22a, S1: "written" is said only once the calendar reads back with the entry; a failure says why
                var lines = new List<string>();
                var ids = f.StagedIds.Where(id => Gate.Get(id)?.Status == ProposalStatus.Pending).Distinct().ToList();
                if (what == "droplast") ids = ids.TakeLast(1).ToList();   // 40 R29 (C05): only the last one put under To confirm
                foreach (var id in ids)
                {
                    // C17: a task is looked for in the task list once confirmed
                    if (Gate.Get(id)!.Target == BuiltinTools.TargetTasksAdd)
                    {
                        lines.Add(await TaskChoiceAsync(id, what == "drop", ct).ConfigureAwait(false));
                        continue;
                    }

                    using var doc = JsonDocument.Parse(Gate.Get(id)!.Payload);
                    string Field(string name) => doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;
                    var (title, date, start, end) = (Field("title"), Field("date"), Field("start"), Field("end"));
                    if (what is "drop" or "droplast")
                    {
                        var gone = Gate.Reject(id);
                        lines.Add(gone.Ok ? FrameMessages.Dropped(title) : FrameMessages.NotWritten(title, gone.Content));
                        continue;
                    }

                    var done = Gate.Approve(id);
                    var there = done.Ok && (await Schedule.ListRangeAsync(date, date, ct).ConfigureAwait(false))
                        .Any(b => (b.Start ?? string.Empty) == start && PlannerTools.Shown(b).StartsWith(title, StringComparison.Ordinal));
                    lines.Add(there && DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                        ? FrameMessages.Written(FrameMessages.When(day, start.Length == 0 ? null : start, end, start.Length == 0), title)
                        : FrameMessages.NotWritten(title, done.Ok ? PromptLanguage.A("写入后在日历里没有读到这一条", "the entry was not found in the calendar afterwards") : done.Content));
                }

                if (lines.Count == 0) lines.Add(FrameMessages.NothingWaiting());
                return Done(FrameReply(string.Join("\n", lines)));
            }
            // 22a N3 (C04): 都加（N） on a typed thing: every day (or time) offered, one card each
            case "all" when f.Source == "typed":
                if (!TakeAllOffered(f)) return Done(FrameReply(FrameMessages.Expired()));
                break;
            case "all":
                return Done(await StageCandidatesAsync(f, f.Candidates.Where(c => !MessageDays.Passed(c, FrameClock().Date)).ToList(),
                    f.Candidates.Any(c => MessageDays.Passed(c, FrameClock().Date)), ct).ConfigureAwait(false));
            default:
                if (what.StartsWith("pick:", StringComparison.Ordinal) && int.TryParse(what[5..], out var pi) && pi >= 1 && pi <= f.Candidates.Count)
                    return Done(await StageCandidatesAsync(f, [f.Candidates[pi - 1]], false, ct).ConfigureAwait(false));
                if (what.StartsWith("pastpick:", StringComparison.Ordinal) && int.TryParse(what[9..], out var pp) && pp >= 1 && pp <= f.Candidates.Count)
                {
                    var (sentence, id) = await StageItemAsync(f.Candidates[pp - 1], f.Source == "text" ? "text" : "image", ct).ConfigureAwait(false);
                    // design 22a, S1: said only once the proposal reads back as waiting (line F's check 12-10)
                    if (id is not null && Gate.Get(id)?.Status != ProposalStatus.Pending)
                        return Done(FrameReply(FrameMessages.NotStaged(f.Candidates[pp - 1].Title)));
                    if (id is not null) f.StagedIds.Add(id);
                    return Done(FrameReply(id is null ? sentence : sentence + "\n" + FrameMessages.T4()));
                }

                if (await SentChoiceAsync(f, what, ct).ConfigureAwait(false) is { } sent) return Done(sent);   // design 48, 4-9

                // 22a C1: 新加一条 goes on as a new frame; a pick changes that card or says the calendar entry was not changed
                if (what.StartsWith("c1:", StringComparison.Ordinal))
                {
                    return Done(await ChangeChoiceAsync(what, ct).ConfigureAwait(false) ?? FrameReply(FrameMessages.Expired()));
                }

                // 22a (a'): the card the student picked for the change that was waiting
                if (what.StartsWith("card:", StringComparison.Ordinal) && int.TryParse(what[5..], out var ci) && ci >= 0 && ci < f.StagedIds.Count
                    && f.PendingChange is { } change)
                {
                    f.PendingChange = null;
                    return Done(ReviseCard(f.StagedIds[ci], change));
                }

                if (what.StartsWith("date:", StringComparison.Ordinal) && int.TryParse(what[5..], out var di) && di < f.DateOptions.Count)
                    (f.Date, f.DateWords, f.DateOptions) = (f.DateOptions[di].Date, f.DateOptions[di].Text, []);
                else if (what.StartsWith("time:", StringComparison.Ordinal) && int.TryParse(what[5..], out var ti) && ti < f.TimeOptions.Count)
                    (f.Start, f.End, f.EndAssumed, f.TimeWords, f.TimeOptions) = (f.TimeOptions[ti].Start, f.TimeOptions[ti].End, f.TimeOptions[ti].EndAssumed, f.TimeOptions[ti].Text, []);
                else if (what is "mm:date" or "mm:weekday" && (f.Clash ?? MismatchOf(f.Said, FrameClock().Date)) is { } mm)
                {
                    // the student chose: the date is not asked about again (T30 included)
                    if (what == "mm:date") (f.Date, f.DateWords) = (mm.Date, mm.Written);
                    else (f.Date, f.DateWords) = (mm.ByWeekday, mm.SaidDay);
                    (f.Clash, f.YearAsked) = (null, true);
                }
                else return Done(FrameReply(FrameMessages.Expired()));
                break;
        }

        return Done(await NextStepAsync(f, f.Said, ct).ConfigureAwait(false));

        // line F's ruling 12-10: one press, one record, as a button
        ChatReply Done(ChatReply reply)
        {
            RecordRequest(label, new Trace { Model = "program:button" }, reply.Answer, null);
            return reply;
        }
    }
}
