using System.Security.Cryptography.X509Certificates;
using MailEdi.Application.Ports;

namespace MailEdi.Mail.Graph;

/// <summary>Finds the certificate of the app registration among the personal certificates of the user or the computer.</summary>
public static class CertificateStore
{
    public static X509Certificate2 Find(string thumbprint)
    {
        foreach (var location in new[] { StoreLocation.CurrentUser, StoreLocation.LocalMachine })
        {
            using var store = new X509Store(StoreName.My, location);
            try
            {
                store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                continue;
            }

            var found = store.Certificates.Find(X509FindType.FindByThumbprint, thumbprint, validOnly: false);
            if (found.Count > 0)
            {
                return found[0];
            }
        }

        throw new MailboxException($"No certificate with the thumbprint {thumbprint} in the certificate store.");
    }
}
