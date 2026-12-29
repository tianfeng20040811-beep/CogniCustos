using Avalonia.Threading;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// [C12] Design 22, 4.1 and design 40, section 3: the confirm cards under an answer. A card holds only its proposal's id; each time
/// an answer is shown, the panel opens or To confirm is read again, every card in the conversation asks the source by that id and is
/// drawn from To confirm's row (still waiting) or shows what became of it. 确认, 修改 and 忽略 take the same paths as on To confirm.
/// </summary>
public sealed partial class ShellViewModel
{
    /// <summary>[C12] Design 22, 4.1: at most five cards under one answer; T17 says how many more are under To confirm.</summary>
    public const int ChatCardsShown = 5;

    /// <summary>[C12] 修改 was pressed on a card in the conversation: saving goes back to the conversation, not to the decision dialog.</summary>
    private bool _reviseFromChat;

    /// <summary>[C12] A To confirm read is under way: the cards are drawn once it is done, not after each row it changes.</summary>
    private bool _chatCardsQueued;

    /// <summary>
    /// [C12] The cards of an answer, drawn at once from To confirm. Called right after <see cref="ShowAnswer"/>, which has just read To
    /// confirm again (the turn has just put them there).
    /// </summary>
    private void ShowCards(ChatMessage message, AssistantReply? reply)
    {
        var ids = (reply?.Cards ?? []).Distinct(StringComparer.Ordinal).ToList();
        var cards = ids.Take(ChatCardsShown)
            .Select(id => new ChatCardViewModel(id, card => ConfirmationInFlight = ConfirmFromChatAsync(card), ReviseFromChat, IgnoreFromChat, GoCalendarFromChat, GoTasksFromChat))
            .ToList();
        message.SetCards(cards, ids.Count - cards.Count);
        message.WaitingNote = reply?.WaitingNote;
        var rows = Cards.Count > 1 ? Cards[1].Items.ToList() : [];
        message.ClashBeyondCards = ids.Skip(ChatCardsShown).Any(id => rows.Any(r => r.Ref == id && r.Clashes.Count > 0)); // [C19] step 5
        if (cards.Count > 0) RefreshChatCards();
    }

    /// <summary>
    /// [C12] Design 40, 3-2: with one card under the answer, the chat's own 确认写进日历 and 忽略这一条 (ids ending ":ok", ":drop") are left
    /// out: the card has them. With two or more cards they stay (全部确认写进日历（N）, 全部忽略), drawn under the last card; any other
    /// button stays.
    /// </summary>
    internal static IReadOnlyList<(string Label, string? Id)> ChoicesBesideCards(AssistantReply? reply)
    {
        if (reply?.Choices is not { } labels) return [];
        var ids = reply.ChoiceIds is { } given && given.Count == labels.Count ? given : null;
        var choices = labels.Select((label, i) => (Label: label, Id: ids?[i]));
        if (reply.Cards is { } cards && cards.Distinct(StringComparer.Ordinal).Count() == 1)
            choices = choices.Where(c => c.Id is not { } id || !(id.EndsWith(":ok", StringComparison.Ordinal) || id.EndsWith(":drop", StringComparison.Ordinal)));
        return choices.ToList();
    }

    /// <summary>[C12] Every card in the conversation with this proposal's id (older answers included).</summary>
    private IEnumerable<ChatCardViewModel> ChatCardsOf(string reference) =>
        Chat.SelectMany(m => m.Cards).Where(c => c.Reference == reference);

