using System.Net;
using MailEdi.Application.Ports;
using MailEdi.Application.Profiles;

namespace MailEdi.Delivery.WebDav;

/// <summary>
/// Delivery into the ERP import folder over WebDAV (specification section 7). As in a plain folder, the file appears
/// under its final name only when it is complete, and an existing file is never overwritten. Files of partners on
/// trial go to <paramref name="trial"/> and never to the server.
/// </summary>
public sealed class WebDavOrderDestination(HttpClient client, Uri folder, IOrderDestination trial) : IOrderDestination
{
    private static readonly HttpMethod Move = new("MOVE");

    // The folder counts as a folder also without a slash at its end.
    private readonly Uri _folder = folder.AbsoluteUri.EndsWith('/') ? folder : new(folder.AbsoluteUri + "/");

    public async Task DeliverAsync(string fileName, ReadOnlyMemory<byte> content, ProfileStage stage, CancellationToken cancellationToken)
    {
        if (stage != ProfileStage.Active)
        {
            await trial.DeliverAsync(fileName, content, stage, cancellationToken);
            return;
        }

        var target = new Uri(_folder, Uri.EscapeDataString(fileName));
        var temporary = new Uri(_folder, Uri.EscapeDataString(fileName + ".tmp"));
        await UploadAsync(temporary, content, cancellationToken);
        await RenameAsync(temporary, target, cancellationToken);
    }

    // Nothing stands under the final name yet, so every failure here means that the file did not arrive.
    private async Task UploadAsync(Uri temporary, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, temporary) { Content = new ReadOnlyMemoryContent(content) };
            request.Headers.TryAddWithoutValidation("If-None-Match", "*");
            using var response = await client.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw Refused("PUT", response);
            }
        }
        catch (Exception exception) when (IsConnection(exception, cancellationToken))
        {
            await RemoveAsync(temporary, cancellationToken);
            throw new DeliveryFailedException(Reason(exception), exception);
        }
    }

    private async Task RenameAsync(Uri temporary, Uri target, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(Move, temporary);
            request.Headers.Add("Destination", target.AbsoluteUri);
            request.Headers.Add("Overwrite", "F");
            using var response = await client.SendAsync(request, cancellationToken);

            // 207 names the parts that failed; with a single file that is the file.
            if (response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.MultiStatus)
            {
                return;
            }

            if ((int)response.StatusCode < 500)
            {
                await RemoveAsync(temporary, cancellationToken);
                throw Refused("MOVE", response);
            }

            await FailIfStillThereAsync(temporary, Refused("MOVE", response), cancellationToken);
        }
        catch (Exception exception) when (exception is not DeliveryFailedException && IsConnection(exception, cancellationToken))
        {
            await FailIfStillThereAsync(temporary, exception, cancellationToken);
        }
    }

    // After an unclear answer the temporary file tells: as long as it is there, it was not moved. Without it the
    // outcome stays open, and the order is held until somebody has looked into the ERP system.
    private async Task FailIfStillThereAsync(Uri temporary, Exception reason, CancellationToken cancellationToken)
    {
        bool there;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Head, temporary);
            using var response = await client.SendAsync(request, cancellationToken);
            there = response.IsSuccessStatusCode;
        }
        catch (Exception exception) when (IsConnection(exception, cancellationToken))
        {
            there = false;
        }

        if (there)
        {
            await RemoveAsync(temporary, cancellationToken);
            throw new DeliveryFailedException(Reason(reason), reason);
        }

        throw new IOException(Reason(reason), reason);
    }

    // A leftover does no harm beyond the clutter, so a failure to delete it is not reported.
    private async Task RemoveAsync(Uri temporary, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Delete, temporary);
            using var response = await client.SendAsync(request, cancellationToken);
        }
        catch (Exception exception) when (IsConnection(exception, cancellationToken))
        {
        }
    }

    private static DeliveryFailedException Refused(string method, HttpResponseMessage response) =>
        new($"WebDAV {method}: {(int)response.StatusCode} {response.ReasonPhrase}");

    // A timeout arrives as a cancellation that the caller did not ask for.
    private static bool IsConnection(Exception exception, CancellationToken cancellationToken) =>
        !cancellationToken.IsCancellationRequested && exception is HttpRequestException or IOException or OperationCanceledException;

    // The reason of a failed TLS connection is in the inner exception.
    private static string Reason(Exception exception) =>
        exception.InnerException is { } inner && exception is HttpRequestException
            ? $"{exception.Message} {inner.Message}"
            : exception.Message;
}
