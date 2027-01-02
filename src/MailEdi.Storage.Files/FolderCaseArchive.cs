using System.Globalization;
using System.Text.Json;
using MailEdi.Application.Ports;
using MailEdi.Application.Processing;
using MailEdi.Domain;

namespace MailEdi.Storage.Files;

/// <summary>
/// One folder per case (specification section 6): <c>mail.eml</c>, <c>case.json</c> and the import file.
/// A lock file makes sure that only one process adds cases at a time.
/// </summary>
public sealed class FolderCaseArchive(string root, TimeProvider time) : ICaseArchive
{
    private const string RecordFile = "case.json";

    public async Task<StoredCase> AddAsync(CaseRecord record, ReadOnlyMemory<byte> mail, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(record);
        Directory.CreateDirectory(root);
        await using var guard = new FileStream(
            Path.Combine(root, ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        var (duplicate, earlier) = record.Status == CaseStatus.Delivering
            ? await FindDuplicateAsync(record, cancellationToken)
            : default;
        if (earlier is not null)
        {
            return new(earlier, duplicate, PartDelivered: true);
        }

        if (duplicate is not null)
        {
            record = record with { Status = CaseStatus.Review, Issues = [.. record.Issues, duplicate] };
        }

        var caseId = NextCaseId(record.PartnerId);
        // Built beside the cases and moved there when complete: a case folder is never seen half written.
        var temporary = Path.Combine(root, ".new-" + Path.GetRandomFileName());
        Directory.CreateDirectory(temporary);
        await File.WriteAllBytesAsync(Path.Combine(temporary, "mail.eml"), mail, cancellationToken);
        await WriteRecordAsync(temporary, record, cancellationToken);
        Directory.Move(temporary, Path.Combine(root, caseId));
        return new(caseId, duplicate);
    }

    public async Task AddExportAsync(string caseId, string fileName, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) =>
        await File.WriteAllBytesAsync(Path.Combine(root, caseId, fileName), content, cancellationToken);

    public async Task MarkDeliveredAsync(string caseId, CancellationToken cancellationToken)
    {
        var folder = Path.Combine(root, caseId);
        var record = await ReadRecordAsync(folder, cancellationToken);
        await WriteRecordAsync(folder, record with { Status = CaseStatus.Delivered }, cancellationToken);
    }

    public async Task MarkFailedAsync(string caseId, Issue reason, CancellationToken cancellationToken)
    {
        var folder = Path.Combine(root, caseId);
        var record = await ReadRecordAsync(folder, cancellationToken);
        await WriteRecordAsync(
            folder, record with { Status = CaseStatus.Failed, Issues = [.. record.Issues, reason] }, cancellationToken);
    }

    private async Task<(Issue? Duplicate, string? EarlierPart)> FindDuplicateAsync(CaseRecord record, CancellationToken cancellationToken)
    {
        foreach (var folder in Directory.GetDirectories(root))
        {
            // A folder without record, or one still being built, was left by a crash before anything was delivered.
            if (Path.GetFileName(folder).StartsWith('.') || !File.Exists(Path.Combine(folder, RecordFile)))
            {
                continue;
            }

            CaseRecord other;
            try
            {
                other = await ReadRecordAsync(folder, cancellationToken);
            }
            catch (Exception exception) when (exception is JsonException or InvalidDataException
                && !Path.GetFileName(folder).Contains($"-{record.PartnerId}-", StringComparison.Ordinal))
            {
                // A damaged case of another partner must not stop this one.
                continue;
            }

            if (other.Status is not (CaseStatus.Delivering or CaseStatus.Delivered) || other.Stage != record.Stage)
            {
                continue;
            }

            // Order numbers are unique only per partner. A mail is the same mail whatever the partner is called now.
            var sameOrder = record.OrderNumber is not null
                && other.PartnerId == record.PartnerId
                && string.Equals(other.OrderNumber, record.OrderNumber, StringComparison.OrdinalIgnoreCase);

            // Without an order number the mail itself must not be delivered twice; not every mail has a message ID.
            // Several orders of one mail are told apart by their files.
            var sameMail = ((record.MessageId.Length > 0 && other.MessageId == record.MessageId)
                    || (record.MailHash is not null && other.MailHash == record.MailHash))
                && (record.Part is null || other.Part is null || other.Part == record.Part);
            if (!sameOrder && !sameMail)
            {
                continue;
            }

            if (other.Status == CaseStatus.Delivering)
            {
                return (new(IssueCode.DeliveryUnconfirmed, Path.GetFileName(folder)), null);
            }

            var earlierPart = sameMail && record.Part is not null && other.Part == record.Part ? Path.GetFileName(folder) : null;
            return (sameOrder ? new(IssueCode.DuplicateOrder, record.OrderNumber!) : new(IssueCode.DuplicateMail), earlierPart);
        }

        return default;
    }

    private string NextCaseId(string partnerId)
    {
        var day = time.GetLocalNow().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var prefix = $"{day}-{partnerId}-";
        var last = Directory.GetDirectories(root, prefix + "*")
            .Select(d => Path.GetFileName(d)[prefix.Length..])
            .Select(n => int.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0)
            .DefaultIfEmpty(0)
            .Max();
        return prefix + (last + 1).ToString("0000", CultureInfo.InvariantCulture);
    }

    private static async Task<CaseRecord> ReadRecordAsync(string folder, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(Path.Combine(folder, RecordFile));
        return await JsonSerializer.DeserializeAsync<CaseRecord>(stream, Json.Options, cancellationToken)
            ?? throw new InvalidDataException($"{folder}: empty case record");
    }

    private static async Task WriteRecordAsync(string folder, CaseRecord record, CancellationToken cancellationToken)
    {
        var temporary = Path.Combine(folder, RecordFile + ".tmp");
        await File.WriteAllBytesAsync(temporary, JsonSerializer.SerializeToUtf8Bytes(record, Json.Options), cancellationToken);
        File.Move(temporary, Path.Combine(folder, RecordFile), overwrite: true);
    }
}
