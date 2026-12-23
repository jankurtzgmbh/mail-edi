using MailEdi.Domain;

namespace MailEdi.Application.Ports;

/// <summary>Writes an order in the import format of one ERP system.</summary>
public interface IOrderExporter
{
    string FileExtension { get; }

    byte[] Export(Order order);
}
