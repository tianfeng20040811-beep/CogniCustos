namespace CogniCustos.Ui.ViewModels;

/// <summary>Whether a picture can be read now (design 07, 6.4).</summary>
public enum ImageInputState { Ready, NotRunning, NotInstalled, NotLocal, Unsupported, NotFound }

public sealed record ImageInputInfo(ImageInputState State, string Model = "", string Address = "", bool TextGoesToCloud = false)
{
    public static readonly ImageInputInfo Unsupported = new(ImageInputState.Unsupported);
}

public enum ImageAskStage { Reading, Read }

public sealed record ImageAskProgress(ImageAskStage Stage, string Text = "", bool Truncated = false);

/// <summary>How a pending card's date came from a picture; neutral fields, worded by the interface.</summary>
public sealed record CardOrigin(string Words, string Basis, DateTime Anchor, DateTime Date, string Start,
    bool YearAssumed, bool SlashAmbiguous, bool EndAssumed, bool AmPmUnclear, bool Edited)
{
    /// <summary>"image" or "text" (pasted text, user test 12-06 #19).</summary>
    public string Kind { get; init; } = "image";

    /// <summary>Real window 12-10: the year is not on the item's line but is written elsewhere in the picture or text.</summary>
    public bool YearInImage { get; init; }

    /// <summary>Design 40, R11 (C03): the end said on the next day ("02:00") when the card ends at 23:59 for it, or null.</summary>
    public string? EndNextDay { get; init; }

    /// <summary>Design 55, R17: the mail attachment the item was found in by 「认日程」 ("" for any other item).</summary>
    public string FileName { get; init; } = "";

    /// <summary>The attachment's page the item is on (0: none, or not from an attachment).</summary>
    public int Page { get; init; }
}
