namespace CogniCustos.Core;

/// <summary>Design 50, A7: a question about mail or the portal before either was read is answered by the program, with a button to the settings.</summary>
public sealed partial class CogniCustosRuntime
{
    public const string MailSettingsAction = "set:mail";
    public const string PortalSettingsAction = "set:portal";

    private ChatReply WithSettingsButton(ChatReply reply, string actionId)
    {
        var actions = Offer([new ChatAction(SettingsMessages.Open(), actionId)]);
        return reply with { Actions = actions, Choices = actions.Select(a => a.Label).ToList() };
    }

    /// <summary>A press of the button: the reply carries the id for the window; the command line only prints the sentence.</summary>
    private static ChatReply? SettingsPressed(string actionId) => actionId is MailSettingsAction or PortalSettingsAction or ReminderSettingsAction
        ? ChatReply.Of(SettingsMessages.Opened(actionId == MailSettingsAction ? InterfaceNames.MailSettings : actionId == PortalSettingsAction ? InterfaceNames.PortalSettings : InterfaceNames.ReminderSettings)) with { ByProgram = true, Open = actionId }
        : null;
}

public static class SettingsMessages
{
    public static string Open() => PromptLanguage.A("去设置", "Open Settings");

    public static string Opened(string section) => PromptLanguage.A($"设置打开了，在「{section}」这一栏。", $"Settings is open at \"{section}\".", $"Tetapan dibuka pada \"{section}\".");

    /// <summary>T123: nothing of the portal is on this computer yet.</summary>
    public static string T123() => PromptLanguage.A(
        $"这台电脑上还没有读过学校门户，所以答不了。先到「设置 › {InterfaceNames.PortalSettings}」登录，再读取一次。",
        $"The school portal has not been read on this computer yet, so there is nothing to answer from. Sign in under Settings › {InterfaceNames.PortalSettings}, then read it once.",
        $"Portal universiti belum dibaca dalam komputer ini, jadi saya belum dapat menjawab. Log masuk di Tetapan › {InterfaceNames.PortalSettings}, kemudian baca portal sekali.");
}
