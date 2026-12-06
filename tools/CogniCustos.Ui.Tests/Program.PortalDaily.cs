using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 03 (8.2, F12 and F15): the prompt card, the sign-in card, the daily read's check box.</summary>
internal static partial class Program
{
    private static void PortalDailyTests()
    {
        Test("prompt_card_after_a_read_with_news_numbers_only_and_it_adds_up", (_, _) =>
        {
            var source = new RecordingSource { Portal = PortalStatusOf(login: PortalLoginState.SignedIn) };
            source.NextReadRows.Add(PortalCard("pc-1", PortalCardKind.NewDeadline, "Essay 9", due: InDays(3)));
            var (shell, window) = PortalShell(source);
            try
            {
                // an automatic read while the student is on Today: the card shows, numbers only
                source.NextRead = PortalRead(fresh: 2, changed: 1);
                source.Tick = new PortalTickInfo(true, false, null, false);
                shell.TickPortal(DateTime.Now);
                PumpUntil(() => !shell.PortalReading && shell.HasPortalPrompt, "the automatic read to end");
                var card = window.GetVisualDescendants().OfType<Border>().First(b => b.Name == "PortalPromptCard");
                Check(card.IsEffectivelyVisible && shell.PortalPromptTitle == string.Format(Localizer.Get("Portal.Prompt.Title"), 3), $"card: {shell.PortalPromptTitle}");
                Check(shell.PortalPromptParts == string.Format(Localizer.Get("Portal.Prompt.Part.New"), 2) + " · " + string.Format(Localizer.Get("Portal.Prompt.Part.Changed"), 1),
                    $"parts: {shell.PortalPromptParts}");
                Check(!card.GetVisualDescendants().OfType<TextBlock>().Any(t => (t.Text ?? "").Contains("Essay 9")), "the card shows a title");
                Check(source.AutoReads == 1, "the read was not the automatic one");

                // a second read with news adds to the same card
                source.NextRead = PortalRead(files: 1);
                source.Tick = new PortalTickInfo(true, false, null, false);
                shell.TickPortal(DateTime.Now);
                PumpUntil(() => !shell.PortalReading && shell.PortalPromptTitle == string.Format(Localizer.Get("Portal.Prompt.Title"), 4), "the second read");
                Check(shell.PortalPromptParts.Contains(string.Format(Localizer.Get("Portal.Prompt.Part.Files"), 1)), "the second read did not add up");

                // 先不看 closes it; 逐条决定 goes to To confirm
                shell.PortalPromptLaterCommand.Execute(null);
                Check(!shell.HasPortalPrompt, "not now did not close the card");
                source.NextRead = PortalRead(gone: 1);
                source.Tick = new PortalTickInfo(true, false, null, false);
                shell.TickPortal(DateTime.Now);
                PumpUntil(() => !shell.PortalReading && shell.HasPortalPrompt, "the third read");
                shell.PortalPromptOpenCommand.Execute(null);
                Check(!shell.HasPortalPrompt && shell.IsInboxPage, "decide one by one did not go to To confirm");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("no_prompt_card_on_to_confirm_or_after_a_manual_read_in_the_portal_settings", (_, _) =>
        {
            var source = new RecordingSource { Portal = PortalStatusOf(login: PortalLoginState.SignedIn) };
            var (shell, window) = PortalShell(source);
            try
            {
                shell.Navigate(NavPage.Inbox);
                source.NextRead = PortalRead(fresh: 1);
                source.Tick = new PortalTickInfo(true, false, null, false);
                shell.TickPortal(DateTime.Now);
                PumpUntil(() => !shell.PortalReading && source.AutoReads == 1, "the automatic read on To confirm");
                Pump();
                Check(!shell.HasPortalPrompt, "a card showed while To confirm was in front");

                shell.Navigate(NavPage.Today);
                shell.OpenSettingsSection("Section.Portal");
                Pump();
                source.NextRead = PortalRead(fresh: 1);
                window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "PortalRead").Command!.Execute(null);
                PumpUntil(() => !shell.PortalReading && source.PortalReads >= 2, "the manual read in settings");
                Pump();
                Check(!shell.HasPortalPrompt, "a card showed after a manual read in the portal settings");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("sign_in_card_shows_once_and_not_over_the_portal_settings", (_, _) =>
        {
            var source = new RecordingSource { Portal = PortalStatusOf(login: PortalLoginState.Expired) };
            var (shell, window) = PortalShell(source);
            try
            {
                shell.OpenSettingsSection("Section.Portal");
                source.Tick = new PortalTickInfo(false, true, null, false);
                shell.TickPortal(DateTime.Now);
                Check(!shell.HasPortalSignInCard && source.SignInReminders == 0, "the sign-in card showed over the portal settings or was counted");
                shell.CloseOverlays();
                source.Tick = new PortalTickInfo(false, true, null, false);
                shell.TickPortal(DateTime.Now);
                Pump();
                var card = window.GetVisualDescendants().OfType<Border>().First(b => b.Name == "PortalSignInCard");
                Check(card.IsEffectivelyVisible && source.SignInReminders == 1, "the sign-in card did not show once");
                shell.PortalSignInCardLaterCommand.Execute(null);
                Check(!shell.HasPortalSignInCard, "not now did not close the sign-in card");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("daily_read_box_needs_a_session_and_unticking_works", (_, w) =>
        {
            var source = new RecordingSource { Portal = PortalStatusOf(login: PortalLoginState.SignedIn) };
            source.Daily = new PortalDailyInfo(false, false, PortalDailyState.Off, null, 0);
            var shell = new ShellViewModel(source);
            shell.RefreshPortalDaily();
            Check(!shell.PortalDailyEnabled && shell.PortalDailyStateText == Localizer.Get("Portal.Daily.NeedSignIn"), "the box can be ticked without a session");
            source.Daily = new PortalDailyInfo(false, true, PortalDailyState.Off, null, 0);
            shell.RefreshPortalDaily();
            shell.PortalDailyOn = true;
            Check(source.DailySet == true && shell.PortalDailyOn && shell.PortalDailyStateText == Localizer.Get("Portal.Daily.State.WaitingTime"), "ticking did not turn it on");
            source.Daily = source.Daily with { State = PortalDailyState.WaitingSignIn, CanTurnOn = false };
            shell.RefreshPortalDaily();
            Check(shell.PortalDailyEnabled && shell.PortalDailyStateIsWarn, "ticked without a session it cannot be unticked, or the state is not amber");
            shell.PortalDailyOn = false;
            Check(source.DailySet == false && !shell.PortalDailyOn, "unticking did not turn it off");
        });
    }
}

/// <summary>Design 03, F12 and F15 for the recording source: what the next check says, the daily read's state, and counters.</summary>
internal sealed partial class RecordingSource
{
    public PortalTickInfo Tick { get; set; } = PortalTickInfo.Nothing;

    public int AutoReads { get; private set; }

    public int SignInReminders { get; private set; }

    public PortalDailyInfo Daily { get; set; } = PortalDailyInfo.NotAvailable;

    public bool? DailySet { get; private set; }

    public PortalTickInfo PortalTick(DateTime now)
    {
        var tick = Tick;
        Tick = PortalTickInfo.Nothing;
        return tick;
    }

    public void PortalSignInReminded(DateTime now) => SignInReminders++;

    public async Task<PortalReadResult> PortalAutoReadAsync(IProgress<PortalReadProgress>? progress = null, CancellationToken ct = default)
    {
        AutoReads++;
        return await PortalReadAsync(progress, ct).ConfigureAwait(true);
    }

    public PortalDailyInfo PortalDaily() => Daily;

    public string? SetPortalDailyRead(bool on)
    {
        DailySet = on;
        Daily = Daily with { On = on, State = on ? PortalDailyState.WaitingTime : PortalDailyState.Off };
        return null;
    }
}

/// <summary>Design 03 (C2): the read's result says what it did not bring up, and gone items held back.</summary>
internal static partial class Program
{
    private static void PortalReadLinesTests()
    {
        Test("portal_result_says_what_was_not_brought_up", (_, _) =>
        {
            var source = new RecordingSource { Portal = PortalStatusOf(login: PortalLoginState.SignedIn) };
            var (shell, window) = PortalShell(source);
            try
            {
                shell.OpenSettingsSection("Section.Portal");
                Pump();
                source.NextRead = PortalRead(fresh: 1) with { Declined = 2, SkippedOverdue = 1, SkippedSubmitted = 0, GoneHeld = 3 };
                window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "PortalRead").Command!.Execute(null);
                PumpUntil(() => !shell.PortalReading && shell.Settings.Portal.Result is not null, "the read");
                var p = shell.Settings.Portal;
                var expected = string.Format(Localizer.Get("Portal.Skipped"),
                    string.Format(Localizer.Get("Portal.Skipped.Declined"), 2) + ", " + string.Format(Localizer.Get("Portal.Skipped.Overdue"), 1));
                Check(p.ShowSkipped && p.SkippedText == expected, $"skipped: {p.SkippedText}");
                Check(p.ShowGoneHeld && p.GoneHeldText == string.Format(Localizer.Get("Portal.GoneHeld"), 3), "the held-back line is missing");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });
    }
}
