using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using MailEdi.Application.Ports;
using MailEdi.Application.Profiles;
using MailEdi.Domain;

namespace MailEdi.Export.Xml;

/// <summary>
/// Writes the sales order import file of the ERP system. A value that is not known is left out, never sent empty.
/// The elements follow the order of the import schema, which is not part of this repository. Where a file the ERP
/// system has imported departs from the schema, the settings of <see cref="ErpFormat"/> decide.
/// </summary>
public sealed class SalesOrderXmlExporter(ErpFormat format, Func<Issue, string> noteText) : IOrderExporter
{
    private readonly XNamespace _ns = format.Namespace;

    public string FileExtension => ".xml";

    public byte[] Export(Order order)
    {
        ArgumentNullException.ThrowIfNull(order);
        var salesOrder = Group(
            "SalesOrder",
            Group(
                "customerOrderData",
                Text("purchaseOrder", order.OrderNumber is { } number ? number + order.OrderNumberSuffix : null),
                Group("date", OrderDate(order.OrderDate))),
            Group(
                "customerData",
                Group(
                    "CustomerPartner",
                    Text("number", order.Assignment.CustomerNumber),
                    Group("organizationalUnit", Text("ilnNumber", order.CustomerGln)))),
            DeliveryCustomer(order),
            Group(
                "invoicingPartyData",
                Group(
                    "Partner",
                    Text("number", order.InvoicingPartyNumber),
                    Group("organizationalUnit", Text("ilnNumber", order.InvoicingPartyGln)))),
            Group("Type", Text("code", order.OrderType)),
            Group("EntityExtensions", Shipping(order.ShippingMethod), Notes(order.Notes)),
            Contact(order.Contact),
            order.Lines.Select((line, index) => Line(line, index, order.ItemIdentifier)).ToList());

        var document = new XDocument(new XElement(
            _ns + format.RootElement,
            new XAttribute("dateTimeMode", "NORMALIZED"),
            salesOrder));

        using var stream = new MemoryStream();
        // Not indented: line breaks would become part of HTML that stands in the file as elements.
        using (var writer = XmlWriter.Create(stream, new() { Encoding = new UTF8Encoding(false), Indent = false }))
        {
            document.Save(writer);
        }

        return stream.ToArray();
    }

    // A warehouse is known to the ERP system by its number: an address next to it would override its master data.
    // Without a number the file says nothing about the recipient, and the ERP system takes the default warehouse.
    private XElement? DeliveryCustomer(Order order)
    {
        var direct = format.DeliveryNumberPlace == DeliveryNumberPlace.Recipient;
        var number = direct
            ? Text("number", order.Assignment.DeliveryNumber)
            : Group("CustomerPartner", Text("number", order.Assignment.DeliveryNumber));
        if (order.Assignment.Kind == OrderKind.Warehouse)
        {
            return number is null ? null : Group("deliveryCustomerData", number);
        }

        return Group(
            "deliveryCustomerData",
            direct ? number : null,
            Text("name", order.ShipTo.Name),
            format.RepeatNameAsCareOf ? Text("careOfName", order.ShipTo.Name) : null,
            Group(
                "addressData",
                Text("street", order.ShipTo.Street),
                Text("city", order.ShipTo.City),
                Text("postalCode", order.ShipTo.PostCode),
                Group("Country", Text("isoCode", order.ShipTo.CountryCode))),
            direct ? null : number);
    }

    private XElement? OrderDate(DateOnly? date)
    {
        var day = date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return day is null ? null
            : format.OrderDateElement == OrderDateElement.Value ? Text("value", day)
            : Text("timestamp", day + "T00:00:00.000Z");
    }

    private XElement? Shipping(string? method) =>
        format.ShippingElement is { } element ? Group(element, Text("value", method)) : null;

    private XElement? Contact(DeliveryContact? contact) =>
        format.Contact is not { } names || contact is null
            ? null
            : Group(
                names.Element,
                Text(names.Phone, contact.Phone),
                Text(names.Mail, contact.Mail),
                Text(names.Mobile, contact.Mobile));

    private XElement? Line(OrderLine line, int index, ItemIdentifier identifier) => Group(
        "Details",
        Text("number", (index + 1).ToString(CultureInfo.InvariantCulture)),
        Quantity(line.Quantity),
        identifier == ItemIdentifier.Ean
            ? Text("ean", line.ItemNumber)
            : Group("Item", Text("number", line.ItemNumber)));

    // A unit without an amount would say nothing.
    private XElement? Quantity(int? quantity) => quantity is null
        ? null
        : Group(
            "totalQuantity",
            Text("amount", quantity.Value.ToString(CultureInfo.InvariantCulture)),
            Group("Uom", Text("code", format.QuantityUnit)));

    private XElement? Notes(IReadOnlyList<Issue> notes)
    {
        if (notes.Count == 0)
        {
            return null;
        }

        if (format.NoteLayout == NoteLayout.Value)
        {
            return Group(format.NoteElement, Text("value", PlainText(notes)));
        }

        var content = string.Equals(format.NoteContentType, "text/html", StringComparison.OrdinalIgnoreCase)
            ? HtmlText(notes)
            : Text("text", PlainText(notes));
        return Group(
            format.NoteElement,
            Group(
                "Texts",
                Text("language", format.NoteLanguage),
                content,
                Text("contentType", format.NoteContentType)));
    }

    private string PlainText(IReadOnlyList<Issue> notes) => string.Join("\n", notes.Select(Note));

    // Values quoted from a mail are only ever text content, so no markup of a sender reaches the ERP system.
    private XElement HtmlText(IReadOnlyList<Issue> notes)
    {
        if (format.HtmlNotation == HtmlNotation.Escaped)
        {
            var html = Html(XNamespace.None, notes).ToString(SaveOptions.DisableFormatting);
            return new(_ns + "text", html);
        }

        return new(_ns + "text", Html(_ns, notes));
    }

    // One paragraph per note; missing values stand out in red, assumptions in bold.
    private XElement Html(XNamespace ns, IReadOnlyList<Issue> notes) => new(
        ns + "html",
        notes.Select(note => new XElement(ns + "div", note.Code switch
        {
            IssueCode.ValueMissing or IssueCode.RequiredFieldEmpty or IssueCode.ContactMissing =>
                new XElement(ns + "font", new XAttribute("color", "#ff0000"), Note(note)),
            IssueCode.DefaultAssumed => new XElement(ns + "strong", Note(note)),
            _ => (object)Note(note),
        })));

    private XElement? Text(string name, string? value) =>
        string.IsNullOrEmpty(value) ? null : new XElement(_ns + name, Clean(value));

    private string Note(Issue note) => Clean(noteText(note));

    // A note may quote a mail; a character XML cannot hold must not stop the whole file.
    private static string Clean(string value)
    {
        var clean = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            if (XmlConvert.IsXmlChar(value[i]))
            {
                clean.Append(value[i]);
            }
            else if (i + 1 < value.Length && XmlConvert.IsXmlSurrogatePair(value[i + 1], value[i]))
            {
                clean.Append(value[i]).Append(value[++i]);
            }
            else
            {
                clean.Append(' ');
            }
        }

        return clean.ToString();
    }

    private XElement? Group(string name, params object?[] content)
    {
        var element = new XElement(_ns + name, content);
        return element.HasElements ? element : null;
    }
}
