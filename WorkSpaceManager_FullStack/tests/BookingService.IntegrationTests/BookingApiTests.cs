using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace BookingService.IntegrationTests;

public class BookingApiTests(BookingApiFactory factory) : IClassFixture<BookingApiFactory>
{
    private HttpClient Client(bool authenticated = true)
    {
        var client = factory.CreateClient();
        if (authenticated) client.DefaultRequestHeaders.Add("X-Test-User", "1");
        return client;
    }

    private static object Body(Guid? desk, Guid? room, int day) => new
    {
        deskId = desk,
        meetingRoomId = room,
        bookingDate = DateTime.UtcNow.Date.AddDays(day),
        startTime = "09:00:00",
        endTime = "11:00:00"
    };

    [Fact]
    public async Task Liveness_responds_ok() =>
        Assert.Equal(HttpStatusCode.OK, (await Client(false).GetAsync("/health/live")).StatusCode);

    [Fact]
    public async Task Requires_authentication() =>
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await Client(false).PostAsJsonAsync("/api/bookings", Body(factory.Desk.Id, null, 11))).StatusCode);

    [Fact]
    public async Task Books_a_desk_once_and_rejects_the_conflict()
    {
        var body = Body(factory.Desk.Id, null, 12);

        Assert.Equal(HttpStatusCode.OK, (await Client().PostAsJsonAsync("/api/bookings", body)).StatusCode);

        var second = await Client().PostAsJsonAsync("/api/bookings", body);
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);
        Assert.Contains("already booked", await second.Content.ReadAsStringAsync());
    }

    /// <summary>Regresión: DeskId era [Required] y ninguna sala se podía reservar por la API.</summary>
    [Fact]
    public async Task Books_a_meeting_room_without_desk()
    {
        var response = await Client().PostAsJsonAsync("/api/bookings", Body(null, factory.Room.Id, 13));
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Downloads_the_confirmation_email()
    {
        var created = await Client().PostAsJsonAsync("/api/bookings", Body(factory.Desk.Id, null, 14));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("data").GetProperty("id").GetGuid();

        var response = await Client().GetAsync($"/api/bookings/{id}/confirmation");

        Assert.Equal("message/rfc822", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("ana@example.com", await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound,
            (await Client().GetAsync($"/api/bookings/{Guid.NewGuid()}/confirmation")).StatusCode);
    }

    [Fact]
    public async Task Rejects_bookings_too_far_in_advance()
    {
        var response = await Client().PostAsJsonAsync("/api/bookings", Body(factory.Desk.Id, null, 61));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("60 days in advance", await response.Content.ReadAsStringAsync());
    }
}
