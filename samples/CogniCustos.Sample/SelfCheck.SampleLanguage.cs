using System.Text.Json;
using CogniCustos.Core;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

internal static partial class SelfCheck
{
    /// <summary>
    /// Design 39, Z4: a new data folder's samples are in the language of the first start (two tasks, one calendar entry,
    /// one card, the text as in the table). R2 as Fable changed it on 12-19 (pending list line 1294): opening the folder
    /// again in the other language, or switching the language, changes every sample that is still word for word the other
    /// language's into this language's; one the student changed or deleted stays as it is, and no second set is made.
    /// No window here, so the texts come from SampleTexts (R1).
    /// </summary>
    private static bool SampleLanguageChecks(string root)
    {
        var before = PromptLanguage.Code;
        try
        {
            var ok = true;
            foreach (var lang in new[] { "zh", "en" })
            {
                var zh = lang == "zh";
                PromptLanguage.Set(zh ? "zh-CN" : "en-US");
                var runtime = CogniCustosRuntime.Create(Path.Combine(root, "samples-" + lang));
                _ = new RuntimeShellDataSource(runtime);
                var first = Snapshot(runtime);
                var match = first.SequenceEqual(Table(zh));

                // opened again in the other language: every sample in that language, nothing added
                PromptLanguage.Set(zh ? "en-US" : "zh-CN");
                var source = new RuntimeShellDataSource(runtime);
                var again = Snapshot(runtime);
                var switched = again.SequenceEqual(Table(!zh));

                // the language button back
                source.LanguageChanged(zh ? "zh-CN" : "en-US");
                var back = Snapshot(runtime);
                var returned = back.SequenceEqual(Table(zh));
                Console.WriteLine($"samples  : {lang} as in the table {match} ({string.Join(" | ", first)}); opened in the other language, "
                                  + $"all in it {switched} ({string.Join(" | ", again)}); switched back {returned}");
                ok &= match && switched && returned;
            }

            var stay = ChangedSamplesStay(root);
            var round = SamplesGoRound(root);
            var week = SampleTestCounts(root);
            return MalayPutAwayChecks(root) && week && round && stay && ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine("samples  : FAILED " + ex.Message);
            return false;
        }
        finally { PromptLanguage.Set(before == "en" ? "en-US" : "zh-CN"); }
    }

    /// <summary>The table's six texts: the two task titles, the calendar entry, the card's title, note and place.</summary>
    private static string[] Table(bool zh)
    {
        string Title(string key) => string.Format(Pick("Sample.Format", zh), Pick(key, zh));
        return
        [
            Title("Sample.Task.Review"), Title("Sample.Task.Outline"), Title("Sample.Event.Test"),
            Title("Sample.Card.Meeting"), Pick("Sample.Card.Note", zh), Pick("Sample.Card.Place", zh),
        ];
    }

    /// <summary>
    /// R2 as changed: a renamed task, a deleted entry and an edited card stay as the student left them while the untouched task
    /// switches; a confirmed card's entry (its place too) switches both ways; no second set comes.
    /// </summary>
    private static bool ChangedSamplesStay(string root)
    {
        PromptLanguage.Set("zh-CN");
        var runtime = CogniCustosRuntime.Create(Path.Combine(root, "samples-changed"));
        var source = new RuntimeShellDataSource(runtime);
        var tasks = runtime.Tasks.ListAsync().GetAwaiter().GetResult().OrderBy(t => t.Due).ToList();
        const string renamed = "示例：复习 ABC123 第 3–5 章";
        runtime.Tasks.UpdateAsync(tasks[0].Id, renamed, tasks[0].Due, tasks[0].Level).GetAwaiter().GetResult();
        var test = runtime.Schedule.ListRangeAsync("0000-01-01", "9999-12-31").GetAwaiter().GetResult().Single();
        runtime.Schedule.DeleteAsync(test.Id).GetAwaiter().GetResult();
        var card = runtime.Gate.Pending().Single();
        // the payload keeps Chinese escaped, so the place is set through the JSON, as the edit form does
        var node = (System.Text.Json.Nodes.JsonObject)System.Text.Json.Nodes.JsonNode.Parse(card.Changes[0].Payload)!;
        node["place"] = "DK B";
        var moved = card.Changes[0] with { Payload = node.ToJsonString() };
        var edited = runtime.Gate.Revise(card.Id, [moved], null, "你改过").Ok;
        source.LanguageChanged("en-US");
        var left = Snapshot(runtime, allowNoCard: true);
        // two tasks (the renamed one as it is, the other in English), no entry (the test stays deleted), the edited card as it is
        var stayed = edited && left.Length == 5 && left[0] == renamed && left[1] == Table(false)[1] && left[2] == Table(true)[3] && left[4] == "DK B";
        Console.WriteLine($"samples  : changed by the student, then English: {string.Join(" | ", left).Replace("\n", " / ")}; renamed, deleted and edited stay, the other switches {stayed}");

        PromptLanguage.Set("zh-CN");
        var second = CogniCustosRuntime.Create(Path.Combine(root, "samples-confirmed"));
        var other = new RuntimeShellDataSource(second);
        var meeting = second.Gate.Pending().Single();
        var confirmed = other.IncomingConfirmed(new CardItem("x") { Ref = meeting.Id }) is null;
        other.LanguageChanged("en-US");
        var english = Entries(second);
        other.LanguageChanged("zh-CN");
        var chinese = Entries(second);
        string WithPlace(bool zh) => Table(zh)[3] + " @ " + Table(zh)[5];
        var follows = confirmed && second.Gate.Pending().Count == 0
                      && english.SequenceEqual(new[] { Table(false)[2], WithPlace(false) })
                      && chinese.SequenceEqual(new[] { Table(true)[2], WithPlace(true) })
                      && second.Tasks.ListAsync().GetAwaiter().GetResult().Count == 2;
        Console.WriteLine($"samples  : the card confirmed, then English and back: {string.Join(" | ", english)} / {string.Join(" | ", chinese)}; follows {follows}");
        return stayed && follows;
    }

