using System.Diagnostics;
using Avalonia.Threading;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.ViewModels;

namespace CogniCustos.Ui;

/// <summary>
/// 12-23 (design 53, rows 18, 19 and 21): a step that fails where nobody caught it (a full disk, a data folder that cannot be written)
/// used to end the program without a word. Now the program stays and says so. The places that know what they were writing still catch
/// their own failures and say it better; this is for the rest.
/// </summary>
public static class LastResort
{
    private const int Most = 5;
    private static readonly TimeSpan Within = TimeSpan.FromSeconds(10);

    /// <summary>For the life of the program. <paramref name="shell"/>: null while there is no window yet, and then nothing is caught.</summary>
    public static void Attach(Func<ShellViewModel?> shell)
    {
        var times = new Queue<DateTime>();
        Dispatcher.UIThread.UnhandledException += (_, e) => e.Handled = shell() is { } vm && Take(vm, e.Exception, times, DateTime.UtcNow);
    }

    /// <summary>
    /// Says it and answers true: the program goes on. False when it failed five times within ten seconds: then it is not one step, it is
    /// the drawing itself, and a program that only repeats its own failure is worse than one that ends.
    /// </summary>
    public static bool Take(ShellViewModel shell, Exception failure, Queue<DateTime> times, DateTime now)
    {
        while (times.Count > 0 && now - times.Peek() > Within) times.Dequeue();
        times.Enqueue(now);
        if (times.Count >= Most) return false;
        Trace.TraceError(failure.ToString());
        Console.Error.WriteLine("[unhandled] " + failure.GetType().Name);
        // the words of a file or database failure say what is wrong; those of any other mean nothing to a student
        var known = failure is IOException or UnauthorizedAccessException || failure.GetType().Name == "SqliteException";
        shell.Notify(known ? string.Format(Localizer.Get("App.StepFailed.Why"), failure.Message) : Localizer.Get("App.StepFailed"));
        return true;
    }
}
