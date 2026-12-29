using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

internal static partial class Program
{
    /// <summary>Design 55, step 6: a card whose date a file of the mail gave says which file (M14, M15, M16), in both languages.</summary>
    private static void MailDateTests()
    {
        foreach (var language in new[] { Localizer.Chinese, Localizer.English })
        {
            Test($"mail_card_says_which_file_gave_its_date_{language}", (vm, _) =>
            {
                Localizer.SetLanguage(language);
                vm.Navigate(NavPage.Inbox);
                Pump();
                var exam = vm.Inbox.First(e => e.IsMail);
                var mail = exam.Mail!;
                // a timed range by default, so only the line about where the date came from shows
                InboxEntry Entry(MailDateFromInfo given, bool edited = false, string? evidence = null, MailTimeKind kind = MailTimeKind.Range,
                    string? clock = null, bool hasEvent = true) =>
                    new([new CardItem("t")
                    {
                        Mail = mail with
                        {
                            DateFrom = given, Edited = edited, Evidence = evidence ?? mail.Evidence, TimeKind = kind, FoundClock = clock,
                            HasEvent = hasEvent, TaskDue = new DateTime(2026, 12, 22),
                        },
                    }]);
                var zh = language == Localizer.Chinese;
                const string invite = "时间和地点来自邮件里的日历邀请。";
                const string inviteEn = "The time and place come from the calendar invitation in this mail.";
                var cases = new (MailDateFromInfo Given, string Want)[]
                {
                    (new(MailDateFromKind.Invite, "invite.ics"), zh ? invite : inviteEn),
                    (new(MailDateFromKind.Invite, "invite.ics", Repeats: "WEEKLY"),
                        zh ? invite + "每周重复，只放了第一次。" : inviteEn + " It repeats every week; only the first time was added."),
                    (new(MailDateFromKind.Invite, "invite.ics", Repeats: "DAILY", ZoneUnknown: true),
                        zh ? "时间和地点来自邮件里的日历邀请。邀请里的时区这台电脑不认识，时间照邀请上写的。这是重复的安排，只放了第一次。"
                           : inviteEn + " Its time zone is not known on this computer, so the time is as written. It repeats; only the first time was added."),
                    (new(MailDateFromKind.InviteCancelled, "invite.ics"), zh ? "这是取消通知，日历没有改。" : "This is a cancellation notice; the calendar was not changed."),
                    (new(MailDateFromKind.InviteMany, "invite.ics", 3), zh ? "附件「invite.ics」里有 3 条带日期的安排。" : "Dated items in \"invite.ics\": 3."),
                    (new(MailDateFromKind.File, "brief.pdf", Page: 2),
                        zh ? "正文没写日期，这是从附件「brief.pdf」第 2 页认出来的，请核对。" : "The mail gives no date; this one was read from page 2 of \"brief.pdf\". Check it before confirming."),
                    (new(MailDateFromKind.File, "brief.txt"),
                        zh ? "正文没写日期，这是从附件「brief.txt」里认出来的，请核对。" : "The mail gives no date; this one was read from \"brief.txt\". Check it before confirming."),
                    (new(MailDateFromKind.FileMany, "plan.pdf", 14), zh ? "附件「plan.pdf」里有 14 条带日期的安排。" : "Dated items in \"plan.pdf\": 14."),
                    (new(MailDateFromKind.FileMany, "plan.pdf", 5, Files: 2), zh ? "2 个附件里有 5 条带日期的安排。" : "Dated items in 2 attachments: 5."),
                };
                var wrong = cases.Where(c => Entry(c.Given).MailCaution != c.Want).Select(c => $"{c.Given.Kind}: '{Entry(c.Given).MailCaution}'").ToList();
                Check(wrong.Count == 0, "the card does not say where its date came from: " + string.Join(" | ", wrong));
                Check(Entry(new(MailDateFromKind.File, "brief.pdf", Page: 2), edited: true).MailCaution == Localizer.Get("Mail.Caution.Edited"),
                    "a date the student changed still says it came from the file");

                // window pass 12-17: the line about only a start, a due clock or no time of day follows, never hidden by it
                var brief = new MailDateFromInfo(MailDateFromKind.File, "brief.pdf", Page: 2);
                var fileLine = zh ? "正文没写日期，这是从附件「brief.pdf」第 2 页认出来的，请核对。" : "The mail gives no date; this one was read from page 2 of \"brief.pdf\". Check it before confirming.";
                var tails = new (string Case, string? Got, string Want)[]
                {
                    ("start", Entry(brief, kind: MailTimeKind.Start).MailCaution,
                        fileLine + (zh ? "只写了开始时间，结束时间先按 1 小时算。" : " Only a start time is given; one hour is assumed.")),
                    ("due", Entry(brief, kind: MailTimeKind.Deadline, clock: "23:59", hasEvent: false).MailCaution,
                        fileLine + (zh ? "写的是 23:59 截止；任务里只记日期。" : " It says due at 23:59; the task keeps the date only.")),
                    ("date only", Entry(brief, kind: MailTimeKind.None, hasEvent: false).MailCaution,
                        fileLine + (zh ? "没有钟点，只记了日期，没有加日程。" : " No time of day is given, so only the date is kept and no calendar entry is added.")),
                    ("all-day invitation", Entry(new(MailDateFromKind.Invite, "invite.ics"), kind: MailTimeKind.None, hasEvent: false).MailCaution,
                        (zh ? invite : inviteEn) + (zh ? "没有钟点，只记了日期，没有加日程。" : " No time of day is given, so only the date is kept and no calendar entry is added.")),
                    ("a count has no tail", Entry(new(MailDateFromKind.FileMany, "plan.pdf", 14), kind: MailTimeKind.None, hasEvent: false).MailCaution,
                        zh ? "附件「plan.pdf」里有 14 条带日期的安排。" : "Dated items in \"plan.pdf\": 14."),
                    ("a cancel has no tail", Entry(new(MailDateFromKind.InviteCancelled, "invite.ics"), kind: MailTimeKind.None, hasEvent: false).MailCaution,
                        zh ? "这是取消通知，日历没有改。" : "This is a cancellation notice; the calendar was not changed."),
                };
                var badTails = tails.Where(t => t.Got != t.Want).Select(t => $"{t.Case}: '{t.Got}'").ToList();
                Check(badTails.Count == 0, "a date from a file hides that it has only a start, a due clock or no time: " + string.Join(" | ", badTails));

                // review 12-23: a repeat that has started gives its next time; an all-day invitation says until when and writes no task;
                // a called-off one writes nothing
                InboxEntry AllDay(MailDateFromInfo given) => new([new CardItem("t") { Mail = mail with
                    { DateFrom = given, TimeKind = MailTimeKind.None, FoundClock = null, HasEvent = true, Start = "", End = "", TaskDue = null } }]);
                var next = Entry(new(MailDateFromKind.Invite, "invite.ics", Repeats: "WEEKLY") { Next = true }).MailCaution;
                var nextOther = Entry(new(MailDateFromKind.Invite, "invite.ics", Repeats: "DAILY") { Next = true }).MailCaution;
                var days = AllDay(new(MailDateFromKind.Invite, "invite.ics") { Until = new DateTime(2026, 12, 23) });
                var off = Entry(new(MailDateFromKind.InviteCancelled, "invite.ics"), kind: MailTimeKind.None, hasEvent: false);
                Check(next == (zh ? invite : inviteEn + " ") + Localizer.Get("Mail.Caution.Invite.Weekly.Next")
                      && nextOther == (zh ? invite : inviteEn + " ") + Localizer.Get("Mail.Caution.Invite.Repeats.Next")
                      && days.MailCaution == (zh ? invite : inviteEn + " ") + string.Format(Localizer.Get("Mail.Caution.Invite.Until"), WhenText.Date(new DateTime(2026, 12, 23)))
                      && days.MailEffect == Localizer.Get("Mail.Effect.Event") && days.Time.EndsWith(Localizer.Get("Mail.AllDay"), StringComparison.Ordinal)
                      && off is { IsNotice: true, CanConfirm: true, HasSecondary: false } && off.PrimaryLabel == Localizer.Get("Mail.Notice.Seen") && off.MailEffect == Localizer.Get("Mail.Effect.Notice"),
                    $"next '{next}' / '{nextOther}'; all day '{days.MailCaution}', '{days.MailEffect}', '{days.Time}'; called off '{off.PrimaryLabel}', '{off.MailEffect}'");

                // the details: the attachment's own words under their own label; the mail's keep theirs
                const string words = "Final exam: 2026-12-22 10:00 DK A";
                var fromFile = Entry(new(MailDateFromKind.File, "brief.pdf", Page: 2), evidence: words);
                var fromMail = new InboxEntry([new CardItem("t") { Mail = mail with { Evidence = words } }]);
                Check(fromFile.EvidenceText == (zh ? "附件原话：" : "In the attachment's words: ") + words
                      && fromMail.EvidenceText == (zh ? "邮件原话：" : "In the mail's words: ") + words,
                    $"the words the date was read from are not labelled by where they are: '{fromFile.EvidenceText}', '{fromMail.EvidenceText}'");
            });
        }
    }
}
