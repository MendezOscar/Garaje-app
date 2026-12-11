using Garaj.Application.Abstractions;
using Garaj.Application.Common;
using Garaj.Domain.Entities;
using Garaj.Domain.Enums;
using Garaj.Infrastructure.Persistence;
using Garaj.Infrastructure.Persistence.Interceptors;
using Garaj.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace Garaj.Tests;

/// <summary>
/// La carta de venta: el papel con el que el comprador hace el traspaso de la moto.
/// </summary>
/// <remarks>
/// Lo que se prueba aquí es quién la tiene y cuándo sale, no cómo se ve. El taller que solo
/// repara no la tiene —y no debe enterarse de que existe: 404, no 403—, y una venta sin
/// vehículo o ya anulada no ampara ningún traspaso.
/// </remarks>
public class CartaDeVentaTests
{
    /// <summary>
    /// La licencia la pone el arranque de la API, que en las pruebas no corre. Sin esto,
    /// QuestPDF se niega a generar el documento.
    /// </summary>
    static CartaDeVentaTests() =>
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

    private const string CadenaLocal =
        "Host=localhost;Port=5434;Database=garaj;Username=garaj;Password=garaj-dev-secret";

    private static GarajDbContext Contexto(Guid taller, Guid usuario)
    {
        var cadena = Environment.GetEnvironmentVariable("ConnectionStrings__Default") ?? CadenaLocal;

        var contexto = new TenantContext();
        contexto.Initialize(taller, usuario, AppRoles.Owner, [], null);

        var options = new DbContextOptionsBuilder<GarajDbContext>()
            .UseNpgsql(cadena)
            .AddInterceptors(new AuditableEntityInterceptor(contexto, new DateTimeProvider()))
            .UseSnakeCaseNamingConvention()
            .Options;

        return new GarajDbContext(options, contexto);
    }

    /// <summary>
    /// Las dependencias que esta ruta no toca van en null a propósito. El taller de la prueba
    /// no tiene logo, así que tampoco se le pide ninguno al almacenamiento.
    /// </summary>
    private static SaleService Servicio(GarajDbContext db)
    {
        var reloj = new DateTimeProvider();

        return new SaleService(
            db, db.TenantContext, reloj,
            configuration: null!, tenants: null!,
            stock: new StockService(db, db.TenantContext, reloj),
            documentos: null!, logger: null!);
    }

    /// <summary>Un taller que vende motos, con una vendida y su comprador.</summary>
    private static async Task<(Guid Taller, Guid Venta)> EscenarioAsync(
        bool vendeVehiculos = true, bool conVehiculo = true, bool anulada = false)
    {
        var taller = Guid.NewGuid();
        var sucursal = Guid.NewGuid();
        var cliente = Guid.NewGuid();
        var moto = Guid.NewGuid();
        var venta = Guid.NewGuid();

        await using var db = Contexto(taller, Guid.NewGuid());

        db.Tenants.Add(new Tenant
        {
            Id = taller,
            Name = $"Prueba {taller:N}"[..20],
            LegalName = "COMERCIAL DE PRUEBA S DE RL",
            TaxId = "05019021319770",
            Address = "SPS, Honduras",
            Currency = "HNL",
            DefaultPhoneCountryCode = "504",
            WorksWith = WorkshopKind.Vehicles,
            VehicleSalesEnabled = vendeVehiculos,
        });

        db.Branches.Add(new Branch
        {
            Id = sucursal, TenantId = taller, Name = "Central", Code = "CEN"
        });

        db.Customers.Add(new Customer
        {
            Id = cliente,
            TenantId = taller,
            FullName = "Javier Andrés Rápalo García",
            Phone = "50433092858",
            DocumentId = "0501-2000-06472",
            TaxId = "05012000064724",
            Address = "San Pedro Sula",
        });

        db.Vehicles.Add(new Vehicle
        {
            Id = moto,
            TenantId = taller,
            CustomerId = cliente,
            Type = VehicleType.Motorcycle,
            Brand = "Italika",
            Model = "Bit",
            Year = 2026,
            Color = "Blanca",
            Vin = $"LLCLTJVC5TCK{Random.Shared.Next(10000, 99999)}",
            EngineNumber = "LC157QMJT4040019",
            Displacement = "150CC",
        });

        db.Sales.Add(new Sale
        {
            Id = venta,
            TenantId = taller,
            BranchId = sucursal,
            CustomerId = cliente,
            VehicleId = conVehiculo ? moto : null,
            Number = $"V-{Random.Shared.Next(100000, 999999)}",
            SaleDate = DateTimeOffset.UtcNow,
            PaymentMethod = PaymentMethod.Transfer,
            Subtotal = 23_000m,
            Total = 23_000m,
            Notes = "Motocicleta tipo automática",
            IsVoided = anulada,
            VoidReason = anulada ? "Se arrepintió" : null,
        });

        await db.SaveChangesAsync();

        return (taller, venta);
    }

    [RequiereBaseLocal]
    public async Task La_carta_sale_con_la_moto_y_su_comprador()
    {
        var (taller, venta) = await EscenarioAsync();

        await using var db = Contexto(taller, Guid.NewGuid());

        var pdf = await Servicio(db).LetterPdfAsync(venta);

        Assert.NotEmpty(pdf);
        Assert.Equal("%PDF"u8.ToArray(), pdf[..4]);
    }

    /// <summary>
    /// Para el taller que solo repara, esta ruta no existe. 404 y no 403: el que no vende
    /// vehículos no tiene por qué enterarse de que hay una carta de venta.
    /// </summary>
    [RequiereBaseLocal]
    public async Task El_taller_que_no_vende_vehiculos_no_tiene_carta()
    {
        var (taller, venta) = await EscenarioAsync(vendeVehiculos: false);

        await using var db = Contexto(taller, Guid.NewGuid());

        await Assert.ThrowsAsync<NotFoundException>(() => Servicio(db).LetterPdfAsync(venta));
    }

    [RequiereBaseLocal]
    public async Task Una_venta_sin_vehiculo_no_tiene_nada_que_traspasar()
    {
        var (taller, venta) = await EscenarioAsync(conVehiculo: false);

        await using var db = Contexto(taller, Guid.NewGuid());

        await Assert.ThrowsAsync<AppException>(() => Servicio(db).LetterPdfAsync(venta));
    }

    [RequiereBaseLocal]
    public async Task La_venta_anulada_no_deja_carta()
    {
        var (taller, venta) = await EscenarioAsync(anulada: true);

        await using var db = Contexto(taller, Guid.NewGuid());

        await Assert.ThrowsAsync<AppException>(() => Servicio(db).LetterPdfAsync(venta));
    }
}
