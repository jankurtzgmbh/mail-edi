using System.Text;
using MailEdi.Application.Mails;
using MailEdi.Application.Ports;
using MailEdi.Application.Processing;
using MailEdi.Application.Profiles;
using MailEdi.Documents;
using MailEdi.Export.Xml;
using MailEdi.Mail.Mime;
using MailEdi.Storage.Files;
using MailEdi.Texts;
using Shouldly;
using Xunit;

namespace MailEdi.Cli.Tests;

public sealed class MailboxProcessorTests : IDisposable
{
    private static readonly string Samples = Path.Combine(AppContext.BaseDirectory, "samples");

    private static readonly DateTimeOffset Since = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    private static readonly MailboxTags Tags = new();

    private readonly string _work = Directory.CreateTempSubdirectory("mailedi-mailbox-").FullName;

    private readonly FakeMailbox _mailbox = new();

    private readonly CancellationTokenSource _stop = new();

    [Fact]
    public async Task ADeliveredOrderOfAnActivePartnerIsTaggedAndMarkedAsRead()
    {
        _mailbox.Add("a", Since.AddHours(1), Sample("direct-order"), "Wichtig");

        var outcome = (await RunAsync(ProfileStage.Active)).ShouldHaveSingleItem();

        outcome.Error.ShouldBeNull();
        var (tags, read) = _mailbox.Tagged["a"];
        tags.ShouldBe(["Wichtig", Tags.Processed]);
        read.ShouldBeTrue();
        Directory.GetFiles(Path.Combine(_work, "import")).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task AnOrderOfAPartnerOnTrialStaysUnread()
    {
        _mailbox.Add("a", Since.AddHours(1), Sample("direct-order"));

        await RunAsync(ProfileStage.Trial);

        var (tags, read) = _mailbox.Tagged["a"];
        tags.ShouldBe([Tags.Trial]);
        read.ShouldBeFalse();
    }

    [Fact]
    public async Task QueriesHeldOrdersAndUnknownSendersGetTheirTagAndStayUnread()
    {
        _mailbox.Add("query", Since.AddHours(1), Sample("query"));
        _mailbox.Add("unknown", Since.AddHours(2), Mail("somebody@other.example.com"));
        _mailbox.Add("held", Since.AddHours(3), Mail("bestellung@muster.example.com"));

        await RunAsync(ProfileStage.Active);

        _mailbox.Tagged["query"].Tags.ShouldBe([Tags.Query]);
        _mailbox.Tagged["unknown"].Tags.ShouldBe([Tags.NoProfile]);
        _mailbox.Tagged["held"].Tags.ShouldBe([Tags.Review]);
        _mailbox.Tagged.Values.ShouldAllBe(t => !t.Read);
    }

    [Fact]
    public async Task TaggedAndOlderMailsAreLeftAlone()
    {
        _mailbox.Add("tagged", Since.AddHours(1), Sample("direct-order"), Tags.Review);
        _mailbox.Add("old", Since.AddSeconds(-1), Sample("direct-order"));

        var outcomes = await RunAsync(ProfileStage.Active);

        outcomes.ShouldBeEmpty();
        _mailbox.Tagged.ShouldBeEmpty();
    }

    [Fact]
    public async Task AMailThatCannotBeReadDoesNotKeepTheOthersWaiting()
    {
        _mailbox.Add("broken", Since.AddHours(1), []);
        _mailbox.Add("good", Since.AddHours(2), Sample("direct-order"));
        _mailbox.Unreadable = "broken";

        var outcomes = await RunAsync(ProfileStage.Active);

        outcomes[0].Error.ShouldNotBeNull();
        outcomes[0].Result.ShouldBeNull();
        outcomes[1].Result!.Status.ShouldBe(CaseStatus.Delivered);
        _mailbox.Tagged.Keys.ShouldBe(["good"]);
    }

    [Fact]
    public async Task AFailedDeliveryLeavesTheMailUntaggedAndEndsTheRun()
    {
        _mailbox.Add("first", Since.AddHours(1), Sample("direct-order"));
        _mailbox.Add("second", Since.AddHours(2), Sample("warehouse-order"));

        // A file where the import folder should be: nothing can arrive.
        await File.WriteAllTextAsync(Path.Combine(_work, "import"), "", TestContext.Current.CancellationToken);

        var outcome = (await RunAsync(ProfileStage.Active)).ShouldHaveSingleItem();

        outcome.Result!.Status.ShouldBe(CaseStatus.Failed);
        _mailbox.Tagged.ShouldBeEmpty();
    }

    [Fact]
    public async Task AMailWhoseTagWasNotWrittenIsNotDeliveredAgain()
    {
        _mailbox.Add("a", Since.AddHours(1), Sample("direct-order"));
        _mailbox.TaggingFails = true;
        var first = (await RunAsync(ProfileStage.Active)).ShouldHaveSingleItem();
        _mailbox.TaggingFails = false;

        var second = (await RunAsync(ProfileStage.Active)).ShouldHaveSingleItem();

        first.Result!.Status.ShouldBe(CaseStatus.Delivered);
        first.Error.ShouldNotBeNull();
        second.Result!.Status.ShouldBe(CaseStatus.Review);
        _mailbox.Tagged["a"].Tags.ShouldBe([Tags.Review]);
        Directory.GetFiles(Path.Combine(_work, "import")).Length.ShouldBe(1);
    }

    [Fact]
    public async Task ATagSetDuringTheRunIsRespected()
    {
        _mailbox.Add("a", Since.AddHours(1), Sample("direct-order"));
        _mailbox.Add("b", Since.AddHours(2), Sample("warehouse-order"));

        // While the first mail is read, somebody marks the second one as done and flags the first one.
        _mailbox.Reading = _ =>
        {
            _mailbox.TagsNow["a"] = ["Wichtig"];
            _mailbox.TagsNow["b"] = [Tags.Processed];
        };

        var outcomes = await RunAsync(ProfileStage.Active);

        outcomes.ShouldHaveSingleItem();
        _mailbox.Tagged["a"].Tags.ShouldBe(["Wichtig", Tags.Processed]);
        _mailbox.Tagged.Keys.ShouldBe(["a"]);
    }

    [Fact]
    public async Task StoppingFinishesTheMailInWorkAndTakesUpNoFurtherOne()
    {
        _mailbox.Add("a", Since.AddHours(1), Sample("direct-order"));
        _mailbox.Add("b", Since.AddHours(2), Sample("warehouse-order"));
        _mailbox.Reading = _ => _stop.Cancel();

        var outcome = (await RunAsync(ProfileStage.Active)).ShouldHaveSingleItem();

        outcome.Result!.Status.ShouldBe(CaseStatus.Delivered);
        _mailbox.Tagged.Keys.ShouldBe(["a"]);
    }

    public void Dispose()
    {
        _stop.Dispose();
        Directory.Delete(_work, recursive: true);
    }

    private static byte[] Sample(string name) => File.ReadAllBytes(Path.Combine(Samples, "mails", name + ".eml"));

    private static byte[] Mail(string from) => Encoding.UTF8.GetBytes(
        $"From: {from}\r\nSubject: Hallo\r\nMessage-ID: <{Guid.NewGuid()}@example.com>\r\n\r\nGuten Tag\r\n");

    private async Task<IReadOnlyList<MailboxOutcome>> RunAsync(ProfileStage stage)
    {
        var token = TestContext.Current.CancellationToken;
        var loaded = await ConfigurationLoader.LoadAsync(Path.Combine(Samples, "config"), token);
        var configuration = loaded with { Profiles = [.. loaded.Profiles.Select(p => p with { Stage = stage })] };
        var processor = new MailProcessor(
            new DocumentReader(),
            new SalesOrderXmlExporter(configuration.ErpFormat, SharedTexts.Issue),
            new FolderCaseArchive(Path.Combine(_work, "archive"), TimeProvider.System),
            new FolderOrderDestination(Path.Combine(_work, "import"), Path.Combine(_work, "trial")));
        var settings = new MailboxSettings("tenant", "client", "orders@example.com", "thumbprint", Since);
        return await new MailboxProcessor(_mailbox, new MimeMailParser(), processor).RunAsync(configuration, settings, token, _stop.Token);
    }

    private sealed class FakeMailbox : IMailbox
    {
        private readonly List<(MailboxMessage Message, byte[] Content)> _mails = [];

        public Dictionary<string, (IReadOnlyList<string> Tags, bool Read)> Tagged { get; } = [];

        public string? Unreadable { get; set; }

        public bool TaggingFails { get; set; }

        public Dictionary<string, IReadOnlyList<string>> TagsNow { get; } = [];

        public Action<string>? Reading { get; set; }

        public Task<IReadOnlyList<string>> TagsAsync(string id, CancellationToken cancellationToken) =>
            Task.FromResult(TagsNow.GetValueOrDefault(id) ?? _mails.Single(m => m.Message.Id == id).Message.Tags);

        public void Add(string id, DateTimeOffset received, byte[] content, params string[] tags) =>
            _mails.Add((new(id, received, tags), content));

        public Task<IReadOnlyList<MailboxMessage>> ListAsync(DateTimeOffset since, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MailboxMessage>>([.. _mails.Select(m => m.Message)]);

        public Task<ReadOnlyMemory<byte>> ReadAsync(string id, CancellationToken cancellationToken)
        {
            Reading?.Invoke(id);
            return id == Unreadable
                ? throw new MailboxException("gone")
                : Task.FromResult<ReadOnlyMemory<byte>>(_mails.Single(m => m.Message.Id == id).Content);
        }

        public Task TagAsync(string id, IReadOnlyList<string> tags, bool markRead, CancellationToken cancellationToken)
        {
            if (TaggingFails)
            {
                throw new MailboxException("refused");
            }

            Tagged[id] = (tags, markRead);
            return Task.CompletedTask;
        }
    }
}
