import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../auth/auth_controller.dart';
import '../models/quote.dart';

final quoteRepositoryProvider = Provider<QuoteRepository>(
  (ref) => QuoteRepository(ref.watch(apiClientProvider).dio),
);

class QuoteRepository {
  QuoteRepository(this._dio);

  final Dio _dio;

  /// El backend ya decide qué corresponde: el Dueño las ve todas, el Cliente solo las suyas
  /// y el Técnico ninguna.
  Future<List<Quote>> list({String? workOrderId}) async {
    final response = await _dio.get<Map<String, dynamic>>(
      '/api/quotes',
      queryParameters: {
        if (workOrderId != null) 'workOrderId': workOrderId,
        'pageSize': 50,
      },
    );

    return (response.data!['items'] as List<dynamic>)
        .map((e) => Quote.fromJson(e as Map<String, dynamic>))
        .toList();
  }

  Future<Quote> get(String id) async {
    final response = await _dio.get<Map<String, dynamic>>('/api/quotes/$id');
    return Quote.fromJson(response.data!);
  }

  /// Respuesta desde dentro de la app. El Cliente aprueba lo suyo; el Dueño registra lo que
  /// le contestaron por teléfono.
  Future<Quote> respond(String id, {required bool approve, String? note}) async {
    final response = await _dio.post<Map<String, dynamic>>(
      '/api/quotes/$id/respond',
      data: {'approve': approve, 'note': note},
    );

    return Quote.fromJson(response.data!);
  }

  /// Marca la cotización como enviada y devuelve el link `wa.me` con el mensaje armado.
  Future<String> sendLink(String id) async {
    final response = await _dio.post<Map<String, dynamic>>('/api/quotes/$id/send');
    return response.data!['url'] as String;
  }

  /// Arma el borrador con lo que la orden ya tiene: los repuestos cargados y los pasos con
  /// servicio del catálogo. Es el punto de partida, no la cotización final.
  Future<Quote> createFromWorkOrder(String workOrderId, {DateTime? validUntil}) async {
    final response = await _dio.post<Map<String, dynamic>>(
      '/api/quotes/from-work-order',
      data: {
        'workOrderId': workOrderId,
        'validUntil': validUntil?.toUtc().toIso8601String(),
      },
    );

    return Quote.fromJson(response.data!);
  }

  /// La cotización suelta: la del que llama a preguntar cuánto le sale, antes de que nadie
  /// abra una orden. [reason] es la falla que reporta, y es lo que después se vuelve la
  /// descripción de la orden si se convierte.
  Future<Quote> create({
    required String customerId,
    String? vehicleId,
    String? equipmentId,
    String? branchId,
    String? serviceRequestId,
    String? reason,
  }) async {
    final response = await _dio.post<Map<String, dynamic>>(
      '/api/quotes',
      data: {
        'customerId': customerId,
        'vehicleId': vehicleId,
        'equipmentId': equipmentId,
        'branchId': branchId,
        'serviceRequestId': serviceRequestId,
        'reason': reason,
      },
    );

    return Quote.fromJson(response.data!);
  }

  /// Abre la orden de trabajo de la cotización y las empareja. Devuelve el id de la orden,
  /// que es a donde hay que irse: lo que sigue —repuestos, técnico— se hace allá.
  Future<String> convertToWorkOrder(String id, {String? technicianId}) async {
    final response = await _dio.post<Map<String, dynamic>>(
      '/api/quotes/$id/work-order',
      data: {'assignedTechnicianId': technicianId},
    );

    return response.data!['id'] as String;
  }

  /// La cobra como venta de mostrador. Descuenta la bodega en el acto, así que el servidor
  /// la niega entera —y dice cuál repuesto— si falta existencia. Devuelve el número.
  Future<String> convertToSale(
    String id, {
    required int paymentMethod,
    bool fiscal = false,
    double? initialPayment,
  }) async {
    final response = await _dio.post<Map<String, dynamic>>(
      '/api/quotes/$id/sale',
      data: {
        'paymentMethod': paymentMethod,
        'fiscal': fiscal,
        'initialPayment': initialPayment,
      },
    );

    return response.data!['number'] as String;
  }

  /// Agrega una línea. El precio va null cuando sale del catálogo: lo pone el servidor, que
  /// es el que manda en los totales.
  Future<Quote> addLine(
    String id, {
    required LineType lineType,
    String? partId,
    String? laborServiceId,
    String? description,
    required double quantity,
    double? unitPrice,
    bool boughtOutside = false,
    String? supplierName,
  }) async {
    final response = await _dio.post<Map<String, dynamic>>(
      '/api/quotes/$id/lines',
      data: {
        'lineType': lineType.value,
        'partId': partId,
        'laborServiceId': laborServiceId,
        'description': description,
        'quantity': quantity,
        'unitPrice': unitPrice,
        'boughtOutside': boughtOutside,
        'supplierName': supplierName,
      },
    );

    return Quote.fromJson(response.data!);
  }

