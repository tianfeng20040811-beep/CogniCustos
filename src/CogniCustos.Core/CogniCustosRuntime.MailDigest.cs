using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>Design 28, R14–R19: sorting mail from important senders after a read, on the model on this computer only.</summary>
public sealed partial class CogniCustosRuntime
{
    private readonly SemaphoreSlim _digestGate = new(1, 1);

    /// <summary>R15: the model the round would use; null when there is none on this computer.</summary>
    public IModelProvider? MailDigestModel => OnDevice.Reasoning(Models);

    /// <summary>
    /// R14: rows from important senders still without a summary (fewer than two tries), newest first, at most 30, five minutes
    /// in all. One round at a time: a second call while one runs returns null. Cards never wait for this.
    /// </summary>
    public async Task<MailDigestResult?> DigestImportantMailAsync(IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default)
    {
        if (!await _digestGate.WaitAsync(0, ct).ConfigureAwait(false)) return null;
        try
        {
            var since = ImportantSince ?? DateTime.Today.AddDays(-ImportantSenders.SinceMaxDays);
            var rows = Mail.PendingDigest(since, MailDigest.RoundLimit);
            var model = MailDigestModel;
            if (model is null || rows.Count == 0) return new MailDigestResult(rows.Count, 0, 0, 0, model?.Id, false);

            var lang = DigestLanguage;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int done = 0, summaries = 0, topics = 0;
            var stopped = false;
            foreach (var row in rows)
            {
                ct.ThrowIfCancellationRequested();
                if (clock.Elapsed > MailDigest.RoundTime)
                {
                    stopped = true;
                    break;
                }

                progress?.Report((done, rows.Count));
                var body = row.ArtifactId is { } id ? Raw.ReadText(id) ?? row.Preview : row.Preview;
                // design 28, ruling 2 (12-10: the built-in 1.5B sorted 5 of 8 demo mails right, under 80%): a specific category from
                // the rules stays; the model is asked only when the rules found a general notice
                var topic = row.TopicBy == "model" || row.Topic != "notice" ? null
                    : await MailDigest.ModelTopicAsync(model, row.Subject, body, ct).ConfigureAwait(false);
                var (summary, answered) = await MailDigest.ModelSummaryRoundAsync(model, row.Subject, body, lang, ct).ConfigureAwait(false);
                // real mail 12-11, ruling 2: a round the model answered and nothing passed is final ("没有写出摘要"), not "还没写好"
                Mail.SetDigest(row.Key, topic, summary, summary is null ? null : lang, model.Id, final: summary is null && answered);
                done++;
                if (summary is not null) summaries++;
                if (topic is not null) topics++;
            }

            progress?.Report((done, rows.Count));
            Console.Error.WriteLine($"mail digest: {done}/{rows.Count}, summaries {summaries}, model topics {topics}, {clock.ElapsedMilliseconds} ms, {model.Id}");
            return new MailDigestResult(rows.Count, done, summaries, topics, model.Id, stopped);
        }
        finally
        {
            _digestGate.Release();
        }
    }

    /// <summary>The language summaries are written in: the interface's.</summary>
    private static string DigestLanguage => PromptLanguage.Code != "en" ? "zh" : PromptLanguage.Malay ? "ms" : "en";

    /// <summary>
    /// Design 49, 5-2 R9: one kept summary written again in the interface language, because the student asked for it. The old one
    /// stays unless the new one passes the same checks; false when nothing was written (no model, the mail is gone, no good reply).
    /// Waits for a sorting round that is running.
    /// </summary>
    public async Task<bool> RewriteMailSummaryAsync(string key, CancellationToken ct = default)
    {
        await _digestGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (MailDigestModel is not { } model || Mail.ByKey(key) is not { } row) return false;
            var lang = DigestLanguage;
            var body = row.ArtifactId is { } id ? Raw.ReadText(id) ?? row.Preview : row.Preview;
            var (summary, _) = await MailDigest.ModelSummaryRoundAsync(model, row.Subject, body, lang, ct).ConfigureAwait(false);
            if (summary is null) return false;
            Mail.SetDigest(key, null, summary, lang, model.Id);
            return true;
        }
        finally
        {
            _digestGate.Release();
        }
    }
}
