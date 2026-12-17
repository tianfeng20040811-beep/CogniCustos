namespace CogniCustos.Core;

/// <summary>
/// Design 41, R7: a thing on the screen is named in a sentence by the interface's own words, from its language key, never by a copy.
/// The window's data source sets <see cref="Lookup"/>; without a window (the command line, the self-test) the words written here
/// are used, in the interface language.
/// </summary>
public static class InterfaceNames
{
    /// <summary>The interface's text for a language key; null, empty or "!key!" when it has none.</summary>
    public static Func<string, string?>? Lookup { get; set; }

    /// <summary>The mail report's title (Mail.Report.Title).</summary>
    public static string MailReport => Of("Mail.Report.Title", "这次读到的邮件", "Mail read this time");

    private static string Of(string key, string zh, string en) =>
        Lookup?.Invoke(key) is { Length: > 0 } text && !text.StartsWith('!') ? text : PromptLanguage.L(zh, en);
}
