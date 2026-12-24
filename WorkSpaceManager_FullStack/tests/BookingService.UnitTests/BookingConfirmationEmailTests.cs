using MimeKit;
using WorkSpaceManager.BookingService.Services;
using WorkSpaceManager.Shared.DTOs;
using Xunit;

namespace BookingService.UnitTests;

public class BookingConfirmationEmailTests
{
    private static MimeMessage Build(string? email)
    {
        var bytes = BookingConfirmationEmail.Build(new BookingResponse
        {
            DeskNumber = "A-1", UserName = "Ana", UserEmail = email, BookingDate = new DateTime(2027, 1, 11),
            StartTime = TimeSpan.FromHours(9), EndTime = TimeSpan.FromHours(11)
        });
        return MimeMessage.Load(new MemoryStream(bytes));
    }

    [Fact]
    public void Includes_recipient_resource_and_time()
    {
        var message = Build("ana@example.com");

        Assert.Equal("ana@example.com", message.To.Mailboxes.Single().Address);
        Assert.Contains("A-1", message.Subject);
        Assert.Contains("de 09:00 a 11:00", message.TextBody);
    }

    [Fact]
    public void Works_without_user_email() => Assert.Empty(Build(null).To);
}
