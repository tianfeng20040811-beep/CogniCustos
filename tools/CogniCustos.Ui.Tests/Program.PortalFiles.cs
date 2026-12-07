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
