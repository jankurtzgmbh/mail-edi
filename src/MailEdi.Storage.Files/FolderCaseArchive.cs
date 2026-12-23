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

        var duplicate = record.Status == CaseStatus.Delivering && await IsKnownOrderAsync(record, cancellationToken);
        if (duplicate)
        {
            record = record with
            {
                Status = CaseStatus.Review,
                Issues = [.. record.Issues, new(IssueCode.DuplicateOrder, record.OrderNumber ?? "")],
            };
        }

        var caseId = NextCaseId(record.PartnerId);
        var folder = Path.Combine(root, caseId);
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Path.Combine(folder, "mail.eml"), mail, cancellationToken);
        await WriteRecordAsync(folder, record, cancellationToken);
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

    private async Task<bool> IsKnownOrderAsync(CaseRecord record, CancellationToken cancellationToken)
    {
        foreach (var folder in Directory.GetDirectories(root, $"*-{record.PartnerId}-*"))
        {
            var other = await ReadRecordAsync(folder, cancellationToken);
            if (other.Status is CaseStatus.Delivering or CaseStatus.Delivered
                && other.PartnerId == record.PartnerId
                && other.Stage == record.Stage
                && string.Equals(other.OrderNumber, record.OrderNumber, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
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
