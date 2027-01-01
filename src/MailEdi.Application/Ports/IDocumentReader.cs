using MailEdi.Application.Documents;

namespace MailEdi.Application.Ports;

/// <summary>Takes the content out of binary attachments. Both methods throw <see cref="DocumentException"/>.</summary>
public interface IDocumentReader
{
    IReadOnlyList<Sheet> ReadWorkbook(ReadOnlyMemory<byte> content);

    IReadOnlyList<PdfLine> ReadPdf(ReadOnlyMemory<byte> content);

    /// <summary>The numbers of the pages that hold a picture and no text, as a scanned page does.</summary>
    IReadOnlyList<int> ScanPages(ReadOnlyMemory<byte> content);
}
