using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using Fleetly.Api.Modules.Messages;
using Fleetly.Api.Platform;
using Microsoft.Extensions.Options;

namespace Fleetly.Api.Modules.Storefront;

/// <summary>
/// What search engines and shared links read before any script runs: the head of each public page, the list of the pages,
/// and the parts of the site that are not theirs. The web server puts them in place.
/// </summary>
internal static class SiteEndpoints
{
    private const string DefaultPhoto = "volkswagen-t-roc";
    private static readonly HtmlEncoder Html = HtmlEncoder.Create(UnicodeRanges.All);

    public static void MapSite(this IEndpointRouteBuilder api)
    {
        var site = api.MapGroup("/site").WithTags("Storefront").WithMetadata(new Audience("anyone")).ExcludeFromDescription();
        site.MapGet("/head", Head);
        site.MapGet("/robots.txt", Robots);
        site.MapGet("/sitemap.xml", Sitemap);
    }

    private static async Task<IResult> Head(AgencyCards cards, IOptions<SiteOptions> options, CancellationToken ct, string path = "/", string? lang = null)
    {
        // The address asked for comes whole: its first parameter stays in "path", the others arrive beside it.
        var parts = path.Split('?', 2);
        var english = lang == "en" || (parts.Length == 2 && parts[1] == "lang=en");
        var page = Describe(parts[0].TrimEnd('/'), english, await cards.ListAsync(ct));
        if (page is null)
        {
            return Text("<title>Fleetly</title><meta name=\"robots\" content=\"noindex\">", "text/html");
        }

        var site = options.Value.Address("");
        var (title, description) = (Html.Encode(page.Title), Html.Encode(page.Description));
        var address = Html.Encode(site + parts[0]);
        return Text($"""
            <title>{title}</title>
            <meta name="description" content="{description}">
            <meta name="robots" content="index, follow">
            <meta property="og:type" content="website">
            <meta property="og:site_name" content="Fleetly">
            <meta property="og:title" content="{title}">
            <meta property="og:description" content="{description}">
            <meta property="og:url" content="{address}">
            <meta property="og:locale" content="{(english ? "en_GB" : "fr_TN")}">
            <meta property="og:image" content="{Html.Encode($"{site}/cars/{page.Photo}.webp")}">
            <meta name="twitter:card" content="summary_large_image">
            <link rel="canonical" href="{address}">
            <link rel="alternate" hreflang="fr" href="{address}?lang=fr">
            <link rel="alternate" hreflang="en" href="{address}?lang=en">
            <link rel="alternate" hreflang="x-default" href="{address}">
            """, "text/html");
    }

    /// <summary>Null for a page that belongs to an account, to an office, or to nobody.</summary>
    private static PublicPage? Describe(string path, bool english, List<AgencyCard> cards)
    {
        string T(string fr, string en) => english ? en : fr;

        if (path.Length == 0)
        {
            var cities = string.Join(", ", cards.Select(card => card.City).Distinct());
            return new(T("Location de voitures en Tunisie, prix complet et contrat en ligne | Fleetly", "Car rental in Tunisia, full price and online contract | Fleetly"),
                T($"Louez une voiture en Tunisie ({cities}) : voitures vraiment libres, prix taxes comprises, contrat à lire avant de venir.",
                    $"Rent a car in Tunisia ({cities}): cars that are really free, prices with taxes, a contract to read before you come."),
                DefaultPhoto);
        }

        if (path == "/credits")
        {
            return new(T("Crédits des photos | Fleetly", "Photo credits | Fleetly"),
                T("Auteurs et licences des photos de voitures.", "Authors and licences of the car photos."), DefaultPhoto);
        }

        var steps = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (steps is not ["a", var slug, ..] || cards.Find(card => card.Slug == slug) is not { } agency)
        {
            return null;
        }

        var photo = agency.PhotoKeys.Count > 0 ? agency.PhotoKeys[0] : DefaultPhoto;
        var price = (agency.FromMillimes / 1000).ToString(CultureInfo.InvariantCulture);
        return steps.Length switch
        {
            2 => new(T($"{agency.Name}, location de voitures à {agency.City} dès {price} DT par jour | Fleetly", $"{agency.Name}, car rental in {agency.City} from {price} TND a day | Fleetly"),
                T($"{agency.Cars} voitures à {agency.City}. Choisissez vos dates : prix complet, taxes comprises, réservation et contrat en ligne.",
                    $"{agency.Cars} cars in {agency.City}. Choose your dates: full price with taxes, online booking and contract."),
                photo),
            3 when steps[2] == "terms" => new(
                T($"Conditions de location et contact, {agency.Name} {agency.City} | Fleetly", $"Rental terms and contact, {agency.Name} {agency.City} | Fleetly"),
                T($"Adresse, téléphone, annulation, caution, carburant et conditions générales de {agency.Name} à {agency.City}.",
                    $"Address, phone, cancellation, deposit, fuel and general terms of {agency.Name} in {agency.City}."),
                photo),
            _ => null,
        };
    }

    /// <summary>The public data stays open: search engines need it to draw the pages.</summary>
    private static IResult Robots(IOptions<SiteOptions> options) => Text($"""
        User-agent: *
        Disallow: /office/
        Disallow: /account
        Disallow: /invitation/
        Disallow: /reset/
        Disallow: /a/*/me
        Disallow: /a/*/book/
        Disallow: /a/*/contract/
        Disallow: /api/office/

        Sitemap: {options.Value.Address("/sitemap.xml")}

        """, "text/plain");

    private static async Task<IResult> Sitemap(AgencyCards cards, IOptions<SiteOptions> options, CancellationToken ct)
    {
        var site = options.Value.Address("");
        var xml = new StringBuilder("""
            <?xml version="1.0" encoding="UTF-8"?>
            <urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9" xmlns:xhtml="http://www.w3.org/1999/xhtml">

            """);
        foreach (var path in (await cards.ListAsync(ct)).SelectMany(card => new[] { $"/a/{card.Slug}", $"/a/{card.Slug}/terms" }).Prepend("/"))
        {
            var address = Html.Encode(site + path);
            xml.Append(CultureInfo.InvariantCulture, $"""
                <url><loc>{address}</loc><xhtml:link rel="alternate" hreflang="fr" href="{address}?lang=fr"/><xhtml:link rel="alternate" hreflang="en" href="{address}?lang=en"/></url>

                """);
        }

        return Text(xml.Append("</urlset>\n").ToString(), "application/xml");
    }

    private static IResult Text(string content, string type) => Results.Text(content, type, Encoding.UTF8);

    private sealed record PublicPage(string Title, string Description, string Photo);
}
