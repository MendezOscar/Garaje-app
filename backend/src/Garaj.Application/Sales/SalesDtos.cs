using Garaj.Application.Common;
using Garaj.Application.Quotes;
using Garaj.Application.Tenants;
using Garaj.Domain.Enums;

namespace Garaj.Application.Sales;

public record SaleLineDto(
    Guid Id,
    LineType LineType,
    Guid? PartId,
    Guid? LaborServiceId,
    string Description,
    int Sequence,
    decimal Quantity,
    decimal UnitPrice,
    decimal UnitCost,
    decimal Discount,
    decimal Total);

public record SalePaymentDto(
    Guid Id,
    decimal Amount,
    PaymentMethod Method,
    DateTimeOffset PaidAt,
    string? Reference,
    string? Notes,
    string? RegisteredByName);

public record SaleListItemDto(
    Guid Id,
    string Number,
    Guid BranchId,
    string BranchName,
    Guid? CustomerId,
    string? CustomerName,
    Guid? WorkOrderId,
    string? WorkOrderNumber,
    DateTimeOffset SaleDate,
    PaymentMethod PaymentMethod,
    decimal Total,
    decimal AmountPaid,
    decimal Balance,
    DateTimeOffset? DueDate,
    bool IsOverdue,
    bool IsVoided,
    // Hasta cuándo vale la garantía del trabajo. Null es sin garantía.
    DateTimeOffset? WarrantyUntil,
    // De qué vehículo fue. En la lista sirve para saber si esa venta puede llevar carta.
    Guid? VehicleId = null);

public record SaleDetailDto(
    Guid Id,
    string Number,
    Guid BranchId,
    string BranchName,
    // Dirección del establecimiento: la factura fiscal tiene que decir desde dónde se emite.
    string? BranchAddress,
    Guid? CustomerId,
    string? CustomerName,
    string? CustomerPhone,
    Guid? WorkOrderId,
    string? WorkOrderNumber,
    Guid? VehicleId,
    string? VehicleLabel,
    DateTimeOffset SaleDate,
    // Garantía del trabajo. Null es sin garantía.
    int? WarrantyDays,
    DateTimeOffset? WarrantyUntil,
    PaymentMethod PaymentMethod,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal TaxRate,
    decimal TaxTotal,
    // Si los precios llevaban el ISV adentro cuando se cobró. Va congelado en la venta.
    bool PricesIncludedTax,
    decimal Total,
    decimal CostTotal,
    // Total menos costo. Solo lo ve el Dueño.
    decimal Margin,
    string Currency,
    string? Notes,
    bool IsVoided,
    string? VoidReason,
    // Lo cobrado hasta hoy y lo que falta. Salen de sumar los abonos, no de un campo que
    // haya que mantener al día.
    decimal AmountPaid,
    decimal Balance,
    DateTimeOffset? DueDate,
    bool IsOverdue,
    // Régimen de facturación: null en la venta que sale sin CAI, que es comprobante de
    // entrega y no documento fiscal.
    string? FiscalNumber,
    string? FiscalCai,
    string? FiscalRangeText,
    DateTimeOffset? FiscalIssueDeadline,
    string? CustomerTaxId,
    // Identidad del cliente. La factura al consumidor final la exige arriba de L 10,000.
    string? CustomerDocumentId,
    IReadOnlyList<SaleLineDto> Lines,
    IReadOnlyList<SalePaymentDto> Payments,
    /// <summary>Si lo facturado es de un vehículo o de un equipo. Cambia rótulos, no la factura.</summary>
    AssetKind Kind = AssetKind.Vehicle);

/// <param name="PartId">Para una línea de repuesto: descuenta de la bodega de la sucursal.</param>
public record SaleLineRequest(
    LineType LineType,
    Guid? PartId,
    Guid? LaborServiceId,
    string? Description,
    decimal Quantity,
    decimal? UnitPrice,
    decimal Discount = 0);

