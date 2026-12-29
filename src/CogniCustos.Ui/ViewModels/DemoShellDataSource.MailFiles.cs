namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 55 in the demo: the exam mail's seat plan, taken. Nothing leaves the demo: saves, takes and outside opens are
/// written down for the tests, which may put rows of their own in <see cref="MailFiles"/> and point the paths at real files.
/// </summary>
public sealed partial class DemoShellDataSource
{
    private const string DemoMailFilesRoot = @"C:\made-up\CogniCustos\mail-files";

    /// <summary>Where the files from mail are kept: a file read for the knowledge base from under it came by mail (R22). Tests point it at their folder.</summary>
    public string MailFilesRoot { get; set; } = DemoMailFilesRoot;

    private Dictionary<string, List<MailFileInfo>>? _mailFiles;

    /// <summary>The files of each mail, by its key (the exam mail of the demo set is "mail:demo-01").</summary>
    public Dictionary<string, List<MailFileInfo>> MailFiles => _mailFiles ??= new(StringComparer.Ordinal)
    {
        ["mail:demo-01"] =
        [
            new MailFileInfo(1, "mail:demo-01", "ABC101_seat_plan.pdf", MailFileRowKind.Pdf, 421_888, false, MailFileRowState.Taken, null,
                System.IO.Path.Combine(DemoMailFilesRoot, "ABC101", "ABC101_seat_plan.pdf")),
        ],
    };

    /// <summary>R28 as the real store does it: a taken file that is not on the disk is listed again. Off, so the made-up path still shows a taken file.</summary>
    public bool CheckMailFilesOnDisk { get; set; }

    /// <summary>What 「取出」 comes to, by file; a file not in it is taken (into the folder of the file's own path).</summary>
    public Dictionary<long, MailFileGetResult> MailFileGets { get; } = [];

    public List<long> GotMailFiles { get; } = [];

    public List<(long Id, string Destination)> SavedMailFiles { get; } = [];

    public List<long> OpenedOutside { get; } = [];

    /// <summary>The words a text, calendar or mail file shows, by file.</summary>
    public Dictionary<long, MailFileText> MailFileTexts { get; } = [];

    public IReadOnlySet<long> MailFilesInKnowledge(string mailKey) =>
        MailFilesOf(mailKey).Where(f => f.Path is { } path && KnowledgeDocuments().Any(d => string.Equals(d.Path, path, StringComparison.OrdinalIgnoreCase)))
            .Select(f => f.Id).ToHashSet();

    public IReadOnlyList<MailFileInfo> MailFilesOf(string mailKey)
    {
        if (!MailFiles.TryGetValue(mailKey, out var files)) return [];
        if (CheckMailFilesOnDisk)
            for (var i = 0; i < files.Count; i++)
                if (files[i] is { State: MailFileRowState.Taken, Path: { } path } && !System.IO.File.Exists(path))
                    files[i] = files[i] with { State = MailFileRowState.Listed };
        return files.ToList();
    }

    public MailFileGet GetMailFile(long id)
    {
        GotMailFiles.Add(id);
        if (Find(id) is not { } at) return new MailFileGet(MailFileGetResult.NotFound, null);
        var (list, index) = at;
        var result = MailFileGets.GetValueOrDefault(id, MailFileGetResult.Taken);
        var file = list[index];
        var now = result switch
        {
            MailFileGetResult.Taken => file with { State = MailFileRowState.Taken },
            MailFileGetResult.Refused => file with { State = MailFileRowState.Refused, Reason = "mismatch", Path = null },
            MailFileGetResult.Gone => file with { State = MailFileRowState.Gone, Reason = null, Path = null },
            _ => file,
        };
        list[index] = now;
        return new MailFileGet(result, now);
    }

    public string? SaveMailFile(long id, string destination)
    {
        SavedMailFiles.Add((id, destination));
        return destination.Contains("readonly", StringComparison.OrdinalIgnoreCase) ? Localization.Localizer.Get("MailFiles.SaveFailed") : null;
    }

    public string? OpenMailFileOutside(long id)
    {
        OpenedOutside.Add(id);
        return null;
    }

    public MailFileText? MailFileTextOf(long id) => MailFileTexts.GetValueOrDefault(id);

    /// <summary>R15–R17 for the UI tests: where the exam card's date came from (null: the mail's own words, as the demo set has it).</summary>
    public MailDateFromInfo? ExamDateFrom { get; set; }

