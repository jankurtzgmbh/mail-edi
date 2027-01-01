using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MailEdi.Setup.Core;

/// <summary>Changes single entries of <c>mailbox.json</c> and leaves the others as they are.</summary>
public static class MailboxFile
{
    private static readonly JsonSerializerOptions Readable = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static void Write(string path, string thumbprint, DateTimeOffset receivedSince)
    {
        var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip };
        var mailbox = JsonNode.Parse(File.ReadAllText(path), documentOptions: options)!.AsObject();
        mailbox["certificateThumbprint"] = thumbprint;
        mailbox["receivedSince"] = receivedSince;
        File.WriteAllText(path, mailbox.ToJsonString(Readable));
    }
}