    /// <summary>[C12] To confirm changed (read again, or a row decided): the cards follow once it settles.</summary>
    private void QueueChatCardsRefresh()
    {
        if (_chatCardsQueued || !Chat.Any(m => m.HasCards || m.HasCardStates)) return;
        _chatCardsQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _chatCardsQueued = false;
            RefreshChatCards();
        });
    }

    /// <summary>
    /// [C12] Design 40, 3-3: each card asks by its id where its proposal stands. Waiting: drawn from To confirm's row (title, when,
    /// where, the basis and hint lines, whether 修改 has a form). Written, ignored or gone: the buttons give way to what happened.
    /// </summary>
    internal void RefreshChatCards()
    {
        RefreshCardStates(); // design 32, R16: the lines under old answers
        var shown = Chat.SelectMany(m => m.Cards).ToList();
        if (shown.Count == 0) return;
        var rows = Cards.Count > 1 ? Cards[1].Items.ToList() : [];
        var today = DateTime.Today;
        foreach (var same in shown.GroupBy(c => c.Reference, StringComparer.Ordinal))
        {
            ChatCardState state;
            try
            {
                state = _source.ChatCardStateOf(same.Key);
            }
            catch (Exception)
            {
                continue; // a source that cannot answer now leaves the cards as they are
            }

            if (state != ChatCardState.Waiting)
            {
                if (same.Any(c => c.Title.Length == 0) && _source.WrittenCardOf(same.Key) is { } written)
                    foreach (var card in same.Where(c => c.Title.Length == 0))
                        card.ShowWaiting(written.Title, written.When, written.Place, [string.Format(Localizer.Get("Chat.Card.Was"), written.Was)], written.Day, false, written.IsTask);
                foreach (var card in same) card.ShowDecided(state);
                OfferUndoOnCards(same.Key, same.ToList()); // design 48, 4-3 R7
                continue;
            }

            // To confirm not read since the proposal was put there: drawn at the next read
            if (rows.FirstOrDefault(r => r.Ref == same.Key) is not { } row) continue;
            var draft = _source.PendingDraftOf(row);
            var isTask = draft is { HasTask: true, HasEvent: false };
            var day = isTask ? draft!.Due : row.ChangedTo ?? draft?.Date ?? row.Origin?.Date; // a change goes to the day it moves to
            // a task's when is its due date; its row on To confirm has no time of its own
            var when = !isTask ? row.EventTime ?? row.When
                : day is { } due ? string.Format(Localizer.Get("Reminder.When.Task"), WhenText.Date(due)) : Localizer.Get("Tasks.Group.NoDate");
            var lines = ChatCardText.Lines(row, day, today);
            var canRevise = row.Plan is null && row.Portal is null && draft is not null;
            foreach (var card in same)
                card.ShowWaiting(row.Heading ?? row.Title, when, row.Place, lines, day, canRevise, isTask);

            // [C19] design 31, step 5 and ruling 2 in section 11: the card says the overlap, the answer above it does not say it again
            if (row.Clashes.Count > 0)
                foreach (var message in Chat.Where(m => m.HasClashLine && !m.ClashBeyondCards && m.Cards.Any(c => c.Reference == same.Key)))
                    message.ClashOnCards = true;
        }

        foreach (var message in Chat.Where(m => m.HasMoreCards)) message.RewordCards();
        foreach (var message in Chat.Where(m => m.WaitingNote is not null)) message.DropWaitingNote();
    }

    /// <summary>
    /// [C12] Design 22, 4.1: 确认 on a card finds the row with its id in To confirm and goes the To confirm page's way
    /// (<see cref="ConfirmIncomingAsync"/>, the same write and read-back as there), without the decision dialog. A refusal is shown
    /// on the card and its buttons stay.
    /// </summary>
    private async Task ConfirmFromChatAsync(ChatCardViewModel card)
    {
        if (_confirming)
        {
            SetToast(Localizer.Get("Confirm.Working"));
            return;
        }

        Cards[1].Refresh();
        if (Cards[1].Items.FirstOrDefault(i => i.Ref == card.Reference) is not { } row)
        {
            RefreshChatCards();
            return;
        }

        _confirming = true;
        _confirmingItem = row;
        RefreshPendingPreview();
        foreach (var same in ChatCardsOf(card.Reference)) same.Busy = true;
        string? failure;
        try
        {
            failure = await ConfirmIncomingAsync(row, Cards[1], say: false); // the card says it itself
        }
        finally
        {
            foreach (var same in ChatCardsOf(card.Reference)) same.Busy = false;
        }

        foreach (var same in ChatCardsOf(card.Reference)) same.Failure = failure;
        RefreshChatCards();
    }

    /// <summary>
    /// [C12] Design 22, 4.1: 修改 on a card opens the To confirm page's edit form for that row; saving goes back to the conversation
    /// (no decision dialog) and the card is drawn again from what will now be written.
    /// </summary>
    private void ReviseFromChat(ChatCardViewModel card)
    {
        Cards[1].Refresh();
        if (Cards[1].Items.FirstOrDefault(i => i.Ref == card.Reference) is not { } row)
        {
            RefreshChatCards();
            return;
        }

        _dialogItem = row;
        _dialogCard = Cards[1];
        _dialogOrigin = DialogOrigin.Pending;
        _reviseFromChat = true;
        ReviseIncoming();
        if (!Dialog.IsOpen) FinishDialog(); // nothing in it could be edited: the toast says so
    }

    /// <summary>[C12] Design 22, 4.1: 忽略 on a card: <c>IncomingIgnored</c>, as on To confirm, with no question first (as the chat's 忽略这一条).</summary>
    private void IgnoreFromChat(ChatCardViewModel card)
    {
        if (_confirming && _confirmingItem?.Ref == card.Reference) return;
        Cards[1].Refresh();
        if (Cards[1].Items.FirstOrDefault(i => i.Ref == card.Reference) is not { } row)
        {
            RefreshChatCards();
            return;
        }

        if (_source.IncomingIgnored(row) is { } failure)
        {
            foreach (var same in ChatCardsOf(card.Reference)) same.Failure = failure;
            return;
        }

        RemoveDecided(row, Cards[1]);
        RefreshChatCards();
    }

    /// <summary>[C12] 「去日历」 on a written card: the calendar on the entry's day.</summary>
    private void GoCalendarFromChat(ChatCardViewModel card)
    {
        Navigate(NavPage.Calendar);
        if (card.Day is { } day) Calendar.ShowDay(day, string.Empty);
    }

    /// <summary>「去任务」 on a written task's card: the tasks page, at that task (the newest with its name and date) when it is there.</summary>
    private void GoTasksFromChat(ChatCardViewModel card)
    {
        Navigate(NavPage.Tasks);
        if (_source.Tasks().LastOrDefault(t => !t.Done && t.Title == card.Title && t.Due?.Date == card.Day?.Date) is { } task) Tasks.Reveal(task.Id);
    }
}

/// <summary>What a card in the conversation shows of a change that was written at once: the entry or the task, when it is now, where, and when it was.</summary>
public sealed record ChatCardFacts(string Title, string When, string? Place, string Was, DateTime? Day, bool IsTask);
