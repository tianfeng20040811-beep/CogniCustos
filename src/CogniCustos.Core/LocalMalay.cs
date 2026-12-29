using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-25: the few Malay sentences about the calendar that a student at a Malaysian university types without thinking ("apa jadual saya esok", "tukar mesyuarat kumpulan ke pukul 5 petang", "bila kuiz saya"), put into the
/// words the calendar rules read. A move used to be taken for a new entry called "tukar mesyuarat kumpulan ke". Only these forms; anything else stays as it was typed, and the answer stays in Malay.
/// </summary>
internal static partial class LocalMalay
{
    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private const string Please = @"^\s*(?:(?:tolong|sila|boleh(?:kah)?(?:\s+(?:awak|anda|kita))?|nak|saya\s+(?:nak|mahu|ingin)|bantu\s+saya)\s+)*", Moving = @"(?:tukar|ubah|alih|anjak|pindah|tangguh)(?:kan)?";

    private static readonly Regex
        Known = new(@"\b(?:tukar|ubah|alih|anjak|pindah|tangguh|batal|padam|buang)(?:kan)?\b|\b(?:jadual|rancangan|acara|bila(?:kah)?|pukul|jam|hari|pada|mana(?:kah)?)\b", Loose),
        Shows = new(@"^\s*(?:(?:tolong|boleh)\s+)?(?:(?:tunjuk(?:kan)?|apa(?:kah)?|macam\s?mana|bagaimana(?:kah)?|semak)\s+(?:jadual|rancangan|acara)(?:\s+(?:saya|aku|kita))?|jadual\s+(?:saya|aku|kita))(?:\s+(?:pada|untuk|bagi))?(?:\s+(?<d>[^?\n]{2,30}?))?\s*\?*\s*$", Loose),
        MovesIt = new(Please + Moving + @"(?:\s+(?:ia|itu|yang\s+itu))?\s+(?:ke|kepada|jadi)\s+(?<w>[^?\n]{1,40}?)\s*[.!?]*\s*$", Loose),
        Moves = new(Please + Moving + @"\s+(?!(?:ke|kepada)\b)(?<x>[^?\n]{2,40}?)(?:\s+(?:saya|kita|kami))?\s+(?:ke|kepada)\s+(?<w>[^?\n]{1,40}?)\s*[.!?]*\s*$", Loose),
        When = new(@"^\s*(?<q>bila(?:kah)?|pukul\s+berapa(?:kah)?|hari\s+apa(?:kah)?|di\s?mana(?:kah)?)\s+(?<x>[^?\n]{2,40}?)(?:\s+(?:saya|kita|kami))?(?:\s+(?:itu|tu))?(?:\s+(?:(?:perlu|kena|mesti|akan)\s+)?(?:di)?(?:hantar|tamat|bermula|mula|diadakan|adakan))?\s*\?*\s*$", Loose),
        Cancels = new(Please + @"(?:batal|padam|buang)(?:kan)?\s+(?<x>[^?\n]{2,40}?)(?:\s+(?:saya|kita|kami))?\s*[.!?]*\s*$", Loose),
        Has = new(@"\bada\s+(?=(?:mesyuarat|kelas|kuiz|ujian|peperiksaan|perjumpaan|taklimat|latihan|makan|temu\s*janji|pembentangan)\b)", Loose),
        On = new(@"\bpada\s+(?:hari\s+)?(?=(?:isnin|selasa|rabu|khamis|jumaat|sabtu|ahad|esok|lusa|\d))", Loose),
        Clock = new(@"\b(?:pukul|jam)\s+(?<h>\d{1,2})(?:[:.](?<m>\d{2}))?(?:\s*(?<p>pagi|petang|malam|tengah\s*hari))?\b", Loose);

