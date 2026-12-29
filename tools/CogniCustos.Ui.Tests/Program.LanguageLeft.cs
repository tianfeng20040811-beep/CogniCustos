using System.Collections;
using System.Reflection;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace CogniCustos.Ui.Tests;

/// <summary>
/// 12-24, real window: a sentence said while the app was Chinese ("已添加。", "这不是一个网址…") stood on the English page. A press leaves such a
/// sentence in a string of its own, which a change of language does not read again. Every one of them is given a mark here, then the language changes.
/// </summary>
internal static partial class Program
{
    private const string LeftMark = "〔留下的话〕";

    /// <summary>The names such strings have; a new one is found by its name.</summary>
    private static readonly string[] SaidNames = ["message", "notice", "error", "status", "failure", "problem", "hint", "result", "note", "warning", "toast", "reply", "progress", "line", "cleared", "outcome", "said", "refusal"];

    private static IEnumerable<(object Owner, FieldInfo Field)> SaidFields(object root)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var queue = new Queue<object>();
        queue.Enqueue(root);
        while (queue.Count > 0)
        {
            var at = queue.Dequeue();
            if (!seen.Add(at)) continue;
            for (var type = at.GetType(); type is not null && type != typeof(object); type = type.BaseType)
                foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (field.FieldType == typeof(string))
                    {
                        // the note beside the saved key is read again by the shell; the other fields of the form never have one
                        if (at is ModelField) continue;
                        // not sentences: a key of the language file, a file's path, a document's id; the words are read when they are shown
                        if (field.Name is "_problemKey" or "_statusKey" or "_noticeFile" or "_noticeDocument") continue;
                        if (!field.IsInitOnly && SaidNames.Any(n => field.Name.Contains(n, StringComparison.OrdinalIgnoreCase))) yield return (at, field);
                        continue;
                    }

                    if (field.FieldType.IsValueType || typeof(Delegate).IsAssignableFrom(field.FieldType)) continue;
                    var value = field.GetValue(at);
                    if (value is null or string) continue;
                    if (Ours(value)) queue.Enqueue(value);
                    else if (value is IEnumerable many && value.GetType().Assembly != typeof(Avalonia.Application).Assembly)
                        foreach (var one in many.Cast<object?>().Take(3).ToList())
                            if (one is not null && Ours(one)) queue.Enqueue(one);
                }
        }

        static bool Ours(object o) => o.GetType().Namespace == typeof(ShellViewModel).Namespace && o is not IShellDataSource && o is ObservableObject;
    }

    private static void LanguageLeftTests()
    {
        Test("language_what_was_said_in_one_language_does_not_stay_in_the_other", (vm, _) =>
        {
            vm.SetLanguageCommand.Execute(Localizer.Chinese);
            foreach (var page in Enum.GetValues<NavPage>())
            {
                vm.NavigateCommand.Execute(page);
                Pump();
            }

            foreach (var section in Sections)
            {
                vm.OpenSettingsSection(section);
                Pump();
            }

            vm.ToggleSettingsCommand.Execute(null);
            vm.Reader.OpenPreview("demo.pdf");
            Pump();
            var said = SaidFields(vm).ToList();
            foreach (var (owner, field) in said) field.SetValue(owner, LeftMark);
            vm.SetLanguageCommand.Execute(Localizer.English);
            Pump();
            // walked again: a row that was built anew does not count
            var left = SaidFields(vm).Where(s => (string?)s.Field.GetValue(s.Owner) == LeftMark).Select(s => s.Owner.GetType().Name + "." + s.Field.Name).Distinct().Order().ToList();
            Console.WriteLine($"      {said.Count} strings marked, {left.Count} left");
            Check(said.Count > 40, $"only {said.Count} strings were found to mark");
            Check(left.Count == 0, "still there in the other language: " + string.Join(", ", left));
        });

        Test("language_close_the_app_now_is_said_again_in_the_new_language", (vm, _) =>
        {
            vm.SetLanguageCommand.Execute(Localizer.Chinese);
            static string Restart() => Localizer.Get("Settings.Storage.Restart");
            vm.Settings.Storage.BeginCopy();
            vm.Settings.Storage.EndCopy(Restart(), Restart);
            var before = vm.Settings.Storage.Status;
            vm.SetLanguageCommand.Execute(Localizer.English);
            Pump();
            Check(vm.Settings.Storage.Status == Restart() && vm.Settings.Storage.Status != before && before.Length > 0, $"'{vm.Settings.Storage.Status}'");
            vm.Settings.Storage.Say("else");
            vm.SetLanguageCommand.Execute(Localizer.Chinese);
            Pump();
            Check(vm.Settings.Storage.Status.Length == 0, "the sentence came back after another one took its place");
        });

        // the four places of the real window, as a student meets them
        Test("language_the_four_sentences_of_the_real_window_go", (vm, w) =>
        {
            vm.SetLanguageCommand.Execute(Localizer.Chinese);
            vm.NavigateCommand.Execute(NavPage.Calendar);
            vm.Calendar.FormTitle = "ABC123";
            vm.Calendar.SaveCommand.Execute(null);
            vm.Settings.EnvCheck.End(["[通过] Windows 版本：Windows 11", "[没通过] 数据文件夹能写：不能"]);
            vm.Settings.EmailRetrieval.ShowFolderNote("这不是一个可以读的文件夹。", true);
            Pump();
            Check(vm.Calendar.Message.Length > 0 && vm.Settings.EnvCheck.HasResult && vm.Settings.EmailRetrieval.HasFolderNote, "nothing was said to begin with");
            vm.SetLanguageCommand.Execute(Localizer.English);
            Pump();
            Check(vm.Calendar.Message.Length == 0, vm.Calendar.Message);
            Check(!vm.Settings.EnvCheck.HasResult && vm.Settings.EnvCheck.CopyText.Length == 0, "the check's Chinese lines stayed");
            Check(!vm.Settings.EmailRetrieval.HasFolderNote, vm.Settings.EmailRetrieval.FolderNoteText);
            foreach (var section in Sections)
            {
                vm.OpenSettingsSection(section);
                Pump();
                var chinese = w.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.FindAncestorOfType<SettingsPage>() is not null && (t.Text ?? "").Any(c => c is >= '一' and <= '龥')).Select(t => t.Text).Where(t => t is not ("陈老师" or "中文")).ToList();   // a sender of the sample data, and the name of the other language
                Check(chinese.Count == 0, $"{section}: Chinese on the English page: {string.Join(" | ", chinese)}");
            }
        });
    }
}
