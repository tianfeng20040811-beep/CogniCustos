using System.Text.Json;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 26 through the real data source, on a made-up data folder: the calendar form's link (R15), what a press would do
/// (R18) and the trusted sites, the link on calendar and Today rows, and the To confirm card's link lines and edit form (R16).
/// Nothing is opened: OpenLink starts the browser, so it is not called here.
/// </summary>
internal static partial class SelfCheck
{
    private const string CheckWebex = "https://abc-uni.webex.com/meet/xyz123";
    private const string CheckFiles = "https://files.abc-uni.example/week12";

    private static bool LinkChecks(string root)
    {
        var problems = new List<string>();
        try
        {
            var runtime = CogniCustosRuntime.Create(Path.Combine(root, "links"));
            var source = new RuntimeShellDataSource(runtime);
            var day = DateTime.Today.AddDays(9);
            LinkView? LinkOn(string title) => source.CalendarEntries(day, day).SingleOrDefault(e => e.Title == title)?.Link;

            // R15: a link that is not http(s) is refused and nothing is saved; a good one is kept, as parsed
            if (source.AddCalendarEntry(day, "17:30", "19:00", "ABC123 Week 12", "abc") != Localizer.Get("Link.Invalid")
                || source.CalendarEntries(day, day).Count != 0) problems.Add("a bad link was saved");
            if (source.AddCalendarEntry(day, "17:30", "19:00", "ABC123 Week 12", " " + CheckWebex + " ") is { } refused) problems.Add("not saved: " + refused);
            if (LinkOn("ABC123 Week 12") is not { Url: CheckWebex, Host: "abc-uni.webex.com", Ask: LinkView.No }) problems.Add($"saved as {LinkOn("ABC123 Week 12")}");
            var id = source.CalendarEntries(day, day).Single().Id;

            // R14, R15: null leaves the link, empty removes it, another sets it
            source.UpdateCalendarEntry(id, day, "17:30", "19:30", "ABC123 Week 12");
            if (LinkOn("ABC123 Week 12")?.Url != CheckWebex) problems.Add("an edit without the box lost the link");
            source.UpdateCalendarEntry(id, day, "17:30", "19:30", "ABC123 Week 12", string.Empty);
            if (LinkOn("ABC123 Week 12") is not null) problems.Add("an empty box did not remove the link");
            if (source.UpdateCalendarEntry(id, day, "17:30", "19:30", "ABC123 Week 12", "javascript:alert(1)") != Localizer.Get("Link.Invalid"))
                problems.Add("a javascript: link was not refused");
            source.UpdateCalendarEntry(id, day, "17:30", "19:30", "ABC123 Week 12", CheckFiles);
            if (LinkOn("ABC123 Week 12") is not { Ask: LinkView.First }) problems.Add($"another site does not ask first: {LinkOn("ABC123 Week 12")}");

            // R18: a trusted site opens at once, kept once, lower case; http asks every time anyway
            source.TrustLinkHost("Files.ABC-uni.example");
            source.TrustLinkHost("files.abc-uni.example");
            var kept = SettingsStore.Load(runtime.SettingsPath).TrustedLinkHosts ?? [];
            if (!kept.SequenceEqual(["files.abc-uni.example"])) problems.Add("kept hosts: " + string.Join(", ", kept));
            if (LinkOn("ABC123 Week 12") is not { Ask: LinkView.No }) problems.Add("a trusted site still asks");
            source.AddCalendarEntry(day, "20:00", "21:00", "Old page", "http://files.abc-uni.example/week12");
            if (LinkOn("Old page") is not { Ask: LinkView.Always }) problems.Add($"http does not always ask: {LinkOn("Old page")}");

            // the calendar's items and the Today list carry the link; a task's deadline does not
            if (source.CalendarItems(day, day).SingleOrDefault(i => i.Title == "ABC123 Week 12")?.Link is not { Host: "files.abc-uni.example" })
                problems.Add("the calendar item has no link");
            if (source.Attention(day.AddHours(8)).SingleOrDefault(r => r.Title == "ABC123 Week 12")?.Link is not { Host: "files.abc-uni.example" })
                problems.Add("the Today row has no link");

            // section 4 and R16: the To confirm card's link lines, the edit form's choices, the chosen link written
            var revise = Localizer.Get("Dialog.Revise");
            string Payload(string extra) =>
                $$"""{"date":"{{day:yyyy-MM-dd}}","start":"09:00","end":"10:00","title":"ABC123 Week 13 quiz","place":"Online (Webex)"{{extra}}}""";
            var attached = runtime.Gate.ProposeSet("link attached", "", [new Change(PlannerTools.TargetScheduleAdd, Payload($$""","link":"{{CheckWebex}}","online":"Webex" """))]);
            var inNotice = runtime.Gate.ProposeSet("link in the notice", "", [new Change(PlannerTools.TargetScheduleAdd, Payload(""","online":"Webex" """))]);
            var noLink = runtime.Gate.ProposeSet("no link anywhere", "", [new Change(PlannerTools.TargetScheduleAdd, Payload(""","online":"Webex","from":{"kind":"image","linkSeen":false} """))]);
            const string Main = "https://abc-uni.webex.com/meet/main13", Backup = "https://abc-uni.webex.com/meet/backup13";
            var several = runtime.Gate.ProposeSet("two links", "", [new Change(PlannerTools.TargetScheduleAdd,
                Payload($$""","linkChoices":["{{Main}}","{{Backup}}"],"online":"Webex" """))]);
            CardItem Card(string proposalId) => source.PendingCard().Items.First(i => i.Ref == proposalId);
            if (Card(attached.Id) is not { LinkHost: "abc-uni.webex.com", LinkNote: null }) problems.Add($"attached: {Card(attached.Id).LinkHost} / {Card(attached.Id).LinkNote}");
            if (!Card(attached.Id).Title.Contains("abc-uni.webex.com", StringComparison.Ordinal) || Card(attached.Id).Title.Contains("xyz123", StringComparison.Ordinal))
                problems.Add("the card line: " + Card(attached.Id).Title);
            if (Card(inNotice.Id) is not { LinkHost: null } || Card(inNotice.Id).LinkNote != string.Format(Localizer.Get("Link.Card.InNotice"), revise))
                problems.Add("in the notice: " + Card(inNotice.Id).LinkNote);
            if (Card(noLink.Id).LinkNote != string.Format(Localizer.Get("Link.Card.None"), revise)) problems.Add("no link: " + Card(noLink.Id).LinkNote);
            if (Card(several.Id).LinkNote != string.Format(Localizer.Get("Link.Card.Several"), 2, revise)) problems.Add("several: " + Card(several.Id).LinkNote);
            var draft = source.PendingDraftOf(Card(several.Id));
            if (draft is not { Link: "", LinkChoices.Count: 2 }) problems.Add($"the form's choices: {draft?.LinkChoices?.Count}");
            if (draft is not null)
            {
                if (source.RevisePending(Card(several.Id), draft with { Link = "ftp://abc-uni.example/x" }) != Localizer.Get("Link.Invalid"))
                    problems.Add("the form saved an ftp link");
                if (source.RevisePending(Card(several.Id), draft with { Link = Backup }) is { } notSaved) problems.Add("the chosen link was not saved: " + notSaved);
                using var after = JsonDocument.Parse(runtime.Gate.Get(several.Id)!.Changes.Single().Payload);
                if (after.RootElement.GetProperty("link").GetString() != Backup || after.RootElement.GetProperty("linkChoices").GetArrayLength() != 2)
                    problems.Add("after the choice: " + after.RootElement.GetRawText());
                if (Card(several.Id) is not { LinkHost: "abc-uni.webex.com", LinkNote: null }) problems.Add("the card after the choice: " + Card(several.Id).LinkNote);
            }

            // R13: confirming writes the link into the calendar
            source.IncomingConfirmed(Card(attached.Id));
            if (source.CalendarEntries(day, day).Count(e => e.Link?.Url == CheckWebex) != 1) problems.Add("the confirmed entry has no link");
        }
        catch (Exception ex)
        {
            problems.Add(ex.GetType().Name + ": " + ex.Message);
        }

        var ok = problems.Count == 0;
        Console.WriteLine($"links    : {(ok ? "form, R18, rows, To confirm and confirm" : string.Join("; ", problems))}, ok {ok}");
        return ok;
    }
}
