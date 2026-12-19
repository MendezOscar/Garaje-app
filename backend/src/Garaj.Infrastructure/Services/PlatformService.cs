using System.Runtime.CompilerServices;
using Garaj.Application.Abstractions;
using Garaj.Application.Common;
using Garaj.Application.Platform;
using Garaj.Domain.Common;
using Garaj.Domain.Entities;
using Garaj.Domain.Enums;
using Garaj.Domain.Rules;
using Garaj.Infrastructure.Assistant;
using Garaj.Infrastructure.Identity;
using Garaj.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Garaj.Infrastructure.Services;

/// <summary>
/// Nuestro lado del negocio: dar de alta talleres y cobrarles la mensualidad.
/// </summary>
/// <remarks>
/// Todo lo que hay aquí toca <c>Tenant</c> y <c>SubscriptionPayment</c>, y nada más. No es una
/// coincidencia: el usuario de plataforma no tiene taller, así que el global query filter le
/// devuelve cero filas de órdenes, clientes e inventario aunque alguien escribiera la consulta.
/// La llave maestra abre la puerta del cobro, no la del taller.
/// </remarks>
public class PlatformService(
    GarajDbContext db,
    ITenantContext tenantContext,
    IDateTimeProvider clock,
    TenantProvisioner provisioner,
    UserManager<AppUser> userManager,
    IOptions<AssistantOptions> assistantOptions,
    ILogger<PlatformService> logger) : IPlatformService
{
    public async Task<IReadOnlyList<PlatformTenantDto>> ListAsync(CancellationToken ct = default)
    {
        AccessScope.From(tenantContext).EnsurePlatform();

        var tenants = await db.Tenants.AsNoTracking().ToListAsync(ct);

        var branchCounts = await db.Branches
            .IgnoreQueryFilters()
            .GroupBy(b => b.TenantId)
            .Select(g => new { TenantId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count, ct);

        // Los técnicos activos de cada taller, de un solo viaje: es la lista completa de
        // talleres y una consulta por fila serían veinte viajes para pintar una columna.
        var technicianCounts = await db.Users
            .IgnoreQueryFilters()
            .Where(u => u.IsActive)
            .Join(db.UserRoles.IgnoreQueryFilters(), u => u.Id, ur => ur.UserId, (u, ur) => new { u.TenantId, ur.RoleId })
            .Join(
                db.Roles.IgnoreQueryFilters().Where(r => r.Name == AppRoles.Technician),
                x => x.RoleId,
                r => r.Id,
                (x, r) => x.TenantId)
            .GroupBy(tenantId => tenantId)
            .Select(g => new { TenantId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count, ct);

        var lastPayments = await db.SubscriptionPayments
            .GroupBy(p => p.TenantId)
            .Select(g => new { TenantId = g.Key, PaidOn = g.Max(p => p.PaidOn) })
            .ToDictionaryAsync(x => x.TenantId, x => x.PaidOn, ct);

        var today = clock.Today();
        var gastoDelMes = await GastoDelAsistenteAsync(ct);

        return tenants
            .Select(t => Map(
                t,
                branchCounts.GetValueOrDefault(t.Id),
                technicianCounts.GetValueOrDefault(t.Id),
                lastPayments.TryGetValue(t.Id, out var paidOn) ? paidOn : null,
                today,
                gastoDelMes.GetValueOrDefault(t.Id)))
            // Lo que vence primero, arriba: es la lista de a quién hay que cobrarle.
            .OrderBy(t => t.PaidThrough ?? DateOnly.MaxValue)
            .ThenBy(t => t.Name)
            .ToList();
    }

    /// <summary>
    /// Lo cobrado en un mes: la suma de los pagos de mensualidad que entraron y no se
    /// anularon. Se cuenta por el día en que el taller pagó, no por el día en que se registró,
    /// que es lo que hace que el número cuadre con el banco.
    /// </summary>
    public async Task<CollectedDto> CollectedAsync(
        int? year = null, int? month = null, CancellationToken ct = default)
    {
        AccessScope.From(tenantContext).EnsurePlatform();

        var hoy = clock.Today();
        var anio = year ?? hoy.Year;
        var mes = month ?? hoy.Month;

        if (anio is < 2000 or > 2999) throw new AppException("Año fuera de rango.");
        if (mes is < 1 or > 12) throw new AppException("Mes fuera de rango.");

        var desde = new DateOnly(anio, mes, 1);
        var hasta = desde.AddMonths(1);

        var pagos = await db.SubscriptionPayments
            .AsNoTracking()
            .Where(p => !p.IsVoided && p.PaidOn >= desde && p.PaidOn < hasta)
            .Select(p => p.Amount)
            .ToListAsync(ct);

        return new CollectedDto(anio, mes, pagos.Sum(), pagos.Count);
    }

    /// <summary>
    /// El uso de cada taller: si entran, si trabajan adentro y qué partes no tocan.
    /// </summary>
    /// <remarks>
    /// Una consulta agrupada por tabla y no una por taller: con veinte talleres y diez
    /// métricas serían doscientos viajes para pintar una pantalla. Todas saltan el filtro por
    /// tenant porque es la plataforma mirando a sus clientes, como el resto de esta sección.
    /// </remarks>
    public async Task<IReadOnlyList<PlatformUsageDto>> UsageAsync(
        int days = 30, CancellationToken ct = default)
    {
        AccessScope.From(tenantContext).EnsurePlatform();

        // Entre una semana y un año: fuera de ahí el número no dice nada y la consulta sí
        // cuesta.
        var ventana = Math.Clamp(days, 7, 365);
        var desde = clock.UtcNow.AddDays(-ventana);

        var tenants = await db.Tenants.IgnoreQueryFilters().AsNoTracking().ToListAsync(ct);

        var tecnicos = await db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(u => u.IsActive)
            .Join(db.UserRoles.IgnoreQueryFilters(), u => u.Id, ur => ur.UserId,
                (u, ur) => new { u.TenantId, ur.RoleId })
            .Join(
                db.Roles.IgnoreQueryFilters().Where(r => r.Name == AppRoles.Technician),
                x => x.RoleId, r => r.Id, (x, r) => x.TenantId)
            .GroupBy(id => id)
            .Select(g => new { TenantId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count, ct);

        var gente = await db.Users.IgnoreQueryFilters().AsNoTracking()
            .GroupBy(u => u.TenantId)
            .Select(g => new
            {
                TenantId = g.Key,
                Activos = g.Count(u => u.IsActive),
                DeBaja = g.Count(u => !u.IsActive),
                Entraron = g.Count(u => u.LastLoginAt >= desde),
                Ultimo = g.Max(u => u.LastLoginAt)
            })
            .ToDictionaryAsync(x => x.TenantId, x => x, ct);

        var ordenes = await db.WorkOrders.IgnoreQueryFilters().AsNoTracking()
            .GroupBy(w => w.TenantId)
            .Select(g => new
            {
                TenantId = g.Key,
                Siempre = g.Count(),
                Ventana = g.Count(w => w.OpenedAt >= desde),
                Ultima = (DateTimeOffset?)g.Max(w => w.OpenedAt)
            })
            .ToDictionaryAsync(x => x.TenantId, x => x, ct);

        // Las anuladas no cuentan: una factura anulada no es trabajo, es una corrección.
        var ventas = await db.Sales.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.SaleDate >= desde && s.VoidedAt == null)
            .GroupBy(s => s.TenantId)
            .Select(g => new { TenantId = g.Key, Cuantas = g.Count(), Monto = g.Sum(s => s.Total) })
            .ToDictionaryAsync(x => x.TenantId, x => x, ct);

        var cotizaciones = await ContarAsync(db.Quotes, q => q.CreatedAt >= desde, ct);
        var fotos = await ContarAsync(db.MediaAttachments, m => m.CreatedAt >= desde, ct);
        var escaneos = await ContarAsync(db.VehicleScans, e => e.ScannedAt >= desde, ct);
        var asistente = await ContarAsync(db.AssistantCalls, a => a.CreatedAt >= desde, ct);
        var citas = await ContarAsync(db.Appointments, c => c.CreatedAt >= desde, ct);
        var motos = await ContarAsync(db.MotorcycleAssemblies, m => m.CreatedAt >= desde, ct);

        return tenants
            .Select(t =>
            {
                var suGente = gente.GetValueOrDefault(t.Id);
                var susOrdenes = ordenes.GetValueOrDefault(t.Id);
                var susVentas = ventas.GetValueOrDefault(t.Id);

                return new PlatformUsageDto(
                    t.Id,
                    t.Name,
                    t.IsActive,
                    t.Plan,
                    suGente?.Activos ?? 0,
                    suGente?.DeBaja ?? 0,
                    tecnicos.GetValueOrDefault(t.Id),
                    suGente?.Entraron ?? 0,
                    suGente?.Ultimo,
                    susOrdenes?.Ventana ?? 0,
                    susOrdenes?.Siempre ?? 0,
                    susOrdenes?.Ultima,
                    susVentas?.Cuantas ?? 0,
                    susVentas?.Monto ?? 0m,
                    cotizaciones.GetValueOrDefault(t.Id),
                    fotos.GetValueOrDefault(t.Id),
                    escaneos.GetValueOrDefault(t.Id),
                    asistente.GetValueOrDefault(t.Id),
                    citas.GetValueOrDefault(t.Id),
                    motos.GetValueOrDefault(t.Id),
                    t.Phone);
            })
            // El que menos se mueve, arriba: es la lista de a quién hay que llamar.
            .OrderBy(t => t.WorkOrders)
            .ThenBy(t => t.Name)
            .ToList();
    }

    /// <summary>Cuántas filas de una tabla cayeron en la ventana, por taller.</summary>
    private static async Task<Dictionary<Guid, int>> ContarAsync<T>(
        IQueryable<T> tabla, System.Linq.Expressions.Expression<Func<T, bool>> dentro,
        CancellationToken ct)
        where T : TenantEntity
        => await tabla
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(dentro)
            .GroupBy(x => x.TenantId)
            .Select(g => new { TenantId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count, ct);

    public async Task<PlatformTenantDetailDto> GetAsync(Guid tenantId, CancellationToken ct = default)
    {
        AccessScope.From(tenantContext).EnsurePlatform();
        return await BuildDetailAsync(await FindAsync(tenantId, ct), ct);
    }

    public async Task<CreatedTenantDto> CreateTenantAsync(
        CreateTenantRequest request, CancellationToken ct = default)
    {
        var scope = AccessScope.From(tenantContext);
        scope.EnsurePlatform();

        TenantProvisioner.Result result;

        try
        {
            // El mismo camino que el comando de consola, no una copia: dar de alta un taller es
            // la operación más difícil de deshacer del sistema y no debe tener dos versiones.
            result = await provisioner.RunAsync(
                new TenantProvisioner.Request(
                    request.Name,
                    request.OwnerEmail,
                    request.OwnerName,
                    request.BranchName,
                    request.BranchCode,
                    request.City,
                    request.Address,
                    request.LegalName,
                    request.TaxId,
                    request.Phone,
                    request.Email,
                    // Si viene vacía, el provisioner genera una y la devuelve, como siempre.
                    Password: request.Password,
                    Plan: request.Plan,
                    MonthlyFee: request.MonthlyFee,
                    PaidThrough: request.PaidThrough,
                    GraceDays: request.GraceDays,
                    WorksWith: request.WorksWith),
                ct);
        }
        finally
        {
            // El provisioner deja el contexto apuntando al taller recién creado y con el filtro
            // desactivado —lo necesita para verse a sí mismo—. Restaurarlo evita que lo que
            // quede de la petición escriba o lea como si fuéramos ese taller.
            tenantContext.Initialize(null, scope.UserId, scope.Role, [], null);
            tenantContext.BypassTenantFilter = false;
        }

        return new CreatedTenantDto(result.TenantId, result.BranchId, result.OwnerEmail, result.Password);
    }

    /// <summary>
    /// Los usuarios de un taller. Se filtra por el id de la ruta y no por el contexto:
    /// <see cref="AppUser"/> no lleva filtro de taller —el correo es único en todo el
    /// sistema—, y el contexto de quien pregunta es el de la plataforma, no el del taller.
    /// </summary>
    public async Task<IReadOnlyList<PlatformUserDto>> UsersAsync(
        Guid tenantId, CancellationToken ct = default)
    {
        AccessScope.From(tenantContext).EnsurePlatform();

        await FindAsync(tenantId, ct);

        var usuarios = await db.Users.AsNoTracking()
            .Where(u => u.TenantId == tenantId)
            .OrderBy(u => u.FullName)
            .ToListAsync(ct);

        var ids = usuarios.Select(u => u.Id).ToList();

        var roles = await (
            from ur in db.UserRoles
            join r in db.Roles on ur.RoleId equals r.Id
            where ids.Contains(ur.UserId)
            select new { ur.UserId, r.Name }).ToListAsync(ct);

        var porUsuario = roles
            .GroupBy(x => x.UserId)
            .ToDictionary(g => g.Key, g => g.First().Name ?? "");

        var ahora = clock.UtcNow;

        return usuarios
            .Select(u => new PlatformUserDto(
                u.Id,
                u.Email ?? "",
                u.FullName,
                porUsuario.GetValueOrDefault(u.Id, "—"),
                u.IsActive,
                u.LastLoginAt,
                u.LockoutEnd is { } fin && fin > ahora))
            .ToList();
    }

    public async Task<ResetUserPasswordResultDto> ResetUserPasswordAsync(
        Guid tenantId, Guid userId, ResetUserPasswordRequest request,
        CancellationToken ct = default)
    {
        var scope = AccessScope.From(tenantContext);
        scope.EnsurePlatform();

        await FindAsync(tenantId, ct);

        // Por el id de la ruta **y** por el del taller: así un id de otro taller no abre la
        // puerta de ese otro taller desde la ficha de este.
        var user = await db.Users.FirstOrDefaultAsync(
            u => u.Id == userId && u.TenantId == tenantId, ct)
            ?? throw new NotFoundException("Ese usuario no es de este taller.");

        var password = Trim(request.Password) ?? TenantProvisioner.GeneratePassword();

        await userManager.RemovePasswordAsync(user);
        var resultado = await userManager.AddPasswordAsync(user, password);

        if (!resultado.Succeeded)
            throw new AppException(string.Join(" ", resultado.Errors.Select(e => e.Description)));

        // Quien llama porque «no puede entrar» muchas veces está además bloqueado por los
        // intentos. Cambiarle la contraseña y dejarlo bloqueado no resolvería la llamada.
        await userManager.ResetAccessFailedCountAsync(user);
        await userManager.SetLockoutEndDateAsync(user, null);

        // Y se le cierran las sesiones abiertas: si la contraseña se cambió porque se filtró,
        // dejar vivo un refresh token deja la puerta abierta igual.
        var ahora = clock.UtcNow;
        await db.RefreshTokens
            .Where(t => t.UserId == user.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, ahora), ct);

        // Queda escrito quién lo hizo: es la acción más delicada de la plataforma, porque
        // entrega el acceso a los datos de un taller. La contraseña no se escribe nunca.
        logger.LogWarning(
            "La plataforma le cambió la contraseña a {Email} del taller {TenantId}",
            user.Email, tenantId);

        return new ResetUserPasswordResultDto(user.Email ?? "", password);
    }

    public async Task<CreatedTenantDto> CreateOwnerAsync(
        Guid tenantId, CreateOwnerRequest request, CancellationToken ct = default)
    {
        AccessScope.From(tenantContext).EnsurePlatform();

        var tenant = await FindAsync(tenantId, ct);

        var email = (request.Email ?? "").Trim().ToLowerInvariant();
        var nombre = (request.FullName ?? "").Trim();

        if (email.Length == 0 || nombre.Length == 0)
            throw new AppException("Hacen falta el correo y el nombre del Dueño.");

        if (await userManager.FindByEmailAsync(email) is not null)
            throw new ConflictException($"El correo {email} ya tiene usuario.");

        var owner = new AppUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = nombre,
            TenantId = tenant.Id,
            CreatedAt = clock.UtcNow
        };

        var password = string.IsNullOrWhiteSpace(request.Password)
            ? TenantProvisioner.GeneratePassword()
            : request.Password;

        var created = await userManager.CreateAsync(owner, password);
        if (!created.Succeeded)
            throw new AppException(
                $"No se pudo crear el Dueño: {string.Join("; ", created.Errors.Select(e => e.Description))}");

        await userManager.AddToRoleAsync(owner, AppRoles.Owner);

        // El Dueño no se asigna a sucursales: las ve todas por rol.
        return new CreatedTenantDto(tenant.Id, Guid.Empty, email, password);
    }

    public async Task<PlatformTenantDetailDto> RegisterPaymentAsync(
        Guid tenantId, RegisterPaymentRequest request, CancellationToken ct = default)
    {
        AccessScope.From(tenantContext).EnsurePlatform();

        if (request.Amount <= 0)
            throw new AppException("El monto del pago debe ser mayor que cero.");

        var tenant = await FindAsync(tenantId, ct);
        var today = clock.Today();
        var paidOn = request.PaidOn ?? today;

        // El número de depósito identifica el pago en el banco: si ya está registrado, es el
        // mismo dinero. Sin esto, el doble clic —o el reintento cuando se cae el internet—
        // corre la fecha dos meses y quema dos números del CAI.
        var referencia = Trim(request.Reference);

        if (referencia is not null && await db.SubscriptionPayments
                .AnyAsync(p => p.TenantId == tenant.Id && p.Reference == referencia && !p.IsVoided, ct))
        {
            throw new ConflictException(
                $"El pago con referencia «{referencia}» ya está registrado para este taller.");
        }
        var months = Math.Clamp(request.Months, 1, 24);

        // Se corre desde donde estaba, no desde hoy: quien paga con una semana de atraso no
        // pierde esa semana. Si arrastra varios meses, la fecha resultante sigue en el pasado
        // —y el taller sigue bloqueado—, que es exactamente lo que corresponde.
        var desde = tenant.PaidThrough ?? paidOn;
        var coversThrough = desde.AddMonths(months);

        var payment = new SubscriptionPayment
        {
            TenantId = tenant.Id,
            PaidOn = paidOn,
            Amount = request.Amount,
            Currency = tenant.Currency,
            Method = Trim(request.Method),
            Reference = referencia,
            CoversThrough = coversThrough,
            // Desde dónde se corrió: es lo que deja deshacerlo sin adivinar.
            PreviousPaidThrough = tenant.PaidThrough,
            Note = Trim(request.Note),
            RegisteredByUserId = tenantContext.UserId
        };

        db.SubscriptionPayments.Add(payment);

        if (request.Invoice)
            await EmitirAsync(tenant, payment, request, paidOn, ct);

        tenant.PaidThrough = coversThrough;

        // El acuerdo era para llegar hasta el pago. Ya llegó.
        tenant.UnblockedThrough = null;
        tenant.UnblockNote = null;

        await db.SaveChangesAsync(ct);

        return await BuildDetailAsync(tenant, ct);
    }

    public async Task<PlatformTenantDetailDto> GrantCourtesyAsync(
        Guid tenantId, GrantCourtesyRequest request, CancellationToken ct = default)
    {
        AccessScope.From(tenantContext).EnsurePlatform();

        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new AppException("Diga por qué se le regalan los meses.");

        var tenant = await FindAsync(tenantId, ct);
        var today = clock.Today();
        var months = Math.Clamp(request.Months, 1, 12);

        // Se corre desde donde estaba, igual que un pago: lo regalado le abona a lo que debe y
        // no le da meses por delante que no le tocan. El que debe tres meses y recibe uno sigue
        // vencido —y eso es correcto—; para que trabaje mientras tanto está el acuerdo de pago.
        var desde = tenant.PaidThrough ?? today;
        var coversThrough = desde.AddMonths(months);

        // Se guarda como un movimiento más del historial, en cero y marcado. Sin esto, «¿hasta
        // cuándo está cubierto y por qué?» no se podría contestar dentro de dos meses.
        db.SubscriptionPayments.Add(new SubscriptionPayment
        {
            TenantId = tenant.Id,
            PaidOn = today,
            Amount = 0,
            Currency = tenant.Currency,
            Method = "Cortesía",
            CoversThrough = coversThrough,
            PreviousPaidThrough = tenant.PaidThrough,
            IsCourtesy = true,
            Note = request.Reason.Trim(),
            RegisteredByUserId = tenantContext.UserId
        });

        tenant.PaidThrough = coversThrough;

        // El acuerdo se quita solo si la cortesía alcanzó para ponerlo al día. Si sigue
        // vencido, quitárselo sería cortarle el sistema con el mismo gesto con que se le ayuda.
        if (coversThrough >= today)
        {
            tenant.UnblockedThrough = null;
            tenant.UnblockNote = null;
        }

        await db.SaveChangesAsync(ct);

        return await BuildDetailAsync(tenant, ct);
    }

    public async Task<PlatformTenantDto> SetAgreementAsync(
        Guid tenantId, PaymentAgreementRequest request, CancellationToken ct = default)
    {
        AccessScope.From(tenantContext).EnsurePlatform();

        var today = clock.Today();

        if (request.UnblockedThrough < today)
            throw new AppException("El acuerdo de pago tiene que ser hasta hoy o más adelante.");

        var tenant = await FindAsync(tenantId, ct);
        tenant.UnblockedThrough = request.UnblockedThrough;
        tenant.UnblockNote = Trim(request.Note);

        await db.SaveChangesAsync(ct);

        return await MapAsync(tenant, ct);
    }

    public async Task<PlatformTenantDto> ClearAgreementAsync(Guid tenantId, CancellationToken ct = default)
    {
        AccessScope.From(tenantContext).EnsurePlatform();

        var tenant = await FindAsync(tenantId, ct);
        tenant.UnblockedThrough = null;
        tenant.UnblockNote = null;

        await db.SaveChangesAsync(ct);

        return await MapAsync(tenant, ct);
    }

    public async Task<PlatformTenantDto> UpdateTenantAsync(
        Guid tenantId, UpdateTenantRequest request, CancellationToken ct = default)
    {
        AccessScope.From(tenantContext).EnsurePlatform();

        if (string.IsNullOrWhiteSpace(request.Name))
            throw new AppException("El taller necesita un nombre.");

        var tenant = await FindAsync(tenantId, ct);

        tenant.Name = request.Name.Trim();
        tenant.LegalName = Trim(request.LegalName);
        tenant.TaxId = Trim(request.TaxId);
        tenant.Phone = Trim(request.Phone);
        tenant.Email = Trim(request.Email);
        tenant.Address = Trim(request.Address);

        await db.SaveChangesAsync(ct);

        return await MapAsync(tenant, ct);
    }

    public async Task<PlatformTenantDto> UpdateSubscriptionAsync(
        Guid tenantId, UpdateSubscriptionRequest request, CancellationToken ct = default)
    {
        AccessScope.From(tenantContext).EnsurePlatform();

        var tenant = await FindAsync(tenantId, ct);

        // Cambiar de plan reescribe los topes con los de ese plan: es lo que se espera al
        // subir a alguien a Pro. Si el plan no se mueve, manda lo que venga en la petición,
        // que es como se le sube el tope al taller que paga por un técnico de más sin dejar
        // de ser Básico.
        var cambioDePlan = tenant.Plan != request.Plan;

        tenant.Plan = request.Plan;
        tenant.PlanName = Planes.NombreDe(request.Plan);
        tenant.TechnicianLimit = cambioDePlan ? Planes.TecnicosDe(request.Plan) : NormalizeLimit(request.TechnicianLimit);
        tenant.BranchLimit = cambioDePlan ? Planes.SucursalesDe(request.Plan) : NormalizeLimit(request.BranchLimit);
        tenant.DiagnosticsEnabled = cambioDePlan ? Planes.DiagnosticoDe(request.Plan) : request.DiagnosticsEnabled;

        // El asistente y sus créditos se reescriben solo al mover de plan. Mientras el panel
        // no tenga su interruptor, lo que ya tenga el taller manda: así un taller al que se
        // le apagó a mano no se le vuelve a encender por guardar otra cosa.
        if (cambioDePlan)
        {
            tenant.AssistantEnabled = Planes.AsistenteDe(request.Plan);
            tenant.AssistantCreditsPerMonth = Planes.CreditosDe(request.Plan).Mes;
            tenant.AssistantCreditsPerDay = Planes.CreditosDe(request.Plan).Dia;
            tenant.AssistantMonthlyCapHnl = Planes.TopeMensualDe(request.Plan);
        }
        else
        {
            tenant.AssistantEnabled = request.AssistantEnabled;
            tenant.AssistantCreditsPerMonth = Math.Clamp(request.AssistantCreditsPerMonth, 0, 20_000);
            tenant.AssistantCreditsPerDay = Math.Clamp(request.AssistantCreditsPerDay, 0, 2_000);
            tenant.AssistantMonthlyCapHnl = Math.Clamp(request.AssistantMonthlyCapHnl, 0m, 50_000m);
        }
        // Fuera del if del plan a propósito: el armado no nace de ningún plan, así que mover
        // al taller de Básico a Pro no se lo enciende, y volverlo a Básico no se lo apaga.
        tenant.AssemblyEnabled = request.AssemblyEnabled;

        // Por lo mismo: vender vehículos es del contrato del taller, no de su plan.
        tenant.VehicleSalesEnabled = request.VehicleSalesEnabled;

        tenant.MonthlyFee = request.MonthlyFee;
        tenant.PaidThrough = request.PaidThrough;
        tenant.GraceDays = NormalizeGraceDays(request.GraceDays);

        await db.SaveChangesAsync(ct);

        return await MapAsync(tenant, ct);
    }

    public async Task<PlatformTenantDto> SetWorksWithAsync(
        Guid tenantId, WorkshopKind worksWith, CancellationToken ct = default)
    {
        AccessScope.From(tenantContext).EnsurePlatform();

        var tenant = await FindAsync(tenantId, ct);

        if (tenant.WorksWith != worksWith)
        {
            tenant.WorksWith = worksWith;
            await db.SaveChangesAsync(ct);

            // Para sembrar las categorías hay que mirar las del taller, y el filtro por tenant
            // va por la identidad de la petición, que aquí es la nuestra.
            if (worksWith == WorkshopKind.Equipment)
            {
                var antes = tenantContext.TenantId;
                tenantContext.SetTenant(tenantId);

                try
                {
                    await EquipmentTypeSeeder.EnsureAsync(db, ct);
                }
                finally
                {
                    if (antes is { } propio) tenantContext.SetTenant(propio);
                }
            }
        }

        return await MapAsync(tenant, ct);
    }

    public async Task<PlatformTenantDto> SetActiveAsync(
        Guid tenantId, bool active, CancellationToken ct = default)
    {
        AccessScope.From(tenantContext).EnsurePlatform();

        var tenant = await FindAsync(tenantId, ct);
        tenant.IsActive = active;

        await db.SaveChangesAsync(ct);

        return await MapAsync(tenant, ct);
    }

    private async Task<Tenant> FindAsync(Guid tenantId, CancellationToken ct) =>
        await db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId, ct)
        ?? throw new NotFoundException("El taller no existe.");

    public async Task<PlatformTenantDetailDto> VoidPaymentAsync(
        Guid tenantId, Guid paymentId, VoidPaymentRequest request, CancellationToken ct = default)
    {
        AccessScope.From(tenantContext).EnsurePlatform();

        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new AppException("Diga por qué se anula el pago.");

        var tenant = await FindAsync(tenantId, ct);

        var pago = await db.SubscriptionPayments
            .FirstOrDefaultAsync(p => p.Id == paymentId && p.TenantId == tenantId, ct)
            ?? throw new NotFoundException("El pago no existe.");

        if (pago.IsVoided) throw new ConflictException("Ese pago ya está anulado.");

        pago.IsVoided = true;
        pago.VoidReason = request.Reason.Trim();
        pago.VoidedAt = clock.UtcNow;

        // El documento se va con él: cobrarle al taller por un pago que no existió es
        // exactamente lo que el SAR viene a preguntar.
        var factura = await db.SubscriptionInvoices
            .FirstOrDefaultAsync(f => f.SubscriptionPaymentId == pago.Id, ct);

        if (factura is not null && !factura.IsVoided)
        {
            factura.IsVoided = true;
            factura.VoidReason = $"Pago anulado: {pago.VoidReason}";
            factura.VoidedAt = clock.UtcNow;
        }

        // Devolver el vencimiento solo si este pago es el que lo dejó donde está. Con pagos
        // posteriores encima, restaurar la fecha vieja le quitaría al taller meses que sí
        // pagó; ahí se anula el pago y la fecha se corrige a mano, que es lo que hay.
        var hayPosteriores = await db.SubscriptionPayments
            .AnyAsync(p => p.TenantId == tenantId && !p.IsVoided && p.Id != pago.Id
                && p.CreatedAt > pago.CreatedAt, ct);

        // Y solo si sabemos desde dónde se corrió: en un pago viejo —de antes de que esto se
        // guardara— poner null diría «nunca pagó» y le cortaría el sistema al taller.
        if (!hayPosteriores
            && tenant.PaidThrough == pago.CoversThrough
            && pago.PreviousPaidThrough is { } anterior)
        {
            tenant.PaidThrough = anterior;
        }

        await db.SaveChangesAsync(ct);

        return await BuildDetailAsync(tenant, ct);
    }

    /// <summary>
    /// Arma el documento del pago: los conceptos, el impuesto y el número.
    /// </summary>
    /// <remarks>
    /// Va en la misma transacción que el pago a propósito. Un pago sin su documento se queda
    /// esperando a que alguien se acuerde, y un documento sin su pago es un número quemado.
    ///
    /// El monto que se recibió manda sobre todo lo demás: si no se escriben conceptos, se
    /// factura uno solo por lo que entró, con el impuesto sacado hacia atrás o hacia adelante
    /// según cómo cobremos. Así el documento siempre cuadra con el depósito del banco.
    /// </remarks>
    /// <summary>
    /// Le emite el documento a un pago que se registró sin él: el taller no lo pidió en su
    /// momento y después sí.
    /// </summary>
    /// <remarks>
    /// Un pago, un documento. Se niega si ese pago ya tiene el suyo —hay índice único, así
    /// que aunque el código se distrajera la base no lo dejaría— y se niega si el pago está
    /// anulado: emitirle un documento a un cobro que se deshizo es facturar lo que no entró.
    ///
    /// Consume un número igual que cualquier otra emisión. El importe y los meses salen del
    /// pago guardado, no de lo que mande quien pide: el documento tiene que decir lo que de
    /// verdad se cobró.
    /// </remarks>
    public async Task<PlatformTenantDetailDto> IssuePaymentInvoiceAsync(
        Guid tenantId, Guid paymentId, IssuePaymentInvoiceRequest request,
        CancellationToken ct = default)
    {
        AccessScope.From(tenantContext).EnsurePlatform();

        var tenant = await FindAsync(tenantId, ct);

        var payment = await db.SubscriptionPayments
            .FirstOrDefaultAsync(p => p.Id == paymentId && p.TenantId == tenantId, ct)
            ?? throw new NotFoundException("El pago no existe.");

        if (payment.IsVoided)
            throw new ConflictException(
                "Ese pago está anulado: no se le puede emitir documento.");

        // Sin dinero no hay nada que facturar: un documento por cero le declararía al SAR una
        // venta que no existió.
        if (payment.IsCourtesy)
            throw new ConflictException(
                "Los meses de cortesía no llevan documento: no entró dinero.");

        var yaTiene = await db.SubscriptionInvoices
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.SubscriptionPaymentId == paymentId, ct);

        if (yaTiene is not null)
            throw new ConflictException($"Ese pago ya tiene el documento {yaTiene.Number}.");

        // Cuántos meses cubrió, para que la línea diga lo mismo que habría dicho el día del
        // pago. Sin el dato de dónde venía, uno.
        var meses = payment.PreviousPaidThrough is { } antes
            ? Math.Max(1, (payment.CoversThrough.Year - antes.Year) * 12
                + payment.CoversThrough.Month - antes.Month)
            : 1;

        await EmitirAsync(
            tenant, payment, request.Fiscal, request.Lines, request.Note ?? payment.Note,
            payment.Amount, meses, payment.PaidOn, ct);

        await db.SaveChangesAsync(ct);

        return await BuildDetailAsync(tenant, ct);
    }

    private Task EmitirAsync(
        Tenant tenant, SubscriptionPayment payment, RegisterPaymentRequest request,
        DateOnly paidOn, CancellationToken ct)
        => EmitirAsync(
            tenant, payment, request.Fiscal, request.Lines, request.Note, request.Amount,
            request.Months, paidOn, ct);

    /// <summary>
    /// Arma el documento del pago y le toma su número. Recibe las piezas sueltas y no la
    /// petición del pago, porque también se emite después —desde la fila de un pago que se
    /// registró sin documento—, y ahí esa petición ya no existe.
    /// </summary>
    private async Task EmitirAsync(
        Tenant tenant, SubscriptionPayment payment, bool fiscal,
        IReadOnlyList<SaveInvoiceLineRequest>? pedidas, string? nota, decimal monto, int meses,
        DateOnly paidOn, CancellationToken ct)
    {
        var settings = await SettingsAsync(ct);

        // El ISV solo entra en la factura con CAI. El comprobante no desglosa impuesto: el
        // precio del servicio es neto y lo que no ampara una factura no lo lleva encima.
        var tasa = fiscal ? settings.DefaultTaxRate : 0m;
        var conImpuestoAdentro = settings.PricesIncludeTax;

        var lineas = (pedidas ?? []).Where(l => !string.IsNullOrWhiteSpace(l.Description)).ToList();

        // Sin conceptos escritos: una línea por la mensualidad. El monto registrado es el
        // precio, y si el documento lleva el ISV encima el total sale más alto que él.
        if (lineas.Count == 0)
        {
            var cuantos = Math.Clamp(meses, 1, 24);

            lineas =
            [
                new SaveInvoiceLineRequest(
                    cuantos == 1 ? "Mensualidad GarajApp" : $"Mensualidad GarajApp ({cuantos} meses)",
                    1, monto)
            ];
        }

        var suma = lineas.Sum(l => Math.Round(l.Quantity * l.UnitPrice, 2, MidpointRounding.AwayFromZero));
        var (total, impuesto) = Isv.Totales(suma, tasa, conImpuestoAdentro);

        var producto = await ProductoAsync(PlatformProducts.GarajApp, ct);

        var factura = new SubscriptionInvoice
        {
            TenantId = tenant.Id,
            // Qué servicio se cobró. El nombre se copia, como el del cliente: renombrar el
            // producto mañana no puede reescribir el documento de hoy.
            ProductId = producto?.Id,
            ProductName = producto?.Name ?? "GarajApp",
            SubscriptionPaymentId = payment.Id,
            IssuedOn = paidOn,
            // Copiados, no leídos por relación: el RTN que corrija el taller el mes que viene
            // no puede reescribir el documento de este mes.
            CustomerName = tenant.Name,
            CustomerLegalName = tenant.LegalName,
            CustomerTaxId = tenant.TaxId,
            Subtotal = suma,
            TaxRate = tasa,
            TaxTotal = impuesto,
            Total = total,
            PricesIncludedTax = conImpuestoAdentro,
            Currency = settings.Currency,
            Note = Trim(nota),
            IssuedByUserId = tenantContext.UserId
        };

        foreach (var linea in lineas)
        {
            factura.Lines.Add(new SubscriptionInvoiceLine
            {
                Description = linea.Description.Trim(),
                Quantity = linea.Quantity,
                UnitPrice = linea.UnitPrice,
                Total = Math.Round(linea.Quantity * linea.UnitPrice, 2, MidpointRounding.AwayFromZero)
            });
        }

        factura.Number = fiscal
            ? await NumeracionDePlataforma.AutorizadoAsync(db, factura, clock.UtcNow, ct)
            : await NumeracionDePlataforma.PropioAsync(db, settings, ct);

        db.SubscriptionInvoices.Add(factura);
    }

    /// <summary>
    /// El servicio que se está cobrando. Null si todavía no está en la tabla —una base vieja
    /// sin la migración—: la factura sale igual, con el nombre escrito, antes que no salir.
    /// </summary>
    private async Task<PlatformProduct?> ProductoAsync(Guid id, CancellationToken ct) =>
        await db.PlatformProducts.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);

    /// <summary>
    /// Nuestros datos de emisor. La fila nace sola la primera vez que se necesita: pedirle al
    /// instalador que la cree antes de poder cobrar es una trampa para el primer día.
    /// </summary>
    private async Task<PlatformSettings> SettingsAsync(CancellationToken ct)
    {
        var settings = await db.PlatformSettings.FirstOrDefaultAsync(ct);
        if (settings is not null) return settings;

        settings = new PlatformSettings();
        db.PlatformSettings.Add(settings);

        return settings;
    }

    private async Task<PlatformTenantDetailDto> BuildDetailAsync(Tenant tenant, CancellationToken ct)
    {
        // El documento se trae con el pago, de un solo viaje: la fila del historial enseña su
        // número y el botón para bajarlo, y sin esto haría falta una consulta por fila.
        var payments = await db.SubscriptionPayments
            .AsNoTracking()
            .Where(p => p.TenantId == tenant.Id)
            .OrderByDescending(p => p.PaidOn)
            .ThenByDescending(p => p.CreatedAt)
            .GroupJoin(
                db.SubscriptionInvoices.AsNoTracking(),
                p => p.Id,
                f => f.SubscriptionPaymentId,
                (p, facturas) => new { Pago = p, Factura = facturas.FirstOrDefault() })
            .Select(x => new SubscriptionPaymentDto(
                x.Pago.Id, x.Pago.PaidOn, x.Pago.Amount, x.Pago.Currency, x.Pago.Method,
                x.Pago.Reference, x.Pago.CoversThrough, x.Pago.Note, x.Pago.CreatedAt,
                x.Factura == null ? null : x.Factura.Id,
                x.Factura == null ? null : x.Factura.Number,
                x.Factura != null && x.Factura.FiscalCai != null,
                x.Factura != null && x.Factura.IsVoided,
                x.Pago.IsVoided, x.Pago.VoidReason, x.Pago.IsCourtesy))
            .ToListAsync(ct);

        return new PlatformTenantDetailDto(
            Map(
                tenant,
                await BranchCountAsync(tenant.Id, ct),
                await TechnicianCountAsync(tenant.Id, ct),
                // «Último pago» tiene que ser un pago: la cortesía corrió la fecha, pero nadie
                // pagó, y lo anulado tampoco cuenta.
                payments.FirstOrDefault(p => !p.IsVoided && !p.IsCourtesy)?.PaidOn,
                clock.Today()),
            payments);
    }

    private async Task<PlatformTenantDto> MapAsync(Tenant tenant, CancellationToken ct)
    {
        var lastPayment = await db.SubscriptionPayments
            .Where(p => p.TenantId == tenant.Id && !p.IsVoided && !p.IsCourtesy)
            .OrderByDescending(p => p.PaidOn)
            .Select(p => (DateOnly?)p.PaidOn)
            .FirstOrDefaultAsync(ct);

        return Map(
            tenant,
            await BranchCountAsync(tenant.Id, ct),
            await TechnicianCountAsync(tenant.Id, ct),
            lastPayment,
            clock.Today(),
            (await GastoDelAsistenteAsync(ct)).GetValueOrDefault(tenant.Id));
    }

    /// <summary>
    /// Lo que lleva gastado cada taller en el asistente este mes, en lempiras, de un solo
    /// viaje. Sin este número el tope de gasto es una columna que nadie puede revisar.
    /// </summary>
    /// <remarks>
    /// Salta el filtro por tenant porque es la plataforma mirando a todos sus clientes, que es
    /// lo que esta pantalla hace con cada columna que enseña. El cambio de dólares a lempiras
    /// va con el mismo número que usa la cuota.
    /// </remarks>
    private async Task<Dictionary<Guid, decimal>> GastoDelAsistenteAsync(CancellationToken ct)
    {
        var hoy = clock.Today();
        var desde = new DateTimeOffset(hoy.Year, hoy.Month, 1, 0, 0, 0, TimeSpan.FromHours(-6))
            .ToUniversalTime();

        var porTaller = await db.AssistantCalls
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(c => c.CreatedAt >= desde)
            .GroupBy(c => c.TenantId)
            .Select(g => new { TenantId = g.Key, Usd = g.Sum(c => c.CostUsd) })
            .ToListAsync(ct);

        var lempirasPorDolar = assistantOptions.Value.HnlPerUsd;

        return porTaller.ToDictionary(x => x.TenantId, x => Math.Round(x.Usd * lempirasPorDolar, 2));
    }

    private async Task<int> BranchCountAsync(Guid tenantId, CancellationToken ct) =>
        await db.Branches.IgnoreQueryFilters().CountAsync(b => b.TenantId == tenantId, ct);

    /// <summary>
    /// Técnicos activos del taller. Solo técnicos: el Dueño y los Encargados no cuentan contra
    /// el tope del plan, y el cliente con app tampoco —cobrar por eso sería cobrarle al taller
    /// por tener clientes—. El dado de baja deja de contar: el tope es de gente trabajando.
    /// </summary>
    private async Task<int> TechnicianCountAsync(Guid tenantId, CancellationToken ct) =>
        await db.Users.IgnoreQueryFilters()
            .Where(u => u.TenantId == tenantId && u.IsActive)
            .Join(db.UserRoles.IgnoreQueryFilters(), u => u.Id, ur => ur.UserId, (u, ur) => ur.RoleId)
            .Join(
                db.Roles.IgnoreQueryFilters().Where(r => r.Name == AppRoles.Technician),
                roleId => roleId,
                r => r.Id,
                (roleId, r) => roleId)
            .CountAsync(ct);

    private static PlatformTenantDto Map(
        Tenant tenant, int branchCount, int technicianCount, DateOnly? lastPaymentOn,
        DateOnly today, decimal assistantSpentHnl = 0m)
    {
        var status = SubscriptionRules.For(tenant, today);

        return new PlatformTenantDto(
            tenant.Id,
            tenant.Name,
            tenant.LegalName,
            tenant.Phone,
            tenant.Email,
            tenant.PlanName,
            tenant.MonthlyFee,
            tenant.Currency,
            tenant.PaidThrough,
            tenant.GraceDays,
            tenant.UnblockedThrough,
            tenant.UnblockNote,
            tenant.IsActive,
            status.State.ToString(),
            status.DaysLeft,
            status.ReadOnlyOn,
            lastPaymentOn,
            branchCount,
            technicianCount,
            tenant.CreatedAt,
            tenant.Plan,
            tenant.TechnicianLimit,
            tenant.BranchLimit,
            tenant.DiagnosticsEnabled,
            tenant.AssistantEnabled,
            tenant.AssistantCreditsPerMonth,
            tenant.AssistantCreditsPerDay,
            tenant.AssistantMonthlyCapHnl,
            assistantSpentHnl,
            tenant.WorksWith,
            tenant.TaxId,
            tenant.Address,
            tenant.AssemblyEnabled,
            tenant.VehicleSalesEnabled);
    }

    /// <summary>Sin tope los días de gracia se vuelven «gratis para siempre» por un cero de más.</summary>
    private static int NormalizeGraceDays(int days) => Math.Clamp(days, 0, 60);

    /// <summary>
    /// Un tope de cero o negativo dejaría al taller sin poder dar de alta un solo técnico, que
    /// no es lo que nadie quiere decir al escribirlo: eso se expresa con «sin tope» o con uno.
    /// </summary>
    private static int? NormalizeLimit(int? limit) => limit is null ? null : Math.Clamp(limit.Value, 1, 500);

    private static string? Trim(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
