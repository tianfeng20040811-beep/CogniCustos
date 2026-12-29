using System.Text.RegularExpressions;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 49, 5-5 R1: every icon the pages use is in the fonts the program carries, so none is drawn as an empty box on another Windows.</summary>
internal static partial class Program
{
    private static void IconTests()
    {
        Test("every_icon_is_in_the_fonts_the_program_carries", (_, _) =>
        {
            var ui = Path.Combine(RepoRoot(), "src", "CogniCustos.Ui");
            var used = new[] { ui, Path.Combine(RepoRoot(), "samples", "CogniCustos.Sample") }
                .SelectMany(top => Directory.EnumerateFiles(top, "*.*", SearchOption.AllDirectories))
                .Where(f => (f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".axaml", StringComparison.Ordinal))
                            && !Regex.IsMatch(f, @"[\\/](obj|bin)[\\/]|MathText\.cs$")) // MathText marks a gap with a code no font draws
                .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"(?:&#x|\\u)([Ee][0-9A-Fa-f]{3});?").Select(m => Convert.ToInt32(m.Groups[1].Value, 16)))
                .ToHashSet();
            Check(used.Count > 40, $"only {used.Count} icons found in the source; the search is wrong");
            foreach (var font in new[] { "CcIcons.ttf", "CcIconsFilled.ttf" })
            {
                var drawn = CodesWithAShape(File.ReadAllBytes(Path.Combine(ui, "Assets", "Fonts", font)));
                var lost = used.Where(c => !drawn.Contains(c)).Order().Select(c => c.ToString("X4")).ToList();
                Check(lost.Count == 0, $"{font} lacks {string.Join(", ", lost)}: add them to scripts/icons/iconfont.py and build the fonts again");
            }
        });
    }

    /// <summary>The codes of a TrueType font whose glyph is there and has an outline (cmap format 4, loca).</summary>
    private static HashSet<int> CodesWithAShape(byte[] b)
    {
        int U16(int at) => b[at] << 8 | b[at + 1];
        int U32(int at) => U16(at) << 16 | U16(at + 2);
        var tables = Enumerable.Range(0, U16(4)).Select(i => 12 + i * 16)
            .ToDictionary(at => System.Text.Encoding.ASCII.GetString(b, at, 4), at => U32(at + 8));
        var (cmap, loca, longLoca) = (tables["cmap"], tables["loca"], U16(tables["head"] + 50) == 1);
        int Glyph(int i) => longLoca ? U32(loca + i * 4) : U16(loca + i * 2) * 2;
        var codes = new HashSet<int>();
        foreach (var at in Enumerable.Range(0, U16(cmap + 2)).Select(i => cmap + U32(cmap + 4 + i * 8 + 4)).Where(at => U16(at) == 4))
        {
            var seg = U16(at + 6);
            for (var s = 0; s < seg; s += 2)
            {
                var (end, start, delta, range) = (U16(at + 14 + s), U16(at + 16 + seg + s), U16(at + 16 + seg * 2 + s), U16(at + 16 + seg * 3 + s));
                for (var c = start; c <= end && c != 0xFFFF; c++)
                {
                    var g = range == 0 ? c + delta & 0xFFFF : U16(at + 16 + seg * 3 + s + range + (c - start) * 2);
                    if (g != 0 && range != 0) g = g + delta & 0xFFFF;
                    if (g != 0 && Glyph(g + 1) > Glyph(g)) codes.Add(c);
                }
            }
        }

        return codes;
    }
}
