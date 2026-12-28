namespace Fleetly.Api.Tests.Infrastructure;

/// <summary>A small agency written directly in SQL: one class of cars, a few vehicles with valid papers, one customer, one bank account.</summary>
public sealed class SampleAgency
{
    /// <summary>A valid key at a bank that does not exist.</summary>
    public const string Rib = "99000000000000000113";

    public required Guid Id { get; init; }
    public required string Slug { get; init; }
    public required Guid ClassId { get; init; }
    public required Guid CustomerId { get; init; }
    public required IReadOnlyList<Guid> Vehicles { get; init; }

    public static async Task<SampleAgency> CreateAsync(TestDatabase database, string slug, int vehicles = 3)
    {
        var agency = new SampleAgency
        {
            Id = Guid.CreateVersion7(),
            Slug = slug,
            ClassId = Guid.CreateVersion7(),
            CustomerId = Guid.CreateVersion7(),
            Vehicles = [.. Enumerable.Range(0, vehicles).Select(_ => Guid.CreateVersion7())],
        };
        await database.OwnerAsync("""
            INSERT INTO fleetly.agency (id, slug, name, legal_name, address, city, tax_id, phone, email, accepts_transfer)
            VALUES ($1, $2, $2, $2 || ' SARL', '1 rue du Test', 'Tunis', '0000000X/A/M/000', '+216 00 000 000', 'contact@example.test', true)
            """, agency.Id, slug);
        await database.OwnerAsync("INSERT INTO fleetly.agency_bank (agency_id, bank_name, holder, rib, updated_at) VALUES ($1, 'Test bank', 'Test SARL', $2, now())", agency.Id, Rib);
        await database.OwnerAsync("""
            INSERT INTO fleetly.vehicle_class (agency_id, id, name, category, rank, daily_rate_millimes, deposit_millimes, min_driver_age, min_license_years)
            VALUES ($1, $2, 'City', 'City', 1, 100000, 500000, 21, 2)
            """, agency.Id, agency.ClassId);
        await database.OwnerAsync("""
            INSERT INTO fleetly.terms_version (agency_id, version, body_fr, body_en) VALUES ($1, 1, 'Conditions', 'Terms')
            """, agency.Id);
        await database.OwnerAsync("""
            INSERT INTO fleetly.customer (agency_id, id, full_name, email, phone, address, city, birth_date, license_number, license_issued_on)
            VALUES ($1, $2, 'Desk Customer', 'desk@example.test', '1', 'Street', 'Tunis', '1990-01-01', 'P1', '2012-01-01')
            """, agency.Id, agency.CustomerId);
        for (var i = 0; i < vehicles; i++)
        {
            await agency.AddVehicleAsync(database, agency.Vehicles[i], agency.ClassId, $"City {i + 1}", $"{i:000} TU {slug.Length:0000}");
        }

        return agency;
    }

    public async Task AddVehicleAsync(TestDatabase database, Guid id, Guid classId, string name, string plate, string gearbox = "Manual")
    {
        await database.OwnerAsync("""
            INSERT INTO fleetly.vehicle (agency_id, id, class_id, name, plate, body, paint, fuel, gearbox, seats, fiscal_power,
              first_registered_on, entered_on, operation_ends_on, odometer_km)
            VALUES ($1, $2, $3, $4, $5, 'Hatch', '#F0765E', 'Petrol', $6, 5, 5, current_date - 300, current_date - 290, current_date + 900, 20000)
            """, Id, id, classId, name, plate, gearbox);
        await database.OwnerAsync("""
            INSERT INTO fleetly.vehicle_document (agency_id, vehicle_id, kind, reference, issued_on, expires_on)
            SELECT $1, $2, kind, 'REF', current_date - 100, current_date + 400
            FROM unnest(ARRAY['OperatingCard', 'TechnicalInspection', 'Insurance', 'RoadTax']) kind
            """, Id, id);
    }

    public Task BlockAsync(TestDatabase database, Guid vehicle, string from, string to) => database.OwnerAsync(
        $"INSERT INTO fleetly.vehicle_booking (agency_id, vehicle_id, kind, starts_at, ends_at) VALUES ($1, $2, 'Maintenance', '{from}', '{to}')",
        Id, vehicle);

    public async Task<Guid> AddReservationAsync(TestDatabase database, string status = "Confirmed", Guid? vehicle = null, Guid? customer = null)
    {
        var id = Guid.CreateVersion7();
        await database.OwnerAsync($$"""
            INSERT INTO fleetly.reservation (agency_id, id, code, customer_id, vehicle_id, promised_class_id, promised_gearbox, status, source,
              starts_at, ends_at, billed_days, total_millimes, deposit_millimes, quote, idempotency_key, request_hash, expires_at,
              payment_plan, payment_way, advance_millimes)
            VALUES ($1, $2, $3, $4, $5, $6, 'Manual', '{{status}}', 'Desk', now() + interval '1 day', now() + interval '4 days', 3, 365140, 500000,
              '{"days":3,"rates":[{"days":3,"dailyRateMillimes":100000}],"rentalMillimes":300000,"levyPerDayMillimes":2000,"levyMillimes":6000,"vatRateBp":1900,"vatMillimes":58140,"stampMillimes":1000,"totalMillimes":365140}',
              uuidv7(), '', now() + interval '1 day', 'Full', 'OnSite', 365140)
            """, Id, id, $"R-{id:N}"[..16], customer ?? CustomerId, vehicle ?? Vehicles[0], ClassId);
        return id;
    }
}
