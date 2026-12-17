using System.Diagnostics;
using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>Design 57: work the assistant does in the answer, told apart from what goes into the calendar or the tasks.</summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>What the model said about this turn's sentence, so the same question is not asked twice in one turn.</summary>
    private (string Message, bool? Reply) _where;

    private bool CanAskWhere => CanPickGuide;

    /// <summary>
    /// R1: whether what the student wants comes in the answer now (true) or goes into their calendar or tasks (false). Null when no model on
    /// this computer can be asked, it takes too long or fails: the caller then goes by the form of the sentence, as before.
    /// </summary>
    private async Task<bool?> InTheReplyAsync(string message, CancellationToken ct)
    {
        if (!CanAskWhere) return null;
        if (_where.Message == message) return _where.Reply;
        var chinese = WorkNow.AskedInChinese(message);
        var said = WorkNow.InTheReply(await SmallAsync("where it goes", WorkNow.WhereSystem(chinese), WorkNow.WhereUser(message, chinese), WorkNow.WhereOutput, ct)
            .ConfigureAwait(false));
        _where = (message, said);
        return said;
    }

    /// <summary>
    /// R3: the sentence brings a text along and the student wants that text back, translated, polished or shortened. Asked before the intent
    /// frame reads it, because the days and hours in that text are not the student's plans.
    /// </summary>
    private async Task<RouteDecision?> TextBackAsync(string message, CancellationToken ct)
    {
        // a picture's text is added to the message by the program: that turn goes the picture's way
        if (!CanAskWhere || message.Trim().Length > WorkNow.MaxText || SplitAttached(message) is not null || !WorkNow.BringsText(message)) return null;
        if (await InTheReplyAsync(message, ct).ConfigureAwait(false) != true) return null;
        var chinese = WorkNow.AskedInChinese(message);
        if (!WorkNow.IsRewrite(await SmallAsync("the job", WorkNow.JobSystem(chinese), WorkNow.JobUser(message, chinese), WorkNow.JobOutput, ct)
                .ConfigureAwait(false))) return null;
        if (CurrentFrame is { } idle) idle.Idle++;
        return new RouteDecision(RequestRoute.Chat, "text-back", false, true, false) { ClassifierModel = OnDevice.Reasoning(Models)?.Id };
    }

    /// <summary>One small question to the model on this computer, held to a form; null when it cannot be asked, is late or fails.</summary>
    private async Task<string?> SmallAsync(string what, string system, string user, ConstrainedOutput form, CancellationToken ct)
    {
        if (!CanAskSmall || OnDevice.Reasoning(Models) is not IConstrainedModelProvider model) return null;
        var clock = Stopwatch.StartNew();
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(SmallLimit);
            var raw = await model.CompleteConstrainedAsync(system, user, form, limit.Token).ConfigureAwait(false);
            (_smallAnswered, _guideLate) = (DateTime.UtcNow, 0);
            Log?.Invoke($"{what}: {raw.Trim()} in {clock.ElapsedMilliseconds} ms by {model.Id}");
            return raw;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            if (ex is OperationCanceledException) _guideLate++;
            Log?.Invoke($"{what}: {(ex is OperationCanceledException ? "timeout" : ex.GetType().Name)} in {clock.ElapsedMilliseconds} ms by {model.Id}");
            return null;
        }
    }

    /// <summary>
    /// R4: the text in the form the student asked for, by the model that answers chats (so a cloud model still passes the check before anything
    /// leaves), with no tools and nothing looked up. Null when nothing came: the turn goes on as a chat.
    /// </summary>
    private async Task<ChatReply?> TextReplyAsync(string message, Trace trace, CancellationToken ct)
    {
        var provider = Models.Resolve(ModelRole.Reasoning);
        if (provider is StandbyModelProvider || WorkNow.Parts(message) is not { } parts) return null;
        var chinese = WorkNow.AskedInChinese(message);
        try
        {
            var reply = await ModelCalls.CompleteAsync(provider, WorkNow.TextSystem(chinese), WorkNow.TextUser(parts, chinese), ct, Models as ModelRouter)
                .ConfigureAwait(false);
            var text = WorkNow.Finished(AnswerLanguage.WithoutOwnLine(reply.Text));
            if (text.Length == 0) return null;
            (trace.Model, trace.FellBack) = (reply.ServedBy.Id, reply.FellBack);
            var notes = new List<string>();
            if (WorkNow.OtherWeekday(parts.Text, text) is { } day)
                notes.Add(PromptLanguage.A($"原文里是{RelativeDates.ZhWeekdays[(int)day.InText]}，这里写成了{RelativeDates.ZhWeekdays[(int)day.Written]}，用之前请核对。",
                    $"The text says {day.InText}, this says {day.Written}. Please check before you use it."));
            if (reply.FellBack && ModelCalls.FallbackNote(reply) is { } note) notes.Add(note);
            return new ChatReply(text, notes);
        }
        catch (OutboundRefusedException)
        {
            return null;   // the chat path says it in its own words
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log?.Invoke("the text back failed: " + ex.Message);
            return null;
        }
    }
}
