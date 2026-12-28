using System.Net;
using System.Xml.Linq;
using Fleetly.Api.Tests.Infrastructure;

namespace Fleetly.Api.Tests;

/// <summary>What search engines and shared links read, without running any script.</summary>
public sealed class SiteTests(DatabaseServer server) : ApiTest(server)
{
    private async Task<string> ReadAsync(string url)
    {
        using var response = await (await Api.VisitorAsync()).SendAsync(HttpMethod.Get, url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("/a/jasmin", "location de voitures à")]
    [InlineData("/a/jasmin?lang=en", "car rental in")]
    [InlineData("/a/jasmin?from=2026-01-05T09:00&to=2026-01-08T09:00&lang=en", "car rental in")]
    [InlineData("/a/jasmin/terms", "Conditions de location et contact")]
    [InlineData("/", "Location de voitures en Tunisie")]
    public async Task A_public_page_has_its_own_title_and_picture(string page, string words)
    {
        var head = await ReadAsync($"/api/site/head?path={page}");

        Assert.Contains(words, head, StringComparison.Ordinal);
        Assert.Contains("content=\"index, follow\"", head, StringComparison.Ordinal);
        Assert.Contains("property=\"og:image\" content=\"https://rent.example.org/cars/", head, StringComparison.Ordinal);
        Assert.DoesNotContain("from=", head, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/office/jasmin/today")]
    [InlineData("/a/jasmin/me")]
    [InlineData("/a/jasmin/contract/abcdefabcdefabcdefabcdefabcdefabcdef")]
    [InlineData("/a/nobody")]
    [InlineData("/a/%22%3E%3Cscript%3E")]
    public async Task A_private_or_unknown_page_stays_out_of_search_engines(string page)
    {
        var head = await ReadAsync($"/api/site/head?path={page}");

        Assert.Contains("noindex", head, StringComparison.Ordinal);
        Assert.DoesNotContain("script", head, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_sitemap_lists_every_agency_in_two_languages()
    {
        XNamespace map = "http://www.sitemaps.org/schemas/sitemap/0.9", xhtml = "http://www.w3.org/1999/xhtml";

        var pages = XDocument.Parse(await ReadAsync("/api/site/sitemap.xml")).Root!.Elements(map + "url").ToList();

        Assert.Contains(pages, page => page.Element(map + "loc")!.Value == "https://rent.example.org/a/jasmin");
        Assert.All(pages, page => Assert.Equal(2, page.Elements(xhtml + "link").Count()));
        Assert.Contains("Sitemap: https://rent.example.org/sitemap.xml", await ReadAsync("/api/site/robots.txt"), StringComparison.Ordinal);
    }
}
