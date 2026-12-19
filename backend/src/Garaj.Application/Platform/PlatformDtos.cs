using Garaj.Application.Common;
using Garaj.Domain.Enums;

namespace Garaj.Application.Platform;

/// <summary>
/// Un taller visto desde nuestro lado: no lo que hace, sino cómo va con la mensualidad.
/// </summary>
/// <remarks>
/// Nótese lo que <b>no</b> lleva: ni una orden, ni un cliente, ni un peso facturado. El usuario
/// de plataforma administra el cobro; el trabajo del taller es del taller.
/// </remarks>
/// <param name="State">`Active`, `DueSoon`, `Grace`, `ReadOnly` o `Suspended`, ya calculado.</param>
/// <param name="LastPaymentOn">Cuándo pagó por última vez, o null si nunca.</param>
public record PlatformTenantDto(
    Guid Id,
    string Name,
    string? LegalName,
    string? Phone,
    string? Email,
    string? PlanName,
    decimal MonthlyFee,
    string Currency,
    DateOnly? PaidThrough,
    int GraceDays,
    DateOnly? UnblockedThrough,
    string? UnblockNote,
    bool IsActive,
    string State,
    int? DaysLeft,
    DateOnly? ReadOnlyOn,
    DateOnly? LastPaymentOn,
    int BranchCount,
    // Cuántos técnicos activos tiene. Es lo que el plan limita, y sin el número a la vista el
    // tope no se puede ni revisar ni cobrar.
    int TechnicianCount,
    DateTimeOffset CreatedAt,
    // El plan y los topes que de verdad rigen para este taller. El plan dice con cuáles nació;
    // estos dos son los que mandan, y se ajustan sin moverlo de plan.
    SubscriptionPlan Plan = SubscriptionPlan.Legacy,
    int? TechnicianLimit = null,
    /// <summary>Tope de sucursales activas. Null es sin tope.</summary>
    int? BranchLimit = null,
    bool DiagnosticsEnabled = false,
    /// <summary>
    /// El asistente, con sus créditos y su tope de gasto. Aquí sí sale el tope en lempiras:
    /// esta pantalla la vemos nosotros.
    /// </summary>
    bool AssistantEnabled = false,
    int AssistantCreditsPerMonth = 0,
    int AssistantCreditsPerDay = 0,
    decimal AssistantMonthlyCapHnl = 0m,
    /// <summary>Lo que lleva gastado este mes, en lempiras. Sin esto el tope no se revisa.</summary>
    decimal AssistantSpentHnl = 0m,
    /// <summary>Con qué trabaja el taller. Lo decidimos nosotros, no él.</summary>
    WorkshopKind WorksWith = WorkshopKind.Vehicles,
    /// <summary>Su RTN, que es lo que lleva impreso la factura que le emitimos.</summary>
    string? TaxId = null,
    string? Address = null,
    /// <summary>
    /// El armado de motos. No sale de ningún plan: es un módulo de contrato, y por eso ni se
    /// enciende ni se apaga al mover al taller de plan.
    /// </summary>
    bool AssemblyEnabled = false,
    /// <summary>
    /// Si vende vehículos. Como el armado: no sale de ningún plan, se enciende por contrato.
    /// </summary>
    bool VehicleSalesEnabled = false);

public record PlatformTenantDetailDto(
    PlatformTenantDto Tenant,
    IReadOnlyList<SubscriptionPaymentDto> Payments);

/// <param name="InvoiceId">El documento que dejó este pago, o null si se registró sin emitir.</param>
public record SubscriptionPaymentDto(
    Guid Id,
    DateOnly PaidOn,
    decimal Amount,
    string Currency,
    string? Method,
    string? Reference,
    DateOnly CoversThrough,
    string? Note,
    DateTimeOffset CreatedAt,
    Guid? InvoiceId = null,
    string? InvoiceNumber = null,
    bool InvoiceIsFiscal = false,
    bool InvoiceIsVoided = false,
    bool IsVoided = false,
    string? VoidReason = null,
    /// <summary>Meses regalados, sin dinero de por medio: la fila se enseña como cortesía.</summary>
    bool IsCourtesy = false);

/// <summary>Deshacer un pago registrado por error. Se anula, no se borra.</summary>
public record VoidPaymentRequest(string Reason);

