using Garaj.Application.Common;
using Garaj.Application.Notifications;
using Garaj.Application.Platform;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Garaj.Api.Services;

namespace Garaj.Api.Controllers;

/// <summary>
/// Lo nuestro: los talleres como clientes y su mensualidad. Solo entra el perfil Plataforma,
/// que no pertenece a ningún taller y no puede leer los datos de ninguno.
/// </summary>
/// <remarks>
/// El usuario de plataforma <b>no se crea desde aquí</b>, sino con
/// <c>dotnet run --project src/Garaj.Api -- create-platform-user …</c>. Es a propósito: si el
/// panel pudiera crear otro, bastaría una sesión robada para fabricarse llaves maestras nuevas.
/// </remarks>
[ApiController]
[Authorize(Policy = AppPolicies.PlatformOnly)]
[Route("api/platform/tenants")]
public class PlatformController(IPlatformService service, IRepasoDeAvisos repaso) : ControllerBase
{
    /// <summary>
    /// Corre ahora mismo el repaso de avisos del calendario, sin esperar a la hora de la
    /// mañana. Es para probarlo: lo que ya se avisó no se repite, así que correrlo de más
    /// no molesta a nadie.
    /// </summary>
    [HttpPost("~/api/platform/repaso-de-avisos")]
    public async Task<IActionResult> RepasoDeAvisos(CancellationToken ct)
    {
        await repaso.PasarAsync(ct);
        return NoContent();
    }

    /// <summary>Los talleres, con lo que vence primero arriba.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<PlatformTenantDto>>> List(CancellationToken ct)
        => Ok(await service.ListAsync(ct));

    /// <summary>
    /// Cómo está usando GarajApp cada taller en los últimos <c>days</c> días (7 a 365, 30 por
    /// omisión). El que menos se mueve sale primero: es la lista de a quién hay que llamar.
    /// </summary>
    [HttpGet("~/api/platform/usage")]
    public async Task<ActionResult<IReadOnlyList<PlatformUsageDto>>> Usage(
        CancellationToken ct, int days = 30)
        => Ok(await service.UsageAsync(days, ct));

    /// <summary>Lo cobrado en un mes por mensualidades. Sin año ni mes, el mes corriente.</summary>
    [HttpGet("~/api/platform/collected")]
    public async Task<ActionResult<CollectedDto>> Collected(CancellationToken ct, int? year = null, int? month = null)
        => Ok(await service.CollectedAsync(year, month, ct));

    /// <summary>La ficha de cobro de un taller con su historial de pagos.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<PlatformTenantDetailDto>> Get(Guid id, CancellationToken ct)
        => Ok(await service.GetAsync(id, ct));

    /// <summary>
    /// Da de alta el taller, su primera sucursal y el usuario Dueño. La contraseña vuelve una
    /// sola vez en la respuesta: no se guarda en claro y no hay forma de volver a consultarla.
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<CreatedTenantDto>> Create(
        CreateTenantRequest request, CancellationToken ct)
        => Ok(await service.CreateTenantAsync(request, ct));

    /// <summary>
    /// Le crea un Dueño a un taller que ya existe. Es el rescate cuando el taller se quedó sin
    /// nadie que pueda entrar —perdió la contraseña, borró su cuenta desde la app, se fue del
    /// negocio—: sus datos están intactos, pero desde adentro no hay forma de abrirlo.
    /// </summary>
    [HttpPost("{id:guid}/owner")]
    public async Task<ActionResult<CreatedTenantDto>> CreateOwner(
        Guid id, CreateOwnerRequest request, CancellationToken ct)
        => Ok(await service.CreateOwnerAsync(id, request, ct));

    /// <summary>Registra el pago del mes y corre la fecha de vencimiento.</summary>
    /// <summary>Los usuarios del taller, para auxiliarlo cuando llama.</summary>
    [HttpGet("{id:guid}/users")]
    public async Task<ActionResult<IReadOnlyList<PlatformUserDto>>> Users(
        Guid id, CancellationToken ct)
        => Ok(await service.UsersAsync(id, ct));

    /// <summary>
    /// Contraseña nueva para un usuario del taller. Es el último recurso, y existe porque
    /// cuando el que no puede entrar es el Dueño no hay nadie dentro que pueda ayudarlo.
    /// </summary>
    [HttpPost("{id:guid}/users/{userId:guid}/password")]
    public async Task<ActionResult<ResetUserPasswordResultDto>> ResetUserPassword(
        Guid id, Guid userId, ResetUserPasswordRequest request, CancellationToken ct)
        => Ok(await service.ResetUserPasswordAsync(id, userId, request, ct));

    [HttpPost("{id:guid}/payments")]
    public async Task<ActionResult<PlatformTenantDetailDto>> RegisterPayment(
        Guid id, RegisterPaymentRequest request, CancellationToken ct)
        => Ok(await service.RegisterPaymentAsync(id, request, ct));

