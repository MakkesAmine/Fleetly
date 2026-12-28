namespace Fleetly.Domain;

// The same names are used in the database, in the API and in the interface.

public enum MemberRole { Employee, Admin }

public enum VehicleCategory { City, Electric, Sedan, Suv, Van }

public enum VehicleBody { Hatch, Sedan, Suv, Mono, Van }

public enum FuelType { Petrol, Diesel, Hybrid, Electric }

public enum Gearbox { Manual, Automatic }

public enum VehicleStatus { Active, Sold, Retired }

public enum VehicleDocumentKind { OperatingCard, TechnicalInspection, Insurance, RoadTax }

public enum BookingKind { Rental, Maintenance, Damage }

public enum ReservationStatus { PendingPayment, Confirmed, InProgress, Completed, Expired, Cancelled }

public enum ReservationSource { Storefront, Desk }

/// <summary>What confirms a reservation: half of the price, or everything.</summary>
public enum PaymentPlan { Half, Full }

/// <summary>How the customer chose to pay the advance.</summary>
public enum PaymentWay { Transfer, OnSite }

public enum PaymentDirection { In, Out }

public enum PaymentMethod { Cash, Card, Cheque, BankTransfer }

public enum DepositStatus { Held, Released, PartlyKept }

public enum IdentityDocumentKind { NationalId, Passport, ResidencePermit }

public enum DepositMethod { Cash, Card, Cheque }

/// <summary>What must be in the car when it leaves and when it comes back.</summary>
public enum CarEquipment
{
    RegistrationCard, InsuranceCertificate, AccidentReport, SpareWheel, Jack, WarningTriangle, SafetyVest, FireExtinguisher, FloorMats, ChargingCable, ChildSeat,
}

public enum ContractStatus { Draft, Signed, Closed, Void }

public enum SignatureMethod { Screen, Paper }

public enum AmendmentKind { Extension, VehicleChange, DriverAdded }

public enum DocumentFileKind { Contract, Amendment, Invoice, Signature, Photo }

public enum NumberedDocument { Contract, Invoice, CreditNote }

public enum InvoiceKind { Rental, Supplement, CreditNote }

public enum InvoiceLineCode { Rental, Levy, LateDays, Fuel, Stamp, CancellationRefund }

public enum HandoverDirection { Out, In }

public enum DamageKind { Scratch, Dent, Chip }

public enum CarZone { FrontLeft, FrontRight, Hood, DoorsLeft, DoorsRight, Roof, RearLeft, RearRight, Trunk }

public enum DamageCaseStatus { Open, InRepair, Closed }

public enum MaintenanceTask
{
    EngineOil, AirFilter, SparkPlugs, TimingBelt, GearboxOil, BrakeFluid, BrakePads, Tyres, Coolant, CabinFilter, BatteryCheck,
}

public enum ExpenseCategory { Maintenance, Repair, Insurance, Tax, Fuel, Cleaning, Rent, Salaries, Financing, Other }

public enum AlertKind { Geofence, Speed, Idle, DocumentExpiry, EndOfOperation, MaintenanceDue }

public enum CustomerMessageKind
{
    Requested, PaymentReminder, PaymentReceived, PaidTooLate, Refunded, Confirmed, Expired, VehicleChanged,
    CancelledByAgency, CancelledByCustomer, ContractSent, PickupReminder, ReturnReminder, Late, Extended, Closed,
}

public enum LegalRuleCode
{
    VatRate, StampDuty, DailyLevy, MaxAgeUpTo5Hp, MaxAge6Hp, MaxAgeFrom7Hp, EntryAgeUnder7Hp, EntryAgeFrom7Hp,
    MinimumFleet, FirstInspection, InspectionInterval,
}

public enum AccountTokenPurpose { ConfirmEmail, ResetPassword }

public enum MessageChannel { Email, WhatsApp }

/// <summary>Skipped: there was nobody to send it to (no address, no agreement, an address that cannot exist).</summary>
public enum MessageStatus { Waiting, Sent, Failed, Skipped }

/// <summary>Customer: one of the <see cref="CustomerMessageKind"/>. The others speak to an account, to the team or to the agency.</summary>
public enum OutgoingKind { Customer, ConfirmEmail, ResetPassword, PasswordChanged, Invitation, NewBooking, TransferDeclared, BookingCancelled }
