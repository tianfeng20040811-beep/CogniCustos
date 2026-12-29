using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 07 (8, P1 part): the picture button, the attachment, why it cannot, sending, cancelling.</summary>
internal static partial class Program
{
    private static ImageAttachment MadeUpPicture() => new("notice.png", 900, 360, [0x89, 0x50, 0x4E, 0x47, 1, 2, 3]);

    private static void ImageTests()
    {
        Test("image_button_is_in_both_composers_and_at_least_36", (vm, w) =>
        {
            vm.AssistantOpen = true;
            Pump();
            var buttons = w.GetVisualDescendants().OfType<Button>().Where(b => b.Name is "AskImageButton" or "PanelImageButton").ToList();
            Check(buttons.Count == 2 && buttons.All(b => b.Width >= 36 && b.Height >= 36), $"found {buttons.Count} picture buttons");
        });

        Test("attach_shows_the_chip_and_remove_clears_it", (vm, w) =>
        {
            vm.AssistantOpen = true;
            vm.AttachImage(MadeUpPicture());
            Pump();
            var chip = w.GetVisualDescendants().OfType<Border>().First(b => b.Name == "ImageChip");
            Check(chip.IsEffectivelyVisible && vm.AttachmentNote == Localizer.Get("Composer.Image.LocalNote"), "the attachment is not shown with its note");
            vm.AttachImage(MadeUpPicture());
            Check(vm.ImageNotice == Localizer.Get("Composer.Image.Replaced"), "a second picture did not say it replaced the first");
            vm.RemoveImageCommand.Execute(null);
            Check(!vm.HasAttachment, "remove did not clear it");
        });

        Test("attach_when_no_model_says_why_and_offers_model_settings", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            foreach (var (state, key) in new[] { (ImageInputState.NotRunning, "Composer.Image.NotRunning"), (ImageInputState.NotLocal, "Composer.Image.NotLocal"),
                         (ImageInputState.NotInstalled, "Composer.Image.NotInstalled"), (ImageInputState.Unsupported, "Composer.Image.Unsupported") })
            {
                source.DemoImageState = state;
                var task = shell.PrepareImageAsync();
                PumpUntil(() => task.IsCompleted);
                var expected = string.Format(Localizer.Get(key), state == ImageInputState.NotLocal ? "http://127.0.0.1:11434" : "qwen3-vl:2b-instruct");
                Check(!task.Result && shell.ImageNotice == expected && shell.ImageNoticeHasSettings == (state != ImageInputState.Unsupported),
                    $"{state}: '{shell.ImageNotice}'");
            }
        });

        Test("picture_only_message_sends_and_shows_the_read_text_and_the_answer", (_, _) =>
        {
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            shell.AttachImage(MadeUpPicture());
            shell.SubmitInputCommand.Execute(null);
            PumpUntil(() => shell.Chat.LastOrDefault(m => m.IsAssistant) is { IsPending: false } && !shell.IsReadingImage);
            var question = shell.Chat.First(m => m.IsUser);
            var answer = shell.Chat.Last(m => m.IsAssistant);
            Check(question.Text == Localizer.Get("Assistant.Image.OnlyPicture") && question.PictureText == Localizer.Get("Demo.Image.Text"),
                "the question does not carry the read text");
            Check(answer.Text == Localizer.Get("Demo.Image.Answer") && answer.InboxLink && !shell.HasAttachment && !shell.IsReadingImage,
                $"answer '{answer.Text}' link {answer.InboxLink} attached {shell.HasAttachment} reading {shell.IsReadingImage}");
        });

        Test("a_pasted_picture_is_sent_as_pasted_and_its_card_says_what_day_tomorrow_was_counted_from", (_, _) =>
        {
            // design 48, 4-9, R3: the picture's own kind goes with it, one by one
            var source = new DemoShellDataSource();
            var shell = new ShellViewModel(source);
            foreach (var pasted in new[] { true, false })
            {
                var picture = MadeUpPicture();
                shell.AttachImage(new ImageAttachment(picture.Name, picture.Width, picture.Height, picture.Png!) { Pasted = pasted });
                shell.SubmitInputCommand.Execute(null);
                PumpUntil(() => shell.Chat.LastOrDefault(m => m.IsAssistant) is { IsPending: false } && !shell.IsReadingImage);
                Check(source.DemoImagePasted == pasted, $"sent as pasted: {source.DemoImagePasted}, attached as pasted: {pasted}");
            }

            // the card's line: the message's own date, the day the student gave, or today for a pasted picture that shows none
            var was = Localizer.Current;
            try
            {
                foreach (var language in new[] { Localizer.Chinese, Localizer.English })
                {
                    Localizer.SetLanguage(language);
                    var (sent, day) = (DateTime.Today.AddDays(-1), DateTime.Today);
                    foreach (var (basis, key) in new[] { ("row", "Inbox.Caution.SentRow"), ("told", "Inbox.Caution.SentTold"), ("pasted", "Inbox.Caution.SentPasted") })
                    {
                        var lines = ImageCautions.Of(new CardOrigin("明天", basis, sent, day, "15:00", false, false, false, false, false));
                        Check(lines is [var line] && line == string.Format(Localizer.Get(key), "明天", WhenText.Date(sent), WhenText.Date(day)) && line.Contains(WhenText.Date(sent), StringComparison.Ordinal)
                              && line.Contains(WhenText.Date(day), StringComparison.Ordinal), $"{language} {basis}: {string.Join(" | ", lines)}");
                    }
                }
            }
            finally { Localizer.SetLanguage(was); }
        });

        Test("slash_command_with_a_picture_is_not_sent", (vm, _) =>
        {
            vm.AttachImage(MadeUpPicture());
            vm.InputText = "/tasks";
            var before = vm.Chat.Count;
            vm.SubmitInputCommand.Execute(null);
            Pump();
            Check(vm.Chat.Count == before && vm.HasAttachment && vm.ImageNotice == Localizer.Get("Composer.Image.NoSlash"), "a slash command with a picture was sent");
        });

        Test("cancel_while_reading_leaves_the_question_and_says_cancelled", (_, _) =>
        {
            var source = new DemoShellDataSource { DemoImageGate = new TaskCompletionSource() };
            var shell = new ShellViewModel(source);
            shell.AttachImage(MadeUpPicture());
            shell.SubmitInputCommand.Execute(null);
            PumpUntil(() => shell.IsReadingImage);
            var pending = shell.Chat.Last(m => m.IsAssistant);
            Check(pending.CanCancelImage, "「Stop reading」 is not offered while reading");
            shell.AttachImage(MadeUpPicture());
            shell.SubmitInputCommand.Execute(null);
            Pump();
            Check(shell.ImageNotice == Localizer.Get("Composer.Image.Busy"), "a second picture was not held back");
            shell.CancelImageCommand.Execute(null);
            PumpUntil(() => !shell.IsReadingImage);
            Check(shell.Chat.Count(m => m.IsUser) == 1 && pending.Text == Localizer.Get("Demo.Image.Cancelled"), $"after cancel: '{pending.Text}'");
        });

        Test("cloud_note_shows_only_when_the_text_would_go_to_a_cloud_model", (_, _) =>
        {
            var source = new DemoShellDataSource { DemoImageCloud = true };
            var shell = new ShellViewModel(source);
            var task = shell.PrepareImageAsync();
            PumpUntil(() => task.IsCompleted);
            shell.AttachImage(MadeUpPicture());
            Check(shell.AttachmentNote == Localizer.Get("Composer.Image.CloudNote"), "the cloud note is missing");
        });
    }
}
