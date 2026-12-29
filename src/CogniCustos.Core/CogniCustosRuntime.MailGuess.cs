using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <param name="Looked">Mails from senders the student does not know, not looked at before.</param>
/// <param name="Tagged">Of these, the ones that got a tag.</param>
/// <param name="Model">The model that was asked; null: none on this computer that may be, so only the rule was used.</param>
public sealed record MailGuessResult(int Looked, int Tagged, string? Model);

/// <summary>Design 48, 4-6 d: after a read, mail from senders the student does not know is looked at once more, on this computer only.</summary>
public sealed partial class CogniCustosRuntime
{
    private readonly SemaphoreSlim _guessGate = new(1, 1);

    public IReadOnlyList<string> TrustedMailSenders => SettingsStore.Load(SettingsPath).TrustedMailSenders ?? [];

    /// <summary>「不是」: this sender's mail has no tag any more, and the model is not asked about it again.</summary>
    public bool TrustMailSender(string address)
    {
        var settings = SettingsStore.Load(SettingsPath);
        if (MailGuess.Trust(settings.TrustedMailSenders, address) is not { } list) return false;
        SettingsStore.Save(SettingsPath, settings with { TrustedMailSenders = list });
        return true;
    }

    public bool ForgetTrustedMailSender(string address)
    {
        var settings = SettingsStore.Load(SettingsPath);
        var list = (settings.TrustedMailSenders ?? []).ToList();
        if (list.RemoveAll(a => string.Equals(a, address?.Trim(), StringComparison.OrdinalIgnoreCase)) == 0) return false;
        SettingsStore.Save(SettingsPath, settings with { TrustedMailSenders = list });
        return true;
    }

    /// <summary>
    /// Mail of the last two weeks that the rules did not call advertising, from a sender who is not important, whose cards the student
    /// never confirmed and who was not answered with 「不是」: at most 30 a round, newest first. Null while another round runs.
    /// </summary>
    public async Task<MailGuessResult?> GuessNewMailAsync(CancellationToken ct = default)
    {
        if (!await _guessGate.WaitAsync(0, ct).ConfigureAwait(false)) return null;
        try
        {
            var settings = SettingsStore.Load(SettingsPath);
            var known = Mail.ConfirmedSenders();
            var rows = Mail.NotGuessed(DateTime.Today.AddDays(-MailGuess.Days), 500)
                .Where(m => m.SenderAddress.Length > 0 && !known.Contains(m.SenderAddress) && !NotReadSenders.Has(settings.TrustedMailSenders, m.SenderAddress)
                            && ImportantSenders.Match(settings.ImportantSenders, m.SenderName, m.SenderAddress) is null)
                .Take(MailGuess.RoundLimit).ToList();
            var model = OnDevice.Reasoning(Models) is { } found && MailGuess.MayAsk(found) ? found : null;
            int looked = 0, tagged = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var row in rows)
            {
                ct.ThrowIfCancellationRequested();
                var body = row.ArtifactId is { } id ? Raw.ReadText(id) ?? row.Preview : row.Preview;
                var word = MailGuess.ByRule(row.Subject, body);
                if (word is null)
                {
                    if (model is null || clock.Elapsed > MailDigest.RoundTime) continue; // stays open for a later round
                    word = await MailGuess.AskAsync(model, $"{row.SenderName} <{row.SenderAddress}>", row.Subject, body, ct).ConfigureAwait(false);
                    if (word is null)
                    {
                        model = null; // it does not answer now; the next round asks again
                        continue;
                    }
                }

                Mail.SetGuess(row.Key, word);
                looked++;
                if (word != MailGuess.Normal) tagged++;
            }

            if (looked > 0) Console.Error.WriteLine($"mail tags: looked at {looked}, tagged {tagged}, {clock.ElapsedMilliseconds} ms, {model?.Id ?? "rules only"}");
            return new MailGuessResult(looked, tagged, model?.Id);
        }
        finally
        {
            _guessGate.Release();
        }
    }
}