/// <summary>
/// Lo que lleva impresa la carta de venta de un vehículo.
/// </summary>
/// <remarks>
/// No es un documento fiscal y no lo reemplaza: no lleva CAI ni número autorizado. Es la
/// constancia de que el taller le vendió ese vehículo a esa persona, que es lo que piden para
/// el traspaso. El número que cita es el de la venta, para poder volver a ella.
/// </remarks>
public record SaleLetterDto(
    string Number,
    DateTimeOffset SaleDate,
    decimal Total,
    string Currency,
    PaymentMethod PaymentMethod,
    string? Notes,
    string CustomerName,
    string? CustomerDocumentId,
    string? CustomerTaxId,
    string? CustomerAddress,
    string? CustomerPhone,
    VehicleType VehicleType,
    string Brand,
    string Model,
    int? Year,
    string? Plate,
    string? Vin,
    string? EngineNumber,
    string? Displacement,
    string? Color);

/// <summary>Venta directa de mostrador: alguien entra, compra un repuesto y se va.</summary>
/// <param name="DueDate">Solo en ventas a crédito: la fecha en que se acordó terminar de pagar.</param>
/// <param name="InitialPayment">
/// Lo que el cliente deja en el momento. Si se omite se cobra el total —la venta de
/// mostrador normal—; si viene, la diferencia queda como saldo pendiente.
/// </param>
public record CreateSaleRequest(
    Guid BranchId,
    Guid? CustomerId,
    PaymentMethod PaymentMethod,
    DateTimeOffset? SaleDate,
    string? Notes,
    decimal? TaxRate,
    IReadOnlyList<SaleLineRequest> Lines,
    DateTimeOffset? DueDate = null,
    decimal? InitialPayment = null,
    // Consume un número del rango autorizado por el SAR. Falso por defecto: se marca cuando
    // el cliente pide la factura, para no quemar un correlativo en cada venta.
    bool Fiscal = false,
    // RTN del cliente para esta factura. Si va vacío se usa el de su ficha, y si no tiene
    // ninguno la factura sale a consumidor final.
    string? CustomerTaxId = null,
    // A nombre de quién sale la factura, cuando no es a nombre del cliente que la pide:
    // suele ser la empresa dueña del RTN. Vacío usa el de su ficha, y si tampoco tiene,
    // su propio nombre.
    string? CustomerName = null,
    // De qué vehículo es el trabajo. Es lo que convierte una venta de mostrador en un
    // servicio rápido: aparece en el historial del vehículo, como una orden.
    Guid? VehicleId = null,
    // Días de garantía. Null toma el del taller; cero es sin garantía.
    int? WarrantyDays = null,
    // Bodegaje por los días que el vehículo estuvo listo sin que nadie lo retirara. Se manda
    // ya calculado y revisado por el Dueño: el sistema lo propone, nunca lo cobra solo.
    decimal? StorageCharge = null,
    int? StorageDays = null);

/// <summary>
/// Cierre de la orden: la entrega al cliente y genera la venta con lo que se le hizo.
/// </summary>
public record CloseWorkOrderRequest(
    Guid WorkOrderId,
    PaymentMethod PaymentMethod,
    string? Notes,
    decimal? TaxRate,
    // Añade la mano de obra de los pasos que tengan servicio del catálogo asignado.
    bool IncludeLabor = true,
    // Cobra la mano de obra de esta cotización en lugar de la de los pasos. Es lo que el
    // cliente aprobó, así que la factura le cuadra con lo que se le mandó por WhatsApp.
    Guid? LaborFromQuoteId = null,
    // Marca la orden como entregada. Falso si el vehículo todavía no se lo llevan.
    bool MarkAsDelivered = true,
    // Fecha acordada de pago, en las que se entregan a crédito.
    DateTimeOffset? DueDate = null,
    // Lo que el cliente deja al recoger. Omitido significa que paga todo.
    decimal? InitialPayment = null,
    // Emite con CAI, consumiendo un número del rango de la sucursal. Ver CreateSaleRequest.
    bool Fiscal = false,
    string? CustomerTaxId = null,
    string? CustomerName = null,
    // Cuándo le toca el próximo servicio a este vehículo, y a qué kilometraje. Los dos son
    // opcionales y se dejan vacíos cuando el trabajo no se repite: una reparación de frenos no
    // vuelve, un cambio de aceite sí. Con fecha, la orden aparece en «Recordatorios».
    DateTimeOffset? NextServiceAt = null,
    int? NextServiceMileage = null,
    // Cobra también los repuestos comprados en una casa de repuestos. Depende de a nombre de
    // quién salió la factura de esa compra: si se la dieron al taller, ese repuesto es un
    // gasto suyo y tiene que volver a salir como venta; si salió a nombre del cliente, el
    // taller nunca fue dueño y no puede facturarlo. Por eso se pregunta al cerrar.
    bool IncludeOutsideParts = false,
    // Días de garantía. Null toma el del taller; cero es sin garantía.
    int? WarrantyDays = null,
    // Bodegaje por los días que el vehículo estuvo listo sin que nadie lo retirara. Se manda
    // ya calculado y revisado por el Dueño: el sistema lo propone, nunca lo cobra solo.
    decimal? StorageCharge = null,
    int? StorageDays = null);

