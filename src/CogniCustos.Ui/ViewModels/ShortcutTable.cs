using System.Globalization;
using Avalonia.Input;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Ui.ViewModels;

/// <summary>Design 45, 1-7 D: one row of 快捷键: the keys as printed on the keyboard, and what they do.</summary>
public sealed record ShortcutRow(string Keys, string Text);

/// <summary>
/// Design 45, 1-7 D: the read-only table of 快捷键. The page keys and the search key are read from the shell's own
/// <c>KeyBindings</c> (<c>ShellView.axaml</c>), so a key changed there changes here. Esc and Enter are not key bindings but key
/// handlers in the views (the window's Esc runs <see cref="ShellViewModel.CloseTopmost"/>; in a box being edited Enter saves and
/// Esc drops the change; in a question box Enter sends and Shift+Enter starts a new line; the reader's number keys, page keys
/// and F2), so their rows are written here, and a UI test presses each of those keys to keep the rows true (待定 701).
/// </summary>
public static class ShortcutTable
{
    public static IReadOnlyList<ShortcutRow> Rows(IEnumerable<KeyBinding> bindings, ShellViewModel shell)
    {
        var rows = bindings.Where(b => b.Gesture is not null).Select(b => new ShortcutRow(KeysOf(b.Gesture!), TextOf(b, shell))).ToList();
        rows.Add(new ShortcutRow("Esc", Localizer.Get("Shortcuts.Esc")));
        rows.Add(new ShortcutRow("Enter", Localizer.Get("Shortcuts.Enter")));
        rows.Add(new ShortcutRow("Shift+Enter", Localizer.Get("Shortcuts.ShiftEnter")));
        // the reader's own keys (ReaderPage: the number keys, the page keys, F2 in the contents), the ones Help.Keys names too
        rows.Add(new ShortcutRow("1–9", Localizer.Get("Shortcuts.Quick")));
        rows.Add(new ShortcutRow("PgUp / PgDn", Localizer.Get("Shortcuts.Pages")));
        rows.Add(new ShortcutRow("F2", Localizer.Get("Shortcuts.Rename")));
        return rows;
    }

    /// <summary>What a key binding does; empty for a command this table does not know (a UI test wants every binding known).</summary>
    public static string TextOf(KeyBinding binding, ShellViewModel shell)
    {
        if (ReferenceEquals(binding.Command, shell.NavigateCommand) && binding.CommandParameter is string page)
            return string.Format(CultureInfo.CurrentCulture, Localizer.Get("Shortcuts.GoTo"), Localizer.Get("Nav." + page));
        return ReferenceEquals(binding.Command, shell.FocusSearchCommand) ? Localizer.Get("Shortcuts.Search") : string.Empty;
    }

    /// <summary>"Ctrl+1" for Ctrl+D1: the modifiers, then the key as printed on it.</summary>
    public static string KeysOf(KeyGesture gesture)
    {
        var parts = new List<string>();
        if (gesture.KeyModifiers.HasFlag(KeyModifiers.Control)) parts.Add("Ctrl");
        if (gesture.KeyModifiers.HasFlag(KeyModifiers.Shift)) parts.Add("Shift");
        if (gesture.KeyModifiers.HasFlag(KeyModifiers.Alt)) parts.Add("Alt");
        parts.Add(gesture.Key is >= Key.D0 and <= Key.D9
            ? ((int)gesture.Key - (int)Key.D0).ToString(CultureInfo.InvariantCulture)
            : gesture.Key.ToString());
        return string.Join("+", parts);
    }
}
