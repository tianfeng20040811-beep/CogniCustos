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

/// <summary>Whether pictures can be read now (design 07, R4, R6, R7).</summary>
public enum VisionAvailability { Ready, NotRunning, NotInstalled, NotLocal }

public sealed record VisionReading(string Text, bool Truncated)
{
    /// <summary>How much the model thought before (or instead of) answering; 0 when it did not say.</summary>
    public int ThinkingChars { get; init; }
}
