using System.Globalization;
using Fleetly.Domain;

namespace Fleetly.Infrastructure.Documents;

/// <summary>Words, dates and amounts of the printed documents, in the language of the customer.</summary>
internal sealed class DocumentTexts(string locale, string timeZone)
{
    private readonly bool _english = locale == "en";
    private readonly CultureInfo _culture = CultureInfo.GetCultureInfo(locale == "en" ? "en-GB" : "fr-FR");
    private readonly TimeZoneInfo _zone = TimeZoneInfo.FindSystemTimeZoneById(timeZone);

    public string this[string french, string english] => _english ? english : french;

    /// <summary>1234567 millimes: 1 234,567 DT</summary>
    public string Dinars(long millimes)
    {
        var sign = millimes < 0 ? "-" : "";
        var whole = (Math.Abs(millimes) / 1000).ToString("#,0", CultureInfo.InvariantCulture).Replace(",", _english ? "," : "\u00a0", StringComparison.Ordinal);
        var rest = (Math.Abs(millimes) % 1000).ToString("000", CultureInfo.InvariantCulture);
        return $"{sign}{whole}{(_english ? "." : ",")}{rest}\u00a0{(_english ? "TND" : "DT")}";
    }

    public string Percent(int basisPoints) => (basisPoints / 100m).ToString("0.##", _culture) + (_english ? "%" : "\u00a0%");

    public string Number(int value) => value.ToString("#,0", CultureInfo.InvariantCulture).Replace(",", _english ? "," : "\u00a0", StringComparison.Ordinal);

    public string Moment(DateTimeOffset instant)
    {
        var local = TimeZoneInfo.ConvertTime(instant, _zone);
        return local.ToString(_english ? "ddd d MMM yyyy 'at' HH:mm" : "ddd d MMM yyyy 'à' HH:mm", _culture);
    }

    public string Short(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, _zone).ToString("dd/MM/yyyy HH:mm", _culture);

    public string Day(DateTimeOffset instant) => Day(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, _zone).DateTime));

    public string Day(DateOnly day) => day.ToString("dd/MM/yyyy", _culture);

    /// <summary>"118 TU 0042" is printed "118 Tunisie 0042": the fonts of the PDF have no Arabic letters.</summary>
    public static string Plate(string plate) => plate.Replace(" TU ", " Tunisie ", StringComparison.Ordinal);

    public string Fuel(int eighths) => eighths switch
    {
        0 => this["vide", "empty"],
        8 => this["plein", "full"],
        4 => "1/2",
        2 => "1/4",
        6 => "3/4",
        _ => $"{eighths}/8",
    };

    public string Name(FuelType fuel) => fuel switch
    {
        FuelType.Petrol => this["essence", "petrol"],
        FuelType.Diesel => this["diesel", "diesel"],
        FuelType.Hybrid => this["hybride", "hybrid"],
        _ => this["électrique", "electric"],
    };

    public string Name(Gearbox gearbox) => gearbox == Gearbox.Manual ? this["boîte manuelle", "manual"] : this["boîte automatique", "automatic"];

    public string Name(IdentityDocumentKind kind) => kind switch
    {
        IdentityDocumentKind.NationalId => this["CIN", "National ID"],
        IdentityDocumentKind.Passport => this["Passeport", "Passport"],
        _ => this["Carte de séjour", "Residence permit"],
    };

    public string Name(DepositMethod method) => method switch
    {
        DepositMethod.Cash => this["en espèces", "in cash"],
        DepositMethod.Card => this["par empreinte de carte", "held on a card"],
        _ => this["par chèque", "by cheque"],
    };

    public string Name(CarEquipment item) => item switch
    {
        CarEquipment.RegistrationCard => this["Carte grise", "Registration card"],
        CarEquipment.InsuranceCertificate => this["Attestation d'assurance", "Insurance certificate"],
        CarEquipment.AccidentReport => this["Constat amiable", "Accident report form"],
        CarEquipment.SpareWheel => this["Roue de secours", "Spare wheel"],
        CarEquipment.Jack => this["Cric et clé de roue", "Jack and wheel brace"],
        CarEquipment.WarningTriangle => this["Triangle", "Warning triangle"],
        CarEquipment.SafetyVest => this["Gilet de sécurité", "Safety vest"],
        CarEquipment.FireExtinguisher => this["Extincteur", "Fire extinguisher"],
        CarEquipment.FloorMats => this["Tapis de sol", "Floor mats"],
        CarEquipment.ChargingCable => this["Câble de recharge", "Charging cable"],
        _ => this["Siège enfant", "Child seat"],
    };

    public string Name(DamageKind kind) => kind switch
    {
        DamageKind.Scratch => this["rayure", "scratch"],
        DamageKind.Dent => this["bosse", "dent"],
        _ => this["éclat", "chip"],
    };

    public string Name(CarZone zone) => zone switch
    {
        CarZone.FrontLeft => this["avant gauche", "front left"],
        CarZone.FrontRight => this["avant droit", "front right"],
        CarZone.Hood => this["capot", "hood"],
        CarZone.DoorsLeft => this["portes gauches", "left doors"],
        CarZone.DoorsRight => this["portes droites", "right doors"],
        CarZone.Roof => this["toit", "roof"],
        CarZone.RearLeft => this["arrière gauche", "rear left"],
        CarZone.RearRight => this["arrière droit", "rear right"],
        _ => this["coffre", "trunk"],
    };
}
