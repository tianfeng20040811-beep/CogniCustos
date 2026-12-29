using CogniCustos.Contracts;

namespace CogniCustos.Core;

public sealed partial class CogniCustosRuntime
{
    /// <summary>
    /// Ruling of 12-24: a waiting card that gets "今晚12点" goes to 00:00 of the day after the one said. When the sentence names no day
    /// and the card is at that time already, its day stays.
    /// </summary>
    private static (DateTime Day, string? Note) NightDay(DateTime day, string? start, string said, bool daySaid, string? cardStart)
    {
        if (start is null || SpokenTimes.NightTwelve(said) is not { Before: false } night || night.Time != start) return (day, null);
        if (!daySaid && cardStart == start) return (day, null);
        var next = SpokenTimes.OnNight(night, day).Day;
        return (next, FrameMessages.T101(night.Text, next, start));
    }

    private static ChatReply WithNote(ChatReply reply, string? note) =>
        note is null ? reply : reply with { Answer = reply.Answer + "\n" + note };
}
