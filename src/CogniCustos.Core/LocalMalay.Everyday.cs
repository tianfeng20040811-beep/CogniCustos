using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-25: the everyday Malay of a chat, 39 made-up sentences of which 20 were not understood: "tangguhkan mesyuarat kumpulan satu jam", "laporan makmal 3 dah siap", "Selasa pula?", "ada masa lapang tak hari Khamis",
/// "esok hujan tak?", "macam mana nak tukar bahasa?". The short spellings are written out, and a whole sentence of a form listed here is put into the words the rules read. The names of the student's things stay in
/// Malay, the answer is in Malay, and what no form fits goes on as it was typed. The words were looked up in the dictionary of Dewan Bahasa dan Pustaka; no person has proofread them.
/// </summary>
internal static partial class LocalMalay
{
    private const string Weekday = "isnin|selasa|rabu|khamis|jumaat|sabtu|ahad", Months = "januari|februari|mac|april|mei|jun|julai|ogos|september|oktober|november|disember",
        Part = @"pagi|tengah\s?hari|petang|malam",
        DayWord = @"(?:(?<!\bmakan\s+)(?:" + Part + @")\s+)?(?:hari\s+ini|esok|lusa|tulat|(?:hari\s+)?(?:" + Weekday + @")(?:\s+(?:minggu\s+)?(?:ini|depan|hadapan))?)(?:\s+(?:" + Part + @"))?|(?:" + Part + @")\s+ini|hujung\s+minggu(?:\s+(?:ini|depan))?|(?:minggu|bulan)\s+(?:ini|depan|hadapan)|\d{1,2}\s+(?:" + Months + ")",
        Number = @"\d{1,3}|setengah|separuh|satu|dua|tiga|empat|lima|enam|tujuh|lapan|sembilan|sepuluh|sebelas|lima\s+belas|dua\s+puluh|tiga\s+puluh|empat\s+puluh\s+lima",
        Length = @"(?:(?<n>" + Number + @")\s*(?<u>jam|minit|hari|minggu)|(?<u1>sejam|sehari|seminggu))(?<half>\s+setengah)?",
        Ask = @"\s*(?:ya|ye|eh|kan)?\s*\?*\s*$", Mine = @"(?:\s+(?:saya|aku|kita|kami))?";

    private static readonly (Regex From, string To)[] Tidying =
    [
        (new(@"\b(?:pkl|kul|kol|pkul)\b\.?(?=\s*\d)", Loose), "pukul"), (new(@"\b(?:ptg|ptng)\b\.?", Loose), "petang"), (new(@"\bmlm\b\.?", Loose), "malam"), (new(@"(?<=\d\s*)pg\b\.?", Loose), " pagi"), (new(@"\b(?:tgh\s*hari|tghari|tengahari)\b", Loose), "tengah hari"),
        (new(@"\b(?:harini|arini|ari\s+ni)\b", Loose), "hari ini"), (new(@"\b(hari|pagi|petang|malam|tengah\s+hari|minggu|bulan|" + Weekday + @")\s+ni\b", Loose), "$1 ini"), (new(@"\b(minggu|mggu|bulan|" + Weekday + @")\s+dpn\b", Loose), "$1 depan"), (new(@"\bmggu\b", Loose), "minggu"),
        (new(@"\b(?:esk|bsok|besok)\b", Loose), "esok"), (new(@"\bbile\b", Loose), "bila"), (new(@"\bsy\b", Loose), "saya"), (new(@"\bdgn\b", Loose), "dengan"), (new(@"\b(?:utk|tuk)\b", Loose), "untuk"), (new(@"\b(?:mcm\s*mana|camne|camana|macammana|mcmmana|guane)\b", Loose), "macam mana"),
        (new(@"\bx(?=\s+(?:jadi|ada|dapat|boleh|sempat|pergi|siap)\b)", Loose), "tak"), (new(@"\b(?:dh|sdh)\b", Loose), "dah"), (new(@"\b(\d{1,2})\s*(?:hb|haribulan)\b\.?(?=\s+(?:" + Months + "))", Loose), "$1"),
        // "pukul tiga", "jam dua setengah petang"
        (new(@"\b(pukul|jam)\s+satu\b", Loose), "$1 1"), (new(@"\b(pukul|jam)\s+dua\s+belas\b", Loose), "$1 12"), (new(@"\b(pukul|jam)\s+dua\b", Loose), "$1 2"), (new(@"\b(pukul|jam)\s+tiga\b", Loose), "$1 3"), (new(@"\b(pukul|jam)\s+empat\b", Loose), "$1 4"), (new(@"\b(pukul|jam)\s+lima\b", Loose), "$1 5"),
        (new(@"\b(pukul|jam)\s+enam\b", Loose), "$1 6"), (new(@"\b(pukul|jam)\s+tujuh\b", Loose), "$1 7"), (new(@"\b(pukul|jam)\s+lapan\b", Loose), "$1 8"), (new(@"\b(pukul|jam)\s+sembilan\b", Loose), "$1 9"), (new(@"\b(pukul|jam)\s+sepuluh\b", Loose), "$1 10"), (new(@"\b(pukul|jam)\s+sebelas\b", Loose), "$1 11"),
        (new(@"\b((?:pukul|jam)\s+\d{1,2})\s+setengah\b", Loose), "$1:30"), (new(@"\b((?:pukul|jam)\s+\d{1,2})\s+suku\b", Loose), "$1:15"),
        // "malam Khamis pukul 9", "pukul 9 malam ini": the half of the day goes to the hour
        (new(@"(?<!\bmakan\s+)\b(?<p>" + Part + @")\s+(?<d>(?:hari\s+)?(?:" + Weekday + @"|esok|lusa)|ini)\s+(?<h>(?:pukul|jam)\s+\d{1,2}(?:[:.]\d{2})?)(?!\s*(?:" + Part + "))", Loose), "${d} ${h} ${p}"), (new(@"(?<=\b(?:pukul|jam)\s+\d{1,2}(?:[:.]\d{2})?\s+)(?<p>" + Part + @")\s+ini\b", Loose), "${p} hari ini"),
        (new(@"(?<!hari\s+|pagi\s+|petang\s+|malam\s+|minggu\s+|bulan\s+|" + "(?:" + Weekday + @")\s+)\bini(?=\s+(?:pukul|jam)\s+\d{1,2}(?:[:.]\d{2})?\s+(?:" + Part + "))", Loose), "hari ini"),
        // the words around a day and an hour that belong to neither
        (new(@"\b(?:pada|dari|daripada|mulai?)\s+(?=(?:hari\s+)?(?:" + Weekday + @")\b|esok\b|lusa\b|(?:pukul|jam)\s+\d|\d{1,2}\s+(?:" + Months + @")\b)", Loose), ""), (new(@"\bhari\s+(?=(?:" + Weekday + @")\b)", Loose), ""),
        (new(@"\b(?:setiap|tiap-tiap|tiap)\s+isnin\b", Loose), "every Monday"), (new(@"\b(?:setiap|tiap-tiap|tiap)\s+selasa\b", Loose), "every Tuesday"), (new(@"\b(?:setiap|tiap-tiap|tiap)\s+rabu\b", Loose), "every Wednesday"), (new(@"\b(?:setiap|tiap-tiap|tiap)\s+khamis\b", Loose), "every Thursday"),
        (new(@"\b(?:setiap|tiap-tiap|tiap)\s+jumaat\b", Loose), "every Friday"), (new(@"\b(?:setiap|tiap-tiap|tiap)\s+sabtu\b", Loose), "every Saturday"), (new(@"\b(?:setiap|tiap-tiap|tiap)\s+ahad\b", Loose), "every Sunday"),
    ];