    private static readonly (Regex From, string To)[] Days =
    [
        (new(@"\b(?:hari\s+)?isnin\b", Loose), "Monday"), (new(@"\b(?:hari\s+)?selasa\b", Loose), "Tuesday"), (new(@"\b(?:hari\s+)?rabu\b", Loose), "Wednesday"), (new(@"\b(?:hari\s+)?khamis\b", Loose), "Thursday"),
        (new(@"\b(?:hari\s+)?jumaat\b", Loose), "Friday"), (new(@"\b(?:hari\s+)?sabtu\b", Loose), "Saturday"), (new(@"\b(?:hari\s+)?ahad\b", Loose), "Sunday"), (new(@"\besok\b", Loose), "tomorrow"),
        (new(@"\blusa\b", Loose), "the day after tomorrow"), (new(@"\bhari\s+ini\b", Loose), "today"), (new(@"\b(?<d>\w+day)\s+minggu\s+depan\b", Loose), "$1 next week"), (new(@"\bminggu\s+depan\b", Loose), "next week"),
    ];

    // the names of tests and work, as the plans and the calendar of a student write them in English
    private static readonly (Regex From, string To)[] Things =
    [
        (new(@"\bujian\s+makmal\b", Loose), "lab test"), (new(@"\bperbincangan\s+(?:ber)?kumpulan\b", Loose), "group discussion"),
        (new(@"\b(?:peperiksaan|ujian)\s+(?:per)?tengah(?:an)?\s+(?:semester|penggal|sem)\b", Loose), "midterm test"), (new(@"\bpeperiksaan\s+akhir(?:\s+(?:semester|penggal|sem))?\b", Loose), "final exam"),
        (new(@"\bpeperiksaan\b", Loose), "exam"), (new(@"\bujian\b", Loose), "test"), (new(@"\bkuiz\b", Loose), "quiz"), (new(@"\btugasan\b", Loose), "assignment"), (new(@"\blaporan\s+makmal\b", Loose), "lab report"),
        (new(@"\bpembentangan\s+(?:ber)?kumpulan\b", Loose), "group presentation"), (new(@"\bpembentangan\b", Loose), "presentation"), (new(@"\bprojek\s+(?:ber)?kumpulan\b", Loose), "group project"), (new(@"\bprojek\b", Loose), "project"),
        (new(@"\bmesyuarat\s+(?:ber)?kumpulan\b", Loose), "group meeting"), (new(@"\bmesyuarat\b", Loose), "meeting"),
    ];

    private static readonly Regex HasThingEn = new(@"\b(?:exam|test|quiz|assignment|lab\s+report|presentation|project|meeting|midterm|final)s?\b", Loose);
    private static readonly Regex HasThing = new(@"\b(?:peperiksaan|ujian|kuiz|tugasan|laporan|pembentangan|projek|mesyuarat|perbincangan)\b", Loose);

    /// <summary>"dan peperiksaan akhir?": the thing that is asked about has its Malay name, so "dan" is no person there.</summary>
    internal static bool NamesThing(string said) => HasThing.IsMatch(said);

    /// <summary>"Ujian 1" as "test 1"; a text without such a word stays as it is.</summary>
    internal static string InEnglish(string thing)
    {
        if (!HasThing.IsMatch(thing)) return thing;
        foreach (var (from, to) in Things) thing = from.Replace(thing, to);
        return thing;
    }

    // the other way round, for the answer: a question about "Ujian 1" is read as "test 1", and the student is told of "Ujian 1" (12-26: "Bahan tidak menyatakan minggu bagi "test 1"")
    private static readonly (Regex From, string To)[] Names =
    [
        (new(@"^(?:midterm|mid-?term)(?:\s+(?:tests?|exams?))?$", Loose), "Ujian pertengahan semester"), (new(@"^finals?(?:\s+exam(?:ination)?s?)?$", Loose), "Peperiksaan akhir"), (new(@"^exam(?:ination)?s?$", Loose), "Peperiksaan"),
        (new(@"^tests?$", Loose), "Ujian"), (new(@"^quiz(?:zes)?$", Loose), "Kuiz"), (new(@"^assignments?$", Loose), "Tugasan"), (new(@"^lab\s+reports?$", Loose), "Laporan makmal"), (new(@"^group\s+presentations?$", Loose), "Pembentangan kumpulan"),
        (new(@"^presentations?$", Loose), "Pembentangan"), (new(@"^group\s+projects?$", Loose), "Projek kumpulan"), (new(@"^projects?$", Loose), "Projek"), (new(@"^group\s+meetings?$", Loose), "Mesyuarat kumpulan"), (new(@"^meetings?$", Loose), "Mesyuarat"),
    ];

