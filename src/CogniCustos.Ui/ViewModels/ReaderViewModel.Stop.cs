using System.Threading;
using System.Threading.Tasks;
using CogniCustos.Ui.Localization;
using CogniCustos.Ui.Mvvm;

namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// 12-23 (design 53, rows 8 and 9): a question or a quick action in the reader can be stopped. Before, the only way out was to close
/// the reader, which on a slow computer meant waiting minutes or losing the results on screen.
/// </summary>
public sealed partial class ReaderViewModel
{
    private bool _stopping;
    private RelayCommand? _stopAsking;

    public bool CanStopAsking => _isAsking && !_stopping;

    public RelayCommand StopAskingCommand => _stopAsking ??= new RelayCommand(() =>
    {
        if (!CanStopAsking || _actionCts is not { } running) return;
        _stopping = true;
        OnPropertyChanged(nameof(CanStopAsking));
        running.Cancel();
    });

    private void StopStateChanged()
    {
        if (!_isAsking) _stopping = false;
        OnPropertyChanged(nameof(CanStopAsking));
    }

    /// <summary>
    /// Runs one request. A stop comes back at once: the built-in model may still be inside one step, and what it then says goes nowhere.
    /// </summary>
    private async Task<T> UntilStoppedAsync<T>(Func<CancellationToken, Task<T>> work)
    {
        _actionCts?.Dispose();
        _actionCts = new CancellationTokenSource();
        var stop = _actionCts.Token; // closing the reader disposes the source
        var running = work(stop);
        try
        {
            var result = await running.WaitAsync(stop).ConfigureAwait(true);
            stop.ThrowIfCancellationRequested();
            return result;
        }
        catch (OperationCanceledException) when (!running.IsCompleted)
        {
            _ = running.ContinueWith(static t => _ = t.Exception, TaskScheduler.Default);
            throw;
        }
    }

    /// <summary>A model that gave up by itself: "A task was canceled." is not a reason a student can use.</summary>
    private static string WhyNot(Exception ex) =>
        ex is OperationCanceledException ? Localizer.Get("Reader.Quick.Status." + ReaderActionStatus.Failed) : Localizer.Reason(ex);

    /// <summary>What is said after a stop; nothing when the reader was closed or shows another file.</summary>
    private void SayStopped(int session)
    {
        if (session == _session) Notice = Localizer.Get("Reader.Stopped");
    }
}