    /// <summary>
    /// 12-24 (49, 5-2): Chinese, Malay, English, Chinese, then the other way round, and the folder opened again at each step. Every
    /// sample is in the interface language each time: the two tasks, the test, the confirmed meeting with its place, a study block
    /// and a plan colour made from a sample, and in a second folder the card while it waits. The task the student renamed never changes.
    /// </summary>
    private static bool SamplesGoRound(string root)
    {
        PromptLanguage.Set("zh-CN");
        var runtime = CogniCustosRuntime.Create(Path.Combine(root, "samples-round"));
        var source = new RuntimeShellDataSource(runtime);
        var waiting = CogniCustosRuntime.Create(Path.Combine(root, "samples-round-card"));
        var waitingSource = new RuntimeShellDataSource(waiting);
        const string own = "示例：复习 ABC123 第 3–5 章";
        string Outline(string language) => SampleTexts.Title("Sample.Task.Outline", language);
        var renamed = runtime.Tasks.ListAsync().GetAwaiter().GetResult().OrderBy(t => t.Due).First();
        runtime.Tasks.UpdateAsync(renamed.Id, own, renamed.Due, renamed.Level).GetAwaiter().GetResult();
        runtime.Schedule.AddAsync("2099-01-01", "10:00", "11:00", "做：" + Outline("zh"), null).GetAwaiter().GetResult();
        SettingsStore.Save(runtime.SettingsPath, SettingsStore.Load(runtime.SettingsPath) with { StudyPlanColors = [new(PlanColors.GuessSubject(Outline("zh")), 3)] });
        var ok = source.IncomingConfirmed(new CardItem("x") { Ref = runtime.Gate.Pending().Single().Id }) is null;
        var walk = new List<string>();
        foreach (var language in new[] { "ms", "en", "zh", "en", "ms", "zh" })
        {
            var culture = language switch { "zh" => "zh-CN", "ms" => "ms-MY", _ => "en-US" };
            source.LanguageChanged(culture);
            waitingSource.LanguageChanged(culture);
            source = new RuntimeShellDataSource(runtime); // and opened again: nothing more to change
            var titles = runtime.Tasks.ListAsync().GetAwaiter().GetResult().OrderBy(t => t.Due).Select(t => t.Title).ToList();
            var place = SampleTexts.Get("Sample.Card.Place", language);
            var right = titles.SequenceEqual([own, Outline(language)])
                        && Entries(runtime).SequenceEqual([SampleTexts.Title("Sample.Event.Test", language),
                            SampleTexts.Title("Sample.Card.Meeting", language) + " @ " + place, "做：" + Outline(language)])
                        && SettingsStore.Load(runtime.SettingsPath).StudyPlanColors is [{ } colour] && colour.Subject == PlanColors.GuessSubject(Outline(language))
                        && Snapshot(waiting).SequenceEqual([SampleTexts.Title("Sample.Task.Review", language), Outline(language),
                            SampleTexts.Title("Sample.Event.Test", language), SampleTexts.Title("Sample.Card.Meeting", language),
                            SampleTexts.Get("Sample.Card.Note", language), place]);
            walk.Add($"{language} {right}");
            if (!right) walk.Add($"[{string.Join(" | ", titles)} | {string.Join(" | ", Entries(runtime))} | {string.Join(" | ", Snapshot(waiting))}]");
            ok &= right;
        }

        Console.WriteLine($"samples  : round the three languages from Chinese, both ways, the student's own title kept: {string.Join(", ", walk)}; ok {ok}");
        return ok;
    }