/// <summary>
/// Alta de un taller nuevo desde el panel. Los primeros cuatro campos son los mismos que pide
/// el comando de consola: por dentro es el mismo <c>TenantProvisioner</c>.
/// </summary>
/// <param name="PaidThrough">
/// Hasta cuándo queda pagado de entrada. Si se omite, un mes desde hoy: lo normal es que el
/// taller pague la instalación el día que se instala.
/// </param>
/// <param name="Password">
/// Contraseña del Dueño. Opcional a propósito: al instalar suele estar sentado al lado y
/// prefiere escribir la suya —se la lleva sabida y no hay papel que perder—, pero si no está,
/// se genera una y se entrega. Con cualquiera de las dos puede cambiarla después en Usuarios.
/// </param>
public record CreateTenantRequest(
    string Name,
    string OwnerEmail,
    string OwnerName,
    string BranchName,
    string? BranchCode = null,
    string? City = null,
    string? Address = null,
    string? LegalName = null,
    string? TaxId = null,
    string? Phone = null,
    string? Email = null,
    /// <summary>
    /// Qué plan contrata. De él salen la cuota sugerida, el tope de técnicos y si lleva
    /// diagnóstico; todo eso se puede ajustar después desde su ficha.
    /// </summary>
    SubscriptionPlan Plan = SubscriptionPlan.Basic,
    decimal MonthlyFee = 0,
    DateOnly? PaidThrough = null,
    int? GraceDays = null,
    string? Password = null,
    /// <summary>Con qué trabaja: vehículos o equipos. Se decide aquí, al darlo de alta.</summary>
    WorkshopKind WorksWith = WorkshopKind.Vehicles);

/// <summary>
/// La contraseña del Dueño se devuelve <b>una sola vez</b>, al crear —la haya escrito él o la
/// haya generado el sistema—: no se guarda en claro en ninguna parte y no hay forma de volver a
/// consultarla. Quien la crea la entrega y ya.
/// </summary>
public record CreatedTenantDto(Guid TenantId, Guid BranchId, string OwnerEmail, string Password);

/// <param name="Months">Cuántos meses cubre el pago. Casi siempre 1.</param>
/// <param name="PaidOn">Cuándo pagó el taller. Si se omite, hoy.</param>
/// <param name="Invoice">
/// Si el pago deja documento. Verdadero es lo normal; se apaga para registrar un pago viejo
/// que ya se facturó por fuera, o un ajuste que no se le entrega a nadie.
/// </param>
/// <param name="Fiscal">
/// Si el documento sale con CAI. Sin rango vigente no se puede y el servidor lo dice, en vez
/// de emitir en silencio un comprobante donde se esperaba una factura.
/// </param>
/// <param name="Lines">
/// Los conceptos. Vacío factura una sola línea «Mensualidad» por el neto del pago: es el 90%
/// de los casos, y escribir lo mismo todos los meses no es trabajo de nadie.
/// </param>
public record RegisterPaymentRequest(
    decimal Amount,
    DateOnly? PaidOn = null,
    string? Method = null,
    string? Reference = null,
    int Months = 1,
    string? Note = null,
    bool Invoice = true,
    bool Fiscal = false,
    IReadOnlyList<SaveInvoiceLineRequest>? Lines = null);

/// <summary>
/// Emitirle el documento a un pago que se registró sin él, porque el taller no lo pidió en su
/// momento y después sí.
/// </summary>
public record IssuePaymentInvoiceRequest(
    bool Fiscal = false,
    IReadOnlyList<SaveInvoiceLineRequest>? Lines = null,
    string? Note = null);

/// <summary>
/// Alta de un Dueño para un taller que ya existe. Es el rescate: si el único Dueño perdió la
/// contraseña, borró su cuenta desde la app o se fue del negocio, el taller queda con sus datos
/// intactos pero sin nadie que pueda entrar, y desde adentro no hay forma de arreglarlo.
/// </summary>
public record CreateOwnerRequest(string Email, string FullName, string? Password = null);

/// <summary>Un usuario del taller, como lo ve la plataforma para poder auxiliarlo.</summary>
public record PlatformUserDto(
    Guid Id,
    string Email,
    string FullName,
    string Role,
    bool IsActive,
    DateTimeOffset? LastLoginAt,
    /// <summary>Si está bloqueado ahora mismo por intentos fallidos.</summary>
    bool LockedOut);

/// <param name="Password">
/// La contraseña nueva. Vacía, se genera una y se devuelve: es lo normal, porque así no la
/// elige quien la está dictando por teléfono.
/// </param>
public record ResetUserPasswordRequest(string? Password = null);

/// <summary>Lo que se le dicta al taller. Vuelve una sola vez y no se guarda en ningún lado.</summary>
public record ResetUserPasswordResultDto(string Email, string Password);

