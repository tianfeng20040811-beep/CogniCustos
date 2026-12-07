using System.Globalization;
using System.Net.NetworkInformation;
using System.Text.Json;
using CogniCustos.Contracts;
using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>
/// Mail reading for the interface (design 11, 6.6): translation only. Reading, judging and recording happen in Core;
/// the facts of each card come from the mail ledger, the current values from the proposal itself.
/// </summary>
public sealed partial class RuntimeShellDataSource
{
    public MailStatusInfo MailStatus()
    {
        try
        {
            var setup = _rt.GetMailSetup();
            var last = _rt.Mail.LastFinished();
            var waiting = 0;
            if (last is not null)
            {
                var pendingIds = _rt.Gate.Pending().Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
                waiting = _rt.Mail.OfRead(last.ReadId).Count(f => f.ProposalId is { } id && pendingIds.Contains(id));
            }

            var folderProblem = setup.FolderPath.Length == 0 ? MailProblem.None
                : !setup.FolderExists ? MailProblem.FolderMissing
                : setup.FolderFiles == 0 ? MailProblem.FolderEmpty
                : MailProblem.None;
            return new MailStatusInfo(true, setup.FolderPath, setup.FolderName, setup.FolderFiles, folderProblem,
                setup.ThunderbirdOn, setup.ThunderbirdFound, setup.ThunderbirdSelected, setup.Busy,
                last is null ? null : ToResult(last), waiting);
        }
        catch (Exception)
        {
            return MailStatusInfo.NotWired with { Available = true };
        }
    }

    public async Task<MailReadResult> MailRecheckAsync(CancellationToken ct = default)
    {
        var outcome = await Task.Run(() => _rt.RunMailReadAsync(ct, recheckRecent: true), ct).ConfigureAwait(false);
        return ToResult(outcome);
    }

    public async Task<MailReadResult> MailReadAsync(CancellationToken ct = default)
    {
        var outcome = await Task.Run(() => _rt.RunMailReadAsync(ct), ct).ConfigureAwait(false);
        return ToResult(outcome);
    }

    public MailProblem SetMailFolder(string? path) => _rt.SetMailFolder(path) switch
    {
        MailTrouble.None => MailProblem.None,
        MailTrouble.FolderMissing => MailProblem.BadFolder,
        _ => MailProblem.OwnFolder,
    };

