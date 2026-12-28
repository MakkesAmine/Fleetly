using Fleetly.Domain;
using Fleetly.Domain.Fleet;
using static Fleetly.Domain.Fleet.StarterClasses;

namespace Fleetly.Migrator.Demo;

internal sealed record DemoClass(VehicleClass Class, long Rate, int KmPerDay)
{
    public string Name => Class.Name;
}

/// <summary>A model sold in Tunisia. Key: its picture in the application. Paint: the colour of that picture.</summary>
internal sealed record DemoModel(string Name, string Key, string Class, VehicleBody Body, int Power, string Paint, int Seats = 5);

/// <summary>Age: months since the first registration, today.</summary>
internal sealed record DemoCar(string Model, string Number, FuelType Fuel, Gearbox Gearbox, int Age);

internal sealed record DemoPerson(string Mailbox, string Name, MemberRole Role, string Job, DateOnly Born, string Address);

internal sealed record DemoAgency(
    string Slug, string Name, string LegalName, string Address, string City, int Plate, int HistoryDays, double Demand,
    IReadOnlyList<DemoClass> Classes, IReadOnlyList<DemoCar> Cars, IReadOnlyList<DemoPerson> Team, string[] Places, string[] Garages,
    long Rent, long Salaries, double[][]? Zone)
{
    /// <summary>An account number with a valid key, at a bank that does not exist (code 99).</summary>
    public string Rib
    {
        get
        {
            var account = $"99000000000000{Plate:0000}";
            return $"{account}{97 - (long.Parse(account, System.Globalization.CultureInfo.InvariantCulture) % 97 * 100 % 97):00}";
        }
    }
}

/// <summary>
/// Three agencies that do not exist, with the models, prices and habits of the Tunisian market in 2026. People, plates (series 000),
/// phones, identity cards and tax numbers are made up.
/// </summary>
internal static class DemoAgencies
{
    // Tunisia, a little inside its land borders: the contract forbids to leave the country.
    private static readonly double[][] Tunisia =
        [[8.72, 37.05], [9.8, 37.5], [11.3, 37.3], [11.5, 36.3], [11.4, 35], [11.45, 33.25], [11.2, 32.6], [10.55, 32], [10.05, 31.3], [9.55, 30.7],
         [9.3, 31.9], [8.6, 32.5], [8, 33.2], [8.1, 34], [8.5, 34.7], [8.58, 35.7], [8.58, 36.45], [8.72, 36.9]];

    private static readonly Dictionary<string, int> KmPerDay = new()
    {
        [Economy] = 95,
        [City] = 105,
        [Electric] = 80,
        [Sedan] = 135,
        [Suv] = 120,
        [LargeSuv] = 130,
        [Minibus] = 160,
    };

    private static readonly DemoClass[] Classes = [.. For(Guid.Empty).Select(row => new DemoClass(row, row.DailyRateMillimes, KmPerDay[row.Name]))];

    public static IReadOnlyDictionary<string, DemoModel> Models { get; } = new DemoModel[]
    {
        new("Kia Picanto", "kia-picanto", Economy, VehicleBody.Hatch, 5, "#6B7072"),
        new("Hyundai Grand i10", "hyundai-i10", Economy, VehicleBody.Hatch, 5, "#B3202C"),
        new("Suzuki Swift", "suzuki-swift", Economy, VehicleBody.Hatch, 4, "#D9DAD6"),
        new("Dacia Sandero Stepway", "dacia-sandero", Economy, VehicleBody.Hatch, 5, "#C8641F"),
        new("Renault Clio", "renault-clio", City, VehicleBody.Hatch, 6, "#B9B4A8"),
        new("Volkswagen Polo", "volkswagen-polo", City, VehicleBody.Hatch, 5, "#E4E6E9"),
        new("Peugeot 208", "peugeot-208", City, VehicleBody.Hatch, 5, "#1F6FC4"),
        new("Hyundai i20", "hyundai-i20", City, VehicleBody.Hatch, 5, "#EEF0F2"),
        new("Toyota Yaris", "toyota-yaris", City, VehicleBody.Hatch, 6, "#D5D6D8"),
        new("Volkswagen Golf 8", "volkswagen-golf", City, VehicleBody.Hatch, 6, "#A9AFB2"),
        new("MG 4", "mg-4", Electric, VehicleBody.Mono, 5, "#3DA3DD"),
        new("BYD Dolphin", "byd-dolphin", Electric, VehicleBody.Mono, 5, "#0F7F96"),
        new("Volkswagen Virtus", "volkswagen-virtus", Sedan, VehicleBody.Sedan, 6, "#EDEFF1"),
        new("MG 5", "mg-5", Sedan, VehicleBody.Sedan, 6, "#64676D"),
        new("Toyota Corolla", "toyota-corolla", Sedan, VehicleBody.Sedan, 7, "#B7C2CC"),
        new("Hyundai Creta", "hyundai-creta", Suv, VehicleBody.Suv, 6, "#BE2A2A"),
        new("MG ZS", "mg-zs", Suv, VehicleBody.Suv, 6, "#E9EAEC"),
        new("Dacia Duster", "dacia-duster", Suv, VehicleBody.Suv, 6, "#6E7F8A"),
        new("Volkswagen T-Roc", "volkswagen-t-roc", Suv, VehicleBody.Suv, 7, "#1D3E9C"),
        new("Ford Puma", "ford-puma", Suv, VehicleBody.Suv, 6, "#1C5FC0"),
        new("Hyundai Tucson", "hyundai-tucson", LargeSuv, VehicleBody.Suv, 10, "#EBEBE7"),
        new("Ford Kuga", "ford-kuga", LargeSuv, VehicleBody.Suv, 9, "#3F5C7E"),
        new("Volkswagen Caravelle", "volkswagen-caravelle", Minibus, VehicleBody.Van, 9, "#E6E7E4", 9),
        new("Hyundai Staria", "hyundai-staria", Minibus, VehicleBody.Van, 8, "#1A1D2B", 9),
        new("Toyota HiAce", "toyota-hiace", Minibus, VehicleBody.Van, 10, "#B4BCC2", 9),
        new("Ford Tourneo Custom", "ford-tourneo", Minibus, VehicleBody.Van, 9, "#B8373A", 9),
    }.ToDictionary(model => model.Name);

