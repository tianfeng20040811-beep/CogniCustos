using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 23, 7.2: the translate button under an answer in the wrong language, and the T1 line.</summary>
internal static partial class Program
{
    private const string T1Zh = "你的资料里没查到相关内容。下面是模型自己的说法，没有出处，可能不对：";
    private const string T5Zh = "下面是模型翻译的版本，可能和原文有出入。";

    private static void TranslateTests()
    {
        // 7.2 (1): the button shows with the interface language's words; pressing it swaps the text and the note, the tags stay
        Test("a1_translate_button_swaps_the_answer_and_keeps_the_tags", (_, _) =>
        {
            var source = new RecordingSource
            {
                NextReply = new AssistantReply("Test 1 is in week 9.", ["（云端连不上，这次由本机模型 qwen2.5:3b 回答。）"])
                {
                    TranslateTo = "zh",
                    AnsweredBy = "qwen2.5:3b",
                    Sources = [new AnswerSourceInfo("1", "ABC221_course_plan.pdf", KnowledgeOrigin.Local, 2, null, false)],
                },
                NextTranslation = new AnswerTranslation("Test 1 在第 9 周。", T5Zh),
            };
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                shell.InputText = "ABC221 的 Test 1 在第几周？";
                shell.SubmitInputCommand.Execute(null);
                Pump();
                var reply = shell.Chat.Last();
                Check(reply.CanTranslate && reply.TranslateToChinese && !reply.TranslateToEnglish, "the answer offers no 「翻成中文」 button");
                Button? Zh() => window.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "AnswerTranslateZh" && b.IsEffectivelyVisible);
                Check(Zh() is { } en && (en.Content as string) == "Translate to Chinese",
                    $"the button does not read in the interface language (English): '{Zh()?.Content}'");
                Localizer.SetLanguage(Localizer.Chinese);
                Pump();
                Check(Zh() is { } zh && (zh.Content as string) == "翻成中文", $"the button did not follow the interface language: '{Zh()?.Content}'");
                Localizer.SetLanguage(Localizer.English);
                Pump();
                Check(window.GetVisualDescendants().OfType<Button>().All(b => b.Name != "AnswerTranslateEn" || !b.IsEffectivelyVisible),
                    "the other direction's button is showing too");

                reply.TranslateCommand!.Execute(null);
                Pump();
                Check(source.Translated.Count == 1 && source.Translated[0] == ("Test 1 is in week 9.", "zh", "qwen2.5:3b"),
                    $"the call did not carry the answer alone, the language and the same model: {string.Join(" | ", source.Translated)}");
                Check(reply.Text == "Test 1 在第 9 周。", $"the text was not swapped: {reply.Text}");
                Check(reply.Note == T5Zh, $"the note is not T5: {reply.Note}");
                Button? Original() => window.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "AnswerShowOriginal" && b.IsEffectivelyVisible);
                Check(Zh() is null && Original() is { } back && (back.Content as string) == "Show original", $"after the translation the button reads '{Original()?.Content}'");
                Check(reply.HasSources && reply.Sources.Count == 1, "the source tag went away");
                var tags = window.GetVisualDescendants().OfType<ItemsControl>().FirstOrDefault(i => i.Name == "AnswerSources" && i.IsEffectivelyVisible);
                Check(tags is not null, "the source tags are not on screen after the translation");
                var shown = window.GetVisualDescendants().OfType<SelectableTextBlock>().Where(t => t.IsEffectivelyVisible).Select(Shown).ToList();
                Check(shown.Any(t => t == "Test 1 在第 9 周。") && shown.All(t => t != "Test 1 is in week 9."), "the screen still shows the original");

                // S11: back to the original with the note it had, the tags stay; then the kept translation, with no second call
                Original()!.Command!.Execute(null);
                Pump();
                Check(reply.Text == "Test 1 is in week 9." && reply.Note?.Contains("qwen2.5:3b") == true && Original() is null && Zh() is not null && reply.HasSources,
                    $"看原文 gives '{reply.Text}' with '{reply.Note}'");
                Zh()!.Command!.Execute(null);
                Pump();
                Check(reply.Text == "Test 1 在第 9 周。" && reply.Note == T5Zh && Original() is not null && source.Translated.Count == 1,
                    $"pressed again: '{reply.Text}', {source.Translated.Count} call(s)");
            }
            finally
            {
                Localizer.SetLanguage(Localizer.English);
                window.Close();
            }
        });

        // 7.2 (2): a failed translation leaves the text as it was and says so
        Test("a1_failed_translation_keeps_the_original", (_, _) =>
        {
            var source = new RecordingSource
            {
                NextReply = new AssistantReply("期末考试占 60%。", []) { TranslateTo = "en" },
                NextTranslation = null,
            };
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                shell.InputText = "What is the weight of the final exam?";
                shell.SubmitInputCommand.Execute(null);
                Pump();
                var reply = shell.Chat.Last();
                Check(reply.TranslateToEnglish, "no 「Translate to English」 button");
                reply.TranslateCommand!.Execute(null);
                Pump();
                Check(source.Translated.Count == 1, "the translation was not asked for");
                Check(reply.Text == "期末考试占 60%。", $"the text changed: {reply.Text}");
                Check(reply.TranslateFailed && !reply.IsTranslating, "the failure is not shown");
                var failed = window.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Name == "AnswerTranslateFailed" && t.IsEffectivelyVisible);
                Check(failed is not null && (failed.Text ?? "").Contains("original"), $"the failure line is not on screen: '{failed?.Text}'");
                Check(reply.CanTranslate && reply.CanPressTranslate, "the button cannot be pressed again");
            }
            finally
            {
                window.Close();
            }
        });

        // 7.2 (3): nothing found and the model answered: the bubble's first line is T1; no answer in the right language shows no button
        Test("a1_nothing_found_puts_t1_first", (_, _) =>
        {
            var source = new RecordingSource
            {
                NextReply = new AssistantReply("面向对象编程是一种把数据和操作放在一起的写法。", [T1Zh, "（云端连不上，这次由本机模型 qwen2.5:3b 回答。）"]),
            };
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                shell.InputText = "什么是面向对象编程？";
                shell.SubmitInputCommand.Execute(null);
                Pump();
                var reply = shell.Chat.Last();
                var note = window.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Name == "AnswerNote" && t.IsEffectivelyVisible);
                var first = (note?.Text ?? "").Split('\n')[0].Trim();
                Check(first == T1Zh, $"the bubble's first line is not T1: '{first}'");
                Check(!reply.CanTranslate && window.GetVisualDescendants().OfType<Button>()
                    .All(b => b.Name is not ("AnswerTranslateZh" or "AnswerTranslateEn") || !b.IsEffectivelyVisible), "a button shows under an answer in the right language");
                Check(!reply.HasSources, "an answer with nothing found shows a source tag");
            }
            finally
            {
                window.Close();
            }
        });
    }
}

internal sealed partial class RecordingSource
{
    /// <summary>Design 23: what the translate button gets back; null: the call failed.</summary>
    public AnswerTranslation? NextTranslation { get; set; }

    public List<(string Answer, string To, string? Model)> Translated { get; } = [];

    public Task<AnswerTranslation?> TranslateAnswerAsync(string answer, string to, string? model)
    {
        Translated.Add((answer, to, model));
        return Task.FromResult(NextTranslation);
    }
}
