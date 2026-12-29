namespace CogniCustos.Contracts;

/// <summary>
/// A model that can look at a picture. Kept apart from <see cref="IModelProvider"/> because
/// the payload is different (bytes in, text out) and because most providers cannot do it:
/// the text-only path must stay usable when no vision model is installed.
/// </summary>
public interface IVisionModel
{
    string Id { get; }

    bool IsAvailable { get; }

    /// <summary>Describe / answer about one PNG. Returns the model's text.</summary>
    Task<string> DescribeAsync(string prompt, byte[] png, CancellationToken ct = default);

    /// <summary>Asked fresh, never a remembered answer (design 07, R7). The default follows <see cref="IsAvailable"/>.</summary>
    VisionAvailability Probe() => IsAvailable ? VisionAvailability.Ready : VisionAvailability.NotInstalled;

    /// <summary>The model that runs after <see cref="Probe"/> (an installed size of the same name may stand in, R6).</summary>
    string ActiveModel => Id;

    /// <summary>Reads a picture with an output limit; Truncated when the limit cut it short.</summary>
    async Task<VisionReading> ReadAsync(string prompt, byte[] png, int maxTokens, CancellationToken ct = default)
        => new(await DescribeAsync(prompt, png, ct).ConfigureAwait(false), false);
}

/// <summary>Design 48, 4-2 R1: one block of text of a picture and where it stands, in points of the picture from its top left.</summary>
public sealed record PlacedWords(string Text, double X0, double Y0, double X1, double Y1)
{
    /// <summary>The edges of the cell or the coloured block around it when they could be seen, else those of the text.</summary>
    public double Left { get; init; } = X0;
    public double Right { get; init; } = X1;
    public double Top { get; init; } = Y0;
    public double Bottom { get; init; } = Y1;
}

/// <summary>Design 48, 4-2 R1: a picture reader that can also say where each block of text stands (a timetable is read by its rows and columns).</summary>
public interface IPlacedTextReader
{
    /// <param name="progress">How many of the picture's lines are read; a long picture read in pieces does not say.</param>
    Task<IReadOnlyList<PlacedWords>> ReadPlacedAsync(byte[] picture, CancellationToken ct = default, IProgress<(int Done, int Total)>? progress = null);
}

/// <summary>
/// Whether pictures can be read now (design 07, R4, R6, R7). NotFound (Fable 12-19, line 1166): as NotRunning, and no Ollama was
/// found on this computer either, so "start Ollama" would ask for something that cannot be done.
/// </summary>
public enum VisionAvailability { Ready, NotRunning, NotInstalled, NotLocal, NotFound }

public sealed record VisionReading(string Text, bool Truncated)
{
    /// <summary>How much the model thought before (or instead of) answering; 0 when it did not say.</summary>
    public int ThinkingChars { get; init; }
}
