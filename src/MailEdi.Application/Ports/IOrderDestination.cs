using MailEdi.Application.Profiles;

namespace MailEdi.Application.Ports;

/// <summary>The ERP import folder, or the test folder for profiles on trial. Never overwrites a file.
/// Throws <see cref="DeliveryFailedException"/> only if the file certainly did not arrive; any other exception leaves
/// that open.</summary>
public interface IOrderDestination
{
    Task DeliverAsync(string fileName, ReadOnlyMemory<byte> content, ProfileStage stage, CancellationToken cancellationToken);
}
