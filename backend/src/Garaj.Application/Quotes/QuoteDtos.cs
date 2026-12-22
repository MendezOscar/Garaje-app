using Garaj.Application.Common;
using Garaj.Domain.Enums;

namespace Garaj.Application.Quotes;

// ---------- Catálogo de mano de obra ----------

public record LaborServiceDto(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    string? Category,
    decimal StandardHours,
    decimal HourlyRate,
    bool IsFixedPrice,
    decimal FixedPrice,
    bool IsActive,
    // Lo que se cobraría por una unidad de este servicio, ya resuelto.
    decimal Price);

public record SaveLaborServiceRequest(
    string Code,
    string Name,
    string? Description,
    string? Category,
    decimal StandardHours,
    decimal HourlyRate,
    bool IsFixedPrice,
    decimal FixedPrice,
    bool IsActive = true);

// ---------- Cotizaciones ----------

public record QuoteLineDto(
    Guid Id,
    LineType LineType,
    Guid? PartId,
    Guid? LaborServiceId,
    string Description,
    int Sequence,
    decimal Quantity,
    decimal UnitPrice,
    decimal Discount,
    decimal Total,
    // Se compra en una casa de repuestos: cuenta en el total de la cotización, pero el taller
    // no lo factura.
    bool BoughtOutside = false,
    string? SupplierName = null);

public record QuoteListItemDto(
    Guid Id,
    string Number,
    QuoteStatus Status,
    Guid BranchId,
    string BranchName,
    Guid CustomerId,
    string CustomerName,
    string CustomerPhone,
    string? VehicleLabel,
    Guid? WorkOrderId,
    string? WorkOrderNumber,
    decimal Total,
    DateTimeOffset? ValidUntil,
    DateTimeOffset? SentAt,
    DateTimeOffset? RespondedAt,
    DateTimeOffset CreatedAt,
    bool IsExpired,
    /// <summary>La venta en que se cobró, si se convirtió en venta de mostrador.</summary>
    Guid? SaleId = null,
    string? SaleNumber = null);

public record QuoteDetailDto(
    Guid Id,
    string Number,
    QuoteStatus Status,
    Guid BranchId,
    string BranchName,
    Guid CustomerId,
    string CustomerName,
    string CustomerPhone,
    Guid? VehicleId,
    string? VehicleLabel,
    string? Plate,
    Guid? ServiceRequestId,
    Guid? WorkOrderId,
    string? WorkOrderNumber,
    string? Notes,
    /// <summary>La falla reportada: lo que se cotiza, y después la descripción de la orden.</summary>
    string? Reason,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal TaxRate,
    decimal TaxTotal,
    // Si los precios llevaban el ISV adentro. Lo que el cliente aprueba es lo que se le cobra.
    bool PricesIncludedTax,
    decimal Total,
    string Currency,
    DateTimeOffset? ValidUntil,
    DateTimeOffset? SentAt,
    DateTimeOffset? RespondedAt,
    string? CustomerResponseNote,
    DateTimeOffset CreatedAt,
    bool IsExpired,
    bool IsEditable,
    // Link público que se comparte por WhatsApp. Solo se llena una vez enviada.
    string? PublicUrl,
    IReadOnlyList<QuoteLineDto> Lines,
    /// <summary>Si lo cotizado es un vehículo o un equipo. Cambia rótulos, no la cotización.</summary>
    AssetKind Kind = AssetKind.Vehicle,
    Guid? SaleId = null,
    string? SaleNumber = null,
    /// <summary>
    /// Si ya terminó en algo —una orden o una venta—. No es un estado nuevo: se deduce, para
    /// no tocar <see cref="QuoteStatus"/>, que leen el panel, la app, el PDF y la página
    /// pública.
    /// </summary>
    bool IsConverted = false);

