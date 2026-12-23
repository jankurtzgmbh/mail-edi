namespace MailEdi.Application.Profiles;

/// <summary>How HTML notes stand in the text element of the import file.</summary>
public enum HtmlNotation
{
    /// <summary>As XML elements, as in a file exported from the ERP system.</summary>
    Elements,

    /// <summary>Escaped as a string, as the import schema types the element.</summary>
    Escaped,
}
