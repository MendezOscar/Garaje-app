using Garaj.Domain.Common;
using Garaj.Domain.Enums;

namespace Garaj.Domain.Entities;

/// <summary>
/// Cotización enviada al cliente. Se comparte por WhatsApp como un link público basado en
/// <see cref="PublicToken"/>, así que el cliente la abre y la aprueba sin necesidad de login.
/// </summary>
public class Quote : TenantEntity, IBranchEntity
{
    public Guid BranchId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid? VehicleId { get; set; }

    /// <summary>El equipo cotizado, en un taller de equipos. Excluyente con el anterior.</summary>
    public Guid? EquipmentId { get; set; }
    public Guid? ServiceRequestId { get; set; }

    /// <summary>
    /// La orden que salió de esta cotización, o la orden de la que nació. Es lo mismo visto
    /// desde los dos lados, y por eso es un solo campo: una cotización y una orden se
    /// emparejan una vez.
    /// </summary>
    public Guid? WorkOrderId { get; set; }

    /// <summary>
    /// La venta en que se cobró, cuando se convirtió en venta de mostrador en vez de abrir
    /// una orden. Con esto y con <see cref="WorkOrderId"/> se sabe en qué terminó, y que no
    /// termine dos veces.
    /// </summary>
    public Guid? SaleId { get; set; }

    /// <summary>
    /// Qué se cotiza: la falla que reportó el cliente, dicha con sus palabras. Es lo que
    /// después se vuelve la descripción de la orden.
    /// </summary>
    /// <remarks>
    /// Va aparte de <see cref="Notes"/>, que son las condiciones del presupuesto y salen
    /// impresas al pie. Mezclarlos dejaba la conversión adivinando por qué entra el vehículo.
    /// </remarks>
    public string? Reason { get; set; }

    /// <summary>Correlativo legible por sucursal, ej. "COT-SUR-000045".</summary>
    public string Number { get; set; } = null!;

    public QuoteStatus Status { get; set; } = QuoteStatus.Draft;

    /// <summary>
    /// Token del link público (`/q/{token}`). Aleatorio e imposible de adivinar: es la única
    /// credencial que protege la cotización, por eso no se reutiliza entre cotizaciones.
    /// </summary>
    public Guid PublicToken { get; set; } = Guid.NewGuid();

    public DateTimeOffset? ValidUntil { get; set; }
    public DateTimeOffset? SentAt { get; set; }
    public DateTimeOffset? RespondedAt { get; set; }

    /// <summary>Comentario del cliente al aprobar o rechazar desde el link público.</summary>
    public string? CustomerResponseNote { get; set; }

    public string? Notes { get; set; }

    public decimal Subtotal { get; set; }
    public decimal DiscountTotal { get; set; }
    public decimal TaxRate { get; set; }

    /// <summary>
    /// Si los precios llevaban el ISV adentro cuando esto se armó. Se congela como la tasa:
    /// que el taller cambie mañana de modelo no puede reescribir lo que ya se cobró.
    /// </summary>
    public bool PricesIncludedTax { get; set; } = true;
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }

    public Branch Branch { get; set; } = null!;
    public Customer Customer { get; set; } = null!;
    public ICollection<QuoteLine> Lines { get; set; } = new List<QuoteLine>();
}
