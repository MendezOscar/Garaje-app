namespace Garaj.Domain.Enums;

/// <summary>
/// Con qué trabaja el taller. Decide qué se da de alta —vehículos o equipos— y qué
/// pantallas se habilitan. Nace en <see cref="Vehicles"/>: es lo que hacen los talleres
/// que ya están trabajando, y nadie tiene que ir a configurar nada para seguir igual.
/// </summary>
public enum WorkshopKind
{
    Vehicles = 1,
    Equipment = 2
}

public enum VehicleType
{
    Car = 1,
    Motorcycle = 2
}

/// <summary>Qué es lo que entró al taller: el vehículo de siempre o un equipo.</summary>
public enum AssetKind
{
    Vehicle = 1,
    Equipment = 2
}

/// <summary>Estado del requerimiento que entra al taller, antes de convertirse en orden de trabajo.</summary>
public enum ServiceRequestStatus
{
    Pending = 1,
    Quoted = 2,
    Approved = 3,
    Rejected = 4,
    Converted = 5
}

/// <summary>
/// Flujo normal: Received → Diagnosing → WaitingApproval → WaitingParts → InProgress → Testing → Ready → Delivered.
/// Las transiciones válidas se validan en <c>WorkOrderStatusTransitions</c>.
/// </summary>
public enum WorkOrderStatus
{
    Received = 1,
    Diagnosing = 2,
    WaitingApproval = 3,
    WaitingParts = 4,
    InProgress = 5,
    Testing = 6,
    Ready = 7,
    Delivered = 8,
    Cancelled = 9
}

/// <summary>
/// Los pasos opcionales del flujo de una orden. Cada taller enciende los que usa.
/// </summary>
/// <remarks>
/// Recibida, En proceso, Entregada y Cancelada no están aquí: son el esqueleto y no se
/// apagan. En proceso tampoco, aunque se parezca a un paso: es a donde vuelve una orden
/// reabierta y donde se para la que se detiene.
///
/// Es una máscara y no cinco columnas porque se lee siempre entera —calcular los estados
/// siguientes necesita las cinco— y porque así el taller que mañana quiera otro paso no
/// cuesta otra migración.
/// </remarks>
[Flags]
public enum WorkOrderSteps
{
    None = 0,
    Diagnosing = 1,
    WaitingApproval = 2,
    WaitingParts = 4,
    Testing = 8,
    Ready = 16,

    /// <summary>Como nace un taller y como se quedan los que ya estaban: el flujo completo.</summary>
    All = Diagnosing | WaitingApproval | WaitingParts | Testing | Ready
}

/// <summary>
/// Cómo se le paga a un técnico. Son las tres formas que se usan en un taller, y la cuarta
/// —sin definir— es como nace: mientras el taller no lo decida, el sistema no propone nada.
/// </summary>
public enum TechnicianPayMode
{
    Undefined = 0,

    /// <summary>Sueldo fijo por periodo.</summary>
    Fixed = 1,

    /// <summary>Un porcentaje de la mano de obra que generó.</summary>
    Percentage = 2,

    /// <summary>Por hora trabajada, de las que se registran en los pasos.</summary>
    Hourly = 3
}

/// <summary>
/// En qué se le va la plata al taller. Lista fija y corta a propósito: con categorías libres
/// el mismo gasto termina escrito de tres formas —«luz», «Luz», «energía eléctrica»— y el
/// estado de resultados deja de poder compararse contra el mes pasado.
/// </summary>
/// <remarks>
/// La compra de repuestos para bodega **no** está aquí y es deliberado: eso es inventario,
/// no gasto, y se vuelve costo recién cuando se vende. Registrarla en los dos lados contaría
/// la misma plata dos veces y la utilidad saldría menor de lo que es.
/// </remarks>
public enum ExpenseCategory
{
    Salaries = 1,
    Rent = 2,

    /// <summary>Agua, luz, internet, teléfono.</summary>
    Utilities = 3,

    /// <summary>Herramienta y equipo del taller.</summary>
    Tools = 4,

    Transport = 5,
    TaxesAndPermits = 6,
    Advertising = 7,

    /// <summary>Mantenimiento del local.</summary>
    Maintenance = 8,

    Other = 9
}

/// <summary>
/// En qué va un reclamo. Nace abierto y termina de una de tres formas, porque son las tres
/// cosas que de verdad pasan: se repara sin cobrar, se repara cobrando, o no procede.
/// </summary>
public enum ClaimStatus
{
    Open = 1,

    /// <summary>Se reparó sin cobrarle: entraba en la garantía.</summary>
    RepairedUnderWarranty = 2,

    /// <summary>Se reparó, pero se le cobró: no entraba, o ya había vencido.</summary>
    RepairedAndCharged = 3,