    /// <summary>
    /// Anula un pago registrado por error: devuelve el vencimiento a donde estaba y anula el
    /// documento que hubiera dejado. No lo borra: el historial de cobro es lo que contesta
    /// «¿yo ya te pagué junio?».
    /// </summary>
    /// <summary>
    /// Le emite el documento a un pago que se registró sin él. Consume un número igual que
    /// cualquier otra emisión, y se niega si ese pago ya tiene el suyo o está anulado.
    /// </summary>
    [HttpPost("{id:guid}/payments/{paymentId:guid}/invoice")]
    public async Task<ActionResult<PlatformTenantDetailDto>> IssuePaymentInvoice(
        Guid id, Guid paymentId, IssuePaymentInvoiceRequest request, CancellationToken ct)
        => Ok(await service.IssuePaymentInvoiceAsync(id, paymentId, request, ct));

    [HttpPost("{id:guid}/payments/{paymentId:guid}/void")]
    public async Task<ActionResult<PlatformTenantDetailDto>> VoidPayment(
        Guid id, Guid paymentId, VoidPaymentRequest request, CancellationToken ct)
        => Ok(await service.VoidPaymentAsync(id, paymentId, request, ct));

    /// <summary>
    /// Corrige la ficha del taller: nombre, razón social, RTN y contactos. Es lo que sale
    /// impreso en la factura que le emitimos.
    /// </summary>
    [HttpPut("{id:guid}")]
    public async Task<ActionResult<PlatformTenantDto>> Update(
        Guid id, UpdateTenantRequest request, CancellationToken ct)
        => Ok(await service.UpdateTenantAsync(id, request, ct));

    /// <summary>
    /// Le regala meses al taller que no puede pagar: corre el vencimiento sin dinero y sin
    /// documento, y queda en el historial como cortesía.
    /// </summary>
    [HttpPost("{id:guid}/courtesy")]
    public async Task<ActionResult<PlatformTenantDetailDto>> GrantCourtesy(
        Guid id, GrantCourtesyRequest request, CancellationToken ct)
        => Ok(await service.GrantCourtesyAsync(id, request, ct));

    /// <summary>Acuerdo de pago: el taller sigue trabajando hasta la fecha acordada.</summary>
    [HttpPut("{id:guid}/agreement")]
    public async Task<ActionResult<PlatformTenantDto>> SetAgreement(
        Guid id, PaymentAgreementRequest request, CancellationToken ct)
        => Ok(await service.SetAgreementAsync(id, request, ct));

    [HttpDelete("{id:guid}/agreement")]
    public async Task<ActionResult<PlatformTenantDto>> ClearAgreement(Guid id, CancellationToken ct)
        => Ok(await service.ClearAgreementAsync(id, ct));

    /// <summary>Cambia plan, cuota, vencimiento y días de gracia.</summary>
    [HttpPut("{id:guid}/subscription")]
    public async Task<ActionResult<PlatformTenantDto>> UpdateSubscription(
        Guid id, UpdateSubscriptionRequest request, CancellationToken ct)
        => Ok(await service.UpdateSubscriptionAsync(id, request, ct));

    /// <summary>Suspender corta el acceso entero: el taller ni entra. Es el último recurso.</summary>
    /// <summary>Corrige con qué trabaja el taller. Se fija al darlo de alta.</summary>
    [HttpPut("{id:guid}/works-with")]
    public async Task<ActionResult<PlatformTenantDto>> SetWorksWith(
        Guid id, SetWorksWithRequest request, CancellationToken ct)
        => Ok(await service.SetWorksWithAsync(id, request.WorksWith, ct));

    [HttpPost("{id:guid}/suspend")]
    public async Task<ActionResult<PlatformTenantDto>> Suspend(Guid id, CancellationToken ct)
        => Ok(await service.SetActiveAsync(id, false, ct));

    [HttpPost("{id:guid}/reactivate")]
    public async Task<ActionResult<PlatformTenantDto>> Reactivate(Guid id, CancellationToken ct)
        => Ok(await service.SetActiveAsync(id, true, ct));
}

/// <summary>
/// Nuestra facturación: quiénes somos en el documento, nuestro CAI y las facturas emitidas.
/// </summary>
/// <remarks>
/// La factura no se emite desde aquí: nace con el pago, en
/// <c>POST /api/platform/tenants/{id}/payments</c>. Esto es lo que se configura una vez y lo
/// que se consulta después.
/// </remarks>
[ApiController]
[Authorize(Policy = AppPolicies.PlatformOnly)]
[Route("api/platform/billing")]
public class PlatformBillingController(IPlatformBillingService service) : ControllerBase
{
    /// <summary>Los datos del emisor y el rango autorizado vigente, si lo hay.</summary>
    [HttpGet("settings")]
    public async Task<ActionResult<PlatformSettingsDto>> Settings(CancellationToken ct)
        => Ok(await service.GetSettingsAsync(ct));

    [HttpPut("settings")]
    public async Task<ActionResult<PlatformSettingsDto>> SaveSettings(
        SavePlatformSettingsRequest request, CancellationToken ct)
        => Ok(await service.SaveSettingsAsync(request, ct));

