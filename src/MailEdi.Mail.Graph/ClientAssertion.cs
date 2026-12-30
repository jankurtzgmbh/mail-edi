using System.Buffers.Text;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using MailEdi.Application.Ports;

namespace MailEdi.Mail.Graph;

/// <summary>
/// The signed token with which the app registration proves that it holds the certificate, as described in
/// "certificate credentials" of the Microsoft identity platform. The private key never leaves the computer.
/// </summary>
internal static class ClientAssertion
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    public static string Create(X509Certificate2 certificate, string clientId, string audience, DateTimeOffset now)
    {
        using var key = certificate.GetRSAPrivateKey()
            ?? throw new MailboxException("The certificate has no RSA private key that can be used.");
        var header = Encode(new Dictionary<string, object>
        {
            ["alg"] = "PS256",
            ["typ"] = "JWT",
            ["x5t#S256"] = Base64Url.EncodeToString(certificate.GetCertHash(HashAlgorithmName.SHA256)),
        });
        var claims = Encode(new Dictionary<string, object>
        {
            ["aud"] = audience,
            ["iss"] = clientId,
            ["sub"] = clientId,
            ["jti"] = Guid.NewGuid().ToString(),
            ["iat"] = now.ToUnixTimeSeconds(),
            ["nbf"] = now.ToUnixTimeSeconds(),
            ["exp"] = now.Add(Lifetime).ToUnixTimeSeconds(),
        });
        var signed = header + "." + claims;
        var signature = key.SignData(Encoding.ASCII.GetBytes(signed), HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
        return signed + "." + Base64Url.EncodeToString(signature);
    }

    private static string Encode(Dictionary<string, object> part) =>
        Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(part));
}
