using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WorkSpaceManager.BookingService.Data;
using WorkSpaceManager.Shared.Models;
using Xunit;

namespace BookingService.IntegrationTests;

/// <summary>
/// Arranca la API completa. Con TEST_SQL_CONNECTION usa SQL Server real (en CI es obligatorio);
/// sin ella usa una base en memoria para poder ejecutar las pruebas en local.
/// </summary>
public class BookingApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private readonly string _dbName = $"booking_it_{Guid.NewGuid():N}";
    private readonly string? _sql = Environment.GetEnvironmentVariable("TEST_SQL_CONNECTION");

    public Desk Desk { get; private set; } = null!;
    public MeetingRoom Room { get; private set; } = null!;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        if (string.IsNullOrEmpty(_sql) && Environment.GetEnvironmentVariable("CI") == "true")
        {
            throw new InvalidOperationException("En CI hace falta TEST_SQL_CONNECTION");
        }

        // Sin sobrescribir Booking:MaxAdvanceDays: se prueba la configuración que se entrega (incidente de la 1.2.0)
        builder.ConfigureTestServices(services =>
        {
            foreach (var d in services.Where(d => d.ServiceType == typeof(DbContextOptions<BookingDbContext>)).ToList())
            {
                services.Remove(d);
            }

            services.AddDbContext<BookingDbContext>(o =>
            {
                if (string.IsNullOrEmpty(_sql)) o.UseInMemoryDatabase(_dbName);
                else o.UseSqlServer($"{_sql};Database={_dbName}");
            });

            services.AddAuthentication("Test")
                .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>("Test", _ => { });
        });
    }

    public async Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();

        // El repositorio no tiene migraciones: Migrate() crea la base vacía y aquí se crean las tablas
        if (db.Database.IsRelational())
        {
            await db.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();
        }

        var floor = new Floor { TenantId = Tenant, Name = "P1", Building = new Building { TenantId = Tenant, Name = "Sede" } };
        Desk = new Desk { TenantId = Tenant, DeskNumber = "A-1", Floor = floor };
        Room = new MeetingRoom { TenantId = Tenant, Name = "Sala 1", RoomNumber = "S-1", Capacity = 6, Floor = floor };
        // Bookings.UserId es clave foránea: SQL Server exige que el usuario exista (la base en memoria no)
        var user = new User { Id = UserId, TenantId = Tenant, EmployeeId = "E-1", FirstName = "Ana", LastName = "Prueba", Email = "ana@example.com" };
        db.AddRange(Desk, Room, user);
        await db.SaveChangesAsync();
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        using (var scope = Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<BookingDbContext>().Database.EnsureDeletedAsync();
        }

        await DisposeAsync();
    }

    private sealed class TestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.ContainsKey("X-Test-User"))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, UserId.ToString()),
                new Claim("tenant_id", Tenant.ToString())
            ], Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(
                new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
        }
    }
}
