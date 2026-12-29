namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 48, 4-3 R4: one thing of a confirmed group the student changed since: its time now, and whether it is a task marked done.
/// <paramref name="Key"/> names it when it is to be taken back all the same; <paramref name="Restores"/>: the group had changed it, not added it.
/// </summary>
public sealed record UndoChanged(int Key, string Title, DateTime? Day, string? Start, string? End, bool Done, bool Restores = false);

/// <summary>What undoing a confirmed group would do now: how many things go, and those changed since, which stay unless ticked.
/// <paramref name="Restores"/>: how many of those that go were there before, so they are put back as they were and not taken away.</summary>
public sealed record UndoFacts(bool CanUndo, int Undoes, IReadOnlyList<UndoChanged> Changed, int Restores = 0)
{
    public static UndoFacts None { get; } = new(false, 0, []);
}

/// <summary>How an undo ended. Not <paramref name="Ok"/>: nothing was changed.</summary>
public sealed record UndoEnded(bool Ok, int Undone, int Left);

/// <summary>
/// Design 48, 4-3 R7: one group the student confirmed: what it is (<paramref name="Title"/> is its first thing, or its own name),
/// how many things it wrote (0: no record of them, so no undo), when, and when it was taken back. <paramref name="OwnName"/>: the
/// title is the group's own (a study plan), not its first thing's.
/// </summary>
public sealed record ConfirmedGroup(string Reference, string Title, int Count, DateTime? ConfirmedAt, bool CanUndo, DateTime? UndoneAt = null, bool SomeLeft = false,
    bool OwnName = false);

/// <summary>Design 48, 4-3: a confirmed group taken back. The defaults keep a source without it compiling: no button is shown.</summary>
public partial interface IShellDataSource
{
    /// <summary>How many groups the list under To confirm goes back.</summary>
    public const int ConfirmedShown = 20;

    UndoFacts UndoFactsOf(string reference) => UndoFacts.None;

    /// <summary>Takes the group back, with the changed things named in <paramref name="also"/>. May wait for a portal read: not on the UI thread.</summary>
    UndoEnded UndoGroup(string reference, IReadOnlyCollection<int> also) => new(false, 0, 0);

    /// <summary>The last groups confirmed, newest first.</summary>
    IReadOnlyList<ConfirmedGroup> ConfirmedGroups() => [];

    /// <summary>One confirmed group, however long ago; null when that card was never confirmed.</summary>
    ConfirmedGroup? ConfirmedGroupOf(string reference) => ConfirmedGroups().FirstOrDefault(g => g.Reference == reference);
}
