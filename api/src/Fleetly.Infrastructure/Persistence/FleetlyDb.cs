using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Fleetly.Domain.Booking;
using Fleetly.Domain.Contracts;
using Fleetly.Domain.Fleet;
using Fleetly.Domain.Money;
using Fleetly.Domain.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Fleetly.Infrastructure.Persistence;

public sealed class FleetlyDb(DbContextOptions<FleetlyDb> options) : DbContext(options)
{
    /// <summary>JSON kept in the database: names of the enums, so that a reordered enum never changes old rows.</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// First barrier between agencies, in the queries. The second one is PostgreSQL's row-level security, which
    /// holds even if this filter is forgotten.
    /// </summary>
    public Guid AgencyId { get; set; }

    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<AccountToken> AccountTokens => Set<AccountToken>();
    public DbSet<OutgoingMessage> Outbox => Set<OutgoingMessage>();
    public DbSet<UserPhoto> UserPhotos => Set<UserPhoto>();
    public DbSet<Agency> Agencies => Set<Agency>();
    public DbSet<LegalRule> LegalRules => Set<LegalRule>();
    public DbSet<AgencyMember> Members => Set<AgencyMember>();
    public DbSet<AgencyInvitation> Invitations => Set<AgencyInvitation>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<VehicleClass> Classes => Set<VehicleClass>();
    public DbSet<PricingRule> PricingRules => Set<PricingRule>();
    public DbSet<Vehicle> Vehicles => Set<Vehicle>();
    public DbSet<VehicleDocument> VehicleDocuments => Set<VehicleDocument>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<VehicleBooking> Bookings => Set<VehicleBooking>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<ReservationAccount> Accounts => Set<ReservationAccount>();
    public DbSet<AgencyBank> Banks => Set<AgencyBank>();
    public DbSet<Deposit> Deposits => Set<Deposit>();
    public DbSet<ContractDriver> Drivers => Set<ContractDriver>();
    public DbSet<CustomerMessage> Messages => Set<CustomerMessage>();
    public DbSet<DocumentFile> Files => Set<DocumentFile>();
    public DbSet<TermsVersion> Terms => Set<TermsVersion>();
    public DbSet<RentalContract> Contracts => Set<RentalContract>();
    public DbSet<ContractAmendment> Amendments => Set<ContractAmendment>();
    public DbSet<ContractLink> ContractLinks => Set<ContractLink>();
    public DbSet<Handover> Handovers => Set<Handover>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<DamageCase> DamageCases => Set<DamageCase>();
    public DbSet<DamageMark> DamageMarks => Set<DamageMark>();
    public DbSet<MaintenancePlan> MaintenancePlans => Set<MaintenancePlan>();
    public DbSet<MaintenanceLog> MaintenanceLogs => Set<MaintenanceLog>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<Alert> Alerts => Set<Alert>();
    public DbSet<AuditEntry> Audit => Set<AuditEntry>();
    public DbSet<DeviceKey> DeviceKeys => Set<DeviceKey>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("fleetly");
        modelBuilder.Entity<AppUser>().ToTable("app_user");
        // Told to EF Core as well: the account is written before its picture.
        modelBuilder.Entity<UserPhoto>().ToTable("user_photo").HasKey(photo => photo.UserId);
        modelBuilder.Entity<UserPhoto>().HasOne<AppUser>().WithOne().HasForeignKey<UserPhoto>(photo => photo.UserId);
        modelBuilder.Entity<AccountToken>().ToTable("account_token").HasKey(token => new { token.UserId, token.Purpose });
        // Not limited to one agency: only the sender reads it, and PostgreSQL checks that.
        var outgoing = modelBuilder.Entity<OutgoingMessage>().ToTable("outgoing_message");
        JsonColumn(outgoing.Property(row => row.Data));
        outgoing.HasOne<CustomerMessage>().WithMany().HasForeignKey(row => new { row.AgencyId, row.MessageId });
        modelBuilder.Entity<Agency>().ToTable("agency");
        modelBuilder.Entity<LegalRule>().ToTable("legal_rule").HasKey(rule => new { rule.Code, rule.EffectiveFrom });

