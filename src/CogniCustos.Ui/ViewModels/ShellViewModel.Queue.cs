using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// 12-23: a question sent while the one before is still being answered waits for it (the runtime answers one at a time), and its line
/// says so instead of "Thinking…". Its seconds count from when its turn comes.
/// </summary>
public sealed partial class ShellViewModel
{
    private readonly List<ChatMessage> _queued = [];

    /// <summary>What waited under To confirm when a question's turn came: what the one before it put there is not its own.</summary>
    private readonly Dictionary<ChatMessage, List<(string? Ref, string Title, string When)>> _before = [];

    /// <summary>
    /// Every answer still to come: those on screen, and those of conversations the student has left (design 32, R9), which are worked on
    /// first. One that was left and is being stopped holds nobody up for long.
    /// </summary>
    private IEnumerable<ChatMessage> OnTheirWay() =>
        Chat.Where(m => m.IsPending).Concat(_leftTalks.SelectMany(t => t.Waiting).Select(w => w.Answer).Where(m => m is { IsPending: true, IsStopping: false }));

    /// <summary>The line that holds the answer's place.</summary>
    private ChatMessage WaitingLine()
    {
        var pending = new ChatMessage(ChatRole.Assistant, string.Empty, isPending: true);
        pending.Text = TurnText(pending);
        return pending;
    }

    /// <summary>"Thinking…", or that it comes after the one before. A picture still being read has not asked anything yet.</summary>
    private string TurnText(ChatMessage pending)
    {
        if (!OnTheirWay().Any(m => m != pending && !m.CanCancelImage))
        {
            ReadBefore(pending);
            return Localizer.Get("Assistant.Thinking");
        }

        if (!_queued.Contains(pending)) _queued.Add(pending);
        return Localizer.Get("Assistant.Queued");
    }

    /// <summary>One answer is there: the first question still waiting is the one being answered now.</summary>
    private void NextInLine(ChatMessage answered)
    {
        _queued.Remove(answered);
        _before.Remove(answered);
        if (_queued.Count == 0 || OnTheirWay().Any(m => !m.CanCancelImage && !_queued.Contains(m))) return;
        var next = _queued[0];
        _queued.RemoveAt(0);
        ReadBefore(next);
        next.AskedAt = DateTime.Now;
        next.WaitText = string.Empty;
        next.Text = Localizer.Get("Assistant.Thinking");
    }

    /// <summary>The list a stopped question is compared with; it is read again when its turn comes.</summary>
    private List<(string? Ref, string Title, string When)> BeforeTurn(ChatMessage pending) => _before[pending] = WaitingNow();

    private void ReadBefore(ChatMessage pending)
    {
        if (!_before.TryGetValue(pending, out var before)) return;
        before.Clear();
        before.AddRange(WaitingNow());
    }
}