/// <summary>
/// Regalarle meses al taller que no puede pagar, para conservarlo como cliente.
/// </summary>
/// <remarks>
/// No es un pago de cero: no deja documento, no cuenta como ingreso y queda marcado en el
/// historial. Corre el vencimiento desde donde estaba, igual que un pago —el que debe tres
/// meses y recibe uno sigue debiendo dos—: para que trabaje mientras tanto está el acuerdo
/// de pago, que es otra cosa.
/// </remarks>
/// <param name="Months">Cuántos meses se regalan. Entre 1 y 12.</param>
/// <param name="Reason">Por qué. Obligatorio: en dos meses nadie se acuerda.</param>
public record GrantCourtesyRequest(int Months, string Reason);

/// <summary>El acuerdo de pago: hasta cuándo se le suelta el freno y por qué.</summary>
public record PaymentAgreementRequest(DateOnly UnblockedThrough, string? Note);

/// <summary>
/// La ficha del taller como cliente nuestro: lo que sale impreso en la factura que le
/// emitimos. El Dueño edita la suya desde su panel; esto es para lo que nos toca a nosotros
/// —el RTN que nos dicta por teléfono, el nombre mal escrito el día del alta— sin tener que
/// pedirle que entre a arreglarlo.
/// </summary>
public record UpdateTenantRequest(
    string Name,
    string? LegalName,
    string? TaxId,
    string? Phone,
    string? Email,
    string? Address);

/// <param name="Plan">
/// El plan. <b>Cambiarlo reescribe los topes</b> con los de ese plan: es lo que se espera al
/// subir a alguien de Básico a Pro. Si solo se quiere mover un tope —el técnico de más que el
/// taller paga—, se deja el plan como está y se manda el número nuevo.
/// </param>
/// <param name="TechnicianLimit">
/// Tope de técnicos activos. Null es sin tope. Se ignora cuando el plan cambia en esta misma
/// llamada: ahí manda el plan.
/// </param>
public record UpdateSubscriptionRequest(
    SubscriptionPlan Plan,
    decimal MonthlyFee,
    DateOnly? PaidThrough,
    int GraceDays,
    int? TechnicianLimit = null,
    /// <summary>
    /// Tope de sucursales activas. Null es sin tope. Se ignora cuando el plan cambia en esta
    /// misma llamada: ahí manda el plan.
    /// </summary>
    int? BranchLimit = null,
    bool DiagnosticsEnabled = false,
    bool AssistantEnabled = false,
    int AssistantCreditsPerMonth = 0,
    int AssistantCreditsPerDay = 0,
    decimal AssistantMonthlyCapHnl = 0m,
    bool AssemblyEnabled = false,
    bool VehicleSalesEnabled = false);

/// <summary>
/// Lo que hacemos nosotros con nuestros clientes: darlos de alta, cobrarles y, si hace falta,
/// cortarles. Ninguna de estas operaciones toca datos de trabajo de ningún taller.
/// </summary>
public record SetWorksWithRequest(WorkshopKind WorksWith);

/// <summary>
/// Cómo está usando GarajApp un taller. Contesta tres cosas antes de llamar a nadie: si
/// entran, si trabajan adentro, y qué partes no tocan.
/// </summary>
/// <param name="UsersSignedIn">Cuántos de sus usuarios entraron en la ventana.</param>
/// <param name="InactiveUsers">
/// Los que dio de baja. Leído junto a las órdenes dice si reacomodó el taller o si se está
/// apagando.
/// </param>
/// <param name="LastLoginAt">La última vez que alguien del taller entró.</param>
/// <summary>
/// Lo que de verdad entró en un mes por mensualidades: los pagos registrados y no anulados.
/// Es la otra mitad de «cuánto deberíamos cobrar»: sin esto la pantalla dice lo que se
/// factura al mes, pero no lo que se depositó.
/// </summary>
public record CollectedDto(int Year, int Month, decimal Total, int Count);

public record PlatformUsageDto(
    Guid Id,
    string Name,
    bool IsActive,
    SubscriptionPlan Plan,
    int ActiveUsers,
    int InactiveUsers,
    int TechnicianCount,
    int UsersSignedIn,
    DateTimeOffset? LastLoginAt,
    int WorkOrders,
    int WorkOrdersEver,
    DateTimeOffset? LastWorkOrderAt,
    int Sales,
    decimal Billed,
    int Quotes,
    int Photos,
    int Scans,
    int AssistantCalls,
    int Appointments,
    int Motorcycles,
    /// <summary>Para llamarlo. Esta pantalla termina en una llamada: sin el número, no.</summary>
    string? Phone = null);

public interface IPlatformService
{
    Task<IReadOnlyList<PlatformTenantDto>> ListAsync(CancellationToken ct = default);

