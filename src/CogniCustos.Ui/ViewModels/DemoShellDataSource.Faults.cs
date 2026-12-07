namespace CogniCustos.Ui.ViewModels;

/// <summary>Review 12-06: faults a test can switch on, to see what the window does when the source cannot answer.</summary>
public sealed partial class DemoShellDataSource
{
    /// <summary>Tests (review U10): every calendar read throws, as a locked or broken database would.</summary>
    public bool FailCalendarReads { get; set; }

    private void ThrowIfCalendarFails()
    {
        if (FailCalendarReads) throw new InvalidOperationException("the calendar could not be read (test)");
    }
}
