using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui.Views;

/// <summary>
/// Design 46, 2-2: the pages that live in the shell view (To confirm, the review sheet, AI notes) scroll to a search
/// result and outline it for two seconds (<see cref="RevealFrame"/>).
/// </summary>
public sealed partial class ShellView
{
    private void HookReveal(ShellViewModel? old, ShellViewModel? now)
    {
        if (old is not null)
        {
            old.InboxRevealRequested -= OnInboxReveal;
            old.Study.Review.RevealRequested -= OnReviewReveal;
            old.Sandbox.RevealRequested -= OnSandboxReveal;
        }

        if (now is not null)
        {
            now.InboxRevealRequested += OnInboxReveal;
            now.Study.Review.RevealRequested += OnReviewReveal;
            now.Sandbox.RevealRequested += OnSandboxReveal;
        }
    }

    private void OnInboxReveal(InboxEntry entry) => RevealFrame.Show(this, "InboxCardRoot", entry);

    private void OnReviewReveal(ReviewRow row) => RevealFrame.Show(this, "ReviewRowRoot", row);

    private void OnSandboxReveal(object? row) => RevealFrame.Show(this, row switch
    {
        SandboxSectionRow => "SandboxSectionRoot",
        SandboxRequestRow => "SandboxRequestRoot",
        _ => "SandboxGuidanceRoot",
    }, row);
}
