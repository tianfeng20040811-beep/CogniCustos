using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 45, 1-7 A: Settings › 存储与数据.</summary>
internal static partial class Program
{
    private static void StorageTests()
    {
        Test("storage_lists_six_kinds_counted_in_the_background_and_holds_the_data_folder_block", (_, _) =>
        {
            var hold = new ManualResetEventSlim(false);
            var source = new DemoShellDataSource { StorageHold = hold };
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                var storage = shell.Settings.Storage;
                Check(storage.Kinds.Select(r => r.Kind).SequenceEqual([StorageKind.Data, StorageKind.Raw, StorageKind.PortalFiles,
                    StorageKind.ReaderText, StorageKind.Process, StorageKind.Models]), $"the kinds are {string.Join(", ", storage.Kinds.Select(r => r.Kind))}");

                foreach (var lang in new[] { Localizer.English, Localizer.Chinese })
                {
                    shell.SetLanguageCommand.Execute(lang);
                    shell.OpenSettingsSection("Section.General");
                    Pump();
                    hold.Reset();
                    var counted = source.StorageCounted;
                    shell.OpenSettingsSection("Section.Storage");
                    Pump();
                    Check(shell.Settings.ShowStorage && !shell.Settings.ShowPlaceholder, $"{lang}: 存储与数据 is not shown");
                    Check(shell.Settings.SelectedTitle == (lang == Localizer.Chinese ? "存储与数据" : "Storage and data"),
                        $"{lang}: the title is '{shell.Settings.SelectedTitle}'");

                    // still counting: every size says so, no button works, and the window is not held (this test keeps pumping it)
                    var section = Find<Control>(window, "SettingsStorageSection");
                    var kinds = Find<ItemsControl>(window, "StorageKinds");
                    Check(storage.IsCounting && storage.Kinds.All(r => r.SizeText == Localizer.Get("Storage.Counting")),
                        $"{lang}: while counting the sizes read {string.Join(" | ", storage.Kinds.Select(r => r.SizeText))}");
                    var drawnWhileCounting = kinds.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();
                    Check(drawnWhileCounting.Count(t => t == Localizer.Get("Storage.Counting")) == 6, $"{lang}: 「正在算…」 is not drawn six times");
                    Check(kinds.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "StorageAction").All(b => !b.IsEffectivelyEnabled),
                        $"{lang}: a button works while counting");
                    hold.Set();
                    PumpUntil(() => !storage.IsCounting, "the count");
                    Check(source.StorageCounted == counted + 1, $"{lang}: opening the section counted {source.StorageCounted - counted} times");

                    var records = string.Format(Localizer.Get("Storage.Records"), 2);
                    var data = Localizer.Get("Storage.Base.Data");
                    (StorageKind Kind, string Size, string Where)[] expected =
                    [
                        (StorageKind.Data, "12.0 MB", data + " › state"),
                        (StorageKind.Raw, "240 KB", data + " › state › raw"),
                        (StorageKind.PortalFiles, "48.0 MB", data + " › portal-files"),
                        (StorageKind.ReaderText, "36 KB", data + " › state › reader-ocr"),
                        (StorageKind.Process, records, data + " › state"),
                        (StorageKind.Models, "1.73 GB", data + " › models"),
                    ];
                    var drawn = kinds.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();
                    foreach (var (kind, size, where) in expected)
                    {
                        var row = storage.Row(kind);
                        Check(row.SizeText == size && row.WhereText == where, $"{lang}: {kind} reads {row.SizeText} | {row.WhereText}");
                        foreach (var text in new[] { row.Name, size, where, row.Note })
                            Check(drawn.Contains(text), $"{lang}: '{text}' ({kind}) is not drawn");
                    }

                    // no whole path in the table (design 53, #5), though the portal's folder is known to the row
                    Check(drawn.All(t => !t.Contains(":\\", StringComparison.Ordinal)), $"{lang}: a path is drawn: {drawn.FirstOrDefault(t => t.Contains(":\\", StringComparison.Ordinal))}");
                    Check(storage.Row(StorageKind.PortalFiles).Facts?.Folder == @"C:\made-up\CogniCustos\portal-files", $"{lang}: the portal row does not know its folder");

                    // the clears that exist elsewhere, and what has none
                    Check(storage.Row(StorageKind.Data) is { HasAction: false }, $"{lang}: the data file has a button");
                    Check(storage.Row(StorageKind.Raw).ActionText == Localizer.Get("Storage.Clear")
                          && storage.Row(StorageKind.PortalFiles).ActionText == Localizer.Get("Storage.OpenFolder")
                          && storage.Row(StorageKind.Process).ActionText == Localizer.Get("Sandbox.Clear"),
                        $"{lang}: the buttons read {string.Join(" | ", storage.Kinds.Select(r => r.ActionText))}");
                    Check(kinds.GetVisualDescendants().OfType<Button>().Count(b => b.Name == "StorageAction" && b.IsEffectivelyVisible && b.IsEffectivelyEnabled) == 4,
                        $"{lang}: not four working buttons on the table");

                    // 数据目录与更新, moved here as it was; 隐私设置 keeps a link
                    foreach (var name in new[] { "DataRootApply", "CheckUpdate" })
                    {
                        var button = Find<Button>(window, name);
                        Check(button.IsEffectivelyVisible && button.GetVisualAncestors().Contains(section), $"{lang}: {name} is not on 存储与数据");
                    }

                    Check(drawn.Count > 0 && section.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == storage.Header),
                        $"{lang}: the heading 数据目录与更新 is not drawn");
                }

                // the language changes on an open section without counting again
                var before = source.StorageCounted;
                shell.SetLanguageCommand.Execute(Localizer.English);
                Pump();
                Check(storage.Row(StorageKind.ReaderText).Name == "Text read from scans and pictures" && source.StorageCounted == before,
                    $"switching the language reads '{storage.Row(StorageKind.ReaderText).Name}', counted {source.StorageCounted - before} more");

                // settings closed and opened again on 存储与数据: counted again
                shell.ToggleSettingsCommand.Execute(null);
                Pump();
                shell.ToggleSettingsCommand.Execute(null);
                PumpUntil(() => source.StorageCounted > before && !storage.IsCounting, "the count after opening settings again");
            }
            finally
            {
                hold.Set();
                window.Close();
                Pump();
            }
        });

        Test("storage_scanned_text_clears_with_two_presses_and_its_row_goes_to_zero", (vm, w) =>
        {
            var storage = vm.Settings.Storage;
            long clock = 1_000_000;
            storage.Ticks = () => clock;
            vm.OpenSettingsSection("Section.Storage");
            PumpUntil(() => !storage.IsCounting, "the count");
            var row = storage.Row(StorageKind.ReaderText);
            var button = Find<ItemsControl>(w, "StorageKinds").GetVisualDescendants().OfType<Button>()
                .First(b => b.Name == "StorageAction" && ReferenceEquals(b.DataContext, row));
            Check(button.IsEffectivelyEnabled && row.SizeText == "36 KB", $"the row reads {row.SizeText}");

            // one press only arms it and says what goes; 取消 puts it back
            button.Command!.Execute(null);
            Pump();
            Check(row.Armed && row.ActionText == Localizer.Get("Storage.ReaderText.Armed") && row.WarnText == string.Format(Localizer.Get("Storage.ReaderText.Warn"), 2),
                $"one press reads {row.ActionText} | {row.WarnText}");
            Check(row.SizeText == "36 KB" && !storage.IsCounting, "one press cleared something");
            var cancel = Find<ItemsControl>(w, "StorageKinds").GetVisualDescendants().OfType<Button>()
                .First(b => b.Name == "StorageCancel" && ReferenceEquals(b.DataContext, row));
            Check(cancel.IsEffectivelyVisible && (string?)cancel.Content == Localizer.Get("Dialog.Cancel"), "取消 is not beside the armed button");
            cancel.Command!.Execute(null);
            Pump();
            Check(!row.Armed && row.ActionText == Localizer.Get("Storage.Clear"), "取消 did not put it back");

            // only one button is armed at a time
            button.Command!.Execute(null);
            storage.Row(StorageKind.Process).ActionCommand.Execute(null);
            Pump();
            Check(!row.Armed && storage.Row(StorageKind.Process).Armed, "two buttons are armed at once");
            storage.Row(StorageKind.Process).Disarm();

            // the second press of a double click only arms (design 53, #11); a press after the double-click time clears
            button.Command!.Execute(null);
            button.Command!.Execute(null);
            Pump();
            Check(row.Armed && row.SizeText == "36 KB" && vm.Toast != Localizer.Get("Storage.ReaderText.Cleared"), "two presses at once cleared the text");
            clock += 1000;
            button.Command!.Execute(null);
            Pump();
            Check(vm.Toast == Localizer.Get("Storage.ReaderText.Cleared"), $"the clear says '{vm.Toast}'");
            PumpUntil(() => !storage.IsCounting, "the count after the clear");
            Check(row.SizeText == "0 KB" && !row.CanAct && !button.IsEffectivelyEnabled, $"after the clear the row reads {row.SizeText}, button on {button.IsEffectivelyEnabled}");

            // leaving the section puts an armed button back
            storage.Row(StorageKind.Process).ActionCommand.Execute(null);
            vm.OpenSettingsSection("Section.General");
            Pump();
            Check(!storage.Row(StorageKind.Process).Armed, "an armed button stayed armed after leaving the section");
        });

        Test("storage_ai_records_clear_with_the_ai_notes_words_and_two_presses", (vm, _) =>
        {
            var storage = vm.Settings.Storage;
            long clock = 1_000_000;
            storage.Ticks = () => clock;
            vm.OpenSettingsSection("Section.Storage");
            PumpUntil(() => !storage.IsCounting, "the count");
            var row = storage.Row(StorageKind.Process);
            Check(row.SizeText == string.Format(Localizer.Get("Storage.Records"), 2) && row.CanAct, $"the records read {row.SizeText}");
            row.ActionCommand.Execute(null);
            Pump();
            Check(row.ActionText == Localizer.Get("Sandbox.Clear.Armed") && row.WarnText == string.Format(Localizer.Get("Sandbox.Clear.Warn"), 2)
                  && row.CancelText == Localizer.Get("Sandbox.Clear.Cancel"), $"the confirmation is not AI 笔记's: {row.ActionText} | {row.WarnText} | {row.CancelText}");
            clock += 1000;
            row.ActionCommand.Execute(null);
            Pump();
            Check(vm.Toast == string.Format(Localizer.Get("Sandbox.Cleared"), 2), $"the clear says '{vm.Toast}'");
            PumpUntil(() => !storage.IsCounting, "the count after the clear");
            Check(row.SizeText == string.Format(Localizer.Get("Storage.Records"), 0) && !row.CanAct, $"after the clear the records read {row.SizeText}");
            vm.ToggleSettingsCommand.Execute(null);
            vm.Navigate(NavPage.Sandbox);
            Pump();
            Check(vm.Sandbox.Requests.Count == 0, $"AI 笔记 still lists {vm.Sandbox.Requests.Count} records");
        });

        Test("storage_read_text_asks_with_the_privacy_dialog_and_its_row_goes_to_zero", (vm, _) =>
        {
            var storage = vm.Settings.Storage;
            vm.OpenSettingsSection("Section.Storage");
            PumpUntil(() => !storage.IsCounting, "the count");
            var row = storage.Row(StorageKind.Raw);
            Check(row.SizeText == "240 KB" && row.CanAct, $"the text read reads {row.SizeText}");
            row.ActionCommand.Execute(null);
            Pump();
            Check(vm.Dialog.IsOpen && vm.Dialog.Kind == DialogKind.ReadTextClear && vm.Dialog.Body == string.Format(Localizer.Get("Privacy.ClearRead.Body"), 3, 1, string.Empty), // merge with design 55, R29: the files' sentence, none in the demo
                $"the clear did not ask with 隐私设置's dialog: {vm.Dialog.Kind} {vm.Dialog.Body}");
            vm.Dialog.Buttons.Single(b => b.Danger).Command.Execute(null);
            Pump();
            Check(vm.Toast == string.Format(Localizer.Get("Privacy.ClearRead.Done"), 3, 1), $"the clear says '{vm.Toast}'");
            PumpUntil(() => !storage.IsCounting && row.SizeText == "0 KB", "the count after the clear");
            Check(!row.CanAct && !vm.Settings.Privacy.HasReadText, "the text is still counted after the clear");
        });

        Test("storage_models_keep_the_one_in_use_and_delete_another_with_two_presses", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                var storage = shell.Settings.Storage;
                long clock = 1_000_000;
                storage.Ticks = () => clock;
                shell.OpenSettingsSection("Section.Storage");
                PumpUntil(() => !storage.IsCounting, "the count");
                Check(storage.Models.Count == 2, $"{storage.Models.Count} models are listed");
                var used = storage.Models.Single(m => m.InUse);
                var other = storage.Models.Single(m => !m.InUse);
                // every row has the list in its template; only 下载的模型's has models in it
                var list = window.GetVisualDescendants().OfType<ItemsControl>()
                    .First(i => i.Name == "StorageModels" && (i.DataContext as StorageKindRow)?.Kind == StorageKind.Models);
                Button Delete(DownloadedModelRow m) => list.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ModelDelete" && ReferenceEquals(b.DataContext, m));
                TextBlock InUse(DownloadedModelRow m) => list.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "ModelInUse" && ReferenceEquals(t.DataContext, m));
                Check(!Delete(used).IsEffectivelyVisible && InUse(used).IsEffectivelyVisible && InUse(used).Text == Localizer.Get("Storage.Models.InUse")
                      && !used.DeleteCommand.CanExecute(null), "the model in use can be deleted, or does not say it is in use");
                Check(Delete(other).IsEffectivelyVisible && !InUse(other).IsEffectivelyVisible && other.SizeText == "547.4 MB", $"the other model reads {other.SizeText}");
                Check(source.DeleteDownloadedModel(used.Id) == Localizer.Get("Storage.Models.InUseRefused"), "the source deletes the model in use");

                Delete(other).Command!.Execute(null);
                Pump();
                Check(other.Armed && other.DeleteText == Localizer.Get("Storage.Models.Armed") && other.WarnText == string.Format(Localizer.Get("Storage.Models.Warn"), "547.4 MB")
                      && storage.Models.Count == 2, $"one press reads {other.DeleteText} | {other.WarnText}");
                clock += 1000;
                Delete(other).Command!.Execute(null);
                Pump();
                Check(shell.Toast == string.Format(Localizer.Get("Storage.Models.Deleted"), "Whisper large-v3-turbo", "547.4 MB"), $"the delete says '{shell.Toast}'");
                PumpUntil(() => !storage.IsCounting, "the count after the delete");
                Check(storage.Models.Count == 1 && storage.Models[0].InUse && storage.Row(StorageKind.Models).SizeText == "1.19 GB",
                    $"after the delete {storage.Models.Count} models, the row reads {storage.Row(StorageKind.Models).SizeText}");
                Check(!window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Name == "StorageNoModels" && t.IsEffectivelyVisible),
                    "「还没有下载过」 shows with a model there");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("storage_portal_files_open_their_folder_and_have_no_clear", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                var storage = shell.Settings.Storage;
                shell.OpenSettingsSection("Section.Storage");
                PumpUntil(() => !storage.IsCounting, "the count");
                var row = storage.Row(StorageKind.PortalFiles);
                row.ActionCommand.Execute(null);
                row.ActionCommand.Execute(null);
                Pump();
                Check(source.OpenedFolders.Count == 2 && source.OpenedFolders.All(f => f.Folder == @"C:\made-up\CogniCustos\portal-files") && !row.Armed,
                    $"打开文件夹 opened {string.Join(", ", source.OpenedFolders.Select(f => f.Folder))}, armed {row.Armed}");

                // a folder the student chose is named as that, not as a path
                Check(source.SetPortalFilesRoot(@"C:\made-up\Portal") is null, "the demo did not take the folder");
                shell.OpenSettingsSection("Section.General");
                shell.OpenSettingsSection("Section.Storage");
                PumpUntil(() => !storage.IsCounting, "the count");
                Check(row.WhereText == Localizer.Get("Storage.Base.Chosen") && row.Facts?.Folder == @"C:\made-up\Portal", $"a chosen folder reads {row.WhereText}");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("storage_clear_and_delete_double_clicked_only_arm", (_, _) =>
        {
            // design 53, #11: a double click does it once; on a two-press button that is arming, never the deleting
            foreach (var (w, h, lang) in new[] { (884, 510, "zh"), (1280, 720, "en") })
            {
                var source = new DemoShellDataSource();
                var shell = new ShellViewModel(source);
                shell.ApplyLanguage(lang);
                var window = new ShellWindow(shell) { Width = w, Height = h };
                window.Show();
                Pump();
                try
                {
                    var where = $"{w}x{h} {lang}";
                    var storage = shell.Settings.Storage;
                    shell.OpenSettingsSection("Section.Storage");
                    PumpUntil(() => !storage.IsCounting, "the count");

                    void DoubleClick(Control target)
                    {
                        target.BringIntoView();
                        Pump();
                        var at = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
                        window.MouseDown(at, MouseButton.Left);
                        window.MouseUp(at, MouseButton.Left);
                        Pump();
                        window.MouseDown(at, MouseButton.Left);
                        window.MouseUp(at, MouseButton.Left);
                        Pump();
                    }

                    var row = storage.Row(StorageKind.ReaderText);
                    DoubleClick(window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "StorageAction" && ReferenceEquals(b.DataContext, row)));
                    Check(row.Armed && row.SizeText == "36 KB" && shell.Toast != Localizer.Get("Storage.ReaderText.Cleared"),
                        $"{where}: a double click on 清除 left armed {row.Armed}, the row {row.SizeText}");
                    row.Disarm();

                    var other = storage.Models.Single(m => !m.InUse);
                    DoubleClick(window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ModelDelete" && ReferenceEquals(b.DataContext, other)));
                    Check(other.Armed && storage.Models.Count == 2 && source.DownloadedModels().Count == 2,
                        $"{where}: a double click on 删除 left armed {other.Armed}, {source.DownloadedModels().Count} models");
                }
                finally
                {
                    window.Close();
                    Pump();
                }
            }
        });

        Test("storage_no_models_says_what_comes_here_and_links_to_model_configuration", (_, _) =>
        {
            // design 53, #4: not only "none yet": what comes here, and the one next step
            var source = new DemoShellDataSource();
            source.SetDownloadedModels([]);
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 884, Height = 510 };
            window.Show();
            Pump();
            try
            {
                foreach (var lang in new[] { Localizer.Chinese, Localizer.English })
                {
                    shell.SetLanguageCommand.Execute(lang);
                    shell.OpenSettingsSection("Section.General");
                    shell.OpenSettingsSection("Section.Storage");
                    PumpUntil(() => !shell.Settings.Storage.IsCounting, "the count");
                    var none = window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "StorageNoModels" && t.IsEffectivelyVisible);
                    Check(none.Text == Localizer.Get("Storage.Models.None") && none.Text!.Contains(Localizer.Get("Section.Model"), StringComparison.Ordinal),
                        $"{lang}: nothing downloaded reads '{none.Text}'");
                    // every row has the link in its template; only 下载的模型's shows it
                    var link = window.GetVisualDescendants().OfType<Button>()
                        .First(b => b.Name == "StorageToModels" && (b.DataContext as StorageKindRow)?.Kind == StorageKind.Models);
                    Check(link.IsEffectivelyVisible && (string?)link.Content == Localizer.Get("Storage.Models.ToModels"), $"{lang}: no link to 模型配置");
                    Check(shell.Settings.Storage.Row(StorageKind.Models).SizeText == "0 KB", $"{lang}: the row reads {shell.Settings.Storage.Row(StorageKind.Models).SizeText}");
                    Check(link.Command is not null, $"{lang}: the link does nothing");
                    link.Command!.Execute(null);
                    Pump();
                    Check(shell.Settings.ShowModelConfiguration, $"{lang}: the link opened {shell.Settings.Selected?.Key}");
                }

                // with models, neither shows
                source.SetDownloadedModels(DemoShellDataSource.ManyModels);
                shell.OpenSettingsSection("Section.Storage");
                PumpUntil(() => !shell.Settings.Storage.IsCounting, "the count");
                Check(shell.Settings.Storage.Models.Count == 5
                      && !window.GetVisualDescendants().OfType<Control>().Any(c => c.Name is "StorageNoModels" or "StorageToModels" && c.IsEffectivelyVisible),
                    "「还没有」 or its link shows with models there");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("storage_keyboard_goes_down_the_table_and_enter_presses", (_, _) =>
        {
            // design 53, #25: Tab follows the table from top to bottom; Enter presses (a two-press clear takes two Enters)
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 884, Height = 510 };
            window.Show();
            Pump();
            try
            {
                var storage = shell.Settings.Storage;
                long clock = 1_000_000;
                storage.Ticks = () => clock;
                shell.OpenSettingsSection("Section.Storage");
                PumpUntil(() => !storage.IsCounting, "the count");
                Button Action(StorageKind kind) => window.GetVisualDescendants().OfType<Button>()
                    .First(b => b.Name == "StorageAction" && (b.DataContext as StorageKindRow)?.Kind == kind);
                var turbo = storage.Models.Single(m => !m.InUse);
                var order = new (string What, Button Button)[]
                {
                    ("读到的原文", Action(StorageKind.Raw)), ("门户", Action(StorageKind.PortalFiles)), ("扫描页", Action(StorageKind.ReaderText)),
                    ("AI 的记录", Action(StorageKind.Process)),
                    ("删除 turbo", window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "ModelDelete" && ReferenceEquals(b.DataContext, turbo))),
                };
                order[0].Button.Focus();
                Pump();
                for (var i = 1; i < order.Length; i++)
                {
                    window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                    Pump();
                    var focused = window.FocusManager?.GetFocusedElement() as Control;
                    Check(ReferenceEquals(focused, order[i].Button),
                        $"Tab after {order[i - 1].What} went to {focused?.GetType().Name} '{focused?.Name}' {(focused as ContentControl)?.Content}, not {order[i].What}");
                }

                var reader = storage.Row(StorageKind.ReaderText);
                order[2].Button.Focus();
                Pump();
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                Pump();
                Check(reader.Armed && reader.SizeText == "36 KB", "Enter did not arm 清除");
                clock += 1000;
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                Pump();
                PumpUntil(() => !storage.IsCounting && reader.SizeText == "0 KB", "the clear by Enter");
            }
            finally
            {
                window.Close();
                Pump();
            }
        });

        Test("storage_privacy_link_double_clicked_opens_the_section_and_presses_nothing_there", (_, _) =>
        {
            foreach (var (w, h, lang) in new[] { (884, 510, "zh"), (884, 510, "en"), (1280, 720, "zh"), (1280, 720, "en") })
            {
                var source = new DemoShellDataSource();
                var shell = new ShellViewModel(source);
                shell.ApplyLanguage(lang);
                var window = new ShellWindow(shell) { Width = w, Height = h };
                window.Show();
                Pump();
                var clicked = new List<string>();
                window.AddHandler(Button.ClickEvent, (_, e) => clicked.Add((e.Source as Control)?.Name ?? "?"), Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
                try
                {
                    var where = $"{w}x{h} {lang}";
                    shell.OpenSettingsSection("Section.Privacy");
                    Pump();
                    // 存储与数据 has not been shown yet, so its buttons may not be made at all: none of them is on screen
                    Check(!window.GetVisualDescendants().OfType<Button>().Any(b => b.Name is "DataRootApply" or "CheckUpdate" or "OpenUpdates" && b.IsEffectivelyVisible),
                        $"{where}: 数据目录与更新 is still on 隐私设置");
                    var link = Find<Button>(window, "PrivacyToStorage");
                    Check(link.IsEffectivelyVisible && (string?)link.Content == Localizer.Get("Privacy.ToStorage"), $"{where}: the link is not there");
                    link.BringIntoView();
                    Pump();
                    var at = link.TranslatePoint(new Point(link.Bounds.Width / 2, link.Bounds.Height / 2), window)!.Value;
                    clicked.Clear();
                    window.MouseDown(at, MouseButton.Left);
                    window.MouseUp(at, MouseButton.Left);
                    for (var i = 0; i < 6; i++) Pump();
                    window.MouseDown(at, MouseButton.Left);
                    window.MouseUp(at, MouseButton.Left);
                    Pump();
                    Check(shell.Settings.ShowStorage, $"{where}: the link opened {shell.Settings.Selected?.Key}");
                    Check(clicked.Count == 1 && clicked[0] == "PrivacyToStorage", $"{where}: clicked {string.Join(" + ", clicked)}");
                    PumpUntil(() => !shell.Settings.Storage.IsCounting, "the count");
                    Check(!shell.Dialog.IsOpen && source.OpenedFolders.Count == 0 && shell.Settings.Storage.Kinds.All(r => !r.Armed)
                          && shell.Settings.Storage.Models.All(m => !m.Armed), $"{where}: the second click pressed something on 存储与数据");
                    Check(window.FocusManager?.GetFocusedElement() is not TextBox, $"{where}: a text box took the keyboard");
                }
                finally
                {
                    window.Close();
                    Pump();
                }
            }
        });
    }
}