    private static readonly Regex
        Calls = new(@"^\s*(?:(?:hai|hi|helo|hello|salam|assalamualaikum|ok(?:ay)?|okey|eh|weh|wei|hmm+|so|jadi|dan|habis\s+tu|lepas\s+tu|oh)\b[,!.\s]+)+(?=\S)", Loose),
        ThanksEnd = new(@"(?<=\S)[\s,.!]*\b(?:terima\s+kasih|trima\s+kasih|tq|tqvm)(?:\s+(?:ya|ye|banyak(?:-banyak)?|sangat))*[\s.!]*$", Loose),
        OwnFront = new(@"^\s*(?:(?:saya|aku|kita|kami)\s+(?:ada|nak|hendak|mahu|perlu|kena|akan)|nak|kena)\s+(?!(?:tahu|tanya|tukar|ubah|alih|batal|padam|berapa|apa|bila)\b)(?=\S)", Loose),
        AdayHas = new(@"(?<=^\s*(?:" + DayWord + @"|\S+)\s+(?:saya\s+|kita\s+|kami\s+)?)ada\s+(?=.*\b(?:pukul|jam)\s+\d)", Loose),
        ByDay = new(@"\b(?:sebelum|selewat-lewatnya|paling\s+lewat|menjelang)\s+(?=(?:hari\s+)?(?:" + Weekday + @"|esok|lusa)\b|\d{1,2}\s+(?:" + Months + @")\b)", Loose),
        DueWord = new(@"(?<=\S)\s+(?:(?:yang\s+)?(?:perlu|kena|mesti|harus|wajib)\s+(?:di)?hantar|tarikh\s+akhir(?:nya)?|due(?:\s+date)?)\s+(?:pada\s+|by\s+|sebelum\s+|selewat-lewatnya\s+)?(?=(?:" + DayWord + @")\s*[.!]*\s*$)", Loose),
        AtPlace = new(@"\bdi\s+(?=(?:bilik|dewan|makmal|perpustakaan|kafe|kafeteria|kantin|pejabat|blok|fakulti|pusat|padang|gelanggang|stadium|klinik|hospital|studio|surau|masjid|gim|asrama|desasiswa|restoran|kedai|zoom|teams|google\s+meet|webex|dk|bk)\b)", Loose),
        For = new(@"\bselama\s+" + Length, Loose),
        ItIs = new(@"^(?:ia|itu|yang\s+itu|yang\s+tadi|yang\s+ini)?$", Loose);

