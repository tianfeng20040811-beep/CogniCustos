using System;
using System.Threading.Tasks;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// Design 23, R19 and S10: a close-reading result that stayed in the wrong language shows T4 (in its notes) and a button that
/// translates it with the model that answered; the translation takes the place of the text and T5 the place of T4.
/// </summary>
public sealed partial class ReaderExchange
{
    private bool _translating;

    /// <summary>"zh" or "en" when the button is offered.</summary>
    public string? TranslateTo { get; private set; }

    /// <summary>Set once at build.</summary>
    public string? TranslateToInit
    {
        init => TranslateTo = value;
    }

    public bool CanTranslate => TranslateTo is not null && !_translating;
    public string TranslateText => Localizer.Get(_translating ? "Assistant.Translate.Busy"
        : TranslateTo == "en" ? "Assistant.Translate.ToEnglish" : "Assistant.Translate.ToChinese");
    public bool ShowTranslate => TranslateTo is not null;
    public RelayCommand? TranslateCommand { get; internal set; }

    internal void SetTranslating(bool on)
    {
        _translating = on;
        OnPropertyChanged(nameof(CanTranslate));
        OnPropertyChanged(nameof(TranslateText));
    }

    internal void Translated(string text, string note)
    {
        Answer = text;
        Notes = [note];
        TranslateTo = null;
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
        if (exchange.TranslateTo is not { } to || !exchange.CanTranslate || TranslateAnswer is null) return;
        if (exchange.IsMap)
        {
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
            Status = Localizer.Get("Assistant.Translate.Failed") + " " + ex.Message;
        }
        finally
        {
            exchange.SetTranslating(false);
        }
    }
}
