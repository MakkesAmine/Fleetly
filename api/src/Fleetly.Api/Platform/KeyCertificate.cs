using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Fleetly.Api.Platform;

/// <summary>
/// Locks the keys of the cookies, which live in the database. It is created at the first start, in a folder that is
/// neither in the database nor in its backups: a stolen backup opens nobody's session.
/// </summary>
internal static class KeyCertificate
{
    private const string FileName = "cookies.pfx";

    public static X509Certificate2 Open(string folder)
    {
        var file = Path.Combine(Directory.CreateDirectory(folder).FullName, FileName);
        if (!File.Exists(file))
        {
            Create(file);
        }

        return X509CertificateLoader.LoadPkcs12FromFile(file, password: null);
    }

    private static void Create(string file)
    {
        using var key = RSA.Create(3072);
        var request = new CertificateRequest("CN=fleetly cookies", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var now = DateTimeOffset.UtcNow;
        using var certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddYears(50));

        // Written beside, then renamed: a start cut in the middle never leaves half a file.
        var draft = $"{file}.{Guid.NewGuid():N}";
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        using (var stream = new FileStream(draft, options))
        {
            stream.Write(certificate.Export(X509ContentType.Pkcs12));
        }

        try
        {
            File.Move(draft, file);
        }
        catch (IOException) when (File.Exists(file))
        {
            // Another instance started at the same moment: its certificate serves both.
            File.Delete(draft);
        }
    }
}
