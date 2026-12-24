using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using WorkSpaceManager.BookingService.Data;
using WorkSpaceManager.Shared.DTOs;
using WorkSpaceManager.Shared.Models;
using Xunit;
using Service = WorkSpaceManager.BookingService.Services.BookingService;

namespace BookingService.UnitTests;

public class CreateBookingTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly DateTime Day = new(2027, 1, 11);

    private readonly BookingDbContext _db = new(new DbContextOptionsBuilder<BookingDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private Service Sut => new(_db, NullLogger<Service>.Instance);

    private Desk AddDesk(bool available = true, Guid? tenant = null)
    {
        var floor = new Floor { TenantId = Tenant, Name = "P1", Building = new Building { TenantId = Tenant, Name = "Sede" } };
        var desk = new Desk { TenantId = tenant ?? Tenant, DeskNumber = "A-1", IsAvailable = available, Floor = floor };
        _db.Desks.Add(desk);
        _db.SaveChanges();
        return desk;
    }

    private static CreateBookingRequest Request(Guid? desk, int from = 9, int to = 11, Guid? room = null) => new()
    {
        DeskId = desk,
        MeetingRoomId = room,
        BookingDate = Day,
        StartTime = TimeSpan.FromHours(from),
        EndTime = TimeSpan.FromHours(to)
    };

    [Fact]
    public async Task Creates_confirmed_booking_when_desk_is_free()
    {
        var result = await Sut.CreateBookingAsync(UserId, Tenant, Request(AddDesk().Id));

        Assert.True(result.Success, result.Message);
        Assert.Equal(BookingStatus.Confirmed, result.Data!.Status);
        Assert.Equal(1, await _db.Bookings.CountAsync());
    }

    [Theory]
    [InlineData(10, 12, false)] // se solapa por el final
    [InlineData(8, 10, false)]  // se solapa por el principio
    [InlineData(11, 12, true)]  // consecutiva: permitida
    public async Task Detects_overlapping_bookings(int from, int to, bool expected)
    {
        var desk = AddDesk();
        await Sut.CreateBookingAsync(UserId, Tenant, Request(desk.Id));

        var result = await Sut.CreateBookingAsync(UserId, Tenant, Request(desk.Id, from, to));

        Assert.Equal(expected, result.Success);
    }

    [Fact]
    public async Task Rejects_end_before_start()
    {
        var result = await Sut.CreateBookingAsync(UserId, Tenant, Request(AddDesk().Id, 11, 9));
        Assert.Equal("End time must be after start time", result.Message);
    }

    [Fact]
    public async Task Rejects_request_without_resource_or_with_two()
    {
        Assert.False((await Sut.CreateBookingAsync(UserId, Tenant, Request(null))).Success);
        Assert.False((await Sut.CreateBookingAsync(UserId, Tenant, Request(Guid.NewGuid(), room: Guid.NewGuid()))).Success);
    }

    [Fact]
    public async Task Rejects_unavailable_desk()
    {
        var result = await Sut.CreateBookingAsync(UserId, Tenant, Request(AddDesk(available: false).Id));
        Assert.Equal("Desk is not available", result.Message);
    }

    [Fact]
    public async Task Does_not_expose_desks_of_another_tenant()
    {
        var result = await Sut.CreateBookingAsync(UserId, Tenant, Request(AddDesk(tenant: Guid.NewGuid()).Id));
        Assert.Equal("Desk not found", result.Message);
    }
}
