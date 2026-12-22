using Garaj.Application.Abstractions;
using Garaj.Application.Common;
using Garaj.Application.Media;
using Garaj.Application.Notifications;
using Garaj.Application.Quotes;
using Garaj.Application.Sales;
using Garaj.Application.Tenants;
using Garaj.Application.WorkOrders;
using Garaj.Domain.Entities;
using Garaj.Domain.Enums;
using Garaj.Domain.Rules;
using Garaj.Infrastructure.Documents;
using QuestPDF.Fluent;
using Garaj.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Garaj.Infrastructure.Services;

public class QuoteService(
    GarajDbContext db,
    ITenantContext tenantContext,
    IDateTimeProvider clock,
    IConfiguration configuration,
    ITenantService tenants,
    IMediaService media,
    ReceptionDocuments receptionDocuments,
    IDocumentCache documentos,
    IWorkOrderService workOrders,
    ISaleService sales,
    INotificationPublisher notifications) : IQuoteService
{
    /// <summary>
    /// Cuántas fotos entran en el PDF. Es un documento que viaja por WhatsApp: con las
    /// primeras se entiende el daño, y con veinte no lo abre nadie.
    /// </summary>
    private const int PhotosInPdf = 6;

    /// <summary>
    /// Lo más caro del servidor: además de componer la página, baja hasta seis miniaturas del
    /// bucket. La clave lleva el <c>UpdatedAt</c>, así que editarla invalida la copia sola.
    /// </summary>
    private static readonly TimeSpan DuracionDeCotizacion = TimeSpan.FromMinutes(30);

    public async Task<PagedResult<QuoteListItemDto>> ListAsync(
        QuoteQuery query, CancellationToken ct = default)
    {
        var scope = AccessScope.From(tenantContext);
        var q = Scoped(scope);

        if (query.Status is { } status) q = q.Where(x => x.Status == status);
        if (query.CustomerId is { } customerId) q = q.Where(x => x.CustomerId == customerId);
        if (query.WorkOrderId is { } workOrderId) q = q.Where(x => x.WorkOrderId == workOrderId);
        if (query.From is { } from) q = q.Where(x => x.CreatedAt >= from);
        if (query.To is { } to) q = q.Where(x => x.CreatedAt <= to);

        if (query.BranchId is { } branchId)
        {
            scope.EnsureBranchAllowed(branchId);
            q = q.Where(x => x.BranchId == branchId);
        }

        var total = await q.CountAsync(ct);
        var now = clock.UtcNow;

        var items = await q
            .OrderByDescending(x => x.CreatedAt)
            .Skip(query.Skip)
            .Take(query.PageSize)
            .Select(x => new QuoteListItemDto(
                x.Id,
                x.Number,
                x.Status,
                x.BranchId,
                x.Branch.Name,
                x.CustomerId,
                x.Customer.FullName,
                x.Customer.Phone,
                x.EquipmentId != null
                    ? db.Equipment.Where(e => e.Id == x.EquipmentId)
                        .Select(e => e.Brand + " " + e.Model)
                        .FirstOrDefault()
                    : db.Vehicles.Where(v => v.Id == x.VehicleId)
                        .Select(v => v.Brand + " " + v.Model)
                        .FirstOrDefault(),
                x.WorkOrderId,
                db.WorkOrders.Where(w => w.Id == x.WorkOrderId).Select(w => w.Number).FirstOrDefault(),
                x.Total,
                x.ValidUntil,
                x.SentAt,
                x.RespondedAt,
                x.CreatedAt,
                x.ValidUntil != null && x.ValidUntil < now && x.RespondedAt == null,
                x.SaleId,
                db.Sales.Where(v => v.Id == x.SaleId).Select(v => v.Number).FirstOrDefault()))
            .ToListAsync(ct);

        return new PagedResult<QuoteListItemDto>(items, total, query.Page, query.PageSize);
    }

    public async Task<QuoteDetailDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var scope = AccessScope.From(tenantContext);

        var quote = await Scoped(scope)
            .Include(q => q.Branch)
            .Include(q => q.Customer)
            .Include(q => q.Lines)
            .FirstOrDefaultAsync(q => q.Id == id, ct)
            ?? throw new NotFoundException("La cotización no existe.");

        return await MapAsync(quote, ct);
    }

    public async Task<QuoteDetailDto> CreateAsync(
        CreateQuoteRequest request, CancellationToken ct = default)
    {
        var scope = AccessScope.From(tenantContext);
        scope.EnsureManagement();

        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == request.CustomerId, ct)
            ?? throw new NotFoundException("El cliente no existe.");

        var branchId = await ResolveBranchAsync(request.BranchId, request.WorkOrderId, ct);
        var taller = await CurrentTenantAsync(ct);
        var quote = new Quote
        {
            CustomerId = customer.Id,
            VehicleId = request.VehicleId,
            EquipmentId = request.EquipmentId,
            BranchId = branchId,
            ServiceRequestId = request.ServiceRequestId,
            WorkOrderId = request.WorkOrderId,
            Number = await NextNumberAsync(branchId, ct),
            Status = QuoteStatus.Draft,
            ValidUntil = request.ValidUntil?.ToUniversalTime() ?? clock.UtcNow.AddDays(15),
            Notes = request.Notes?.Trim(),
            Reason = Motivo(request.Reason),
            TaxRate = request.TaxRate ?? TasaAlNacer(taller),
            PricesIncludedTax = taller.PricesIncludeTax
        };

        db.Quotes.Add(quote);
        await db.SaveChangesAsync(ct);

        return await GetAsync(quote.Id, ct);
    }

    private const decimal SinImpuesto = 0m;

    /// <summary>
    /// Con qué tasa nace una cotización. Depende de cómo cobre el taller, y la diferencia no
    /// es de estilo:
    ///
    /// - **Con el ISV dentro del precio**, prender la tasa no mueve el total: solo dice
    ///   cuánto de ese total es impuesto. Entonces nace con la del taller, porque el
    ///   documento sale más completo y nadie pagó un centavo más. Nacer sin ella obligaba a
    ///   prenderla a mano en cada presupuesto de un taller que siempre factura con CAI.
    /// - **Con el ISV aparte**, prenderla **sube** el total. Eso es una decisión de precio y
    ///   no se toma sola: nace sin ISV y lo prende quien cotiza.
    ///
    /// En los dos casos se cambia después con <c>PUT /api/quotes/{id}</c>.
    /// </summary>
    private static decimal TasaAlNacer(Tenant taller) =>
        taller.PricesIncludeTax ? taller.DefaultTaxRate : SinImpuesto;

    public async Task<QuoteDetailDto> CreateFromWorkOrderAsync(
        QuoteFromWorkOrderRequest request, CancellationToken ct = default)
    {
        var scope = AccessScope.From(tenantContext);
        scope.EnsureManagement();

        var order = await db.WorkOrders
            .Include(w => w.Vehicle)
            .Include(w => w.Equipment)
            .Include(w => w.Tasks)
            .FirstOrDefaultAsync(w => w.Id == request.WorkOrderId, ct)
            ?? throw new NotFoundException("La orden de trabajo no existe.");

        var tallerDeLaOrden = await CurrentTenantAsync(ct);
        var quote = new Quote
        {
            CustomerId = order.Vehicle?.CustomerId ?? order.Equipment!.CustomerId,
            VehicleId = order.VehicleId,
            EquipmentId = order.EquipmentId,
            BranchId = order.BranchId,
            WorkOrderId = order.Id,
            ServiceRequestId = order.ServiceRequestId,
            Number = await NextNumberAsync(order.BranchId, ct),
            Status = QuoteStatus.Draft,
            ValidUntil = request.ValidUntil?.ToUniversalTime() ?? clock.UtcNow.AddDays(15),
            Notes = request.Notes?.Trim() ?? order.Description,
            // Lo que ya decía la orden es el motivo: si esta cotización se mira después, dice
            // de qué era sin tener que abrir la orden.
            Reason = Motivo(order.Description),
            TaxRate = TasaAlNacer(tallerDeLaOrden),
            PricesIncludedTax = tallerDeLaOrden.PricesIncludeTax
        };

        db.Quotes.Add(quote);

        var sequence = 0;

        if (request.IncludeParts)
        {
            var parts = await db.WorkOrderParts.AsNoTracking()
                .Where(p => p.WorkOrderId == order.Id)
                .Select(p => new
                {
                    p.PartId,
                    // Los cargados a mano no tienen catálogo del que sacar nombre y código:
                    // van con lo que escribió quien los cargó.
                    Name = p.Part != null ? $"{p.Part.Name} ({p.Part.Sku})" : p.Description!,
                    p.Quantity,
                    p.UnitPrice,
                    p.BoughtOutside,
                    p.SupplierName
                })
                .ToListAsync(ct);

            foreach (var part in parts)
            {
                db.QuoteLines.Add(new QuoteLine
                {
                    QuoteId = quote.Id,
                    LineType = LineType.Part,
                    PartId = part.PartId,
                    Description = part.Name,
                    Sequence = ++sequence,
                    Quantity = part.Quantity,
                    UnitPrice = part.UnitPrice,
                    Total = part.Quantity * part.UnitPrice,
                    BoughtOutside = part.BoughtOutside,
                    SupplierName = part.SupplierName
                });
            }
        }

        // En modo manual la mano de obra va como una sola línea, igual que en la factura: la
        // cotización tiene que enseñar el mismo precio que después se cobra.
        if (request.IncludeTasks && order.LaborMode == LaborMode.Manual)
        {
            if (order.ManualLaborTotal is { } manual && manual > 0)
            {
                db.QuoteLines.Add(new QuoteLine
                {
                    QuoteId = quote.Id,
                    LineType = LineType.Labor,
                    Description = "Mano de obra",
                    Sequence = ++sequence,
                    Quantity = 1,
                    UnitPrice = manual,
                    Total = manual
                });
            }
        }
        else if (request.IncludeTasks)
        {
            // Solo los pasos con servicio del catálogo: un paso suelto no tiene precio, y
            // meterlo en cero haría que la cotización parezca completa cuando no lo está.
            var laborIds = order.Tasks.Where(t => t.LaborServiceId != null)
                .Select(t => t.LaborServiceId!.Value)
                .Distinct()
                .ToList();

            var services = await db.LaborServices.AsNoTracking()
                .Where(s => laborIds.Contains(s.Id))
                .ToDictionaryAsync(s => s.Id, ct);

            foreach (var task in order.Tasks.OrderBy(t => t.Sequence))
            {
                var service = task.LaborServiceId is { } serviceId
                    ? services.GetValueOrDefault(serviceId)
                    : null;

                if (task.PriceWith(service) is not { } price || price <= 0) continue;

                db.QuoteLines.Add(new QuoteLine
                {
                    QuoteId = quote.Id,
                    LineType = LineType.Labor,
                    LaborServiceId = service?.Id,
                    Description = task.Title,
                    Sequence = ++sequence,
                    Quantity = 1,
                    UnitPrice = price,
                    Total = price
                });
            }
        }

        await db.SaveChangesAsync(ct);
        await RecalculateAsync(quote.Id, ct);

        return await GetAsync(quote.Id, ct);
    }

    /// <summary>Lo que se escribe como motivo, ya limpio. Vacío es null, no cadena vacía.</summary>
    private static string? Motivo(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    /// <summary>
    /// La cotización que todavía puede terminar en algo.
    /// </summary>
    /// <remarks>
    /// Una cotización termina **una sola vez**: convertirla dos veces abriría dos órdenes del
    /// mismo presupuesto, o le cobraría al cliente lo mismo dos veces. El borrador no se
    /// convierte —el cliente no lo ha visto— y lo rechazado tampoco. Lo vencido sí: el cliente
    /// que aparece a los veinte días no es un error del sistema.
    /// </remarks>
    private async Task<Quote> FindConvertibleAsync(Guid id, CancellationToken ct)
    {
        var scope = AccessScope.From(tenantContext);
        scope.EnsureManagement();

        var quote = await db.Quotes.FirstOrDefaultAsync(q => q.Id == id, ct)
            ?? throw new NotFoundException("La cotización no existe.");

        scope.EnsureBranchAllowed(quote.BranchId);

        if (quote.WorkOrderId is { } orden)
        {
            var numero = await db.WorkOrders.Where(w => w.Id == orden)
                .Select(w => w.Number).FirstOrDefaultAsync(ct);

            throw new ConflictException($"Esta cotización ya es de la orden {numero}.");
        }

        if (quote.SaleId is { } venta)
        {
            var numero = await db.Sales.Where(v => v.Id == venta)
                .Select(v => v.Number).FirstOrDefaultAsync(ct);

            throw new ConflictException($"Esta cotización ya se cobró en la venta {numero}.");
        }

        if (quote.Status == QuoteStatus.Rejected)
            throw new ConflictException("El cliente rechazó esta cotización.");

        if (quote.Status == QuoteStatus.Draft)
            throw new ConflictException(
                "Es un borrador: mándeselo al cliente antes de convertirlo.");

        return quote;
    }

    public async Task<WorkOrderDetailDto> ConvertToWorkOrderAsync(
        Guid id, ConvertQuoteToWorkOrderRequest request, CancellationToken ct = default)
    {
        var quote = await FindConvertibleAsync(id, ct);

        if (quote.VehicleId is null && quote.EquipmentId is null)
            throw new AppException(
                "La cotización no dice de qué es: elija el vehículo antes de abrir la orden.");

        var descripcion = Motivo(request.Description) ?? quote.Reason
            ?? throw new AppException("Escriba por qué entra: la orden necesita una descripción.");

        var order = await workOrders.CreateAsync(
            new CreateWorkOrderRequest(
                quote.BranchId,
                quote.VehicleId,
                descripcion,
                request.AssignedTechnicianId,
                request.MileageIn,
                request.PromisedAt,
                quote.EquipmentId),
            ct);

        quote.WorkOrderId = order.Id;

        // La falla que entró por la bandeja no puede quedar ahí esperando que alguien la
        // apruebe: ya se convirtió, solo que por este camino.
        if (quote.ServiceRequestId is { } requerimiento)
        {
            var creada = await db.WorkOrders.FirstAsync(w => w.Id == order.Id, ct);
            creada.ServiceRequestId = requerimiento;

            var falla = await db.ServiceRequests
                .FirstOrDefaultAsync(r => r.Id == requerimiento, ct);

            if (falla is not null && falla.Status != ServiceRequestStatus.Converted)
            {
                falla.Status = ServiceRequestStatus.Converted;
                falla.WorkOrderId = order.Id;
            }
        }

        if (request.CopyTasks)
            await CopiarLaManoDeObraAsync(quote.Id, order.Id, request.AssignedTechnicianId, ct);

        await db.SaveChangesAsync(ct);

        return await workOrders.GetAsync(order.Id, ct);
    }

    /// <summary>
    /// Cada línea de mano de obra cotizada se vuelve un paso de la orden, con el precio que el
    /// cliente aprobó.
    /// </summary>
    /// <remarks>
    /// El precio va escrito a mano aunque la línea venga del catálogo, y manda sobre el del
    /// servicio: el cliente aprobó un total y es el que tiene que pagar, aunque el catálogo
    /// haya subido entre la cotización y la orden.
    ///
    /// Los repuestos **no** se copian aquí: para eso está «traer los de la cotización», que
    /// los deja por confirmar sin descontar la bodega. Lo cotizado es una propuesta.
    /// </remarks>
    private async Task CopiarLaManoDeObraAsync(
        Guid quoteId, Guid workOrderId, Guid? technicianId, CancellationToken ct)
    {
        var lineas = await db.QuoteLines
            .Where(l => l.QuoteId == quoteId && l.LineType == LineType.Labor)
            .OrderBy(l => l.Sequence)
            .ToListAsync(ct);

        var secuencia = 0;

        foreach (var linea in lineas)
        {
            db.WorkOrderTasks.Add(new WorkOrderTask
            {
                WorkOrderId = workOrderId,
                // El título del paso es más corto que la descripción de una línea.
                Title = linea.Description.Length <= 200
                    ? linea.Description
                    : linea.Description[..197].TrimEnd() + "…",
                Sequence = ++secuencia,
                // El paso nace con el técnico de la orden, como cuando se agrega a mano.
                AssignedTechnicianId = technicianId,
                LaborServiceId = linea.LaborServiceId,
                ManualLaborPrice = linea.Total
            });
        }
    }

    public async Task<SaleDetailDto> ConvertToSaleAsync(
        Guid id, ConvertQuoteToSaleRequest request, CancellationToken ct = default)
    {
        var quote = await FindConvertibleAsync(id, ct);

        var lineas = await db.QuoteLines
            .Where(l => l.QuoteId == quote.Id)
            .OrderBy(l => l.Sequence)
            .ToListAsync(ct);

        if (lineas.Count == 0)
            throw new AppException("La cotización no tiene nada que cobrar.");

        // Si falta existencia, la venta falla entera y dice cuál repuesto: una venta a medias
        // —la mitad cobrada y la mitad no— no se arregla después.
        var sale = await sales.CreateAsync(
            new CreateSaleRequest(
                quote.BranchId,
                quote.CustomerId,
                request.PaymentMethod,
                null,
                $"De la cotización {quote.Number}.",
                // La tasa es la que se congeló al cotizar: lo que el cliente aprobó es lo que
                // se le cobra.
                quote.TaxRate,
                lineas.Select(l => new SaleLineRequest(
                    l.LineType,
                    // Lo que se compra afuera nunca entró a la bodega, así que no puede salir
                    // de ella: va como línea de texto, sin repuesto del catálogo detrás.
                    l.BoughtOutside ? null : l.PartId,
                    l.LaborServiceId,
                    l.Description,
                    l.Quantity,
                    l.UnitPrice,
                    l.Discount)).ToList(),
                request.DueDate,
                request.InitialPayment,
                request.Fiscal,
                request.CustomerTaxId,
                request.CustomerName,
                quote.VehicleId,
                request.WarrantyDays),
            ct);

        quote.SaleId = sale.Id;
        await db.SaveChangesAsync(ct);

        return sale;
    }

    public async Task<QuoteDetailDto> UpdateAsync(
        Guid id, UpdateQuoteRequest request, CancellationToken ct = default)
    {
        var quote = await FindEditableAsync(id, ct);

        quote.ValidUntil = request.ValidUntil?.ToUniversalTime() ?? quote.ValidUntil;
        quote.Notes = request.Notes?.Trim();
        // El motivo solo se pisa si viene: la pantalla que edita el pie del presupuesto no
        // manda el motivo, y mandarlo vacío lo borraría.
        if (Motivo(request.Reason) is { } motivo) quote.Reason = motivo;
        if (request.TaxRate is { } rate) quote.TaxRate = rate;

        await db.SaveChangesAsync(ct);
        await RecalculateAsync(id, ct);

        return await GetAsync(id, ct);
    }

    public async Task<QuoteDetailDto> AddLineAsync(
        Guid id, SaveQuoteLineRequest request, CancellationToken ct = default)
    {
        var quote = await FindEditableAsync(id, ct);

        var line = new QuoteLine
        {
            QuoteId = quote.Id,
            Sequence = await db.QuoteLines.Where(l => l.QuoteId == id)
                .MaxAsync(l => (int?)l.Sequence, ct) is { } last ? last + 1 : 1
        };

        await ApplyAsync(line, request, ct);

        db.QuoteLines.Add(line);
        await db.SaveChangesAsync(ct);
        await RecalculateAsync(id, ct);

        return await GetAsync(id, ct);
    }

    public async Task<QuoteDetailDto> UpdateLineAsync(
        Guid id, Guid lineId, SaveQuoteLineRequest request, CancellationToken ct = default)
    {
        await FindEditableAsync(id, ct);

        var line = await db.QuoteLines.FirstOrDefaultAsync(l => l.Id == lineId && l.QuoteId == id, ct)
            ?? throw new NotFoundException("La línea no existe en esta cotización.");

        await ApplyAsync(line, request, ct);

        await db.SaveChangesAsync(ct);
        await RecalculateAsync(id, ct);

        return await GetAsync(id, ct);
    }

    public async Task<QuoteDetailDto> RemoveLineAsync(
        Guid id, Guid lineId, CancellationToken ct = default)
    {
        await FindEditableAsync(id, ct);

        var line = await db.QuoteLines.FirstOrDefaultAsync(l => l.Id == lineId && l.QuoteId == id, ct)
            ?? throw new NotFoundException("La línea no existe en esta cotización.");

        db.QuoteLines.Remove(line);
        await db.SaveChangesAsync(ct);
        await RecalculateAsync(id, ct);

        return await GetAsync(id, ct);
    }

    public async Task<WhatsAppLinkDto> SendAsync(Guid id, CancellationToken ct = default)
    {
        var scope = AccessScope.From(tenantContext);
        scope.EnsureManagement();

        var quote = await db.Quotes.Include(q => q.Lines).FirstOrDefaultAsync(q => q.Id == id, ct)
            ?? throw new NotFoundException("La cotización no existe.");

        if (quote.Lines.Count == 0)
            throw new AppException("La cotización no tiene líneas: no hay nada que enviar.");

        if (quote.Status is QuoteStatus.Approved or QuoteStatus.Rejected)
            throw new ConflictException("El cliente ya respondió esta cotización.");

        // Reenviar una ya enviada es normal —el cliente no contestó— y no debe resetear la
        // fecha de envío original, que es lo que se usa para saber cuánto lleva esperando.
        if (quote.Status == QuoteStatus.Draft)
        {
            quote.Status = QuoteStatus.Sent;
            quote.SentAt = clock.UtcNow;
            await db.SaveChangesAsync(ct);
        }

        // El canal de verdad es el WhatsApp que el Dueño está a punto de enviar. Esto es el
        // respaldo: si el cliente usa la app, la cotización le aparece ahí sin buscar el chat.
        await notifications.NotifyCustomerAsync(quote.TenantId, quote.CustomerId, new NotificationDraft(
            NotificationType.QuoteSent,
            $"Cotización {quote.Number}",
            $"Su cotización por {quote.Total:N2} está lista para revisar.",
            QuoteId: quote.Id,
            WorkOrderId: quote.WorkOrderId), ct);

        return await BuildLinkAsync(quote.Id, ct);
    }

    public async Task<WhatsAppLinkDto> WhatsAppLinkAsync(Guid id, CancellationToken ct = default)
    {
        AccessScope.From(tenantContext).EnsureManagement();

        if (!await db.Quotes.AnyAsync(q => q.Id == id, ct))
            throw new NotFoundException("La cotización no existe.");

        return await BuildLinkAsync(id, ct);
    }

    public async Task<byte[]> PdfAsync(
        Guid id, bool includeReception = false, CancellationToken ct = default)
    {
        var detail = await GetAsync(id, ct);
        var tenant = await CurrentTenantAsync(ct);
        var logo = await tenants.TryGetLogoBytesAsync(tenant.Id, ct);
        var photos = await media.DownloadThumbnailsAsync(
            MediaOwnerType.Quote, id, tenant.Id, PhotosInPdf, ct);

        var conInforme = await media.HasDocumentsAsync(MediaOwnerType.Quote, id, tenant.Id, ct);

        var presupuesto = QuotePdf.Build(
            detail, tenant.Name, tenant.LegalName, tenant.Phone, tenant.TaxId, logo, photos,
            conInforme);

        if (!includeReception || detail.WorkOrderId is not { } workOrderId)
            return presupuesto.GeneratePdf();

        // La ficha va delante: primero cómo entró el vehículo, después qué cuesta arreglarlo.
        // Si la orden no tiene ficha llenada, sale el presupuesto solo y nadie se entera.
        var ficha = await receptionDocuments.TryBuildAsync(workOrderId, ct);
        return ficha is null
            ? presupuesto.GeneratePdf()
            : Document.Merge(ficha, presupuesto).GeneratePdf();
    }

    public async Task<QuoteDetailDto> RespondAsync(
        Guid id, RespondToQuoteRequest request, CancellationToken ct = default)
    {
        var scope = AccessScope.From(tenantContext);

        var quote = await Scoped(scope).FirstOrDefaultAsync(q => q.Id == id, ct)
            ?? throw new NotFoundException("La cotización no existe.");

        ApplyResponse(quote, request);
        await db.SaveChangesAsync(ct);
        await PropagateApprovalAsync(quote, ct);

        return await GetAsync(id, ct);
    }

    // ---------- Sin autenticación ----------

    public async Task<PublicQuoteDto> GetPublicAsync(Guid token, CancellationToken ct = default)
    {
        var quote = await FindByTokenAsync(token, ct);
        return await MapPublicAsync(quote, ct);
    }

    public async Task<PublicQuoteDto> RespondPublicAsync(
        Guid token, RespondToQuoteRequest request, CancellationToken ct = default)
    {
        var quote = await FindByTokenAsync(token, ct);

        ApplyResponse(quote, request);

        // El filtro global no aplica en esta consulta, así que el tenant se fija a mano
        // antes de guardar: lo necesitan el interceptor de auditoría y la propagación.
        tenantContext.SetTenant(quote.TenantId);
        await db.SaveChangesAsync(ct);
        await PropagateApprovalAsync(quote, ct);

        return await MapPublicAsync(quote, ct);
    }

    public async Task<byte[]> PdfPublicAsync(Guid token, CancellationToken ct = default)
    {
        var quote = await FindByTokenAsync(token, ct);
        tenantContext.SetTenant(quote.TenantId);

        var tenant = await db.Tenants.IgnoreQueryFilters()
            .FirstAsync(t => t.Id == quote.TenantId, ct);

        var detail = await MapAsync(
            await db.Quotes.IgnoreQueryFilters()
                .Include(q => q.Branch).Include(q => q.Customer).Include(q => q.Lines)
                .FirstAsync(q => q.Id == quote.Id, ct),
            ct);

        return await documentos.GetOrCreateAsync(
            $"cotizacion:{quote.Id}:{quote.UpdatedAt ?? quote.CreatedAt:O}", DuracionDeCotizacion,
            async () =>
            {
                var logo = await tenants.TryGetLogoBytesAsync(tenant.Id, ct);
                var photos = await media.DownloadThumbnailsAsync(
                    MediaOwnerType.Quote, quote.Id, quote.TenantId, PhotosInPdf, ct);
                var conInforme = await media.HasDocumentsAsync(
                    MediaOwnerType.Quote, quote.Id, quote.TenantId, ct);

                return QuotePdf.Render(
                    detail, tenant.Name, tenant.LegalName, tenant.Phone, tenant.TaxId, logo, photos,
                    conInforme);
            });
    }

    public async Task<TenantLogo?> LogoPublicAsync(Guid token, CancellationToken ct = default)
    {
        var quote = await FindByTokenAsync(token, ct);
        return await tenants.GetLogoAsync(quote.TenantId, ct);
    }

    // ---------- Interno ----------

    private IQueryable<Quote> Scoped(AccessScope scope)
    {
        var q = db.Quotes.AsNoTracking();

        // El cliente ve sus cotizaciones; el técnico no participa en la parte comercial.
        if (scope.IsCustomer) return q.Where(x => x.CustomerId == scope.CustomerId);
        if (scope.IsTechnician) return q.Where(_ => false);

        if (scope.BranchFilter() is { } suyas) return q.Where(x => suyas.Contains(x.BranchId));

        return q;
    }

    private async Task<Quote> FindEditableAsync(Guid id, CancellationToken ct)
    {
        AccessScope.From(tenantContext).EnsureManagement();

        var quote = await db.Quotes.FirstOrDefaultAsync(q => q.Id == id, ct)
            ?? throw new NotFoundException("La cotización no existe.");

        // Una cotización respondida es un documento cerrado: si hay que cambiar el precio,
        // se hace otra. Si no, el cliente aprobaría una cosa y recibiría otra.
        if (quote.Status is QuoteStatus.Approved or QuoteStatus.Rejected)
            throw new ConflictException(
                "La cotización ya fue respondida por el cliente. Cree una nueva para cambiarla.");

        return quote;
    }

    /// <summary>
    /// La consulta del link público corre sin filtro de tenant a propósito: el visitante es
    /// anónimo y no hay claims de los que sacar el taller. El token es la credencial.
    /// </summary>
    private async Task<Quote> FindByTokenAsync(Guid token, CancellationToken ct) =>
        await db.Quotes.IgnoreQueryFilters()
            .Include(q => q.Lines)
            .FirstOrDefaultAsync(q => q.PublicToken == token, ct)
        ?? throw new NotFoundException("La cotización no existe o el enlace ya no es válido.");

    private void ApplyResponse(Quote quote, RespondToQuoteRequest request)
    {
        if (quote.Status == QuoteStatus.Draft)
            throw new ConflictException("La cotización todavía no se ha enviado.");

        if (quote.RespondedAt is not null)
            throw new ConflictException("Esta cotización ya fue respondida.");

        if (request.Approve && IsExpired(quote))
            throw new ConflictException(
                "La cotización venció. Pida al taller que le envíe una actualizada.");

        quote.Status = request.Approve ? QuoteStatus.Approved : QuoteStatus.Rejected;
        quote.RespondedAt = clock.UtcNow;
        quote.CustomerResponseNote = request.Note?.Trim() is { Length: > 0 } note
            ? note[..Math.Min(note.Length, 1000)]
            : null;
    }

    /// <summary>
    /// Una aprobación tiene que verse donde el taller trabaja, no solo en la cotización: el
    /// requerimiento pasa a aprobado y la orden deja constancia en su línea de tiempo.
    /// </summary>
    private async Task PropagateApprovalAsync(Quote quote, CancellationToken ct)
    {
        var approved = quote.Status == QuoteStatus.Approved;

        if (quote.ServiceRequestId is { } requestId)
        {
            var request = await db.ServiceRequests.IgnoreQueryFilters()
                .FirstOrDefaultAsync(r => r.Id == requestId, ct);

            if (request is not null && request.Status is ServiceRequestStatus.Pending or ServiceRequestStatus.Quoted)
            {
                request.Status = approved ? ServiceRequestStatus.Approved : ServiceRequestStatus.Rejected;
                if (!approved) request.RejectionReason = quote.CustomerResponseNote ?? "Cotización rechazada.";
            }
        }

        if (quote.WorkOrderId is { } workOrderId)
        {
            var order = await db.WorkOrders.IgnoreQueryFilters()
                .FirstOrDefaultAsync(w => w.Id == workOrderId, ct);

            if (order is not null)
            {
                db.WorkOrderStatusHistory.Add(new WorkOrderStatusHistory
                {
                    TenantId = order.TenantId,
                    WorkOrderId = order.Id,
                    FromStatus = order.Status,
                    ToStatus = order.Status,
                    ChangedAt = clock.UtcNow,
                    // Quien responde puede ser anónimo desde el link público; en ese caso se
                    // registra a nombre de quien creó la cotización.
                    ChangedByUserId = tenantContext.UserId ?? quote.CreatedByUserId ?? Guid.Empty,
                    Note = approved
                        ? $"El cliente aprobó la cotización {quote.Number}."
                        : $"El cliente rechazó la cotización {quote.Number}."
                          + (quote.CustomerResponseNote is { } n ? $" «{n}»" : ""),
                    IsVisibleToCustomer = true
                });
            }
        }

        await db.SaveChangesAsync(ct);

        // Aquí llegan también las respuestas anónimas desde el link de WhatsApp, y esas son
        // justamente las que el Dueño no puede ver venir: nadie le avisa por otro medio.
        var customerName = await db.Customers.IgnoreQueryFilters()
            .Where(c => c.Id == quote.CustomerId)
            .Select(c => c.FullName)
            .FirstAsync(ct);

        await notifications.NotifyOwnersAsync(quote.TenantId, new NotificationDraft(
            NotificationType.QuoteAnswered,
            approved ? $"Cotización {quote.Number} aprobada" : $"Cotización {quote.Number} rechazada",
            $"{customerName} {(approved ? "aprobó" : "rechazó")} por {quote.Total:N2}."
            + (quote.CustomerResponseNote is { } note ? $" «{note}»" : ""),
            QuoteId: quote.Id,
            WorkOrderId: quote.WorkOrderId), ct);
    }

    private async Task ApplyAsync(QuoteLine line, SaveQuoteLineRequest request, CancellationToken ct)
    {
        if (request.Quantity <= 0)
            throw new AppException("La cantidad debe ser mayor que cero.");

        line.LineType = request.LineType;
        line.Quantity = request.Quantity;
        line.Discount = request.Discount;

        if (request.LineType == LineType.Part)
        {
            var part = request.PartId is { } partId
                ? await db.Parts.FirstOrDefaultAsync(p => p.Id == partId, ct)
                    ?? throw new NotFoundException("El repuesto no existe.")
                : null;

            line.PartId = part?.Id;
            line.LaborServiceId = null;
            line.Description = Describe(request.Description, part is null ? null : $"{part.Name} ({part.Sku})");
            line.UnitPrice = request.UnitPrice ?? part?.SalePrice ?? 0;

            // Lo del catálogo salió de la bodega del taller: ahí la bandera no aplica.
            line.BoughtOutside = part is null && request.BoughtOutside;
            line.SupplierName = line.BoughtOutside
                ? request.SupplierName?.Trim() is { Length: > 0 } casa ? casa : null
                : null;
        }
        else
        {
            var service = request.LaborServiceId is { } serviceId
                ? await db.LaborServices.FirstOrDefaultAsync(s => s.Id == serviceId, ct)
                    ?? throw new NotFoundException("El servicio no existe.")
                : null;

            line.LaborServiceId = service?.Id;
            line.PartId = null;
            line.Description = Describe(request.Description, service?.Name);
            line.UnitPrice = request.UnitPrice
                ?? service?.PriceFor(null) ?? 0;
            line.BoughtOutside = false;
            line.SupplierName = null;
        }

        line.Total = Math.Max(0, line.Quantity * line.UnitPrice - line.Discount);

        if (request.UpdateCatalog) await LlevarAlCatalogoAsync(line, ct);
    }

    /// <summary>
    /// Deja el precio escrito en la línea también en el catálogo, para no volver a corregirlo
    /// en la próxima cotización. Toca el catálogo del taller, así que es cosa del Dueño.
    ///
    /// Lo que ya se cotizó antes no se mueve: cada línea lleva su precio congelado.
    /// </summary>
    private async Task LlevarAlCatalogoAsync(QuoteLine line, CancellationToken ct)
    {
        AccessScope.From(tenantContext).EnsureOwner();

        if (line.PartId is { } partId)
        {
            var part = await db.Parts.FirstOrDefaultAsync(p => p.Id == partId, ct)
                ?? throw new NotFoundException("El repuesto no existe.");

            part.SalePrice = line.UnitPrice;
            return;
        }

        if (line.LaborServiceId is not { } serviceId) return;

        var service = await db.LaborServices.FirstOrDefaultAsync(s => s.Id == serviceId, ct)
            ?? throw new NotFoundException("El servicio no existe.");

        if (service.IsFixedPrice)
        {
            service.FixedPrice = line.UnitPrice;
        }
        else if (service.StandardHours > 0)
        {
            // De precio por hora: lo que cambia es la tarifa, no el modo. Cambiarle el modo
            // al servicio desde una cotización sería tocarle el catálogo más de lo que pidió.
            service.HourlyRate = Math.Round(
                line.UnitPrice / service.StandardHours, 2, MidpointRounding.AwayFromZero);
        }
        else
        {
            throw new AppException(
                $"{service.Name} se cobra por hora y no tiene horas estándar: "
                + "póngale el precio en Mano de obra.");
        }
    }

    private static string Describe(string? given, string? fromCatalog) =>
        given?.Trim() is { Length: > 0 } text
            ? text[..Math.Min(text.Length, 500)]
            : fromCatalog ?? throw new AppException("La línea necesita una descripción.");

    /// <summary>
    /// Los totales se recalculan siempre en el servidor a partir de las líneas. Nunca se
    /// aceptan del cliente: es el importe que el cliente aprueba y que después se cobra.
    /// </summary>
    private async Task RecalculateAsync(Guid quoteId, CancellationToken ct)
    {
        var quote = await db.Quotes.Include(q => q.Lines).FirstAsync(q => q.Id == quoteId, ct);

        quote.Subtotal = quote.Lines.Sum(l => l.Quantity * l.UnitPrice);
        quote.DiscountTotal = quote.Lines.Sum(l => l.Discount);

        // La misma regla que la venta, en el mismo sitio: lo que el cliente aprueba aquí es
        // lo que después se le cobra allá.
        var (total, impuesto) = Isv.Totales(
            quote.Subtotal - quote.DiscountTotal, quote.TaxRate, quote.PricesIncludedTax);

        quote.Total = total;
        quote.TaxTotal = impuesto;

        await db.SaveChangesAsync(ct);
    }

    private async Task<WhatsAppLinkDto> BuildLinkAsync(Guid id, CancellationToken ct)
    {
        var quote = await db.Quotes.AsNoTracking()
            .Include(q => q.Customer)
            .FirstAsync(q => q.Id == id, ct);

        var tenant = await CurrentTenantAsync(ct);
        var url = PublicUrlFor(quote.PublicToken);

        var activo = await ActivoAsync(quote, ct);
        var vehicle = activo is { } a
            ? a.Label + (a.Plate is null ? "" : $" ({a.Plate})")
            : null;

        // El mensaje va armado para que el dueño no teclee nada: solo toca enviar.
        var message =
            $"Hola {quote.Customer.FullName}, le saluda {tenant.Name}. "
            + (vehicle is null ? "" : $"Sobre su {vehicle}: ")
            + $"le enviamos la cotización {quote.Number} por {tenant.Currency} {quote.Total:N2}"
            + (quote.ValidUntil is { } valid ? $", válida hasta el {valid:dd/MM/yyyy}" : "")
            + $".\n\nPuede verla y aprobarla aquí:\n{url}";

        return new WhatsAppLinkDto(
            $"https://wa.me/{Uri.EscapeDataString(quote.Customer.Phone)}?text={Uri.EscapeDataString(message)}",
            quote.Customer.Phone,
            message);
    }

    /// <summary>
    /// Apunta al web, no a la API: el cliente abre una página, no un JSON. Sale de
    /// <c>PublicBaseUrl</c>, que en producción es el dominio de Cloudflare Pages.
    /// </summary>
    private string PublicUrlFor(Guid token)
    {
        var baseUrl = configuration["PublicBaseUrl"]?.TrimEnd('/');

        if (string.IsNullOrWhiteSpace(baseUrl))
            throw new AppException(
                "Falta configurar PublicBaseUrl: sin ella el link de la cotización no lleva a ningún lado.");

        return $"{baseUrl}/q/{token}";
    }

    private async Task<Guid> ResolveBranchAsync(Guid? branchId, Guid? workOrderId, CancellationToken ct)
    {
        if (branchId is { } id)
        {
            if (!await db.Branches.AnyAsync(b => b.Id == id, ct))
                throw new NotFoundException("La sucursal no existe.");
            return id;
        }

        if (workOrderId is { } orderId)
        {
            var fromOrder = await db.WorkOrders.Where(w => w.Id == orderId)
                .Select(w => (Guid?)w.BranchId)
                .FirstOrDefaultAsync(ct);

            if (fromOrder is { } resolved) return resolved;
        }

        return await db.Branches.Where(b => b.IsActive).Select(b => b.Id).FirstOrDefaultAsync(ct) is { } first
            && first != Guid.Empty
                ? first
                : throw new AppException("El taller no tiene sucursales activas.");
    }

    /// <summary>Correlativo por sucursal, ej. "COT-MTZ-000012".</summary>
    private async Task<string> NextNumberAsync(Guid branchId, CancellationToken ct)
    {
        var branch = await db.Branches.FirstAsync(b => b.Id == branchId, ct);
        branch.QuoteSequence++;

        var prefix = string.IsNullOrEmpty(branch.Code) ? "COT" : $"COT-{branch.Code}";
        return $"{prefix}-{branch.QuoteSequence:D6}";
    }

    private async Task<Tenant> CurrentTenantAsync(CancellationToken ct) =>
        await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantContext.TenantId, ct)
        ?? throw new NotFoundException("El taller no existe.");

    private bool IsExpired(Quote quote) =>
        quote.ValidUntil is { } valid && valid < clock.UtcNow && quote.RespondedAt is null;

    /// <summary>
    /// Cómo se nombra en la cotización lo que se va a reparar: el vehículo con su placa, o el
    /// equipo con su serie. Null cuando la cotización no cuelga de ninguno de los dos.
    /// </summary>
    private async Task<(string Label, string? Plate, AssetKind Kind)?> ActivoAsync(
        Quote quote, CancellationToken ct)
    {
        if (quote.EquipmentId is { } equipmentId)
        {
            var equipo = await db.Equipment.AsNoTracking().IgnoreQueryFilters()
                .Where(e => e.Id == equipmentId)
                .Select(e => new { Label = e.Brand + " " + e.Model, Plate = e.SerialNumber ?? e.Tag })
                .FirstOrDefaultAsync(ct);

            return equipo is null ? null : (equipo.Label, equipo.Plate, AssetKind.Equipment);
        }

        if (quote.VehicleId is { } vehicleId)
        {
            var vehiculo = await db.Vehicles.AsNoTracking().IgnoreQueryFilters()
                .Where(v => v.Id == vehicleId)
                .Select(v => new { Label = v.Brand + " " + v.Model, v.Plate })
                .FirstOrDefaultAsync(ct);

            return vehiculo is null ? null : (vehiculo.Label, vehiculo.Plate, AssetKind.Vehicle);
        }

        return null;
    }

    private async Task<QuoteDetailDto> MapAsync(Quote quote, CancellationToken ct)
    {
        var tenant = await db.Tenants.AsNoTracking().IgnoreQueryFilters()
            .FirstAsync(t => t.Id == quote.TenantId, ct);

        var vehicle = await ActivoAsync(quote, ct);

        var workOrderNumber = quote.WorkOrderId is { } orderId
            ? await db.WorkOrders.AsNoTracking().IgnoreQueryFilters()
                .Where(w => w.Id == orderId).Select(w => w.Number).FirstOrDefaultAsync(ct)
            : null;

        var saleNumber = quote.SaleId is { } saleId
            ? await db.Sales.AsNoTracking().IgnoreQueryFilters()
                .Where(v => v.Id == saleId).Select(v => v.Number).FirstOrDefaultAsync(ct)
            : null;

        var editable = quote.Status is QuoteStatus.Draft or QuoteStatus.Sent or QuoteStatus.Expired;

        return new QuoteDetailDto(
            quote.Id,
            quote.Number,
            quote.Status,
            quote.BranchId,
            quote.Branch.Name,
            quote.CustomerId,
            quote.Customer.FullName,
            quote.Customer.Phone,
            quote.VehicleId,
            vehicle?.Label,
            vehicle?.Plate,
            quote.ServiceRequestId,
            quote.WorkOrderId,
            workOrderNumber,
            quote.Notes,
            quote.Reason,
            quote.Subtotal,
            quote.DiscountTotal,
            quote.TaxRate,
            quote.TaxTotal,
            quote.PricesIncludedTax,
            quote.Total,
            tenant.Currency,
            quote.ValidUntil,
            quote.SentAt,
            quote.RespondedAt,
            quote.CustomerResponseNote,
            quote.CreatedAt,
            IsExpired(quote),
            editable,
            // El link solo tiene sentido una vez enviada: antes, compartirlo sería enseñar
            // un borrador.
            quote.Status == QuoteStatus.Draft ? null : PublicUrlFor(quote.PublicToken),
            quote.Lines
                .OrderBy(l => l.Sequence)
                .Select(l => new QuoteLineDto(
                    l.Id, l.LineType, l.PartId, l.LaborServiceId, l.Description,
                    l.Sequence, l.Quantity, l.UnitPrice, l.Discount, l.Total,
                    l.BoughtOutside, l.SupplierName))
                .ToList(),
            vehicle?.Kind ?? AssetKind.Vehicle,
            quote.SaleId,
            saleNumber,
            quote.WorkOrderId is not null || quote.SaleId is not null);
    }

    private async Task<PublicQuoteDto> MapPublicAsync(Quote quote, CancellationToken ct)
    {
        var tenant = await db.Tenants.AsNoTracking().IgnoreQueryFilters()
            .FirstAsync(t => t.Id == quote.TenantId, ct);

        var branch = await db.Branches.AsNoTracking().IgnoreQueryFilters()
            .FirstAsync(b => b.Id == quote.BranchId, ct);

        var customer = await db.Customers.AsNoTracking().IgnoreQueryFilters()
            .FirstAsync(c => c.Id == quote.CustomerId, ct);

        var vehicle = await ActivoAsync(quote, ct);

        var adjuntos = await media.ListForQuotePublicAsync(quote.TenantId, quote.Id, ct);

        var photos = adjuntos
            .Where(p => p.ContentType.StartsWith("image/"))
            .Select(p => new PublicQuotePhotoDto(p.Url, p.ThumbnailUrl, p.Caption))
            .ToList();

        // Lo que no es imagen se descarga: el informe del escáner, que es lo que respalda el
        // presupuesto. Si se mezclara con las fotos saldría como una imagen rota.
        var documents = adjuntos
            .Where(p => !p.ContentType.StartsWith("image/"))
            .Select(p => new PublicQuoteDocumentDto(
                p.Url, p.FileName ?? "Informe.pdf", p.SizeBytes, p.Caption))
            .ToList();

        // Si la cotización ya se convirtió en orden, el cliente puede seguir con este mismo
        // enlace: el token de seguimiento lo lleva al avance, y de ahí a la factura cuando la
        // haya. Antes de esto había que mandarle un segundo enlace por WhatsApp y el primero
        // se quedaba mostrando una cotización que ya estaba aprobada.
        var trackingToken = quote.WorkOrderId is { } orderId
            ? await db.WorkOrders.AsNoTracking().IgnoreQueryFilters()
                .Where(w => w.Id == orderId)
                .Select(w => (Guid?)w.PublicToken)
                .FirstOrDefaultAsync(ct)
            : null;

        return new PublicQuoteDto(
            quote.Number,
            quote.Status,
            tenant.Name,
            // Bajo el token de la cotización y no bajo el id del taller: en esta página el
            // token es la única credencial y no se filtra ningún id interno.
            tenant.LogoStorageKey is null ? null : $"/public/quotes/{quote.PublicToken}/logo",
            tenant.Phone,
            branch.Name,
            customer.FullName,
            vehicle?.Label,
            vehicle?.Plate,
            quote.Notes,
            quote.Subtotal,
            quote.DiscountTotal,
            quote.TaxRate,
            quote.TaxTotal,
            quote.PricesIncludedTax,
            quote.Total,
            tenant.Currency,
            quote.ValidUntil,
            quote.RespondedAt,
            IsExpired(quote),
            quote.Status == QuoteStatus.Sent && quote.RespondedAt is null && !IsExpired(quote),
            quote.Lines
                .OrderBy(l => l.Sequence)
                .Select(l => new PublicQuoteLineDto(
                    l.LineType, l.Description, l.Quantity, l.UnitPrice, l.Discount, l.Total,
                    l.BoughtOutside, l.SupplierName))
                .ToList(),
            photos,
            documents,
            trackingToken,
            vehicle?.Kind ?? AssetKind.Vehicle);
    }
}
