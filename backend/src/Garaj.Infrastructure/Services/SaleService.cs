using Garaj.Application.Abstractions;
using Garaj.Application.Common;
using Garaj.Application.Quotes;
using Garaj.Application.Sales;
using Garaj.Application.Tenants;
using Garaj.Domain.Entities;
using Garaj.Domain.Enums;
using Garaj.Domain.Rules;
using Garaj.Infrastructure.Documents;
using Garaj.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Garaj.Infrastructure.Services;

/// <summary>
/// Ventas: el cierre de una orden y la venta directa de mostrador.
/// </summary>
/// <remarks>
/// Una venta es inmutable. Si estuvo mal, se <b>anula</b> con motivo y se hace otra: editar
/// importes ya cobrados dejaría los reportes sin forma de cuadrar con la caja. Al anular, los
/// repuestos vuelven a la bodega con su movimiento, igual que todo lo demás en el inventario.
/// </remarks>
public class SaleService(
    GarajDbContext db,
    ITenantContext tenantContext,
    IDateTimeProvider clock,
    IConfiguration configuration,
    ITenantService tenants,
    StockService stock,
    IDocumentCache documentos,
    ILogger<SaleService> logger) : ISaleService
{
    /// <summary>
    /// La factura solo cambia si se anula o se le registra un abono, y entonces cambia su
    /// <c>UpdatedAt</c>, que va en la clave: puede vivir bastante.
    /// </summary>
    private static readonly TimeSpan DuracionDeFactura = TimeSpan.FromMinutes(30);

    /// <summary>
    /// El estado de cuenta no tiene una fila que lo versione —lo mueve cualquier abono de
    /// cualquier factura—, así que vive poco: lo justo para absorber que el cliente abra el
    /// enlace tres veces seguidas, no para que un abono tarde en verse.
    /// </summary>
    private static readonly TimeSpan DuracionDeEstado = TimeSpan.FromSeconds(60);

    public async Task<PagedResult<SaleListItemDto>> ListAsync(
        SaleQuery query, CancellationToken ct = default)
    {
        var scope = AccessScope.From(tenantContext);
        var q = Scoped(scope);

        if (!query.IncludeVoided) q = q.Where(s => !s.IsVoided);

        // La suma se hace en SQL: traer los abonos a memoria para restarlos convertiría la
        // lista de cuentas por cobrar en una consulta por cada venta.
        if (query.OnlyUnpaid)
            q = q.Where(s => !s.IsVoided
                             && s.Total > (s.Payments.Sum(p => (decimal?)p.Amount) ?? 0));
        if (query.CustomerId is { } customerId) q = q.Where(s => s.CustomerId == customerId);
        if (query.WorkOrderId is { } workOrderId) q = q.Where(s => s.WorkOrderId == workOrderId);

        // Lo del vehículo: la venta lo lleva directo en el servicio rápido, y por la orden
        // cuando salió de una. Así el historial de un carro no depende de por dónde entró.
        if (query.VehicleId is { } vehicleId)
            q = q.Where(s => s.VehicleId == vehicleId);


        // Npgsql solo escribe `timestamptz` en UTC. Una fecha con el desplazamiento del taller
        // —o sin ninguno, que el servidor interpreta en el suyo— hacía estallar la consulta:
        // se normaliza aquí, que es el único punto donde toca la base.
        if (query.From is { } from)
        {
            var utcFrom = from.ToUniversalTime();
            q = q.Where(s => s.SaleDate >= utcFrom);
        }

        if (query.To is { } to)
        {
            var utcTo = to.ToUniversalTime();
            q = q.Where(s => s.SaleDate <= utcTo);
        }

        if (query.BranchId is { } branchId)
        {
            scope.EnsureBranchAllowed(branchId);
            q = q.Where(s => s.BranchId == branchId);
        }

        // Se compara contra la medianoche de hoy y no contra la hora: el que acordó pagar hoy
        // no está atrasado hasta mañana.
        var vencidoAntesDe = clock.StartOfToday();

        // Lo que todavía está en garantía: anulada no cuenta, porque esa venta no existió.
        if (query.OnlyUnderWarranty)
            q = q.Where(s => !s.IsVoided
                && s.WarrantyUntil != null
                && s.WarrantyUntil >= vencidoAntesDe);

        // Vencida es la que tenía fecha acordada y ya pasó. Sin fecha acordada no vence: el
        // taller la entregó sin plazo, así que no se puede decir que el cliente se atrasó.
        if (query.Overdue is { } overdue)
            q = overdue
                ? q.Where(s => s.DueDate != null && s.DueDate < vencidoAntesDe)
                : q.Where(s => s.DueDate == null || s.DueDate >= vencidoAntesDe);

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();

            // El teléfono se guarda en E.164 sin '+' y la gente lo dicta con guiones o
            // espacios: se comparan solo los dígitos, o no encontraría nada.
            var digits = new string(term.Where(char.IsDigit).ToArray());

            q = q.Where(s =>
                EF.Functions.ILike(s.Number, $"%{term}%")
                || (s.CustomerName != null && EF.Functions.ILike(s.CustomerName, $"%{term}%"))
                || db.Customers.Any(c => c.Id == s.CustomerId
                                         && (EF.Functions.ILike(c.FullName, $"%{term}%")
                                             || (digits.Length >= 4 && c.Phone.Contains(digits))))
                || db.WorkOrders.Any(w => w.Id == s.WorkOrderId
                                          && EF.Functions.ILike(w.Number, $"%{term}%")));
        }

        var total = await q.CountAsync(ct);
        var now = vencidoAntesDe;

        // En cuentas por cobrar manda el vencimiento —es el orden en que hay que cobrar— y las
        // que no tienen fecha acordada van al final. En el resto, la venta más reciente arriba.
        var ordered = query.OnlyUnpaid
            ? q.OrderBy(s => s.DueDate == null).ThenBy(s => s.DueDate)
            : q.OrderByDescending(s => s.SaleDate).ThenBy(s => s.Number);

        var items = await ordered
            .ThenByDescending(s => s.SaleDate)
            .Skip(query.Skip)
            .Take(query.PageSize)
            .Select(s => new SaleListItemDto(
                s.Id,
                s.Number,
                s.BranchId,
                s.Branch.Name,
                s.CustomerId,
                db.Customers.Where(c => c.Id == s.CustomerId).Select(c => c.FullName).FirstOrDefault(),
                s.WorkOrderId,
                db.WorkOrders.Where(w => w.Id == s.WorkOrderId).Select(w => w.Number).FirstOrDefault(),
                s.SaleDate,
                s.PaymentMethod,
                s.Total,
                s.Payments.Sum(p => (decimal?)p.Amount) ?? 0,
                s.Total - (s.Payments.Sum(p => (decimal?)p.Amount) ?? 0),
                s.DueDate,
                s.DueDate != null
                    && s.DueDate < now
                    && s.Total > (s.Payments.Sum(p => (decimal?)p.Amount) ?? 0),
                s.IsVoided,
                s.WarrantyUntil,
                s.VehicleId))
            .ToListAsync(ct);

        return new PagedResult<SaleListItemDto>(items, total, query.Page, query.PageSize);
    }

    public async Task<SaleDetailDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var scope = AccessScope.From(tenantContext);

        var sale = await Scoped(scope)
            .Include(s => s.Branch)
            .Include(s => s.Lines)
            .Include(s => s.Payments)
            .FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new NotFoundException("La venta no existe.");

        return await MapAsync(sale, showCost: !scope.IsCustomer, ct);
    }

    public async Task<SaleDetailDto> CreateAsync(
        CreateSaleRequest request, CancellationToken ct = default)
    {
        var scope = AccessScope.From(tenantContext);
        scope.EnsureManagement();

        if (request.Lines.Count == 0)
            throw new AppException("La venta necesita al menos una línea.");

        scope.EnsureBranchAllowed(request.BranchId);

        if (!await db.Branches.AnyAsync(b => b.Id == request.BranchId, ct))
            throw new NotFoundException("La sucursal no existe.");

        if (request.CustomerId is { } customerId
            && !await db.Customers.AnyAsync(c => c.Id == customerId, ct))
            throw new NotFoundException("El cliente no existe.");

        var tenant = await CurrentTenantAsync(ct);

        // El servicio rápido manda el vehículo: es lo que lo hace aparecer en su historial.
        if (request.VehicleId is { } vehicleId
            && !await db.Vehicles.AnyAsync(v => v.Id == vehicleId, ct))
            throw new NotFoundException("El vehículo no existe.");

        var saleDate = request.SaleDate ?? clock.UtcNow;
        var warranty = WarrantyFor(request.WarrantyDays, tenant, saleDate);

        var sale = new Sale
        {
            BranchId = request.BranchId,
            CustomerId = request.CustomerId,
            VehicleId = request.VehicleId,
            Number = await NextNumberAsync(request.BranchId, ct),
            SaleDate = saleDate,
            PaymentMethod = request.PaymentMethod,
            TaxRate = TaxRateFor(request.Fiscal, request.TaxRate, tenant),
            PricesIncludedTax = tenant.PricesIncludeTax,
            WarrantyDays = warranty.Days,
            WarrantyUntil = warranty.Until,
            DueDate = request.DueDate,
            Notes = Truncate(request.Notes, 2000)
        };

        db.Sales.Add(sale);

        if (request.Fiscal)
            await AssignFiscalNumberAsync(sale, request.CustomerTaxId, request.CustomerName, ct);

        var sequence = 0;
        foreach (var line in request.Lines)
            sequence = await AddLineAsync(sale, line, scope, ++sequence, ct);

        Recalculate(sale);
        await EnsureCustomerIdentifiedAsync(sale, ct);
        SettleOnCreation(sale, request.InitialPayment, request.PaymentMethod);

        await db.SaveChangesAsync(ct);

        return await GetAsync(sale.Id, ct);
    }

    public async Task<SaleDetailDto> CloseWorkOrderAsync(
        CloseWorkOrderRequest request, CancellationToken ct = default)
    {
        var scope = AccessScope.From(tenantContext);
        scope.EnsureManagement();

        var order = await db.WorkOrders
            .Include(w => w.Vehicle)
            .Include(w => w.Equipment)
            .Include(w => w.Tasks)
            .FirstOrDefaultAsync(w => w.Id == request.WorkOrderId, ct)
            ?? throw new NotFoundException("La orden de trabajo no existe.");

        scope.EnsureBranchAllowed(order.BranchId);

        if (order.Status == WorkOrderStatus.Cancelled)
            throw new ConflictException("La orden está cancelada: no se puede facturar.");

        // Una orden solo se cobra una vez. Si hubo que corregir, primero se anula la venta.
        if (await db.Sales.AnyAsync(s => s.WorkOrderId == order.Id && !s.IsVoided, ct))
            throw new ConflictException(
                "Esta orden ya tiene una venta. Anúlela antes de volver a cerrarla.");

        // Una orden de reclamo que se resolvió como garantía la paga el taller: facturarla
        // sería cobrarle al cliente el trabajo que el taller aceptó rehacer. Se entrega y se
        // pasa a Entregada sin venta, y lo que costó queda en el reclamo.
        if (order.WarrantyCovered == true)
            throw new AppException(
                "Esta orden se resolvió como garantía: no se le cobra al cliente. Entregue el "
                + "vehículo y pásela a Entregada.");

        // Sin decidir tampoco se factura: es justo la decisión que dice quién paga.
        if (order.ClaimId is not null && order.WarrantyCovered is null)
            throw new AppException(
                "Antes de cobrar, diga si el reclamo lo cubre la garantía o no. Está en el "
                + "recuadro del reclamo, arriba.");

        var tenant = await CurrentTenantAsync(ct);

        var saleDate = clock.UtcNow;
        var warranty = WarrantyFor(request.WarrantyDays, tenant, saleDate);

        var sale = new Sale
        {
            BranchId = order.BranchId,
            CustomerId = order.Vehicle?.CustomerId ?? order.Equipment!.CustomerId,
            VehicleId = order.VehicleId,
            EquipmentId = order.EquipmentId,
            WorkOrderId = order.Id,
            Number = await NextNumberAsync(order.BranchId, ct),
            SaleDate = saleDate,
            PaymentMethod = request.PaymentMethod,
            TaxRate = TaxRateFor(request.Fiscal, request.TaxRate, tenant),
            PricesIncludedTax = tenant.PricesIncludeTax,
            WarrantyDays = warranty.Days,
            WarrantyUntil = warranty.Until,
            DueDate = request.DueDate,
            Notes = Truncate(request.Notes, 2000)
        };

        db.Sales.Add(sale);

        if (request.Fiscal)
            await AssignFiscalNumberAsync(sale, request.CustomerTaxId, request.CustomerName, ct);

        var sequence = 0;

        // Los repuestos ya salieron de la bodega al consumirlos en la orden: aquí solo se
        // facturan. Volver a descontarlos duplicaría la salida.
        //
        // Los marcados como comprados en una casa de repuestos **no se facturan**: esos los
        // paga el cliente aparte. El taller factura su mano de obra y lo que salió de su
        // bodega. Siguen apareciendo en la orden y en la cotización —el cliente tiene que
        // saber el costo completo— pero no entran a la venta, así que tampoco a caja ni a
        // cuentas por cobrar.
        //
        // La bandera es explícita y no se deduce de `PartId`: a mano también se carga un
        // repuesto propio que sencillamente no está en el catálogo, y ese sí se factura.
        //
        // Salvo que al cerrar se pida incluirlos: cuando la casa de repuestos le facturó al
        // taller, ese repuesto es un gasto suyo y tiene que volver a salir como venta, o
        // queda un gasto sin ingreso que lo respalde.
        // Lo que está por confirmar no se factura: nunca salió de bodega, y cobrarlo sería
        // cobrar un repuesto que el taller todavía tiene. Entregar la orden ya lo exige
        // confirmado, así que esto es el segundo candado, no el primero.
        var parts = await db.WorkOrderParts.AsNoTracking()
            .Where(p => p.WorkOrderId == order.Id
                && p.ConfirmedOn != null
                && (request.IncludeOutsideParts || !p.BoughtOutside))
            .Select(p => new
            {
                p.PartId,
                Name = p.Part != null ? p.Part.Name + " (" + p.Part.Sku + ")" : p.Description!,
                p.Quantity,
                p.UnitPrice,
                p.UnitCost
            })
            .ToListAsync(ct);

        foreach (var part in parts)
        {
            sale.Lines.Add(new SaleLine
            {
                LineType = LineType.Part,
                PartId = part.PartId,
                Description = part.Name,
                Sequence = ++sequence,
                Quantity = part.Quantity,
                UnitPrice = part.UnitPrice,
                UnitCost = part.UnitCost,
                Total = part.Quantity * part.UnitPrice
            });
        }

        // La mano de obra de la cotización aprobada manda sobre la de los pasos: es el precio
        // que el cliente vio y aceptó, y cobrarle otro al entregar es donde se pierden los
        // clientes. Los repuestos no salen de aquí: esos se cobran como salieron de la bodega.
        if (request.IncludeLabor && request.LaborFromQuoteId is { } quoteId)
        {
            var quote = await db.Quotes.AsNoTracking()
                .Include(q => q.Lines)
                .FirstOrDefaultAsync(q => q.Id == quoteId, ct)
                ?? throw new NotFoundException("La cotización no existe.");

            if (quote.WorkOrderId != order.Id)
                throw new AppException("La cotización no es de esta orden de trabajo.");

            foreach (var line in quote.Lines.Where(l => l.LineType == LineType.Labor)
                         .OrderBy(l => l.Sequence))
            {
                sale.Lines.Add(new SaleLine
                {
                    LineType = LineType.Labor,
                    LaborServiceId = line.LaborServiceId,
                    Description = line.Description,
                    Sequence = ++sequence,
                    Quantity = line.Quantity,
                    UnitPrice = line.UnitPrice,
                    Discount = line.Discount,
                    UnitCost = 0,
                    Total = line.Total
                });
            }
        }
        // En modo manual la mano de obra es una sola línea: el taller acordó un precio por el
        // trabajo, no por cada paso, y desglosarlo inventando cifras sería mentir en la factura.
        else if (request.IncludeLabor && order.LaborMode == LaborMode.Manual)
        {
            if (order.ManualLaborTotal is { } manual && manual > 0)
            {
                sale.Lines.Add(new SaleLine
                {
                    LineType = LineType.Labor,
                    Description = "Mano de obra",
                    Sequence = ++sequence,
                    Quantity = 1,
                    UnitPrice = manual,
                    UnitCost = 0,
                    Total = manual
                });
            }
        }
        else if (request.IncludeLabor)
        {
            var serviceIds = order.Tasks.Where(t => t.LaborServiceId is not null)
                .Select(t => t.LaborServiceId!.Value)
                .Distinct()
                .ToList();

            var services = await db.LaborServices.AsNoTracking()
                .Where(s => serviceIds.Contains(s.Id))
                .ToDictionaryAsync(s => s.Id, ct);

            foreach (var task in order.Tasks.OrderBy(t => t.Sequence))
            {
                var service = task.LaborServiceId is { } serviceId
                    ? services.GetValueOrDefault(serviceId)
                    : null;

                // El precio a mano manda; si no lo hay, la tarifa del catálogo con las horas
                // reales, y si el técnico no las registró, las estimadas. Un paso sin precio
                // es trabajo que no se cobra y no genera línea.
                if (task.PriceWith(service) is not { } price || price <= 0) continue;

                sale.Lines.Add(new SaleLine
                {
                    LineType = LineType.Labor,
                    LaborServiceId = service?.Id,
                    Description = task.Title,
                    Sequence = ++sequence,
                    Quantity = 1,
                    UnitPrice = price,
                    UnitCost = 0,
                    Total = price
                });
            }
        }

        // El bodegaje, si el Dueño decidió cobrarlo. Llega ya calculado y revisado por él: el
        // sistema lo propone en la pantalla, pero nunca lo cobra solo. Va como mano de obra
        // porque es un servicio del taller, no una pieza que salga de bodega.
        if (request.StorageCharge is { } bodegaje && bodegaje > 0)
        {
            var dias = request.StorageDays is { } d && d > 0 ? d : 0;

            sale.Lines.Add(new SaleLine
            {
                LineType = LineType.Labor,
                Description = dias > 0
                    ? $"Bodegaje · {dias} día{(dias == 1 ? "" : "s")}"
                    : "Bodegaje",
                Sequence = ++sequence,
                Quantity = 1,
                UnitPrice = bodegaje,
                UnitCost = 0,
                Total = bodegaje
            });
        }

        if (sale.Lines.Count == 0)
            throw new AppException(
                "La orden no tiene repuestos ni mano de obra que cobrar. Cargue lo trabajado antes de cerrarla.");

        // Un repuesto en cero es uno que el técnico cargó sin poder ponerle precio. Facturar
        // así es regalarlo sin querer, así que se corta y se dice cuál falta valorar.
        if (sale.Lines.FirstOrDefault(l => l.LineType == LineType.Part && l.UnitPrice == 0)
            is { } sinPrecio)
        {
            throw new AppException(
                $"«{sinPrecio.Description}» no tiene precio. Póngaselo en la orden antes de facturar.");
        }

        Recalculate(sale);
        await EnsureCustomerIdentifiedAsync(sale, ct);
        SettleOnCreation(sale, request.InitialPayment, request.PaymentMethod);

        if (request.MarkAsDelivered && order.Status != WorkOrderStatus.Delivered)
        {
            // Se salta la validación de transiciones a propósito: cobrar y entregar es un
            // acto único, y la orden puede estar en cualquier estado abierto cuando ocurre.
            var previous = order.Status;
            order.Status = WorkOrderStatus.Delivered;
            order.ClosedAt = clock.UtcNow;

            db.WorkOrderStatusHistory.Add(new WorkOrderStatusHistory
            {
                WorkOrderId = order.Id,
                FromStatus = previous,
                ToStatus = WorkOrderStatus.Delivered,
                ChangedAt = clock.UtcNow,
                ChangedByUserId = scope.UserId,
                Note = $"Vehículo entregado y facturado en {sale.Number}.",
                IsVisibleToCustomer = true
            });
        }

        // Lo que se le recomendó al cliente al entregar. Es opcional: hay trabajos que no
        // vuelven, y la pantalla de cierre lo propone pero deja borrarlo.
        if (request.NextServiceAt is { } proximo)
        {
            // A UTC antes de guardar: Npgsql rechaza un DateTimeOffset con offset distinto de
            // cero en un `timestamptz`, y un cliente hondureño manda −06:00 con toda la razón.
            order.NextServiceAt = proximo.ToUniversalTime();
            order.NextServiceRemindedAt = null;
        }

        if (request.NextServiceMileage is { } km) order.NextServiceMileage = km;

        await db.SaveChangesAsync(ct);
        return await GetAsync(sale.Id, ct);
    }

    public async Task<SaleDetailDto> VoidAsync(
        Guid id, VoidSaleRequest request, CancellationToken ct = default)
    {
        var scope = AccessScope.From(tenantContext);
        scope.EnsureManagement();

        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new AppException("Una anulación necesita motivo.");

        var sale = await db.Sales.Include(s => s.Lines).FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new NotFoundException("La venta no existe.");

        // Al Encargado de otra sucursal, 404: la factura no es suya.
        scope.EnsureBranchAllowed(sale.BranchId);

        if (sale.IsVoided) throw new ConflictException("La venta ya está anulada.");

        var ahora = clock.UtcNow;
        if (!CorreccionDePostventa.SePuedeAnular(sale.SaleDate, sale.IsFiscal, ahora))
        {
            throw new ConflictException(sale.IsFiscal
                ? $"La factura {sale.Number} es de un mes ya cerrado y no se puede anular: "
                  + "eso se corrige con una nota de crédito, no aquí."
                : $"El comprobante {sale.Number} tiene más de "
                  + $"{CorreccionDePostventa.DiasParaAnularSinCai} días y ya no se puede anular.");
        }

        // Si el cliente ya había abonado, el dinero existe y tiene que ir a alguna parte: o se
        // le devolvió, o se aplica a la factura nueva. Sin esa línea escrita, el descuadre de
        // caja aparece un mes después y ya nadie se acuerda de qué pasó.
        var abonado = await db.SalePayments.Where(p => p.SaleId == sale.Id).SumAsync(p => p.Amount, ct);
        if (abonado > 0 && string.IsNullOrWhiteSpace(request.PaymentsNote))
        {
            throw new AppException(
                $"Esta venta tiene {abonado:N2} ya cobrados. Escriba qué se hizo con ese dinero: "
                + "si se le devolvió al cliente o si se aplica a la factura nueva.");
        }

        sale.IsVoided = true;
        sale.VoidReason = Truncate(request.Reason, 500);
        sale.VoidedAt = ahora;
        sale.VoidPaymentsNote = abonado > 0 ? Truncate(request.PaymentsNote, 500) : null;

        // Solo se devuelve el stock de las ventas de mostrador: los repuestos de una orden
        // salieron al consumirlos, y su devolución se maneja quitándolos de la orden.
        if (sale.WorkOrderId is null)
        {
            foreach (var line in sale.Lines.Where(l => l.LineType == LineType.Part && l.PartId is not null))
            {
                await stock.ReturnAsync(
                    sale.BranchId, line.PartId!.Value, line.Quantity, Guid.Empty, scope.UserId,
                    $"Anulación de {sale.Number}", ct);
            }
        }

        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<SaleDetailDto> RegisterPaymentAsync(
        Guid id, RegisterPaymentRequest request, CancellationToken ct = default)
    {
        var scope = AccessScope.From(tenantContext);
        scope.EnsureManagement();

        var sale = await db.Sales.Include(s => s.Payments)
            .FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new NotFoundException("La venta no existe.");

        scope.EnsureBranchAllowed(sale.BranchId);

        if (sale.IsVoided)
            throw new ConflictException("La venta está anulada: no admite abonos.");

        if (request.Amount <= 0)
            throw new AppException("El abono tiene que ser mayor que cero.");

        var balance = sale.Total - sale.Payments.Sum(p => p.Amount);

        if (balance <= 0)
            throw new ConflictException("La venta ya está pagada por completo.");

        // Cobrar de más no es un abono, es otra cosa: o el total está mal —y entonces se
        // anula la venta— o hay que devolver la diferencia. Aceptarlo dejaría un saldo
        // negativo que ningún reporte sabría leer.
        if (request.Amount > balance)
            throw new AppException($"El abono excede el saldo pendiente ({balance:0.00}).");

        db.SalePayments.Add(new SalePayment
        {
            SaleId = sale.Id,
            Amount = request.Amount,
            Method = request.Method,
            PaidAt = request.PaidAt ?? clock.UtcNow,
            Reference = Truncate(request.Reference, 100),
            Notes = Truncate(request.Notes, 500)
        });

        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    /// <summary>
    /// Borrar un abono es corregir una captura, no devolver dinero: para eso se anula la
    /// venta entera. Por eso no pide motivo.
    ///
    /// Pero la fila se va de verdad —no hay borrado lógico— y con ella quién la había
    /// registrado. Un pago que desaparece sin dejar nada es justo lo que nadie podría
    /// reconstruir después, así que el borrado queda escrito en el log antes de ocurrir.
    /// </summary>
    public async Task<SaleDetailDto> RemovePaymentAsync(
        Guid id, Guid paymentId, CancellationToken ct = default)
    {
        var scope = AccessScope.From(tenantContext);
        scope.EnsureManagement();

        var payment = await db.SalePayments
            .Include(p => p.Sale)
            .FirstOrDefaultAsync(p => p.Id == paymentId && p.SaleId == id, ct)
            ?? throw new NotFoundException("El abono no existe.");

        scope.EnsureBranchAllowed(payment.Sale.BranchId);

        logger.LogWarning(
            "Abono borrado: {Monto} del {Fecha:yyyy-MM-dd} en la venta {VentaId}. "
            + "Lo registró {AutorId} y lo borra {UsuarioId}",
            payment.Amount, payment.PaidAt, id, payment.CreatedByUserId, tenantContext.UserId);

        db.SalePayments.Remove(payment);
        await db.SaveChangesAsync(ct);

        return await GetAsync(id, ct);
    }

    /// <summary>
    /// El Cliente también puede descargarla: <see cref="GetAsync"/> ya le niega las ajenas,
    /// así que no hace falta otra comprobación aquí.
    /// </summary>
    public async Task<byte[]> PdfAsync(Guid id, CancellationToken ct = default)
    {
        var sale = await GetAsync(id, ct);

        var tenant = await db.Tenants.AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == tenantContext.TenantId, ct)
            ?? throw new NotFoundException("El taller no existe.");

        var logo = await tenants.TryGetLogoBytesAsync(tenant.Id, ct);

        // Aquí `sale` ya es el DTO, así que la versión del documento se pregunta aparte: una
        // lectura escalar por el índice primario, muchísimo más barata que recomponer el PDF.
        var version = await db.Sales.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => x.UpdatedAt ?? x.CreatedAt)
            .FirstAsync(ct);

        return await documentos.GetOrCreateAsync(
            $"factura:{sale.Id}:{version:O}", DuracionDeFactura,
            () => Task.FromResult(InvoicePdf.Render(
                sale, tenant.Name, tenant.LegalName, tenant.Phone, tenant.TaxId,
                tenant.Email, tenant.Address, logo)));
    }

    /// <summary>
    /// La carta de venta del vehículo. Es del mostrador —Dueño y Encargado—, no del técnico.
    /// </summary>
    /// <remarks>
    /// No se cachea a propósito, al revés que la factura: la carta se arma con datos del
    /// vehículo y del cliente, que se corrigen por su cuenta sin tocar la venta. Un VIN
    /// arreglado tiene que salir bien en la siguiente impresión, no en media hora.
    /// </remarks>
    public async Task<byte[]> LetterPdfAsync(Guid id, CancellationToken ct = default)
    {
        AccessScope.From(tenantContext).EnsureManagement();

        var tenant = await db.Tenants.AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == tenantContext.TenantId, ct)
            ?? throw new NotFoundException("El taller no existe.");

        // Para el taller que solo repara, esto no existe: 404 y no 403, como todo lo que queda
        // fuera de su alcance.
        if (!tenant.VehicleSalesEnabled) throw new NotFoundException();

        var sale = await db.Sales.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new NotFoundException("La venta no existe.");

        if (sale.IsVoided)
            throw new AppException("La venta está anulada: su carta ya no ampara nada.");

        if (sale.VehicleId is not { } vehicleId)
            throw new AppException("La venta no tiene vehículo, así que no hay carta que hacer.");

        if (sale.CustomerId is not { } customerId)
            throw new AppException("La carta la firma un comprador: esta venta se registró sin cliente.");

        var vehicle = await db.Vehicles.AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == vehicleId, ct)
            ?? throw new NotFoundException("El vehículo de la venta ya no existe.");

        var customer = await db.Customers.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == customerId, ct)
            ?? throw new NotFoundException("El cliente de la venta ya no existe.");

        var carta = new SaleLetterDto(
            sale.Number,
            sale.SaleDate,
            sale.Total,
            // La moneda es del taller: la venta no la guarda.
            tenant.Currency,
            sale.PaymentMethod,
            sale.Notes,
            // El nombre de facturación manda si lo hay: es el que la venta ya imprime.
            string.IsNullOrWhiteSpace(customer.BillingName)
                ? customer.FullName
                : customer.BillingName,
            customer.DocumentId,
            customer.TaxId,
            customer.Address,
            customer.Phone,
            vehicle.Type,
            vehicle.Brand,
            vehicle.Model,
            vehicle.Year,
            vehicle.Plate,
            vehicle.Vin,
            vehicle.EngineNumber,
            vehicle.Displacement,
            vehicle.Color);

        // Solo se baja el logo si el taller tiene uno: sin esto, cada carta de un taller sin
        // logo sería un viaje al bucket para traer nada.
        var logo = tenant.LogoStorageKey is null
            ? null
            : await tenants.TryGetLogoBytesAsync(tenant.Id, ct);

        return SaleLetterPdf.Render(
            carta, tenant.Name, tenant.LegalName, tenant.TaxId, tenant.Address, tenant.Phone,
            logo);
    }

    public async Task<byte[]> InvoicePdfByOrderTokenAsync(
        Guid token, CancellationToken ct = default)
    {
        // Dos pasos a propósito: primero la orden del token —que es la credencial—, y solo
        // después su factura. Así el 404 distingue «este enlace no existe» de «esta orden
        // todavía no se ha facturado», que son dos cosas distintas para quien lo abre.
        var order = await db.WorkOrders.AsNoTracking().IgnoreQueryFilters()
            .Where(w => w.PublicToken == token)
            .Select(w => new { w.Id, w.TenantId, w.Number })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("El enlace no es válido.");

        tenantContext.SetTenant(order.TenantId);

        var sale = await db.Sales.AsNoTracking().IgnoreQueryFilters()
            .Include(s => s.Branch)
            .Include(s => s.Lines)
            .Include(s => s.Payments)
            .Where(s => s.TenantId == order.TenantId && s.WorkOrderId == order.Id && !s.IsVoided)
            .OrderByDescending(s => s.SaleDate)
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException($"La orden {order.Number} todavía no tiene factura.");

        var detail = await MapAsync(sale, showCost: false, ct);

        var tenant = await db.Tenants.AsNoTracking().IgnoreQueryFilters()
            .FirstAsync(t => t.Id == order.TenantId, ct);

        var logo = await tenants.TryGetLogoBytesAsync(tenant.Id, ct);

        return await documentos.GetOrCreateAsync(
            $"factura:{sale.Id}:{sale.UpdatedAt ?? sale.SaleDate:O}", DuracionDeFactura,
            () => Task.FromResult(InvoicePdf.Render(
                detail, tenant.Name, tenant.LegalName, tenant.Phone, tenant.TaxId,
                tenant.Email, tenant.Address, logo)));
    }

    // ---------- Estado de cuenta ----------

    public async Task<CustomerStatementDto> StatementAsync(
        Guid customerId, CancellationToken ct = default)
    {
        AccessScope.From(tenantContext).EnsureManagement();

        var customer = await db.Customers.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == customerId, ct)
            ?? throw new NotFoundException("El cliente no existe.");

        var tenant = await CurrentTenantAsync(ct);

        return await BuildStatementAsync(customer, tenant, ct);
    }

    public async Task<byte[]> StatementPdfAsync(Guid customerId, CancellationToken ct = default)
    {
        var statement = await StatementAsync(customerId, ct);
        var tenant = await CurrentTenantAsync(ct);
        var logo = await tenants.TryGetLogoBytesAsync(tenant.Id, ct);

        return StatementPdf.Render(
            statement, tenant.Name, tenant.LegalName, tenant.Phone, tenant.TaxId,
            tenant.Email, tenant.Address, logo);
    }

    public async Task<WhatsAppLinkDto> StatementLinkAsync(
        Guid customerId, CancellationToken ct = default)
    {
        AccessScope.From(tenantContext).EnsureManagement();

        var customer = await db.Customers.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == customerId, ct)
            ?? throw new NotFoundException("El cliente no existe.");

        var tenant = await CurrentTenantAsync(ct);
        var statement = await BuildStatementAsync(customer, tenant, ct);

        if (statement.Sales.Count == 0)
            // Sin el nombre a propósito: este mensaje se registra en el log, y el usuario
            // acaba de elegir al cliente, así que ya sabe de quién se le habla.
            throw new AppException("Este cliente no tiene saldo pendiente.");

        var url = StatementUrlFor(customer.PublicToken);

        // Armado para que el Dueño no teclee nada: solo toca enviar.
        var message =
            $"Hola {customer.FullName}, le saluda {tenant.Name}. "
            + $"Su saldo pendiente con nosotros es de {tenant.Currency} {statement.Total:N2}"
            + (statement.Sales.Count == 1
                ? $" de la factura {statement.Sales[0].Number}"
                : $" en {statement.Sales.Count} facturas")
            + $".\n\nAquí puede ver el detalle y sus abonos:\n{url}";

        return new WhatsAppLinkDto(
            $"https://wa.me/{Uri.EscapeDataString(customer.Phone)}?text={Uri.EscapeDataString(message)}",
            customer.Phone,
            message);
    }

    public async Task<CustomerStatementDto> StatementPublicAsync(
        Guid token, CancellationToken ct = default)
    {
        var customer = await FindByStatementTokenAsync(token, ct);
        tenantContext.SetTenant(customer.TenantId);

        var tenant = await db.Tenants.IgnoreQueryFilters()
            .FirstAsync(t => t.Id == customer.TenantId, ct);

        return await BuildStatementAsync(customer, tenant, ct);
    }

    public async Task<byte[]> StatementPdfPublicAsync(Guid token, CancellationToken ct = default)
    {
        var customer = await FindByStatementTokenAsync(token, ct);
        tenantContext.SetTenant(customer.TenantId);

        var tenant = await db.Tenants.IgnoreQueryFilters()
            .FirstAsync(t => t.Id == customer.TenantId, ct);

        var statement = await BuildStatementAsync(customer, tenant, ct);
        var logo = await tenants.TryGetLogoBytesAsync(tenant.Id, ct);

        return await documentos.GetOrCreateAsync(
            $"estado:{customer.Id}", DuracionDeEstado,
            () => Task.FromResult(StatementPdf.Render(
                statement, tenant.Name, tenant.LegalName, tenant.Phone, tenant.TaxId,
                tenant.Email, tenant.Address, logo)));
    }

    public async Task<TenantLogo?> StatementLogoPublicAsync(
        Guid token, CancellationToken ct = default)
    {
        var customer = await FindByStatementTokenAsync(token, ct);
        return await tenants.GetLogoAsync(customer.TenantId, ct);
    }

    private async Task<Customer> FindByStatementTokenAsync(Guid token, CancellationToken ct) =>
        await db.Customers.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.PublicToken == token, ct)
        ?? throw new NotFoundException("El enlace no es válido.");

    /// <summary>
    /// Solo las facturas con saldo, con sus abonos. Se salta el filtro de tenant porque el
    /// enlace público entra sin sesión: el tenant ya salió del token y se acota a mano.
    /// </summary>
    private async Task<CustomerStatementDto> BuildStatementAsync(
        Customer customer, Tenant tenant, CancellationToken ct)
    {
        var ahora = clock.UtcNow;
        var vencidoAntesDe = clock.StartOfToday();

        var sales = await db.Sales.AsNoTracking().IgnoreQueryFilters()
            .Where(s => s.TenantId == customer.TenantId
                        && s.CustomerId == customer.Id
                        && !s.IsVoided
                        && s.Total > (s.Payments.Sum(p => (decimal?)p.Amount) ?? 0))
            // El mismo orden que en Por cobrar: primero lo que vence antes, y lo que se
            // entregó sin fecha acordada al final.
            .OrderBy(s => s.DueDate == null).ThenBy(s => s.DueDate).ThenBy(s => s.SaleDate)
            .Select(s => new StatementSaleDto(
                s.Number,
                db.WorkOrders.IgnoreQueryFilters()
                    .Where(w => w.Id == s.WorkOrderId).Select(w => w.Number).FirstOrDefault(),
                s.Branch.Name,
                s.SaleDate,
                s.DueDate,
                s.DueDate != null && s.DueDate < vencidoAntesDe,
                s.Total,
                s.Payments.Sum(p => (decimal?)p.Amount) ?? 0,
                s.Total - (s.Payments.Sum(p => (decimal?)p.Amount) ?? 0),
                s.Payments
                    .OrderBy(p => p.PaidAt)
                    .Select(p => new StatementPaymentDto(p.PaidAt, p.Method, p.Reference, p.Amount))
                    .ToList()))
            .ToListAsync(ct);

        return new CustomerStatementDto(
            customer.Id,
            customer.FullName,
            tenant.Name,
            // Bajo el token del cliente, no bajo el id del taller: la página es anónima y no
            // debe filtrar ningún id con el que llegar a otra parte de la API.
            tenant.LogoStorageKey is null
                ? null
                : $"/public/statements/{customer.PublicToken}/logo",
            tenant.Phone,
            customer.BillingName,
            customer.TaxId,
            customer.Phone,
            tenant.Currency,
            ahora,
            sales.Sum(s => s.Balance),
            sales.Where(s => s.IsOverdue).Sum(s => s.Balance),
            sales);
    }

    /// <summary>
    /// Apunta al web, no a la API: el cliente abre una página, no un JSON. Igual que el enlace
    /// de la cotización, sale de <c>PublicBaseUrl</c>.
    /// </summary>
    private string StatementUrlFor(Guid token)
    {
        var baseUrl = configuration["PublicBaseUrl"]?.TrimEnd('/');

        if (string.IsNullOrWhiteSpace(baseUrl))
            throw new AppException(
                "Falta configurar PublicBaseUrl: sin ella el enlace del estado de cuenta no "
                + "lleva a ningún lado.");

        return $"{baseUrl}/c/{token}";
    }

    // ---------- Interno ----------

    private IQueryable<Sale> Scoped(AccessScope scope)
    {
        // Las ventas son del negocio: el técnico no las ve, y el cliente solo las suyas
        // —su factura—, nunca las de otros.
        if (scope.IsTechnician)
            throw new ForbiddenException("Las ventas son solo para el Dueño.");

        var q = db.Sales.AsNoTracking();

        if (scope.IsCustomer) return q.Where(s => s.CustomerId == scope.CustomerId);

        // El Encargado cobra y anula lo de sus sucursales; las de las otras no las ve.
        if (scope.BranchFilter() is { } suyas) return q.Where(s => suyas.Contains(s.BranchId));

        return q;
    }

    private async Task<int> AddLineAsync(
        Sale sale, SaleLineRequest request, AccessScope scope, int sequence, CancellationToken ct)
    {
        if (request.Quantity <= 0)
            throw new AppException("La cantidad debe ser mayor que cero.");

        var line = new SaleLine
        {
            LineType = request.LineType,
            Sequence = sequence,
            Quantity = request.Quantity,
            Discount = request.Discount
        };

        if (request.LineType == LineType.Part)
        {
            var part = request.PartId is { } partId
                ? await db.Parts.FirstOrDefaultAsync(p => p.Id == partId, ct)
                    ?? throw new NotFoundException("El repuesto no existe.")
                : throw new AppException("Una línea de repuesto necesita el repuesto.");

            line.PartId = part.Id;
            line.Description = Describe(request.Description, $"{part.Name} ({part.Sku})");
            line.UnitPrice = request.UnitPrice ?? part.SalePrice;
            line.UnitCost = part.CostPrice;

            // La venta de mostrador sí descuenta: nadie pasó por una orden de trabajo.
            await stock.ConsumeAsync(
                sale.BranchId, part.Id, request.Quantity, Guid.Empty, scope.UserId, ct);
        }
        else
        {
            var service = request.LaborServiceId is { } serviceId
                ? await db.LaborServices.FirstOrDefaultAsync(s => s.Id == serviceId, ct)
                    ?? throw new NotFoundException("El servicio no existe.")
                : null;

            line.LaborServiceId = service?.Id;
            line.Description = Describe(request.Description, service?.Name);
            line.UnitPrice = request.UnitPrice
                ?? service?.PriceFor(null) ?? 0;
            line.UnitCost = 0;
        }

        line.Total = Math.Max(0, line.Quantity * line.UnitPrice - line.Discount);
        sale.Lines.Add(line);

        return sequence;
    }

    private static string Describe(string? given, string? fromCatalog) =>
        given?.Trim() is { Length: > 0 } text
            ? text[..Math.Min(text.Length, 500)]
            : fromCatalog ?? throw new AppException("La línea necesita una descripción.");

    /// <summary>
    /// El ISV que lleva la venta: el del taller cuando se factura con CAI, y cero cuando no.
    /// </summary>
    /// <remarks>
    /// El impuesto se traslada al SAR con la factura que lo respalda. Un comprobante sin CAI
    /// no es esa factura, así que cobrar ISV ahí sería cobrarle al cliente un impuesto que
    /// nadie va a declarar. Por eso la tasa pedida tampoco manda: sin CAI no hay impuesto.
    /// </remarks>
    private static decimal TaxRateFor(bool fiscal, decimal? requested, Tenant tenant) =>
        fiscal ? requested ?? tenant.DefaultTaxRate : 0m;

    /// <summary>
    /// La garantía de este trabajo: los días pedidos, o los del taller si no se pidieron.
    /// Cero —o un taller que no da garantía— deja la venta sin ella.
    /// </summary>
    /// <remarks>
    /// Se congela la fecha además de los días: cambiar mañana la garantía del taller no
    /// puede mover la de un trabajo ya entregado, que es lo que el cliente tiene por escrito.
    /// </remarks>
    private static (int? Days, DateTimeOffset? Until) WarrantyFor(
        int? requested, Tenant tenant, DateTimeOffset saleDate)
    {
        var days = requested ?? tenant.DefaultWarrantyDays;
        return days > 0 ? (days, saleDate.AddDays(days)) : (null, null);
    }

    /// <summary>
    /// Los importes se calculan aquí y nunca se aceptan del cliente: es lo que se cobra y lo
    /// que después tiene que cuadrar con la caja.
    /// </summary>
    private static void Recalculate(Sale sale)
    {
        sale.Subtotal = sale.Lines.Sum(l => l.Quantity * l.UnitPrice);
        sale.DiscountTotal = sale.Lines.Sum(l => l.Discount);
        sale.CostTotal = sale.Lines.Sum(l => l.Quantity * l.UnitCost);

        // Con el impuesto dentro, el total es lo que suman las líneas y el ISV se saca hacia
        // atrás; con el impuesto aparte, se le suma. La regla vive en Isv, no aquí.
        var (total, impuesto) = Isv.Totales(
            sale.Subtotal - sale.DiscountTotal, sale.TaxRate, sale.PricesIncludedTax);

        sale.Total = total;
        sale.TaxTotal = impuesto;
    }

    /// <summary>
    /// Emite el correlativo fiscal de la sucursal y deja en la venta una copia del CAI, del
    /// rango y de la fecha límite.
    ///
    /// La copia es a propósito: el rango se agota y se reemplaza, y una factura ya impresa no
    /// puede cambiar de contenido porque el taller renovó su CAI. El número consumido no
    /// vuelve al rango ni cuando la factura se anula, que es lo que exige el régimen.
    /// </summary>
    private async Task AssignFiscalNumberAsync(
        Sale sale, string? customerTaxId, string? customerName, CancellationToken ct)
    {
        var range = await db.FiscalRanges
            .FirstOrDefaultAsync(r => r.BranchId == sale.BranchId && r.IsActive, ct)
            ?? throw new AppException(
                "Esta sucursal no tiene CAI registrado. Regístrelo en Taller → Facturación, " +
                "o emita la venta sin CAI.");

        if (range.IssueDeadline <= clock.UtcNow)
            throw new AppException(
                $"El CAI venció el {range.IssueDeadline.ToLocalTime():dd/MM/yyyy}. " +
                "Pida uno nuevo al SAR y regístrelo antes de facturar.");

        if (range.NextNumber > range.RangeEnd)
            throw new AppException(
                "Se agotó el rango autorizado. Pida uno nuevo al SAR y regístrelo antes de facturar.");

        sale.FiscalRangeId = range.Id;
        sale.FiscalNumber = range.Format(range.NextNumber);
        sale.FiscalCai = range.Cai;
        sale.FiscalRangeText = range.RangeText;
        sale.FiscalIssueDeadline = range.IssueDeadline;

        range.NextNumber++;

        // A quién se le factura: lo que venga escrito manda, y si no, lo que tenga la ficha.
        // El RTN sin ninguno de los dos deja la factura a consumidor final, que es lo correcto;
        // el nombre cae al del cliente, que es el que se imprimía siempre.
        var rtnEscrito = Limpio(customerTaxId);
        var nombreEscrito = Limpio(customerName);

        var ficha = sale.CustomerId is { } customerId
            ? await db.Customers.AsNoTracking()
                .Where(c => c.Id == customerId)
                .Select(c => new { c.TaxId, c.BillingName, c.FullName })
                .FirstOrDefaultAsync(ct)
            : null;

        sale.CustomerTaxId = rtnEscrito ?? ficha?.TaxId;

        // Se congela siempre, no solo cuando lo cambian: la ficha se corrige mañana y una
        // factura ya emitida no puede cambiar de nombre.
        sale.CustomerName = nombreEscrito ?? ficha?.BillingName ?? ficha?.FullName;
    }

    private static string? Limpio(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// Arriba de este monto, la factura fiscal no puede salir a nombre de «Consumidor final»:
    /// el régimen obliga a consignar quién compró.
    /// </summary>
    private const decimal LimiteConsumidorFinal = 10_000m;

    /// <summary>
    /// Comprueba que una factura fiscal grande lleve identificado al cliente. Se llama después
    /// de calcular el total, que es cuando se sabe si pasa del límite.
    /// </summary>
    private async Task EnsureCustomerIdentifiedAsync(Sale sale, CancellationToken ct)
    {
        if (sale.FiscalNumber is null || sale.Total <= LimiteConsumidorFinal) return;
        if (!string.IsNullOrWhiteSpace(sale.CustomerTaxId)) return;

        var identidad = sale.CustomerId is { } customerId
            ? await db.Customers.AsNoTracking()
                .Where(c => c.Id == customerId)
                .Select(c => c.DocumentId)
                .FirstOrDefaultAsync(ct)
            : null;

        if (string.IsNullOrWhiteSpace(identidad))
            throw new AppException(
                $"Arriba de L {LimiteConsumidorFinal:N0} la factura no puede salir a consumidor " +
                "final: anote el RTN o el número de identidad del cliente en su ficha.");
    }

    /// <summary>Correlativo por sucursal, ej. "VTA-MTZ-000312".</summary>
    private async Task<string> NextNumberAsync(Guid branchId, CancellationToken ct)
    {
        var branch = await db.Branches.FirstAsync(b => b.Id == branchId, ct);
        branch.SaleSequence++;

        var prefix = string.IsNullOrEmpty(branch.Code) ? "VTA" : $"VTA-{branch.Code}";
        return $"{prefix}-{branch.SaleSequence:D6}";
    }

    private async Task<Tenant> CurrentTenantAsync(CancellationToken ct) =>
        await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantContext.TenantId, ct)
        ?? throw new NotFoundException("El taller no existe.");

    /// <param name="showCost">
    /// Falso para el cliente y para el enlace público: el costo y quién recibió cada abono son
    /// datos del negocio. Se pasa suelto y no como <see cref="AccessScope"/> porque el enlace
    /// público entra sin sesión y no hay alcance que construir.
    /// </param>
    private async Task<SaleDetailDto> MapAsync(Sale sale, bool showCost, CancellationToken ct)
    {
        var tenant = await CurrentTenantAsync(ct);

        var customer = sale.CustomerId is { } customerId
            ? await db.Customers.AsNoTracking()
                .Where(c => c.Id == customerId)
                .Select(c => new { c.FullName, c.Phone, c.DocumentId })
                .FirstOrDefaultAsync(ct)
            : null;

        var order = sale.WorkOrderId is { } orderId
            ? await db.WorkOrders.AsNoTracking()
                .Where(w => w.Id == orderId)
                .Select(w => new
                {
                    w.Number,
                    w.VehicleId,
                    w.EquipmentId,
                    Vehicle = w.Vehicle != null
                        ? w.Vehicle.Brand + " " + w.Vehicle.Model
                        : w.Equipment!.Brand + " " + w.Equipment.Model
                })
                .FirstOrDefaultAsync(ct)
            : null;

        // El servicio rápido no tiene orden, pero sí vehículo: se lee de la venta.
        var vehicleId = sale.VehicleId ?? order?.VehicleId;
        var equipmentId = sale.EquipmentId ?? order?.EquipmentId;

        var vehicle = equipmentId is { } ownEquipmentId
            ? await db.Equipment.AsNoTracking()
                .Where(e => e.Id == ownEquipmentId)
                .Select(e => e.Brand + " " + e.Model)
                .FirstOrDefaultAsync(ct)
            : sale.VehicleId is { } ownVehicleId
                ? await db.Vehicles.AsNoTracking()
                    .Where(v => v.Id == ownVehicleId)
                    .Select(v => v.Brand + " " + v.Model)
                    .FirstOrDefaultAsync(ct)
                : order?.Vehicle;

        var paid = sale.Payments.Sum(p => p.Amount);

        // Quién recibió el dinero. Solo para el taller: al cliente le da igual y es un dato
        // interno de quién estaba en caja.
        var authorIds = showCost
            ? sale.Payments.Where(p => p.CreatedByUserId != null)
                .Select(p => p.CreatedByUserId!.Value).Distinct().ToList()
            : [];

        var names = authorIds.Count == 0
            ? []
            : await db.Users.AsNoTracking()
                .Where(u => authorIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.FullName, ct);

        return new SaleDetailDto(
            sale.Id,
            sale.Number,
            sale.BranchId,
            sale.Branch.Name,
            string.Join(", ", new[] { sale.Branch.Address, sale.Branch.City }
                .Where(x => !string.IsNullOrWhiteSpace(x))) is { Length: > 0 } direccion
                ? direccion
                : null,
            sale.CustomerId,
            // El nombre congelado al facturar manda sobre el de la ficha: la factura ya
            // emitida dice a nombre de quién salió, aunque después le corrijan el nombre.
            sale.CustomerName ?? customer?.FullName,
            customer?.Phone,
            sale.WorkOrderId,
            order?.Number,
            vehicleId,
            vehicle,
            sale.SaleDate,
            sale.WarrantyDays,
            sale.WarrantyUntil,
            sale.PaymentMethod,
            sale.Subtotal,
            sale.DiscountTotal,
            sale.TaxRate,
            sale.TaxTotal,
            sale.PricesIncludedTax,
            sale.Total,
            showCost ? sale.CostTotal : 0,
            showCost ? sale.Total - sale.CostTotal : 0,
            tenant.Currency,
            sale.Notes,
            sale.IsVoided,
            sale.VoidReason,
            paid,
            sale.Total - paid,
            sale.DueDate,
            sale.DueDate is { } due && due < clock.UtcNow && sale.Total > paid,
            sale.FiscalNumber,
            sale.FiscalCai,
            sale.FiscalRangeText,
            sale.FiscalIssueDeadline,
            sale.CustomerTaxId,
            customer?.DocumentId,
            sale.Lines
                .OrderBy(l => l.Sequence)
                .Select(l => new SaleLineDto(
                    l.Id, l.LineType, l.PartId, l.LaborServiceId, l.Description, l.Sequence,
                    l.Quantity, l.UnitPrice, showCost ? l.UnitCost : 0, l.Discount, l.Total))
                .ToList(),
            sale.Payments
                .OrderBy(p => p.PaidAt)
                .Select(p => new SalePaymentDto(
                    p.Id, p.Amount, p.Method, p.PaidAt, p.Reference, p.Notes,
                    names.GetValueOrDefault(p.CreatedByUserId ?? Guid.Empty)))
                .ToList(),
            equipmentId is null ? AssetKind.Vehicle : AssetKind.Equipment);
    }

    /// <summary>
    /// Deja registrado lo que el cliente pagó al momento de facturar.
    /// </summary>
    /// <remarks>
    /// Sin prima indicada se asume que pagó todo: es la venta normal, y es importante que
    /// también genere su abono. Si el contado no dejara rastro, habría dos maneras distintas
    /// de saber qué se cobró —una por el método de pago y otra por los abonos— y la caja del
    /// día dependería de cuál se mirara.
    /// </remarks>
    private void SettleOnCreation(Sale sale, decimal? initialPayment, PaymentMethod method)
    {
        var amount = initialPayment ?? sale.Total;

        if (amount <= 0) return;

        if (amount > sale.Total)
            throw new AppException("El pago inicial no puede superar el total de la venta.");

        sale.Payments.Add(new SalePayment
        {
            Amount = amount,
            Method = method,
            PaidAt = sale.SaleDate,
            Notes = amount < sale.Total ? "Pago inicial" : null
        });
    }

    private static string? Truncate(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;

        var trimmed = value.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max];
    }
}
