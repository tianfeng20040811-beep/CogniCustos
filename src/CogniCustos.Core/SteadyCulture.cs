using System.Globalization;

namespace CogniCustos.Core;

/// <summary>
/// 12-24, other people's computers: dates and times are kept and compared as text ("2026-12-24", "09:05"), and .NET writes them the
/// way the Windows region says. An Indonesian or Finnish Windows gives "09.05", a Thai one the year 2569, a Saudi or Iranian one
/// another calendar's date, and "1.5" is read as 15 where the comma is the decimal mark. The program starts with
/// <see cref="Use"/>, so what it stores and reads is the same on every computer. Month and day names, the first day of the week and
/// the interface language stay the computer's own.
/// </summary>
public static class SteadyCulture
{
    /// <summary>For tests of another region: this culture's name is taken instead of the computer's.</summary>
    public const string Variable = "COGNI_CULTURE";

    /// <summary>Sets it for this thread and every later one. Called before anything else in Main.</summary>
    public static void Use()
    {
        var own = CultureInfo.CurrentCulture;
        try
        {
            if (Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } name) own = CultureInfo.GetCultureInfo(name);
        }
        catch (CultureNotFoundException)
        {
            // an unknown name: the computer's own
        }

        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = Of(own);
    }

    /// <summary><paramref name="own"/> with the common calendar, ":" in times, "/" in dates and "." as the decimal mark.</summary>
    public static CultureInfo Of(CultureInfo own)
    {
        // "TITLE".ToLower() is "tıtle" in these two; there is no other way to change that than another culture
        if (own.TwoLetterISOLanguageName is "tr" or "az") return CultureInfo.InvariantCulture;
        try
        {
            var steady = (CultureInfo)own.Clone();
            if (steady.DateTimeFormat.Calendar is not GregorianCalendar)
            {
                // one that has the common calendar as its second keeps its own day and month names; the Persian one has none
                if (steady.OptionalCalendars.OfType<GregorianCalendar>().FirstOrDefault() is { } common) steady.DateTimeFormat.Calendar = common;
                else steady.DateTimeFormat = (DateTimeFormatInfo)DateTimeFormatInfo.InvariantInfo.Clone();
            }

            steady.DateTimeFormat.TimeSeparator = ":";
            steady.DateTimeFormat.DateSeparator = "/";
            steady.NumberFormat = (NumberFormatInfo)NumberFormatInfo.InvariantInfo.Clone();
            // what this is for: the same text as everywhere else
            var probe = new DateTime(2026, 12, 24, 9, 5, 0);
            return probe.ToString("yyyy-MM-dd HH:mm", steady) == "2026-12-24 09:05" ? steady : CultureInfo.InvariantCulture;
        }
        catch (ArgumentException)
        {
            return CultureInfo.InvariantCulture; // a calendar this culture does not take
        }
    }
}
