using MailEdi.Application.Processing;
using MailEdi.Domain;

namespace MailEdi.Application.Ports;

public interface ICaseArchive
{
    /// <summary>
    /// Stores a new case and returns its ID. If a record that is to be delivered repeats the mail or the order
    /// number of a case the same partner already delivered, or may have delivered, in the same stage, it is stored
    /// for review instead and <see cref="StoredCase.Duplicate"/> says why. Check and storing happen as one step.
    /// </summary>
    Task<StoredCase> AddAsync(CaseRecord record, ReadOnlyMemory<byte> mail, CancellationToken cancellationToken);

    Task AddExportAsync(string caseId, string fileName, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);

    Task MarkDeliveredAsync(string caseId, CancellationToken cancellationToken);

    /// <summary>The case no longer counts when duplicates are looked for.</summary>
    Task MarkFailedAsync(string caseId, Issue reason, CancellationToken cancellationToken);
}
