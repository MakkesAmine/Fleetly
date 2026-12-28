using Fleetly.Domain;
using Fleetly.Domain.Contracts;
using Fleetly.Domain.Money;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Fleetly.Infrastructure.Documents;

/// <summary>
/// The printed documents. The bytes produced here are stored once with their SHA-256 fingerprint and always served
/// as they are: a later change of layout never touches a document already issued.
/// </summary>
public static partial class PdfDocuments
{
    private const string Petrol = "#0B3B46";
    private const string Grey = "#53656C";
    private const string Line = "#C5D7DD";
    private const string Azure = "#35B4F2";

    static PdfDocuments()
    {
        // Free for individuals and small companies: https://www.questpdf.com/license
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.UseSystemFonts = false; // same result on every machine
    }

    public static byte[] Amendment(AmendmentContent content, byte[]? signature)
    {
        var text = new DocumentTexts(content.Locale, content.TimeZone);
        var title = content.Kind switch
        {
            AmendmentKind.Extension => text["Avenant : prolongation", "Amendment: extension"],
            AmendmentKind.VehicleChange => text["Avenant : changement de voiture", "Amendment: change of car"],
            _ => text["Avenant : conducteur ajouté", "Amendment: added driver"],
        };
        return Page(text, content.Agency, title, $"{content.ContractNumber}/{content.Sequence}", text.Moment(content.SignedAt), body =>
        {
            body.Item().Text(text[
                $"Cet avenant complète le contrat {content.ContractNumber} de {content.Customer}. Tout le reste du contrat est inchangé.",
                $"This amendment completes agreement {content.ContractNumber} of {content.Customer}. Everything else in the agreement is unchanged."]);
            if (content is { PreviousEnd: { } before, NewEnd: { } after })
            {
                Heading(body, text["Nouveau retour", "New return"]);
                body.Item().Text(text[
                    $"La voiture sera rendue le {text.Moment(after)} au lieu du {text.Moment(before)}.",
                    $"The car will be returned on {text.Moment(after)} instead of {text.Moment(before)}."]);
                Heading(body, text["Prix de la prolongation", "Price of the extension"]);
                if (content.Price is { } price)
                {
                    Price(body, text, price);
                }
                else
                {
                    body.Item().Text(text["Sans supplément : la journée était déjà payée.", "No extra charge: the day was already paid."]);
                }
            }

            if (content is { PreviousVehicle: { } old, NewVehicle: { } car })
            {
                Heading(body, text["Nouvelle voiture", "New car"]);
                body.Item().Text(text[
                    $"{old.Name} ({DocumentTexts.Plate(old.Plate)}) est remplacée par {car.Name} ({DocumentTexts.Plate(car.Plate)}), sans changement de prix.",
                    $"{old.Name} ({DocumentTexts.Plate(old.Plate)}) is replaced by {car.Name} ({DocumentTexts.Plate(car.Plate)}), at the same price."]);
                body.Item().Text(text[
                    $"Compteur : {text.Number(content.OdometerKm ?? 0)} km. Carburant : {text.Fuel(content.FuelEighths ?? 8)}.",
                    $"Odometer: {text.Number(content.OdometerKm ?? 0)} km. Fuel: {text.Fuel(content.FuelEighths ?? 8)}."]);
            }

            if (content.Driver is { } driver)
            {
                Heading(body, text["Conducteur ajouté", "Added driver"]);
                body.Item().Text(DriverLine(text, driver));
            }

            Signatures(body, text, content.SignedForAgency, content.Customer, content.SignatureMethod, signature);
        });
    }

