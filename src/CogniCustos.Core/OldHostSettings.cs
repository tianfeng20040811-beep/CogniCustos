namespace CogniCustos.Core;

/// <summary>
/// Design 50, C13 (found by P12): what the old desktop host's "save and reconnect" writes from its six boxes. The old host is not
/// in the package. Like the new settings page (design 39, Z2 R5), the file's key text stays only while the cloud address stays
/// the same; otherwise an old key that this computer cannot open would be paired with the new address the next time the new
/// window opens the file.
/// </summary>
public static class OldHostSettings
{
    public static AppSettings Apply(AppSettings before, string? ollamaUrl, string? ollamaModel, string? sidecar,
        string? cloudBase, string? cloudModel, string? cloudKey)
    {
        var address = string.IsNullOrWhiteSpace(cloudBase) ? null : cloudBase.Trim();
        return before with
        {
            OllamaBaseUrl = ollamaUrl?.Trim() ?? before.OllamaBaseUrl,
            OllamaModel = ollamaModel?.Trim() ?? before.OllamaModel,
            PortalSidecarUrl = string.IsNullOrWhiteSpace(sidecar) ? null : sidecar.Trim(),
            CloudBaseUrl = address,
            CloudModel = string.IsNullOrWhiteSpace(cloudModel) ? null : cloudModel.Trim(),
            CloudApiKey = string.IsNullOrWhiteSpace(cloudKey) ? null : cloudKey.Trim(),
            CloudApiKeyStored = CloudAccountFile.SameAddress(address, before.CloudBaseUrl) ? before.CloudApiKeyStored : null,
        };
    }
}
