using Garaj.Application.Abstractions;
using Garaj.Application.Auth;
using Garaj.Application.Common;
using Garaj.Application.Subscriptions;
using Garaj.Application.Tenants;
using Garaj.Domain.Rules;
using Garaj.Infrastructure.Identity;
using Garaj.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Garaj.Infrastructure.Auth;

public class AuthService(
    GarajDbContext db,
    UserManager<AppUser> userManager,
    JwtTokenGenerator tokenGenerator,
    IOptions<JwtOptions> jwtOptions,
    IDateTimeProvider clock,
    ITenantContext tenantContext,
    IHttpContextAccessorAdapter requestInfo,
    ILogger<AuthService> logger) : IAuthService
{
    private readonly JwtOptions _jwt = jwtOptions.Value;

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        // Con Trim: el teclado del teléfono mete un espacio al final al autocompletar, y el
        // normalizador de Identity solo pasa a mayúsculas. Un espacio invisible daba
        // «Credenciales inválidas» con la contraseña correcta.
        var normalizedEmail = userManager.NormalizeEmail(request.Email.Trim());

        // Sin filtro de tenant: en el login todavía no sabemos a qué taller pertenece el usuario.
        var user = await db.Users
            .FirstOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail, ct);

        // Diez fallos dejan la cuenta quieta quince minutos. Es lo único que frena a quien
        // prueba contraseñas desde muchas direcciones, donde el límite por IP no alcanza. El
        // precio: sabiendo el correo, un tercero puede dejar a alguien fuera ese rato; por eso
        // son quince minutos y no una hora, y por eso cambiarle la contraseña lo desbloquea.
        if (user is not null && await userManager.IsLockedOutAsync(user))
        {
            logger.LogWarning(
                "Login contra una cuenta bloqueada: {Email} desde {Ip}",
                normalizedEmail, requestInfo.RemoteIp ?? "IP desconocida");

            throw new UnauthorizedException(
                "Demasiados intentos fallidos. Espere unos minutos y vuelva a probar.");
        }

        // El mismo mensaje para usuario inexistente y contraseña incorrecta: no revelamos
        // qué emails están registrados.
        if (user is null || !await userManager.CheckPasswordAsync(user, request.Password))
        {
            if (user is not null)
            {
                // Las cuentas creadas antes de esto pueden tener el bloqueo apagado en su fila:
                // sin esta línea, el contador subiría y no bloquearía nunca.
                if (!await userManager.GetLockoutEnabledAsync(user))
                    await userManager.SetLockoutEnabledAsync(user, true);

                await userManager.AccessFailedAsync(user);
            }

            // Con el correo y la IP a propósito, y es la única excepción a no escribir datos
            // personales en el log: sin saber qué cuenta están probando, el registro no sirve
            // para nada. Alguien tanteando la contraseña de un dueño era, hasta ahora,
            // completamente invisible. La contraseña no se escribe en ningún caso.
            logger.LogWarning(
                "Login fallido para {Email} desde {Ip}",
                normalizedEmail, requestInfo.RemoteIp ?? "IP desconocida");

            throw new UnauthorizedException();
        }

        // Entró: el contador vuelve a cero para que diez fallos sueltos a lo largo de un mes
        // no acaben bloqueando a quien sí sabe su contraseña.
        if (await userManager.GetAccessFailedCountAsync(user) > 0)
            await userManager.ResetAccessFailedCountAsync(user);

        if (!user.IsActive)
            throw new UnauthorizedException("La cuenta está desactivada.");

        await EnsureTenantIsNotSuspendedAsync(user, ct);

        user.LastLoginAt = clock.UtcNow;

        return await IssueTokensAsync(user, ct);
    }

    public async Task<AuthResponse> RefreshAsync(string refreshToken, CancellationToken ct = default)
    {
        var hash = JwtTokenGenerator.HashToken(refreshToken);

        var stored = await db.RefreshTokens
            .FirstOrDefaultAsync(t => t.TokenHash == hash, ct)
            ?? throw new UnauthorizedException("Sesión inválida.");

        // Reutilización de un token ya rotado: alguien lo interceptó. Se cierran todas las
        // sesiones del usuario, no solo esta.
        if (stored.RevokedAt is not null)
        {
            await RevokeAllForUserAsync(stored.UserId, ct);
            throw new UnauthorizedException("Sesión comprometida. Vuelva a iniciar sesión.");
        }

        if (stored.ExpiresAt <= clock.UtcNow)
            throw new UnauthorizedException("La sesión expiró.");

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == stored.UserId, ct);
        if (user is null || !user.IsActive)
            throw new UnauthorizedException();

        // También al refrescar: si no, un taller suspendido seguiría trabajando hasta 30 días
        // con la sesión que ya tenía abierta.
        await EnsureTenantIsNotSuspendedAsync(user, ct);

        var response = await IssueTokensAsync(user, ct, rotatedFrom: stored);
        return response;
    }

    public async Task LogoutAsync(string refreshToken, CancellationToken ct = default)
    {
        var hash = JwtTokenGenerator.HashToken(refreshToken);
        var stored = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);

        // Un logout con un token desconocido no es un error para el cliente: la sesión ya no sirve.
        if (stored is null || stored.RevokedAt is not null) return;

        stored.RevokedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task<CurrentUserDto> GetCurrentUserAsync(Guid userId, CancellationToken ct = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new NotFoundException("El usuario no existe.");

        return await BuildCurrentUserAsync(user, ct);
    }

    private async Task<AuthResponse> IssueTokensAsync(
        AppUser user, CancellationToken ct, RefreshToken? rotatedFrom = null)
    {
        var role = (await userManager.GetRolesAsync(user)).FirstOrDefault()
            ?? throw new ForbiddenException("El usuario no tiene un perfil asignado.");

        var branchIds = await db.UserBranches
            .IgnoreQueryFilters()
            .Where(ub => ub.UserId == user.Id)
            .Select(ub => ub.BranchId)
            .ToListAsync(ct);

        var (accessToken, expiresAt) = tokenGenerator.CreateAccessToken(user, role, branchIds);
        var (refreshToken, refreshHash) = tokenGenerator.CreateRefreshToken();

        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = refreshHash,
            CreatedAt = clock.UtcNow,
            ExpiresAt = clock.UtcNow.AddDays(_jwt.RefreshTokenDays),
            CreatedByIp = requestInfo.RemoteIp,
            DeviceInfo = requestInfo.UserAgent
        });

        if (rotatedFrom is not null)
        {
            rotatedFrom.RevokedAt = clock.UtcNow;
            rotatedFrom.ReplacedByTokenHash = refreshHash;
        }

        await db.SaveChangesAsync(ct);

        return new AuthResponse(accessToken, refreshToken, expiresAt, await BuildCurrentUserAsync(user, ct));
    }

    /// <summary>
    /// Un taller suspendido no entra, aunque la contraseña sea correcta. Es distinto del
    /// vencimiento, que solo deja el sistema en modo consulta: esto es el corte decidido a mano.
    /// </summary>
    private async Task EnsureTenantIsNotSuspendedAsync(AppUser user, CancellationToken ct)
    {
        // El usuario de plataforma no pertenece a ningún taller: no hay nada que comprobar.
        if (user.TenantId == Guid.Empty) return;

        var activo = await db.Tenants
            .IgnoreQueryFilters()
            .Where(t => t.Id == user.TenantId)
            .Select(t => t.IsActive)
            .FirstOrDefaultAsync(ct);

        if (!activo)
            throw new UnauthorizedException(
                "El servicio de este taller está suspendido. Comuníquese con GarajApp.");
    }

    /// <summary>Frase que hay que escribir para borrar la cuenta. En español, como la pantalla.</summary>
    private const string DeleteConfirmation = "ELIMINAR";

    public async Task DeleteMyAccountAsync(DeleteAccountRequest request, CancellationToken ct = default)
    {
        var scope = AccessScope.From(tenantContext);

        if (!string.Equals(request.Confirm?.Trim(), DeleteConfirmation, StringComparison.OrdinalIgnoreCase))
            throw new AppException("Escriba ELIMINAR para confirmar que quiere borrar su cuenta.");

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == scope.UserId, ct)
            ?? throw new NotFoundException("El usuario no existe.");

        await EnsureNoEsElUltimoDuenoAsync(user, ct);

        // La ficha del cliente **no** se borra: es del taller, tiene sus vehículos, sus órdenes
        // y sus facturas, y la ley obliga a conservarlas. Lo que se borra es el acceso, y así
        // el taller puede volver a dárselo si el cliente cambia de opinión.
        if (user.CustomerId is { } customerId)
        {
            var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == customerId, ct);
            if (customer is not null) customer.AppUserId = null;
        }

        // Los teléfonos registrados para avisos y las sucursales asignadas dejan de tener sentido.
        db.DeviceTokens.RemoveRange(await db.DeviceTokens.Where(d => d.UserId == user.Id).ToListAsync(ct));
        db.UserBranches.RemoveRange(await db.UserBranches.Where(b => b.UserId == user.Id).ToListAsync(ct));

        // La fila del usuario se conserva anonimizada y no se borra: su nombre está en órdenes,
        // movimientos de bodega y facturas emitidas. Borrarla dejaría el histórico del taller
        // sin responsable —y en el caso de las facturas, sin quien las emitió—. Lo que se va es
        // lo personal: nombre, correo, teléfono y la contraseña.
        var anonimo = $"eliminado-{user.Id:N}@garajapp.local";

        user.FullName = "Cuenta eliminada";
        user.Email = anonimo;
        user.NormalizedEmail = userManager.NormalizeEmail(anonimo);
        user.UserName = anonimo;
        user.NormalizedUserName = userManager.NormalizeName(anonimo);
        user.PhoneNumber = null;
        user.PasswordHash = null;
        user.CustomerId = null;
        user.IsActive = false;
        user.SecurityStamp = Guid.NewGuid().ToString();

        await db.SaveChangesAsync(ct);

        // Cierra la sesión en todos sus aparatos, no solo en el que pidió el borrado.
        await RevokeAllForUserAsync(user.Id, ct);
    }

    /// <summary>
    /// El último Dueño de un taller no puede borrarse a sí mismo.
    /// </summary>
    /// <remarks>
    /// Borrar la cuenta borra el acceso, no los datos: las órdenes, el inventario y las
    /// facturas del taller siguen ahí. Si el que se va es el único Dueño, nadie puede volver
    /// a entrar ni dar de alta a quien entre —crear usuarios es cosa del Dueño—, y el taller
    /// queda encerrado afuera de su propia información. Pasó: un Dueño lo hizo sin querer y
    /// hubo que crearle el acceso desde la plataforma.
    ///
    /// No se le quita el derecho a borrarse, que la tienda exige: se le pide que antes deje
    /// a alguien con la llave. Un Técnico o un Encargado no pasan por aquí.
    /// </remarks>
    private async Task EnsureNoEsElUltimoDuenoAsync(AppUser user, CancellationToken ct)
    {
        if (!await userManager.IsInRoleAsync(user, AppRoles.Owner)) return;

        var otros = await (
            from u in db.Users
            join ur in db.UserRoles on u.Id equals ur.UserId
            join r in db.Roles on ur.RoleId equals r.Id
            where u.TenantId == user.TenantId
                && u.Id != user.Id
                && u.IsActive
                && r.Name == AppRoles.Owner
            select u.Id).AnyAsync(ct);

        if (otros) return;

        throw new ConflictException(
            "Usted es el único Dueño de este taller. Si borra su cuenta, nadie podrá entrar a "
            + "sus órdenes, su inventario ni sus facturas. Déle el perfil de Dueño a otra "
            + "persona primero, o escríbanos para dar de baja el taller completo.");
    }

    private async Task<CurrentUserDto> BuildCurrentUserAsync(AppUser user, CancellationToken ct)
    {
        var role = (await userManager.GetRolesAsync(user)).FirstOrDefault() ?? string.Empty;

        // Nosotros, no un taller: no hay ficha que cargar ni sucursales que enseñar.
        if (role == AppRoles.Platform)
            return new CurrentUserDto(
                user.Id, user.Email ?? string.Empty, user.FullName, role,
                Guid.Empty, "GarajApp", null, [], null);

        var tenant = await db.Tenants
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(t => t.Id == user.TenantId, ct)
            ?? throw new NotFoundException("El taller no existe.");

        // El Dueño ve todas las sucursales del taller; el resto solo las asignadas.
        var branchesQuery = db.Branches.IgnoreQueryFilters().Where(b => b.TenantId == user.TenantId && b.IsActive);

        if (role != AppRoles.Owner)
        {
            var assigned = db.UserBranches.IgnoreQueryFilters().Where(ub => ub.UserId == user.Id).Select(ub => ub.BranchId);
            branchesQuery = branchesQuery.Where(b => assigned.Contains(b.Id));
        }

        var branches = await branchesQuery
            .OrderBy(b => b.Name)
            .Select(b => new BranchSummaryDto(b.Id, b.Name, b.Code))
            .ToListAsync(ct);

        return new CurrentUserDto(
            user.Id,
            user.Email ?? string.Empty,
            user.FullName,
            role,
            user.TenantId,
            tenant.Name,
            tenant.LogoStorageKey is null ? null : ITenantService.LogoPath(tenant.Id),
            branches,
            user.CustomerId,
            // Solo al Dueño: la mensualidad es asunto suyo y nuestro. Al Técnico y al Cliente
            // les llega null, así que ninguna pantalla puede enseñarles lo que no recibió.
            role == AppRoles.Owner
                ? SubscriptionMessages.ToDto(SubscriptionRules.For(tenant, clock.Today()), tenant.Name)
                : null,
            // El técnico de un taller que apagó los precios no los ve. Lo sabe desde que
            // entra, para no pedirle un precio que el servidor no le va a aceptar.
            role != AppRoles.Technician || tenant.TechniciansSeePrices,
            tenant.WorksWith,
            // El técnico también lo tiene: la consulta con el vehículo delante es suya. Lo
            // que no puede es proponer los pasos, y eso lo decide la pantalla por el rol, no
            // este interruptor. Al cliente no le llega nunca.
            tenant.AssistantEnabled
                && role is AppRoles.Owner or AppRoles.Manager or AppRoles.Technician,
            // El técnico es el que registra la moto parado en la bodega, así que lo lleva.
            // Lo que no ve es lo que el taller cobra, y eso no lo decide este interruptor:
            // ese número no sale del servidor cuando pregunta un técnico.
            tenant.AssemblyEnabled
                && role is AppRoles.Owner or AppRoles.Manager or AppRoles.Technician,
            // Quien vende es el mostrador, no el técnico: la carta sale de una venta y las
            // ventas son del Dueño y del Encargado.
            tenant.VehicleSalesEnabled && role is AppRoles.Owner or AppRoles.Manager,
            // Sin filtrar por rol: no es un permiso, es la forma del camino, y al cliente que
            // sigue su orden por el enlace le toca ver el mismo que ve el taller.
            tenant.WorkOrderSteps);
    }

    private async Task RevokeAllForUserAsync(Guid userId, CancellationToken ct)
    {
        var now = clock.UtcNow;
        await db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
    }
}

/// <summary>
/// Datos de la petición HTTP que el servicio necesita para etiquetar la sesión. Se abstrae
/// para que AuthService siga siendo testeable sin un HttpContext.
/// </summary>
public interface IHttpContextAccessorAdapter
{
    string? RemoteIp { get; }
    string? UserAgent { get; }
}
