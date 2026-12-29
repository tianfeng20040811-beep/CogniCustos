using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Design 32, 1-5, through the real data source: what was asked is there after the program is started again, with its star and its note, and the
/// next question goes on in it; a source without a window (the command line) and a switch turned off save nothing; cleared, nothing is left.
/// </summary>
internal static partial class SelfCheck
{
    private static bool ConversationChecks(string root)
    {
        var problems = new List<string>();
        void Expect(bool ok, string what)
        {
            if (!ok) problems.Add(what);
        }

        const string question = "Explain in one sentence why spaced repetition helps memory.";
        try
        {
            var home = Path.Combine(root, "conversations");
            RuntimeShellDataSource Start(bool window)
            {
                var (runtime, vision) = AppRuntime.Build(home, borrowLocalModel: false);
                runtime.AddModel(new FixedAnswerModel());
                var source = new RuntimeShellDataSource(runtime, vision);
                if (window) source.UseConversations();
                return source;
            }

            AssistantReply? Ask(RuntimeShellDataSource source, string text) => source.AskReplyAsync(text, new AskProgress()).GetAwaiter().GetResult();

            var line = Start(window: false);
            var unsaved = Ask(line, question);
            Expect(unsaved is { MessageId: null, Answer.Length: > 0 } && line.Conversations().Count == 0 && line.LastConversation() is null, "the command line saved a conversation");

            var first = Start(window: true);
            var answered = Ask(first, question);
            Expect(answered is { ConversationId: not null, MessageId: not null, QuestionId: not null, NotSaved: null }, $"not saved: {answered?.NotSaved}");
            Expect(first.SetStar(answered?.MessageId ?? 0, true) && first.SetReplyNote(answered?.MessageId ?? 0, "in the exam"), "the star or the note was not written");

            var second = Start(window: true); // the program started again
            var back = second.LastConversation();
            Expect(back is { Messages: [{ IsUser: true, Text: question }, { IsUser: false, Starred: true, UserNote: "in the exam" }] } && back.Messages[1].Text == answered?.Answer
                   && back.Messages[1].Stamp == answered?.Stamp && back.Id == answered?.ConversationId,
                "after a restart: " + (back is null ? "nothing" : string.Join(" | ", back.Messages)));
            var next = Ask(second, "Give one example.");
            Expect(next?.ConversationId == back?.Id && second.Conversations() is [{ Messages: 4, Starred: 1, Noted: 1 }], "the next question did not go on in it: " + string.Join(" | ", second.Conversations()));

            Expect(second.SetSaveConversations(false) is null && Ask(second, question)?.MessageId is null && second.ConversationCounts().Messages == 4, "switched off, a question was saved");
            Expect(!Start(window: true).SaveConversations, "the switch did not last");
            Expect(second.ClearConversations() && second.ConversationCounts() is { Conversations: 0, Messages: 0, Starred: 0, Noted: 0 }, "something is left after the clear: " + second.ConversationCounts());
        }
        catch (Exception ex)
        {
            problems.Add(ex.Message);
        }

        foreach (var p in problems) Console.WriteLine("  conversations problem: " + p);
        Console.WriteLine($"conversations: kept over a restart with the star and the note, nothing from the command line or with the switch off, nothing after the clear; ok {problems.Count == 0}");
        return problems.Count == 0;
    }
}
