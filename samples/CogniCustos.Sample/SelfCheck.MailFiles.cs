using CogniCustos.Core;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Sample;

/// <summary>Design 55, step 4: the files of a mail through the real bridge, in a throw-away data folder. Nothing is opened in another program.</summary>
internal static partial class SelfCheck
{
    private static bool MailFileBridgeChecks(string root)
    {
        try
        {
            var runtime = CogniCustosRuntime.Create(Path.Combine(root, "mailfiles-check"));
            var source = new RuntimeShellDataSource(runtime);
            var folder = Path.Combine(root, "mailfiles-check-mails");
            DemoMailSet.WriteTo(folder, DateTime.Today);
            var setUp = source.SetMailFolder(folder) == MailProblem.None;
            source.MailReadAsync().GetAwaiter().GetResult();

            // 1. the exam made a card, so its seat plan came in with the read (R1)
            var exam = InboxEntry.Group(source.PendingCard().Items).FirstOrDefault(e => e.Mail?.Subject.StartsWith("ABC101", StringComparison.Ordinal) == true)?.Mail;
            var file = exam is null ? null : source.MailFilesOf(exam.Key).SingleOrDefault();
            var takenOk = file is { Name: "ABC101_seat_plan.pdf", Kind: MailFileRowKind.Pdf, State: MailFileRowState.Taken, Path: { } path } && File.Exists(path);

            // 2. 另存为…: byte for byte, marked as from the internet (R21, R13), even when the app's own copy lost its mark (a data
            //    folder on a USB stick keeps none; Windows would copy the mark along otherwise); a folder that is not there says so
            var stripped = false;
            if (file?.Path is { } own)
            {
                File.Delete(own + ":Zone.Identifier");
                try
                {
                    File.ReadAllText(own + ":Zone.Identifier");
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    stripped = true;
                }
            }

            var outFolder = Path.Combine(root, "mailfiles-check-out");
            Directory.CreateDirectory(outFolder);
            var saved = Path.Combine(outFolder, "seat plan.pdf");
            var saveOk = file is not null && source.SaveMailFile(file.Id, saved) is null && File.Exists(saved)
                         && File.ReadAllBytes(saved).AsSpan().SequenceEqual(File.ReadAllBytes(file.Path!));
            var zone = string.Empty;
            try
            {
                zone = File.ReadAllText(saved + ":Zone.Identifier");
            }
            catch (Exception e) when (e is IOException or NotSupportedException or UnauthorizedAccessException)
            {
                zone = e.GetType().Name;
            }

            var markOk = zone.Contains("ZoneId=3", StringComparison.Ordinal);
            var refusedOk = file is not null && source.SaveMailFile(file.Id, Path.Combine(outFolder, "not-there", "seat.pdf")) == Localizer.Get("MailFiles.SaveFailed")
                            && File.Exists(file.Path!);

            // 3. a PDF has no words for the text layer; an id that is not there is not found
            var noTextOk = file is not null && source.MailFileTextOf(file.Id) is null;
            var unknownOk = source.GetMailFile(987_654).Result == MailFileGetResult.NotFound;

            // 4. R28: the student deletes it; it is listed again and 取出 takes it from the mail once more
            var againOk = false;
            if (file is not null)
            {
                File.Delete(file.Path!);
                var listed = source.MailFilesOf(exam!.Key).Single();
                var got = source.GetMailFile(file.Id);
                againOk = listed.State == MailFileRowState.Listed && got is { Result: MailFileGetResult.Taken, File: { Path: { } back } } && File.Exists(back);
            }

            var ok = setUp && takenOk && stripped && saveOk && markOk && refusedOk && noTextOk && unknownOk && againOk;
            Console.WriteLine($"mailfiles: seat plan taken {takenOk}, own copy unmarked {stripped}, saved byte for byte {saveOk}, marked {markOk}, a missing folder says so {refusedOk}, " +
                              $"a PDF has no text {noTextOk}, unknown id {unknownOk}, deleted then got again {againOk}, ok {ok}");
            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"mailfiles: failed with {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }
}
