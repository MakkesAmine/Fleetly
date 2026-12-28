using Fleetly.Api.Tests.Infrastructure;
using Fleetly.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Fleetly.Api.Tests;

/// <summary>What PostgreSQL refuses by itself. No test here goes through the application code.</summary>
public sealed class DatabaseGuaranteeTests(DatabaseServer server) : DatabaseTest(server)
{
    private SampleAgency _jasmin = null!;
    private SampleAgency _corail = null!;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _jasmin = await SampleAgency.CreateAsync(Database, "jasmin");
        _corail = await SampleAgency.CreateAsync(Database, "corail");
    }

    private static async Task<string> SqlStateAsync(Func<Task> action) =>
        (await Assert.ThrowsAsync<PostgresException>(action)).SqlState;

    // ------------------------------------------------------------ the role and the catalog

    [Fact]
    public async Task The_application_role_is_neither_powerful_nor_owner()
    {
        Assert.Equal(false, await Database.AsAppAsync(null, "",
            "SELECT rolsuper OR rolbypassrls OR rolcreaterole OR rolcreatedb FROM pg_roles WHERE rolname = current_user"));
        Assert.Equal(0L, await Database.OwnerScalarAsync<long>(
            "SELECT count(*) FROM pg_class WHERE relowner = 'fleetly_app'::regrole"));
    }

    [Fact]
    public async Task Every_table_of_an_agency_is_isolated()
    {
        var open = await Database.OwnerScalarAsync<string>("""
            SELECT coalesce(string_agg(c.relname, ', '), '') FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'fleetly' AND c.relkind IN ('r', 'p') AND NOT c.relispartition
              AND EXISTS (SELECT 1 FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attname = 'agency_id' AND NOT a.attisdropped)
              AND NOT (c.relrowsecurity AND c.relforcerowsecurity AND EXISTS (
                SELECT 1 FROM pg_policy p WHERE p.polrelid = c.oid AND p.polcmd = '*' AND p.polqual IS NOT NULL AND p.polwithcheck IS NOT NULL))
            """);
        var shared = await Database.OwnerScalarAsync<string>("""
            SELECT string_agg(c.relname, ', ' ORDER BY c.relname) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'fleetly' AND c.relkind = 'r' AND NOT c.relrowsecurity AND NOT c.relispartition
            """);

        Assert.Equal("", open);
        Assert.Equal("app_user, data_protection_key, legal_rule, schema_migration", shared);
    }

    [Fact]
    public async Task Every_link_between_two_tables_of_an_agency_includes_the_agency()
    {
        var simple = await Database.OwnerScalarAsync<string>("""
            SELECT coalesce(string_agg(con.conname, ', '), '') FROM pg_constraint con
            WHERE con.contype = 'f' AND con.connamespace = 'fleetly'::regnamespace
              AND con.confrelid NOT IN ('fleetly.agency'::regclass, 'fleetly.app_user'::regclass)
              AND NOT EXISTS (SELECT 1 FROM pg_attribute a WHERE a.attrelid = con.conrelid AND a.attnum = ANY (con.conkey) AND a.attname = 'agency_id')
            """);

        Assert.Equal("", simple);
    }

    [Fact]
    public async Task The_daily_partitions_cannot_be_read_directly()
    {
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await SqlStateAsync(() => Database.AsAppAsync(_jasmin.Id, "staff",
            $"SELECT count(*) FROM fleetly.vehicle_position_{DateTime.UtcNow:yyyyMMdd}")));
    }

    [Fact]
    public async Task The_model_of_the_code_matches_the_real_tables()
    {
        var options = new DbContextOptionsBuilder<FleetlyDb>().UseNpgsql(Database.Owner).Options;
        await using var db = new FleetlyDb(options);
        foreach (var entity in db.Model.GetEntityTypes().Where(entity => entity.GetViewName() is null)) // PostgreSQL does not say it for a view
        {
            foreach (var property in entity.GetProperties())
            {
                var nullable = await Database.OwnerScalarAsync<string>("""
                    SELECT coalesce((SELECT is_nullable FROM information_schema.columns
                      WHERE table_schema = 'fleetly' AND table_name = $1 AND column_name = $2), 'missing')
                    """, entity.GetTableName()!, property.GetColumnName());
                Assert.True(nullable == (property.IsNullable ? "YES" : "NO"),
                    $"{entity.GetTableName()}.{property.GetColumnName()}: nullable is {nullable} in the database, {property.IsNullable} in the code");
            }
        }
    }

    // ------------------------------------------------------------ one car, one place

    [Theory]
    [InlineData("2027-02-10 08:00Z", "2027-02-10 11:00Z", false)] // overlaps the beginning
    [InlineData("2027-02-11 08:00Z", "2027-02-11 09:00Z", false)] // inside
    [InlineData("2027-02-09 08:00Z", "2027-02-15 09:00Z", false)] // around
    [InlineData("2027-02-12 09:59Z", "2027-02-13 09:00Z", false)] // one minute too early
    [InlineData("2027-02-12 10:00Z", "2027-02-13 09:00Z", true)]  // right after
    [InlineData("2027-02-08 10:00Z", "2027-02-10 10:00Z", true)]  // right before
    public async Task Two_lines_of_the_calendar_never_overlap(string from, string to, bool accepted)
    {
        await _jasmin.BlockAsync(Database, _jasmin.Vehicles[0], "2027-02-10 10:00Z", "2027-02-12 10:00Z");

        if (accepted)
        {
            await _jasmin.BlockAsync(Database, _jasmin.Vehicles[0], from, to);
        }
        else
        {
            Assert.Equal(PostgresErrorCodes.ExclusionViolation,
                await SqlStateAsync(() => _jasmin.BlockAsync(Database, _jasmin.Vehicles[0], from, to)));
        }

        await _jasmin.BlockAsync(Database, _jasmin.Vehicles[1], from, to); // another car is always free
    }

    [Fact]
    public async Task A_released_line_frees_the_car()
    {
        await _jasmin.BlockAsync(Database, _jasmin.Vehicles[0], "2027-02-10 10:00Z", "2027-02-12 10:00Z");
        await Database.OwnerAsync("UPDATE fleetly.vehicle_booking SET released_at = now()");

        await _jasmin.BlockAsync(Database, _jasmin.Vehicles[0], "2027-02-11 10:00Z", "2027-02-12 10:00Z");
    }

    // ------------------------------------------------------------ one agency never sees another

    [Theory]
    [InlineData("vehicle")]
    [InlineData("vehicle_class")]
    [InlineData("customer")]
    [InlineData("terms_version")]
    [InlineData("vehicle_document")]
    public async Task Without_a_context_every_table_is_empty(string table)
    {
        Assert.Equal(0L, await Database.AsAppAsync(null, "", $"SELECT count(*) FROM fleetly.{table}"));
        Assert.Equal(0L, await Database.AsAppAsync(null, "staff", $"SELECT count(*) FROM fleetly.{table}"));
    }

    [Fact]
    public async Task An_agency_reads_and_writes_only_its_own_rows()
    {
        Assert.Equal(3L, await Database.AsAppAsync(_jasmin.Id, "staff", "SELECT count(*) FROM fleetly.vehicle"));
        Assert.Equal(0L, await Database.AsAppAsync(_jasmin.Id, "staff",
            $"SELECT count(*) FROM fleetly.vehicle WHERE agency_id = '{_corail.Id}'"));
        Assert.Equal(0L, await Database.AsAppAsync(_jasmin.Id, "staff", $"""
            WITH changed AS (UPDATE fleetly.vehicle SET name = 'Stolen' WHERE id = '{_corail.Vehicles[0]}' RETURNING 1) SELECT count(*) FROM changed
            """));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await SqlStateAsync(() => Database.AsAppAsync(_jasmin.Id, "staff", $"""
            INSERT INTO fleetly.expense (agency_id, category, amount_millimes, spent_on) VALUES ('{_corail.Id}', 'Other', 1, current_date)
            """)));
    }

    [Fact]
    public async Task An_agency_cannot_point_at_the_car_of_another()
    {
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, await SqlStateAsync(() => Database.AsAppAsync(_jasmin.Id, "staff", $"""
            INSERT INTO fleetly.vehicle_booking (agency_id, vehicle_id, kind, starts_at, ends_at)
            VALUES ('{_jasmin.Id}', '{_corail.Vehicles[0]}', 'Maintenance', now(), now() + interval '1 day')
            """)));
    }

    [Fact]
    public async Task Only_the_staff_changes_the_profile_of_its_agency()
    {
        const string rename = "WITH changed AS (UPDATE fleetly.agency SET name = 'X' WHERE slug = 'corail' RETURNING 1) SELECT count(*) FROM changed";

        Assert.Equal(0L, await Database.AsAppAsync(_jasmin.Id, "staff", rename));
        Assert.Equal(0L, await Database.AsAppAsync(_corail.Id, "customer", rename));
        Assert.Equal(1L, await Database.AsAppAsync(_corail.Id, "staff", rename));
    }

    // ------------------------------------------------------------ one customer never sees another

    [Fact]
    public async Task A_customer_sees_only_their_own_reservations_and_writes_nothing()
    {
        var other = Guid.CreateVersion7();
        await Database.OwnerAsync("""
            INSERT INTO fleetly.customer (agency_id, id, full_name, email, phone, address, city, birth_date, license_number, license_issued_on)
            VALUES ($1, $2, 'Other', 'other@example.test', '1', 'Street', 'Tunis', '1990-01-01', 'P2', '2012-01-01')
            """, _jasmin.Id, other);
        var mine = await _jasmin.AddReservationAsync(Database, customer: _jasmin.CustomerId);
        var theirs = await _jasmin.AddReservationAsync(Database, customer: other);
        foreach (var reservation in new[] { mine, theirs })
        {
            await Database.OwnerAsync("""
                INSERT INTO fleetly.payment (agency_id, reservation_id, direction, method, amount_millimes, idempotency_key, recorded_at)
                VALUES ($1, $2, 'In', 'Cash', 1, uuidv7(), now())
                """, _jasmin.Id, reservation);
        }

        foreach (var table in new[] { "reservation", "payment", "reservation_account" })
        {
            Assert.Equal(1L, await Database.AsAppAsync(_jasmin.Id, "customer", $"SELECT count(*) FROM fleetly.{table}", _jasmin.CustomerId));
            Assert.Equal(0L, await Database.AsAppAsync(_jasmin.Id, "public", $"SELECT count(*) FROM fleetly.{table}"));
            Assert.Equal(0L, await Database.AsAppAsync(_corail.Id, "customer", $"SELECT count(*) FROM fleetly.{table}", _jasmin.CustomerId));
            Assert.Equal(2L, await Database.AsAppAsync(_jasmin.Id, "staff", $"SELECT count(*) FROM fleetly.{table}"));
        }

        Assert.Equal(0L, await Database.AsAppAsync(_jasmin.Id, "customer",
            "WITH changed AS (UPDATE fleetly.reservation SET total_millimes = 0 RETURNING 1) SELECT count(*) FROM changed", _jasmin.CustomerId));
        Assert.Equal(0L, await Database.AsAppAsync(_jasmin.Id, "customer", "SELECT count(*) FROM fleetly.vehicle_document", _jasmin.CustomerId));
    }

    [Fact]
    public async Task The_bank_account_is_for_the_staff_and_for_the_customers_who_have_to_pay()
    {
        const string read = "SELECT count(*) FROM fleetly.agency_bank";
        Assert.Equal(1L, await Database.AsAppAsync(_jasmin.Id, "staff", read));
        Assert.Equal(0L, await Database.AsAppAsync(_jasmin.Id, "public", read));
        Assert.Equal(0L, await Database.AsAppAsync(_jasmin.Id, "customer", read, _jasmin.CustomerId));

        await _jasmin.AddReservationAsync(Database, "PendingPayment");

        Assert.Equal(1L, await Database.AsAppAsync(_jasmin.Id, "customer", read, _jasmin.CustomerId));
        Assert.Equal(0L, await Database.AsAppAsync(_jasmin.Id, "customer",
            "WITH changed AS (UPDATE fleetly.agency_bank SET holder = 'Me' RETURNING 1) SELECT count(*) FROM changed", _jasmin.CustomerId));
        Assert.Equal(0L, await Database.AsAppAsync(_corail.Id, "staff",
            "WITH changed AS (UPDATE fleetly.agency_bank SET holder = 'Me' WHERE holder <> 'Me' AND agency_id <> fleetly.current_agency() RETURNING 1) SELECT count(*) FROM changed"));
    }

    [Theory]
    [InlineData("UPDATE fleetly.payment SET amount_millimes = 1")]
    [InlineData("DELETE FROM fleetly.payment")]
    public async Task A_payment_is_never_changed_nor_deleted(string change)
    {
        var reservation = await _jasmin.AddReservationAsync(Database);
        await Database.AsAppAsync(_jasmin.Id, "staff", $"""
            INSERT INTO fleetly.payment (agency_id, reservation_id, direction, method, amount_millimes, idempotency_key, recorded_at)
            VALUES ('{_jasmin.Id}', '{reservation}', 'In', 'Cash', 5000, uuidv7(), now())
            """);

        await Assert.ThrowsAsync<PostgresException>(() => Database.AsAppAsync(_jasmin.Id, "staff", change));
    }

    // ------------------------------------------------------------ documents that never change

    private async Task<Guid> SignedContractAsync()
    {
        var reservation = await _jasmin.AddReservationAsync(Database);
        var file = Guid.CreateVersion7();
        var contract = Guid.CreateVersion7();
        await Database.OwnerAsync("""
            INSERT INTO fleetly.document_file (agency_id, id, reservation_id, kind, content_type, sha256, bytes)
            VALUES ($1, $2, $3, 'Contract', 'application/pdf', repeat('a', 64), '\x01')
            """, _jasmin.Id, file, reservation);
        await Database.OwnerAsync("""
            INSERT INTO fleetly.rental_contract (agency_id, id, reservation_id, status, number, terms_version_id, content, content_sha256,
              pdf_file_id, signature_method, signed_at)
            SELECT $1, $2, $3, 'Signed', 'C-1', id, '{"total": 1}', repeat('b', 64), $4, 'Paper', now() FROM fleetly.terms_version WHERE agency_id = $1
            """, _jasmin.Id, contract, reservation, file);
        return contract;
    }

    [Theory]
    [InlineData("content = '{\"total\": 2}'")]
    [InlineData("number = 'C-2'")]
    [InlineData("signed_at = now() - interval '1 day'")]
    [InlineData("status = 'Draft'")]
    [InlineData("status = 'Void'")]
    public async Task A_signed_contract_cannot_change_even_in_sql(string change)
    {
        var contract = await SignedContractAsync();

        Assert.Equal(PostgresErrorCodes.RestrictViolation, await SqlStateAsync(() =>
            Database.AsAppAsync(_jasmin.Id, "staff", $"UPDATE fleetly.rental_contract SET {change} WHERE id = '{contract}'")));
        // Not even by the owner of the database
        Assert.Equal(PostgresErrorCodes.RestrictViolation, await SqlStateAsync(() =>
            Database.OwnerAsync($"UPDATE fleetly.rental_contract SET {change} WHERE id = '{contract}'")));
    }

    [Fact]
    public async Task A_signed_contract_can_only_be_closed_once_and_never_deleted()
    {
        var contract = await SignedContractAsync();

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await SqlStateAsync(() =>
            Database.AsAppAsync(_jasmin.Id, "staff", $"DELETE FROM fleetly.rental_contract WHERE id = '{contract}'")));
        await Database.AsAppAsync(_jasmin.Id, "staff", $"UPDATE fleetly.rental_contract SET status = 'Closed', closed_at = now() WHERE id = '{contract}'");
        Assert.Equal(PostgresErrorCodes.RestrictViolation, await SqlStateAsync(() =>
            Database.AsAppAsync(_jasmin.Id, "staff", $"UPDATE fleetly.rental_contract SET status = 'Signed', closed_at = NULL WHERE id = '{contract}'")));
    }

    [Theory]
    [InlineData("invoice")]
    [InlineData("invoice_line")]
    [InlineData("contract_amendment")]
    [InlineData("document_file")]
    [InlineData("terms_version")]
    [InlineData("audit_log")]
    [InlineData("handover")]
    public async Task Issued_documents_can_be_added_but_neither_changed_nor_deleted(string table)
    {
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await SqlStateAsync(() =>
            Database.AsAppAsync(_jasmin.Id, "staff", $"UPDATE fleetly.{table} SET agency_id = agency_id")));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, await SqlStateAsync(() =>
            Database.AsAppAsync(_jasmin.Id, "staff", $"DELETE FROM fleetly.{table}")));
    }

    [Fact]
    public async Task Numbers_have_no_gap_and_no_duplicate_even_when_transactions_fail()
    {
        var numbers = new System.Collections.Concurrent.ConcurrentBag<int>();
        await Parallel.ForEachAsync(Enumerable.Range(0, 200), new ParallelOptions { MaxDegreeOfParallelism = 20 }, async (i, ct) =>
        {
            await using var connection = await Database.App.OpenConnectionAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(ct);
            await using var command = new NpgsqlCommand($"""
                SELECT set_config('app.agency_id', '{_jasmin.Id}', true), set_config('app.role', 'staff', true);
                SELECT fleetly.next_document_number('Invoice', 2027);
                """, connection);
            await using (var reader = await command.ExecuteReaderAsync(ct))
            {
                await reader.NextResultAsync(ct);
                await reader.ReadAsync(ct);
                if (i % 4 != 0)
                {
                    numbers.Add(reader.GetInt32(0));
                }
            }

            // One transaction in four fails after taking its number
            await (i % 4 == 0 ? transaction.RollbackAsync(ct) : transaction.CommitAsync(ct));
        });

        Assert.Equal(Enumerable.Range(1, 150), numbers.Order());
    }

    [Fact]
    public async Task The_odometer_never_goes_back_by_accident()
    {
        Assert.Equal(PostgresErrorCodes.CheckViolation, await SqlStateAsync(() => Database.AsAppAsync(_jasmin.Id, "staff",
            $"UPDATE fleetly.vehicle SET odometer_km = 19999 WHERE id = '{_jasmin.Vehicles[0]}'")));
        await Database.AsAppAsync(_jasmin.Id, "staff",
            $"SELECT set_config('app.odometer_correction', 'yes', true); UPDATE fleetly.vehicle SET odometer_km = 19999 WHERE id = '{_jasmin.Vehicles[0]}'");
    }
}
