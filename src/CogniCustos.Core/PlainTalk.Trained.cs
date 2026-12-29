using CogniCustos.Contracts;

namespace CogniCustos.Core;

/// <summary>12-27: what the small file for talk beside a model is asked, word for word as it was trained (see <see cref="IConstrainedModelProvider.HasTalker"/>).</summary>
public static partial class PlainTalk
{
    /// <summary>One line of free text.</summary>
    public static ConstrainedOutput Form { get; } = new("root ::= [^\\n]+", """{"type":"string"}""", 80) { ByTalker = true };

    /// <summary>What was answered, and how sure the model was of it (0 is certain).</summary>
    public static (string Text, double Sure) Heard(string raw)
    {
        var tab = raw.LastIndexOf('\t');
        return tab < 0 ? (raw.Trim(), 0) : (raw[..tab].Trim(), double.TryParse(raw[(tab + 1)..], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var sure) ? sure : 0);
    }

    /// <summary>Under this it guesses what the remark is about ("100 bucks gone": "A small price for a good drink."): then a sentence of the program is better.</summary>
    public const double Guesses = -1.2;

    /// <summary>The same for a message ("caption for a sunset pic, less cringe": "Just trying to get a bit of sun.").</summary>
    public const double GuessesText = -0.9;

    /// <summary>Word for word what the file was trained with.</summary>
    public static (string System, string User) Remark(string code, string? before, string said) => code switch
    {
        "zh" => ("你是学习程序里一个友善的同学。用一句短话接学生的话。", (before is null ? string.Empty : "刚才说的：" + before + "\n") + "学生：" + said),
        "ms" => ("Anda rakan sekelas yang baik hati dalam sebuah program belajar. Balas dengan satu ayat pendek.", (before is null ? string.Empty : "Dikatakan tadi: " + before + "\n") + "Pelajar: " + said),
        _ => ("You are a kind classmate inside a study program. Answer the remark with one short sentence.", (before is null ? string.Empty : "Said just before: " + before + "\n") + "The student: " + said),
    };

    /// <summary>A message, one line of up to 220 tokens; " / " stands for the end of a line.</summary>
    public static ConstrainedOutput MessageForm { get; } = new("root ::= [^\\n]+", """{"type":"string"}""", 220) { ByTalker = true };

    /// <summary>The message a student wants to send, or what becomes of the one that stands there; beside it the line of the calendar it is about, if any (12-28).</summary>
    public static (string System, string User) Message(string code, string? calendar, string? soFar, string said) => code == "zh"
        ? ("写出学生要发的消息。只写消息本身。", (calendar is null ? string.Empty : "日历里：" + calendar + "\n") + (soFar is null ? string.Empty : "现在的消息：" + soFar + "\n") + "学生：" + said)
        : ("Write the message the student wants to send. Only the message itself.", (calendar is null ? string.Empty : "In the calendar: " + calendar + "\n") + (soFar is null ? string.Empty : "The message so far: " + soFar + "\n") + "The student: " + said);

    public static (string System, string User) Question(string code, string? before, string asked) => code switch
    {
        "zh" => ("用一两句短话讲明白。", (before is null ? string.Empty : "刚才说的：" + before + "\n") + "问题：" + asked),
        "ms" => ("Terangkan dalam satu atau dua ayat pendek yang mudah.", (before is null ? string.Empty : "Dikatakan tadi: " + before + "\n") + "Soalan: " + asked),
        _ => ("Explain in one or two short plain sentences.", (before is null ? string.Empty : "Said just before: " + before + "\n") + "Question: " + asked),
    };
}
