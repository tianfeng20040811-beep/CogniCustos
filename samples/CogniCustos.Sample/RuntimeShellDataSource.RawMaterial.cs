using CogniCustos.Core;
using CogniCustos.Ui.Localization;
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
        return new RawMaterialInfo(raw.Artifact.Id, raw.Artifact.Title, KindText(raw.Artifact.Kind), raw.Artifact.Source,
            raw.Artifact.FetchedAt.LocalDateTime, raw.Text.Length, text, raw.Text.Length > ShellViewModel.RawPreviewChars);
    }

    /// <summary>
    /// 12-17: the kind of a text read, in the interface language, as the knowledge base names it once it is taken in. The store
    /// keeps "email", "web" or "portal", and the dialog showed that word as it was ("email" on a Chinese screen). Any other kind
    /// is shown as stored.
    /// </summary>
    internal static string KindText(string kind) => kind switch
    {
        "email" => Localizer.Get("Knowledge.Origin.Mail"),
        "web" => Localizer.Get("Knowledge.Origin.Web"),
        "portal" => Localizer.Get("Knowledge.Origin.PortalPage"),
        _ => kind,
    };

    public async Task<string?> RawAccept(string id)
    {
        var result = await _rt.AcceptRawAsync(id).ConfigureAwait(false);
        return result.Ok ? null : result.Content;
    }

    public bool RawDismiss(string id) => _rt.DismissRaw(id);
}