    private static readonly Regex
        TimeNow = new(@"^\s*(?:sekarang\s+(?:ini\s+)?(?:dah\s+)?(?:pukul|jam)\s+berapa|(?:dah\s+)?(?:pukul|jam)\s+berapa(?:\s+(?:sekarang|dah))?)" + Ask, Loose),
        DayNow = new(@"^\s*(?:hari\s+ini\s+(?:hari\s+apa|berapa\s*(?:hb|haribulan)|tarikh\s+(?:apa|berapa))|(?:apa(?:kah)?\s+|berapa(?:kah)?\s+)?tarikh\s+hari\s+ini(?:\s+(?:apa|berapa))?)" + Ask, Loose),
        Sky = new(@"\b(?:hujan|cuaca|jerebu|ribut|panas\s+terik)\b", Loose), SkyAsk = new(@"\?\s*$|\b(?:tak|ke|kah|adakah|macam\s+mana|bagaimana|apa|akan)\b", Loose), SkyNot = new(@"\b(?:kalau|jika|sebab|kerana|walaupun|tapi|nota|bab|topik|kitaran|asid)\b", Loose),
        Undoes = new(@"^\s*(?:buat\s+asal|undur(?:kan)?|batalkan\s+(?:perubahan(?:\s+(?:itu|tu|tadi))?|(?:yang\s+)?tadi)|kembalikan(?:\s+(?:semula|yang\s+tadi|macam\s+tadi))?)[\s.!]*$", Loose),
        DueAsk = new(@"^\s*(?:(?:apa(?:kah)?|tugasan\s+apa|kerja\s+apa)(?:\s+(?:tugasan|kerja|benda))?(?:\s+(?:saya|kita))?\s+(?:yang\s+)?(?:perlu|kena|mesti|harus|belum)\s+(?:saya\s+)?(?:di)?(?:hantar|buat|siap(?:kan)?)|(?:saya\s+)?ada(?:kah)?\s+(?:apa-apa\s+)?(?:tugasan|kerja|tarikh\s+akhir)(?:\s+(?:yang\s+)?(?:perlu|kena|mesti|belum)\s+(?:di)?(?:hantar|buat|siap(?:kan)?)|\s+tertunggak)?(?:\s+tak)?|(?:apa(?:kah)?|tunjuk(?:kan)?|senarai(?:kan)?)\s+(?:semua\s+)?tugasan(?:\s+saya)?)(?:\s+(?:untuk\s+)?(?<d>" + DayWord + @"))?(?:\s+(?:tak|ke))?" + Ask, Loose),
        LeftAsk = new(@"^\s*(?:(?:apa|tinggal\s+apa)(?:\s+lagi)?\s+(?:yang\s+)?(?:belum\s+(?:siap|dihantar|hantar|buat)|tinggal)|(?:tinggal\s+)?apa\s+lagi)" + Ask, Loose),
        DoneA = new(@"^\s*(?:saya\s+|aku\s+)?(?:dah|sudah|telah)\s+(?:siap(?:kan)?|hantar|habis(?:kan)?|selesai(?:kan)?|buat)\s+(?<x>[^?\n]{2,48}?)(?:\s+(?:semalam|tadi|hari\s+ini|dah))?[\s.!]*$", Loose),
        DoneB = new(@"^\s*(?<x>[^?\n]{2,48}?)\s+(?:saya\s+)?(?:dah|sudah|telah)\s+(?:saya\s+)?(?:siap|(?:di)?hantar|selesai|habis)(?:\s+(?:semalam|tadi|hari\s+ini))?[\s.!]*$", Loose),
        DoneC = new(@"^\s*(?:tolong\s+)?tanda(?:kan)?\s+(?<x>[^?\n]{0,48}?)\s*(?:sebagai\s+)?(?:dah\s+)?(?:siap|selesai)[\s.!]*$", Loose),
        DoneIt = new(@"^\s*(?:(?:yang\s+)?(?:itu|tu|ini)\s+)?(?:saya\s+)?(?:dah|sudah)\s+(?:siap|hantar|selesai|habis)(?:\s+(?:dah|semua))?[\s.!]*$", Loose),
        DoneNth = new(@"^\s*yang\s+(?<n>pertama|kedua|ketiga|terakhir)\s+(?:dah|sudah)\s+(?:siap|hantar|dihantar|selesai|habis)[\s.!]*$", Loose),
        Later = new(Please + @"(?:tangguh|lewat|lambat|anjak|undur|tunda)(?:kan)?\s+(?:(?<x>[^?\n]{2,40}?)\s+)?(?:selama\s+)?" + Length + @"(?:\s+(?:lagi|ke\s+belakang))?" + Ask, Loose),
        Sooner = new(Please + @"(?:awal|cepat)(?:kan)?\s+(?:(?<x>[^?\n]{2,40}?)\s+)?(?:selama\s+)?" + Length + @"(?:\s+(?:lagi|ke\s+hadapan))?" + Ask, Loose),
        Before = new(@"^\s*(?:tolong\s+)?ingat(?:kan)?\s+(?:saya|aku)?\s*" + Length + @"\s+sebelum\s+(?<x>[^?\n]{2,48}?)[\s.!]*$", Loose),
        Remind = new(@"^\s*(?:tolong\s+|boleh\s+)?ingat(?:kan)?\s+(?:saya|aku)\s+(?:untuk\s+|supaya\s+|tentang\s+|pasal\s+)?(?=\S)", Loose),
        DayToo = new(@"^\s*(?:(?:kalau|macam\s+mana\s+dengan|bagaimana\s+dengan)\s+)?(?<d>" + DayWord + @")(?:\s+(?:pula|pulak|macam\s+mana|bagaimana|ada\s+apa))?" + Ask, Loose),
        ThingToo = new(@"^\s*(?:(?:macam\s+mana|bagaimana)\s+dengan\s+(?<x>[^?\n]{2,40}?)|(?<x>[^?\n]{2,40}?)\s+(?:pula|pulak))" + Ask, Loose),
        FreeThen = new(@"^\s*(?<d>" + DayWord + @")\s+(?:saya\s+|kita\s+)?(?:(?:ada\s+)?(?:masa|waktu)\s+)?(?:lapang|free|kosong|sibuk)(?:\s+(?:tak|ke))?" + Ask, Loose),
        WhereIt = new(@"^\s*(?:di|kat)\s?mana(?:\s+(?:itu|tu))?" + Ask, Loose), WhenIt = new(@"^\s*bila(?:kah)?(?:\s+(?:itu|tu))?" + Ask, Loose), LongIt = new(@"^\s*berapa\s+lama(?:kah)?(?:\s+(?:itu|tu))?" + Ask, Loose),
        FreeOn = new(@"^\s*(?:(?:saya\s+)?ada(?:kah)?\s+(?:saya\s+)?(?:masa|waktu)\s+(?:lapang|kosong|free)|(?:saya\s+)?(?:lapang|free|kosong))(?:\s+(?:tak|ke|kah))?\s+(?:pada\s+)?(?<d>" + DayWord + @")(?:\s+(?:tak|ke))?" + Ask, Loose),
        FreeWhen = new(@"^\s*(?:bila(?:kah)?|hari\s+(?:apa|mana)|masa\s+bila)\s+(?:saya|kita)\s+(?:ada\s+masa\s+)?(?:lapang|free|kosong)(?:\s+(?<d>" + DayWord + "))?" + Ask, Loose),
        AnyOn = new(@"^\s*(?:(?<d>" + DayWord + @")\s+)?(?:saya\s+)?ada(?:kah)?\s+(?:saya\s+ada\s+)?(?<k>kelas|kuiz|ujian|peperiksaan|mesyuarat|temu\s+janji|acara)(?:\s+(?:tak|ke))?(?:\s+(?<d>" + DayWord + @"))?(?:\s+(?:tak|ke))?" + Ask, Loose),
        OfThing = new(@"^\s*(?<x>[^?\n]{2,40}?)" + Mine + @"\s+(?:(?:itu|tu)\s+)?(?:(?:di|akan)\w+\s+)?(?:pada\s+)?(?<q>pukul\s+berapa|jam\s+berapa|bila|hari\s+apa|di\s?mana|kat\s?mana|berapa\s+lama)" + Ask, Loose),
        LongIs = new(@"^\s*berapa\s+lama(?:kah)?\s+(?<x>[^?\n]{2,40}?)" + Mine + Ask, Loose),
        DaysTo = new(@"^\s*(?:tinggal\s+)?berapa\s+hari\s+(?:lagi|tinggal)\s*(?:sebelum|hingga|sehingga|sampai|nak\s+ke|untuk|ke|menjelang)?\s*(?<x>[^?\n]{2,40}?)" + Mine + Ask, Loose),
        IsOn = new(@"^\s*(?:betul(?:kah|\s+ke)?|adakah)\s+(?<x>[^?\n]{2,40}?)\s+(?:pada\s+)?(?<d>" + DayWord + ")" + Ask, Loose),
        Moved = new(@"^\s*(?<x>[^?\n]{2,40}?)\s+(?:(?:telah|dah|sudah|akan)\s+)?(?:di(?:tukar|ubah|alih|anjak|pindah|tangguh|awal)(?:kan)?|jadi)\s+(?:ke|kepada|pada)\s+(?<w>[^?\n]{2,40}?)[\s.!]*$", Loose),
        OffIt = new(@"^\s*(?<x>[^?\n]{2,40}?)\s+(?:(?:telah|dah|sudah)\s+)?(?:dibatalkan|tak\s+jadi|batal)[\s.!]*$", Loose),
        TellThem = new(@"^\s*(?:(?:tolong|boleh)\s+)?(?:beritahu|bagitahu|bagi\s*tahu|maklumkan(?:\s+kepada)?|khabarkan(?:\s+kepada)?)\s+(?<who>mereka|semua(?:\s+orang)?|(?:kawan(?:-kawan)?|rakan(?:-rakan)?|ahli|kumpulan)(?:\s+(?:kumpulan|sekumpulan|sekelas|saya|kita))*|(?-i:[A-Z][a-z]+))(?<r>(?:\s+|\s*:\s*)[^?\n]{4,})?[\s.!]*$", Loose),
        AboutIt = new(@"^\s*(?:(?:tentang|pasal|mengenai)\s+)?(?:perkara|perubahan|hal|benda)?\s*(?:itu|tu|ini|tersebut|yang\s+tadi)?\s*$", Loose),
        HowTo = new(@"^\s*(?:macam\s+mana|bagaimana(?:kah)?|cara|apa(?:kah)?\s+cara)\s+(?:(?:saya|kita|nak|hendak|mahu|untuk|cara|boleh)\s+)*(?<x>[^?\n]{3,70}?)" + Ask + @"|^\s*(?:boleh(?:kah)?\s+(?:saya\s+)?|di\s?mana(?:kah)?\s+(?:nak\s+|saya\s+(?:boleh\s+)?)?)(?<x>(?!(?:tukar|ubah|alih|batal|tangguh)\w*\s+(?!bahasa|tema|model))[^?\n]{3,70}?)" + Ask, Loose),
        CanDo = new(@"^\s*(?:apa(?:kah)?\s+(?:yang\s+)?(?:awak|anda|aplikasi\s+ini|program\s+ini|app\s+ini)\s+boleh\s+(?:buat|lakukan|bantu)|apa(?:kah)?\s+(?:yang\s+)?boleh\s+(?:di)?buat\s+(?:oleh\s+|dengan\s+)?(?:awak|anda|aplikasi\s+ini|program\s+ini|app\s+ini))" + Ask, Loose);