    public static DemoAgency Jasmin { get; } = new(
        "jasmin", "Jasmin", "Jasmin Location SARL (fictive)", "12 rue des Orangers, Les Berges du Lac", "Tunis", 0, 345, 1, Classes,
        [
            new("Kia Picanto", "118", FuelType.Petrol, Gearbox.Manual, 14),
            new("Kia Picanto", "126", FuelType.Petrol, Gearbox.Automatic, 22),
            new("Hyundai Grand i10", "147", FuelType.Petrol, Gearbox.Manual, 30),
            new("Hyundai Grand i10", "159", FuelType.Petrol, Gearbox.Manual, 9),
            new("Suzuki Swift", "183", FuelType.Hybrid, Gearbox.Manual, 18),
            new("Suzuki Swift", "204", FuelType.Hybrid, Gearbox.Automatic, 7),
            new("Dacia Sandero Stepway", "212", FuelType.Petrol, Gearbox.Manual, 26),
            new("Renault Clio", "231", FuelType.Petrol, Gearbox.Manual, 40),
            new("Renault Clio", "246", FuelType.Petrol, Gearbox.Automatic, 11),
            new("Volkswagen Polo", "268", FuelType.Petrol, Gearbox.Automatic, 20),
            new("Volkswagen Polo", "274", FuelType.Petrol, Gearbox.Manual, 33),
            new("Peugeot 208", "281", FuelType.Petrol, Gearbox.Manual, 16),
            new("Volkswagen Golf 8", "293", FuelType.Petrol, Gearbox.Automatic, 24),
            new("MG 4", "042", FuelType.Electric, Gearbox.Automatic, 10),
            new("BYD Dolphin", "056", FuelType.Electric, Gearbox.Automatic, 6),
            new("Volkswagen Virtus", "310", FuelType.Petrol, Gearbox.Automatic, 24),
            new("Volkswagen Virtus", "322", FuelType.Petrol, Gearbox.Manual, 31),
            new("MG 5", "337", FuelType.Petrol, Gearbox.Automatic, 13),
            new("Toyota Corolla", "341", FuelType.Hybrid, Gearbox.Automatic, 45),
            new("Hyundai Creta", "077", FuelType.Petrol, Gearbox.Automatic, 28),
            new("Hyundai Creta", "084", FuelType.Petrol, Gearbox.Manual, 19),
            new("MG ZS", "093", FuelType.Petrol, Gearbox.Automatic, 12),
            new("Dacia Duster", "098", FuelType.Diesel, Gearbox.Manual, 37),
            new("Volkswagen T-Roc", "102", FuelType.Petrol, Gearbox.Automatic, 9),
            new("Ford Puma", "109", FuelType.Hybrid, Gearbox.Automatic, 17),
            new("Hyundai Tucson", "015", FuelType.Diesel, Gearbox.Automatic, 31),
            new("Ford Kuga", "023", FuelType.Hybrid, Gearbox.Automatic, 21),
            new("Volkswagen Caravelle", "031", FuelType.Diesel, Gearbox.Manual, 50),
            new("Hyundai Staria", "036", FuelType.Diesel, Gearbox.Automatic, 15),
        ],
        [
            new("admin", "Meriem Ayari", MemberRole.Admin, "Gérante", new(1984, 4, 17), "21 rue du Lac Biwa"),
            new("equipe", "Bilel Essid", MemberRole.Employee, "Agent de comptoir", new(1997, 9, 3), "6 rue des Oliviers"),
            new("parc", "Hatem Jaziri", MemberRole.Employee, "Responsable du parc", new(1989, 1, 28), "44 rue Ibn Sina"),
            new("accueil", "Nour Chebbi", MemberRole.Employee, "Agente de comptoir", new(2000, 6, 11), "9 rue de Carthage"),
        ],
        ["Aéroport Tunis-Carthage, parking arrivées", "Gare de Tunis, place Barcelone", "Hôtel du client, La Marsa"],
        ["Garage du Lac", "Atelier Mécanique Charguia"], 3_800_000, 11_200_000, Tunisia);

