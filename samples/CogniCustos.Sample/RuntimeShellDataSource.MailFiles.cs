using System.ComponentModel;
using System.Diagnostics;
using CogniCustos.Core;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Design 55, step 4: the files that came with mail, through the runtime's store.</summary>
public sealed partial class RuntimeShellDataSource
{
    public IReadOnlyList<MailFileInfo> MailFilesOf(string mailKey) => _rt.MailFiles.OfMail(mailKey).Select(Info).ToList();

    public IReadOnlySet<long> MailFilesInKnowledge(string mailKey)
    {
        var inKnowledge = _rt.MailFilesInKnowledge();
        return _rt.MailFiles.OfMail(mailKey).Where(f => f.Path is { } below && inKnowledge.Contains(below)).Select(f => f.Id).ToHashSet();
    }

    public MailFileGet GetMailFile(long id)
    {
        var (outcome, file) = _rt.MailFiles.Take(id);
        var now = _rt.MailFiles.Get(id) ?? file;
        return new MailFileGet(outcome switch
        {
            MailTakeOutcome.Taken or MailTakeOutcome.AlreadyTaken => MailFileGetResult.Taken,
            MailTakeOutcome.Refused => MailFileGetResult.Refused,
            MailTakeOutcome.Gone => MailFileGetResult.Gone,
            MailTakeOutcome.MailMissing => MailFileGetResult.MailMissing,
            MailTakeOutcome.Failed => MailFileGetResult.Failed,
            MailTakeOutcome.Cut => MailFileGetResult.Cut,
            MailTakeOutcome.Busy => MailFileGetResult.Busy,
            MailTakeOutcome.AccountGone => MailFileGetResult.AccountGone,
            MailTakeOutcome.NoPassword or MailTakeOutcome.SignInFailed or MailTakeOutcome.Unreachable or MailTakeOutcome.CertificateBad => MailFileGetResult.AccountTrouble,
            _ => MailFileGetResult.NotFound,
        }, now is null ? null : Info(now))
        {
            Trouble = outcome switch
            {
                MailTakeOutcome.NoPassword => MailProblem.PasswordMissing,
                MailTakeOutcome.SignInFailed => MailProblem.SignInFailed,
                MailTakeOutcome.Unreachable => MailProblem.ServerUnreachable,
                MailTakeOutcome.CertificateBad => MailProblem.CertificateBad,
                _ => MailProblem.None,
            },
            Place = now is null ? string.Empty : _rt.Mail.ByKey(now.MailKey)?.Mailbox ?? string.Empty,
        };
    }

    /// <summary>R21, R13: a copy where the student chose, marked as from the internet like the one kept here.</summary>
    public string? SaveMailFile(long id, string destination)
    {
        if (_rt.MailFiles.Get(id) is not { State: MailFileState.Taken } file || _rt.MailFiles.FullPath(file) is not { } source || !File.Exists(source))
            return Localizer.Get("MailFiles.NotHere");
        try
        {
            if (!string.Equals(Path.GetFullPath(source), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
                File.Copy(source, destination, overwrite: true); // Windows' own dialog asked before a file of that name was replaced
            MailFileStore.MarkFromInternet(destination);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return Localizer.Get("MailFiles.SaveFailed");
        }
    }

    /// <summary>R20, M17: only after the student agreed; the file carries the internet mark, so Office opens it in Protected View.</summary>
    public string? OpenMailFileOutside(long id)
    {
        if (_rt.MailFiles.Get(id) is not { State: MailFileState.Taken } file || _rt.MailFiles.FullPath(file) is not { } path || !File.Exists(path))
            return Localizer.Get("MailFiles.NotHere");
        try
        {
            using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            return null;
        }
        catch (Win32Exception)
        {
            return Localizer.Get("MailFiles.OutsideFailed"); // no program on this computer opens this kind
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            return Localizer.Get("MailFiles.OutsideFailed");
        }
    }

    /// <summary>
    /// R17: 「认日程」. A picture is read here first, on this computer only (the built-in reader, then a local vision model), and
    /// says what it read as a picture sent in the chat does; then the program lists the items by its rules (no model).
    /// </summary>
    public async Task<AssistantReply?> FindDatesInMailFilesAsync(IReadOnlyList<long> ids, string said, string language, byte[]? picture = null,
        IProgress<ImageAskProgress>? progress = null, CancellationToken ct = default)
    {
        using var conversation = _rt.HoldConversation();   // design 32, R9: the one it was asked in, however long the picture takes
        ImageReading? reading = null;
        if (picture is not null)
        {
            progress?.Report(new ImageAskProgress(ImageAskStage.Reading));
            reading = await _rt.ReadImageAsync(picture, ct).ConfigureAwait(false);
            if (reading.Ok) progress?.Report(new ImageAskProgress(ImageAskStage.Read, reading.Text, reading.Truncated));
        }

        var reply = await _rt.FileDatesReplyAsync(said, language, ids, reading, CancellationToken.None).ConfigureAwait(false);
        return Saved(new AssistantReply(reply.Answer.Trim(), reply.Notes)
        {
            Stamp = new AnswerStamp("program", string.Empty, false), Choices = reply.Choices, PendingReference = reply.ImageProposalId, Open = reply.Open,
        }, reply);
    }

    public MailFileText? MailFileTextOf(long id) =>
        _rt.MailFiles.TextOf(id, MailViewerViewModel.FileChars) is { } text ? new MailFileText(text.Text, text.Cut) : null;

    // ---------- step 5: the list, the totals, deleting ----------

    /// <summary>Section 2: every file taken out, one row per content, with the newest mail it came in.</summary>
    public IReadOnlyList<MailFileListedInfo> MailFilesListed()
    {
        var inKnowledge = _rt.MailFilesInKnowledge();
        return _rt.MailFiles.Listed()
            .Select(f => new MailFileListedInfo(Info(f.File), f.Subject, f.Sender, f.Sent?.LocalDateTime, f.Course, f.Mails,
                f.File.Path is { } below && inKnowledge.Contains(below)))
            .ToList();
    }

    /// <summary>R4: how many files, how big, and whether the limit a read keeps to (500 MB) is reached (M7).</summary>
    public MailFileTotals MailFilesTotal()
    {
        var listed = _rt.MailFiles.Listed();
        var bytes = _rt.MailFiles.TakenBytes();
        return new MailFileTotals(listed.Count, bytes, bytes >= _rt.Poller.FileAllowance().BytesKept);
    }

    /// <summary>R4, R28: 「删掉」 — the copy here goes, the mails list it again; a file open elsewhere stays and says so.</summary>
    public string? RemoveMailFile(long id)
    {
        if (_rt.MailFiles.Get(id) is not { State: MailFileState.Taken }) return Localizer.Get("MailFiles.NotHere");
        return _rt.MailFiles.Remove(id) ? null : Localizer.Get("MailFiles.RemoveFailed");
    }

    private MailFileInfo Info(MailFile file) => new(file.Id, file.MailKey, file.Name, Enum.TryParse<MailFileRowKind>(file.Kind.ToString(), out var kind) ? kind : MailFileRowKind.Other, file.Bytes, file.InText,
        file.State switch
        {
            MailFileState.Taken => MailFileRowState.Taken,
            MailFileState.Refused => MailFileRowState.Refused,
            MailFileState.Gone => MailFileRowState.Gone,
            _ => MailFileRowState.Listed,
        },
        file.Reason, _rt.MailFiles.FullPath(file));
}