    // what a how-to question is about, and the question its page of the guide has; the first that fits
    private static readonly (Regex Of, string Asks)[] Pages =
    [
        (new(@"\bbahasa\b", Loose), "how do I change the language"), (new(@"\b(?:mod|tema)\s+gelap|\btema\b|\bcerahan\b", Loose), "how do I turn on dark mode"), (new(@"\b(?:tulisan|huruf|fon|teks)\b.*\b(?:besar|kecil)|\b(?:besar|kecil)kan\b", Loose), "make the text bigger"),
        (new(@"\bjadual\s+waktu\b", Loose), "how do I import my timetable"), (new(@"\b(?:pelan|rancangan)\s+kursus\b", Loose), "how do I put my course plan into the calendar"), (new(@"\b(?:pelan|jadual)\s+(?:belajar|ulang\s*kaji)\b", Loose), "how do I get a study plan"),
        (new(@"\b(?:eksport|pindah\w*|segerak\w*|masuk\w*)\b.*\b(?:telefon|fon)\b|\bfail\s+ics\b", Loose), "how do I export my calendar to my phone"), (new(@"\bkomputer\s+(?:lain|baharu|baru)\b", Loose), "how do I move to another computer"),
        (new(@"\b(?:import|muat\s+naik|tambah|masuk\w*)\b.*\b(?:nota|bahan|slaid|kuliah|fail|dokumen|pdf)\b", Loose), "how do I import materials"), (new(@"\bpeta\s+minda\b", Loose), "how do I make a mind map"), (new(@"\b(?:kad\s+(?:imbas(?:an)?|ingatan|pantas)|flash\s*cards?)\b", Loose), "how do I make flashcards"),
        (new(@"\brakaman\b", Loose), "how do I turn a recording into text"), (new(@"\b(?:mikrofon|suara)\b", Loose), "how do I use voice input"), (new(@"\b(?:kelas|kuliah)\s+(?:dalam\s+talian|online|maya)\b", Loose), "how do I join an online class"),
        (new(@"\b(?:tanda\w*|siap)\b.*\btugasan\b|\btugasan\b.*\b(?:siap|selesai)\b", Loose), "how do I mark a task as done"), (new(@"\b(?:padam|buang)\w*\b.*\btugasan\b", Loose), "how do I delete a task"), (new(@"\b(?:tambah|masuk|buat|cipta|catat)\w*\b.*\btugasan\b", Loose), "how do I add a task"),
        (new(@"\b(?:padam|buang)\w*\b.*\b(?:acara|entri|jadual|temu\s+janji)\b", Loose), "how do I delete an event"), (new(@"\b(?:tambah|masuk|buat|cipta|catat)\w*\b.*\b(?:acara|entri|jadual|temu\s+janji|kalendar)\b", Loose), "how do I add an event"),
        (new(@"\b(?:peringatan|notifikasi|pemberitahuan|ingatkan)\b", Loose), "how do reminders work"), (new(@"\b(?:e-?mel|email|emel)\b", Loose), "how do I read mail"), (new(@"\bportal\b", Loose), "how do I read the portal"), (new(@"\bmodel\b", Loose), "how do I change the model"),
        (new(@"\b(?:tanpa\s+(?:internet|talian|rangkaian)|luar\s+talian|offline)\b", Loose), "does it work offline"), (new(@"\b(?:privasi|data\s+peribadi)\b", Loose), "how is my privacy protected"), (new(@"\bdata\s+saya\b|\bfail\s+saya\b", Loose), "where is my data"),
        (new(@"\b(?:sahkan|pengesahan)\b", Loose), "what is to confirm"), (new(@"\bbuat\s+asal\b|\bundur\b", Loose), "how do I undo what I confirmed"),
    ];

