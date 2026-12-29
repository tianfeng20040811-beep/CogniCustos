namespace CogniCustos.Ui.ViewModels;

// Design 03, 6.4 (F13, F14): what was not taken, the recycle bin, and what is kept on this computer. Names do not repeat Core's.

public enum PortalSetAsideReason { Student, Overdue, Withdrawn }

/// <summary>One card the student did not take, as the "Not taken" list shows it.</summary>
/// <param name="Ref">The card's proposal id, for 放回待确认.</param>
/// <param name="DaysLeft">Days until it moves to the recycle bin; 0 = today.</param>
public sealed record PortalSetAsideRow(string Ref, PortalCardKind Kind, string Title, string? Course, DateTime? Due, string? DueTime,
    DateTime DecidedOn, PortalSetAsideReason Reason, int DaysLeft, bool CanPutBack, PortalProblem WhyNot);

public enum PortalBinKind { Card, Pages }

/// <summary>One recycle-bin entry: a card, or the page text of one read.</summary>
public sealed record PortalBinRow(string Id, PortalBinKind Kind, string Title, string? Course, DateTime? ReadAt, int Pages,
    DateTime BinnedOn, bool CanRestore);

/// <summary>The numbers in "what is kept on this computer".</summary>
public sealed record PortalStoredInfo(int Waiting, int SetAside, int Bin, int Pages)
{
    public static PortalStoredInfo Empty { get; } = new(0, 0, 0, 0);
}

/// <summary>The 30-day question: how many entries, since when, and exactly which (RB-4).</summary>
public sealed record PortalBinAsk(int Items, DateTime Oldest, IReadOnlyList<string> Ids);

/// <summary>What one portal check found: whether to ask about the bin, and whether the boards changed.</summary>
public sealed record PortalTickInfo(bool AutoReadDue, bool SignInReminderDue, PortalBinAsk? BinAsk, bool Changed)
{
    public static PortalTickInfo Nothing { get; } = new(false, false, null, false);
}

public sealed record PortalActionResult(bool Ok, PortalProblem Problem, int Items = 0, int FilesLeft = 0);
