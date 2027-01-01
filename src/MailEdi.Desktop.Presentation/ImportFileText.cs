using System.Xml.Linq;

namespace MailEdi.Desktop.Presentation;

/// <summary>The import file laid out for reading. The file that is delivered has no line breaks.</summary>
public static class ImportFileText
{
    /// <summary>One element per line. An element with text of its own, such as HTML, stays as it is.</summary>
    public static string Readable(string content)
    {
        var document = XDocument.Parse(content);
        var text = document.ToString();
        return document.Declaration is { } declaration ? declaration + Environment.NewLine + text : text;
    }
}
