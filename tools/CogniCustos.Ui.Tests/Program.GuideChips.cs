using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 05 (F23): a how-to answer lists at most two guide topics; one opens the help panel at that topic.</summary>
internal static partial class Program
{
    private static void GuideChipTests()
    {
        Test("guide_chips_under_a_howto_answer_open_help_at_the_topic", (_, _) =>
        {
            var guide = new[] { new GuideRef("portal", "Read the school portal"), new GuideRef("mail", "Notices from your mail"), new GuideRef("data", "Data") };
            var source = new RecordingSource
            {
                NextReply = new AssistantReply("Open Settings.", []) { Route = new AnswerRoute("how-to", "guide", 3, guide) },
            };
            source.Guide.Add(new GuideTopicText("portal", "Read the school portal", "1. Open Settings."));
            source.Guide.Add(new GuideTopicText("mail", "Notices from your mail", "1. Tick Thunderbird."));
            var shell = new ShellViewModel(source);
            shell.AskSuggestionCommand.Execute("how do I read the portal?");
            PumpUntil(() => shell.Chat.Any(m => m.IsAssistant && !m.IsPending));
            var answer = shell.Chat.Last(m => m.IsAssistant);
            Check(answer.HasGuideChips && answer.GuideChips.Count == 2 && answer.GuideChips[0].Title == "Read the school portal",
                $"expected two chips, got {answer.GuideChips.Count}");

            answer.GuideChips[1].OpenCommand.Execute(null);
            Check(shell.HelpOpen && !shell.MenuOpen, "the chip did not open the help panel");
            Check(shell.Help.IsTopic && shell.Help.TopicTitle == "Notices from your mail", $"help shows '{shell.Help.TopicTitle}'");

            // an answer without a guide has no chips
            source.NextReply = new AssistantReply("hi", []) { Route = new AnswerRoute("chat", "", Basis: "question") };
            shell.AskSuggestionCommand.Execute("hello");
            PumpUntil(() => shell.Chat.Count(m => m.IsAssistant && !m.IsPending) == 2);
            Check(!shell.Chat.Last(m => m.IsAssistant).HasGuideChips, "a chat answer shows guide chips");
        });

        Test("guide_chips_show_heading_in_the_window", (vm, w) =>
        {
            Check(Localizer.Get("Guide.Heading") != "Guide.Heading" && Localizer.Get("Guide.OpenTip") != "Guide.OpenTip", "the chip keys are missing");
            Check(w.GetVisualDescendants().OfType<TextBlock>().All(t => t.Name != "AnswerGuideHeading" || !t.IsEffectivelyVisible),
                "the guide heading shows with no how-to answer");
        });
    }
}

internal sealed partial class RecordingSource
{
    /// <summary>Guide topics for the F23 test only; empty by default (other tests rely on "no guide").</summary>
    public List<GuideTopicText> Guide { get; } = [];

    public IReadOnlyList<GuideTopicInfo> GuideTopics() => Guide.Select(g => new GuideTopicInfo(g.Id, g.Title)).ToList();

    public GuideTopicText? GuideTopic(string id) => Guide.FirstOrDefault(g => g.Id == id);
}