    /// <summary>
    /// El uso de cada taller en los últimos <paramref name="days"/> días. El que menos se
    /// mueve sale primero: es la lista de a quién hay que llamar.
    /// </summary>
    Task<IReadOnlyList<PlatformUsageDto>> UsageAsync(int days = 30, CancellationToken ct = default);

    /// <summary>Lo cobrado en un mes. Sin año ni mes, el mes corriente.</summary>
    Task<CollectedDto> CollectedAsync(int? year = null, int? month = null, CancellationToken ct = default);

    Task<PlatformTenantDetailDto> GetAsync(Guid tenantId, CancellationToken ct = default);

    Task<CreatedTenantDto> CreateTenantAsync(CreateTenantRequest request, CancellationToken ct = default);

    /// <summary>Le crea un Dueño nuevo a un taller existente. La contraseña vuelve una sola vez.</summary>
    Task<CreatedTenantDto> CreateOwnerAsync(
        Guid tenantId, CreateOwnerRequest request, CancellationToken ct = default);

    /// <summary>Los usuarios de un taller, para poder auxiliarlo cuando llama.</summary>
    Task<IReadOnlyList<PlatformUserDto>> UsersAsync(Guid tenantId, CancellationToken ct = default);

    /// <summary>
    /// Le pone contraseña nueva a un usuario de un taller. Es el último recurso: lo normal es
    /// que el Dueño se la cambie a su gente desde su propio panel.
    /// </summary>
    /// <remarks>
    /// Existe porque cuando el que no puede entrar es el <b>Dueño</b>, no hay nadie dentro de
    /// ese taller que pueda ayudarlo, y antes solo quedaba la línea de comandos contra la base
    /// de producción. Cierra sus sesiones abiertas y le quita el bloqueo por intentos.
    /// </remarks>
    Task<ResetUserPasswordResultDto> ResetUserPasswordAsync(
        Guid tenantId, Guid userId, ResetUserPasswordRequest request, CancellationToken ct = default);

    /// <summary>Registra el pago y corre la fecha de vencimiento. Cancela el acuerdo si lo había.</summary>
    /// <summary>
    /// Le emite el documento a un pago que no lo tiene. Consume un número igual que cualquier
    /// otra emisión, así que se niega si ese pago ya tiene el suyo.
    /// </summary>
    Task<PlatformTenantDetailDto> IssuePaymentInvoiceAsync(
        Guid tenantId, Guid paymentId, IssuePaymentInvoiceRequest request,
        CancellationToken ct = default);

    Task<PlatformTenantDetailDto> RegisterPaymentAsync(
        Guid tenantId, RegisterPaymentRequest request, CancellationToken ct = default);

    /// <summary>
    /// Le regala meses al taller: corre el vencimiento sin dinero y sin documento. Queda en el
    /// historial como cortesía, y se deshace anulándolo como cualquier otro movimiento.
    /// </summary>
    Task<PlatformTenantDetailDto> GrantCourtesyAsync(
        Guid tenantId, GrantCourtesyRequest request, CancellationToken ct = default);

    Task<PlatformTenantDto> SetAgreementAsync(
        Guid tenantId, PaymentAgreementRequest request, CancellationToken ct = default);

    /// <summary>Quita el acuerdo antes de tiempo: el taller vuelve a lo que digan sus fechas.</summary>
    Task<PlatformTenantDto> ClearAgreementAsync(Guid tenantId, CancellationToken ct = default);

    /// <summary>
    /// Corrige con qué trabaja el taller. Se fija al darlo de alta; esto es para el error de
    /// dedo del primer día, no para que un taller cambie de rubro con órdenes abiertas.
    /// </summary>
    Task<PlatformTenantDto> SetWorksWithAsync(
        Guid tenantId, WorkshopKind worksWith, CancellationToken ct = default);

    /// <summary>Corrige los datos del taller: nombre, razón social, RTN y contactos.</summary>
    Task<PlatformTenantDto> UpdateTenantAsync(
        Guid tenantId, UpdateTenantRequest request, CancellationToken ct = default);

    Task<PlatformTenantDto> UpdateSubscriptionAsync(
        Guid tenantId, UpdateSubscriptionRequest request, CancellationToken ct = default);

    /// <summary>Suspender corta el acceso entero, no solo la escritura: el taller ni entra.</summary>
    Task<PlatformTenantDto> SetActiveAsync(Guid tenantId, bool active, CancellationToken ct = default);

