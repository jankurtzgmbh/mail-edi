using MailEdi.Application.Profiles;

namespace MailEdi.Application.Ports;

/// <summary>The ERP import folder, or the test folder for profiles on trial. Never overwrites a file.</summary>
public interface IOrderDestination
{
    Task DeliverAsync(string fileName, ReadOnlyMemory<byte> content, ProfileStage stage, CancellationToken cancellationToken);
}