/// <param name="Reason">
/// La falla que reporta el cliente. Es lo que se cotiza cuando no hay orden abierta, y lo que
/// después se vuelve la descripción de la orden si se convierte.
/// </param>
/// <param name="EquipmentId">El equipo cotizado, en un taller de equipos. Excluyente con el vehículo.</param>
public record CreateQuoteRequest(
    Guid CustomerId,
    Guid? VehicleId,
    Guid? BranchId,
    Guid? ServiceRequestId,
    Guid? WorkOrderId,
    DateTimeOffset? ValidUntil,
    string? Notes,
    // Si va null se usa el impuesto por defecto del taller.
    decimal? TaxRate,
    string? Reason = null,
    Guid? EquipmentId = null);

public record UpdateQuoteRequest(
    DateTimeOffset? ValidUntil,
    string? Notes,
    decimal? TaxRate,
    string? Reason = null);

/// <param name="Description">
/// Opcional: si va vacío se toma el del catálogo. Se congela en la línea, para que
/// renombrar un repuesto mañana no cambie una cotización ya enviada.
/// </param>
/// <param name="UpdateCatalog">
/// Que el precio escrito aquí pase también al catálogo —al repuesto o al servicio de mano de
/// obra del que salió la línea—, para no volver a corregirlo en la próxima cotización. Solo
/// lo puede hacer el Dueño.
/// </param>
public record SaveQuoteLineRequest(
    LineType LineType,
    Guid? PartId,
    Guid? LaborServiceId,
    string? Description,
    decimal Quantity,
    decimal? UnitPrice,
    decimal Discount = 0,
    bool BoughtOutside = false,
    string? SupplierName = null,
    bool UpdateCatalog = false);

/// <summary>Todo lo que hace falta para armar la cotización desde una orden de trabajo.</summary>
public record QuoteFromWorkOrderRequest(
    Guid WorkOrderId,
    DateTimeOffset? ValidUntil,
    string? Notes,
    // Incluye los repuestos ya consumidos como líneas de la cotización.
    bool IncludeParts = true,
    // Incluye los pasos de la reparación que tengan servicio de mano de obra asignado.
    bool IncludeTasks = true);

/// <summary>
/// Abrir la orden de trabajo de una cotización aprobada: el vehículo se queda en el taller.
/// </summary>
/// <param name="Description">
/// Por qué entra el vehículo. Vacío toma el motivo de la cotización; si tampoco lo tiene, la
/// conversión se niega en vez de abrir una orden que no dice de qué es.
/// </param>
/// <param name="CopyTasks">
/// Copia la mano de obra cotizada como pasos de la orden, cada uno con el precio aprobado.
/// Los repuestos **no** se copian aquí: entran con «traer los de la cotización», que los deja
/// por confirmar sin tocar la bodega.
/// </param>
public record ConvertQuoteToWorkOrderRequest(
    string? Description = null,
    Guid? AssignedTechnicianId = null,
    DateTimeOffset? PromisedAt = null,
    int? MileageIn = null,
    bool CopyTasks = true);

/// <summary>
/// Cobrar la cotización como venta de mostrador, sin abrir orden: el cliente se lleva los
/// repuestos, o el trabajo es de veinte minutos.
/// </summary>
/// <remarks>
/// A diferencia de la orden, esto **descuenta la bodega** en el acto. Lo que la cotización
/// marcó como comprado afuera entra como texto libre, sin repuesto del catálogo detrás: nunca
/// entró a la bodega y no puede salir de ella.
/// </remarks>
/// <param name="Fiscal">
/// Consume un número del rango del SAR. Ojo con el total: si la cotización se armó sin ISV y
/// el taller lo cobra por encima, la factura sale por más de lo que el cliente aprobó.
/// </param>
public record ConvertQuoteToSaleRequest(
    PaymentMethod PaymentMethod,
    bool Fiscal = false,
    decimal? InitialPayment = null,
    DateTimeOffset? DueDate = null,
    string? CustomerTaxId = null,
    string? CustomerName = null,
    int? WarrantyDays = null);

public record QuoteQuery : PageQuery
{
    public QuoteStatus? Status { get; init; }
    public Guid? CustomerId { get; init; }
    public Guid? WorkOrderId { get; init; }
    public Guid? BranchId { get; init; }