    /// <summary>No procede. La razón se escribe: es lo que se lee cuando el cliente insiste.</summary>
    Rejected = 4
}

/// <summary>
/// Cuánta gasolina traía al entrar. En cuartos y no en litros: es lo que se lee de la aguja
/// con el carro delante, y lo que después se puede comparar al entregarlo.
/// </summary>
public enum FuelLevel
{
    Unknown = 0,
    Empty = 1,
    Quarter = 2,
    Half = 3,
    ThreeQuarters = 4,
    Full = 5
}

public enum MediaOwnerType
{
    ServiceRequest = 1,
    WorkOrder = 2,
    WorkOrderTask = 3,

    /// <summary>Fotos del daño que justifican el presupuesto. Las ve el cliente en su link.</summary>
    Quote = 4,

    /// <summary>La foto del comprobante del gasto. Es lo que lo respalda.</summary>
    Expense = 5,

    /// <summary>
    /// Cómo entró el vehículo o el equipo, fotografiado al recibirlo. El dueño es la orden,
    /// igual que en <see cref="WorkOrder"/>: la recepción es una por orden.
    ///
    /// Van aparte de las fotos del proceso porque contestan otra pregunta —«¿ese rayón ya
    /// venía?»— y porque son las que tienen que salir en la ficha de recepción, no las que
    /// se tomaron tres días después con el motor abierto.
    /// </summary>
    Reception = 6,

    /// <summary>
    /// La foto de la serie de una moto armada. Es la prueba de que esa moto existió y de que
    /// la serie que se cobró es la que estaba en el chasis.
    /// </summary>
    MotorcycleAssembly = 7
}

/// <summary>De qué es un corte del armado: de lo que se factura o de lo que se paga.</summary>
public enum AssemblySettlementKind
{
    /// <summary>Lo que se le cobró al contratista por un periodo.</summary>
    Billing = 1,

    /// <summary>Lo que se le pagó a un técnico por un periodo.</summary>
    TechnicianPay = 2
}

public enum StockMovementType
{
    In = 1,
    Out = 2,
    Adjustment = 3,
    TransferIn = 4,
    TransferOut = 5
}

public enum QuoteStatus
{
    Draft = 1,
    Sent = 2,
    Approved = 3,
    Rejected = 4,
    Expired = 5
}

/// <summary>
/// Cómo se cobra la mano de obra de una orden. Son excluyentes a propósito: mezclar precios
/// por paso con un total global deja dos maneras de sumar lo mismo y ninguna confiable.
/// </summary>
public enum LaborMode
{
    /// <summary>Cada paso lleva un servicio del catálogo y la orden cobra la suma.</summary>
    Catalog = 1,

    /// <summary>Los pasos van sueltos, sin precio, y se cobra un total escrito a mano.</summary>
    Manual = 2
}

/// <summary>Distingue ingresos por repuestos de ingresos por mano de obra en cotizaciones y ventas.</summary>
public enum LineType
{
    Part = 1,
    Labor = 2,

    /// <summary>
    /// El vehículo mismo, en el taller que además vende. No sale de la bodega —no es un
    /// repuesto con existencia— ni es trabajo de nadie, y en la factura tiene que decir lo
    /// que es. En los reportes cuenta como mercadería, junto a los repuestos: lo que no
    /// puede pasar es que quede fuera de los dos y el total deje de cuadrar.
    /// </summary>
    Vehicle = 3
}

public enum PaymentMethod
{
    Cash = 1,
    Card = 2,
    Transfer = 3,
    Other = 4
}

/// <summary>
/// Motivo del aviso. Determina el ícono y a qué pantalla lleva al tocarlo, así que los
/// valores no se reordenan: los clientes ya publicados los guardan como enteros.
/// </summary>
/// <summary>
/// El plan contratado. Decide con qué topes <b>nace</b> el taller; no los impone después: lo
/// que manda en el día a día son <c>TechnicianLimit</c> y <c>DiagnosticsEnabled</c>, que se
/// ajustan taller por taller —el cliente que paga por un técnico de más no tiene que cambiar
/// de plan—.
/// </summary>
public enum SubscriptionPlan
{
    /// <summary>
    /// Los talleres de antes de que existieran los planes. Todo incluido y sin topes, porque
    /// es lo que se les ofreció: cambiarles el trato después sería cobrarles por algo que ya
    /// tenían. Es el valor cero para que la migración los deje como están.
    /// </summary>
    Legacy = 0,

    /// <summary>La operación completa del día a día, con tope de técnicos y sin diagnóstico.</summary>
    Basic = 1,

    /// <summary>Todo lo del Básico, sin tope de técnicos y con el módulo de diagnóstico.</summary>
    Pro = 2
}

public enum NotificationType
{
    ServiceRequestCreated = 1,
    WorkOrderAssigned = 2,
    WorkOrderStatusChanged = 3,
    QuoteSent = 4,
    QuoteAnswered = 5,
    AppointmentRequested = 6,
    AppointmentAnswered = 7,

