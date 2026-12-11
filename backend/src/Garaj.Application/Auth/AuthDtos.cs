using Garaj.Domain.Enums;

namespace Garaj.Application.Auth;

public record LoginRequest(string Email, string Password);

public record RefreshTokenRequest(string RefreshToken);

/// <summary>
/// Borrado de la propia cuenta. Lleva confirmación escrita porque no tiene vuelta atrás y
/// porque, en el caso del Dueño, deja al taller sin quien lo administre.
/// </summary>
public record DeleteAccountRequest(string Confirm);

/// <param name="ExpiresAt">Vencimiento del access token; el cliente refresca antes de llegar aquí.</param>
public record AuthResponse(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset ExpiresAt,
    CurrentUserDto User);

/// <summary>Lo que los tres clientes necesitan para armar su navegación tras el login.</summary>
/// <param name="TenantLogoUrl">
/// Ruta relativa a la base de la API, o null si el taller no tiene logo. Con ella el panel y
/// la app pintan «GarajApp para [logo del taller]».
/// </param>
/// <param name="Subscription">
/// Cómo va el taller con su mensualidad. **Solo se rellena para el Dueño**: el cobro es entre
/// él y nosotros, y que el técnico lea que su taller debe la mensualidad sería exponerlo
/// delante de su gente. Lo que no se manda no se puede filtrar mal en la pantalla.
/// </param>
public record CurrentUserDto(
    Guid Id,
    string Email,
    string FullName,
    string Role,
    Guid TenantId,
    string TenantName,
    string? TenantLogoUrl,
    IReadOnlyList<BranchSummaryDto> Branches,
    Guid? CustomerId,
    SubscriptionInfoDto? Subscription = null,
    // Si este usuario ve precios. Falso solo para el técnico de un taller que lo apagó: la
    // pantalla necesita saberlo para no pedirle un precio que el servidor no le va a aceptar.
    bool SeesPrices = true,
    // Con qué trabaja el taller. Va aquí y no en la ficha del taller —que solo el Dueño puede
    // leer— porque de esto salen las palabras de todas las pantallas, también las del técnico.
    WorkshopKind WorksWith = WorkshopKind.Vehicles,
    // Si el taller tiene el asistente. Va aquí por lo mismo que `WorksWith`: la ficha del
    // taller solo la lee el Dueño, y el Encargado también arma órdenes. Dice que el taller lo
    // tiene, no qué puede hacer cada quien con él: proponer los pasos es de quien manda y
    // preguntar es también del técnico. Al cliente le llega en false siempre.
    bool AssistantEnabled = false,
    // Si el taller tiene el armado de motos. Va aquí por lo mismo que los otros dos: el
    // técnico lo necesita —es él quien registra la moto en la bodega— y la ficha del taller
    // solo la lee el Dueño. Al cliente le llega en false siempre.
    bool AssemblyEnabled = false,
    // Si el taller vende vehículos. Va aquí porque de esto sale el botón de la carta de venta
    // en la pantalla de ventas, que también atiende el Encargado. Al cliente le llega en
    // false siempre.
    bool VehicleSalesEnabled = false,
    // Los pasos de la orden que usa el taller. Va aquí por lo mismo que `WorksWith`: la ficha
    // del taller solo la lee el Dueño, y el Encargado también mueve órdenes. De esto sale el
    // camino que se pinta en la cabecera de la orden, no lo que se le permite hacer: eso lo
    // decide el servidor en cada cambio de estado.
    WorkOrderSteps WorkOrderSteps = WorkOrderSteps.All);

public record BranchSummaryDto(Guid Id, string Name, string? Code);

/// <summary>
/// El aviso de cobro tal como lo pinta el panel y la app. Trae el estado ya resuelto y el
/// texto ya escrito: no es el cliente quien decide qué significan las fechas.
/// </summary>
/// <param name="State">`Active`, `DueSoon`, `Grace`, `ReadOnly` o `Suspended`.</param>
/// <param name="ReadOnlyOn">Día en que, sin pagar, el taller deja de poder trabajar.</param>
/// <param name="AgreementThrough">Hasta cuándo vale el acuerdo de pago, si lo hay.</param>
public record SubscriptionInfoDto(
    string State,
    bool CanWrite,
    DateOnly? PaidThrough,
    int? DaysLeft,
    DateOnly? ReadOnlyOn,
    DateOnly? AgreementThrough,
    string? AgreementNote,
    string Message);
