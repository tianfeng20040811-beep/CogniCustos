using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>W15 (12-24): something the student wants written down goes into the notes of the Today page, in their own words.</summary>
public sealed partial class CogniCustosRuntime
{
    /// <summary>
    /// Null: not a note, and the turn goes on. With a day to come in it the sentence stays a matter for the calendar ("帮我记一下：下周一带学生证"), and
    /// words that only say to put it down also when it is today or an hour of the student's is said, or while the program waits for a name.
    /// </summary>
    private async Task<ChatReply?> NoteAskedAsync(string message, CancellationToken ct, bool surely = false)
    {
        if (NoteAsked.Read(message) is not { } note || Sandbox is not SandboxStore store) return null;
        // "take a note: bring the charger to the lab": the 2B's reading put the name of a quiz in front of it, and nobody had spoken of that quiz (12-29)
        if ((_meant?.Typed ?? _rawSaid) is { } typed && NoteAsked.Read(typed) is { Named: true, Text.Length: > 3 } own && note.Text.Length > own.Text.Length && note.Text.EndsWith(own.Text, StringComparison.OrdinalIgnoreCase)
            && note.Text[..^own.Text.Length].Trim(' ', ':', '：') is var ahead && !_talkSoFar.TakeLast(2).Any(t => (t.Said + "\n" + t.Answer).Contains(ahead, StringComparison.OrdinalIgnoreCase))) note = own;
        var today = FrameClock().Date;
        var hour = IntentFrame.AllTimes(note.Text).Count > 0;
        if (!surely && ImageEvents.DatesIn(note.Text, today).Any(d => d.Date > today || d.Date == today && hour)) return null;
        if (!surely && !note.Named && (hour && !NoteAsked.OpeningHours(note.Text) || CurrentFrame is { Waiting: "title" } || ImageEvents.DatesIn(note.Text, today).Any(d => d.Date >= today))) return null;
        if (note.Text.Length == 0) return NoteReply(message, FrameMessages.T92());
        if (NoteAsked.HoldsSecret(note.Text)) return NoteReply(message, FrameMessages.T94());

        try
        {
            var added = await store.AddStudentNoteAsync(note.Text, ct).ConfigureAwait(false);
            Log?.Invoke(added ? "note: written by the program, in the student's words" : "note: already there, nothing written");
            return NoteReply(message, added ? FrameMessages.T90(note.Text) : FrameMessages.T91(note.Text));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Data.Common.DbException)
        {
            Log?.Invoke("note: not written: " + e.Message);
            return NoteReply(message, FrameMessages.T93());
        }
    }

    /// <summary>"jot down: …", "take a note: …", 「记一条笔记：…」: it says itself that it is a note, whatever a reading takes it for (2B, 12-29: "Sure, ask her.").</summary>
    private static readonly System.Text.RegularExpressions.Regex SaysNote = new(
        @"^\W*(?:(?:please|pls|ok(?:ay)?|also|and|can\s+you|could\s+you)\W+)*(?:(?:take|make|write|add)\s+(?:a|me\s+a|one)\s+(?:(?:quick|short|new|small|little)\s+)?note|(?:jot|note)\s+(?:this\s+|it\s+)?down)\s*:|^\W*(?:帮我|请|麻烦你?|给我|\s)*(?:记|写|加)(?:一?[条个则])?笔记\s*[:：]",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private ChatReply NoteReply(string message, string answer)
    {
        var route = new RouteTrace("chat", "note", null, "", 0, [], null, true, false, null, null);
        Remember(message, answer, withOwnNotes: true);
        RecordRequest(message, new Trace { Model = "program:note" }, answer, route);
        return ChatReply.Of(answer) with { ByProgram = true, Route = route };
    }
}