    private static readonly Regex NameParts = new(@"^(?<a>[a-z]{2,4}\s?\d{3,4}\s+)?(?<k>[a-z][a-z\s-]*?)(?<z>(?:\s+\d{1,2})?(?:\s+[a-z]{2,4}\s?\d{3,4})?)$", Loose);

    /// <summary>"test 1" as "Ujian 1" in a sentence in Malay; a name that is more than a kind of test or work and its number stays as it is.</summary>
    internal static string Named(string thing) => NameParts.Match(thing.Trim()) is { Success: true } m && Names.FirstOrDefault(n => n.From.IsMatch(m.Groups["k"].Value)) is { To: { } own } ? m.Groups["a"].Value + own + m.Groups["z"].Value : thing;

    private const string Thing = @"(?<t>(?:ujian|kuiz|tugasan|projek|pembentangan|peperiksaan|laporan)\b[^?]{0,48}?|[a-z]{2,4}\s?\d{3,4}\s+(?:ujian|kuiz|tugasan|projek|pembentangan|peperiksaan|laporan)\b[^?]{0,30}?)", End = @"\s*[?.]*\s*$",
        Nth = @"(?:ke\s*-?\s*)?(?:berapa|mana|apa)(?:kah)?", Held = @"(?:\s+(?:(?:perlu|kena|mesti|akan)\s+)?(?:diadakan|dihantar|hantar|bermula|dijalankan|jatuh|berlangsung|dibuat))?";

    private static readonly Regex
        PlanWeek = new(@"^\s*(?:pada\s+)?minggu\s+" + Nth + @"\s+(?:ada\s+)?" + Thing + Held + End + "|^\\s*" + Thing + @"(?:\s+adalah)?" + Held + @"\s+(?:(?:pada|dalam|di)\s+)?minggu\s+" + Nth + End, Loose),
        PlanWhen = new(@"^\s*(?:bila(?:kah)?\s+(?:tarikh\s+(?:(?:akhir|hantar)\s+(?:(?:untuk|bagi)\s+)?)?)?|(?:tarikh|hari)\s+(?:apa|bila|mana)\s+)" + Thing + Held + End + "|^\\s*" + Thing + Held + @"\s+(?:pada\s+)?(?:(?:hari|tarikh|pukul|jam)\s+(?:apa|berapa|bila|mana)|bila(?:kah)?|[,\s]+)+" + End, Loose),
        PlanCovers = new(@"^\s*apa(?:kah)?\s+(?:topik|bab|tajuk)\s+(?:yang\s+)?(?:akan\s+)?(?:diuji|keluar|masuk|dirangkumi|diliputi|ada)\s+(?:(?:dalam|untuk|bagi|oleh)\s+)?" + Thing + End + @"|^\s*(?:apa(?:kah)?|topik\s+apa(?:kah)?)\s+(?:yang\s+)?(?:(?:akan\s+)?(?:diuji|keluar|masuk|dirangkumi|diliputi)|skop|topik|kandungan)\s+(?:(?:dalam|untuk|bagi|oleh)\s+)?" + Thing + End + "|^\\s*" + Thing + @"\s+(?:(?:akan\s+)?(?:merangkumi|meliputi|masuk|keluar|cover|uji|menguji))\s+(?:(?:topik|bab|tajuk|minggu)\s+)*(?:apa|mana)(?:\s+(?:sahaja|saja|je))?" + End
            + @"|^\s*(?:bab|topik|tajuk)\s+(?:mana|apa)(?:kah)?\s+(?:yang\s+)?(?:(?:akan\s+)?(?:keluar|masuk|diuji|dirangkumi|diliputi|ada))\s+(?:(?:dalam|untuk|bagi)\s+)?" + Thing + End, Loose),
        PlanShare = new(@"^\s*berapa(?:kah)?\s+(?:peratus(?:an)?|markah|banyak|wajaran|pemberat(?:an)?)\s+(?:(?:untuk|bagi)\s+)?" + Thing + End + "|^\\s*" + Thing + @"\s+(?:(?:bernilai|menyumbang|dikira|bawa|membawa|ada)\s+)?berapa\s+(?:peratus|markah|persen)" + End, Loose),
        PlanIn = new(@"^\s*(?:(?:kuliah|kelas|topik|tutorial)\s+)?minggu\s+(?:ke\s*-?\s*)?(?<n>\d{1,2})(?<c>\s+(?:untuk\s+|bagi\s+|kursus\s+)*[a-z]{2,4}\s?\d{3,4})?\s+(?:(?:kita\s+|akan\s+)*(?:belajar|ajar|mengajar)|pasal|tentang|topik(?:nya)?|ada|buat)\s+(?:topik\s+)?apa" + End + @"|^\s*apa(?:kah)?\s+(?:yang\s+(?:diajar|dipelajari|ada)|topik|kandungan)\s+(?:(?:pada|dalam|untuk|bagi)\s+)?minggu\s+(?:ke\s*-?\s*)?(?<n>\d{1,2})(?<c>\s+(?:untuk\s+|bagi\s+|kursus\s+)*[a-z]{2,4}\s?\d{3,4})?" + End, Loose),
        PlanLate = new(@"\b(?:lewat|lambat)\b(?=.*(?:penalti|tolak|potong|denda|markah))|(?:penalti|tolak|potong|denda|markah)\b.*\b(?:lewat|lambat)\b", Loose),
        LateBy = new(@"\b(?<n>\d{1,2}|satu|dua|tiga|empat|lima|enam|tujuh)\s+hari\b", Loose), Code = new(@"\b[a-z]{2,4}\s?\d{3,4}\b", Loose), Joins = new(@"\s+(?:untuk|bagi|dalam|kursus|subjek)(?=\s)", Loose);

