using System.Text.RegularExpressions;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 25, T8 (P05): a language key nobody reads is taken out, or waits in LanguagePending.txt.</summary>
internal static partial class Program
{
    /// <summary>
    /// Keys the code builds from a start and a value (an enum, an id, a number). Each start must itself stand in the source, as
    /// <c>"Start"</c> or <c>$"Start{</c>, so a start whose code is gone fails the test too.
    /// </summary>
    private static readonly string[] KeyStarts =
    [
        "Advanced.Group.", "DataMove.Count.", "DataMove.Problem.", "Assistant.Route.Basis.", "Assistant.Route.Check.", "Assistant.Route.Did.", "Assistant.Route.Kind.",
        "CloudAccounts.Key.", "CoursePlan.Group.", "CoursePlan.Kind.", "Demo.Guide.T", "Demo.Reader.Flow.Step", "Demo.Reader.Map.", "Inbox.Source.",
        "Knowledge.Filter.Source.", "Knowledge.Filter.Type.", "Knowledge.Origin.", "Lecture.Problem.",
        "Mail.AdWords.", "Mail.Can.", "Mail.Change.", "Mail.Error.", "Mail.NotRead.", "Mail.Report.Verdict.", "Mail.Topic.", "Mail.Trusted.", "MailFiles.Kind.", "Offline.",
        "Plan.Color.Hue", "Plan.Effort.", "Plan.Look.", "Portal.Error.", "Portal.Note.",
        "Privacy.Attempt.", "Privacy.Cat.", "Privacy.Decision.", "Privacy.Kind.", "Privacy.Log.Check.", "Privacy.Portal.Action.",
        "Privacy.Portal.Result.", "Privacy.Unscreened.",
        "Reader.Quick.Name.", "Reader.Quick.Short.", "Reader.Quick.Status.", "Sandbox.Hint.", "Sandbox.Section.",
        "Search.Kind.", "Search.Notes.", "Settings.Roles.Purpose.", "Settings.Roles.Role.", "Settings.Roles.State.",
        "Settings.Speech.Language.", "Settings.Update.", "Storage.", "Tasks.Level.", "Timetable.Day.", "Timetable.Problem.",
    ];

    /// <summary>Endings the code adds to a key that is read itself: the singular, what a card from pasted text says (ImageCardOrigin), a group put back as it was (UndoGroupViewModel.Worded)
    /// and a copy that goes at the next start (UpgradeCopyNotice).</summary>
    private static readonly (string Start, string End)[] KeyEndings = [("", ".One"), ("Inbox.Caution.", ".Text"), ("Undo.", ".Back"), ("UpgradeCopy.", ".Next")];

    private static void UnusedKeyTests()
    {
        Test("no_unused_language_keys", (_, _) =>
        {
            var own = Path.Combine("tools", "CogniCustos.Ui.Tests", "Program.UnusedKeys.cs");
            var root = RepoRoot();
            var words = new HashSet<string>(StringComparer.Ordinal);
            var starts = new HashSet<string>(StringComparer.Ordinal);
            foreach (var top in new[] { "src", "samples", "tools" })
                foreach (var file in Directory.EnumerateFiles(Path.Combine(root, top), "*.*", SearchOption.AllDirectories))
                {
                    var name = Path.GetFileName(file);
                    if (!(name.EndsWith(".cs", StringComparison.Ordinal) || name.EndsWith(".axaml", StringComparison.Ordinal)) || Regex.IsMatch(name, @"^Lang\.\w+\.axaml$")) continue;
                    var rel = Path.GetRelativePath(root, file);
                    if (rel == own || rel.Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj")) continue;
                    var text = File.ReadAllText(file);
                    // in C# a key stands in quotes (Calendar.Open() and a comment name none); in a view anywhere but a comment
                    var code = name.EndsWith(".cs", StringComparison.Ordinal);
                    foreach (Match m in Regex.Matches(code ? text : Regex.Replace(text, "<!--.*?-->", string.Empty, RegexOptions.Singleline),
                                 (code ? "(?<=\")" : string.Empty) + @"[A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z0-9_\-]+)*")) words.Add(m.Value);
                    foreach (Match m in Regex.Matches(text, @"""([A-Z][A-Za-z0-9.]*)[""{]")) starts.Add(m.Groups[1].Value);
                }

            var gone = KeyStarts.Where(s => !starts.Contains(s)).ToList();
            Check(gone.Count == 0, "no code builds a key from: " + string.Join(", ", gone));

            bool Used(string key) => words.Contains(key) || KeyStarts.Any(s => key.StartsWith(s, StringComparison.Ordinal));
            // an ending can stand on another: Undo.Will.Back.One
            bool Ended(string key) => KeyEndings.Any(e => key.StartsWith(e.Start, StringComparison.Ordinal) && key.EndsWith(e.End, StringComparison.Ordinal)
                                                          && (Used(key[..^e.End.Length]) || Ended(key[..^e.End.Length])));
            var keys = LanguageFile("zh").Keys.Union(LanguageFile("en").Keys);
            Judge("T8", keys.Where(k => !Used(k) && !Ended(k)));
        });
    }
}