    /// <summary>
    /// 12-24 (real window): the sample test had no type, so the line of its own week on the calendar said no exam (48, 4-4 R10). New data
    /// has one exam that week, read as the calendar page reads it, and still has after the language was switched.
    /// </summary>
    private static bool SampleTestCounts(string root)
    {
        PromptLanguage.Set("zh-CN");
        var source = new RuntimeShellDataSource(CogniCustosRuntime.Create(Path.Combine(root, "samples-week")));
        var day = DateTime.Today.AddDays(5);
        var monday = day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
        int Exams() => WeekLoad.Of(monday, source.CalendarItems(monday, monday.AddDays(6))).Exams;
        var first = Exams();
        source.LanguageChanged("en-US");
        var after = Exams();
        Console.WriteLine($"samples  : exams in the week of the sample test: {first}, after a switch of language {after}; ok {first == 1 && after == 1}");
        return first == 1 && after == 1;
    }

    /// <summary>
    /// Design 49, 5-2 (12-24): in a package made with -WithoutMalay the menu has English and Chinese; Malay chosen before opens as
    /// English, on a Chinese Windows too, and stays saved for the day it is offered again. A question in Malay is still answered in
    /// Malay. Not in the package the three are there. The line says which kind this build is.
    /// </summary>
    private static bool MalayPutAwayChecks(string root)
    {
        var built = Localizer.MalayPutAway;
        var before = Environment.GetEnvironmentVariable("COGNI_LANG");
        try
        {
            Environment.SetEnvironmentVariable("COGNI_LANG", null);
            var path = Path.Combine(root, "malay-away.json");
            var chinese = System.Globalization.CultureInfo.GetCultureInfo("zh-CN");
            SettingsStore.Save(path, new AppSettings { UiLanguage = "ms" });
            Localizer.MalayPutAway = true;
            var away = Localizer.Languages.SequenceEqual(["en", "zh"]) && AppRuntime.StartLanguage(path, chinese, remember: true) == "en"
                       && Localizer.Match("ms-MY") is null && SettingsStore.Load(path).UiLanguage == "ms"
                       && Localizer.StartChoice("zh-CN", chinese) == "zh" && Localizer.StartChoice("fr", chinese) == "zh" && Localizer.StartChoice(null, chinese) == "zh";
            Environment.SetEnvironmentVariable("COGNI_LANG", "ms");
            away &= AppRuntime.StartLanguage(path, chinese) == "en";
            Environment.SetEnvironmentVariable("COGNI_LANG", null);
            PromptLanguage.Set("en");
            bool answers;
            using (PromptLanguage.AnswerIn("en", "Bila ujian ABC123 saya?")) answers = PromptLanguage.AnswerMalay && PromptLanguage.A("考试", "Exam", "Peperiksaan") == "Peperiksaan";
            Localizer.MalayPutAway = false;
            var offered = Localizer.Languages.SequenceEqual(["en", "zh", "ms"]) && AppRuntime.StartLanguage(path, chinese) == "ms";
            Console.WriteLine($"languages: this build offers Malay {!built}; put away: English and Chinese only, Malay saved before opens in English {away}, "
                              + $"a Malay question still answered in Malay {answers}; offered: all three {offered}");
            return away && answers && offered;
        }
        finally
        {
            Localizer.MalayPutAway = built;
            Environment.SetEnvironmentVariable("COGNI_LANG", before);
        }
    }

    /// <summary><c>--check-samples</c>: this check alone, in a new folder of its own. No model is needed.</summary>
    public static int RunSampleLanguage()
    {
        var root = Path.Combine(Environment.CurrentDirectory, "artifacts", "samples-check-" + Guid.NewGuid().ToString("N")[..6]);
        return SampleLanguageChecks(root) ? 0 : 1;
    }

    /// <summary>The calendar entries by date, each with its place.</summary>
    private static string[] Entries(CogniCustosRuntime runtime) =>
        runtime.Schedule.ListRangeAsync("0000-01-01", "9999-12-31").GetAwaiter().GetResult().OrderBy(b => b.Date).Select(b => string.IsNullOrEmpty(b.Place) ? b.Title : b.Title + " @ " + b.Place).ToArray();

    private static string Pick(string key, bool zh)
    {
        var pair = SampleTexts.All.First(p => p.Key == key);
        return zh ? pair.Zh : pair.En;
    }

    /// <summary>Task titles by due date, the calendar entries, the card's title, note and place.</summary>
    private static string[] Snapshot(CogniCustosRuntime runtime, bool allowNoCard = false)
    {
        var tasks = runtime.Tasks.ListAsync().GetAwaiter().GetResult().OrderBy(t => t.Due).Select(t => t.Title).ToList();
        var blocks = runtime.Schedule.ListRangeAsync("0000-01-01", "9999-12-31").GetAwaiter().GetResult().Select(b => b.Title).ToList();
        var pending = runtime.Gate.Pending();
        if (allowNoCard && pending.Count == 0) return [.. tasks, .. blocks];
        var card = pending.Single();
        var place = JsonDocument.Parse(card.Changes[0].Payload).RootElement.GetProperty("place").GetString() ?? "";
        return [.. tasks, .. blocks, card.Title, card.Summary, place];
    }
}