    public static DemoAgency Corail { get; } = new(
        "corail", "Corail", "Corail Auto SARL (fictive)", "3 avenue de la Plage, Houmt Souk", "Djerba", 1, 200, 0.9,
        [.. Classes.Where(row => row.Name != LargeSuv).Select(row => row with { Rate = row.Rate * 95 / 100 / 5000 * 5000 })],
        [
            new("Kia Picanto", "401", FuelType.Petrol, Gearbox.Manual, 8),
            new("Kia Picanto", "408", FuelType.Petrol, Gearbox.Manual, 15),
            new("Hyundai Grand i10", "415", FuelType.Petrol, Gearbox.Automatic, 21),
            new("Hyundai Grand i10", "422", FuelType.Petrol, Gearbox.Manual, 12),
            new("Suzuki Swift", "429", FuelType.Hybrid, Gearbox.Manual, 27),
            new("Dacia Sandero Stepway", "436", FuelType.Petrol, Gearbox.Manual, 18),
            new("Dacia Sandero Stepway", "443", FuelType.Petrol, Gearbox.Manual, 32),
            new("Renault Clio", "450", FuelType.Petrol, Gearbox.Manual, 14),
            new("Renault Clio", "457", FuelType.Petrol, Gearbox.Automatic, 25),
            new("Hyundai i20", "464", FuelType.Petrol, Gearbox.Manual, 10),
            new("Toyota Yaris", "471", FuelType.Petrol, Gearbox.Automatic, 34),
            new("BYD Dolphin", "501", FuelType.Electric, Gearbox.Automatic, 7),
            new("MG 4", "506", FuelType.Electric, Gearbox.Automatic, 11),
            new("MG 5", "511", FuelType.Petrol, Gearbox.Automatic, 19),
            new("Hyundai Creta", "601", FuelType.Petrol, Gearbox.Automatic, 9),
            new("MG ZS", "610", FuelType.Petrol, Gearbox.Manual, 23),
            new("Dacia Duster", "619", FuelType.Diesel, Gearbox.Manual, 16),
            new("Dacia Duster", "628", FuelType.Diesel, Gearbox.Manual, 41),
            new("Ford Puma", "637", FuelType.Hybrid, Gearbox.Automatic, 13),
            new("Toyota HiAce", "646", FuelType.Diesel, Gearbox.Manual, 38),
            new("Ford Tourneo Custom", "655", FuelType.Diesel, Gearbox.Automatic, 20),
        ],
        [
            new("admin", "Skander Mzali", MemberRole.Admin, "Gérant", new(1979, 11, 5), "17 rue de Midoun"),
            new("equipe", "Ines Ben Amor", MemberRole.Employee, "Agente de comptoir", new(1998, 2, 22), "5 rue des Palmiers"),
            new("parc", "Walid Kerkeni", MemberRole.Employee, "Responsable du parc", new(1986, 8, 14), "30 route d'Ajim"),
        ],
        ["Aéroport Djerba-Zarzis, hall des arrivées", "Hôtel du client, zone touristique de Midoun", "Port d'Ajim, arrivée du bac"],
        ["Atelier du Port", "Garage de l'Île"], 2_100_000, 7_400_000, Tunisia);