        Owned<AgencyMember>("agency_member", member => member.AgencyId).HasKey(member => new { member.AgencyId, member.UserId });
        Owned<AgencyInvitation>("agency_invitation", row => row.AgencyId).HasKey(row => new { row.AgencyId, row.Id });
        Owned<Customer>("customer", row => row.AgencyId).HasKey(row => new { row.AgencyId, row.Id });
        Owned<VehicleClass>("vehicle_class", row => row.AgencyId).HasKey(row => new { row.AgencyId, row.Id });
        Owned<PricingRule>("pricing_rule", row => row.AgencyId).HasKey(row => new { row.AgencyId, row.Id });
        Owned<Vehicle>("vehicle", row => row.AgencyId).HasKey(row => new { row.AgencyId, row.Id });
        Owned<VehicleDocument>("vehicle_document", row => row.AgencyId).HasKey(row => new { row.AgencyId, row.Id });
        Owned<VehicleBooking>("vehicle_booking", row => row.AgencyId).HasKey(row => new { row.AgencyId, row.Id });
        Owned<Payment>("payment", row => row.AgencyId).HasKey(row => new { row.AgencyId, row.Id });
        Owned<ReservationAccount>("reservation_account", row => row.AgencyId).ToView("reservation_account").HasKey(row => new { row.AgencyId, row.ReservationId });
        Owned<AgencyBank>("agency_bank", row => row.AgencyId).HasKey(row => row.AgencyId);
        Owned<Deposit>("deposit", row => row.AgencyId).HasKey(row => new { row.AgencyId, row.ReservationId });
        Owned<ContractDriver>("contract_driver", row => row.AgencyId).HasKey(row => new { row.AgencyId, row.Id });
        Owned<DocumentFile>("document_file", row => row.AgencyId).HasKey(row => new { row.AgencyId, row.Id });
        Owned<TermsVersion>("terms_version", row => row.AgencyId).HasKey(row => new { row.AgencyId, row.Id });
        Owned<Handover>("handover", row => row.AgencyId).HasKey(row => new { row.AgencyId, row.Id });
        Owned<DamageCase>("damage_case", row => row.AgencyId).HasKey(row => new { row.AgencyId, row.Id });
        Owned<DamageMark>("damage_mark", row => row.AgencyId).HasKey(row => new { row.AgencyId, row.Id });
        Owned<MaintenancePlan>("maintenance_plan", row => row.AgencyId).HasKey(row => new { row.AgencyId, row.VehicleId, row.Task });
        Owned<MaintenanceLog>("maintenance_log", row => row.AgencyId).HasKey(row => new { row.AgencyId, row.Id });
        Owned<Expense>("expense", row => row.AgencyId).HasKey(row => new { row.AgencyId, row.Id });
        Owned<ContractLink>("contract_link", row => row.AgencyId).HasKey(row => new { row.AgencyId, row.Id });
        Owned<DeviceKey>("device_key", row => row.AgencyId).HasKey(row => new { row.AgencyId, row.Id });

        var reservation = Owned<Reservation>("reservation", row => row.AgencyId);
        reservation.HasKey(row => new { row.AgencyId, row.Id });
        JsonColumn(reservation.Property(row => row.Quote));

        var message = Owned<CustomerMessage>("customer_message", row => row.AgencyId);
        message.HasKey(row => new { row.AgencyId, row.Id });
        JsonColumn(message.Property(row => row.Details));

        var contract = Owned<RentalContract>("rental_contract", row => row.AgencyId);
        contract.HasKey(row => new { row.AgencyId, row.Id });
        JsonColumn(contract.Property(row => row.Content));
        JsonColumn(contract.Property(row => row.Form));

        var amendment = Owned<ContractAmendment>("contract_amendment", row => row.AgencyId);
        amendment.HasKey(row => new { row.AgencyId, row.Id });
        JsonColumn(amendment.Property(row => row.Content));

