using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 49, 5-4: 搬到另一台电脑, and a chosen data folder that already holds data.</summary>
internal static partial class Program
{
    private static void DataMoveTests()
    {
        void With(Action<DemoShellDataSource, ShellViewModel, ShellWindow> body)
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                shell.OpenSettingsSection("Section.Storage");
                PumpUntil(() => !shell.Settings.Storage.IsCounting, "the count");
                body(source, shell, window);
            }
            finally
            {
                source.MoveHold?.Set();
                window.Close();
                Pump();
            }
        }

        static void Press(ShellWindow window, string name)
        {
            var button = Find<Button>(window, name);
            button.BringIntoView();
            Pump();
            Check(button.IsEffectivelyVisible && button.IsEffectivelyEnabled, $"{name} cannot be pressed");
            var at = Rect(button, window).Center;
            window.MouseDown(at, MouseButton.Left);
            window.MouseUp(at, MouseButton.Left);
            Pump();
        }

        Test("data_folder_with_data_is_asked_about_and_only_use_it_changes_the_setting", (_, _) => With((source, shell, window) =>
        {
            foreach (var lang in new[] { Localizer.English, Localizer.Chinese })
            {
                shell.SetLanguageCommand.Execute(lang);
                Pump();
                var storage = shell.Settings.Storage;
                source.FolderLook = new DataFolderLook(DataFolderKind.HasData, 12, 1, 3, new DateTime(DateTime.Today.Year, 12, 1, 9, 5, 0));
                source.MoveAsked.Clear();
                storage.DataRootText = @"D:\made-up\from-the-other";
                Press(window, "DataRootApply");
                PumpUntil(() => storage.AsksToUse, "the question");
                var question = Find<TextBlock>(window, "DataRootQuestion").Text ?? "";
                foreach (var part in lang == Localizer.English ? new[] { "12 events", "1 task,", "3 materials", "Use it?" } : ["12 条日程", "1 条任务", "3 份资料", "用它？"])
                    Check(question.Contains(part, StringComparison.Ordinal), $"{lang}: the question reads '{question}'");
                Check(!storage.IsCopying && !storage.HasStatus, $"{lang}: it copies, or says '{storage.Status}', while it asks");

                // not used: nothing was asked for, and the box shows the folder in use again
                Press(window, "DataRootLeave");
                Check(!storage.AsksToUse && storage.DataRootText == storage.DataRootCurrent && source.MoveAsked.All(a => !a.StartsWith("use", StringComparison.Ordinal)), $"{lang}: 「不用」 did something");

                storage.DataRootText = @"D:\made-up\from-the-other";
                Press(window, "DataRootApply");
                PumpUntil(() => storage.AsksToUse, "the question again");
                Press(window, "DataRootUse");
                Check(source.MoveAsked.Count(a => a == @"use D:\made-up\from-the-other") == 1 && !storage.AsksToUse, $"{lang}: asked {string.Join(" | ", source.MoveAsked)}");
                Check(storage.Status == string.Format(Localizer.Get("DataFolder.Used"), storage.DataRootCurrent), $"{lang}: it says '{storage.Status}'");

                // a newer or a broken one is not used, and the line says why
                foreach (var (kind, key) in new[] { (DataFolderKind.Newer, "DataFolder.Newer"), (DataFolderKind.Unreadable, "DataFolder.Unreadable") })
                {
                    source.FolderLook = new DataFolderLook(kind);
                    storage.ApplyDataRootCommand.Execute(null);
                    PumpUntil(() => storage.Status == Localizer.Get(key), $"{lang}: the reason for {kind}");
                    Check(!storage.AsksToUse && !storage.IsCopying, $"{lang}: {kind} is asked about");
                }
            }
        }));

        Test("data_move_shows_what_goes_copies_once_and_says_where", (_, _) => With((source, shell, window) =>
        {
            var move = shell.Settings.Storage.Move;
            source.MoveHold = new ManualResetEventSlim(false);
            _ = move.ChosenAsync(@"E:\");
            PumpUntil(() => move.IsReady, "the plan");
            PumpUntil(() => Rect(Find<Button>(window, "MoveStart"), window).Bottom <= window.Height, "the page to scroll to the plan");
            var section = Find<SettingsMove>(window, "SettingsMoveSection");
            List<string> Drawn() => section.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();
            foreach (var text in new[] { @"Copy to: E:\", "Calendar, tasks, knowledge base and AI notes: 12.0 MB", "Take the original files of your materials too: 14 files, 82.5 MB",
                         "Original files that cannot be found: 2 files. Everything else is copied.", @"E:\made-up\Tutorial 5 answers.docx", Localizer.Get("DataMove.NotTaken") })
                Check(Drawn().Contains(text), $"'{text}' is not drawn: {string.Join(" | ", Drawn())}");
            Check(section.GetVisualDescendants().OfType<Button>().Count(b => b.IsEffectivelyVisible && b.Classes.Contains("filled")) == 1, "not one filled button");
            Check(move.WithMaterials && !Drawn().Contains(move.LeavesMaterialsText), "the originals are not ticked at first");
            move.WithMaterials = false;
            Pump();
            Check(Drawn().Contains(move.LeavesMaterialsText), "unticked, what that means is not said");
            move.WithMaterials = true;

            Press(window, "MoveStart");
            PumpUntil(() => move.BusyText == string.Format(Localizer.Get("DataMove.Copying"), 40), "the progress");
            Check(!move.StartCommand.CanExecute(null) && !move.PickCommand.CanExecute(null), "a second copy can start");
            move.StartCommand.Execute(null);
            _ = move.ChosenAsync(@"F:\");
            shell.SetLanguageCommand.Execute(Localizer.Chinese);
            Pump();
            Check(Drawn().Contains("正在复制和核对…（40%）"), "the progress does not follow the language");
            source.MoveHold.Set();
            PumpUntil(() => move.HasResult, "the copy");
            Check(source.MoveAsked.SequenceEqual([@"plan E:\", "move True"]), $"asked {string.Join(" | ", source.MoveAsked)}");
            Check(move.ResultText.Contains("42 条日程、1 条任务、16 份资料", StringComparison.Ordinal) && move.ResultText.Contains("CogniCustos-2026-12-23", StringComparison.Ordinal), $"it says '{move.ResultText}'");
            Check(!move.ShowsPlan, "the plan stays after the copy");
            Press(window, "MoveOpen");
            Check(source.OpenedFolders.Count == 1 && source.OpenedFolders[0].Item1 == @"E:\CogniCustos-2026-12-23", "the folder does not open");
        }));

        Test("data_move_cancel_too_little_room_and_a_failure_are_said", (_, _) => With((source, shell, window) =>
        {
            var move = shell.Settings.Storage.Move;
            source.MovePlan = source.MovePlan with { Free = 20_971_520 };
            _ = move.ChosenAsync(@"E:\");
            PumpUntil(() => move.IsReady, "the plan");
            Check(move.HasRoomText && !move.StartCommand.CanExecute(null) && Find<TextBlock>(window, "MoveRoom").IsEffectivelyVisible, "too little room is not said, or the copy can start");
            move.WithMaterials = false;
            Pump();
            Check(!move.HasRoomText && move.StartCommand.CanExecute(null), "without the originals it fits, and still cannot start");
            Press(window, "MoveCancel");
            Check(!move.ShowsPlan && !move.HasResult && source.MoveAsked.All(a => !a.StartsWith("move", StringComparison.Ordinal)), "取消 before the copy did more than close the panel");

            source.MovePlan = source.MovePlan with { Free = null };
            source.MoveHold = new ManualResetEventSlim(false);
            _ = move.ChosenAsync(@"E:\");
            PumpUntil(() => move.IsReady, "the plan again");
            Check(move.WithMaterials, "a new choice does not start ticked");
            Press(window, "MoveStart");
            PumpUntil(() => source.MoveAsked.Contains("move True"), "the copy to start");
            Press(window, "MoveCancel");
            PumpUntil(() => move.HasResult, "the cancel");
            Check(move.ResultFailed && move.ResultText == Localizer.Get("DataMove.Problem.Cancelled") && !move.CanOpen, $"cancelled, it says '{move.ResultText}'");

            source.MovePlan = source.MovePlan with { Problem = "DataMove.Problem.Inside" };
            _ = move.ChosenAsync(@"C:\made-up\CogniCustos\x");
            PumpUntil(() => move.HasResult && !move.IsBusy, "the refusal");
            Check(!move.ShowsPlan && Find<TextBlock>(window, "MoveFailed") is { IsEffectivelyVisible: true } line && line.Text == Localizer.Get("DataMove.Problem.Inside"), "a place inside the data folder is not refused in words");
        }));
    }
}
