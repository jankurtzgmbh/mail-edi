using Shouldly;
using Xunit;

namespace MailEdi.Service.Tests;

public sealed class MailboxWorkerTests
{
    [Theory]
    [InlineData(5, 0, 5)]
    [InlineData(5, 1, 10)]
    [InlineData(5, 3, 40)]
    [InlineData(5, 4, 60)]
    [InlineData(5, 1000, 60)]
    [InlineData(240, 0, 240)]
    [InlineData(240, 3, 240)]
    public void ThePauseDoublesAfterEveryFailedRunUpToAnHour(int interval, int failures, int expected) =>
        MailboxWorker.Pause(TimeSpan.FromMinutes(interval), failures).ShouldBe(TimeSpan.FromMinutes(expected));
}
