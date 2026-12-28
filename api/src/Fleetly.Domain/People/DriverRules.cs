namespace Fleetly.Domain.People;

public sealed record DriverIdentity(DateOnly BirthDate, DateOnly LicenseIssuedOn);

public static class DriverRules
{
    public static int FullYears(DateOnly from, DateOnly to)
    {
        var years = to.Year - from.Year;
        return from.AddYears(years) > to ? years - 1 : years;
    }

    /// <summary>Checked on the day of departure, not on the day of the booking.</summary>
    public static bool MayDrive(DriverIdentity driver, int minimumAge, int minimumLicenseYears, DateOnly departure) =>
        FullYears(driver.BirthDate, departure) >= minimumAge
        && FullYears(driver.LicenseIssuedOn, departure) >= minimumLicenseYears;

    public static void EnsureMayDrive(DriverIdentity driver, int minimumAge, int minimumLicenseYears, DateOnly departure)
    {
        if (FullYears(driver.BirthDate, departure) < minimumAge)
        {
            throw new BusinessRuleException("DRIVER_TOO_YOUNG", "The driver is too young for this class.",
                new Dictionary<string, object?> { ["minimumAge"] = minimumAge });
        }

        if (FullYears(driver.LicenseIssuedOn, departure) < minimumLicenseYears)
        {
            throw new BusinessRuleException("LICENSE_TOO_RECENT", "The licence is too recent for this class.",
                new Dictionary<string, object?> { ["minimumYears"] = minimumLicenseYears });
        }
    }
}
