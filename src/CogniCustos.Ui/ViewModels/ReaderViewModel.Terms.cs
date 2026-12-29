using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 46, 2-4 R7: one line of 「本书的意思」: the book's words, where they stand, and their translation when it was asked for.</summary>
public sealed class ReaderTermRow : ObservableObject
{
    private ReaderBookTerm _term;
    private bool _saying;
    private bool _failed;

    public ReaderTermRow(ReaderBookTerm term, Action<ReaderTermRow> open, Action<ReaderTermRow> say)
    {
        _term = term;
        OpenCommand = new RelayCommand(() => open(this));
        SayCommand = new RelayCommand(() => say(this), () => CanSay);
    }

    public ReaderBookTerm Term => _term;
    public string Word => _term.Word;

    /// <summary>An index has no meaning, only the page numbers the book prints.</summary>
    public string Meaning => _term.Source == ReaderTermSource.Index ? string.Format(Localizer.Get("Reader.Term.Index"), _term.Meaning) : _term.Meaning;

    /// <summary>"《Software Engineering.pdf》第 312 页 · 书后的术语表".</summary>
    public string Where => string.Format(Localizer.Get(_term.Page > 0 ? "Reader.Term.Where" : "Reader.Term.Where.NoPage"), _term.Book, _term.Page, Localizer.Get(_term.Source switch
    {
        ReaderTermSource.Glossary => "Reader.Term.Source.Glossary",
        ReaderTermSource.Sentence => "Reader.Term.Source.Sentence",
        _ => "Reader.Term.Source.Index",
    }));

    public string OpenTip => Localizer.Get("Reader.Term.Open");
    public string Said => _term.SaidMeaning.Length == 0 ? string.Empty : _term.SaidWord + (Localizer.Current == Localizer.Chinese ? "：" : ": ") + _term.SaidMeaning;
    public bool HasSaid => Said.Length > 0;
    public string SaidNote => Localizer.Get("Reader.Term.Said");
    public string SayText => Localizer.Get(_saying ? "Reader.Term.Saying" : "Reader.Term.Say");
    public bool ShowSay => _term.CanSay && !HasSaid;
    public bool CanSay => ShowSay && !_saying;
    public bool Failed => _failed && !HasSaid;
    public string FailedText => Localizer.Get("Reader.Term.Failed");

    public RelayCommand OpenCommand { get; }
    public RelayCommand SayCommand { get; }

    internal void Saying(bool on)
    {
        _saying = on;
        if (on) _failed = false;
        Changed();
    }

    internal void Took(ReaderBookTerm? said)
    {
        _saying = false;
        _failed = said is null;
        if (said is not null) _term = said;
        Changed();
    }

    internal void Changed()
    {
        foreach (var name in new[] { nameof(Meaning), nameof(Where), nameof(OpenTip), nameof(Said), nameof(HasSaid), nameof(SaidNote), nameof(SayText), nameof(ShowSay), nameof(CanSay), nameof(Failed), nameof(FailedText) })
            OnPropertyChanged(name);
        SayCommand.RaiseCanExecuteChanged();
    }
}

public sealed partial class ReaderExchange
{
    /// <summary>What the student's textbooks say about the boxed word, above the model's words.</summary>
    public ObservableCollection<ReaderTermRow> BookTerms { get; } = [];
    public bool HasBookTerms => BookTerms.Count > 0;
    public string BookTermsTitle => Localizer.Get(BookTerms.Select(t => t.Term.DocumentId).Distinct().Count() > 1 ? "Reader.Term.Title.Many" : "Reader.Term.Title");

    internal void SetBookTerms(IEnumerable<ReaderTermRow> rows)
    {
        foreach (var row in rows) BookTerms.Add(row);
        OnPropertyChanged(nameof(HasBookTerms));
        OnPropertyChanged(nameof(BookTermsTitle));
    }
}

public sealed partial class ReaderViewModel
{
    /// <summary>Set by the shell: opens a material at a page (the book is often not the file that is open).</summary>
    public Action<string, int?>? OpenMaterial { get; set; }

    /// <summary>
    /// The book's meaning is there at once, before the model has answered; when the answer comes it moves above it. With no model, or a failed answer,
    /// it stays here until the next action or another file.
    /// </summary>
    public ObservableCollection<ReaderTermRow> BookTerms { get; } = [];
    public bool HasBookTerms => BookTerms.Count > 0;
    public string BookTermsTitle => Localizer.Get(BookTerms.Select(t => t.Term.DocumentId).Distinct().Count() > 1 ? "Reader.Term.Title.Many" : "Reader.Term.Title");

    private void LookInBooks(string actionId, string selection)
    {
        ClearBookTerms();
        if (_service is not { } service || actionId is not (ReaderActionIds.Translate or ReaderActionIds.Explain)) return;
        try
        {
            foreach (var term in service.BookTerms(selection)) BookTerms.Add(new ReaderTermRow(term, OpenTerm, row => _ = SayTermAsync(row)));
        }
        catch (Exception)
        {
            BookTerms.Clear(); // the answer does not wait for this
        }

        BookTermsChanged();
    }

    private void HandBookTerms(ReaderExchange exchange)
    {
        exchange.SetBookTerms(BookTerms.ToList());
        ClearBookTerms();
    }

    internal void ClearBookTerms()
    {
        if (BookTerms.Count == 0) return;
        BookTerms.Clear();
        BookTermsChanged();
    }

    private void BookTermsChanged()
    {
        OnPropertyChanged(nameof(HasBookTerms));
        OnPropertyChanged(nameof(BookTermsTitle));
    }

    private void OpenTerm(ReaderTermRow row) => OpenMaterial?.Invoke(row.Term.DocumentId, row.Term.Page > 0 ? row.Term.Page : null);

    public async Task SayTermAsync(ReaderTermRow row)
    {
        if (_service is not { } service || !row.CanSay) return;
        row.Saying(true);
        try
        {
            row.Took(await service.SayTermAsync(row.Term).ConfigureAwait(true));
        }
        catch (Exception)
        {
            row.Took(null);
        }
    }
}
