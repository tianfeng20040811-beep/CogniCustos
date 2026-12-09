using CogniCustos.Core;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Design 06, F6 through the bridge: an unconfirmed piece's original, adding it, or not mentioning it again.</summary>
public sealed partial class RuntimeShellDataSource
{
    private static IReadOnlyList<UnconfirmedMaterialInfo> UnconfirmedOf(ChatReply reply) =>
        reply.Unconfirmed.Select(u => new UnconfirmedMaterialInfo(u.Id, u.Title, u.Kind)).ToList();

    public RawMaterialInfo? RawMaterial(string id)
    {
        if (_rt.PreviewRaw(id) is not { } raw) return null;
        var text = raw.Text.Length > ShellViewModel.RawPreviewChars ? raw.Text[..ShellViewModel.RawPreviewChars] : raw.Text;
        return new RawMaterialInfo(raw.Artifact.Id, raw.Artifact.Title, raw.Artifact.Kind, raw.Artifact.Source,
            raw.Artifact.FetchedAt.LocalDateTime, raw.Text.Length, text, raw.Text.Length > ShellViewModel.RawPreviewChars);
    }

    public async Task<string?> RawAccept(string id)
    {
        var result = await _rt.AcceptRawAsync(id).ConfigureAwait(false);
        return result.Ok ? null : result.Content;
    }

    public bool RawDismiss(string id) => _rt.DismissRaw(id);
}
