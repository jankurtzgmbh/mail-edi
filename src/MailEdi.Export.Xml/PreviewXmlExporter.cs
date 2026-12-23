using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using MailEdi.Application.Ports;
using MailEdi.Domain;

namespace MailEdi.Export.Xml;

/// <summary>
/// Placeholder format until the import schema of the ERP system is available. Its files are for inspection only
/// and must not be put into a folder that an ERP imports from.
/// </summary>
public sealed class PreviewXmlExporter : IOrderExporter
{
    public string FileExtension => ".preview.xml";

    public byte[] Export(Order order)
    {
        ArgumentNullException.ThrowIfNull(order);
        var document = new XDocument(
            new XElement("OrderPreview",
                new XElement("OrderNumber", order.OrderNumber ?? ""),
                new XElement("CustomerNumber", order.Assignment.CustomerNumber),
                new XElement("DeliveryNumber", order.Assignment.DeliveryNumber ?? ""),
                new XElement("OrderKind", order.Assignment.Kind?.ToString() ?? ""),
                new XElement("ShipTo",
                    new XElement("Name", order.ShipTo.Name),
                    new XElement("Street", order.ShipTo.Street),
                    new XElement("PostCode", order.ShipTo.PostCode),
                    new XElement("City", order.ShipTo.City),
                    new XElement("Country", order.ShipTo.CountryCode)),
                new XElement("Lines", order.Lines.Select((line, index) =>
                    new XElement("Line",
                        new XAttribute("number", (index + 1).ToString(CultureInfo.InvariantCulture)),
                        new XElement("ItemNumber", line.ItemNumber),
                        new XElement("Quantity", line.Quantity?.ToString(CultureInfo.InvariantCulture) ?? "")))),
                new XElement("Notes", order.Notes.Select(note =>
                    new XElement("Note", new XAttribute("code", note.Code.ToString()), note.Subject)))));

        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, new() { Encoding = new UTF8Encoding(false), Indent = true }))
        {
            document.Save(writer);
        }

        return stream.ToArray();
    }
}
