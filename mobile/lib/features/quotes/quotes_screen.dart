import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../core/api/api_client.dart';
import '../../core/api/quote_repository.dart';
import '../../core/models/quote.dart';
import '../../core/widgets/garaj_skeleton.dart';
import '../reports/reports_screen.dart' show money;

/// Las cotizaciones del taller, en su propia pantalla.
///
/// Antes solo se llegaba a ellas desde el detalle de una orden, y eso dejaba fuera el caso
/// más común del mostrador: el que llama a preguntar cuánto le sale **antes** de traer la
/// moto. Esa cotización no tiene orden detrás y no tenía dónde vivir.
class QuotesScreen extends ConsumerStatefulWidget {
  const QuotesScreen({super.key});

  @override
  ConsumerState<QuotesScreen> createState() => _QuotesScreenState();
}

/// En qué está cada una, dicho como se pregunta: «¿qué debo mandar?», «¿qué me falta cobrar?».
enum _Filtro {
  pendientes('Esperando'),
  borradores('Borradores'),
  aprobadas('Aprobadas'),
  todas('Todas');

  const _Filtro(this.label);

  final String label;

  bool acepta(Quote q) => switch (this) {
        _Filtro.pendientes => q.status == QuoteStatus.sent && !q.isExpired,
        _Filtro.borradores => q.status == QuoteStatus.draft,
        _Filtro.aprobadas => q.status == QuoteStatus.approved && !q.isConverted,
        _Filtro.todas => true,
      };
}

class _QuotesScreenState extends ConsumerState<QuotesScreen> {
  _Filtro _filtro = _Filtro.pendientes;

  @override
  Widget build(BuildContext context) {
    final quotes = ref.watch(quotesProvider);

    return Scaffold(
      appBar: AppBar(title: const Text('Cotizaciones')),
      floatingActionButton: FloatingActionButton.extended(
        onPressed: () => context.push('/cotizaciones/nueva'),
        icon: const Icon(Icons.add),
        label: const Text('Cotizar'),
      ),
      body: Column(
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(12, 8, 12, 0),
            child: Row(
              children: [
                for (final filtro in _Filtro.values)
                  Padding(
                    padding: const EdgeInsets.only(right: 8),
                    child: ChoiceChip(
                      label: Text(filtro.label),
                      selected: filtro == _filtro,
                      onSelected: (_) => setState(() => _filtro = filtro),
                    ),
                  ),
              ],
            ),
          ),
          Expanded(
            child: RefreshIndicator(
              onRefresh: () async => ref.invalidate(quotesProvider),
              child: quotes.when(
                loading: () => const GarajSkeletonList(),
                error: (e, _) => _Centrado(
                  texto: apiErrorMessage(e, 'No se pudieron cargar las cotizaciones.'),
                ),
                data: (todas) {
                  final lista = todas.where(_filtro.acepta).toList();

                  if (lista.isEmpty) {
                    return _Centrado(
                      texto: todas.isEmpty
                          ? 'Todavía no hay cotizaciones. Con «Cotizar» se arma la primera.'
                          : 'Nada en este filtro.',
                    );
                  }

                  return ListView.builder(
                    padding: const EdgeInsets.all(12),
                    itemCount: lista.length,
                    itemBuilder: (_, i) => _QuoteTile(quote: lista[i]),
                  );
                },
              ),
            ),
          ),
        ],
      ),
    );
  }
}

/// Una lista vacía o rota tiene que poder tirarse hacia abajo para recargar, así que el
/// mensaje va dentro de un `ListView` y no de un `Center` pelado.
class _Centrado extends StatelessWidget {
  const _Centrado({required this.texto});

  final String texto;

  @override
  Widget build(BuildContext context) => ListView(
        children: [
          const SizedBox(height: 120),
          Center(
            child: Padding(
              padding: const EdgeInsets.all(24),
              child: Text(texto, textAlign: TextAlign.center),
            ),
          ),
        ],
      );
}

class _QuoteTile extends StatelessWidget {
  const _QuoteTile({required this.quote});

  final Quote quote;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);

    final estado = quote.isExpired && quote.status == QuoteStatus.sent
        ? 'Vencida'
        : quote.status.label;

    return Card(
      margin: const EdgeInsets.only(bottom: 8),
      child: ListTile(
        title: Text(quote.number),
        subtitle: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              [
                quote.customerName,
                if (quote.vehicleLabel case final String v) v,
              ].join(' · '),
            ),
            Text(
              [
                estado,
                if (quote.workOrderNumber case final String o) 'orden $o',
                if (quote.saleNumber case final String v) 'cobrada en $v',
              ].join(' · '),
              style: theme.textTheme.bodySmall,
            ),
          ],
        ),
        trailing: Text(money(quote.total, quote.currency), style: theme.textTheme.titleSmall),
        onTap: () => context.push('/cotizaciones/${quote.id}'),
      ),
    );
  }
}
