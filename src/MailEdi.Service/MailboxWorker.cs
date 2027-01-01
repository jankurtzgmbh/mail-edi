using Microsoft.Extensions.Hosting;

namespace MailEdi.Service;

/// <summary>Runs over the mailbox again and again while the service is running.</summary>
public sealed class MailboxWorker(MailboxPass pass, TimeProvider time) : BackgroundService
{
    private static readonly TimeSpan LongestPause = TimeSpan.FromHours(1);

    /// <summary>
    /// After a failed run the pause doubles, up to an hour or the configured interval if that is longer: every
    /// delivery that fails adds a case to the archive.
    /// </summary>
    public static TimeSpan Pause(TimeSpan interval, int failures)
    {
        var longest = interval > LongestPause ? interval : LongestPause;
        var doubled = interval * Math.Pow(2, Math.Min(failures, 16));
        return doubled < longest ? doubled : longest;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The service counts as started while the first run is still working.
        await Task.Yield();
        var failures = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            failures = await pass.RunAsync(stoppingToken) ? 0 : failures + 1;
            await Task.Delay(Pause(pass.Interval, failures), time, stoppingToken);
        }
    }
}