    private static readonly Regex AllShare = new(@"^\s*berapa(?:kah)?\s+(?:jumlah\s+)?(?:peratus(?:an)?|markah)\s+(?:(?:untuk|bagi)\s+)?(?:semua|kesemua|kedua-dua|jumlah)\s+(?<k>ujian|kuiz|tugasan|projek|laporan\s+makmal)" + End, Loose);

    /// <summary>A question in Malay about a course plan, put into the words its reader knows: "Minggu ke berapa Ujian 1 ABC123?" is "which week is test 1 ABC123?". Null when it is no such question.</summary>
    public static string? PlanQuestion(string message)
    {
        if (message.Length > 140 || message.Contains('\n') || message.Any(SearchTerms.IsCjk)) return null;
        string Of(Match m) => InEnglish(Joins.Replace(m.Groups["t"].Value.Trim(), string.Empty));
        // "Berapa peratus pembentangan dan bila?": two things in one sentence
        if (Regex.Match(message, @"^(?<a>.{6,80}?)\s+dan\s+(?<b>bila(?:kah)?|minggu\s+(?:ke\s*-?\s*)?berapa|berapa\s+(?:peratus|markah)|berapa(?:kah)?\s+peratus)(?:nya|annya)?(?:\s+(?:ia|itu|tu|pula))?\s*[?.]*\s*$", Loose) is { Success: true } both && PlanQuestion(both.Groups["a"].Value) is { } first)
            return first.TrimEnd('?') + (both.Groups["b"].Value.StartsWith("bila", StringComparison.OrdinalIgnoreCase) ? " and when is it?" : both.Groups["b"].Value.StartsWith("minggu", StringComparison.OrdinalIgnoreCase) ? " and which week is it?" : " and how much is it worth?");
        if (PlanWeek.Match(message) is { Success: true } week) return $"which week is {Of(week)}?";
        if (PlanCovers.Match(message) is { Success: true } covers) return $"what does {Of(covers)} cover?";
        if (AllShare.Match(message) is { Success: true } sum) return $"how much are the {InEnglish(sum.Groups["k"].Value)}s worth together?";
        if (PlanShare.Match(message) is { Success: true } share) return $"how much is {Of(share)} worth?";
        if (PlanWhen.Match(message) is { Success: true } when) return $"when is {Of(when)}?";
        if (PlanIn.Match(message) is { Success: true } inWeek) return $"what is in week {inWeek.Groups["n"].Value} of{(inWeek.Groups["c"].Success ? " " + Code.Match(inWeek.Groups["c"].Value).Value : " the course")}?";
        if (!PlanLate.IsMatch(message)) return null;
        var by = LateBy.Match(message) is { Success: true } days ? days.Groups["n"].Value.ToLowerInvariant() : string.Empty;
        by = by switch { "satu" => "1", "dua" => "2", "tiga" => "3", "empat" => "4", "lima" => "5", "enam" => "6", "tujuh" => "7", _ => by };
        var course = Code.Match(message).Value;
        return (by.Length > 0 ? $"what is the penalty for an assignment handed in {by} days late" : "what is the penalty for late work") + (course.Length > 0 ? " in " + course : string.Empty) + "?";
    }

