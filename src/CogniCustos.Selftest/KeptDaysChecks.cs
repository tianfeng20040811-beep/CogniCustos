using System.Text.RegularExpressions;
using CogniCustos.Core;

namespace CogniCustos.Selftest;

/// <summary>12-24: the portal page said its reading record is kept for 180 days; the program keeps 90 (decided 11-30).</summary>
internal static partial class Program
{
    private static async Task KeptDaysChecks()
    {
        await Check("kept days: every number of days a page promises is the number the program goes by, in both languages", () =>
        {
            string? folder = null;
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null && folder is null; dir = dir.Parent)
            {
                var resources = Path.Combine(dir.FullName, "src", "CogniCustos.Ui", "Resources");
                if (File.Exists(Path.Combine(resources, "Lang.zh.axaml"))) folder = resources;
            }

            if (folder is null) return Task.FromResult(false);
            var promised = new (string Key, int[] Numbers)[]
            {
                ("Portal.Stored.Log", [PortalReadLog.KeepDays]),
                ("Privacy.Portal.Note", [PortalReadLog.KeepDays]),
                ("Portal.Stored.Pages", [PortalRules.PageDays]),
                ("Portal.Tip.SetAside", [PortalRules.SetAsideDays]),
                ("Inbox.SetAside.Header", [PortalRules.SetAsideDays]),
                ("Sandbox.Requests.Count", [SandboxStore.RequestsKept, (int)SandboxStore.KeptFor.TotalDays]),
            };
            var ok = true;
            foreach (var language in new[] { "zh", "en" })
            {
                var file = File.ReadAllText(Path.Combine(folder, $"Lang.{language}.axaml"));
                foreach (var (key, numbers) in promised)
                {
                    var text = Regex.Match(file, $"x:Key=\"{Regex.Escape(key)}\">([^<]*)<").Groups[1].Value;
                    var said = Regex.Matches(Regex.Replace(text, @"\{\d\}", string.Empty), @"\d+").Select(m => int.Parse(m.Value)).Order().ToList();
                    if (said.SequenceEqual(numbers.Order())) continue;
                    ok = false;
                    Console.WriteLine($"      {language} {key}: says {string.Join(", ", said)}, the program goes by {string.Join(", ", numbers)}: {text}");
                }
            }

            return Task.FromResult(ok);
        });
    }
}
