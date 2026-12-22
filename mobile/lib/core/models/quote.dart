// Espejo de los DTOs de la Fase 4.

enum QuoteStatus {
  draft(1, 'Borrador'),
  sent(2, 'Enviada'),
  approved(3, 'Aprobada'),
  rejected(4, 'Rechazada'),
  expired(5, 'Vencida');

  const QuoteStatus(this.value, this.label);

  final int value;
  final String label;

  static QuoteStatus fromValue(int value) =>
      QuoteStatus.values.firstWhere((s) => s.value == value, orElse: () => QuoteStatus.draft);
}

enum LineType {
  part(1, 'Repuesto'),
  labor(2, 'Mano de obra');

  const LineType(this.value, this.label);

  final int value;
  final String label;

  static LineType fromValue(int value) =>
      LineType.values.firstWhere((t) => t.value == value, orElse: () => LineType.part);
}

class QuoteLine {
  const QuoteLine({
    required this.id,
    required this.lineType,
    required this.description,
    this.partId,
    this.laborServiceId,
    this.discount = 0,
    required this.quantity,
    required this.unitPrice,
    required this.total,
    this.boughtOutside = false,
    this.supplierName,
  });

  factory QuoteLine.fromJson(Map<String, dynamic> json) => QuoteLine(
        id: json['id'] as String,
        lineType: LineType.fromValue(json['lineType'] as int),
        description: json['description'] as String,
        partId: json['partId'] as String?,
        laborServiceId: json['laborServiceId'] as String?,
        discount: (json['discount'] as num?)?.toDouble() ?? 0,
        quantity: (json['quantity'] as num).toDouble(),
        unitPrice: (json['unitPrice'] as num).toDouble(),
        total: (json['total'] as num).toDouble(),
        boughtOutside: json['boughtOutside'] as bool? ?? false,
        supplierName: json['supplierName'] as String?,
      );

  final String id;
  final LineType lineType;
  final String description;

  /// El repuesto del catálogo, cuando la línea salió de ahí. Null en lo escrito a mano.
  final String? partId;

  /// El servicio de mano de obra del catálogo, por lo mismo.
  final String? laborServiceId;

  /// Descuento en importe, no en porcentaje.
  final double discount;

  final double quantity;
  final double unitPrice;
  final double total;

  /// Se compra en una casa de repuestos: cuenta en el total de la cotización, pero el taller
  /// no lo factura. El cliente tiene que verlo escrito, no enterarse al pagar.
  final bool boughtOutside;
  final String? supplierName;
}

class Quote {
  const Quote({
    required this.id,
    required this.number,
    required this.status,
    required this.customerName,
    required this.customerPhone,
    required this.total,
    required this.subtotal,
    required this.taxRate,
    required this.taxTotal,
    this.pricesIncludedTax = true,
    required this.currency,
    required this.lines,
    required this.isExpired,
    required this.isEditable,
    this.vehicleLabel,
    this.workOrderId,
    this.workOrderNumber,
    this.saleId,
    this.saleNumber,
    this.isConverted = false,
    this.notes,
    this.reason,
    this.validUntil,
    this.respondedAt,
    this.customerResponseNote,
    this.publicUrl,
  });

  factory Quote.fromJson(Map<String, dynamic> json) => Quote(
        id: json['id'] as String,
        number: json['number'] as String,
        status: QuoteStatus.fromValue(json['status'] as int),
        customerName: json['customerName'] as String,
        customerPhone: json['customerPhone'] as String,
        vehicleLabel: json['vehicleLabel'] as String?,
        workOrderId: json['workOrderId'] as String?,
        workOrderNumber: json['workOrderNumber'] as String?,
        saleId: json['saleId'] as String?,
        saleNumber: json['saleNumber'] as String?,
        isConverted: json['isConverted'] as bool? ??
            (json['workOrderId'] != null || json['saleId'] != null),
        notes: json['notes'] as String?,
        reason: json['reason'] as String?,
        subtotal: (json['subtotal'] as num?)?.toDouble() ?? 0,
        taxRate: (json['taxRate'] as num?)?.toDouble() ?? 0,
        taxTotal: (json['taxTotal'] as num?)?.toDouble() ?? 0,
        pricesIncludedTax: json['pricesIncludedTax'] as bool? ?? true,
        total: (json['total'] as num).toDouble(),
        currency: json['currency'] as String? ?? 'HNL',
        validUntil: _date(json['validUntil']),
        respondedAt: _date(json['respondedAt']),
        customerResponseNote: json['customerResponseNote'] as String?,
        publicUrl: json['publicUrl'] as String?,
        isExpired: json['isExpired'] as bool? ?? false,
        // El listado no lo trae: sin detalle se asume no editable, que es lo que impide
        // enseñar botones de edición sobre una cotización que el backend rechazaría.
        isEditable: json['isEditable'] as bool? ?? false,
        lines: ((json['lines'] as List<dynamic>?) ?? [])
            .map((l) => QuoteLine.fromJson(l as Map<String, dynamic>))
            .toList(),
      );

  final String id;
  final String number;
  final QuoteStatus status;
  final String customerName;
  final String customerPhone;
  final String? vehicleLabel;
  final String? workOrderId;
  final String? workOrderNumber;

  /// La venta en que se cobró, si se convirtió en venta de mostrador.
  final String? saleId;
  final String? saleNumber;

  /// Si ya terminó en una orden o en una venta. Se deduce de las dos de arriba: no es un
  /// estado más de [QuoteStatus].
  final bool isConverted;

  final String? notes;

  /// La falla reportada: lo que se cotiza, y después la descripción de la orden.
  final String? reason;
  final double subtotal;
  final double taxRate;
  final double taxTotal;

  /// Si los precios llevaban el ISV adentro cuando se armó. Falso en el taller que lo suma
  /// al facturar: ahí la línea ya es la base y no hay nada que sacarle.
  final bool pricesIncludedTax;
  final double total;
  final String currency;
  final DateTime? validUntil;
  final DateTime? respondedAt;
  final String? customerResponseNote;

  /// Link que se comparte por WhatsApp. Null mientras sea un borrador.
  final String? publicUrl;
  final bool isExpired;

  /// Todavía se le pueden tocar las líneas. Una cotización respondida es un documento
  /// cerrado: el backend devuelve 409 al editarla.
  final bool isEditable;
  final List<QuoteLine> lines;

  /// El cliente todavía puede responderla.
  bool get canRespond =>
      status == QuoteStatus.sent && respondedAt == null && !isExpired;

  static DateTime? _date(Object? value) =>
      value == null ? null : DateTime.parse(value as String);
}

/// El precio sin el ISV que trae adentro, cuando lo trae. En el taller que suma el impuesto
/// al facturar, la línea ya es la base y se devuelve igual.
///
/// El precio sin el ISV que ya trae adentro. El impuesto va dentro del precio, así que para
/// desglosarlo se divide, no se resta un porcentaje: `425 / 1.15 = 369.57`, y lo que falta
/// para el total es el impuesto. Con tasa cero devuelve el mismo precio.
double sinIsv(double bruto, double tasa) =>
    tasa <= 0 ? bruto : (bruto / (1 + tasa / 100) * 100).roundToDouble() / 100;