    // Los que no nacen de un clic sino del calendario: los levanta el repaso diario.
    ServiceReminderDue = 8,
    WorkOrderStalled = 9,
    AppointmentTomorrow = 10,
    PaymentOverdue = 11,
    TimeOverBudget = 12,

    // Los que mueven la orden de una mano a la otra: el técnico termina el diagnóstico y le
    // toca al dueño valorar; el dueño carga repuestos o pasos y le vuelve a tocar al técnico.
    DiagnosisReady = 13,
    WorkOrderChanged = 14
}

/// <summary>
/// La franja del día en que se espera el vehículo. Son dos a propósito: un taller no cumple
/// una hora exacta —el carro de antes se atrasa— y prometerla solo sirve para quedar mal.
/// </summary>
public enum AppointmentSlot
{
    Morning = 1,
    Afternoon = 2
}

/// <summary>
/// Flujo de la cita: Solicitada → Confirmada → Atendida. Rechazada la cierra el taller;
/// Cancelada, el cliente desde su enlace.
/// </summary>
public enum AppointmentStatus
{
    Requested = 1,
    Confirmed = 2,
    Attended = 3,
    Rejected = 4,
    Cancelled = 5
}

/// <summary>De dónde salió la cita. Cambia qué datos trae y cuánto se puede confiar en ellos.</summary>
public enum AppointmentSource
{
    /// <summary>El enlace que el taller manda por WhatsApp. Sin sesión y sin padrón.</summary>
    PublicLink = 1,

    /// <summary>La app del cliente: trae su cliente y su vehículo de verdad.</summary>
    CustomerApp = 2,

    /// <summary>La anotó el taller, por teléfono o en el mostrador.</summary>
    Workshop = 3
}

public enum DevicePlatform
{
    Android = 1,
    IOS = 2,
    Web = 3
}

/// <summary>
/// Cómo está el taller con su mensualidad. Se calcula a partir de las fechas cada vez que se
/// pregunta —no se guarda— para que no dependa de ningún proceso nocturno que un día no corra.
/// </summary>
public enum SubscriptionState
{
    /// <summary>Pagado, o con acuerdo de pago vigente. Trabaja sin estorbo.</summary>
    Active = 1,

    /// <summary>Le quedan pocos días. Trabaja igual, pero el Dueño ve el aviso.</summary>
    DueSoon = 2,

    /// <summary>Se pasó la fecha pero está dentro de los días de tolerancia. Sigue trabajando.</summary>
    Grace = 3,

    /// <summary>Vencido: consulta todo lo suyo, pero no puede crear ni facturar.</summary>
    ReadOnly = 4,

    /// <summary>Suspendido a mano por nosotros. No entra.</summary>
    Suspended = 5
}

/// <summary>
/// En qué estado reportó el vehículo un código de falla. Son las tres memorias del OBD2 y no
/// significan lo mismo para quien repara: una falla confirmada se atiende hoy, una pendiente
/// puede ser un falso positivo de un solo arranque.
/// </summary>
public enum DtcStatus
{
    /// <summary>Confirmada: el vehículo la vio repetirse y encendió la luz del motor.</summary>
    Stored = 1,

    /// <summary>Pendiente: se vio una vez y espera confirmación en el siguiente ciclo.</summary>
    Pending = 2,

    /// <summary>
    /// Permanente: la grabó el vehículo y no se borra con el escáner; solo desaparece cuando
    /// el propio vehículo comprueba que la falla ya no está. Es la que delata un borrado.
    /// </summary>
    Permanent = 3
}

/// <summary>
/// Para qué se llamó al modelo. Es lo que decide cuántos créditos cuesta y permite separar el
/// consumo por función cuando haya que decidir cuál apagar.
/// </summary>
public enum AssistantFeature
{
    /// <summary>Proponer los pasos y repuestos de un diagnóstico. Vale 1 crédito.</summary>
    WorkSteps = 1,

    /// <summary>La lectura semanal del negocio. No gasta créditos del taller: la manda él.</summary>
    BusinessReading = 2,

    /// <summary>La consulta del técnico con la orden abierta. Vale 5 créditos.</summary>
    TechnicianQuery = 3
}

/// <summary>
/// En qué quedó una propuesta. Nada de lo que escribe el asistente se guarda solo: nace como
/// borrador y solo un humano la convierte en pasos de la orden.
/// </summary>
public enum AssistantProposalStatus
{
    Draft = 1,
    Accepted = 2,
    Discarded = 3
}

/// <summary>Cada cuánto se mira el negocio. La semanal es la que se lee; la mensual, la que se guarda.</summary>
public enum BusinessReadingKind
{
    Weekly = 1,
    Monthly = 2
}