    private static readonly Regex
        MoreCovers = new(@"^\s*(?:dan\s+|jadi\s+)?(?:(?:ia\s+)?(?:masuk|keluar|merangkumi|meliputi|uji)\s+(?:(?:bab|topik|tajuk|minggu)\s+)*(?:apa|mana)(?:\s+(?:sahaja|saja|je))?|(?:apa|bab\s+(?:apa|mana)|topik\s+(?:apa|mana))(?:kah)?\s+(?:yang\s+)?(?:akan\s+)?(?:diuji|keluar|masuk|dirangkumi|diliputi)|(?:apa(?:kah)?\s+)?skop(?:nya)?(?:\s+apa)?)" + End, Loose),
        MoreShare = new(@"^\s*(?:dan\s+|jadi\s+)?(?:(?:ia\s+)?(?:bernilai|bawa|membawa|menyumbang)\s+)?berapa(?:kah)?\s+(?:peratus(?:nya|annya)?|markah(?:nya)?|persen|wajaran(?:nya)?)" + End, Loose),
        MoreWeek = new(@"^\s*(?:dan\s+|jadi\s+)?(?:(?:pada\s+)?minggu\s+(?:ke\s*-?\s*)?berapa(?:kah)?|bila(?:kah)?(?:\s+(?:itu|tu|tarikhnya))?)" + End, Loose),
        MoreThatWeek = new(@"^\s*(?:dan\s+|jadi\s+)?(?:apa\s+lagi\s+(?:(?:pada|dalam)\s+)?minggu\s+(?:itu|tu|sama)|minggu\s+(?:itu|tu)\s+(?:ada|belajar|buat)\s+apa(?:\s+lagi)?)" + End, Loose),
        MoreOf = new(@"^\s*(?:(?:dan|kalau|bagaimana\s+dengan|macam\s+mana\s+dengan)\s+)*" + Thing + @"(?:\s+(?:pula|pulak|pun))?" + End, Loose);

    /// <summary>A short question right after an answer from a plan, in the words <see cref="PlanTable.Next"/> knows: "berapa peratus?", "Kuiz 1 pula?". Null for anything else.</summary>
    public static string? PlanMore(string message) => message.Length > 48 || message.Any(SearchTerms.IsCjk) ? null
        : MoreCovers.IsMatch(message) ? "what does it cover?" : MoreShare.IsMatch(message) ? "how much is it worth?" : MoreWeek.IsMatch(message) ? "which week is it?" : MoreThatWeek.IsMatch(message) ? "what else is in that week?"
        : MoreOf.Match(message) is { Success: true } of ? $"what about {InEnglish(of.Groups["t"].Value.Trim())}?" : null;

    /// <summary>The Malay name of a kind of thing as it stands there: "mesyuarat kumpulan" of an entry called "Group meeting".</summary>
    public static string AsNamed(string message, IReadOnlyCollection<string> known) => !HasThing.IsMatch(message) || known.Any(k => HasThing.IsMatch(k)) || !known.Any(k => HasThingEn.IsMatch(k)) ? message : InEnglish(message);

