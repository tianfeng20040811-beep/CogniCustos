namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 55: what a file of a mail is, as the files section shows it (the kinds of <c>MailFileRules.KindOf</c>).</summary>
public enum MailFileRowKind { Pdf, Word, Slides, Sheet, Text, Picture, Calendar, Zip, Mail, Other }

/// <summary>Taken: on this computer. Listed: still in the mail (R2). Refused: not taken, by R6 or R7. Gone: only its name is left (M12).</summary>
public enum MailFileRowState { Listed, Taken, Refused, Gone }

/// <summary>
/// One file of one mail. <paramref name="Reason"/> says why a refused or gone file was not taken: program, macros, unknown,
/// too_large, mismatch, packed. <paramref name="Path"/> is the file on this computer, for a taken one.
/// </summary>
public sealed record MailFileInfo(long Id, string MailKey, string Name, MailFileRowKind Kind, long Bytes, bool InText,
    MailFileRowState State, string? Reason, string? Path);

/// <summary>What a press on 「取出」 came to (R2, R27).</summary>
public enum MailFileGetResult
{
    Taken,
    /// <summary>R6, R7: not taken after all; the file says why.</summary>
    Refused,
    /// <summary>M12, first sentence: only the name is left in the mail.</summary>
    Gone,
    /// <summary>M12, second sentence: the mail is no longer in its mail file.</summary>
    MailMissing,
    /// <summary>The disk would not take it (full, read-only, in use).</summary>
    Failed,
    /// <summary>The mail is only partly in the mail file, and so is this file: nothing was kept.</summary>
    Cut,
    /// <summary>Another program has the mail file to itself for now.</summary>
    Busy,
    /// <summary>No such file any more.</summary>
    NotFound,
    /// <summary>This build keeps no mail files.</summary>
    NotAvailable,
    /// <summary>Design 44: the mail account could not be reached; <see cref="MailFileGet.Trouble"/> says why.</summary>
    AccountTrouble,
    /// <summary>Design 44: the account the mail came from is no longer in the settings.</summary>
    AccountGone,
}

public sealed record MailFileGet(MailFileGetResult Result, MailFileInfo? File)
{
    /// <summary>For AccountTrouble: what went wrong, and which mailbox (the part of its address after the @).</summary>
    public MailProblem Trouble { get; init; }

    public string Place { get; init; } = string.Empty;
}

/// <summary>R20: the words of a text, calendar or mail file, for the overlay that shows a mail's text. <paramref name="Cut"/>: longer than shown.</summary>
public sealed record MailFileText(string Text, bool Cut);

/// <summary>
/// One row of the "Files from mail" list (design 55, section 2): a taken file, the newest mail it came in, the course code in that
/// mail's subject (null: none) and how many mails carry the same content (R10). <paramref name="InKnowledge"/>: a material in the
/// knowledge base was read from this copy, so 「删掉」 says its text stays there but the original will not open.
/// </summary>
public sealed record MailFileListedInfo(MailFileInfo File, string Subject, string Sender, DateTime? Sent, string? Course, int Mails,
    bool InKnowledge = false);

/// <summary>How many files from mail this computer keeps and what they hold; <paramref name="Full"/>: R4's limit is reached (M7).</summary>
public sealed record MailFileTotals(int Files, long Bytes, bool Full)
{
    public static MailFileTotals None { get; } = new(0, 0, false);
}

/// <summary>
/// Design 55, R26: a cloud drive's link in a mail, listed after the mail's files: the address, its host (the question names it),
/// the drive (OneDrive, SharePoint, Google Drive, Dropbox), what it is called (null: the row shows the address shortened) and what
/// a press does (design 26, R18: <see cref="LinkView.No"/> opens at once, <see cref="LinkView.First"/> asks in the row first).
/// </summary>
public sealed record MailCloudLinkInfo(string Url, string Host, string Drive, string? Name, string Ask);

/// <summary>Design 55 (line E, after the course): the files that came with mail. Every member has a default, so sources without them keep working.</summary>
public partial interface IShellDataSource
{
    /// <summary>The files of one mail in the mail's order; empty when it listed none, or it was read before files were listed.</summary>
    IReadOnlyList<MailFileInfo> MailFilesOf(string mailKey) => [];

    /// <summary>Design 61, R4: the files of one mail whose copy a material in the knowledge base was read from, by their id.</summary>
    IReadOnlySet<long> MailFilesInKnowledge(string mailKey) => new HashSet<long>();

    /// <summary>R26: the cloud-drive links of one mail in its order; none for advertising, or once the mail's text was cleared (ruling ㉞).</summary>
    IReadOnlyList<MailCloudLinkInfo> MailCloudLinksOf(string mailKey) => [];

    /// <summary>R2, R27: takes one listed file out of its mail now. It may have to look through a mailbox: call it off the UI thread.</summary>
    MailFileGet GetMailFile(long id) => new(MailFileGetResult.NotAvailable, null);

    /// <summary>R21: copies a taken file to <paramref name="destination"/>, marked as coming from the internet (R13). Null when saved, else why not.</summary>
    string? SaveMailFile(long id, string destination) => CogniCustos.Ui.Localization.Localizer.Get("MailFiles.SaveFailed");

    /// <summary>R20: a kind this app cannot show opens in the computer's own program, only after the student agreed (M17). Null when it opened.</summary>
    string? OpenMailFileOutside(long id) => CogniCustos.Ui.Localization.Localizer.Get("MailFiles.OutsideFailed");

    /// <summary>R20: the words of a text, calendar or mail file; null when they cannot be read.</summary>
    MailFileText? MailFileTextOf(long id) => null;

    /// <summary>
    /// R17: 「认日程」 over taken files of mail, or over the one picture <paramref name="picture"/> (its PNG, read on this computer
    /// first, reporting to <paramref name="progress"/> as a picture sent in the chat does): the program's answer to the student's
    /// line <paramref name="said"/>, in <paramref name="language"/> ("zh", "en"). Null where this build has no assistant.
    /// </summary>
    Task<AssistantReply?> FindDatesInMailFilesAsync(IReadOnlyList<long> ids, string said, string language, byte[]? picture = null,
        IProgress<ImageAskProgress>? progress = null, CancellationToken ct = default) => Task.FromResult<AssistantReply?>(null);

    /// <summary>The "Files from mail" list (step 5), newest first, each content once (R10). A file deleted outside drops out (R28).</summary>
    IReadOnlyList<MailFileListedInfo> MailFilesListed() => [];

    /// <summary>For the knowledge page's 「邮件里的文件（5）」 and R4's M7 in the settings.</summary>
    MailFileTotals MailFilesTotal() => MailFileTotals.None;

    /// <summary>
    /// 「删掉」 in the list (R4: the student cleans up, never the program): the copy on this computer goes; the mails keep the file
    /// listed, to take again (R28). Null when it went, else why not.
    /// </summary>
    string? RemoveMailFile(long id) => CogniCustos.Ui.Localization.Localizer.Get("MailFiles.RemoveFailed");
}

/// <summary>Design 61, R3: one mail's files under an answer: the mail's line, the files the sentence named, and how many more the mail has.</summary>
public sealed record MailFileGroupInfo(string MailKey, string Line, IReadOnlyList<long> FileIds, int More, IReadOnlyList<string>? Rows = null,
    bool AddShown = false);