    public static DemoAgency Ribat { get; } = new(
        "ribat", "Ribat", "Ribat Mobilité SARL (fictive)", "48 boulevard de la Corniche", "Sousse", 2, 120, 0.85,
        [.. Classes.Where(row => row.Name != Electric)],
        [
            new("Suzuki Swift", "701", FuelType.Hybrid, Gearbox.Manual, 6),
            new("Suzuki Swift", "706", FuelType.Hybrid, Gearbox.Automatic, 13),
            new("Kia Picanto", "711", FuelType.Petrol, Gearbox.Manual, 19),
            new("Hyundai Grand i10", "716", FuelType.Petrol, Gearbox.Manual, 24),
            new("Hyundai Grand i10", "721", FuelType.Petrol, Gearbox.Automatic, 10),
            new("Dacia Sandero Stepway", "726", FuelType.Petrol, Gearbox.Manual, 29),
            new("Volkswagen Polo", "731", FuelType.Petrol, Gearbox.Manual, 17),
            new("Peugeot 208", "736", FuelType.Petrol, Gearbox.Automatic, 8),
            new("Peugeot 208", "741", FuelType.Petrol, Gearbox.Manual, 26),
            new("Toyota Yaris", "746", FuelType.Petrol, Gearbox.Automatic, 15),
            new("Volkswagen Golf 8", "751", FuelType.Petrol, Gearbox.Automatic, 31),
            new("Volkswagen Virtus", "801", FuelType.Petrol, Gearbox.Automatic, 12),
            new("Toyota Corolla", "806", FuelType.Hybrid, Gearbox.Automatic, 22),
            new("MG ZS", "811", FuelType.Petrol, Gearbox.Automatic, 7),
            new("Hyundai Creta", "816", FuelType.Petrol, Gearbox.Manual, 20),
            new("Volkswagen T-Roc", "821", FuelType.Petrol, Gearbox.Automatic, 36),
            new("Ford Kuga", "831", FuelType.Hybrid, Gearbox.Automatic, 14),
            new("Hyundai Tucson", "836", FuelType.Diesel, Gearbox.Automatic, 28),
            new("Volkswagen Caravelle", "841", FuelType.Diesel, Gearbox.Manual, 33),
            new("Hyundai Staria", "846", FuelType.Diesel, Gearbox.Automatic, 11),
        ],
        [
            new("admin", "Rym Hamdi", MemberRole.Admin, "Gérante", new(1990, 7, 30), "11 rue du Port El Kantaoui"),
            new("equipe", "Aymen Sassi", MemberRole.Employee, "Agent de comptoir", new(1995, 12, 9), "27 rue des Remparts"),
        ],
        ["Aéroport Enfidha-Hammamet, parking P1", "Aéroport de Monastir, hall des arrivées", "Gare de Sousse, boulevard Hassouna Ayachi"],
        ["Garage de la Corniche", "Atelier Khezama"], 1_900_000, 5_200_000, Tunisia);

    /// <summary>First names and family names are drawn separately: whoever they form together does not exist here.</summary>
    public static string[] FirstNames { get; } =
    [
        "Adel", "Ahlem", "Ali", "Amel", "Amira", "Anis", "Asma", "Aymen", "Chiraz", "Dorra", "Emna", "Fares", "Farah", "Habib", "Hana", "Hichem", "Ines",
        "Ismail", "Jihene", "Karim", "Khalil", "Leila", "Lotfi", "Maha", "Malek", "Mariem", "Mehdi", "Mona", "Nadia", "Nizar", "Nour", "Olfa", "Omar",
        "Rania", "Riadh", "Rim", "Safa", "Salma", "Sami", "Selim", "Slim", "Sonia", "Walid", "Yasmine", "Youssef", "Zied", "Zeineb",
    ];

    public static string[] FamilyNames { get; } =
    [
        "Ayadi", "Baccar", "Belhadj", "Ben Salah", "Bouazizi", "Chaabane", "Cherif", "Dridi", "Ferchichi", "Gharbi", "Hammami", "Jebali", "Jlassi",
        "Kacem", "Khelifi", "Lahmar", "Maalej", "Mansouri", "Mejri", "Nasri", "Ouali", "Rezgui", "Saidi", "Souissi", "Tlili", "Trabelsi", "Yahyaoui", "Zouari",
    ];

    public static (string Name, string Town)[] Travellers { get; } =
    [
        ("Anna Keller", "Berlin"), ("Camille Morel", "Lyon"), ("Carlo Ricci", "Milan"), ("Claire Dubois", "Paris"), ("Elena Conti", "Rome"),
        ("Giulia Ferri", "Turin"), ("Hélène Lambert", "Marseille"), ("Jan Novak", "Prague"), ("Julien Petit", "Nantes"), ("Laura Schmidt", "Munich"),
        ("Lucas Bernard", "Bruxelles"), ("Marc Fontaine", "Genève"), ("Paul Girard", "Bordeaux"), ("Sven Olsen", "Oslo"), ("Thomas Weber", "Vienne"),
    ];

    public static string[] Towns { get; } =
        ["Tunis", "Ariana", "La Marsa", "Ben Arous", "Sousse", "Sfax", "Bizerte", "Nabeul", "Monastir", "Gabès", "Kairouan", "Médenine"];

    public static string[] Streets { get; } =
        ["rue de Carthage", "avenue Habib Bourguiba", "rue Ibn Khaldoun", "avenue de la Liberté", "rue des Oliviers", "rue du Lac", "rue de Marseille", "avenue de la République", "rue des Jasmins"];
}
