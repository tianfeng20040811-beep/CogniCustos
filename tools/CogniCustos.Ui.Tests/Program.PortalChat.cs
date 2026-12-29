using Avalonia.Controls;
using Avalonia.VisualTree;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Tests;

/// <summary>Design 48, 4-8 (R2): a row of a portal read the student asked for in the chat says so in the record.</summary>
internal static partial class Program
{
    private static void PortalChatTests()
    {
        Test("privacy_portal_rows_of_a_read_asked_in_the_chat_carry_their_own_tag_in_both_languages", (vm, w) =>
        {
            var chat = new PortalAccessItem(new PortalAccessRow(DateTime.Now, "read", "elearning.example.edu", "/my/", null, "ok", Chat: true));
            var auto = new PortalAccessItem(new PortalAccessRow(DateTime.Now, "read", "elearning.example.edu", "/my/", null, "ok", Auto: true));
            var manual = new PortalAccessItem(new PortalAccessRow(DateTime.Now, "read", "elearning.example.edu", "/my/", null, "ok"));
            Check(chat.IsChat && !chat.IsAuto && !auto.IsChat && auto.IsAuto && !manual.IsChat && !manual.IsAuto,
                "the chat, automatic and manual rows are not told apart");
            try
            {
                foreach (var (lang, word) in new[] { (Localizer.Chinese, "对话"), (Localizer.English, "Chat") })
                {
                    Localizer.SetLanguage(lang);
                    Check(chat.ChatText == word, $"the chat tag reads '{chat.ChatText}', not '{word}'");

                    // and on the page: one row of each, the tag drawn on the chat row alone
                    vm.SetLanguageCommand.Execute(lang);
                    vm.OpenSettingsSection("Section.Privacy");
                    Pump();
                    vm.Settings.Privacy.PortalRecords.Clear();
                    foreach (var row in new[] { manual, chat, auto }) vm.Settings.Privacy.PortalRecords.Add(row);
                    Pump();
                    string[] Drawn(string tag) => Find<ItemsControl>(w, "PortalAccessRecords").GetVisualDescendants().OfType<Border>()
                        .Where(b => b.Name == tag && b.IsEffectivelyVisible).Select(b => (b.DataContext == chat ? "chat:" : b.DataContext == auto ? "auto:" : "manual:") + (b.Child as TextBlock)?.Text).ToArray();
                    Check(Drawn("PortalChatTag") is [var one] && one == "chat:" + word, $"{lang}: the chat tag is drawn on {string.Join(", ", Drawn("PortalChatTag"))}");
                    Check(Drawn("PortalAutoTag") is [var daily] && daily == "auto:" + Localizer.Get("Privacy.Portal.Auto"), $"{lang}: the automatic tag is drawn on {string.Join(", ", Drawn("PortalAutoTag"))}");
                    Stage4Shot(w, "portal-chat-" + lang);
                }
            }
            finally
            {
                Localizer.SetLanguage(Localizer.Chinese);
            }
        });
    }
}
