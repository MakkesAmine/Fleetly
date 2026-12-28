using System.Xml.Linq;
using Fleetly.Api.Platform;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace Fleetly.Api.Tests;

public sealed class KeyCertificateTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), $"fleetly-keys-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void A_restart_reads_what_was_protected_before_and_the_stored_key_is_unreadable()
    {
        var stored = new Memory();
        var secret = Protector(stored).Protect("session of a customer");

        Assert.Equal("session of a customer", Protector(stored).Unprotect(secret));
        var key = Assert.Single(stored.Elements).ToString();
        Assert.Contains("encryptedSecret", key, StringComparison.Ordinal);
        Assert.DoesNotContain("<masterKey", key, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Instances_that_start_together_share_one_certificate()
    {
        var opened = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() => KeyCertificate.Open(folder).Thumbprint)));

        Assert.Single(opened.Distinct());
        Assert.Single(Directory.GetFiles(folder));
    }

    private IDataProtector Protector(Memory stored)
    {
        var services = new ServiceCollection();
        services.AddDataProtection().SetApplicationName("fleetly").ProtectKeysWithCertificate(KeyCertificate.Open(folder));
        services.Configure<KeyManagementOptions>(options => options.XmlRepository = stored);
        return services.BuildServiceProvider().GetRequiredService<IDataProtectionProvider>().CreateProtector("test");
    }

    private sealed class Memory : IXmlRepository
    {
        public List<XElement> Elements { get; } = [];

        public IReadOnlyCollection<XElement> GetAllElements() => Elements;

        public void StoreElement(XElement element, string friendlyName) => Elements.Add(element);
    }
}