    /// <summary>Por fecha de creación de la cotización. Sin rango, todas.</summary>
    public DateTimeOffset? From { get; init; }
    public DateTimeOffset? To { get; init; }
}

/// <param name="Url">`https://wa.me/504…?text=…`, listo para abrir.</param>
public record WhatsAppLinkDto(string Url, string Phone, string Message);

// ---------- Vista pública ----------

/// <summary>
/// Lo que ve el cliente al abrir el link de WhatsApp. Sin datos internos del taller y sin
/// ids que permitan navegar a otra cosa: es una página anónima.
/// </summary>
/// <param name="TenantLogoUrl">
/// Ruta del logo relativa a la base de la API, o null. Va aquí porque la página es del
/// taller: lo primero que ve el cliente tiene que ser la marca de su taller, no la nuestra.
/// </param>
public record PublicQuoteDto(
    string Number,
    QuoteStatus Status,
    string TenantName,
    string? TenantLogoUrl,
    string? TenantPhone,
    string BranchName,
    string CustomerName,
    string? VehicleLabel,
    string? Plate,
    string? Notes,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal TaxRate,
    decimal TaxTotal,
    // Si los precios llevaban el ISV adentro. Lo que el cliente aprueba es lo que se le cobra.
    bool PricesIncludedTax,
    decimal Total,
    string Currency,
    DateTimeOffset? ValidUntil,
    DateTimeOffset? RespondedAt,
    bool IsExpired,
    bool CanRespond,
    IReadOnlyList<PublicQuoteLineDto> Lines,
    // Las fotos del daño. Van al final porque se leen después del precio: primero cuánto es,
    // luego por qué.
    IReadOnlyList<PublicQuotePhotoDto> Photos,
    // Los informes adjuntos —el del escáner, normalmente—. Van aparte de las fotos porque no
    // se miran: se descargan. Es lo que convierte el presupuesto en algo que el cliente puede
    // enseñar en otro lado, en vez de la palabra del taller.
    IReadOnlyList<PublicQuoteDocumentDto> Documents,
    // El token del seguimiento, cuando la cotización ya se convirtió en orden. Es lo que
    // permite que el cliente siga con **el mismo enlace** en vez de esperar otro por WhatsApp:
    // aprobó, y desde ahí ve avanzar su vehículo y al final descarga la factura.
    Guid? TrackingToken = null,
    /// <summary>Vehículo o equipo: la página pública lo llama por su nombre.</summary>
    AssetKind Kind = AssetKind.Vehicle);

/// <summary>Una foto de la cotización tal como la ve el cliente: sin ids ni quién la subió.</summary>
public record PublicQuotePhotoDto(string Url, string ThumbnailUrl, string? Caption);

/// <summary>Un documento adjunto a la cotización: nombre, peso y de dónde bajarlo.</summary>
public record PublicQuoteDocumentDto(string Url, string FileName, long SizeBytes, string? Caption);

public record PublicQuoteLineDto(
    LineType LineType,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    decimal Discount,
    decimal Total,
    // Un repuesto que el taller compra en una casa de repuestos para este trabajo. Se le dice
    // al cliente porque ese no entra en la factura del taller, aunque sí en lo que paga.
    // Va como bandera y no como id: en la página pública no se expone nada interno.
    bool SeCompraAfuera = false,
    // La casa de repuestos, cuando el taller la anotó.
    string? CasaDeRepuestos = null);

public record RespondToQuoteRequest(bool Approve, string? Note);

public interface ILaborServiceCatalog
{
    Task<IReadOnlyList<LaborServiceDto>> ListAsync(bool includeInactive, CancellationToken ct = default);
    Task<LaborServiceDto> CreateAsync(SaveLaborServiceRequest request, CancellationToken ct = default);
    Task<LaborServiceDto> UpdateAsync(Guid id, SaveLaborServiceRequest request, CancellationToken ct = default);

    /// <summary>La plantilla de Excel en blanco, con sus ejemplos y sus instrucciones.</summary>
    byte[] ImportTemplate();