  /// Corrige una línea sin tener que quitarla y volver a escribirla.
  ///
  /// Con [updateCatalog] el precio queda también en el repuesto o en el servicio del que
  /// salió la línea, para no volver a corregirlo en la próxima cotización. Eso solo lo puede
  /// hacer el Dueño, y lo ya cotizado antes no se mueve: cada línea lleva su precio congelado.
  Future<Quote> updateLine(
    String id,
    String lineId, {
    required QuoteLine line,
    required double quantity,
    required double unitPrice,
    double discount = 0,
    bool updateCatalog = false,
  }) async {
    final response = await _dio.put<Map<String, dynamic>>(
      '/api/quotes/$id/lines/$lineId',
      data: {
        'lineType': line.lineType.value,
        'partId': line.partId,
        'laborServiceId': line.laborServiceId,
        'description': line.description,
        'quantity': quantity,
        'unitPrice': unitPrice,
        'discount': discount,
        'boughtOutside': line.boughtOutside,
        'supplierName': line.supplierName,
        'updateCatalog': updateCatalog,
      },
    );

    return Quote.fromJson(response.data!);
  }

  Future<Quote> removeLine(String id, String lineId) async {
    final response = await _dio.delete<Map<String, dynamic>>('/api/quotes/$id/lines/$lineId');
    return Quote.fromJson(response.data!);
  }

  /// Vigencia, notas y si la cotización lleva ISV. Con el impuesto dentro del precio, la
  /// tasa no cambia el total: cambia lo que el documento le dice al cliente. Va null para
  /// dejarla como está.
  Future<Quote> update(
    String id, {
    DateTime? validUntil,
    String? notes,
    double? taxRate,
    String? reason,
  }) async {
    final response = await _dio.put<Map<String, dynamic>>(
      '/api/quotes/$id',
      data: {
        'validUntil': validUntil?.toUtc().toIso8601String(),
        'notes': notes,
        'taxRate': taxRate,
        'reason': reason,
      },
    );

    return Quote.fromJson(response.data!);
  }

  /// El PDF del presupuesto, bajado con la sesión puesta para poder compartirlo como archivo.
  ///
  /// Con [includeReception] el servidor le cose delante la ficha de recepción de la orden:
  /// el cliente recibe un archivo en vez de dos. Si la orden no tiene ficha, llega el
  /// presupuesto solo.
  Future<Uint8List> pdf(String id, {bool includeReception = false}) async {
    final response = await _dio.get<List<int>>(
      '/api/quotes/$id/pdf',
      queryParameters: {if (includeReception) 'includeReception': true},
      options: Options(responseType: ResponseType.bytes),
    );

    return Uint8List.fromList(response.data!);
  }
}

/// Cotizaciones de una orden, **con sus líneas**: el listado no las trae y son las líneas lo
/// que se lee y lo que se factura, así que se pide el detalle de cada una. Son una o dos por
/// orden. `autoDispose` para que al volver se relean: el cliente pudo haber respondido desde
/// el link de WhatsApp mientras tanto.
final workOrderQuotesProvider =
    FutureProvider.autoDispose.family<List<Quote>, String>((ref, workOrderId) async {
  final repository = ref.watch(quoteRepositoryProvider);
  final list = await repository.list(workOrderId: workOrderId);

  return Future.wait(list.map((q) => repository.get(q.id)));
});

/// Las cotizaciones del Cliente. El backend le devuelve solo las suyas; al Técnico, ninguna.
/// Sin líneas: para el listado basta el total y si todavía puede responderla.
final myQuotesProvider = FutureProvider.autoDispose<List<Quote>>(
  (ref) => ref.watch(quoteRepositoryProvider).list(),
);

/// Las del taller, para la pantalla propia de Cotizaciones. Es el mismo endpoint —el backend
/// ya decide qué le toca ver a cada rol—, aparte para que recargar una lista no invalide la
/// otra.
final quotesProvider = FutureProvider.autoDispose<List<Quote>>(
  (ref) => ref.watch(quoteRepositoryProvider).list(),
);

final quoteDetailProvider = FutureProvider.autoDispose.family<Quote, String>(
  (ref, id) => ref.watch(quoteRepositoryProvider).get(id),
);
