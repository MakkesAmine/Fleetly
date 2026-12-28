using System.Globalization;
using System.Text;
using Fleetly.Domain;
using Fleetly.Domain.Contracts;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace Fleetly.Infrastructure.Documents;

/// <summary>
/// The rental agreement. First sheet: who, which car, when, where, how much, and the state of the car with the boxes of the
/// return. Then the terms and the emergency numbers. A draft is printed the same way, with boxes left to fill in by hand.
/// </summary>
public static partial class PdfDocuments
{
    private const string Pale = "#F2F8F9";
    private const string Stop = "#C92A23";

    public static byte[] Contract(ContractContent content, byte[]? signature, bool draft = false)
    {
        var text = new DocumentTexts(content.Locale, content.TimeZone);
        return Page(text, content.Agency, text["Contrat de location de voiture", "Car rental agreement"],
            draft ? text["Brouillon", "Draft"] : content.Number, text.Moment(content.SignedAt), body =>
            {
                body.Spacing(7);
                body.Item().PaddingTop(8).Row(row =>
                {
                    row.Spacing(10);
                    row.RelativeItem().Column(column =>
                    {
                        column.Spacing(7);
                        foreach (var driver in content.Drivers)
                        {
                            Box(column, driver.IsMain ? text["Locataire et conducteur", "Customer and driver"] : text["Conducteur supplémentaire", "Additional driver"],
                                fields => Driver(fields, text, driver, driver.IsMain ? content : null));
                        }
                    });
                    row.RelativeItem().Column(column =>
                    {
                        column.Spacing(7);
                        Box(column, text["Voiture", "Car"], fields =>
                        {
                            Field(fields, text["Marque et modèle", "Make and model"], content.Vehicle.Name
                                + (content.Vehicle.ModelYear is { } year ? $" ({year.ToString(CultureInfo.InvariantCulture)})" : ""));
                            Field(fields, text["Immatriculation", "Registration"], DocumentTexts.Plate(content.Vehicle.Plate));
                            Field(fields, text["Énergie et boîte", "Fuel and gearbox"], $"{text.Name(content.Vehicle.Fuel)}, {text.Name(content.Vehicle.Gearbox)}");
                            Field(fields, text["Places", "Seats"], text.Number(content.Vehicle.Seats));
                        });
                        Box(column, text["Durée et lieux", "Period and places"], fields =>
                        {
                            Field(fields, text["Départ", "Pick-up"], text.Moment(content.StartsAt));
                            Field(fields, text["Lieu", "Place"], content.Form.PickupPlace);
                            Field(fields, text["Retour prévu", "Return due"], text.Moment(content.EndsAt));
                            Field(fields, text["Lieu", "Place"], content.Form.ReturnPlace);
                            Field(fields, text["Réservation", "Booking"], $"{content.ReservationCode}, {content.Price.Days} {text[content.Price.Days > 1 ? "jours" : "jour", content.Price.Days > 1 ? "days" : "day"]}");
                        });
                    });
                });

                Box(body, text["État de la voiture", "Condition of the car"], fields => Condition(fields, text, content, draft));

                if (content.Form.SpecialTerms.Length > 0)
                {
                    Box(body, text["Conditions particulières", "Special terms"], fields => fields.Item().Text(content.Form.SpecialTerms));
                }

                body.Item().ShowEntire().Row(row =>
                {
                    row.Spacing(12);
                    row.RelativeItem(6).Column(column => Box(column, text["Prix et caution", "Price and deposit"], fields =>
                    {
                        Price(fields, text, content.Price);
                        if (content.ReceivedMillimes is { } received)
                        {
                            Total(fields, text["Déjà payé", "Already paid"], text.Dinars(received));
                            if (received < content.Price.TotalMillimes)
                            {
                                Total(fields, text["Reste à payer", "Left to pay"], text.Dinars(content.Price.TotalMillimes - received), strong: true);
                            }
                        }

                        fields.Item().PaddingTop(3).Text(text[
                            $"Caution : {text.Dinars(content.DepositMillimes)}, {text.Name(content.Form.DepositMethod)}, rendue au retour. Elle est aussi la somme maximale à la charge du client pour un dégât couvert.",
                            $"Deposit: {text.Dinars(content.DepositMillimes)}, {text.Name(content.Form.DepositMethod)}, given back at return. It is also the most the customer pays for a covered damage."]).FontSize(8.5f);
                    }));
                    row.RelativeItem(5).Column(column => Accept(column, text, content, draft, signature));
                });

                body.Item().PageBreak();
                Heading(body, text[$"Conditions générales (version {content.TermsVersion})", $"General terms (version {content.TermsVersion})"]);
                body.Item().MultiColumn(columns =>
                {
                    columns.Columns(2);
                    columns.Spacing(18);
                    columns.BalanceHeight();
                    columns.Content().Column(column =>
                    {
                        column.Spacing(5);
                        foreach (var clause in content.Terms.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                        {
                            column.Item().Text(clause).FontSize(8.5f).LineHeight(1.25f);
                        }
                    });
                });
                body.Item().EnsureSpace(80).PaddingTop(6).Background(Pale).CornerRadius(6).Padding(10).Column(help =>
                {
                    help.Item().Text(text["En cas de panne ou d'accident", "In case of breakdown or accident"]).Bold();
                    help.Item().Text(text[
                        $"Mettez-vous à l'abri, appelez les secours si quelqu'un est blessé, puis prévenez l'agence au {content.Agency.Phone}. Remplissez le constat amiable avant de déplacer la voiture.",
                        $"Get to safety, call for help if somebody is hurt, then call the agency at {content.Agency.Phone}. Fill in the accident report before moving the car."]).FontSize(9);
                    help.Item().Text(text[
                        "Police et garde nationale : 197. Protection civile : 198. SAMU : 190.",
                        "Police and national guard: 197. Civil protection: 198. Ambulance: 190."]).FontSize(9).SemiBold();
                });
            }, draft);
    }

    private static void Driver(ColumnDescriptor fields, DocumentTexts text, DriverSnapshot driver, ContractContent? customer)
    {
        Field(fields, text["Nom et prénom", "Full name"], driver.FullName);
        Field(fields, text["Date de naissance", "Date of birth"], text.Day(driver.BirthDate));
        Field(fields, driver.Document is { } document ? text.Name(document.Kind) : text["CIN ou passeport", "ID card or passport"], driver.Document?.Number ?? "");
        Field(fields, text["Permis de conduire", "Driving licence"], text[
            $"{driver.LicenseNumber}, délivré le {text.Day(driver.LicenseIssuedOn)}", $"{driver.LicenseNumber}, issued {text.Day(driver.LicenseIssuedOn)}"]);
        if (customer is not null)
        {
            Field(fields, text["Adresse", "Address"], $"{customer.Customer.Address}, {customer.Customer.City}");
            if (customer.Form.LocalAddress.Length > 0)
            {
                Field(fields, text["Pendant le séjour", "During the stay"], customer.Form.LocalAddress);
            }

            Field(fields, text["Téléphone", "Phone"], customer.Customer.Phone);
            Field(fields, text["E-mail", "Email"], customer.Customer.Email);
        }
    }

    private static void Condition(ColumnDescriptor fields, DocumentTexts text, ContractContent content, bool draft)
    {
        var departure = content.Departure;
        fields.Item().Row(row =>
        {
            row.Spacing(12);
            row.RelativeItem(5).Column(left =>
            {
                left.Item().Svg(CarPlan(departure.Damages)).FitWidth();
                left.Item().PaddingTop(2).Text(departure.Damages.Count == 0
                    ? text["Aucun dégât constaté au départ.", "No damage noted at departure."]
                    : text["Dégâts déjà présents : ", "Existing damage: "] + string.Join(", ",
                        departure.Damages.Select((mark, index) => $"{index + 1}. {text.Name(mark.Kind)}, {text.Name(mark.Zone)}")) + ".").FontSize(8.5f);
                if (departure.Note.Length > 0)
                {
                    left.Item().Text(departure.Note).FontSize(8.5f);
                }
            });
            row.RelativeItem(6).Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(5);
                    columns.RelativeColumn(4);
                    columns.RelativeColumn(4);
                });
                foreach (var title in new[] { "", text["Départ", "Departure"], text["Retour", "Return"] })
                {
                    table.Cell().BorderBottom(1).BorderColor(Petrol).PaddingBottom(2).Text(title).FontSize(8.5f).SemiBold();
                }

                Line(text["Date et heure", "Date and time"], draft ? null : text.Short(departure.At));
                Line(text["Compteur", "Odometer"], draft ? null : $"{text.Number(departure.OdometerKm)} km", " km");
                Line(text["Carburant", "Fuel"], draft ? null : text.Fuel(departure.FuelEighths), " / 8");
                foreach (var item in content.Form.Equipment)
                {
                    table.Cell().BorderBottom(0.5f).BorderColor(PdfDocuments.Line).PaddingVertical(1.5f).Text(text.Name(item)).FontSize(8.5f);
                    table.Cell().BorderBottom(0.5f).BorderColor(PdfDocuments.Line).PaddingVertical(1.5f).Element(cell => Tick(cell, !draft));
                    table.Cell().BorderBottom(0.5f).BorderColor(PdfDocuments.Line).PaddingVertical(1.5f).Element(cell => Tick(cell, false));
                }

                // What is not known yet stays white, to be written by hand.
                void Line(string label, string? value, string unit = "")
                {
                    table.Cell().BorderBottom(0.5f).BorderColor(PdfDocuments.Line).PaddingVertical(1.5f).Text(label).FontSize(8.5f);
                    table.Cell().BorderBottom(0.5f).BorderColor(PdfDocuments.Line).PaddingVertical(1.5f).Text(value ?? "................" + unit).FontSize(8.5f);
                    table.Cell().BorderBottom(0.5f).BorderColor(PdfDocuments.Line).PaddingVertical(1.5f).Text("................" + unit).FontSize(8.5f);
                }
            });
        });
    }

    /// <summary>What the signature means, then room for both, large enough for a pen.</summary>
    private static void Accept(ColumnDescriptor column, DocumentTexts text, ContractContent content, bool draft, byte[]? signature)
    {
        column.Spacing(5);
        column.Item().Text(text[
            "Le client a lu les conditions générales des pages suivantes, les accepte et reconnaît avoir reçu la voiture dans l'état décrit ci-dessus.",
            "The customer has read the general terms on the following pages, accepts them, and received the car in the condition described above."]).FontSize(8.5f);
        Space(text["Pour l'agence", "For the agency"], content.SignedForAgency, 44, _ => { });
        Space(text["Le client", "The customer"], content.Customer.Name, 72, box =>
        {
            if (signature is not null)
            {
                box.AlignLeft().Image(signature).FitArea();
            }
            else if (!draft && content.SignatureMethod == SignatureMethod.Paper)
            {
                box.AlignBottom().Text(text["Signé sur papier", "Signed on paper"]).FontSize(8.5f);
            }
        });
        column.Item().Text(text[
            "La signature à l'écran n'est pas une signature électronique certifiée.",
            "A signature drawn on a screen is not a certified electronic signature."]).FontSize(7).FontColor(Grey);

        void Space(string label, string name, float height, Action<IContainer> sign) =>
            column.Item().Height(height).Border(0.75f).BorderColor(Line).CornerRadius(6).PaddingHorizontal(8).PaddingVertical(4).Column(box =>
            {
                box.Item().Text(line =>
                {
                    line.Span(label + "  ").FontSize(8.5f).FontColor(Grey);
                    line.Span(name).FontSize(9).SemiBold();
                });
                box.Item().Height(height - 24).Element(sign);
            });
    }

    private static void Tick(IContainer cell, bool ticked) => cell.Height(9).AlignLeft().Width(9).Svg($"""
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 18 18"><rect x="1.5" y="1.5" width="15" height="15" rx="3" fill="none" stroke="{Petrol}" stroke-width="1.6"/>{(ticked ? $"<path d=\"M5 9.4l3 3 5.4-6.4\" fill=\"none\" stroke=\"{Petrol}\" stroke-width=\"2.2\" stroke-linecap=\"round\"/>" : "")}</svg>
        """);

    /// <summary>The car seen from above, front on the right, as on the screen where the marks were placed.</summary>
    private static string CarPlan(IReadOnlyList<DamageSnapshot> damages)
    {
        var svg = new StringBuilder($"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 420 190"><g fill="none" stroke="{Petrol}" stroke-width="2.4" stroke-linejoin="round">
            <path fill="{Pale}" d="M44 38C70 22 112 20 150 21H300C352 21 392 34 402 70C406 85 406 105 402 120C392 156 352 169 300 169H150C112 170 70 168 44 152C30 132 30 58 44 38Z"/>
            <path fill="#ffffff" d="M262 40Q306 95 262 150L290 156Q330 95 290 34ZM118 46Q98 95 118 144L96 148Q70 95 96 42ZM128 34H252L246 44H134ZM128 156H252L246 146H134Z"/>
            <path stroke-width="1.4" d="M322 46Q352 95 322 144M190 21V34M190 156V169M190 44V146"/>
            <path d="M276 22l6-14 14 3-6 12M276 168l6 14 14-3-6-12"/></g>
            """);
        for (var i = 0; i < damages.Count; i++)
        {
            var (x, y) = ((int)(damages[i].X * 420), (int)(damages[i].Y * 190));
            svg.Append(CultureInfo.InvariantCulture, $"<circle cx=\"{x}\" cy=\"{y}\" r=\"11\" fill=\"{Stop}\"/>");
            svg.Append(CultureInfo.InvariantCulture, $"<text x=\"{x}\" y=\"{y + 5}\" font-family=\"Lato\" font-size=\"14\" font-weight=\"bold\" fill=\"#ffffff\" text-anchor=\"middle\">{i + 1}</text>");
        }

        return svg.Append("</svg>").ToString();
    }

    private static void Box(ColumnDescriptor column, string title, Action<ColumnDescriptor> body) =>
        column.Item().Border(0.75f).BorderColor(Line).CornerRadius(6).Column(box =>
        {
            box.Item().Background(Pale).CornerRadiusTopLeft(6).CornerRadiusTopRight(6).PaddingHorizontal(8).PaddingVertical(3).Text(title).FontSize(10).Bold();
            box.Item().PaddingHorizontal(8).PaddingTop(4).PaddingBottom(6).DefaultTextStyle(style => style.FontSize(9)).Column(body);
        });

    private static void Field(ColumnDescriptor column, string label, string value) =>
        column.Item().PaddingVertical(1).Row(row =>
        {
            row.ConstantItem(92).Text(label).FontSize(8.5f).FontColor(Grey);
            row.RelativeItem().Text(value.Length > 0 ? value : "..............................").SemiBold();
        });
}
