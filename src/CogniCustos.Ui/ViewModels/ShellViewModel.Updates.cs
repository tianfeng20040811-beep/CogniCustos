namespace CogniCustos.Ui.ViewModels;

/// <summary>
/// 设置 › 数据目录与更新: looking for a newer version, then downloading it when the student says so. Both run off the
/// window's thread; a check that runs is not started twice, and a download can be stopped.
/// </summary>
public sealed partial class ShellViewModel
{
    private CancellationTokenSource? _updateStop;

    private void WireUpdates()
    {
        var storage = Settings.Storage;
        storage.UpdateRequested += async () =>
        {
            if (!storage.BeginCheck()) return;
            storage.EndCheck(await Try(ct => _source.CheckForUpdatesAsync(ct)).ConfigureAwait(true));
        };
        storage.DownloadRequested += async () =>
        {
            if (!storage.BeginDownload()) return;
            var progress = new Progress<double>(storage.ReportDownload);
            storage.EndDownload(await Try(ct => _source.DownloadUpdateAsync(progress, ct)).ConfigureAwait(true));
        };
        storage.StopDownloadRequested += () => _updateStop?.Cancel();
        storage.OpenUpdatesRequested += program =>
            _source.OpenFolder(System.IO.Path.GetDirectoryName(program) ?? program, program);

        async Task<UpdateOutcome> Try(Func<CancellationToken, Task<UpdateOutcome>> work)
        {
            using var stop = new CancellationTokenSource();
            _updateStop = stop;
            try
            {
                return await Task.Run(() => work(stop.Token)).ConfigureAwait(true);
            }
            catch (Exception)
            {
                return new UpdateOutcome(stop.IsCancellationRequested ? UpdateStep.Cancelled : UpdateStep.CannotWrite);
            }
            finally
            {
                _updateStop = null;
            }
        }
    }
}