/// <summary>Un abono a una venta con saldo.</summary>
public record RegisterPaymentRequest(
    decimal Amount,
    PaymentMethod Method,
    DateTimeOffset? PaidAt,
    string? Reference,
    string? Notes);

/// <param name="PaymentsNote">
/// Obligatorio cuando la venta ya tenía abonos cobrados: qué se hizo con ese dinero.
/// </param>
public record VoidSaleRequest(string Reason, string? PaymentsNote = null);

public record SaleQuery : PageQuery
{
    public Guid? BranchId { get; init; }
    public Guid? CustomerId { get; init; }
    public Guid? WorkOrderId { get; init; }

    /// <summary>Todo lo que se le hizo a un vehículo: órdenes facturadas y servicios rápidos.</summary>
    public Guid? VehicleId { get; init; }

    /// <summary>Solo los trabajos cuya garantía sigue viva. Es la lista que se mira cuando
    /// alguien vuelve con un reclamo.</summary>
    public bool OnlyUnderWarranty { get; init; }

    public DateTimeOffset? From { get; init; }
    public DateTimeOffset? To { get; init; }
    public bool IncludeVoided { get; init; }

    /// <summary>Solo las que tienen saldo: la lista de cuentas por cobrar.</summary>
    public bool OnlyUnpaid { get; init; }

    /// <summary>
    /// Busca por nombre o teléfono del cliente, a nombre de quién salió la factura, número de
    /// venta o número de la orden. Es como se busca a alguien cuando llama a preguntar por su
    /// saldo: con lo que tenga a mano, no con un identificador.
    /// </summary>
    public string? Search { get; init; }

    /// <summary>
    /// Filtra por vencimiento: `true` solo las vencidas, `false` solo las que todavía no
    /// vencen —incluidas las que se entregaron sin fecha acordada—, null todas. Solo tiene
    /// sentido junto a <see cref="OnlyUnpaid"/>: una venta pagada no vence.
    /// </summary>
    public bool? Overdue { get; init; }
}

// ---------- Reportes ----------

public enum RevenueGrouping
{
    Day = 1,
    Week = 2,
    Month = 3
}

/// <param name="PeriodLabel">Ya formateado para pintarlo tal cual: "08/08", "sem. 32", "ago 2026".</param>
public record RevenuePointDto(
    DateTimeOffset PeriodStart,
    string PeriodLabel,
    decimal PartsRevenue,
    decimal LaborRevenue,
    decimal Total,
    decimal Cost,
    decimal Margin,
    int SaleCount,
    // Lo facturado al contratista por motos armadas en ese periodo. Cero en el taller que no
    // arma, y entonces la gráfica no enseña la tercera barra.
    decimal AssemblyRevenue = 0m);

public record RevenueReportDto(
    DateTimeOffset From,
    DateTimeOffset To,
    RevenueGrouping GroupBy,
    string Currency,
    decimal PartsRevenue,
    decimal LaborRevenue,
    decimal Total,
    decimal Cost,
    decimal Margin,
    // Margen sobre el total, en porcentaje. 0 si no hubo ventas.
    decimal MarginPercent,
    int SaleCount,
    // Lo vendido en mostrador: repuestos que salieron sin pasar por una orden de trabajo.
    // Va aparte porque responde a otra pregunta —cuánto deja el negocio de solo vender— y
    // en el total se mezcla con los repuestos que se le pusieron a un vehículo.
    decimal CounterPartsRevenue,
    int CounterSaleCount,
    // Lo facturado por armar motos en el rango. Está dentro de Total y su costo dentro de
    // Cost: es trabajo del taller como cualquier otro, solo que no se factura con una venta.
    decimal AssemblyRevenue,
    int AssemblySettlementCount,
    IReadOnlyList<RevenuePointDto> Points,
    IReadOnlyList<BranchRevenueDto> Branches,
    IReadOnlyList<TechnicianRevenueDto> Technicians,
    IReadOnlyList<TopPartDto> TopParts);