    private static readonly Regex HourAtEnd = new(@"(?<=\S)\s+(?:pada\s+)?(?:pukul|jam)\s+\d{1,2}(?:[.:]\d{2})?(?:\s+(?:pagi|petang|malam|tengah\s+hari))?\s*$|^\s*(?:pada\s+)?(?:pukul|jam)\s+\d{1,2}(?:[.:]\d{2})?(?:\s+(?:pagi|petang|malam|tengah\s+hari))?\s+(?=\S)", Loose);

    /// <summary>"Jumpa penyelia jam 3", "jam 7 mesyuarat kumpulan": the hour is no part of the name (12-29).</summary>
    public static string WithoutHour(string name) => HourAtEnd.Replace(name, string.Empty).Trim();

    /// <summary>The words the student used for a new thing that was read in English: "mesyuarat kumpulan" of a "group meeting" (12-29). Null when nothing that was typed means it.</summary>
    public static string? InOwnWords(string title, string typed)
    {
        if (title.Trim() is not { Length: > 2 } name || HasThing.IsMatch(name) || !HasThing.IsMatch(typed)) return null;
        var words = Regex.Matches(typed, @"\S+").Select(m => m.Value.Trim(',', '.', '?', '!', ';', ':')).Where(w => w.Length > 0).ToList();
        for (var n = Math.Min(6, words.Count); n > 0; n--)
            for (var i = 0; i + n <= words.Count; i++)
                if (string.Join(' ', words.Skip(i).Take(n)) is var own && HasThing.IsMatch(own) && InEnglish(own).Equals(name, StringComparison.OrdinalIgnoreCase)) return own;
        return null;
    }

    public static string Plainly(string message, IReadOnlyCollection<string>? known = null)
    {
        // "bila Ujian 1" with "ABC123 Test 1" in the calendar: the name as the calendar has it
        var plain = Put(message);
        return ReferenceEquals(plain, message) || plain == message || known is null || known.Any(k => HasThing.IsMatch(k)) || !known.Any(k => HasThingEn.IsMatch(k)) ? plain : InEnglish(plain);
    }

    private static string Put(string message)
    {
        if (message.Length > 120 || message.Contains('\n') || message.Any(SearchTerms.IsCjk) || !Known.IsMatch(message)) return message;
        if (Shows.Match(message) is { Success: true } shows) return $"{(shows.Groups["d"].Success ? shows.Groups["d"].Value.Trim() : "hari ini")} ada apa";
        if (MovesIt.Match(message) is { Success: true } it) return "change it to " + English(it.Groups["w"].Value);
        if (Moves.Match(message) is { Success: true } moves) return $"move {moves.Groups["x"].Value.Trim()} to {English(moves.Groups["w"].Value)}";
        if (Cancels.Match(message) is { Success: true } off) return "cancel " + English(off.Groups["x"].Value);
        if (When.Match(message) is { Success: true } when && !Regex.IsMatch(when.Groups["x"].Value, @"^(?:nak|hendak|boleh|perlu|patut|kita|saya|awak)\b", Loose))
            return $"{(when.Groups["q"].Value.ToLowerInvariant() is var q && q.StartsWith("di", StringComparison.Ordinal) ? "where" : q.StartsWith("pukul", StringComparison.Ordinal) ? "what time" : "when")} is my {when.Groups["x"].Value.Trim()}?";
        return Has.Replace(On.Replace(message, string.Empty), string.Empty);
    }

    private static string English(string when)
    {
        when = Clock.Replace(when.Trim(), m =>
        {
            var hour = int.Parse(m.Groups["h"].Value, System.Globalization.CultureInfo.InvariantCulture);
            var half = m.Groups["p"].Value.ToLowerInvariant();
            return m.Groups["h"].Value + (m.Groups["m"].Success ? ":" + m.Groups["m"].Value : string.Empty)
                + (half.Length == 0 ? string.Empty : half == "pagi" ? "am" : half.StartsWith("tengah", StringComparison.Ordinal) ? hour is 11 ? "am" : "pm" : "pm");
        });
        foreach (var (from, to) in Days) when = from.Replace(when, to);
        return when;
    }
}
