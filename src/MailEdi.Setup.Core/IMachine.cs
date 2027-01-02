namespace MailEdi.Setup.Core;

/// <summary>What the installation needs from Windows.</summary>
public interface IMachine
{
    bool ServiceExists(string name);

    bool ServiceRuns(string name);

    /// <summary>Stops the service and returns once it has stopped.</summary>
    void StopService(string name);

    /// <summary>Whether <paramref name="path"/> starts with the letter of a network drive, which a service does not see.</summary>
    bool IsMappedDrive(string path);

    /// <summary>Runs a program and fails if it does not end successfully.</summary>
    void Run(string program, params string[] arguments);

    /// <summary>
    /// Returns the certificate with <paramref name="thumbprint"/> if this computer can still sign with it, and creates
    /// a new one otherwise.
    /// </summary>
    MachineCertificate EnsureCertificate(string? thumbprint);

    /// <summary>Reads the file without changing anything, and fails if the password is wrong or the key missing.</summary>
    void CheckCertificateFile(CertificateFile file);

    /// <summary>Takes the certificate into the store of the computer; its key cannot be exported again.</summary>
    MachineCertificate ImportCertificate(CertificateFile file);

    /// <summary>The certificate with <paramref name="thumbprint"/> in the store of the computer, if it has its key.</summary>
    MachineCertificate? FindCertificate(string thumbprint);
}

/// <summary>A certificate in the store of the computer.</summary>
/// <param name="Thumbprint">As written into <c>mailbox.json</c>.</param>
/// <param name="PublicPart">The certificate without its key, as uploaded to the app registration.</param>
/// <param name="KeyFile">The file of the private key, which the service account has to be able to read.</param>
/// <param name="Created">Whether it is new and has to be uploaded.</param>
public sealed record MachineCertificate(string Thumbprint, ReadOnlyMemory<byte> PublicPart, string KeyFile, bool Created);
