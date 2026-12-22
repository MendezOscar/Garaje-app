using Garaj.Api.Services;
using Garaj.Application.Common;
using Garaj.Application.Media;
using Garaj.Application.Quotes;
using Garaj.Application.Sales;
using Garaj.Application.WorkOrders;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Garaj.Api.Controllers;

// Las políticas se acumulan: la del controlador se suma a la de cada acción, así que aquí va
// solo la sesión y cada acción pone la suya. Con OwnerOnly arriba, el Técnico quedaba fuera
// del listado por más que su acción dijera StaffOnly.
[ApiController]
[Authorize]
[Route("api/labor-services")]
public class LaborServicesController(ILaborServiceCatalog service) : ControllerBase
{
    /// <summary>El Técnico también lo consulta para asignar un servicio a un paso.</summary>
    [HttpGet]
    [Authorize(Policy = AppPolicies.StaffOnly)]
    public async Task<ActionResult<IReadOnlyList<LaborServiceDto>>> List(
        [FromQuery] bool includeInactive, CancellationToken ct)
        => Ok(await service.ListAsync(includeInactive, ct));

    /// <summary>Los precios los pone el Dueño.</summary>
    [HttpPost]
    [Authorize(Policy = AppPolicies.OwnerOnly)]
    public async Task<ActionResult<LaborServiceDto>> Create(
        SaveLaborServiceRequest request, CancellationToken ct)
        => Ok(await service.CreateAsync(request, ct));

    [HttpPut("{id:guid}")]
    [Authorize(Policy = AppPolicies.OwnerOnly)]
    public async Task<ActionResult<LaborServiceDto>> Update(
        Guid id, SaveLaborServiceRequest request, CancellationToken ct)
        => Ok(await service.UpdateAsync(id, request, ct));

    /// <summary>La plantilla de Excel para cargar el catálogo de un golpe.</summary>
    [HttpGet("import/template")]
    [Authorize(Policy = AppPolicies.OwnerOnly)]
    [EnableRateLimiting(RateLimits.Carga)]
    public IActionResult ImportTemplate()
        => File(
            service.ImportTemplate(),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            "Plantilla de mano de obra.xlsx");

    /// <summary>
    /// Carga la plantilla llena. Con `apply=false` —lo primero que hace el panel— devuelve
    /// qué entraría y qué fila está mal, sin guardar nada.
    /// </summary>
    [HttpPost("import")]
    [Authorize(Policy = AppPolicies.OwnerOnly)]
    [EnableRateLimiting(RateLimits.Carga)]
    [RequestSizeLimit(8 * 1024 * 1024)]
    public async Task<ActionResult<ImportResultDto>> Import(
        IFormFile file, [FromQuery] bool apply, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            throw new AppException("Adjunte el archivo de la plantilla.");

        await using var stream = file.OpenReadStream();
        return Ok(await service.ImportAsync(stream, apply, ct));
    }
}

