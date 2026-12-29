using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>The real portal check of 12-06: where course files go, the window after a download, the sign-out button.</summary>
internal static partial class Program
{
    private static void PortalFileTests()
    {
        Test("portal_files_say_where_and_open_the_folder", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                shell.OpenSettingsSection("Section.Portal");
                Pump();
                var files = shell.Settings.Portal.Files;
                Check(files.Available && files.RootLine == string.Format(Localizer.Get("Portal.Files.Root"), @"C:\made-up\CogniCustos\portal-files"),
                    $"the root line reads '{files.RootLine}'");
                var open = window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "PortalFilesOpen");
                Check(open.IsEffectivelyVisible && open.Bounds.Height >= 36, "「Open folder」 is missing or under 36 high");
                files.OpenCommand.Execute(null);
                Check(source.OpenedFolders.LastOrDefault().Folder == @"C:\made-up\CogniCustos\portal-files", "the folder was not opened");
                Check(files.Courses.Count == 2 && files.Courses[0].Folder.EndsWith(@"\ABC101 MADE-UP COURSE", StringComparison.Ordinal),
                    "a course folder is not named code and name");
                var signOut = window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "PortalSignOut");
                Check(signOut.Classes.Contains("dangerOutline") && !signOut.Classes.Contains("filled"), "sign out is not the outlined red button");
            }
            finally
            {
                window.Close();
            }
        });

        Test("portal_files_change_the_root_and_refuse_what_cannot_be_used", (_, _) =>
        {
            var shell = new ShellViewModel(new DemoShellDataSource());
            var files = shell.Settings.Portal.Files;
            shell.OpenSettingsSection("Section.Portal");
            Pump();
            files.Draft = @"D:\made-up\courses";
            files.ApplyCommand.Execute(null);
            Check(files.RootLine == string.Format(Localizer.Get("Portal.Files.Root"), @"D:\made-up\courses") && !files.Failed
                  && files.Message == Localizer.Get("Portal.Files.Saved") && !files.IsDefault, "the new root was not taken");
            files.SetRoot(@"D:\readonly");
            Check(files.Failed && files.Message == Localizer.Get("Portal.Files.CannotWrite")
                  && files.RootLine.Contains(@"D:\made-up\courses"), "an unwritable folder was taken");
            files.Dropped(@"D:\made-up\notes.pdf", isFolder: false);
            Check(files.Failed && files.Message == Localizer.Get("Portal.Files.NotAFolder"), "a dropped file was not refused in a sentence");
            files.Dropped(@"D:\made-up\dropped", isFolder: true);
            Check(files.RootLine.Contains(@"D:\made-up\dropped"), "a dropped folder was not used");
            files.DefaultCommand.Execute(null);
            Check(files.IsDefault, "「Back to default」 did not go back");
        });

        Test("portal_files_one_course_can_have_its_own_folder", (_, _) =>
        {
            var shell = new ShellViewModel(new DemoShellDataSource());
            var files = shell.Settings.Portal.Files;
            shell.OpenSettingsSection("Section.Portal");
            Pump();
            files.Dropped(@"E:\made-up\abc", isFolder: true, course: "ABC101");
            var row = files.Courses.First(c => c.Course.Code == "ABC101");
            Check(row.Chosen && row.Folder == @"E:\made-up\abc", "the course folder was not taken");
            row.DefaultCommand.Execute(null);
            Check(!files.Courses.First(c => c.Course.Code == "ABC101").Chosen, "the course did not go back to the default");
        });

        // the student's own request at the second check on the real portal (12-29)
        Test("portal_courses_are_typed_or_ticked_and_empty_is_all", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                shell.OpenSettingsSection("Section.Portal");
                Pump();
                var files = shell.Settings.Portal.Files;
                var box = window.GetVisualDescendants().OfType<TextBox>().First(b => b.Name == "PortalOnlyBox");
                var all = window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "PortalOnlyAll");
                string Ticks() => string.Join(" ", window.GetVisualDescendants().OfType<CheckBox>().Where(x => x.DataContext is PortalCourseTick)
                    .Select(x => (x.IsChecked == true ? "+" : "-") + x.Content));
                Check(box.IsEffectivelyVisible && box.Bounds.Height >= 36 && !all.IsVisible && Ticks() == "+ABC101 +XYZ202", $"at first: '{Ticks()}'");

                box.Text = "abc101， qqq777";
                Pump();
                files.SaveOnlyCommand.Execute(null);
                Pump();
                Check(box.Text == "ABC101, QQQ777" && files.OnlyMessage == string.Format(Localizer.Get("Portal.Only.Saved"), "ABC101, QQQ777") && all.IsVisible
                      && Ticks() == "+ABC101 -XYZ202", $"typed: '{box.Text}', '{files.OnlyMessage}', '{Ticks()}'");

                // the same block in each language, inside the page (a picture of each with CC_TEST_SHOTS)
                foreach (var lang in new[] { Localizer.English, Localizer.Malay, Localizer.Chinese })
                {
                    Localizer.SetLanguage(lang);
                    Pump();
                    box.BringIntoView();
                    Pump();
                    var hint = window.GetVisualDescendants().OfType<TextBlock>().First(x => x.Text == Localizer.Get("Portal.Only.Hint"));
                    Check(hint.IsEffectivelyVisible && files.OnlyMessage == string.Format(Localizer.Get("Portal.Only.Saved"), "ABC101, QQQ777")
                          && all.TranslatePoint(new Point(all.Bounds.Width, 0), window) is { } right && right.X <= window.Width, $"{lang}: '{files.OnlyMessage}'");
                    SaveShot(window, "portal_courses_" + lang);
                }

                // a tick keeps the code typed for a course not seen yet
                window.GetVisualDescendants().OfType<CheckBox>().First(x => x.DataContext is PortalCourseTick { Code: "XYZ202" }).IsChecked = true;
                Pump();
                Check(box.Text == "ABC101, XYZ202, QQQ777" && Ticks() == "+ABC101 +XYZ202", $"ticked: '{box.Text}', '{Ticks()}'");
                files.AllCoursesCommand.Execute(null);
                Pump();
                Check(box.Text is null or "" && files.OnlyMessage == Localizer.Get("Portal.Only.SavedAll") && !all.IsVisible, $"every course: '{box.Text}', '{files.OnlyMessage}'");

                // one box taken away, then set again: every course ticked is no choice, so a new course is read too
                files.Ticks[0].Read = false;
                Pump();
                Check(box.Text == "XYZ202", $"one taken away: '{box.Text}'");
                files.Ticks[0].Read = true;
                Pump();
                Check(!files.HasOnly && box.Text is null or "", $"all ticked again: '{box.Text}'");
                files.Ticks[0].Read = false;
                files.Ticks[1].Read = false;
                Pump();
                Check(!files.HasOnly && Ticks() == "+ABC101 +XYZ202", $"nothing ticked would read nothing: '{Ticks()}'");

                // typed and not saved: pressing "read once" takes it
                box.Text = "XYZ202";
                Pump();
                shell.Settings.Portal.ReadCommand.Execute(null);
                Pump();
                Check(files.HasOnly && source.PortalFiles().Only == "XYZ202", "what was typed was left out of the read");

                foreach (var language in new[] { Localizer.English, Localizer.Malay, Localizer.Chinese })
                {
                    shell.SetLanguageCommand.Execute(language);
                    Pump();
                    var hint = window.GetVisualDescendants().OfType<StackPanel>().First(p => p.Name == "PortalOnly").GetVisualDescendants().OfType<TextBlock>()
                        .Where(x => x.IsEffectivelyVisible).ToList();
                    Check(hint.Count > 2 && hint.All(x => x.Bounds.Right <= box.Bounds.Right + 400) && all.Content as string == Localizer.Get("Portal.Only.All"), $"{language}: the words do not follow");
                }
            }
            finally
            {
                window.Close();
                shell.SetLanguageCommand.Execute(Localizer.Chinese);
            }
        });

        Test("portal_sign_in_looks_up_the_courses_again_and_a_read_waits_for_it", (_, _) =>
        {
            PortalCourseFolder Course(string code) => new(code, code + " MADE-UP", @"C:\made-up\" + code, false);
            var source = new RecordingSource
            {
                Portal = PortalStatusOf(login: PortalLoginState.SignedOut), NextRead = PortalRead(fresh: 0),
                Files = new PortalFilesInfo(@"C:\made-up", true, [Course("OLD101")]),
                FindGate = new TaskCompletionSource<IReadOnlyList<string>?>(TaskCreationOptions.RunContinuationsAsynchronously),
            };
            var (shell, window) = PortalShell(source);
            try
            {
                shell.OpenSettingsSection("Section.Portal");
                Pump();
                var files = shell.Settings.Portal.Files;
                string Ticks() => string.Join(" ", files.Ticks.Select(x => x.Code));
                Check(Ticks() == "OLD101", $"before the sign-in: '{Ticks()}'");
                shell.Settings.Portal.SignInCommand.Execute(null);
                Pump();
                Check(source.SignIns == 1 && Find<TextBlock>(window, "PortalOnlyMessage").Text == string.Format(Localizer.Get("Portal.Only.Finding"), ""), $"while it looks: '{files.OnlyMessage}'");
                _ = shell.ReadPortalAsync();
                Pump();
                Check(shell.PortalReading && source.PortalReads == 0, "the read did not wait for the look at the courses");
                source.Files = new PortalFilesInfo(@"C:\made-up", true, [Course("NEW202"), Course("NEW303"), Course("OLD101") with { Here = false }]);
                source.FindGate.SetResult(["NEW202", "NEW303"]);
                PumpUntil(() => !shell.PortalReading, "the read to end");
                Check(source.PortalReads == 1 && Ticks() == "NEW202 NEW303", $"after it: '{Ticks()}', reads {source.PortalReads}");

                // another sign-in, nothing read: the courses are named
                source.FindGate = new TaskCompletionSource<IReadOnlyList<string>?>(TaskCreationOptions.RunContinuationsAsynchronously);
                source.Portal = PortalStatusOf(login: PortalLoginState.SignedOut);
                shell.OpenSettingsSection("Section.Portal");
                Pump();
                shell.Settings.Portal.SignInCommand.Execute(null);
                Pump();
                source.FindGate.SetResult(["NEW202", "NEW303"]);
                PumpUntil(() => files.OnlyMessage == string.Format(Localizer.Get("Portal.Only.Found"), "NEW202, NEW303"), "the courses to be named");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("portal_read_says_what_was_left_and_which_course_is_not_there", (_, _) =>
        {
            var source = new RecordingSource
            {
                Portal = PortalStatusOf(login: PortalLoginState.SignedIn),
                NextRead = PortalRead(fresh: 1) with { PagesLeft = 12, OtherCourses = 3, CoursesNotFound = ["QQQ777"], CoursesSeen = ["ABC101", "XYZ202"] },
            };
            source.ProgressToReport.Add(new PortalReadProgress(7, 30) { Known = true });
            var (shell, window) = PortalShell(source);
            try
            {
                shell.OpenSettingsSection("Section.Portal");
                Pump();
                var gate = new TaskCompletionSource<PortalReadResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                source.ReadGate = gate;
                _ = shell.ReadPortalAsync();
                Pump();
                Check(Find<TextBlock>(window, "PortalProgressText").Text == string.Format(Localizer.Get("Portal.ProgressOf"), 7, 30), $"the progress reads '{Find<TextBlock>(window, "PortalProgressText").Text}'");
                Check(!Find<TextBlock>(window, "PortalLeft").IsVisible, "the line on pages left shows while it reads");
                gate.SetResult(source.NextRead!);
                PumpUntil(() => !shell.PortalReading, "the read to end");
                var left = Find<TextBlock>(window, "PortalLeft");
                var missing = Find<TextBlock>(window, "PortalNotFound");
                Check(left.IsEffectivelyVisible && left.Text == string.Format(Localizer.Get("Portal.Left"), 12, source.NextRead!.MaxPages), $"left: '{left.Text}'");
                Check(missing.IsEffectivelyVisible && missing.Text == string.Format(Localizer.Get("Portal.NotFound"), "QQQ777", "ABC101, XYZ202"), $"not found: '{missing.Text}'");
                Check(window.GetVisualDescendants().OfType<TextBlock>().Any(x => x.IsEffectivelyVisible && x.Text?.Contains(string.Format(Localizer.Get("Portal.Skipped.Elsewhere"), 3)) == true),
                    "the deadlines of other courses are not counted");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        // a real mailbox (12-29): after ticking Thunderbird "Read now" stayed grey until the page was opened again
        Test("mail_read_now_can_be_pressed_right_after_the_mailbox_is_switched_on", (_, _) =>
        {
            var source = new RecordingSource { MailStatusAnswer = MailStatusInfo.NotWired with { Available = true } };
            var shell = new ShellViewModel(source);
            shell.OpenSettingsSection("Section.EmailRetrieval");
            Pump();
            var before = shell.Settings.EmailRetrieval.CanReadNow;
            source.MailStatusAnswer = new MailStatusInfo(true, "", "", 0, MailProblem.None, true, 1, 1, false, null, 0); // what the switch changes in the program
            shell.Settings.EmailRetrieval.ToggleThunderbirdCommand.Execute(null);
            Pump();
            Check(!before && shell.Settings.EmailRetrieval.CanReadNow, $"before {before}, after {shell.Settings.EmailRetrieval.CanReadNow}");
        });

        Test("portal_download_window_says_where_and_selects_the_file", (_, w) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            shell.ShowSaved("Course Planner", @"C:\made-up\ABC101 MADE-UP COURSE\Course Planner.pdf");
            shell.ShowSaved("Week 5 slides", @"C:\made-up\ABC101 MADE-UP COURSE\Week 5 slides.pdf");
            Check(shell.SavedOpen && shell.SavedLines.Count == 2 && shell.SavedTitle == string.Format(Localizer.Get("Portal.Saved.TitleMany"), 2),
                "two downloads did not share one window");
            Check(shell.SavedLines[0] == string.Format(Localizer.Get("Portal.Saved.Line"), "Course Planner", @"C:\made-up\ABC101 MADE-UP COURSE"),
                $"the line reads '{shell.SavedLines[0]}'");
            shell.OpenSavedCommand.Execute(null);
            Check(source.OpenedFolders.LastOrDefault().File == @"C:\made-up\ABC101 MADE-UP COURSE\Week 5 slides.pdf" && !shell.SavedOpen,
                "「Open folder」 did not select the file and close the window");
        });
    }
}
