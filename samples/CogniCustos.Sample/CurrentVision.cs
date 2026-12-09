using CogniCustos.Contracts;
using CogniCustos.Core;

namespace CogniCustos.Sample;

/// <summary>
/// Review 3 #16a: the reader keeps one vision model for its whole life, but Settings can replace the runtime's while the
/// app runs. This hands every call to the runtime's current one (else the one given at the start); with neither, pictures
/// are not read.
/// </summary>
internal sealed class CurrentVision(CogniCustosRuntime runtime, IVisionModel? fallback = null) : IVisionModel
{
    private IVisionModel? Inner => runtime.Vision ?? fallback;

    public string Id => Inner?.Id ?? "vision:none";

    public bool IsAvailable => Inner?.IsAvailable ?? false;

    public Task<string> DescribeAsync(string prompt, byte[] png, CancellationToken ct = default) =>
        Inner is { } inner ? inner.DescribeAsync(prompt, png, ct) : throw new InvalidOperationException("no vision model");

    public VisionAvailability Probe() => Inner?.Probe() ?? VisionAvailability.NotInstalled;

    public string ActiveModel => Inner?.ActiveModel ?? string.Empty;

    public Task<VisionReading> ReadAsync(string prompt, byte[] png, int maxTokens, CancellationToken ct = default) =>
        Inner is { } inner ? inner.ReadAsync(prompt, png, maxTokens, ct) : throw new InvalidOperationException("no vision model");
}