    /// <summary>
    /// Lee la plantilla llena. Con <paramref name="apply"/> en falso es la vista previa: dice
    /// qué entraría y qué fila está mal, sin guardar nada.
    /// </summary>
    Task<ImportResultDto> ImportAsync(Stream file, bool apply, CancellationToken ct = default);
}

public interface IQuoteService
{
    Task<PagedResult<QuoteListItemDto>> ListAsync(QuoteQuery query, CancellationToken ct = default);
    Task<QuoteDetailDto> GetAsync(Guid id, CancellationToken ct = default);

    Task<QuoteDetailDto> CreateAsync(CreateQuoteRequest request, CancellationToken ct = default);

    /// <summary>Arma la cotización con lo que la orden ya tiene: repuestos consumidos y pasos.</summary>
    Task<QuoteDetailDto> CreateFromWorkOrderAsync(
        QuoteFromWorkOrderRequest request, CancellationToken ct = default);

    Task<QuoteDetailDto> UpdateAsync(Guid id, UpdateQuoteRequest request, CancellationToken ct = default);

    Task<QuoteDetailDto> AddLineAsync(Guid id, SaveQuoteLineRequest request, CancellationToken ct = default);
    Task<QuoteDetailDto> UpdateLineAsync(
        Guid id, Guid lineId, SaveQuoteLineRequest request, CancellationToken ct = default);
    Task<QuoteDetailDto> RemoveLineAsync(Guid id, Guid lineId, CancellationToken ct = default);

    /// <summary>
    /// Abre la orden de trabajo de esta cotización y las empareja. Una cotización termina una
    /// sola vez: si ya tiene orden o ya se cobró, responde 409.
    /// </summary>
    Task<WorkOrders.WorkOrderDetailDto> ConvertToWorkOrderAsync(
        Guid id, ConvertQuoteToWorkOrderRequest request, CancellationToken ct = default);

    /// <summary>
    /// La cobra como venta de mostrador. Descuenta la bodega, así que se niega entera —y dice
    /// cuál repuesto— si no hay existencia: una venta a medias no se arregla después.
    /// </summary>
    Task<Sales.SaleDetailDto> ConvertToSaleAsync(
        Guid id, ConvertQuoteToSaleRequest request, CancellationToken ct = default);

    /// <summary>La marca como enviada y devuelve el link de WhatsApp con el mensaje armado.</summary>
    Task<WhatsAppLinkDto> SendAsync(Guid id, CancellationToken ct = default);

    /// <summary>El link de WhatsApp sin cambiar el estado, para reenviar.</summary>
    Task<WhatsAppLinkDto> WhatsAppLinkAsync(Guid id, CancellationToken ct = default);

    /// <param name="includeReception">
    /// Cose la ficha de recepción delante del presupuesto. Es lo que pide el taller cuando
    /// manda las dos cosas juntas: el cliente recibe un archivo, no dos.
    /// </param>
    Task<byte[]> PdfAsync(Guid id, bool includeReception = false, CancellationToken ct = default);

    /// <summary>Respuesta desde dentro de la app (el Cliente autenticado o el Dueño por teléfono).</summary>
    Task<QuoteDetailDto> RespondAsync(
        Guid id, RespondToQuoteRequest request, CancellationToken ct = default);

    // ---- Sin autenticación, resueltos por token ----

    Task<PublicQuoteDto> GetPublicAsync(Guid token, CancellationToken ct = default);
    Task<PublicQuoteDto> RespondPublicAsync(
        Guid token, RespondToQuoteRequest request, CancellationToken ct = default);
    Task<byte[]> PdfPublicAsync(Guid token, CancellationToken ct = default);

    /// <summary>
    /// El logo del taller para la página pública. Va por el token de la cotización y no por
    /// el id del taller: en esta página el token es la única credencial.
    /// </summary>
    Task<Tenants.TenantLogo?> LogoPublicAsync(Guid token, CancellationToken ct = default);
}
