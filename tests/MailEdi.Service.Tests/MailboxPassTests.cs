using MailEdi.Application.Mails;
using MailEdi.Application.Ports;
using MailEdi.Storage.Files;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;

namespace MailEdi.Service.Tests;

public sealed class MailboxPassTests : IDisposable
{
    private static readonly DateTimeOffset Received = new(2026, 12, 2, 8, 0, 0, TimeSpan.Zero);

    private readonly string _config = Directory.CreateTempSubdirectory("mailedi-service-").FullName;

    private readonly FakeMailbox _mailbox = new();

    private readonly ListLogger _log = new();

    public MailboxPassTests()
    {
        var samples = Path.Combine(AppContext.BaseDirectory, "samples", "config");
        foreach (var file in Directory.GetFiles(samples, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(_config, Path.GetRelativePath(samples, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    [Fact]
    public async Task AWaitingOrderIsDeliveredAndTaggedAndTheIntervalIsTakenFromTheSettings()
    {
        await File.WriteAllTextAsync(
            Path.Combine(_config, "service.json"),
            """{ "archive": "cases", "import": "erp", "trial": "erp-trial", "intervalMinutes": 7 }""",
            TestContext.Current.CancellationToken);
        _mailbox.Add("a", Sample("direct-order"));
        var pass = Pass();

        (await pass.RunAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();

        pass.Interval.ShouldBe(TimeSpan.FromMinutes(7));
        _mailbox.Tagged.Keys.ShouldBe(["a"]);
        Directory.GetDirectories(Path.Combine(_config, "cases")).ShouldHaveSingleItem();
        _log.Errors.ShouldBeEmpty();
    }

    [Fact]
    public async Task AProblemIsLoggedWhenItAppearsAndNotInEveryRun()
    {
        var settings = Path.Combine(_config, "mailbox.json");
        var valid = await File.ReadAllTextAsync(settings, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(settings, "{", TestContext.Current.CancellationToken);
        var pass = Pass();

        (await pass.RunAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
        (await pass.RunAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
        _log.Errors.ShouldHaveSingleItem().ShouldContain("mailbox.json");

        await File.WriteAllTextAsync(settings, valid, TestContext.Current.CancellationToken);
        (await pass.RunAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        await File.WriteAllTextAsync(settings, "{", TestContext.Current.CancellationToken);
        await pass.RunAsync(TestContext.Current.CancellationToken);

        _log.Errors.Count.ShouldBe(2);
    }

    [Fact]
    public async Task ARunIsSkippedWhileAnotherOneHoldsTheArchive()
    {
        _mailbox.Add("a", Sample("direct-order"));
        using var other = RunLock.TryAcquire(Path.Combine(_config, "out", "archive"));

        (await Pass().RunAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();

        _mailbox.Tagged.ShouldBeEmpty();
    }

    [Fact]
    public async Task AMailboxThatCannotBeReachedDoesNotEndTheService()
    {
        var pass = new MailboxPass(_config, _ => throw new MailboxException("no certificate"), _log, TimeProvider.System);

        (await pass.RunAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();

        _log.Errors.ShouldHaveSingleItem().ShouldBe("no certificate");
    }

    [Fact]
    public async Task WithASharedProfilesFolderThePartnersComeFromThereAndNotFromTheServiceFolder()
    {
        var shared = Path.Combine(_config, "shared");
        Directory.CreateDirectory(shared);
        File.Move(Path.Combine(_config, "global.json"), Path.Combine(shared, "global.json"));
        Directory.Move(Path.Combine(_config, "partners"), Path.Combine(shared, "partners"));
        await File.WriteAllTextAsync(
            Path.Combine(_config, "service.json"),
            """{ "archive": "cases", "import": "erp", "trial": "erp-trial", "profiles": "shared" }""",
            TestContext.Current.CancellationToken);
        _mailbox.Add("a", Sample("direct-order"));

        (await Pass().RunAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();

        _mailbox.Tagged.Keys.ShouldBe(["a"]);
        _log.Errors.ShouldBeEmpty();
    }

    [Fact]
    public async Task WhileTheSharedProfilesFolderCannotBeReadNoMailIsTouched()
    {
        await File.WriteAllTextAsync(
            Path.Combine(_config, "service.json"),
            """{ "archive": "cases", "import": "erp", "trial": "erp-trial", "profiles": "gone" }""",
            TestContext.Current.CancellationToken);
        _mailbox.Add("a", Sample("direct-order"));

        (await Pass().RunAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();

        _mailbox.Tagged.ShouldBeEmpty();
        _log.Errors.ShouldHaveSingleItem().ShouldContain("global.json");
    }

    public void Dispose() => Directory.Delete(_config, recursive: true);

    private static byte[] Sample(string name) =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "samples", "mails", name + ".eml"));

    private MailboxPass Pass() => new(_config, _ => new MailboxSession(_mailbox), _log, TimeProvider.System);

    private sealed class ListLogger : ILogger<MailboxPass>
    {
        public List<string> Errors { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Error)
            {
                Errors.Add(formatter(state, exception));
            }
        }
    }

    private sealed class FakeMailbox : IMailbox
    {
        private readonly Dictionary<string, byte[]> _mails = [];

        public Dictionary<string, IReadOnlyList<string>> Tagged { get; } = [];

        public void Add(string id, byte[] content) => _mails.Add(id, content);

        public Task<IReadOnlyList<MailboxMessage>> ListAsync(DateTimeOffset since, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MailboxMessage>>([.. _mails.Keys.Select(id => new MailboxMessage(id, Received, []))]);

        public Task<IReadOnlyList<string>> TagsAsync(string id, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<string>>([]);

        public Task<ReadOnlyMemory<byte>> ReadAsync(string id, CancellationToken cancellationToken) =>
            Task.FromResult<ReadOnlyMemory<byte>>(_mails[id]);

        public Task TagAsync(string id, IReadOnlyList<string> tags, bool markRead, CancellationToken cancellationToken)
        {
            Tagged[id] = tags;
            return Task.CompletedTask;
        }
    }
}
