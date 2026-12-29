using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;
using CogniCustos.Ui.Views;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 32: saved conversations. The test source keeps them the demo's way, in memory, and counts what it is asked.</summary>
internal sealed partial class RecordingSource
{
    /// <summary>Set: this source saves conversations, here.</summary>
    public DemoShellDataSource? Talks { get; set; }

    /// <summary>What the panel asked for, in order: "open 3", "star 12 True", …</summary>
    public List<string> TalkCalls { get; } = [];

    /// <summary>Set: writing a star, a note or a name fails.</summary>
    public bool RefuseMarks { get; set; }

    public bool ConversationsSupported => Talks is not null;
    public bool SaveConversations => Talks?.SaveConversations ?? false;

    public string? SetSaveConversations(bool on)
    {
        TalkCalls.Add("save " + on);
        return Talks!.SetSaveConversations(on);
    }

    public StoredConversation? LastConversation() => Talks?.LastConversation();

    public StoredConversation? OpenConversation(long id, long? reachMessageId = null)
    {
        TalkCalls.Add("open " + id);
        return Talks?.OpenConversation(id, reachMessageId);
    }

    public StoredConversation? EarlierMessages(long id, long beforeMessageId) => Talks?.EarlierMessages(id, beforeMessageId);
    public long? CurrentConversation() => Talks?.CurrentConversation();
    public IReadOnlyList<ConversationRow> Conversations() => Talks?.Conversations() ?? [];

    public bool RenameConversation(long id, string title)
    {
        TalkCalls.Add($"rename {id} {title}");
        return !RefuseMarks && Talks!.RenameConversation(id, title);
    }

    public bool DeleteConversation(long id)
    {
        TalkCalls.Add("delete " + id);
        return !RefuseMarks && Talks!.DeleteConversation(id);
    }

    public bool SetStar(long messageId, bool on)
    {
        TalkCalls.Add($"star {messageId} {on}");
        return !RefuseMarks && Talks!.SetStar(messageId, on);
    }

    public bool SetReplyNote(long messageId, string? note)
    {
        TalkCalls.Add($"note {messageId} {note}");
        return !RefuseMarks && Talks!.SetReplyNote(messageId, note);
    }

    public IReadOnlyList<StarRow> StarredReplies() => Talks?.StarredReplies() ?? [];
    public ConversationCounts ConversationCounts() => Talks?.ConversationCounts() ?? new(0, 0, 0, 0);

    public bool ClearConversations()
    {
        TalkCalls.Add("clear");
        return Talks!.ClearConversations();
    }

    /// <summary>Where a proposal stands and what it is called, set by a test for the lines under an old answer.</summary>
    public Dictionary<string, ChatCardState> CardStates { get; } = [];

    public Dictionary<string, string> ProposalTitles { get; } = [];

    /// <summary>What is saved now in place of a message, after the read text was cleared.</summary>
    public Dictionary<long, StoredChatMessage> StoredNow { get; } = [];

    public StoredChatMessage? StoredMessage(long id) => StoredNow.GetValueOrDefault(id);
    public string? ProposalTitle(string reference) => ProposalTitles.GetValueOrDefault(reference);
}

internal static partial class Program
{
    private static StoredChatMessage SaidThen(string text, DateTime at) => new(0, true, text, at);

    private static StoredChatMessage AnsweredThen(string text, DateTime at) => new(0, false, text, at);

    /// <summary>A shell on a source with saved conversations, its assistant panel open.</summary>
    private static void WithTalks(IShellDataSource source, Action<ShellViewModel, ShellWindow> check, bool open = true, DateTime? now = null)
    {
        var shell = now is { } at ? new ShellViewModel(source, () => at) : new ShellViewModel(source);
        var window = new ShellWindow(shell) { Width = 1280, Height = 720 };
        window.Show();
        Pump();
        try
        {
            if (open && !shell.AssistantOpen) shell.ToggleAssistantCommand.Execute(null);
            Pump();
            check(shell, window);
        }
        finally
        {
            window.Close();
            Pump();
        }
    }