    /// <summary>Design 11, F10: the mails one read newly found and what became of each.</summary>
    public IReadOnlyList<MailReadItem> MailReadItems(string readId, int limit)
    {
        if (!readId.StartsWith('m') || !long.TryParse(readId[1..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)) return [];
        return _rt.Mail.OfRead(id, limit)
            .Select(f => new MailReadItem(f.Key, f.Subject, f.SenderName, f.SenderAddress, f.SentAt?.LocalDateTime, VerdictOf(f), f.Attachments.Count))
            .ToList();

        static MailVerdict VerdictOf(MailFacts f) => f.SkipReason switch
        {
            "duplicate" => MailVerdict.Duplicate,
            "old" => MailVerdict.Old,
            "past" => MailVerdict.Past,
            _ when f.ProposalId is not null => MailVerdict.Card,
            _ when f.Label == "promo" => MailVerdict.Promo,
            _ => MailVerdict.Routine,
        };
    }

    public MailOriginal? MailOriginalOf(string key)
    {
        if (_rt.Mail.ByKey(key) is not { } facts) return null;
        string? body = null;
        try
        {
            if (facts.ArtifactId is { } id) body = _rt.Raw.ReadText(id);
        }
        catch (Exception)
        {
            body = null;
        }

        return new MailOriginal(facts.Key, facts.Subject, facts.SenderName, facts.SenderAddress, facts.SentAt?.LocalDateTime,
            facts.SourceKind == "thunderbird" ? MailSourceKind.Thunderbird : MailSourceKind.Folder, facts.Mailbox, facts.Folder,
            facts.Attachments, body, facts.WasHtml, facts.Truncated);
    }

    private MailReadResult ToResult(MailReadOutcome o)
    {
        var problem = Problem(o.Trouble);
        var other = o.Trouble == MailTrouble.None
            ? o.Sources.Where(s => s.Trouble is not (MailTrouble.None or MailTrouble.FolderEmpty)).Select(s => Problem(s.Trouble)).FirstOrDefault()
            : MailProblem.None;
        var offline = false;
        try
        {
            offline = SettingsStore.Load(_rt.SettingsPath).UseThunderbird && !NetworkInterface.GetIsNetworkAvailable();
        }
        catch (Exception)
        {
            offline = false;
        }

        return new MailReadResult(o.ReadId > 0 ? "m" + o.ReadId.ToString(CultureInfo.InvariantCulture) : "", o.At.LocalDateTime, o.Trigger == "daily",
            o.NewMails, o.AlreadyRead, o.Cards, o.Routine, o.Promo, o.Unreadable, o.LeftOut, offline, problem, other,
            MailReadResult.NextFor(problem != MailProblem.None ? problem : other)) { Rechecked = o.Rechecked };
    }

    private static MailProblem Problem(MailTrouble trouble) => trouble switch
    {
        MailTrouble.None => MailProblem.None,
        MailTrouble.NotSetUp => MailProblem.NotSetUp,
        MailTrouble.FolderMissing => MailProblem.FolderMissing,
        MailTrouble.FolderEmpty => MailProblem.FolderEmpty,
        MailTrouble.NoMailboxSelected => MailProblem.NoMailboxSelected,
        MailTrouble.ThunderbirdMissing => MailProblem.ThunderbirdMissing,
        MailTrouble.Busy => MailProblem.Busy,
        MailTrouble.BadFolder => MailProblem.BadFolder,
        MailTrouble.OwnFolder => MailProblem.OwnFolder,
        _ => MailProblem.Failed,
    };

    /// <summary>The mail facts of the waiting proposals; a read that fails leaves the cards generic.</summary>
    private Dictionary<string, MailFacts> MailFactsOf(IReadOnlyList<Proposal> pending)
    {
        try
        {
            return _rt.Mail.ByProposal(pending.Select(p => p.Id)).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        }
        catch (Exception)
        {
            return new Dictionary<string, MailFacts>(StringComparer.Ordinal);
        }
    }

    /// <summary>One mail card: a row per change (the details list), the mail's subject as the heading, the facts on each row.</summary>
    private IEnumerable<CardItem> MailRows(Proposal proposal, ProposalPreview preview, MailFacts facts)
    {
        var info = MailCardOf(proposal, preview, facts);
        for (var i = 0; i < preview.Changes.Count; i++)
        {
            var change = preview.Changes[i];
            var row = new CardItem(change.Line, string.Empty, change.Label, null, tag: proposal.Tag)
            {
                Ref = proposal.Id,
                Mail = info,
            };
            if (i == 0)
            {
                row.Heading = facts.Subject;
                row.RawId = _rt.Raw.ForProposal(proposal.Id)?.Id; // review T8: design 06 F10 on mail cards too
            }
            yield return row;
        }
    }

    private MailCardInfo MailCardOf(Proposal proposal, ProposalPreview preview, MailFacts facts)
    {
        string? Field(Change c, string name)
        {
            using var doc = JsonDocument.Parse(c.Payload);
            return doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        }

        var block = proposal.Changes.FirstOrDefault(c => string.Equals(c.Target, PlannerTools.TargetScheduleAdd, StringComparison.OrdinalIgnoreCase));
        var task = proposal.Changes.FirstOrDefault(c => string.Equals(c.Target, BuiltinTools.TargetTasksAdd, StringComparison.OrdinalIgnoreCase));
        DateTime? Day(string? text) =>
            DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
        var date = block is null ? null : Field(block, "date");
        var start = block is null ? null : Field(block, "start");
        var end = block is null ? null : Field(block, "end");
        var place = block is null ? null : Field(block, "place");
        var due = task is null ? null : Field(task, "due");
        // edited: what the proposal holds now is not what the read proposed (R22)
        var edited = (block is not null && (date != facts.ProposedDate || start != facts.ProposedStart || end != facts.ProposedEnd))
                     || (block is null && task is not null && due != facts.ProposedDate);
        var readAt = _rt.Mail.ReadAt(facts.ReadId);
        return new MailCardInfo(facts.Key, facts.Subject, facts.SenderName, facts.SenderAddress, facts.SentAt?.LocalDateTime,
            facts.SourceKind == "thunderbird" ? MailSourceKind.Thunderbird : MailSourceKind.Folder, facts.Mailbox, facts.Folder,
            facts.Preview, facts.Attachments, CategoryOf(facts.Category), facts.Category is "exam" or "assignment",
            block is not null, Day(date), start, end, string.IsNullOrWhiteSpace(place) ? null : place, Day(due),
            facts.TimeKind switch { "range" => MailTimeKind.Range, "start" => MailTimeKind.Start, "deadline" => MailTimeKind.Deadline, _ => MailTimeKind.None },
            facts.FoundClock, facts.Evidence, edited, "m" + facts.ReadId.ToString(CultureInfo.InvariantCulture), readAt?.LocalDateTime,
            _rt.Mail.TriggerOf(facts.ReadId) == "daily", preview.Ok);
    }

    private static MailCategory CategoryOf(string category) => category switch
    {
        "exam" => MailCategory.Exam,
        "assignment" => MailCategory.Assignment,
        "admin" => MailCategory.Admin,
        "event" => MailCategory.Event,
        _ => MailCategory.Notice,
    };
}
