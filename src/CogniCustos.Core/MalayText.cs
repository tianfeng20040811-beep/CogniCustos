using System.Globalization;
using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// 12-26: a model's Malay is half Indonesian ("Bisakah kita bertemu hari Kamis?"). The everyday words that differ are put the way they are written in Malaysia; a word the student
/// typed stays as it is ("jumpa Juli").
/// </summary>
public static class MalayText
{
    private const RegexOptions Loose = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    // the longer ones first: "rumah sakit" before "sakit"
    private static readonly (string From, string To)[] Pairs =
    [
        ("ujian akhir semester", "peperiksaan akhir"), ("ujian tengah semester", "ujian pertengahan semester"), ("rumah sakit", "hospital"), ("mata kuliah", "kursus"), ("hari minggu", "hari Ahad"),
        ("kasih tahu", "beritahu"), ("tugas kelompok", "tugasan kumpulan"), ("rapat kelompok", "mesyuarat kumpulan"), ("bisakah", "bolehkah"), ("bisa", "boleh"), ("kapan", "bila"), ("karena", "kerana"),
        ("jadwalkan", "jadualkan"), ("jadwal", "jadual"), ("senin", "Isnin"), ("kamis", "Khamis"), ("jumat", "Jumaat"), ("maret", "Mac"), ("juni", "Jun"), ("juli", "Julai"), ("agustus", "Ogos"), ("desember", "Disember"),
        ("silahkan", "sila"), ("silakan", "sila"), ("uang", "wang"), ("kantor", "pejabat"), ("mobil", "kereta"), ("dosen", "pensyarah"), ("presentasi", "pembentangan"), ("kelompok", "kumpulan"),
        ("membutuhkan", "memerlukan"), ("butuh", "perlukan"), ("besok", "esok"), ("sore", "petang"), ("coba", "cuba"), ("mencoba", "mencuba"), ("terlambat", "lewat"), ("bicara", "bercakap"), ("gimana", "bagaimana"),
        ("nggak", "tidak"), ("obat", "ubat"), ("kamar", "bilik"), ("ruangan", "bilik"), ("tombol", "butang"), ("layar", "skrin"), ("unduh", "muat turun"), ("unggah", "muat naik"), ("surel", "e-mel"), ("toko", "kedai"),
    ];

    private static readonly Regex
        Malay = new(@"\b(?:yang|dan|untuk|anda|saya|dengan|pada|ini|itu|tidak|boleh|bisa|kami|kita|akan|sudah|dari|dalam|adalah|ada|atau|kepada|jika|kerana|karena|tugasan|kumpulan)\b", Loose),
        Foreign = new(@"\b(?:" + string.Join("|", Pairs.Select(p => Regex.Escape(p.From).Replace("\\ ", "\\s+", StringComparison.Ordinal))) + @")(?=(?:nya|lah|kah|ku|mu)?\b)", Loose),
        OClock = new(@"(?<!\b(?:se|satu|dua|tiga|empat|lima|enam|tujuh|lapan|delapan|sembilan|sepuluh|setengah|beberapa|\d+)\s*)\bjam\s+(?!\d{1,2}\s*(?:minit|menit))(?=\d{1,2}(?:[.:]\d{2})?\b(?!\s*(?:lagi|sahaja|saja|penuh)))", Loose);

    /// <param name="said">The student's own words.</param>
    public static string Malaysian(string text, string said)
    {
        if (!Foreign.IsMatch(text) && !OClock.IsMatch(text) || Malay.Matches(text).Select(m => m.Value.ToLowerInvariant()).Distinct().Count() < 2) return text;
        var put = Foreign.Replace(text, m =>
        {
            if (Regex.IsMatch(said, $@"\b{Regex.Escape(m.Value)}", Loose)) return m.Value;
            var from = Regex.Replace(m.Value, @"\s+", " ").ToLowerInvariant();
            var to = Pairs.First(p => p.From == from).To;
            return char.IsUpper(m.Value[0]) && char.IsLower(to[0]) ? char.ToUpper(to[0], CultureInfo.InvariantCulture) + to[1..] : to;
        });
        return OClock.Replace(put, m => char.IsUpper(m.Value[0]) ? "Pukul " : "pukul ");
    }
}