    private static T? Seen<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name && c.IsEffectivelyVisible);

    private static IReadOnlyList<T> AllSeen<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Where(c => c.Name == name && c.IsEffectivelyVisible).ToList();

    private static void Press(Button? button, string what)
    {
        Check(button is not null, "not on screen: " + what);
        Check(button!.IsEffectivelyEnabled && button.Command is not null, "cannot be pressed: " + what);
        button.Command!.Execute(button.CommandParameter);
        Pump();
    }

    private static void Hit(Window window, Key key, PhysicalKey physical, RawInputModifiers with = RawInputModifiers.None)
    {
        window.KeyPress(key, with, physical, null);
        window.KeyRelease(key, with, physical, null);
        Pump();
    }

    private static void ConversationTests()
    {
        // U1: the last conversation goes on at start; what would act no longer does, what opens something still does
        Test("chat_history_the_last_conversation_is_there_at_start", (_, _) =>
        {
            var talks = new DemoShellDataSource();
            var at = DateTime.Now.AddDays(-2);
            talks.AddConversation("更早的一段", at.AddDays(-3), [SaidThen("旧的问题", at.AddDays(-3)), AnsweredThen("旧的回答", at.AddDays(-3))]);
            talks.AddConversation("小组会", at,
            [
                SaidThen("明天三点小组会", at) with { PictureName = "notice.png", PictureText = "小组会 周五 15:00" },
                AnsweredThen("放进待确认了。", at) with
                {
                    Buttons = ["确认写进日历", "忽略这一条"],
                    Cards = ["p-wait", "p-done", "p-no", "p-lost"],
                    Notes = ["（云端连不上）"],
                    Sources = [new AnswerSourceInfo("1", "SDLC_Lecture4.pdf", KnowledgeOrigin.Local, 4, null, false)],
                    Cut = true,
                },
            ]);
            var source = new RecordingSource { Talks = talks };
            source.CardStates["p-wait"] = ChatCardState.Waiting;
            source.CardStates["p-done"] = ChatCardState.Written;
            source.CardStates["p-no"] = ChatCardState.Ignored;
            source.CardStates["p-lost"] = ChatCardState.Gone;
            source.ProposalTitles["p-wait"] = "小组会";
            WithTalks(source, (shell, window) =>
            {
                Check(!shell.AssistantOpen, "the panel opened by itself");
                Check(shell.Chat.Count == 2 && shell.Chat[0].Text == "明天三点小组会" && shell.Chat[1].Text == "放进待确认了。", "the last conversation is not in the panel");
                shell.ToggleAssistantCommand.Execute(null);
                Pump();
                Check(shell.Chat[0].Time == WhenText.Stamp(at, DateTime.Today), "an older message shows no day: " + shell.Chat[0].Time);
                var picture = Seen<TextBlock>(window, "StoredPicture")?.Text ?? "";
                Check(picture.Contains("notice.png") && picture == string.Format(Localizer.Get("Chat.Hist.Picture"), "notice.png"), "the picture's line: " + picture);
                var old = window.GetVisualDescendants().OfType<ItemsControl>().First(i => i.Name == "StoredButtons" && i.IsEffectivelyVisible)
                    .GetVisualDescendants().OfType<Button>().ToList();
                Check(old.Count == 2 && old.All(b => !b.IsEffectivelyEnabled && Equals(ToolTip.GetTip(b), Localizer.Get("Chat.Hist.OldButton")) && ToolTip.GetShowOnDisabled(b)),
                    "the old buttons are not grey with their reason");
                Check(shell.Chat[1].Choices.Count == 0 && !shell.Chat[1].HasCards && !shell.Chat[1].CanTranslate, "an old answer has working buttons");
                var states = AllSeen<TextBlock>(window, "StoredCardState").Select(t => t.Text).ToList();
                var want = new[]
                {
                    string.Format(Localizer.Get("Chat.Hist.Card.Named"), "小组会", Localizer.Get("Chat.Hist.Card.Waiting")),
                    Localizer.Get("Chat.Hist.Card.Written"), Localizer.Get("Chat.Hist.Card.Ignored"), Localizer.Get("Chat.Hist.Card.Gone"),
                };
                Check(states.SequenceEqual(want), "where the proposals stand: " + string.Join(" | ", states));
                Check(Seen<TextBlock>(window, "StoredCut") is not null, "a cut answer does not say so");
                var tag = window.GetVisualDescendants().OfType<ItemsControl>().First(i => i.Name == "AnswerSources" && i.IsEffectivelyVisible)
                    .GetVisualDescendants().OfType<Button>().First();
                Check(tag.IsEffectivelyEnabled && tag.Command?.CanExecute(null) == true, "the source tag cannot be pressed");

                // decided on To confirm meanwhile: the line follows when the panel opens again
                source.CardStates["p-wait"] = ChatCardState.Written;
                shell.ToggleAssistantCommand.Execute(null);
                shell.ToggleAssistantCommand.Execute(null);
                Pump();
                Check(shell.Chat[1].CardStates[0].State == ChatCardState.Written, "the line did not follow To confirm");
                source.CardStates["p-wait"] = ChatCardState.Waiting;
                shell.ToggleAssistantCommand.Execute(null);
                shell.ToggleAssistantCommand.Execute(null);
                Pump();
                Press(AllSeen<Button>(window, "StoredCardInbox").FirstOrDefault(), "去待确认");
                Check(shell.IsInboxPage, "去待确认 did not open To confirm");
            }, open: false);
        });

        Test("chat_history_a_source_that_saves_nothing_shows_no_history", (_, _) =>
            WithTalks(new RecordingSource(), (shell, window) =>
                Check(Seen<Button>(window, "ChatHistoryButton") is null && shell.Chat.Count == 0, "a history button without saved conversations")));

        // U2, and R16's other half: what was just said is live, not old
        Test("chat_history_new_conversation_keeps_the_last_one_in_the_history", (_, _) =>
            WithTalks(new DemoShellDataSource(), (shell, window) =>
            {
                Press(Seen<Button>(window, "ChatHistoryButton"), "历史");
                Check(Seen<TextBlock>(window, "HistoryEmpty") is not null, "an empty history does not say so");
                shell.InputText = "什么是  进程，它和线程有什么不同，请分点讲讲";
                shell.SubmitInputCommand.Execute(null);
                Pump();
                Check(!shell.History.IsOpen && shell.Chat.Count == 2 && !shell.Chat[1].IsHistoric, "asking did not bring the conversation back");
                Press(Seen<Button>(window, "NewChatButton"), "新对话");
                Check(shell.Chat.Count == 0 && shell.ChatIsEmpty, "the panel is not empty");
                Press(Seen<Button>(window, "ChatHistoryButton"), "历史");
                var rows = shell.History.Rows.ToList();
                Check(rows.Count == 1 && rows[0].Title.StartsWith("什么是 进程", StringComparison.Ordinal) && !rows[0].IsCurrent, "the history has not the last one");
            }));

        // U3
        Test("chat_history_three_groups_newest_first_and_opening_one", (_, _) =>
        {
            var now = new DateTime(2026, 12, 23, 10, 0, 0);
            var talks = new DemoShellDataSource();
            foreach (var (title, at) in new[] { ("上周的", now.AddDays(-7)), ("昨天的", now.AddDays(-1)), ("早上的", now.AddHours(-2)), ("更早的", now.AddDays(-9)), ("刚才的", now.AddHours(-1)) })
                talks.AddConversation(title, at, [SaidThen("问" + title, at), AnsweredThen("答" + title, at)]);
            var source = new RecordingSource { Talks = talks };
            WithTalks(source, (shell, window) =>
            {
                source.TalkCalls.Clear();
                Press(Seen<Button>(window, "ChatHistoryButton"), "历史");
                var seen = shell.History.Items.Select(i => i is HistoryRow r ? r.Title : ((HistoryHeader)i).Text).ToList();
                var want = new[]
                {
                    Localizer.Get("Chat.Hist.Today"), "刚才的", "早上的", Localizer.Get("Chat.Hist.Yesterday"), "昨天的", Localizer.Get("Chat.Hist.Earlier"), "上周的", "更早的",
                };
                Check(seen.SequenceEqual(want), "the list: " + string.Join(", ", seen));
                Check(shell.History.Rows.Where(r => r.IsCurrent).Select(r => r.Title).SequenceEqual(["刚才的"]), "the current mark");
                Check(AllSeen<TextBlock>(window, "HistoryCurrent").Count == 1, "「当前」 is not drawn once");
                Check(Seen<ScrollViewer>(window, "ChatScroll") is null, "the conversation shows through the history");
                Press(AllSeen<Button>(window, "HistoryOpen")[3], "上周的");
                Check(shell.Chat.Select(m => m.Text).SequenceEqual(["问上周的", "答上周的"]), "the panel shows " + string.Join(", ", shell.Chat.Select(m => m.Text)));
                Check(source.TalkCalls.SequenceEqual(["open 1"]), "calls: " + string.Join(", ", source.TalkCalls));
                Check(!shell.History.IsOpen && Seen<ScrollViewer>(window, "ChatScroll") is not null, "the history stayed open");

                // Escape and a second press on the button go back too
                Press(Seen<Button>(window, "ChatHistoryButton"), "历史");
                shell.CloseTopmost();
                Pump();
                Check(!shell.History.IsOpen && shell.AssistantOpen, "Escape did not go back to the conversation");
                Press(Seen<Button>(window, "ChatHistoryButton"), "历史");
                Press(Seen<Button>(window, "ChatHistoryButton"), "历史");
                Check(!shell.History.IsOpen, "the second press did not go back");
            }, now: now);
        });

        // U4
        Test("chat_history_rename_and_delete", (_, _) =>
        {
            var talks = new DemoShellDataSource();
            var at = DateTime.Now.AddMinutes(-5);
            talks.AddConversation("旧的", at.AddDays(-1), [SaidThen("旧问", at), AnsweredThen("旧答", at) with { Starred = true, UserNote = "记一下" }]);
            talks.AddConversation("现在的", at, [SaidThen("新问", at), AnsweredThen("新答", at)]);
            var source = new RecordingSource { Talks = talks };
            WithTalks(source, (shell, window) =>
            {
                Press(Seen<Button>(window, "ChatHistoryButton"), "历史");
                void Rename(string to, Key key, PhysicalKey physical)
                {
                    Press(AllSeen<Button>(window, "HistoryRename")[0], "改名");
                    var box = Seen<TextBox>(window, "HistoryNameBox");
                    Check(box is { IsFocused: true, Text: { Length: > 0 } }, "the name box does not take the keyboard with the present name");
                    box!.Text = to;
                    Pump();
                    Hit(window, key, physical);
                    Check(Seen<TextBox>(window, "HistoryNameBox") is null, "the name box stayed");
                }

                Rename("期末复习", Key.Enter, PhysicalKey.Enter);
                Check(talks.Conversations()[0].Title == "期末复习" && shell.History.Rows.First().Title == "期末复习", "Enter did not save the name");
                Rename("不要这个", Key.Escape, PhysicalKey.Escape);
                Check(talks.Conversations()[0].Title == "期末复习" && shell.History.IsOpen, "Escape saved the name or closed the history");
                Rename("   ", Key.Enter, PhysicalKey.Enter);
                Check(talks.Conversations()[0].Title == "期末复习", "an empty name was saved");

                Press(AllSeen<Button>(window, "HistoryDelete")[1], "删除");
                var again = Seen<Button>(window, "HistoryDeleteAgain");
                Check(again is { IsFocused: true } && shell.History.Rows.Last().ArmedText == string.Format(Localizer.Get("Chat.Hist.Delete.Again.Marks"), 1, 1),
                    "the second press does not say what goes with it");
                Check(!source.TalkCalls.Any(c => c.StartsWith("delete", StringComparison.Ordinal)), "one press deleted");
                // a press elsewhere takes it back
                var title = Seen<TextBlock>(window, "HistoryTitle")!;
                var spot = title.TranslatePoint(new Avalonia.Point(4, 4), window)!.Value;
                window.MouseDown(spot, MouseButton.Left);
                window.MouseUp(spot, MouseButton.Left);
                Pump();
                Check(Seen<Button>(window, "HistoryDeleteAgain") is null, "a press elsewhere did not take the delete back");

                Press(AllSeen<Button>(window, "HistoryDelete")[0], "删除");
                Press(Seen<Button>(window, "HistoryDeleteAgain"), "再点一次删除");
                Check(source.TalkCalls.Contains("delete 2") && talks.Conversations().Count == 1, "the second press did not delete");
                Check(shell.Chat.Count == 0 && shell.ChatIsEmpty && source.CurrentConversation() is null, "deleting the current one did not empty the panel");
                Check(shell.Toast == string.Format(Localizer.Get("Chat.Hist.Deleted"), "期末复习") && shell.History.IsOpen, "it does not say what was deleted: " + shell.Toast);
            });
        });

        // R19, R9: another conversation while an answer is on its way; the answer is found in its own when that is opened again
        Test("chat_history_an_answer_on_its_way_stays_with_its_conversation", (_, _) =>
        {
            var talks = new DemoShellDataSource();
            var at = DateTime.Now.AddMinutes(-9);
            var other = talks.AddConversation("另一段", at.AddDays(-1), [SaidThen("另问", at), AnsweredThen("另答", at)]);
            var here = talks.AddConversation("这一段", at, [SaidThen("前问", at), AnsweredThen("前答", at)]);
            var source = new RecordingSource { Talks = talks, AskGate = new TaskCompletionSource<AssistantReply?>() };
            WithTalks(source, (shell, _) =>
            {
                shell.InputText = "慢的问题";
                shell.SubmitInputCommand.Execute(null);
                Pump();
                shell.OpenConversation(other);
                Pump();
                Check(shell.Chat.Count == 2 && shell.Chat[0].Text == "另问", "the other conversation is not alone on screen");
                Check(!source.LastProgress!.Stop.IsCancellationRequested, "stopped, although its answer will be saved");
                var slow = source.AskGate!;
                source.AskGate = new TaskCompletionSource<AssistantReply?>();
                shell.InputText = "这边的问题";
                shell.SubmitInputCommand.Execute(null);
                Pump();
                Check(shell.Chat[3].Text == Localizer.Get("Assistant.Queued"), "it does not say that it waits for the one before: " + shell.Chat[3].Text);
                shell.Chat[3].StopCommand!.Execute(null);
                source.AskGate.SetCanceled();
                Pump();
                shell.OpenConversation(here);
                Pump();
                Check(shell.Chat.Count == 4 && shell.Chat[3].IsPending, "the question still waiting is not in its conversation");
                shell.OpenConversation(other);
                Pump();
                slow.SetResult(new AssistantReply("慢的回答", []) { ConversationId = here, QuestionId = 91, MessageId = 92 });
                Pump();
                Check(shell.Chat.Count == 2 && shell.Chat.All(m => m.Text != "慢的回答"), "the answer landed in the wrong conversation");
            });
        });

        // R15: 200 at a time; what the student was looking at stays where it was
        Test("chat_history_earlier_messages_load_above_without_moving", (_, _) =>
        {
            var talks = new DemoShellDataSource();
            var at = DateTime.Now.AddHours(-3);
            talks.AddConversation("很长", at, Enumerable.Range(1, 130).SelectMany(i => new[] { SaidThen($"问 {i}", at), AnsweredThen($"答 {i}", at) }));
            WithTalks(new RecordingSource { Talks = talks }, (shell, window) =>
            {
                Pump();
                var scroll = Seen<ScrollViewer>(window, "ChatScroll")!;
                Check(shell.Chat.Count == 200, $"{shell.Chat.Count} messages at start");
                Check(Math.Abs(scroll.Offset.Y - (scroll.Extent.Height - scroll.Viewport.Height)) < 2, "the first look is not at the end");
                scroll.Offset = scroll.Offset.WithY(0);
                Pump();
                var first = window.GetVisualDescendants().OfType<SelectableTextBlock>().First(t => t.IsEffectivelyVisible && t.Text == shell.Chat[0].Text);
                var before = first.TranslatePoint(default, scroll)!.Value.Y;
                var more = Seen<Button>(window, "LoadEarlierButton");
                Check(Equals(more?.Content, string.Format(Localizer.Get("Chat.Hist.LoadEarlier"), 60)), "the row says " + more?.Content);
                Press(more, "载入更早");
                Pump();
                Check(shell.Chat.Count == 260 && shell.Chat[0].Text == "问 1" && Seen<Button>(window, "LoadEarlierButton") is null, "the rest did not load");
                var after = first.TranslatePoint(default, scroll)!.Value.Y;
                Check(Math.Abs(after - before) < 40, $"what was looked at moved from {before:0} to {after:0}");
            });
        });

        // R5: not saved is said, and there is nothing to star
        Test("chat_history_a_turn_that_was_not_saved_says_so", (_, _) =>
            WithTalks(new RecordingSource { Talks = new DemoShellDataSource(), NextReply = new AssistantReply("好的。", []) { NotSaved = "磁盘满了" } }, (shell, _) =>
            {
                shell.InputText = "你好";
                shell.SubmitInputCommand.Execute(null);
                Pump();
                Check(shell.Chat[1].Text == "好的。" && !shell.Chat[1].CanMark, "the answer is not shown as usual, or can be starred");
                Check(shell.Toast == string.Format(Localizer.Get("Chat.Hist.NotSaved"), "磁盘满了"), "it does not say so: " + shell.Toast);
            }));

        // R36
        Test("chat_history_answers_on_screen_follow_when_the_read_text_is_cleared", (_, _) =>
        {
            var talks = new DemoShellDataSource();
            var at = DateTime.Now.AddMinutes(-5);
            talks.AddConversation("一段", at, [SaidThen("邮件说了什么", at), AnsweredThen("说了一件事", at) with { Buttons = ["确认写进日历"], ClashLine = "跟别的重叠" }, SaidThen("别的", at), AnsweredThen("别的回答", at)]);
            var source = new RecordingSource { Talks = talks, ReadText = new ReadTextInfo(1, 0) };
            WithTalks(source, (shell, window) =>
            {
                source.StoredNow[shell.Chat[1].StoredId!.Value] = AnsweredThen("（已随原文一起清除）", at) with { Cleared = true };
                // the other answer is being read in its translation: it is not taken for a cleared one
                source.StoredNow[shell.Chat[3].StoredId!.Value] = AnsweredThen("another text", at);
                shell.OpenSettingsSection("Section.Privacy");
                Pump();
                Press(Seen<Button>(window, "ReadTextClear"), "清除读到的原文");
                Check(shell.Dialog.IsOpen, "清除读到的原文 did not ask");
                shell.Dialog.Buttons.Single(b => b.Danger).Command.Execute(null);
                Pump();
                Check(shell.Chat[1] is { Text: "（已随原文一起清除）", ClashLine: null, HasOldButtons: false } && shell.Chat[3].Text == "别的回答", "on screen: " + string.Join(" | ", shell.Chat.Select(m => m.Text)));
            });
        });

        // U5
        Test("chat_history_outline_from_six_messages_and_a_press_goes_there", (_, _) =>
        {
            var talks = new DemoShellDataSource();
            var at = DateTime.Now.AddMinutes(-50);
            var tall = string.Join("\n", Enumerable.Range(1, 14).Select(i => "第 " + i + " 行"));
            var few = talks.AddConversation("五条", at.AddDays(-1), [SaidThen("一", at), AnsweredThen("甲", at), SaidThen("二", at), AnsweredThen("乙", at), SaidThen("三", at)]);
            var six = talks.AddConversation("六条", at,
            [
                SaidThen("第一句  话有点长，超过二十个字的时候要剪短才行", at), AnsweredThen(tall, at), SaidThen("", at) with { PictureName = "table.png" }, AnsweredThen(tall, at),
                SaidThen("第三句", at), AnsweredThen(tall, at),
            ]);
            WithTalks(new RecordingSource { Talks = talks }, (shell, window) =>
            {
                Press(Seen<Button>(window, "ChatOutlineButton"), "目录");
                var rows = shell.History.Outline;
                Check(rows.Count == 3 && rows[0].Text == "第一句 话有点长，超过二十个字的时候要剪短才行"[..20] + "…" && rows[2].Text == "第三句", "the rows: " + string.Join(" | ", rows.Select(r => r.Text)));
                Check(rows[1].Text == string.Format(Localizer.Get("Chat.Hist.Picture.Name"), "table.png"), "a picture alone is called " + rows[1].Text);
                // the row holds as much of an English sentence as of a Chinese one: "What is a stack in o…" stood there with half of the row empty (12-24)
                var english = AssistantHistoryViewModel.OutlineLine("What is a stack in one sentence, and where would I use it?");
                Check(english == "What is a stack in one sentence, and whe…" && AssistantHistoryViewModel.OutlineLine("What is a stack in one sentence?") == "What is a stack in one sentence?", "an English row: " + english);
                Check(!shell.History.IsHistory && Seen<TextBlock>(window, "HistoryTitle")?.Text == Localizer.Get("Chat.Hist.Outline"), "the outline is not titled");
                Press(Seen<Button>(window, "ChatHistoryButton"), "历史");
                Check(shell.History.IsHistory && !shell.History.IsOutline && Seen<ItemsControl>(window, "OutlineRows") is null, "both lists are open");
                Press(Seen<Button>(window, "ChatOutlineButton"), "目录");
                Press(AllSeen<Button>(window, "OutlineOpen")[1], "the second sentence");
                Pump();
                Check(!shell.History.IsOpen, "the outline stayed open");
                var scroll = Seen<ScrollViewer>(window, "ChatScroll")!;
                var picture = Seen<TextBlock>(window, "StoredPicture")!;
                var y = picture.TranslatePoint(default, scroll)!.Value.Y;
                Check(y >= -2 && y < 90, $"the sentence is at {y:0}, not at the top");
                shell.OpenConversation(few);
                Pump();
                Check(Seen<Button>(window, "ChatOutlineButton") is null, "five messages have an outline button");
                shell.OpenConversation(six);
                Pump();
                Check(Seen<Button>(window, "ChatOutlineButton") is not null, "six messages have none");
            });
        });

        // U6, and T26 above the input box
        Test("chat_history_the_privacy_block_switches_and_clears", (_, _) =>
        {
            var talks = new DemoShellDataSource();
            var at = DateTime.Now.AddMinutes(-5);
            talks.AddConversation("一段", at, [SaidThen("问", at), AnsweredThen("答", at) with { Starred = true, UserNote = "记" }]);
            var source = new RecordingSource { Talks = talks };
            WithTalks(source, (shell, window) =>
            {
                Check(Seen<TextBlock>(window, "ChatSavingOff") is null, "the line about not saving is there although it saves");
                shell.OpenSettingsSection("Section.Privacy");
                Pump();
                Check(Seen<TextBlock>(window, "ConversationsStats")?.Text == string.Format(Localizer.Get("Chat.Hist.Stats"), 1, 2, 1, 1), "the counts: " + Seen<TextBlock>(window, "ConversationsStats")?.Text);
                var box = Seen<CheckBox>(window, "ConversationsSave")!;
                Check(box.IsChecked == true, "the tick does not show that it saves");
                box.IsChecked = false;
                Pump();
                Check(source.TalkCalls.Contains("save False") && shell.SavingOff && talks.Conversations().Count == 1, "off: not saved at once, or something was deleted");

                Press(Seen<Button>(window, "ConversationsClear"), "清空对话记录");
                Check(shell.Dialog is { IsOpen: true, Kind: DialogKind.ConversationsClear } && shell.Dialog.Body == string.Format(Localizer.Get("Chat.Hist.Clear.Body"), 1, 1, 1), "the question: " + shell.Dialog.Body);
                Check(!source.TalkCalls.Contains("clear"), "cleared before it was confirmed");
                shell.Dialog.Buttons.Last().Command.Execute(null);
                Pump();
                Check(!shell.Dialog.IsOpen && !source.TalkCalls.Contains("clear") && talks.Conversations().Count == 1, "取消 cleared it");
                Press(Seen<Button>(window, "ConversationsClear"), "清空对话记录");
                shell.Dialog.Buttons.First(b => b.Primary).Command.Execute(null);
                Pump();
                Check(source.TalkCalls.Contains("clear") && talks.Conversations().Count == 0 && shell.Chat.Count == 0 && shell.ChatIsEmpty, "not cleared, or the panel still shows it");
                Check(shell.Toast == Localizer.Get("Chat.Hist.Cleared") && Seen<Button>(window, "ConversationsClear") is { IsEffectivelyEnabled: false }, "it does not say so, or can be cleared again");

                shell.CloseTopmost();
                Pump();
                if (!shell.AssistantOpen) shell.ToggleAssistantCommand.Execute(null);
                Pump();
                Check(Seen<TextBlock>(window, "ChatSavingOff")?.Text == Localizer.Get("Chat.Hist.Off"), "the panel does not say that it is not saving");
            });
        });

        // U7
        Test("chat_history_a_star_is_written_at_once_and_found_again", (_, _) =>
        {
            var talks = new DemoShellDataSource();
            var at = DateTime.Now.AddMinutes(-50);
            var tall = string.Join("\n", Enumerable.Range(1, 14).Select(i => "第 " + i + " 行"));
            var old = talks.AddConversation("旧的一段", at.AddDays(-2), [SaidThen("旧问", at.AddDays(-2)), AnsweredThen("旧答", at.AddDays(-2)) with { Starred = true }]);
            talks.AddConversation("这一段", at, [SaidThen("一", at), AnsweredThen(tall, at), SaidThen("二", at), AnsweredThen(tall, at), SaidThen("三", at), AnsweredThen(tall, at)]);
            var source = new RecordingSource { Talks = talks };
            WithTalks(source, (shell, window) =>
            {
                var scroll = Seen<ScrollViewer>(window, "ChatScroll")!;
                scroll.Offset = scroll.Offset.WithY(120);
                Pump();
                var where = scroll.Offset.Y;
                var stars = AllSeen<Button>(window, "AnswerStar");
                Check(stars.Count == 3, $"{stars.Count} stars for three answers");
                Press(stars[1], "标星");
                Check(source.TalkCalls.Contains($"star {shell.Chat[3].StoredId} True") && shell.Chat[3].Starred && scroll.Offset.Y == where, "not written, or the view moved");
                Check(Equals(ToolTip.GetTip(stars[1]), Localizer.Get("Chat.Hist.Unstar")), "the tip did not change");
                source.RefuseMarks = true;
                Press(stars[0], "标星");
                Check(!shell.Chat[1].Starred && shell.Toast == Localizer.Get("Chat.Hist.Mark.Failed"), "a star that was not written stays");
                source.RefuseMarks = false;

                Press(Seen<Button>(window, "ChatOutlineButton"), "目录");
                Seen<CheckBox>(window, "OutlineStarred")!.IsChecked = true;
                Pump();
                Check(shell.History.Outline.Select(r => r.Text).SequenceEqual(["二"]), "只看星标: " + string.Join(", ", shell.History.Outline.Select(r => r.Text)));

                Press(Seen<Button>(window, "ChatHistoryButton"), "历史");
                Press(Seen<Button>(window, "HistoryTabStars"), "星标");
                Check(shell.History.Stars.Count == 2 && shell.History.Stars[1].Text == "旧答" && shell.History.Stars[1].From.StartsWith("旧的一段 · ", StringComparison.Ordinal), "the starred answers");
                Check(Seen<ItemsControl>(window, "HistoryRows") is null, "the conversations show through");
                Press(AllSeen<Button>(window, "StarOpen")[1], "旧答");
                Check(!shell.History.IsOpen && shell.Chat.Count == 2 && shell.Chat[1] is { Text: "旧答", Starred: true } && source.CurrentConversation() == old, "it did not open its conversation");
                Press(AllSeen<Button>(window, "AnswerStar")[0], "取消星标");
                Press(Seen<Button>(window, "ChatHistoryButton"), "历史");
                Press(Seen<Button>(window, "HistoryTabStars"), "星标");
                Check(shell.History.Stars.Count == 1, "the star taken away is still listed");
            });
        });

        // U8: over an open 资料精读 page, which Escape must not close
        Test("chat_history_a_note_enter_shift_enter_and_escape", (_, _) =>
        {
            var talks = new DemoShellDataSource();
            var at = DateTime.Now.AddMinutes(-5);
            talks.AddConversation("一段", at, [SaidThen("问", at), AnsweredThen("答", at)]);
            var source = new RecordingSource { Talks = talks };
            WithTalks(source, (shell, window) =>
            {
                shell.Navigate(NavPage.Study);
                Pump();
                if (!shell.AssistantOpen) shell.ToggleAssistantCommand.Execute(null);
                Pump();
                var page = shell.CurrentPage;
                TextBox Box()
                {
                    Press(Seen<Button>(window, "AnswerNoteButton"), "写批注");
                    Pump();
                    var box = Seen<TextBox>(window, "AnswerNoteBox");
                    Check(box is { IsFocused: true }, "the note box does not take the keyboard");
                    return box!;
                }

                var first = Box();
                Check(first.PlaceholderText is { Length: > 0 } inside && inside != Localizer.Get("Chat.Hist.Note.Hint"), "the box repeats the line under it: " + first.PlaceholderText);
                window.KeyTextInput("期末会考");
                Hit(window, Key.Enter, PhysicalKey.Enter, RawInputModifiers.Shift);
                window.KeyTextInput("第二行");
                Pump();
                Check(!source.TalkCalls.Any(c => c.StartsWith("note", StringComparison.Ordinal)) && first.Text!.Contains('\n'), "Shift+Enter saved it, or made no new line");
                Hit(window, Key.Enter, PhysicalKey.Enter);
                Check(shell.Chat[1].UserNote?.Replace("\r\n", "\n") == "期末会考\n第二行" && Seen<TextBox>(window, "AnswerNoteBox") is null, "Enter did not save: " + shell.Chat[1].UserNote);
                Check(Seen<TextBlock>(window, "AnswerUserNoteText")?.Text?.StartsWith("期末会考", StringComparison.Ordinal) == true, "the note is not under the answer");

                var second = Box();
                Check(second.Text!.StartsWith("期末会考", StringComparison.Ordinal), "the present note is not in the box");
                second.Text = "不要这个";
                Pump();
                Hit(window, Key.Escape, PhysicalKey.Escape);
                Check(shell.Chat[1].UserNote!.StartsWith("期末会考", StringComparison.Ordinal) && Seen<TextBox>(window, "AnswerNoteBox") is null, "Escape saved it or left the box");
                Check(shell.CurrentPage == page && shell.AssistantOpen, "Escape went on and closed something else");

                source.RefuseMarks = true;
                Box().Text = "写不进去";
                Pump();
                Hit(window, Key.Enter, PhysicalKey.Enter);
                Check(Seen<TextBox>(window, "AnswerNoteBox")?.Text == "写不进去" && shell.Toast == Localizer.Get("Chat.Hist.Mark.Failed"), "what was typed is lost when it cannot be saved");
                source.RefuseMarks = false;
                Seen<TextBox>(window, "AnswerNoteBox")!.Text = " ";
                Pump();
                Press(Seen<Button>(window, "AnswerNoteSave"), "保存");
                Check(!shell.Chat[1].HasUserNote && Seen<Button>(window, "AnswerUserNoteBlock") is null, "emptied, the note is still there");
            });
        });

        // U9
        Test("chat_history_search_finds_a_conversation_and_opens_it", (_, _) =>
        {
            var talks = new DemoShellDataSource();
            var at = DateTime.Now.AddDays(-3);
            var id = talks.AddConversation("旧的一段", at, [SaidThen("什么是用例图", at), AnsweredThen("画出谁用系统做什么", at)]);
            talks.AddConversation("新的一段", at.AddDays(2), [SaidThen("你好", at.AddDays(2)), AnsweredThen("你好。", at.AddDays(2))]);
            var said = talks.OpenConversation(id)!.Messages[1].Id;
            talks.NewConversation();
            var source = new RecordingSource { Talks = talks };
            source.SearchAnswer.Add(new SearchResult(SearchGroupKind.Chat, "画出谁用系统做什么", "旧的一段", $"{id}:{said}", at.Date, at.TimeOfDay));
            source.SearchAnswer.Add(new SearchResult(SearchGroupKind.Chat, "已经删掉的", "没有了", "999:9999", at.Date, at.TimeOfDay));
            WithTalks(source, (shell, window) =>
            {
                shell.Search.Focused = true;
                shell.Search.Query = "系统";
                Await(shell.Search.RunAsync());
                Pump();
                var group = shell.Search.Groups.SingleOrDefault(g => g.Kind == SearchGroupKind.Chat);
                Check(group is not null && group.Header == string.Format(Localizer.Get("Search.Group"), Localizer.Get("Search.Kind.Chat"), 1), "no group 对话: " + group?.Header);
                Check(group!.Rows[0].SecondLine.StartsWith("旧的一段 · ", StringComparison.Ordinal), "the second line: " + group.Rows[0].SecondLine);
                shell.Search.Open(group.Rows[0]);
                Pump();
                Check(shell.AssistantOpen && shell.Chat.Count == 2 && shell.Chat[1].StoredId == said, "the panel does not show that conversation");
                shell.Search.Open(new SearchRow(source.SearchAnswer[1], string.Empty, false));
                Pump();
                Check(shell.Toast == Localizer.Get("Chat.Hist.Gone") && shell.Chat.Count == 2, "a deleted one does not say so");
            }, open: false);
        });
    }
}
