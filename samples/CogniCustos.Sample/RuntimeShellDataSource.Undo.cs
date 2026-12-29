using System.Globalization;
using System.Text.Json;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Design 48, 4-3: confirmed groups and taking one back, from the approval gate. Records only; the sentences are the UI's.</summary>
public sealed partial class RuntimeShellDataSource
{
    public UndoFacts UndoFactsOf(string reference)
    {
        var preview = _rt.Gate.PreviewUndo(reference);
        return new UndoFacts(preview.CanUndo, preview.Undoes,
            preview.ChangedLater.Select(i => new UndoChanged(i.Key, i.Title, DayOf(i.Date), i.Start, i.End, i.State == UndoItemState.Done, i.Restores)).ToList(),
            preview.Items.Count(i => i.State == UndoItemState.AsWritten && i.Restores));
    }

    public UndoEnded UndoGroup(string reference, IReadOnlyCollection<int> also)
    {
        // a portal card's decision is on its event too: never while a read compares (PortalService.Undo)
        var outcome = _rt.Gate.Get(reference) is { } proposal && IsPortalProposal(proposal) ? _rt.Portal.Undo(reference, also) : _rt.Gate.Undo(reference, also);
        if (!outcome.Ok) Note("undo", outcome.Detail);
        return new UndoEnded(outcome.Ok, outcome.Undone, outcome.Left);
    }

    public IReadOnlyList<ConfirmedGroup> ConfirmedGroups() =>
        _rt.Gate.Confirmed(IShellDataSource.ConfirmedShown).Select(GroupOf).ToList();

    public ConfirmedGroup? ConfirmedGroupOf(string reference) =>
        _rt.Gate.Get(reference) is { } p && (p.Status == ProposalStatus.Approved || p.UndoneAt is not null) ? GroupOf(p) : null;

    private ConfirmedGroup GroupOf(Proposal p)
    {
        var preview = _rt.Gate.PreviewUndo(p.Id);
        return new ConfirmedGroup(p.Id, GroupTitle(p, preview.Items), preview.Items.Count, p.DecidedAt?.LocalDateTime, preview.CanUndo,
            p.UndoneAt?.LocalDateTime, SomeLeft: p is { UndoneAt: not null, Status: ProposalStatus.Approved }, OwnName: p.Tag == StudyPlanner.Tag);
    }

    /// <summary>What the group is called: a study plan by that name, else its first thing (the UI says how many more there are).</summary>
    private static string GroupTitle(Proposal proposal, IReadOnlyList<UndoItem> items)
    {
        if (proposal.Tag == StudyPlanner.Tag) return Localizer.Get("Plan.Inbox.Tag");
        if (items.FirstOrDefault(i => i.Title.Length > 0) is { } first) return first.Title;
        foreach (var change in proposal.Changes)
        {
            // no record of its rows (a course file, or confirmed before 4-3): the name in what it wrote
            try
            {
                using var doc = JsonDocument.Parse(change.Payload);
                foreach (var name in new[] { "title", "name", "source" })
                    if (doc.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text) return text;
            }
            catch (JsonException)
            {
                // not one of ours: the proposal's own title below
            }
        }

        return proposal.Title;
    }

    private static DateTime? DayOf(string? date) =>
        DateTime.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;
}