/// <summary>
/// Cuánto facturó lo que pasó por cada técnico.
/// </summary>
/// <remarks>
/// Se atribuye por el <b>técnico responsable de la orden</b>, no por quién hizo cada paso:
/// es quien responde por el trabajo completo, y es la única atribución que reparte también
/// los repuestos —un paso no los tiene—. Las ventas de mostrador no pasaron por nadie y se
/// agrupan aparte; contarlas en el reparto premiaría a un técnico por una venta que no hizo.
/// </remarks>
/// <param name="TechnicianId">Null en las ventas de mostrador.</param>
public record TechnicianRevenueDto(
    Guid? TechnicianId,
    string TechnicianName,
    decimal PartsRevenue,
    decimal LaborRevenue,
    decimal Total,
    decimal Cost,
    decimal Margin,
    int SaleCount);

public record BranchRevenueDto(
    Guid BranchId,
    string BranchName,
    decimal PartsRevenue,
    decimal LaborRevenue,
    decimal Total,
    int SaleCount);

public record TopPartDto(
    Guid PartId,
    string Sku,
    string Name,
    decimal Quantity,
    decimal Revenue,
    decimal Margin);

public record RevenueQuery
{
    public DateTimeOffset? From { get; init; }
    public DateTimeOffset? To { get; init; }
    public RevenueGrouping GroupBy { get; init; } = RevenueGrouping.Day;
    public Guid? BranchId { get; init; }

    /// <summary>Deja solo lo facturado en órdenes de ese técnico. Excluye el mostrador.</summary>
    public Guid? TechnicianId { get; init; }
}

/// <summary>Lo que el Dueño quiere ver al abrir el sistema por la mañana.</summary>
public record DashboardDto(
    string Currency,
    decimal RevenueToday,
    decimal RevenueWeek,
    decimal RevenueMonth,
    decimal MarginMonth,
    int OpenWorkOrders,
    int PendingRequests,
    int LateWorkOrders,
    int QuotesAwaitingResponse,
    int PartsBelowMinimum,
    // Citas: las que esperan respuesta del taller y las que están apartadas para hoy.
    int AppointmentsToConfirm,
    int AppointmentsToday,
    // Cuánto se ha facturado y todavía no se ha cobrado, y cuánto de eso ya venció.
    decimal Receivables,
    decimal OverdueReceivables,
    IReadOnlyList<StatusCountDto> WorkOrdersByStatus,
    IReadOnlyList<RevenuePointDto> LastDays);

public record StatusCountDto(WorkOrderStatus Status, int Count);

// ---------- Cierre de caja ----------

/// <summary>
/// Lo <b>cobrado</b> en un día: por forma de pago, por quién lo recibió y abono por abono.
/// </summary>
/// <remarks>
/// No es lo mismo que los ingresos del reporte, que son lo <b>facturado</b>. Una venta a
/// crédito suma allí el día que se emite y aquí el día que el cliente paga, y una factura de
/// hace tres meses que se abona hoy solo aparece aquí. Para cuadrar la caja al cerrar sirve
/// esto; para saber cuánto trabajó el taller, aquello.
///
/// La fuente son los abonos, que ya son la única verdad del dinero: nada que mantener al día.
/// </remarks>
public record CashCloseDto(
    /// <summary>El día del taller —no UTC—, a las 00:00 de su desplazamiento local.</summary>
    DateTimeOffset Day,
    string DayLabel,
    Guid? BranchId,
    string? BranchName,
    string Currency,
    decimal Total,
    int PaymentCount,
    IReadOnlyList<CashCloseMethodDto> ByMethod,
    IReadOnlyList<CashCloseReceiverDto> ByReceiver,
    IReadOnlyList<CashClosePaymentDto> Payments,
    /// <summary>
    /// Abonos del día que quedaron fuera porque su venta está anulada. Se informan en lugar de
    /// esconderlos: una caja que no dice lo que omitió no sirve para cuadrar.
    /// </summary>
    int VoidedCount,
    decimal VoidedAmount);