    private static readonly Dictionary<string, string> Numbers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["satu"] = "1", ["dua"] = "2", ["tiga"] = "3", ["empat"] = "4", ["lima"] = "5", ["enam"] = "6", ["tujuh"] = "7", ["lapan"] = "8", ["sembilan"] = "9", ["sepuluh"] = "10", ["sebelas"] = "11", ["lima belas"] = "15", ["dua puluh"] = "20", ["tiga puluh"] = "30", ["empat puluh lima"] = "45",
    };

    /// <summary>The sentence in the words the rules read: a whole sentence of a known form, else with its short spellings written out; null when nothing of it changes or it is not Malay.</summary>
    public static string? Everyday(string message)
    {
        if (message.Length is < 3 or > 160 || message.Contains('\n') || message.TrimStart().StartsWith('/') || message.Any(SearchTerms.IsCjk) || !AnswerLanguage.IsMalaySaid(message) && !Undoes.IsMatch(message)) return null;
        var said = message;
        foreach (var (from, to) in Tidying) said = from.Replace(said, to);
        said = ThanksEnd.Replace(Calls.Replace(said, string.Empty), string.Empty);
        if (Whole(said) is { } whole) return whole;
        if (AsksThing.IsMatch(said)) return said.Trim() == message.Trim() ? null : said.Trim();
        said = DueWord.Replace(said, " due ");
        said = AtPlace.Replace(ByDay.Replace(said, "by "), "at ");
        said = For.Replace(said, m => "for " + Amount(m));
        said = AdayHas.Replace(OwnFront.Replace(said, string.Empty), string.Empty);
        said = Regex.Replace(said, @"\s{2,}", " ").Trim();
        return said == message.Trim() || said.Length < 3 ? null : said;
    }

    private static readonly Regex AsksThing = new(@"\?\s*$|\b(?:apa(?:kah)?|bila(?:kah)?|mana(?:kah)?|siapa(?:kah)?|kenapa|mengapa|berapa(?:kah)?|adakah|bolehkah|macam\s+mana|bagaimana)\b", Loose);

    // "apa ada esok?", "tugas saya apa?" (12-26, the walk in Malay)
    private static readonly Regex
        // 12-29, the questions of the demonstration in Malay: "bila tarikh akhir tugasan saya", "yang mana paling segera", "jadikan dua jam", "kenapa hari itu", "masukkan semuanya ke dalam kalendar", "apa dalam gambar ini", "siapa pensyarah ABC123"
        NextDue = new(@"^\s*(?:bila(?:kah)?|apa(?:kah)?)\s+tarikh\s+akhir(?:nya)?(?:\s+(?:untuk|bagi|semua|tugasan|kerja|tugas|saya|aku|kita|seterusnya|terdekat|yang|paling|dekat|hampir))*" + Ask, Loose),
        DueOf = new(@"^\s*(?:bila(?:kah)?|apa(?:kah)?)\s+tarikh\s+(?:akhir|hantar)(?:nya)?\s+(?:(?:untuk|bagi)\s+)?(?<x>(?:tugasan|laporan(?:\s+makmal)?|projek(?:\s+(?:ber)?kumpulan)?|kerja\s+rumah)(?:\s+\d{1,2})?)(?:\s+(?:(?:untuk|bagi|kursus)\s+)?(?<c>[a-z]{2,4}\s?\d{3,4}))?(?:\s+(?:saya|kita))?" + Ask, Loose),
        Sums = new(@"^\s*(?:(?:tolong|sila|boleh(?:kah)?(?:\s+(?:awak|anda))?)\s+)?(?:buat|tulis|beri|bagi|sediakan)(?:kan)?\s+(?:saya\s+)?(?:(?:satu|sebuah)\s+)?(?:ringkasan|rumusan)\s+(?:ringkas\s+)?(?:tentang|mengenai|pasal|bagi|untuk|daripada)\s+(?<x>[^?\n]{3,60}?)[\s.!?]*$|^\s*(?:(?:tolong|sila|boleh(?:kah)?(?:\s+(?:awak|anda))?)\s+)?(?:ringkas|rumus)kan\s+(?<x>[^?\n]{3,60}?)[\s.!?]*$", Loose),
        Urgent = new(@"^\s*(?:(?:yang|tugasan|tugas|kerja)\s+)*mana(?:kah)?\s+(?:satu\s+)?(?:yang\s+)?paling\s+(?:segera|mendesak|penting|dekat|hampir|awal|urgent)" + Ask + @"|^\s*apa(?:kah)?\s+(?:yang\s+)?paling\s+(?:segera|mendesak|dekat|hampir|urgent)" + Ask, Loose),
        LongFor = new(Please + @"(?:jadikan|buat|panjangkan)(?:\s+(?:ia|itu|tu))?(?:\s+(?:selama|kepada|jadi|sehingga))?\s+" + Length + Ask, Loose),
        HowAdd = new(@"^\s*(?:macam\s*mana|bagaimana(?:kah)?)(?:\s+(?:cara(?:nya)?|nak|hendak|untuk|saya|aku|kita|boleh))*\s+(?:menambah|tambah|masuk|letak)(?:kan)?\s+(?:satu\s+)?(?<x>tarikh\s+(?:akhir|hantar)|tugas(?:an)?|entri(?:\s+kalendar)?|acara)" + Ask, Loose),
        WhyDay = new(@"^\s*(?:kenapa|mengapa)(?:kah)?\s+(?:(?:pada|pilih)\s+)?(?:(?:hari|tarikh|masa|waktu)\s+(?:itu|tu|tersebut)|(?:hari\s+)?(?:isnin|selasa|rabu|khamis|jumaat|sabtu|ahad|esok|lusa))" + Ask + @"|^\s*macam\s+mana\s+(?:awak\s+|anda\s+)?(?:kira|dapat(?:kan)?)\s+tarikh(?:\s+(?:itu|tu))?" + Ask, Loose),
        AllIn = new(Please + @"(?:masuk|tambah|simpan|catat|letak)(?:kan)?\s+(?:(?<all>(?:ke)?semua(?:nya)?|kedua-dua(?:nya)?|dua-dua(?:nya)?)|ini|itu)(?:\s+(?:acara|perkara|tarikh))?(?:\s+(?:ini|itu|tadi))?(?:\s+(?:ke\s+dalam|dalam|ke|pada)\s+(?:kalendar|jadual|takwim)(?:\s+(?:saya|aku))?)?" + Ask, Loose),
        InPicture = new(@"^\s*apa(?:kah)?\s+(?:(?:yang\s+)?(?:ada|tertulis|ditulis|terdapat)\s+)?(?:(?:isi|kandungan)\s+)?(?:(?:di\s+)?dalam\s+|pada\s+|di\s+)?(?:gambar|foto|imej|poster|tangkapan\s+skrin|notis)(?:\s+(?:ini|itu|tu|ni))?" + Ask, Loose),
        Teacher = new(@"^\s*siapa(?:kah)?\s+(?:(?:yang\s+)?(?:akan\s+)?(?:meng)?ajar(?:kan)?|(?:nama\s+)?(?:pensyarah|guru|cikgu|tutor))(?:\s+(?:untuk|bagi|kursus|subjek|kelas|kita|saya|ini|itu))*(?:\s+(?<c>[a-z]{2,4}\s?\d{3,4}[a-z]?))?" + Ask, Loose),
        WhatOn = new(@"^\s*(?:apa(?:kah)?\s+(?:(?:yang|saja|je|saya|aku|kita)\s+)*ada|ada\s+apa(?:\s+(?:saja|je))?|apa\s+(?:program|acara|aktiviti|plan)(?:\s+(?:saya|aku|kita))?)\s+(?:(?:pada|untuk|dalam)\s+)?(?<d>(?:hari\s+)?" + DayWord + @"(?:\s+(?:ini|ni|depan))?)(?:\s+nanti)?\s*[?.!]*\s*$", Loose),
        MyTasks = new(@"^\s*(?:apa(?:kah)?\s+)?(?:(?:saja|je)\s+)?(?:tugas(?:an)?|kerja)\s+(?:(?:saya|aku|apa|yang|belum|siap|tinggal|lagi|saja|je|perlu|kena|dibuat|buat|disiapkan|selesai|ada)\b\s*)+[?.!]*\s*$", Loose);

    /// <summary>The sentence in English when all of it is of a form listed here: the program knows it, and no model reads it (12-29: a model made "Hari ini hari apa?" into "What is on today?").</summary>
    public static string? KnownForm(string message)
    {
        if (message.Length is < 3 or > 160 || message.Contains('\n') || message.TrimStart().StartsWith('/') || message.Any(SearchTerms.IsCjk) || !AnswerLanguage.IsMalaySaid(message) && !Undoes.IsMatch(message) && !LongFor.IsMatch(message)) return null;
        var said = message;
        foreach (var (from, to) in Tidying) said = from.Replace(said, to);
        return Whole(ThanksEnd.Replace(Calls.Replace(said, string.Empty), string.Empty));
    }

    private static string? Whole(string said)
    {
        if (TimeNow.IsMatch(said)) return "what time is it now?";
        if (DayNow.IsMatch(said)) return "what day is it today?";
        if (said.Length <= 60 && Sky.IsMatch(said) && SkyAsk.IsMatch(said) && !SkyNot.IsMatch(said))
            return $"will it rain {(Regex.Match(said, DayWord, Loose) is { Success: true } on ? Spoken(on.Value) : "today")}?";
        if (Undoes.IsMatch(said)) return "undo";
        if (WhereIt.IsMatch(said)) return "where is it?";
        if (WhenIt.IsMatch(said)) return "when is it?";
        if (LongIt.IsMatch(said)) return "how long is it?";
        if (TellThem.Match(said) is { Success: true } tell)
        {
            var who = tell.Groups["who"].Value.Trim();
            who = who.ToLowerInvariant() switch { "mereka" => "them", "semua" or "semua orang" => "everyone", _ => char.IsUpper(who[0]) && !who.Contains(' ') ? who : who.StartsWith("kawan", StringComparison.OrdinalIgnoreCase) || who.StartsWith("rakan", StringComparison.OrdinalIgnoreCase) && !who.Contains("kumpulan", StringComparison.OrdinalIgnoreCase) ? "my friends" : "my group" };
            var rest = Regex.Replace(tell.Groups["r"].Value.Trim(' ', ':'), @"^(?:bahawa|yang)\s+", string.Empty, Loose);
            return AboutIt.IsMatch(rest) ? $"let {who} know about it" : $"let {who} know: {char.ToUpperInvariant(rest[0])}{rest[1..]}";
        }

        if (CanDo.IsMatch(said)) return "what can you do";
        if (NextDue.IsMatch(said)) return "when is my next deadline?";
        if (Urgent.IsMatch(said)) return "which one is the most urgent?";
        if (DueOf.Match(said) is { Success: true } dueOf) return $"when is the {(dueOf.Groups["c"].Success ? dueOf.Groups["c"].Value.ToUpperInvariant() + " " : string.Empty)}{InEnglish(dueOf.Groups["x"].Value.Trim())} due?";
        if (Sums.Match(said) is { Success: true } sums) return $"summarize {sums.Groups["x"].Value.Trim()}";
        if (LongFor.Match(said) is { Success: true } longer) return "make it " + (longer.Groups["u"].Value.Equals("minggu", StringComparison.OrdinalIgnoreCase) && Amount(longer).Split(' ') is [var weeks, ..] ? $"{(weeks == "2" ? "two" : weeks)} weeks" : Amount(longer));
        if (WhyDay.IsMatch(said)) return "why that day?";
        if (HowAdd.Match(said) is { Success: true } howAdd) return howAdd.Groups["x"].Value.ToLowerInvariant() switch { var x when x.StartsWith("tarikh", StringComparison.Ordinal) => "how do I add a deadline?", var x when x.StartsWith("tugas", StringComparison.Ordinal) => "how do I add a task?", _ => "how do I add a calendar entry?" };
        if (AllIn.Match(said) is { Success: true } allIn) return allIn.Groups["all"].Success ? "add all of them to my calendar" : "add this to my calendar";
        if (InPicture.IsMatch(said)) return "what is in this picture?";
        if (Teacher.Match(said) is { Success: true } teacher) return teacher.Groups["c"].Success ? $"who teaches {teacher.Groups["c"].Value.ToUpperInvariant()}?" : "who teaches this course?";
        if (WhatOn.Match(said) is { Success: true } what) return $"what is on {Spoken(what.Groups["d"].Value)}?";
        if (MyTasks.IsMatch(said) && Regex.IsMatch(said, @"\b(?:apa|belum|tinggal)\b|\?", Loose)) return "what is still to do?";
        if (DueAsk.Match(said) is { Success: true } due) return due.Groups["d"].Success ? $"what is due {Spoken(due.Groups["d"].Value)}?" : "what is due?";
        if (LeftAsk.IsMatch(said)) return "what's left?";
        if (DoneNth.Match(said) is { Success: true } nth) return $"the {nth.Groups["n"].Value.ToLowerInvariant() switch { "pertama" => "first", "kedua" => "second", "ketiga" => "third", _ => "last" }} one is done";
        if (DoneIt.IsMatch(said)) return "mark it as done";
        if (DoneC.Match(said) is { Success: true } mark) return ItIs.IsMatch(mark.Groups["x"].Value.Trim()) ? "mark it as done" : $"mark {mark.Groups["x"].Value.Trim()} as done";
        if ((DoneA.Match(said) is { Success: true } a ? a : DoneB.Match(said)) is { Success: true } done && !AsksThing.IsMatch(said) && !Regex.IsMatch(done.Groups["x"].Value, @"\b(?:belum|tak|tidak|kalau|bila|dan|makan|mandi|tidur)\b", Loose)) return $"mark {done.Groups["x"].Value.Trim()} as done";
        if (Later.Match(said) is { Success: true } later) return $"push {It(later)} back by {Amount(later)}";
        if (Sooner.Match(said) is { Success: true } sooner) return $"bring {It(sooner)} forward by {Amount(sooner)}";
        if (Before.Match(said) is { Success: true } before) return $"remind me {Amount(before)} before {before.Groups["x"].Value.Trim()}";
        if (Remind.Match(said) is { Success: true } remind && said.Length - remind.Length > 3) return "remind me to " + AtPlace.Replace(ByDay.Replace(said[remind.Length..].Trim(), "by "), "at ");
        if (MovesIt.Match(said) is { Success: true } moveIt) return "move it to " + Spoken(moveIt.Groups["w"].Value);
        if (Moves.Match(said) is { Success: true } moves) return $"move {moves.Groups["x"].Value.Trim()} to {Spoken(moves.Groups["w"].Value)}";
        if (FreeThen.Match(said) is { Success: true } then) return $"am I free {Spoken(then.Groups["d"].Value)}?";
        if (FreeOn.Match(said) is { Success: true } free) return $"am I free {Spoken(free.Groups["d"].Value)}?";
        if (FreeWhen.Match(said) is { Success: true } freely) return freely.Groups["d"].Success ? $"when am I free {Spoken(freely.Groups["d"].Value)}?" : "when am I free this week?";
        if (DayToo.Match(said) is { Success: true } day) return $"what about {Spoken(day.Groups["d"].Value)}?";
        if (AnyOn.Match(said) is { Success: true } any && any.Groups["d"].Success)
            return $"do I have any {any.Groups["k"].Value.ToLowerInvariant() switch { "kelas" => "class", "kuiz" => "quiz", "ujian" => "test", "peperiksaan" => "exam", "mesyuarat" => "meeting", "acara" => "event", _ => "appointment" }} {Spoken(any.Groups["d"].Value)}?";
        if (DaysTo.Match(said) is { Success: true } days) return $"how many days until {days.Groups["x"].Value.Trim()}?";
        if (LongIs.Match(said) is { Success: true } lasts) return $"how long is {lasts.Groups["x"].Value.Trim()}?";
        if (IsOn.Match(said) is { Success: true } isOn && !Regex.IsMatch(isOn.Groups["x"].Value, @"^(?:saya|kita|ada)\b", Loose)) return $"is {isOn.Groups["x"].Value.Trim()} on {Spoken(isOn.Groups["d"].Value)}?";
        if (OfThing.Match(said) is { Success: true } of && !Regex.IsMatch(of.Groups["x"].Value, @"^(?:sekarang|hari\s+ini|kelas|dah|" + DayWord + ")$", Loose) && !PlanThing.IsMatch(of.Groups["x"].Value))
            return of.Groups["q"].Value.ToLowerInvariant() is var q && q.EndsWith("lama", StringComparison.Ordinal) ? $"how long is {of.Groups["x"].Value.Trim()}?" : $"{(q.EndsWith("mana", StringComparison.Ordinal) ? "where" : q.EndsWith("berapa", StringComparison.Ordinal) ? "what time" : "when")} is my {of.Groups["x"].Value.Trim()}?";
        if (OffIt.Match(said) is { Success: true } off) return $"the {off.Groups["x"].Value.Trim()} is cancelled";
        if (Moved.Match(said) is { Success: true } moved && !Regex.IsMatch(moved.Groups["x"].Value, @"^(?:beritahu|bagitahu|maklumkan|tolong)\b", Loose)) return $"the {moved.Groups["x"].Value.Trim()} is moved to {Spoken(moved.Groups["w"].Value)}";
        if (HowTo.Match(said) is { Success: true } how) foreach (var (about, asks) in Pages) if (about.IsMatch(how.Groups["x"].Value)) return asks;
        if (ThingToo.Match(said) is { Success: true } too && !PlanThing.IsMatch(too.Groups["x"].Value)) return $"what about {too.Groups["x"].Value.Trim()}?";
        return null;
    }

    // tests and work of a course are asked of its plan (PlanQuestion) first
    private static readonly Regex PlanThing = new(@"\b(?:peperiksaan|ujian|kuiz|tugasan|laporan|pembentangan|projek)\b", Loose);

    private static string It(Match m) => ItIs.IsMatch(m.Groups["x"].Value.Trim()) ? "it" : "the " + m.Groups["x"].Value.Trim();

    private static string Amount(Match m)
    {
        if (m.Groups["u1"].Success) return m.Groups["u1"].Value.ToLowerInvariant() switch { "sejam" => m.Groups["half"].Success ? "1.5 hours" : "1 hour", "sehari" => "1 day", _ => "1 week" };
        var (n, unit) = (Regex.Replace(m.Groups["n"].Value.ToLowerInvariant(), @"\s+", " "), m.Groups["u"].Value.ToLowerInvariant());
        if (n is "setengah" or "separuh") return unit == "jam" ? "30 minutes" : unit == "hari" ? "12 hours" : "1 " + unit;
        n = Numbers.GetValueOrDefault(n, n);
        var one = n == "1" && !m.Groups["half"].Success;
        return (m.Groups["half"].Success ? n + ".5" : n) + " " + unit switch { "jam" => one ? "hour" : "hours", "minit" => one ? "minute" : "minutes", "hari" => one ? "day" : "days", _ => one ? "week" : "weeks" };
    }

    private static readonly (Regex From, string To)[] Spoke =
    [
        (new(@"\bpagi\s+ini\b", Loose), "this morning"), (new(@"\b(?:petang|tengah\s?hari)\s+ini\b", Loose), "this afternoon"), (new(@"\bmalam\s+ini\b", Loose), "tonight"), (new(@"\bhujung\s+minggu\s+depan\b", Loose), "next weekend"), (new(@"\bhujung\s+minggu(?:\s+ini)?\b", Loose), "this weekend"),
        (new(@"\bminggu\s+ini\b", Loose), "this week"), (new(@"\bminggu\s+hadapan\b", Loose), "next week"), (new(@"\bbulan\s+ini\b", Loose), "this month"), (new(@"\bbulan\s+(?:depan|hadapan)\b", Loose), "next month"),
        (new(@"\b(?<p>pagi|petang|malam)\s+(?:hari\s+)?(?<d>esok|lusa|isnin|selasa|rabu|khamis|jumaat|sabtu|ahad)\b", Loose), "${d} ${p}"),
        (new(@"\b(isnin|selasa|rabu|khamis|jumaat|sabtu|ahad)\s+(?:minggu\s+)?(?:depan|hadapan)\b", Loose), "$1 next week"), (new(@"\b(isnin|selasa|rabu|khamis|jumaat|sabtu|ahad)\s+ini\b", Loose), "$1"),
        (new(@"\bjanuari\b", Loose), "January"), (new(@"\bfebruari\b", Loose), "February"), (new(@"(?<=\d\s)mac\b", Loose), "March"), (new(@"\bmei\b", Loose), "May"), (new(@"(?<=\d\s)jun\b", Loose), "June"), (new(@"\bjulai\b", Loose), "July"), (new(@"\bogos\b", Loose), "August"), (new(@"\boktober\b", Loose), "October"), (new(@"\bdisember\b", Loose), "December"),
    ];

    /// <summary>A day or an hour in English: "petang Selasa" is "Tuesday afternoon", "Rabu pukul 9 pagi" "Wednesday 9am".</summary>
    private static string Spoken(string when)
    {
        foreach (var (from, to) in Spoke) when = from.Replace(when.Trim(), to);
        when = English(when);
        return Regex.Replace(Regex.Replace(Regex.Replace(when, @"(?<=(?:day|tomorrow)\s+)pagi\b", "morning", Loose), @"(?<=(?:day|tomorrow)\s+)(?:petang|tengah\s?hari)\b", "afternoon", Loose), @"(?<=(?:day|tomorrow)\s+)malam\b", "evening", Loose);
    }
}