[ApiController]
[Authorize]
[Route("api/quotes")]
public class QuotesController(IQuoteService service, IMediaService media) : ControllerBase
{
    /// <summary>El Dueño ve todas; el Cliente, solo las suyas; el Técnico, ninguna.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<QuoteListItemDto>>> List(
        [FromQuery] QuoteQuery query, CancellationToken ct)
        => Ok(await service.ListAsync(query, ct));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<QuoteDetailDto>> Get(Guid id, CancellationToken ct)
        => Ok(await service.GetAsync(id, ct));

    [HttpPost]
    [Authorize(Policy = AppPolicies.ManagementOnly)]
    public async Task<ActionResult<QuoteDetailDto>> Create(
        CreateQuoteRequest request, CancellationToken ct)
    {
        var quote = await service.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = quote.Id }, quote);
    }

    /// <summary>Arma la cotización con lo que la orden ya tiene: repuestos y pasos.</summary>
    [HttpPost("from-work-order")]
    [Authorize(Policy = AppPolicies.ManagementOnly)]
    public async Task<ActionResult<QuoteDetailDto>> CreateFromWorkOrder(
        QuoteFromWorkOrderRequest request, CancellationToken ct)
    {
        var quote = await service.CreateFromWorkOrderAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = quote.Id }, quote);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = AppPolicies.ManagementOnly)]
    public async Task<ActionResult<QuoteDetailDto>> Update(
        Guid id, UpdateQuoteRequest request, CancellationToken ct)
        => Ok(await service.UpdateAsync(id, request, ct));

    [HttpPost("{id:guid}/lines")]
    [Authorize(Policy = AppPolicies.ManagementOnly)]
    public async Task<ActionResult<QuoteDetailDto>> AddLine(
        Guid id, SaveQuoteLineRequest request, CancellationToken ct)
        => Ok(await service.AddLineAsync(id, request, ct));

    [HttpPut("{id:guid}/lines/{lineId:guid}")]
    [Authorize(Policy = AppPolicies.ManagementOnly)]
    public async Task<ActionResult<QuoteDetailDto>> UpdateLine(
        Guid id, Guid lineId, SaveQuoteLineRequest request, CancellationToken ct)
        => Ok(await service.UpdateLineAsync(id, lineId, request, ct));

    [HttpDelete("{id:guid}/lines/{lineId:guid}")]
    [Authorize(Policy = AppPolicies.ManagementOnly)]
    public async Task<ActionResult<QuoteDetailDto>> RemoveLine(
        Guid id, Guid lineId, CancellationToken ct)
        => Ok(await service.RemoveLineAsync(id, lineId, ct));

    /// <summary>
    /// Abre la orden de trabajo de esta cotización: el vehículo se queda en el taller. Copia
    /// la mano de obra aprobada como pasos; los repuestos entran después con «traer los de la
    /// cotización», que los deja por confirmar sin tocar la bodega.
    /// </summary>
    [HttpPost("{id:guid}/work-order")]
    [Authorize(Policy = AppPolicies.ManagementOnly)]
    public async Task<ActionResult<WorkOrderDetailDto>> ConvertToWorkOrder(
        Guid id, ConvertQuoteToWorkOrderRequest request, CancellationToken ct)
        => Ok(await service.ConvertToWorkOrderAsync(id, request, ct));

    /// <summary>
    /// La cobra como venta de mostrador, sin abrir orden. Descuenta la bodega en el acto, así
    /// que se niega entera —y dice cuál repuesto— si falta existencia.
    /// </summary>
    [HttpPost("{id:guid}/sale")]
    [Authorize(Policy = AppPolicies.ManagementOnly)]
    public async Task<ActionResult<SaleDetailDto>> ConvertToSale(
        Guid id, ConvertQuoteToSaleRequest request, CancellationToken ct)
        => Ok(await service.ConvertToSaleAsync(id, request, ct));

    /// <summary>La marca como enviada y devuelve el link de WhatsApp con el mensaje armado.</summary>
    [HttpPost("{id:guid}/send")]
    [Authorize(Policy = AppPolicies.ManagementOnly)]
    public async Task<ActionResult<WhatsAppLinkDto>> Send(Guid id, CancellationToken ct)
        => Ok(await service.SendAsync(id, ct));

    /// <summary>
    /// Las fotos de la orden de la que salió esta cotización, para elegir cuáles mandarle al
    /// cliente. Las que ya se trajeron vienen marcadas.
    /// </summary>
    /// <remarks>
    /// El técnico fotografía en la orden —a Cotizaciones no entra, y no tiene por qué: ahí
    /// están los precios—. Sin esto, la evidencia que él levantó había que volver a subirla
    /// a mano desde el panel.
    /// </remarks>
    [HttpGet("{id:guid}/work-order-photos")]
    [Authorize(Policy = AppPolicies.ManagementOnly)]
    public async Task<ActionResult<IReadOnlyList<QuotePhotoCandidateDto>>> WorkOrderPhotos(
        Guid id, CancellationToken ct)
        => Ok(await media.QuotePhotoCandidatesAsync(id, ct));

    /// <summary>Trae a la cotización las fotos elegidas de su orden.</summary>
    [HttpPost("{id:guid}/work-order-photos")]
    [Authorize(Policy = AppPolicies.ManagementOnly)]
    public async Task<ActionResult<IReadOnlyList<MediaAttachmentDto>>> CopyWorkOrderPhotos(
        Guid id, CopyQuotePhotosRequest request, CancellationToken ct)
        => Ok(await media.CopyToQuoteAsync(id, request, ct));

    /// <summary>El mismo link sin cambiar el estado, para volver a mandarlo.</summary>
    [HttpGet("{id:guid}/whatsapp-link")]
    [Authorize(Policy = AppPolicies.ManagementOnly)]
    public async Task<ActionResult<WhatsAppLinkDto>> WhatsAppLink(Guid id, CancellationToken ct)
        => Ok(await service.WhatsAppLinkAsync(id, ct));

    /// <param name="includeReception">
    /// Cose la ficha de recepción delante del presupuesto, para mandar las dos en un archivo.
    /// </param>
    [HttpGet("{id:guid}/pdf")]
    [EnableRateLimiting(RateLimits.Documento)]
    public async Task<IActionResult> Pdf(
        Guid id, CancellationToken ct, [FromQuery] bool includeReception = false)
    {
        var quote = await service.GetAsync(id, ct);
        return File(
            await service.PdfAsync(id, includeReception, ct), "application/pdf", $"{quote.Number}.pdf");
    }

    /// <summary>Respuesta desde dentro de la app: el Cliente autenticado, o el Dueño si le contestaron por teléfono.</summary>
    [HttpPost("{id:guid}/respond")]
    public async Task<ActionResult<QuoteDetailDto>> Respond(
        Guid id, RespondToQuoteRequest request, CancellationToken ct)
        => Ok(await service.RespondAsync(id, request, ct));
}