public record CashCloseMethodDto(PaymentMethod Method, decimal Total, int Count);

/// <summary>Cuánto recibió cada quien. Es la pregunta de a quién se le pide la caja.</summary>
public record CashCloseReceiverDto(string ReceiverName, decimal Total, int Count);

public record CashClosePaymentDto(
    DateTimeOffset PaidAt,
    string SaleNumber,
    string? CustomerName,
    string BranchName,
    PaymentMethod Method,
    string? Reference,
    string ReceiverName,
    decimal Amount);

// ---------- Estado de cuenta ----------

/// <summary>
/// Lo que un cliente debe hoy, factura por factura y con los abonos de cada una.
///
/// Es la respuesta a «¿cuánto le debo?», que hasta ahora había que armar a mano abriendo cada
/// venta. Solo trae las que tienen saldo: una factura pagada ya no es una cuenta pendiente, y
/// meterlas todas convertiría una hoja en un historial que nadie lee.
/// </summary>
public record CustomerStatementDto(
    Guid CustomerId,
    string CustomerName,
    /// <summary>
    /// El taller, para el encabezado de la página que abre el cliente: lo primero que ve tiene
    /// que ser la marca de su taller. <c>TenantLogoUrl</c> es relativa a la base de la API.
    /// </summary>
    string TenantName,
    string? TenantLogoUrl,
    string? TenantPhone,
    /// <summary>A nombre de quién salen sus facturas, si no es a su propio nombre.</summary>
    string? BillingName,
    string? TaxId,
    string Phone,
    string Currency,
    /// <summary>El corte: un estado de cuenta es de un momento, no de siempre.</summary>
    DateTimeOffset AsOf,
    decimal Total,
    /// <summary>De lo anterior, cuánto ya venció.</summary>
    decimal Overdue,
    IReadOnlyList<StatementSaleDto> Sales);

public record StatementSaleDto(
    string Number,
    string? WorkOrderNumber,
    string BranchName,
    DateTimeOffset SaleDate,
    DateTimeOffset? DueDate,
    bool IsOverdue,
    decimal Total,
    decimal AmountPaid,
    decimal Balance,
    IReadOnlyList<StatementPaymentDto> Payments);

/// <summary>
/// Un abono como lo ve el cliente: cuándo, cómo y cuánto. Sin quién lo recibió, que es un dato
/// interno de quién estaba en caja.
/// </summary>
public record StatementPaymentDto(
    DateTimeOffset PaidAt,
    PaymentMethod Method,
    string? Reference,
    decimal Amount);

public interface ISaleService
{
    Task<PagedResult<SaleListItemDto>> ListAsync(SaleQuery query, CancellationToken ct = default);
    Task<SaleDetailDto> GetAsync(Guid id, CancellationToken ct = default);

    /// <summary>Venta directa de mostrador.</summary>
    Task<SaleDetailDto> CreateAsync(CreateSaleRequest request, CancellationToken ct = default);

    /// <summary>Cierra la orden y genera la venta con los repuestos consumidos y la mano de obra.</summary>
    Task<SaleDetailDto> CloseWorkOrderAsync(
        CloseWorkOrderRequest request, CancellationToken ct = default);

    /// <summary>Anula la venta y devuelve los repuestos a la bodega. No la borra.</summary>
    Task<SaleDetailDto> VoidAsync(Guid id, VoidSaleRequest request, CancellationToken ct = default);

    /// <summary>La factura en PDF, para imprimirla o mandarla por WhatsApp.</summary>
    Task<byte[]> PdfAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// La carta de venta del vehículo de esa venta: el papel que el comprador se lleva para
    /// el traspaso. Solo en los talleres que venden vehículos.
    /// </summary>
    Task<byte[]> LetterPdfAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// La factura de una orden, resuelta por el token de su enlace de seguimiento. Es el PDF
    /// que el cliente descarga desde esa página, sin sesión.
    /// </summary>
    Task<byte[]> InvoicePdfByOrderTokenAsync(Guid token, CancellationToken ct = default);

    /// <summary>Registra un abono. Nunca por encima del saldo.</summary>
    Task<SaleDetailDto> RegisterPaymentAsync(
        Guid id, RegisterPaymentRequest request, CancellationToken ct = default);

