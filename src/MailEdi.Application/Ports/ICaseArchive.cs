using MailEdi.Application.Processing;

namespace MailEdi.Application.Ports;

public interface ICaseArchive
{
    /// <summary>
    /// Stores a new case and returns its ID. If the record has an order number that the same partner already
    /// delivered, or may have delivered, in the same stage, the case is stored for review instead and
    /// <see cref="StoredCase.Duplicate"/> is set. Check and storing happen as one step.
    /// </summary>
    Task<StoredCase> AddAsync(CaseRecord record, ReadOnlyMemory<byte> mail, CancellationToken cancellationToken);

    Task AddExportAsync(string caseId, string fileName, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);

    Task MarkDeliveredAsync(string caseId, CancellationToken cancellationToken);
}