    /// <summary>Registra el CAI nuevo del SAR y da de baja el anterior.</summary>
    [HttpPost("fiscal-range")]
    public async Task<ActionResult<PlatformSettingsDto>> SaveFiscalRange(
        SavePlatformFiscalRangeRequest request, CancellationToken ct)
        => Ok(await service.SaveFiscalRangeAsync(request, ct));

    [HttpGet("invoices/{id:guid}")]
    public async Task<ActionResult<SubscriptionInvoiceDto>> Invoice(Guid id, CancellationToken ct)
        => Ok(await service.GetInvoiceAsync(id, ct));

    /// <summary>El PDF, para mandárselo al taller por WhatsApp o por correo.</summary>
    [HttpGet("invoices/{id:guid}.pdf")]
    [EnableRateLimiting(RateLimits.Documento)]
    public async Task<IActionResult> InvoicePdf(Guid id, CancellationToken ct)
    {
        var factura = await service.GetInvoiceAsync(id, ct);
        var pdf = await service.InvoicePdfAsync(id, ct);

        return File(pdf, "application/pdf", $"{factura.Number}.pdf");
    }

    /// <summary>
    /// Los documentos emitidos, para encontrar uno suelto: por número, por cliente o por RTN.
    /// </summary>
    [HttpGet("invoices")]
    public async Task<ActionResult<PagedResult<InvoiceListItemDto>>> Invoices(
        [FromQuery] InvoiceQuery query, CancellationToken ct)
        => Ok(await service.InvoicesAsync(query, ct));

    /// <summary>
    /// Emite un documento a mano: el servicio que todavía no está integrado, y la factura
    /// suelta. Consume un número igual que cualquier otra emisión.
    /// </summary>
    [HttpPost("invoices")]
    public async Task<ActionResult<SubscriptionInvoiceDto>> IssueByHand(
        IssueFromConsoleRequest request, CancellationToken ct)
        => Ok(await service.IssueFromConsoleAsync(request, ct));

    // ---------- El libro de ventas ----------

    /// <summary>
    /// Lo que entró en el año por los tres servicios, mes a mes y por servicio. Es el control
    /// propio: entran los comprobantes y se suma el neto. No es el libro de ventas.
    /// </summary>
    [HttpGet("income")]
    public async Task<ActionResult<IncomeDto>> Income(int year, CancellationToken ct)
        => Ok(await service.IncomeAsync(year, ct));

    /// <summary>
    /// El libro del mes: las facturas con CAI de todos los servicios, con sus totales y con
    /// los números que se tomaron y no llegaron a documento. Los comprobantes no entran.
    /// </summary>
    [HttpGet("sales-book")]
    public async Task<ActionResult<SalesBookDto>> SalesBook(
        int year, int month, CancellationToken ct, Guid? productId = null)
        => Ok(await service.SalesBookAsync(year, month, productId, ct));

    /// <summary>El mismo libro en Excel, que es como lo quiere el contador.</summary>
    [HttpGet("sales-book.xlsx")]
    [EnableRateLimiting(RateLimits.Documento)]
    public async Task<IActionResult> SalesBookSheet(
        int year, int month, CancellationToken ct, Guid? productId = null)
    {
        var hoja = await service.SalesBookSheetAsync(year, month, productId, ct);

        return File(
            hoja,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"Libro de ventas {year}-{month:D2}.xlsx");
    }

    // ---------- Los servicios que cobramos ----------

    /// <summary>Los servicios, con cuántos documentos lleva cada uno.</summary>
    [HttpGet("products")]
    public async Task<ActionResult<IReadOnlyList<PlatformProductDto>>> Products(CancellationToken ct)
        => Ok(await service.ProductsAsync(ct));

    [HttpPost("products")]
    public async Task<ActionResult<PlatformProductDto>> CreateProduct(
        SavePlatformProductRequest request, CancellationToken ct)
        => Ok(await service.SaveProductAsync(null, request, ct));

    [HttpPut("products/{id:guid}")]
    public async Task<ActionResult<PlatformProductDto>> UpdateProduct(
        Guid id, SavePlatformProductRequest request, CancellationToken ct)
        => Ok(await service.SaveProductAsync(id, request, ct));

    /// <summary>
    /// Le da una llave nueva al servicio y deja la anterior sin valor. <b>La llave vuelve en
    /// claro una sola vez</b>: no queda guardada, igual que la contraseña de un taller nuevo.
    /// </summary>
    [HttpPost("products/{id:guid}/key")]
    public async Task<ActionResult<NewApiKeyDto>> RotateKey(Guid id, CancellationToken ct)
        => Ok(await service.RotateApiKeyAsync(id, ct));

    /// <summary>Anula el documento. El pago queda: el dinero entró igual.</summary>
    [HttpPost("invoices/{id:guid}/void")]
    public async Task<ActionResult<SubscriptionInvoiceDto>> VoidInvoice(
        Guid id, VoidInvoiceRequest request, CancellationToken ct)
        => Ok(await service.VoidInvoiceAsync(id, request, ct));
}
