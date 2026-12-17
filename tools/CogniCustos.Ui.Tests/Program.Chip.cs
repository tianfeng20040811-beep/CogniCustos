using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>[C09] Design 22, R20: the small chip under an answer (the date and the start); one press goes to the source and goes away.</summary>
internal static partial class Program
{
    private static void ChipTests()
    {
        Test("chip_under_an_answer_shows_the_date_and_start_and_one_press_goes_to_the_source", (_, _) =>
        {
            var source = new RecordingSource
            {
                NextReply = new AssistantReply("你的日历里明天下午三点没有课。", []) { Chip = new ReplyChip("加进日历：12月11日 周五 15:00", "chip:1") },
                NextChipReply = new AssistantReply("这件事叫什么？", []),
            };
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                shell.InputText = "明天下午三点有课吗";
                shell.SubmitInputCommand.Execute(null);
                Pump();
                var reply = shell.Chat.Last();
                Check(reply.HasChip && reply.ChipLabel == "加进日历：12月11日 周五 15:00", $"the chip is not under the answer: {reply.ChipLabel}");
                var button = window.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "AnswerChip" && b.IsEffectivelyVisible);
                Check(button is not null && Equals(button.Content, "加进日历：12月11日 周五 15:00") && button.Classes.Contains("mini") && button.Classes.Contains("ghost"),
                    "the chip is not shown as a small ghost button with the date and start");
                reply.ChipCommand!.Execute(null);
                Pump();
                Check(!reply.HasChip, "the chip stayed after it was pressed");
                Check(source.ChipsPressed.SequenceEqual(["chip:1"]), $"the press did not reach the source once: {string.Join(",", source.ChipsPressed)}");
                var last = shell.Chat.Last();
                Check(last.IsAssistant && !last.IsPending && last.Text == "这件事叫什么？", $"the program's answer to the press is not shown: {last.Text}");
                Check(shell.Chat[^2].Text == "加进日历：12月11日 周五 15:00", "the press is not shown as the student's line");
            }
            finally
            {
                window.Close();
            }
        });

        // design 40, 10.1-2 and Q5: the chip is an action button, so its words and its date follow the interface language, both ways
        Test("demo_chip_says_add_to_calendar_in_the_interface_language", (vm, _) =>
        {
            var demo = new DemoShellDataSource();
            var en = demo.AskReplyAsync("明天下午三点有课吗").GetAwaiter().GetResult()?.Chip?.Label ?? "(none)";
            vm.SetLanguageCommand.Execute(Localizer.Chinese);
            Pump();
            var zh = demo.AskReplyAsync("明天下午三点有课吗").GetAwaiter().GetResult()?.Chip?.Label ?? "(none)";
            Console.WriteLine($"      en: {en}; zh: {zh}");
            Check(Regex.IsMatch(en, @"^Add to calendar: [A-Z][a-z]{2} \d{1,2} [A-Z][a-z]{2}, 15:00$"), $"the English chip is not \"Add to calendar: Fri 18 Dec, 15:00\": {en}");
            Check(Regex.IsMatch(zh, @"^加进日历：\d{1,2}月\d{1,2}日 周[一二三四五六日] 15:00$"), $"the Chinese chip is not 「加进日历：12月18日 周五 15:00」: {zh}");
        });

        // design 40, 10.2-4: the first time the cursor enters either ask box the source is asked to warm up, and only that once
        Test("ask_box_focus_asks_the_source_to_warm_up_once", (_, _) =>
        {
            var source = new RecordingSource();
            var shell = new ShellViewModel(source);
            var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
            window.Show();
            Pump();
            try
            {
                var before = source.WarmUps;
                var boxes = window.GetVisualDescendants().OfType<TextBox>().Where(b => b.Name is "InputBox" or "PanelInputBox").ToList();
                var first = boxes.FirstOrDefault(b => b.IsEffectivelyVisible);
                Check(first is not null, "no ask box is shown");
                first!.Focus();
                Pump();
                var once = source.WarmUps;
                window.Focus();
                Pump();
                first.Focus();
                Pump();
                Console.WriteLine($"      boxes {boxes.Count}, before {before}, after the first focus {once}, after focusing again {source.WarmUps}");
                Check(before == 0 && once == 1 && source.WarmUps == 1, "the source is not asked to warm up exactly once");
            }
            finally
            {
                window.Close();
            }
        });

        Test("an_answer_without_a_chip_shows_none", (_, _) =>
        {
            var message = new ChatMessage(ChatRole.Assistant, "好的。");
            message.SetChip(null, _ => { });
            Check(!message.HasChip && message.ChipCommand is null, "a chip shows with none given");
        });
    }
}

internal sealed partial class RecordingSource
{
    /// <summary>Design 40, 10.2-4: how many times the panel asked for the warm-up.</summary>
    public int WarmUps { get; private set; }

    public void WarmUpAsk() => WarmUps++;

    /// <summary>[C09] What pressing a chip answers, and the action ids pressed.</summary>
    public AssistantReply? NextChipReply { get; set; }

    public List<string> ChipsPressed { get; } = [];

    public Task<AssistantReply?> PressChipAsync(string actionId, string label)
    {
        ChipsPressed.Add(actionId);
        return Task.FromResult(NextChipReply);
    }
}