    public static byte[] Invoice(Invoice invoice, string timeZone, string reservationCode, string? relatedNumber, long balanceMillimes)
    {
        var text = new DocumentTexts(invoice.Locale, timeZone);
        var title = invoice.Kind switch
        {
            InvoiceKind.Rental => text["Facture", "Invoice"],
            InvoiceKind.Supplement => text["Facture complémentaire", "Supplementary invoice"],
            _ => text["Avoir", "Credit note"],
        };
        return Page(text, invoice.Seller, title, invoice.Number, text.Day(invoice.IssuedAt), body =>
        {
            Heading(body, invoice.Kind == InvoiceKind.CreditNote ? text["Au profit de", "Issued to"] : text["Facturé à", "Billed to"]);
            Party(body, invoice.Buyer);
            body.Item().PaddingTop(6).Text(text[$"Réservation {reservationCode}.", $"Booking {reservationCode}."]
                + (relatedNumber is null ? "" : text[$" Se rapporte à la facture {relatedNumber}.", $" Refers to invoice {relatedNumber}."]));

            body.Item().PaddingTop(16).Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(4);
                    columns.RelativeColumn(1);
                    columns.RelativeColumn(2);
                    columns.RelativeColumn(1);
                    columns.RelativeColumn(2);
                });
                table.Header(header =>
                {
                    foreach (var (label, right) in new[]
                             {
                                 (text["Désignation", "Description"], false), (text["Qté", "Qty"], true),
                                 (text["Prix unitaire HT", "Unit price excl. VAT"], true), (text["TVA", "VAT"], true),
                                 (text["Montant HT", "Amount excl. VAT"], true),
                             })
                    {
                        var cell = header.Cell().BorderBottom(1.5f).BorderColor(Petrol).PaddingBottom(4);
                        (right ? cell.AlignRight() : cell).Text(label).SemiBold().FontSize(9);
                    }
                });
                foreach (var line in invoice.Lines.OrderBy(line => line.Position))
                {
                    Cell(table).Text(LineLabel(text, line));
                    Cell(table).AlignRight().Text(text.Number(line.Quantity));
                    Cell(table).AlignRight().Text(text.Dinars(line.UnitMillimes));
                    Cell(table).AlignRight().Text(line.VatRateBp == 0 ? "—" : text.Percent(line.VatRateBp));
                    Cell(table).AlignRight().Text(text.Dinars(line.NetMillimes));
                }
            });

            body.Item().PaddingTop(12).AlignRight().Width(260).Column(totals =>
            {
                Total(totals, text["Total hors taxe", "Total excl. VAT"], text.Dinars(invoice.NetMillimes + invoice.LevyMillimes));
                Total(totals, text["TVA", "VAT"], text.Dinars(invoice.VatMillimes));
                if (invoice.StampMillimes > 0)
                {
                    Total(totals, text["Droit de timbre", "Stamp duty"], text.Dinars(invoice.StampMillimes));
                }

                Total(totals, invoice.Kind == InvoiceKind.CreditNote ? text["Total de l'avoir", "Total credited"] : text["Total TTC", "Total incl. VAT"],
                    text.Dinars(invoice.TotalMillimes), strong: true);
            });

            var day = text.Day(invoice.IssuedAt);
            body.Item().PaddingTop(18).Text(balanceMillimes switch
            {
                0 => text[$"Réglé en totalité au {day}.", $"Fully settled on {day}."],
                > 0 => text[
                    $"Reste à payer au {day} : {text.Dinars(balanceMillimes)}, à l'agence ou par virement.",
                    $"Left to pay on {day}: {text.Dinars(balanceMillimes)}, at the agency or by bank transfer."],
                _ => text[
                    $"À rembourser au client au {day} : {text.Dinars(-balanceMillimes)}.",
                    $"To give back to the customer on {day}: {text.Dinars(-balanceMillimes)}."],
            }).SemiBold();
        });

        static IContainer Cell(TableDescriptor table) => table.Cell().BorderBottom(0.75f).BorderColor(Line).PaddingVertical(5);
    }

    private static string LineLabel(DocumentTexts text, InvoiceLine line) => line.Code switch
    {
        InvoiceLineCode.Rental => text["Location de voiture, par jour", "Car rental, per day"],
        InvoiceLineCode.Levy => text["Prélèvement de l'État, par jour", "State levy, per day"],
        InvoiceLineCode.LateDays => text["Retard, par jour commencé", "Late return, per started day"],
        InvoiceLineCode.Fuel => text["Carburant manquant, par huitième", "Missing fuel, per eighth"],
        InvoiceLineCode.CancellationRefund => text["Remboursement de la location", "Refund of the rental"],
        _ => text["Droit de timbre", "Stamp duty"],
    };

    private static string DriverLine(DocumentTexts text, DriverSnapshot driver) => text[
        $"{driver.FullName}, né(e) le {text.Day(driver.BirthDate)}, permis {driver.LicenseNumber} du {text.Day(driver.LicenseIssuedOn)}" + (driver.Document is { } card ? $", {text.Name(card.Kind)} {card.Number}" : ""),
        $"{driver.FullName}, born {text.Day(driver.BirthDate)}, licence {driver.LicenseNumber} issued {text.Day(driver.LicenseIssuedOn)}" + (driver.Document is { } proof ? $", {text.Name(proof.Kind)} {proof.Number}" : "")];

    private static byte[] Page(
        DocumentTexts text, PartySnapshot agency, string title, string number, string date, Action<ColumnDescriptor> body, bool draft = false) =>
        Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.MarginHorizontal(44);
            page.MarginVertical(38);
            page.DefaultTextStyle(style => style.FontSize(10).FontColor(Petrol).LineHeight(1.3f));
            page.Header().PaddingBottom(8).BorderBottom(2).BorderColor(Petrol).PaddingBottom(10).Row(row =>
            {
                row.RelativeItem().Column(column =>
                {
                    column.Item().Text(agency.Name).FontSize(17).Bold();
                    column.Item().Text($"{agency.Address}, {agency.City}").FontSize(9).FontColor(Grey);
                    column.Item().Text(text[$"Matricule fiscal {agency.TaxId}", $"Tax number {agency.TaxId}"]).FontSize(9).FontColor(Grey);
                    column.Item().Text($"{agency.Phone}   {agency.Email}").FontSize(9).FontColor(Grey);
                });
                row.ConstantItem(210).AlignRight().Column(column =>
                {
                    column.Item().AlignRight().Text(title).FontSize(13).Bold();
                    column.Item().AlignRight().Text(number).FontSize(12).SemiBold();
                    column.Item().AlignRight().Text(date).FontSize(9).FontColor(Grey);
                });
            });
            page.Content().PaddingTop(2).Column(body);
            if (draft)
            {
                page.Foreground().AlignCenter().AlignMiddle().Rotate(-32).Text(text["BROUILLON", "DRAFT"]).FontSize(96).ExtraBold().FontColor("#1A53656C");
            }

            page.Footer().BorderTop(0.75f).BorderColor(Line).PaddingTop(6).Row(row =>
            {
                row.RelativeItem().Text(agency.Demo
                    ? text["Agence fictive. Modèle de démonstration, sans valeur juridique ni fiscale. Établi avec Fleetly.",
                        "Fictional agency. Demonstration document without legal or tax value. Made with Fleetly."]
                    : text["Établi avec Fleetly.", "Made with Fleetly."]).FontSize(8).FontColor(Grey);
                row.ConstantItem(60).AlignRight().Text(pages =>
                {
                    pages.DefaultTextStyle(style => style.FontSize(8).FontColor(Grey));
                    pages.CurrentPageNumber();
                    pages.Span(" / ");
                    pages.TotalPages();
                });
            });
        })).GeneratePdf();

    private static void Heading(ColumnDescriptor column, string title) =>
        column.Item().EnsureSpace(40).PaddingTop(12).PaddingBottom(3).Text(title).FontSize(11.5f).Bold();

    private static void Party(ColumnDescriptor column, PartySnapshot party)
    {
        column.Item().Text(party.Name).SemiBold();
        column.Item().Text($"{party.Address}, {party.City}");
        column.Item().Text($"{party.Phone}   {party.Email}");
        if (party.TaxId is { Length: > 0 } taxId)
        {
            column.Item().Text(taxId);
        }
    }

    private static void Price(ColumnDescriptor column, DocumentTexts text, PriceQuote price)
    {
        foreach (var rate in price.Rates)
        {
            Total(column, text[
                $"Location, {rate.Days} {(rate.Days > 1 ? "jours" : "jour")} à {text.Dinars(rate.DailyRateMillimes)}",
                $"Rental, {rate.Days} {(rate.Days > 1 ? "days" : "day")} at {text.Dinars(rate.DailyRateMillimes)}"], text.Dinars(rate.NetMillimes));
        }

        if (price.LevyMillimes > 0)
        {
            Total(column, text["Prélèvement de l'État", "State levy"], text.Dinars(price.LevyMillimes));
        }

        Total(column, text["TVA ", "VAT "] + text.Percent(price.VatRateBp), text.Dinars(price.VatMillimes));
        Total(column, text["Droit de timbre", "Stamp duty"], text.Dinars(price.StampMillimes));
        Total(column, "Total", text.Dinars(price.TotalMillimes), strong: true);
    }

    private static void Total(ColumnDescriptor column, string label, string amount, bool strong = false) =>
        column.Item().BorderBottom(strong ? 0 : 0.75f).BorderColor(Line).PaddingVertical(3).Row(row =>
        {
            var left = row.RelativeItem().Text(label);
            var right = row.AutoItem().Text(amount);
            if (strong)
            {
                left.Bold();
                right.Bold();
            }
        });

    private static void Signatures(
        ColumnDescriptor column, DocumentTexts text, string employee, string customer, SignatureMethod? method, byte[]? signature)
    {
        column.Item().PaddingTop(2).Text(text[
            "La signature à l'écran n'est pas une signature électronique certifiée.",
            "A signature drawn on a screen is not a certified electronic signature."]).FontSize(8).FontColor(Grey);
        column.Item().EnsureSpace(100).PaddingTop(8).Row(row =>
        {
            row.RelativeItem().BorderTop(1).BorderColor(Petrol).PaddingTop(5).Column(side =>
            {
                side.Item().Text(text["Pour l'agence", "For the agency"]).FontSize(9).FontColor(Grey);
                side.Item().Text(employee);
            });
            row.ConstantItem(30);
            row.RelativeItem().BorderTop(1).BorderColor(Azure).PaddingTop(5).Column(side =>
            {
                side.Item().Text(text["Le client", "The customer"]).FontSize(9).FontColor(Grey);
                side.Item().Text(customer);
                if (signature is not null)
                {
                    side.Item().PaddingTop(4).Height(56).AlignLeft().Image(signature).FitArea();
                }
                else if (method == SignatureMethod.Paper)
                {
                    side.Item().Text(text["Signé sur papier", "Signed on paper"]);
                }
            });
        });
    }
}
