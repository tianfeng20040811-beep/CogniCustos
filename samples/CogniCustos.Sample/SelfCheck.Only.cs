using System.Reflection;
using CogniCustos.Ui.Localization;

namespace CogniCustos.Sample;

/// <summary>
/// CC_CHECK_ONLY=PlanDays,NoteVersion runs only those parts of --check (the methods named …Checks that take the check's folder and
/// answer yes or no), for one area while it is being changed. A full --check leaves the variable unset. A name that fits no part
/// is a failure, so a wrong name is not read as a pass.
/// </summary>
internal static partial class SelfCheck
{
    private static int RunOnly(string root, string only)
    {
        var parts = typeof(SelfCheck).GetMethods(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)
            .Where(m => m.Name.EndsWith("Checks", StringComparison.Ordinal) && m.ReturnType == typeof(bool)
                        && m.GetParameters() is [{ ParameterType: var type }] && type == typeof(string)).ToList();
        // the interface texts are in the app's resources; in a full run an earlier part has loaded them
        if (Avalonia.Application.Current is null)
        {
            Program.BuildAvaloniaApp().SetupWithoutStarting();
            SynchronizationContext.SetSynchronizationContext(null); // no UI loop runs here (see PortalChecks)
        }

        Localizer.SetLanguage(Environment.GetEnvironmentVariable("COGNI_LANG") == "en" ? Localizer.English : Localizer.Chinese);
        var ok = true;
        foreach (var name in only.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var chosen = parts.Where(m => m.Name.StartsWith(name, StringComparison.Ordinal)).ToList();
            if (chosen.Count == 0)
            {
                Console.WriteLine($"CHECK FAIL: no part of --check is named {name}");
                ok = false;
            }

            foreach (var part in chosen) ok &= (bool)part.Invoke(null, [root])!;
        }

        Console.WriteLine($"only {only}: ok {ok}");
        return ok ? 0 : 1;
    }
}
