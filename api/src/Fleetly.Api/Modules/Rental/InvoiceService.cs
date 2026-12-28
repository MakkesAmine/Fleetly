using Fleetly.Api.Modules.Payments;
using Fleetly.Api.Platform;
using Fleetly.Domain;
using Fleetly.Domain.Booking;
using Fleetly.Domain.Contracts;
using Fleetly.Domain.Money;
using Fleetly.Domain.People;
using Fleetly.Infrastructure.Documents;
using Fleetly.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Fleetly.Api.Modules.Rental;

/// <summary>Issues invoices and credit notes. An issued document is never changed: a mistake is corrected by a new one.</summary>
internal sealed class InvoiceService(FleetlyDb db, TimeProvider clock)
{
    private sealed record Draft(InvoiceLineCode Code, int Quantity, long Unit, int VatRateBp)
    {
        public long Net => Quantity * Unit;
    }

    /// <summary>Extra days of an extension are a supplement: the first invoice stays as it was.</summary>
    public Task<Invoice> IssueRentalAsync(
        Agency agency, Reservation reservation, Customer customer, PriceQuote price, InvoiceKind kind, CancellationToken ct)
    {
        var lines = price.Rates.Select(rate => new Draft(InvoiceLineCode.Rental, rate.Days, rate.DailyRateMillimes, price.VatRateBp)).ToList();
        if (price.LevyMillimes > 0)
        {
            lines.Add(new Draft(InvoiceLineCode.Levy, price.Days, price.LevyPerDayMillimes, price.VatRateBp));
        }

        return IssueAsync(agency, reservation, customer, kind, null, lines,
            price.RentalMillimes, price.LevyMillimes, price.VatMillimes, price.StampMillimes, ct);
    }

    public Task<Invoice> IssueSupplementAsync(
        Agency agency, Reservation reservation, Customer customer, ReturnSettlement bill, TaxRates taxes, CancellationToken ct)
    {
        var lines = new List<Draft>();
        if (bill.LateDays > 0)
        {
            lines.Add(new Draft(InvoiceLineCode.LateDays, bill.LateDays, bill.LateDailyRateMillimes, taxes.VatRateBp));
            if (taxes.DailyLevyMillimes > 0)
            {
                lines.Add(new Draft(InvoiceLineCode.Levy, bill.LateDays, taxes.DailyLevyMillimes, taxes.VatRateBp));
            }
        }

        if (bill.MissingFuelEighths > 0)
        {
            lines.Add(new Draft(InvoiceLineCode.Fuel, bill.MissingFuelEighths, bill.FuelFeeMillimes, taxes.VatRateBp));
        }

        return IssueAsync(agency, reservation, customer, InvoiceKind.Supplement, null, lines,
            bill.NetMillimes, bill.LevyMillimes, bill.VatMillimes, bill.StampMillimes, ct);
    }

    public Task<Invoice> IssueCreditNoteAsync(
        Agency agency, Reservation reservation, Customer customer, Invoice original, CancellationRefund refund, int vatRateBp, CancellationToken ct)
    {
        var lines = new List<Draft>();
        if (refund.NetMillimes > 0)
        {
            lines.Add(new Draft(InvoiceLineCode.CancellationRefund, 1, refund.NetMillimes, vatRateBp));
        }

        if (refund.LevyMillimes > 0)
        {
            lines.Add(new Draft(InvoiceLineCode.Levy, reservation.Quote.Days, reservation.Quote.LevyPerDayMillimes, vatRateBp));
        }

        return IssueAsync(agency, reservation, customer, InvoiceKind.CreditNote, original, lines,
            refund.NetMillimes, refund.LevyMillimes, refund.VatMillimes, refund.StampMillimes, ct);
    }

    private async Task<Invoice> IssueAsync(
        Agency agency, Reservation reservation, Customer customer, InvoiceKind kind, Invoice? original, List<Draft> lines,
        long net, long levy, long vat, long stamp, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var seller = agency.Snapshot();
        var buyer = customer.Snapshot();
        // Mandatory on a Tunisian invoice (VAT code, art. 18): both parties, their addresses and the seller's tax number.
        if (new[] { seller.Name, seller.Address, seller.City, seller.TaxId, buyer.Name, buyer.Address, buyer.City }.Any(string.IsNullOrWhiteSpace))
        {
            throw ApiException.Invalid("INVOICE_INCOMPLETE", "The name and address of both parties and the tax number are required.");
        }

        var id = Guid.CreateVersion7();
        var fileId = Guid.CreateVersion7();
        var number = await db.NextAsync(kind == InvoiceKind.CreditNote ? NumberedDocument.CreditNote : NumberedDocument.Invoice,
            agency.LocalDay(now).Year, ct);
        var invoice = new Invoice
        {
            AgencyId = agency.Id,
            Id = id,
            Kind = kind,
            Number = number,
            ReservationId = reservation.Id,
            CustomerId = customer.Id,
            RelatedInvoiceId = original?.Id,
            Seller = seller,
            Buyer = buyer,
            Locale = reservation.Locale,
            NetMillimes = net,
            LevyMillimes = levy,
            VatMillimes = vat,
            StampMillimes = stamp,
            TotalMillimes = net + levy + vat + stamp,
            IssuedAt = now,
            PdfFileId = fileId,
            Lines = [.. lines.Select((line, index) => new InvoiceLine
            {
                AgencyId = agency.Id, InvoiceId = id, Position = index + 1, Code = line.Code, Quantity = line.Quantity,
                UnitMillimes = line.Unit, NetMillimes = line.Net, VatRateBp = line.VatRateBp,
            })],
        };
        // Printed as it was on that day. What is paid later is on the page of the reservation, not on this paper.
        var before = await db.Invoices.Where(row => row.ReservationId == reservation.Id)
            .SumAsync(row => row.Kind == InvoiceKind.CreditNote ? -row.TotalMillimes : row.TotalMillimes, ct);
        var received = (await db.AccountAsync(reservation.Id, ct)).ReceivedMillimes;
        var balance = before + (kind == InvoiceKind.CreditNote ? -invoice.TotalMillimes : invoice.TotalMillimes) - received;
        var pdf = PdfDocuments.Invoice(invoice, agency.TimeZone, reservation.Code, original?.Number, balance);
        db.Files.Add(new DocumentFile
        {
            AgencyId = agency.Id,
            Id = fileId,
            ReservationId = reservation.Id,
            Kind = DocumentFileKind.Invoice,
            ContentType = "application/pdf",
            Bytes = pdf,
            Sha256 = Fingerprint.Of(pdf),
            CreatedAt = now,
        });
        db.Invoices.Add(invoice);
        await db.SaveChangesAsync(ct);
        return invoice;
    }
}

internal static class Snapshots
{
    public static PartySnapshot Snapshot(this Agency agency) =>
        new(agency.LegalName, agency.Address, agency.City, agency.TaxId, agency.Phone, agency.Email, agency.Demo);

    public static PartySnapshot Snapshot(this Customer customer) =>
        new(customer.FullName, customer.Address, customer.City, null, customer.Phone, customer.Email);
}
