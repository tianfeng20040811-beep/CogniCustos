using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 23, R19 and S10: a close-reading result that stayed in the wrong language shows T4 (in its notes) and a button that
/// translates it with the model that answered; the translation takes the place of the text and T5 the place of T4. S11: then the
/// same button swaps the two, as under an answer of the assistant; the model is asked once.
/// </summary>
public sealed partial class ReaderExchange
{
    private bool _translating;
    private (string Text, IReadOnlyList<string> Notes)? _original;
    private (string Text, IReadOnlyList<string> Notes)? _translated;

    /// <summary>S11: the translation is shown, and the button reads 「看原文」.</summary>
    public bool ShowsTranslation { get; private set; }

    /// <summary>S11, a mind map: its other version (a map is drawn again as a new result, so the two are kept side by side).</summary>
    internal ReaderExchange? OtherVersion { get; private set; }

    /// <summary>"zh" or "en" when the button is offered.</summary>
    public string? TranslateTo { get; private set; }

    /// <summary>Set once at build.</summary>
    public string? TranslateToInit
    {
        init => TranslateTo = value;
    }

    public bool CanTranslate => TranslateTo is not null && !_translating;
    public string TranslateText => Localizer.Get(_translating ? "Assistant.Translate.Busy"
        : ShowsTranslation ? "Assistant.Translate.Original"
        : TranslateTo == "en" ? "Assistant.Translate.ToEnglish" : "Assistant.Translate.ToChinese");
    /// <summary>「原文」 is also what a result is compared with on this page, so 「看原文」 says which original.</summary>
    public string? TranslateTip => ShowsTranslation ? Localizer.Get("Reader.Translate.OriginalTip") : null;
    public bool ShowTranslate => TranslateTo is not null;
    public RelayCommand? TranslateCommand { get; internal set; }

    internal bool IsTranslating => _translating;

    internal void SetTranslating(bool on)
    {
        _translating = on;
        OnPropertyChanged(nameof(CanTranslate));
        OnPropertyChanged(nameof(TranslateText));
    }

    internal void Translated(string text, string note)
    {
        _original = (Answer, Notes);
        _translated = (text, [note]);
        Show(_translated.Value, translation: true);
    }

    /// <summary>S11: the other of the two texts, with its own notes; false while there is no translation yet.</summary>
    internal bool SwapText()
    {
        if (_original is not { } original || _translated is not { } translated) return false;
        Show(ShowsTranslation ? original : translated, !ShowsTranslation);
        return true;
    }

    /// <summary>S11, a mind map: <paramref name="translated"/> is this map in the other language.</summary>
    internal void PairWith(ReaderExchange translated)
    {
        (OtherVersion, translated.OtherVersion) = (translated, this);
        translated.TranslateTo = TranslateTo;
        translated.ShowsTranslation = true;
    }

    private void Show((string Text, IReadOnlyList<string> Notes) shown, bool translation)
    {
        (Answer, Notes, ShowsTranslation) = (shown.Text, shown.Notes, translation);
        OnPropertyChanged(nameof(ShowsTranslation));
        OnPropertyChanged(nameof(TranslateText));
        OnPropertyChanged(nameof(TranslateTip));
        OnPropertyChanged(nameof(Answer));
        OnPropertyChanged(nameof(Notes));
        OnPropertyChanged(nameof(HasNotes));
        OnPropertyChanged(nameof(ShowTranslate));
        OnPropertyChanged(nameof(CanTranslate));
        OnPropertyChanged(nameof(CopyText));
    }
}

public sealed partial class ReaderViewModel
{
    /// <summary>Set by the shell: the answer alone, to "zh" or "en", by the model that answered.</summary>
    public Func<string, string, string?, Task<AnswerTranslation?>>? TranslateAnswer { get; set; }

    private void WireTranslate(ReaderExchange exchange)
    {
        if (exchange.TranslateTo is null) return;
        exchange.TranslateCommand = new RelayCommand(() => _ = TranslateAsync(exchange));
    }

    public async Task TranslateAsync(ReaderExchange exchange)
    {
        if (exchange.TranslateTo is not { } to || !exchange.CanTranslate) return;
        if (exchange.SwapText()) return; // translated before: no second call
        if (exchange.OtherVersion is { } other)
        {
            other.InReview |= exchange.InReview; // one result, on the review sheet once
            PutInPlace(exchange, other);
            return;
        }

        if (TranslateAnswer is null) return;
        if (exchange.IsMap)
        {
            exchange.MapVersions.TryAdd(LanguageOf(exchange.Answer), exchange); // F26: this button makes a second map as well; the first is one press away
            await TranslateMapAsync(exchange, to).ConfigureAwait(true); // 12-10 ruling on P2-b
            return;
        }

        exchange.SetTranslating(true);
        try
        {
            var done = await TranslateAnswer(ReaderHighlights.Strip(exchange.Answer).Trim(), to, exchange.ModelId.Length > 0 ? exchange.ModelId : null).ConfigureAwait(true);
            if (done is null) Status = Localizer.Get("Assistant.Translate.Failed");
            else exchange.Translated(done.Text, done.Note);
        }
        catch (Exception ex)
        {
            Status = Localizer.Get("Assistant.Translate.Failed") + " " + Localizer.Reason(ex);
        }
        finally
        {
            exchange.SetTranslating(false);
        }
    }
}
