namespace CogniCustos.Core;

/// <summary>
/// Design 49, 5-2 R5: dates in Malay in the program's own sentences, "Isnin, 21 Dis". The names are written here and not taken from the
/// computer's language data, so every computer shows the same ones. The interface's own dates use <c>When.*</c> and give the same forms.
/// </summary>
public static class MalayDates
{
    private static readonly string[] Days = ["Ahad", "Isnin", "Selasa", "Rabu", "Khamis", "Jumaat", "Sabtu"];
    private static readonly string[] Months = ["Jan", "Feb", "Mac", "Apr", "Mei", "Jun", "Jul", "Ogo", "Sep", "Okt", "Nov", "Dis"];

    public static string Weekday(DayOfWeek day) => Days[(int)day];

    /// <summary>"21 Dis", with the year "21 Dis 2027".</summary>
    public static string Date(DateTime day, bool withYear = false) => $"{day.Day} {Months[day.Month - 1]}" + (withYear ? $" {day.Year}" : string.Empty);

    /// <summary>"Isnin, 21 Dis".</summary>
    public static string Day(DateTime day, bool withYear = false) => $"{Weekday(day.DayOfWeek)}, {Date(day, withYear)}";

    /// <summary>The days a mail question is about (<see cref="MailRange"/>), from their English names.</summary>
    internal static string MailRange(string english, DateTime day) => english switch
    {
        "today" => "hari ini",
        "yesterday" => "semalam",
        "last week" => "minggu lepas",
        "this week" => "minggu ini",
        "in the last 7 days" => "dalam 7 hari kebelakangan ini",
        _ => "pada " + Date(day),
    };
}