    /// <summary>R17's presses, for the UI tests: the files, the student's line, the language, and whether a picture came.</summary>
    public List<(IReadOnlyList<long> Ids, string Said, string Language, bool Picture)> FindDatesCalls { get; } = [];

    /// <summary>The demo's answer to 「认日程」: two items to pick from, as the program lists them (a picture reports its words first).</summary>
    public Task<AssistantReply?> FindDatesInMailFilesAsync(IReadOnlyList<long> ids, string said, string language, byte[]? picture = null,
        IProgress<ImageAskProgress>? progress = null, CancellationToken ct = default)
    {
        FindDatesCalls.Add((ids, said, language, picture is not null));
        if (picture is not null) progress?.Report(new ImageAskProgress(ImageAskStage.Read, "Quiz 2: 2026-12-22 10:00", false));
        var zh = language == "zh";
        return Task.FromResult<AssistantReply?>(new AssistantReply(zh ? "认出 2 条安排，要加哪条？" : "2 items found. Which should I add?", [])
        {
            Stamp = new AnswerStamp("program", string.Empty, false),
            // the first is long on purpose: a choice wraps in its button (window pass 12-17)
            Choices = zh
                ? ["1. ABC101 Midterm review with the whole tutorial group 12月22日 周二 10:00", "2. Lab test 12月23日 14:00", "都加（2）"]
                : ["1. ABC101 Midterm review with the whole tutorial group Tue 22 Dec 10:00", "2. Lab test 23 Dec 14:00", "Add all (2)"],
        });
    }

    // ---------- step 5: the list, the totals, deleting ----------

    /// <summary>The mail a test row came in, when it is not one of the demo set's (subject, sender, sent).</summary>
    public Dictionary<string, (string Subject, string Sender, DateTime? Sent)> MailFileMails { get; } = new(StringComparer.Ordinal);

    /// <summary>R4: the 500 MB limit, as the tests set it.</summary>
    public bool MailFilesFull { get; set; }

    /// <summary>「删掉」 refused for these (a file open elsewhere).</summary>
    public HashSet<long> MailFileRemoveFails { get; } = [];

    public List<long> RemovedMailFiles { get; } = [];

    public IReadOnlyList<MailFileListedInfo> MailFilesListed() =>
        MailFiles.Keys.SelectMany(MailFilesOf).Where(f => f.State == MailFileRowState.Taken)
            .GroupBy(f => f.Path ?? "#" + f.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var newest = g.OrderByDescending(f => f.Id).First();
                var (subject, sender, sent) = MailFileMails.TryGetValue(newest.MailKey, out var made) ? made
                    : MailOriginalOf(newest.MailKey) is { } mail ? (mail.Subject, mail.SenderName.Length > 0 ? mail.SenderName : mail.SenderAddress, mail.SentAt)
                    : (string.Empty, string.Empty, (DateTime?)null);
                var course = System.Text.RegularExpressions.Regex.Match(subject, @"\b[A-Z]{3}\d{3}\b");
                return new MailFileListedInfo(newest, subject, sender, sent, course.Success ? course.Value : null,
                    g.Select(f => f.MailKey).Distinct(StringComparer.Ordinal).Count(),
                    newest.Path is { } path && KnowledgeDocuments().Any(d => string.Equals(d.Path, path, StringComparison.OrdinalIgnoreCase)));
            })
            .OrderByDescending(f => f.File.Id)
            .ToList();

    public MailFileTotals MailFilesTotal()
    {
        var listed = MailFilesListed();
        return new MailFileTotals(listed.Count, listed.Sum(f => f.File.Bytes), MailFilesFull);
    }

    public string? RemoveMailFile(long id)
    {
        if (Find(id) is not { } at || at.List[at.Index] is not { State: MailFileRowState.Taken } file)
            return Localization.Localizer.Get("MailFiles.NotHere");
        if (MailFileRemoveFails.Contains(id)) return Localization.Localizer.Get("MailFiles.RemoveFailed");
        RemovedMailFiles.Add(id);
        // R28: every mail that carried the same content lists it again
        foreach (var list in MailFiles.Values)
            for (var i = 0; i < list.Count; i++)
                if (list[i].State == MailFileRowState.Taken && string.Equals(list[i].Path, file.Path, StringComparison.OrdinalIgnoreCase))
                    list[i] = list[i] with { State = MailFileRowState.Listed, Path = null };
        return null;
    }

    private (List<MailFileInfo> List, int Index)? Find(long id)
    {
        foreach (var list in MailFiles.Values)
            for (var i = 0; i < list.Count; i++)
                if (list[i].Id == id) return (list, i);
        return null;
    }
}