    /// <summary>Borra un abono mal capturado. Es una corrección, no una devolución.</summary>
    Task<SaleDetailDto> RemovePaymentAsync(Guid id, Guid paymentId, CancellationToken ct = default);

    /// <summary>Lo que un cliente debe hoy, factura por factura y con sus abonos.</summary>
    Task<CustomerStatementDto> StatementAsync(Guid customerId, CancellationToken ct = default);

    /// <summary>El estado de cuenta en PDF, para imprimirlo o mandarlo.</summary>
    Task<byte[]> StatementPdfAsync(Guid customerId, CancellationToken ct = default);

    /// <summary>El enlace de WhatsApp con el mensaje ya escrito y el enlace público dentro.</summary>
    Task<WhatsAppLinkDto> StatementLinkAsync(Guid customerId, CancellationToken ct = default);

    /// <summary>El estado de cuenta desde el enlace público, sin sesión.</summary>
    Task<CustomerStatementDto> StatementPublicAsync(Guid token, CancellationToken ct = default);

    Task<byte[]> StatementPdfPublicAsync(Guid token, CancellationToken ct = default);

    /// <summary>El logo del taller detrás de un token de estado de cuenta, para la página pública.</summary>
    Task<TenantLogo?> StatementLogoPublicAsync(Guid token, CancellationToken ct = default);
}

/// <summary>
/// Cuánto se tarda cada técnico. Sale de los tramos del cronómetro de la orden, así que no
/// cuenta las noches ni los días que el carro esperó un repuesto.
/// </summary>
/// <param name="Rows">Una fila por técnico, el que más trabajó arriba.</param>
/// <param name="Orders">
/// Las órdenes del rango con lo que llevan: es donde se ve el trabajo que se fue de tiempo.
/// </param>
public record TechnicianTimeReportDto(
    DateTimeOffset From,
    DateTimeOffset To,
    int TotalMinutes,
    IReadOnlyList<TechnicianTimeRowDto> Rows,
    IReadOnlyList<WorkOrderTimeRowDto> Orders);

/// <param name="AutoClosed">
/// Cuántos tramos cerró el sistema porque nadie los paró. Se dice: ese tiempo es un techo,
/// no el dato exacto.
/// </param>
public record TechnicianTimeRowDto(
    Guid UserId,
    string Name,
    int Orders,
    int Minutes,
    decimal BudgetedHours,
    int AutoClosed);

/// <param name="BudgetedHours">Las horas de sus pasos. Cero en el trabajo de precio fijo.</param>
public record WorkOrderTimeRowDto(
    Guid WorkOrderId,
    string Number,
    string AssetLabel,
    string Technicians,
    DateTimeOffset OpenedAt,
    int Minutes,
    decimal BudgetedHours,
    bool IsRunning);

public interface IReportService
{
    Task<RevenueReportDto> RevenueAsync(RevenueQuery query, CancellationToken ct = default);
    Task<DashboardDto> DashboardAsync(Guid? branchId, CancellationToken ct = default);

    /// <summary>Cuánto tiempo lleva cada técnico, y en qué órdenes se fue.</summary>
    Task<TechnicianTimeReportDto> TechnicianTimeAsync(
        RevenueQuery query, CancellationToken ct = default);

    /// <summary>Las ventas del rango en CSV, para abrirlo en Excel.</summary>
    Task<byte[]> RevenueCsvAsync(RevenueQuery query, CancellationToken ct = default);

    /// <summary>Lo cobrado en un día, para cuadrar la caja al cerrar. Hoy si no se indica día.</summary>
    Task<CashCloseDto> CashCloseAsync(
        DateTimeOffset? day, Guid? branchId, CancellationToken ct = default);

    /// <summary>El mismo cierre en PDF, que es como se archiva o se firma.</summary>
    Task<byte[]> CashClosePdfAsync(
        DateTimeOffset? day, Guid? branchId, CancellationToken ct = default);

    /// <summary>
    /// El libro de ventas de un mes, factura por factura, para el contador: fecha, número
    /// fiscal, CAI, RTN, exento, gravado, ISV y total. Incluye las anuladas, marcadas.
    /// </summary>
    Task<byte[]> SalesBookCsvAsync(
        int year, int month, Guid? branchId, CancellationToken ct = default);
}
