using Garaj.Application.Auth;
using Garaj.Domain.Enums;
using Garaj.Domain.Rules;

namespace Garaj.Application.Subscriptions;

/// <summary>
/// El texto del aviso de cobro, escrito una sola vez. Va aquí y no en el panel ni en la app
/// porque son tres clientes distintos y el mensaje tiene que decir lo mismo en los tres; y
/// porque redactarlo desde fechas sueltas es exactamente donde se cuelan los «vence en -2 días».
/// </summary>
/// <remarks>
/// Que viva en el servidor también significa que cambiarlo es un despliegue y no una versión
/// nueva en la tienda: la app solo pinta lo que recibe.
/// </remarks>
public static class SubscriptionMessages
{
    /// <summary>
    /// El número al que el taller reporta su depósito. Escrito así, con guion, porque se lee
    /// de una pantalla para marcarlo.
    /// </summary>
    private const string Telefono = "9824-2108";

    /// <summary>
    /// Los meses en español, escritos a mano. No se pide la cultura al sistema porque el
    /// servidor puede correr sin datos de idioma y entonces diría «December» en el aviso.
    /// </summary>
    private static readonly string[] Meses =
    [
        "enero", "febrero", "marzo", "abril", "mayo", "junio",
        "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"
    ];

    public static SubscriptionInfoDto ToDto(SubscriptionStatus status, string? taller = null) => new(
        status.State.ToString(),
        status.CanWrite,
        status.PaidThrough,
        status.DaysLeft,
        status.ReadOnlyOn,
        status.AgreementThrough,
        status.AgreementNote,
        Describe(status, taller));

    /// <summary>Lo que lee el Dueño en la franja del panel y de la app.</summary>
    public static string Describe(SubscriptionStatus status, string? taller = null)
    {
        var vencio = Day(status.PaidThrough);

        return status.State switch
        {
            SubscriptionState.Suspended =>
                $"El servicio está suspendido. Comuníquese al {Telefono} para reactivarlo.",

            // El acuerdo se anuncia aunque esté vencido: es la razón por la que sigue trabajando.
            _ when status.AgreementThrough is { } hasta =>
                $"Acuerdo de pago vigente hasta el {Day(hasta)}."
                + (string.IsNullOrWhiteSpace(status.AgreementNote) ? "" : $" {status.AgreementNote}"),

            SubscriptionState.DueSoon when status.DaysLeft == 0 =>
                $"Su mensualidad vence hoy, {vencio}. {ComoPagar(status, taller)}",

            SubscriptionState.DueSoon =>
                $"Su mensualidad vence el {vencio}: {Days(status.DaysLeft ?? 0)}. "
                + ComoPagar(status, taller),

            SubscriptionState.Grace =>
                $"Su mensualidad venció el {vencio}. Puede seguir trabajando hasta el "
                + $"{Day(status.ReadOnlyOn?.AddDays(-1))}. {ComoPagar(status, taller)}",

            SubscriptionState.ReadOnly =>
                $"Su mensualidad venció el {vencio}. Puede consultar toda su información, pero "
                + $"no registrar trabajo nuevo hasta ponerse al día. {ComoPagar(status, taller)}",

            _ => string.Empty
        };
    }

    /// <summary>
    /// Lo que devuelve el 402 cuando el taller intenta escribir. Se separa del anterior porque
    /// aquí el usuario acaba de tocar un botón que no hizo nada: hay que decirle qué pasó y qué
    /// hacer, no darle un estado.
    /// </summary>
    public static string Blocked(SubscriptionStatus status, string? taller = null) =>
        status.State == SubscriptionState.Suspended
            ? $"El servicio de GarajApp está suspendido. Comuníquese al {Telefono} para reactivarlo."
            : $"La mensualidad de GarajApp venció el {Day(status.PaidThrough)}. Puede consultar "
              + "su información, pero para volver a registrar trabajo hay que ponerse al día. "
              + ComoPagar(status, taller);

    /// <summary>
    /// Qué escribir en la transferencia y a quién avisarle.
    ///
    /// Lleva el mes y el nombre del taller ya escritos para que se copien tal cual: un depósito
    /// con la descripción en blanco es el que después nadie sabe de quién era, y mientras no se
    /// sepa no se le corre la fecha a nadie. El aviso al teléfono es la otra mitad: el banco no
    /// nos dice quién depositó.
    /// </summary>
    private static string ComoPagar(SubscriptionStatus status, string? taller)
    {
        // El mes que cubre el pago es el que sigue a lo ya pagado, no el de hoy: el que paga
        // tarde en diciembre lo que vencía en noviembre está pagando diciembre igual.
        var mes = status.PaidThrough is { } hasta
            ? $"Mensualidad de {Meses[hasta.AddDays(1).Month - 1]}"
            : "Mensualidad";

        var descripcion = string.IsNullOrWhiteSpace(taller) ? mes : $"{mes} · {taller.Trim()}";

        return $"Al depositar, escriba en la descripción «{descripcion}» y repórtelo al "
            + $"{Telefono} para aplicar su renovación.";
    }

    private static string Days(int days) =>
        days == 1 ? "falta 1 día" : $"faltan {days} días";

    private static string Day(DateOnly? date) => date?.ToString("dd/MM/yyyy") ?? "—";
}
