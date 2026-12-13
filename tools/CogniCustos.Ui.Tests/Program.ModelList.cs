using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 39, Z13c (the built-in model list asks before a download, closes, switches) and Z7 R6 (the licence line).</summary>
internal static partial class Program
{
    private static readonly LocalModelOption[] ListedModels =
    [
        new("m-small", "Qwen2.5 0.5B", "0.4 GB", false, false, SizeGb: 0.4),
        new("m-used", "Qwen2.5 1.5B", "1.0 GB", true, true, OnDisk: true, SizeGb: 1.0),
        new("m-other", "Qwen2.5 3B", "2.0 GB", false, false, "Licence: Made-up Licence. It differs from the built-in model's licence; read the model page before downloading.", SizeGb: 2.0),
        new("m-here", "Qwen2.5 7B", "4.7 GB", false, false, OnDisk: true, SizeGb: 4.7)
    ];

    private static void ModelListTests()
    {
        Test("model_list_asks_before_a_download_and_cancel_installs_nothing", (_, _) =>
        {
            foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
            {
                Localizer.SetLanguage(lang);
                var source = new RecordingSource();
                var shell = new ShellViewModel(source);
                Pump();
                var model = shell.Settings.Model;
                model.RefreshModelChoices(ListedModels, "m-used");
                model.OpenModelPicker();

                model.PickModelCommand.Execute(ListedModels[0]);
                Pump();
                var expected = lang == Localizer.Chinese ? "下载 Qwen2.5 0.5B（约 0.4 GB）到这台电脑？" : "Download Qwen2.5 0.5B (about 0.4 GB) to this computer?";
                Check(model.IsDownloadAskOpen && model.DownloadAskText == expected, $"{lang}: the question is '{model.DownloadAskText}'");
                Check(model.DownloadLabel == (lang == Localizer.Chinese ? "下载" : "Download") && model.CancelLabel == (lang == Localizer.Chinese ? "取消" : "Cancel"),
                    $"{lang}: buttons '{model.DownloadLabel}' '{model.CancelLabel}'");
                Check(model.DownloadAskNote.Length == 0, $"{lang}: a licence line for a model without one");
                model.CancelDownloadCommand.Execute(null);
                Pump();
                Check(!model.IsDownloadAskOpen && model.IsModelPickerOpen, $"{lang}: after Cancel the window is {model.IsDownloadAskOpen}, the list {model.IsModelPickerOpen}");
                Check(source.InstallCalls == 0, $"{lang}: Cancel still installed ({source.InstallCalls})");

                // the licence line is in the question too
                model.PickModelCommand.Execute(ListedModels[2]);
                Check(model.DownloadAskNote == ListedModels[2].LicenceNote, $"{lang}: the question lost the licence line '{model.DownloadAskNote}'");
                model.CancelDownloadCommand.Execute(null);

                // the recommended row is asked too
                model.RefreshModelChoices([ListedModels[0] with { Recommended = true }, ListedModels[1] with { Recommended = false }], "m-small");
                model.UseRecommendedCommand.Execute(null);
                Check(model.IsDownloadAskOpen && model.PendingDownload?.Id == "m-small", $"{lang}: the recommended row did not ask");
                model.CancelDownloadCommand.Execute(null);
                Check(source.InstallCalls == 0, $"{lang}: the recommended row installed without asking");
            }

            Localizer.SetLanguage(Localizer.Chinese);
        });

        Test("model_list_close_and_the_ticked_row_only_close_and_a_file_here_only_switches", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            Pump();
            var model = shell.Settings.Model;
            model.RefreshModelChoices(ListedModels, "m-used");

            model.OpenModelPicker();
            model.CloseModelPickerCommand.Execute(null);
            Check(!model.IsModelPickerOpen, "Close left the list open");
            Check(model.ClosePickerLabel == Localizer.Get("Settings.Model.ClosePicker") && model.ClosePickerLabel.Length > 0, "the Close button has no text");

            model.OpenModelPicker();
            model.PickModelCommand.Execute(ListedModels[1]);
            Pump();
            Check(!model.IsModelPickerOpen && !model.IsDownloadAskOpen, "the ticked row did not just close the list");
            Check(source.InstallCalls == 0, $"the ticked row installed ({source.InstallCalls})");

            model.OpenModelPicker();
            model.PickModelCommand.Execute(ListedModels[3]);
            for (var i = 0; i < 12; i++)
            {
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                System.Threading.Thread.Sleep(16);
            }

            Check(!model.IsDownloadAskOpen, "a file already here was asked about");
            Check(source.InstallCalls == 1, $"a file already here was not switched to ({source.InstallCalls})");
        });

        Test("model_list_shows_the_licence_line_and_the_question_window", (vm, w) =>
        {
            if (!vm.IsSettingsActive) vm.ToggleSettingsCommand.Execute(null);
            vm.Settings.Selected = vm.Settings.Sections.First(section => section.Key == "Section.Model");
            vm.Settings.Model.RefreshModelChoices(ListedModels, "m-used");
            vm.Settings.Model.OpenModelPicker();
            Pump();
            var notes = w.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "ModelLicenceNote" && t.IsEffectivelyVisible).ToList();
            var all = w.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Name == "ModelLicenceNote").ToList();
            var close = w.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "ModelPickerClose").ToList();
            Check(notes.Count == 1 && notes[0].Text == ListedModels[2].LicenceNote,
                $"{notes.Count} licence lines shown of {all.Count} ({string.Join("|", all.Select(t => t.IsVisible + ":" + t.Text))}); close {close.Count} {close.FirstOrDefault()?.IsEffectivelyVisible}; page {vm.CurrentPage} settings {vm.IsSettingsActive}");
            Check(w.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "ModelPickerClose" && b.IsEffectivelyVisible), "no Close button by the list title");

            vm.Settings.Model.PickModelCommand.Execute(ListedModels[0]);
            Pump();
            Check(w.GetVisualDescendants().OfType<Border>().Any(b => b.Name == "ModelDownloadAsk" && b.IsEffectivelyVisible), "the question window is not on screen");
            vm.Settings.Model.CancelDownloadCommand.Execute(null);
            vm.Settings.Model.CloseModelPicker();
            Pump();
            if (vm.IsSettingsActive) vm.ToggleSettingsCommand.Execute(null);
            Pump();
        });
    }
}
