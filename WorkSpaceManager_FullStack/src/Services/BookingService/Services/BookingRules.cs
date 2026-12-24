namespace WorkSpaceManager.BookingService.Services;

/// <summary>Reglas de negocio configurables de las reservas.</summary>
public record BookingRules(int MaxAdvanceDays)
{
    public bool IsTooFarAhead(DateTime bookingDate, DateTime today) =>
        bookingDate.Date > today.Date.AddDays(MaxAdvanceDays);
}
