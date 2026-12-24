using MimeKit;
using WorkSpaceManager.Shared.DTOs;

namespace WorkSpaceManager.BookingService.Services;

/// <summary>Genera el correo de confirmación de una reserva en formato estándar (RFC 5322).</summary>
public static class BookingConfirmationEmail
{
    public static byte[] Build(BookingResponse booking)
    {
        var resource = booking.MeetingRoomName ?? booking.DeskNumber ?? "puesto";
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress("WorkSpaceManager", "no-reply@workspacemanager.example"));
        if (!string.IsNullOrEmpty(booking.UserEmail))
        {
            message.To.Add(new MailboxAddress(booking.UserName ?? booking.UserEmail, booking.UserEmail));
        }

        message.Subject = $"Reserva confirmada: {resource}, {booking.BookingDate:dd/MM/yyyy}";
        message.Body = new TextPart("plain")
        {
            Text = $"Tu reserva de {resource} está confirmada para el {booking.BookingDate:dd/MM/yyyy}, " +
                   $"de {booking.StartTime:hh\\:mm} a {booking.EndTime:hh\\:mm}."
        };

        using var stream = new MemoryStream();
        message.WriteTo(stream);
        return stream.ToArray();
    }
}