/// <summary>
/// La cotización vista por el cliente desde el link de WhatsApp. Sin autenticación: el token
/// aleatorio de la URL es la única credencial, y por eso no se reutiliza entre cotizaciones.
///
/// La respuesta expone un solo id más, y es una excepción decidida: cuando la cotización ya se
/// convirtió en orden, viaja el token de seguimiento para que el cliente siga con este mismo
/// enlace. No amplía lo que puede ver —es su vehículo, y quien tiene este enlace ya veía esos
/// datos—, y le ahorra recibir un segundo enlace por WhatsApp.
/// </summary>
[ApiController]
[AllowAnonymous]
[EnableRateLimiting(RateLimits.Publico)]
[Route("public/quotes")]
public class PublicQuotesController(IQuoteService service) : ControllerBase
{
    [HttpGet("{token:guid}")]
    public async Task<ActionResult<PublicQuoteDto>> Get(Guid token, CancellationToken ct)
        => Ok(await service.GetPublicAsync(token, ct));

    [HttpPost("{token:guid}/respond")]
    public async Task<ActionResult<PublicQuoteDto>> Respond(
        Guid token, RespondToQuoteRequest request, CancellationToken ct)
        => Ok(await service.RespondPublicAsync(token, request, ct));

    [HttpGet("{token:guid}/pdf")]
    [EnableRateLimiting(RateLimits.Documento)]
    public async Task<IActionResult> Pdf(Guid token, CancellationToken ct)
    {
        var quote = await service.GetPublicAsync(token, ct);
        return File(await service.PdfPublicAsync(token, ct), "application/pdf", $"{quote.Number}.pdf");
    }

    /// <summary>El logo del taller para el encabezado de la página. 404 si no tiene.</summary>
    [HttpGet("{token:guid}/logo")]
    public async Task<IActionResult> Logo(Guid token, CancellationToken ct)
    {
        var logo = await service.LogoPublicAsync(token, ct);
        if (logo is null) return NotFound();

        Response.Headers.CacheControl = "public, max-age=3600";
        return File(logo.Bytes, logo.ContentType);
    }
}