        var invoice = Owned<Invoice>("invoice", row => row.AgencyId);
        invoice.HasKey(row => new { row.AgencyId, row.Id });
        JsonColumn(invoice.Property(row => row.Seller));
        JsonColumn(invoice.Property(row => row.Buyer));
        invoice.HasMany(row => row.Lines).WithOne().HasForeignKey(line => new { line.AgencyId, line.InvoiceId });
        Owned<InvoiceLine>("invoice_line", row => row.AgencyId).HasKey(row => new { row.AgencyId, row.InvoiceId, row.Position });

        var alert = Owned<Alert>("alert", row => row.AgencyId);
        alert.HasKey(row => new { row.AgencyId, row.Id });
        JsonColumn(alert.Property(row => row.Details));

        var audit = Owned<AuditEntry>("audit_log", row => row.AgencyId);
        audit.HasKey(row => new { row.AgencyId, row.Id });
        JsonColumn(audit.Property(row => row.Details));

        // Order matters to EF Core: parents are inserted before children, inside one batch.
        reservation.HasOne<Customer>().WithMany().HasForeignKey(row => new { row.AgencyId, row.CustomerId });
        reservation.HasOne<Vehicle>().WithMany().HasForeignKey(row => new { row.AgencyId, row.VehicleId });
        modelBuilder.Entity<Vehicle>().HasOne<VehicleClass>().WithMany().HasForeignKey(row => new { row.AgencyId, row.ClassId });
        modelBuilder.Entity<VehicleBooking>().HasOne<Vehicle>().WithMany().HasForeignKey(row => new { row.AgencyId, row.VehicleId });
        modelBuilder.Entity<VehicleBooking>().HasOne<Reservation>().WithMany().HasForeignKey(row => new { row.AgencyId, row.ReservationId });
        modelBuilder.Entity<VehicleDocument>().HasOne<Vehicle>().WithMany().HasForeignKey(row => new { row.AgencyId, row.VehicleId });
        modelBuilder.Entity<MaintenancePlan>().HasOne<Vehicle>().WithMany().HasForeignKey(row => new { row.AgencyId, row.VehicleId });
        modelBuilder.Entity<MaintenanceLog>().HasOne<Vehicle>().WithMany().HasForeignKey(row => new { row.AgencyId, row.VehicleId });
        modelBuilder.Entity<Payment>().HasOne<Reservation>().WithMany().HasForeignKey(row => new { row.AgencyId, row.ReservationId });
        modelBuilder.Entity<Deposit>().HasOne<Reservation>().WithMany().HasForeignKey(row => new { row.AgencyId, row.ReservationId });
        modelBuilder.Entity<ContractDriver>().HasOne<Reservation>().WithMany().HasForeignKey(row => new { row.AgencyId, row.ReservationId });
        modelBuilder.Entity<DocumentFile>().HasOne<Reservation>().WithMany().HasForeignKey(row => new { row.AgencyId, row.ReservationId });
        modelBuilder.Entity<Handover>().HasOne<Reservation>().WithMany().HasForeignKey(row => new { row.AgencyId, row.ReservationId });
        message.HasOne<Reservation>().WithMany().HasForeignKey(row => new { row.AgencyId, row.ReservationId });
        modelBuilder.Entity<ContractLink>().HasOne<Reservation>().WithMany().HasForeignKey(row => new { row.AgencyId, row.ReservationId });
        contract.HasOne<Reservation>().WithMany().HasForeignKey(row => new { row.AgencyId, row.ReservationId });
        contract.HasOne<DocumentFile>().WithMany().HasForeignKey(row => new { row.AgencyId, row.PdfFileId });
        contract.HasOne<DocumentFile>().WithMany().HasForeignKey(row => new { row.AgencyId, row.SignatureFileId });
        amendment.HasOne<RentalContract>().WithMany().HasForeignKey(row => new { row.AgencyId, row.ContractId });
        amendment.HasOne<DocumentFile>().WithMany().HasForeignKey(row => new { row.AgencyId, row.PdfFileId });
        amendment.HasOne<DocumentFile>().WithMany().HasForeignKey(row => new { row.AgencyId, row.SignatureFileId });
        invoice.HasOne<Reservation>().WithMany().HasForeignKey(row => new { row.AgencyId, row.ReservationId });
        invoice.HasOne<DocumentFile>().WithMany().HasForeignKey(row => new { row.AgencyId, row.PdfFileId });
        invoice.HasOne<Invoice>().WithMany().HasForeignKey(row => new { row.AgencyId, row.RelatedInvoiceId });
        modelBuilder.Entity<DamageCase>().HasOne<VehicleBooking>().WithMany().HasForeignKey(row => new { row.AgencyId, row.BookingId });
        modelBuilder.Entity<DamageMark>().HasOne<Handover>().WithMany().HasForeignKey(row => new { row.AgencyId, row.HandoverId });
        modelBuilder.Entity<DamageMark>().HasOne<DamageCase>().WithMany().HasForeignKey(row => new { row.AgencyId, row.DamageCaseId });
        modelBuilder.Entity<DamageMark>().HasOne<DocumentFile>().WithMany().HasForeignKey(row => new { row.AgencyId, row.PhotoFileId });
        modelBuilder.Entity<Expense>().HasOne<MaintenanceLog>().WithMany().HasForeignKey(row => new { row.AgencyId, row.MaintenanceLogId });
        modelBuilder.Entity<Expense>().HasOne<DamageCase>().WithMany().HasForeignKey(row => new { row.AgencyId, row.DamageCaseId });

        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entity.GetProperties())
            {
                property.SetColumnName(SnakeCase(property.Name));
                // Identifiers are created in the code, never by the database.
                property.ValueGenerated = Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never;
            }
        }

        // Kept by a trigger: never sent by the code.
        var papers = modelBuilder.Entity<Vehicle>().Property(row => row.PapersValidUntil).Metadata;
        papers.SetBeforeSaveBehavior(Microsoft.EntityFrameworkCore.Metadata.PropertySaveBehavior.Ignore);
        papers.SetAfterSaveBehavior(Microsoft.EntityFrameworkCore.Metadata.PropertySaveBehavior.Ignore);

        EntityTypeBuilder<T> Owned<T>(string table, System.Linq.Expressions.Expression<Func<T, Guid>> agency)
            where T : class
        {
            var entity = modelBuilder.Entity<T>().ToTable(table);
            var row = agency.Parameters[0];
            var same = System.Linq.Expressions.Expression.Equal(agency.Body,
                System.Linq.Expressions.Expression.Property(System.Linq.Expressions.Expression.Constant(this), nameof(AgencyId)));
            entity.HasQueryFilter(System.Linq.Expressions.Expression.Lambda<Func<T, bool>>(same, row));
            return entity;
        }
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<Enum>().HaveConversion<string>();
        // PostgreSQL only takes UTC for timestamptz
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcConverter>();
    }

    private static void JsonColumn<T>(PropertyBuilder<T> property) => property
        .HasColumnType("jsonb")
        .HasConversion(
            value => JsonSerializer.Serialize(value, Json),
            text => JsonSerializer.Deserialize<T>(text, Json)!,
            new ValueComparer<T>(
                (left, right) => JsonSerializer.Serialize(left, Json) == JsonSerializer.Serialize(right, Json),
                value => value == null ? 0 : JsonSerializer.Serialize(value, Json).GetHashCode(StringComparison.Ordinal),
                value => value));

    internal static string SnakeCase(string name)
    {
        var text = new StringBuilder(name.Length + 8);
        for (var i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i]))
            {
                text.Append('_');
            }

            text.Append(char.ToLowerInvariant(name[i]));
        }

        return text.ToString();
    }

    private sealed class UtcConverter() : ValueConverter<DateTimeOffset, DateTimeOffset>(
        value => value.ToUniversalTime(), value => value);
}
