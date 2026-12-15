namespace CogniCustos.Sample;

/// <summary>
/// A folder the sample's checks can actually write. The system temp folder is preferred, but some
/// locked-down environments refuse it for child processes; the program folder is the fallback.
/// </summary>
internal static class Scratch
{
    private static readonly Lazy<string> RootLazy = new(() =>
    {
        foreach (var root in new[] { Path.GetTempPath(), AppContext.BaseDirectory })
        {
            try
            {
                if (string.IsNullOrWhiteSpace(root)) continue;
                var probe = Path.Combine(root, "cc-probe-" + Guid.NewGuid().ToString("N")[..6] + ".tmp");
                File.WriteAllText(probe, "x");
                File.Delete(probe);
                return root;
            }
            catch (Exception)
            {
                // try the next candidate
            }
        }

        return AppContext.BaseDirectory;
    });

    /// <summary>The writable root for temporary check folders.</summary>
    public static string Root => RootLazy.Value;
}
