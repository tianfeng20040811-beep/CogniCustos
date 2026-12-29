using System.Text.RegularExpressions;

namespace CogniCustos.Core;

/// <summary>
/// Design 22, R28 (C08): the model's answer counts a relative date of the student's sentence wrong ("大后天" said to be 27 December on
/// 10 December). Only this case is checked, the one the program can be sure of: the sentence says exactly one relative date, and a
/// sentence of the answer that repeats those words reads another date. The model's words stay; one true line (T24) is added at the end.
/// </summary>
public sealed partial class CogniCustosRuntime
{
    // the answer's sentences: after 。！？!?, a new line, or a full stop followed by a space or the end
    private static readonly Regex AnswerSentence = new(@"(?<=[。！？!?\n])|(?<=\.)(?=\s|$)", RegexOptions.CultureInvariant);

    /// <summary>R28: the answer with T24 added at its end when it counts the sentence's one relative date wrong; else as it was.</summary>
    private ChatReply CheckRelativeDate(string message, ChatReply reply)
    {
        if (reply.ByProgram || string.IsNullOrWhiteSpace(reply.Answer)) return reply;
        var line = RelativeDateLine(message, reply.Answer, FrameClock().Date);
        return line is null ? reply : reply with { Answer = reply.Answer.TrimEnd() + "\n" + line };
    }

    /// <summary>
    /// Design 50, C16 (T140), after R28: a date written with another day's weekday. An answer R28 already corrected is left as it is.
    /// </summary>
    private ChatReply CheckWrittenDates(string message, ChatReply reply)
    {
        // not checked: a guide answer (its dates are the guide's examples) or a translated text (design 57)
        if (reply.ByProgram || !reply.DatesChecked || string.IsNullOrWhiteSpace(reply.Answer)) return reply;
        var today = FrameClock().Date;
        if (RelativeDateLine(message, reply.Answer, today) is not null || AnswerDateCheck.WrongWeekday(reply.Answer, today) is not { } wrong) return reply;
        return reply with { Answer = reply.Answer.TrimEnd() + "\n" + AnswerDateCheck.T140(wrong.Date, wrong.Said, today) };
    }

    /// <summary>R28: T24 when a sentence of <paramref name="answer"/> holds the relative date words and reads another date; else null.</summary>
    internal static string? RelativeDateLine(string message, string answer, DateTime today)
    {
        today = today.Date;
        var said = ImageEvents.DatesIn(message ?? string.Empty, today);
        // exactly one date in the sentence, and it is relative: no digits ("大后天", "下周一", "tomorrow")
        if (said.Count != 1 || Regex.IsMatch(said[0].Text, @"\d")) return null;
        var (span, date) = (said[0].Text.Trim(), said[0].Date);
        if (span.Length == 0) return null;
        foreach (var sentence in AnswerSentence.Split(answer ?? string.Empty))
        {
            if (sentence.IndexOf(span, StringComparison.OrdinalIgnoreCase) < 0) continue;
            if (ImageEvents.DatesIn(sentence, today).Any(d => d.Date != date)) return FrameMessages.T24(today, span, date);
        }

        return null;
    }

    public static string? RelativeDateLineForTests(string message, string answer, DateTime today) => RelativeDateLine(message, answer, today);
}