    /// <summary>
    /// Anula un pago registrado por error: devuelve el vencimiento a donde estaba y anula con
    /// él el documento que hubiera dejado.
    /// </summary>
    Task<PlatformTenantDetailDto> VoidPaymentAsync(
        Guid tenantId, Guid paymentId, VoidPaymentRequest request, CancellationToken ct = default);
}

/// <summary>
/// Lo nuestro como empresa: quiénes somos en el documento, nuestro CAI, y las facturas que le
/// entregamos a cada taller. Separado de <see cref="IPlatformService"/> —que administra el
/// cobro— porque esto es el papel, no la cuenta.
/// </summary>
public interface IPlatformBillingService
{
    Task<PlatformSettingsDto> GetSettingsAsync(CancellationToken ct = default);

    Task<PlatformSettingsDto> SaveSettingsAsync(
        SavePlatformSettingsRequest request, CancellationToken ct = default);

    /// <summary>
    /// Registra un rango autorizado nuevo y da de baja el anterior: emitir con dos rangos
    /// vivos es la forma de saltarse un número sin enterarse.
    /// </summary>
    Task<PlatformSettingsDto> SaveFiscalRangeAsync(
        SavePlatformFiscalRangeRequest request, CancellationToken ct = default);

    Task<SubscriptionInvoiceDto> GetInvoiceAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// El libro de ventas del mes: las facturas con CAI de todos los servicios, con sus
    /// totales y con los números que faltan. Los comprobantes no entran: el libro es la
    /// cuenta de los números autorizados.
    /// </summary>
    Task<SalesBookDto> SalesBookAsync(
        int year, int month, Guid? productId = null, CancellationToken ct = default);

    /// <summary>
    /// Lo que entró en el año por los tres servicios, mes a mes. Es el control propio, no el
    /// libro: acá entran también los comprobantes, y se suma el neto, sin el ISV.
    /// </summary>
    Task<IncomeDto> IncomeAsync(int year, CancellationToken ct = default);

    /// <summary>
    /// Los documentos emitidos, para encontrar uno suelto: por número, por cliente o por RTN.
    /// </summary>
    Task<PagedResult<InvoiceListItemDto>> InvoicesAsync(
        InvoiceQuery query, CancellationToken ct = default);

    /// <summary>
    /// Emite un documento desde la consola. Es el camino para el servicio que todavía no está
    /// integrado y para la factura suelta: aquí quien repite es una persona que ve lo que
    /// acaba de hacer, así que no lleva clave de idempotencia.
    /// </summary>
    Task<SubscriptionInvoiceDto> IssueFromConsoleAsync(
        IssueFromConsoleRequest request, CancellationToken ct = default);

    /// <summary>El mismo libro en hoja de cálculo, que es como lo quiere el contador.</summary>
    Task<byte[]> SalesBookSheetAsync(
        int year, int month, Guid? productId = null, CancellationToken ct = default);

    // ---------- Los servicios que cobramos ----------

    Task<IReadOnlyList<PlatformProductDto>> ProductsAsync(CancellationToken ct = default);

    Task<PlatformProductDto> SaveProductAsync(
        Guid? id, SavePlatformProductRequest request, CancellationToken ct = default);

    /// <summary>
    /// Le da una llave nueva al servicio y deja la anterior sin valor. Se devuelve en claro una
    /// sola vez: después solo queda su hash.
    /// </summary>
    Task<NewApiKeyDto> RotateApiKeyAsync(Guid productId, CancellationToken ct = default);

    /// <summary>
    /// Emite un documento a pedido del portal de un servicio. No hay sesión: la llave
    /// identifica al servicio, y <paramref name="idempotencyKey"/> hace que un reintento
    /// devuelva el mismo documento en vez de quemar otro número del SAR.
    /// </summary>
    Task<IssuedInvoiceDto> IssueAsync(
        string apiKey, string idempotencyKey, IssueInvoiceRequest request,
        CancellationToken ct = default);

    /// <summary>
    /// El PDF de un documento que emitió ese mismo servicio. El de otro servicio no existe para
    /// él: 404, no 403, para no confirmarle que hay un documento con ese id.
    /// </summary>
    Task<byte[]> InvoicePdfForProductAsync(
        string apiKey, Guid invoiceId, CancellationToken ct = default);

    /// <summary>El PDF que se le manda al taller por WhatsApp o por correo.</summary>
    Task<byte[]> InvoicePdfAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// Anula el documento. No lo borra ni toca el pago: el dinero entró igual, y un número
    /// autorizado que desaparece es el que el SAR viene a preguntar.
    /// </summary>
    Task<SubscriptionInvoiceDto> VoidInvoiceAsync(
        Guid id, VoidInvoiceRequest request, CancellationToken ct = default);
}
