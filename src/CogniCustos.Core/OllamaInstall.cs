namespace CogniCustos.Core;

/// <summary>
/// Fable 12-19 (pending list line 1166): whether Ollama can be found on this computer, asked only when the address in the settings is
/// this computer's and nothing answers there. It looks at files only: it starts no program and reads no registry. The answer is
/// "not found", never "not installed": an Ollama put somewhere else and left out of PATH is not found.
/// </summary>
public static class OllamaInstall
{
    private const string Program = "ollama.exe";

    /// <summary>The place its Windows installer uses, then every folder in PATH.</summary>
    /// <param name="localAppData">The user's local application data folder; null or empty when there is none.</param>
    /// <param name="path">The PATH variable as the system gives it.</param>
    /// <param name="exists">Whether a file is there.</param>
    public static bool Found(string? localAppData, string? path, Func<string, bool> exists)
    {
        if (!string.IsNullOrWhiteSpace(localAppData) && exists(Path.Combine(localAppData, "Programs", "Ollama", Program))) return true;
        return (path ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(folder => folder.Trim('"').Trim())
            .Any(folder => folder.Length > 0 && exists(Path.Combine(folder, Program)));
    }

    /// <summary><see cref="Found"/> with this computer's own folders. When it cannot look, it says found: the sentence then stays "not running".</summary>
    public static bool OnThisComputer()
    {
        try
        {
            return Found(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Environment.GetEnvironmentVariable("PATH"), File.Exists);
        }
        catch (Exception)
        {
            return true;
        }
    }
}
