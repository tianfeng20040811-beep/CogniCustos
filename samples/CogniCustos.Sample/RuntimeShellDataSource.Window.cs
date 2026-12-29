using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Design 24 (line B): the window layout, kept in the settings file.</summary>
public sealed partial class RuntimeShellDataSource
{
    public string WindowLayout() =>
        string.Equals(SettingsStore.Load(_rt.SettingsPath).WindowLayout, ShellViewModel.LayoutFixed, StringComparison.OrdinalIgnoreCase)
            ? ShellViewModel.LayoutFixed
            : ShellViewModel.LayoutAdaptive;

    public string? SetWindowLayout(string layout)
    {
        try
        {
            var value = layout == ShellViewModel.LayoutFixed ? ShellViewModel.LayoutFixed : ShellViewModel.LayoutAdaptive;
            SettingsStore.Update(_rt.SettingsPath, s => s.WindowLayout == value ? null : s with { WindowLayout = value });
            return null;
        }
        catch (Exception ex)
        {
            return PlainErrors.Say(ex);
        }
    }

    public bool KeepOnTop() => SettingsStore.Load(_rt.SettingsPath).KeepOnTop;

    public string? SetKeepOnTop(bool on)
    {
        try
        {
            SettingsStore.Update(_rt.SettingsPath, s => s.KeepOnTop == on ? null : s with { KeepOnTop = on });
            return null;
        }
        catch (Exception ex)
        {
            return PlainErrors.Say(ex);
        }
    }

    public IReadOnlyDictionary<string, bool> PartsOpen() => SettingsStore.Load(_rt.SettingsPath).PartsOpen ?? [];

    public string? SetPartOpen(string part, bool open)
    {
        try
        {
            SettingsStore.Update(_rt.SettingsPath, s => s.PartsOpen is { } kept && kept.TryGetValue(part, out var was) && was == open
                ? null
                : s with { PartsOpen = new Dictionary<string, bool>(s.PartsOpen ?? []) { [part] = open } });
            return null;
        }
        catch (Exception ex)
        {
            return PlainErrors.Say(ex);
        }
    }
}
