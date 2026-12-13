using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// One row inside a board card, in the format the designs use:
/// a date/time line, then the item, then (for incoming items) where it came from.
/// </summary>
public sealed class CardItem
{
    public CardItem(string title, string when = "", string? source = null, string? sourceFile = null,
        string? tag = null)
    {
        Title = title;
        When = when;
        Source = source;
        SourceFile = sourceFile;
        Tag = tag;
    }

    /// <summary>Design 06, F10: the kept piece this card came from (its text can be added to the knowledge base).</summary>
    public string? RawId { get; set; }

    /// <summary>A short chip in front of the title: "重要邮件".</summary>
    public string? Tag { get; set; }

    public bool HasTag => !string.IsNullOrWhiteSpace(Tag);

    /// <summary>Design 07, F12: where a calendar entry from a picture got its date (null for everything else).</summary>
    public CardOrigin? Origin { get; set; }

    /// <summary>e.g. "AKP202w Organizational Behavior Test 1".</summary>
    public string Title { get; set; }

    /// <summary>e.g. "11/27 3pm – 5pm".</summary>
    public string When { get; set; }

    /// <summary>Incoming items only: "From elearning.usm.my".</summary>
    public string? Source { get; set; }

    /// <summary>Incoming items only: "File Teaching Plan AKP202W 2026-2027".</summary>
    public string? SourceFile { get; set; }

    public bool HasWhen => !string.IsNullOrWhiteSpace(When);
    public bool HasSource => !string.IsNullOrWhiteSpace(Source);
    public bool HasSourceFile => !string.IsNullOrWhiteSpace(SourceFile);

    /// <summary>Opaque id used by a data source (proposal id, block id, note index).</summary>
    public string? Ref { get; set; }

    /// <summary>Set by the owning card when rows are clickable; null for plain rows.</summary>
    public RelayCommand? Command { get; set; }

    /// <summary>
    /// Incoming items: the name of the whole item when one item shows as several rows
    /// (one row per place it would be written to). Null when the row's own title is the name.
    /// </summary>
    public string? Heading { get; set; }

    /// <summary>Incoming items: when the event takes place, e.g. "12/15 15:00–17:00".</summary>
    public string? EventTime { get; set; }

    /// <summary>Incoming items: where the event takes place, when the source stated it.</summary>
    public string? Place { get; set; }

    /// <summary>Design 26, section 4: the class link's host (only the host; the card cannot open it); null without one.</summary>
    public string? LinkHost { get; set; }

    /// <summary>
    /// Design 26, section 4: what the card says about the link, worded by the source: it is in the original notice, the notice
    /// has several, or it was read from a picture. Null: nothing to say.
    /// </summary>
    public string? LinkNote { get; set; }

    /// <summary>
    /// Incoming items: set when the item is a study plan draft. The inbox then draws the plan card
    /// (the small week instead of a list of rows) and "view plan" opens the plan page.
    /// </summary>
    public StudyPlanSnapshot? Plan { get; set; }

    /// <summary>
    /// Incoming items from the school portal: what the portal card draws (kind, cleaned title, course,
    /// dates, submission, the read it came from). Null on every other row.
    /// </summary>
    public PortalCardInfo? Portal { get; set; }

    /// <summary>A mail card's facts (design 11): sender, sent time, preview, attachments, what the proposal holds now.</summary>
    public MailCardInfo? Mail { get; set; }

    /// <summary>The one-line form used in dialogs and tooltips.</summary>
    public string Summary => HasWhen ? $"{When} · {Title}" : Title;
}
