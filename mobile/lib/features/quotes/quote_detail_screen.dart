import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../core/api/api_client.dart';
import '../../core/api/quote_repository.dart';
import '../../core/api/work_order_repository.dart';
import '../../core/auth/auth_controller.dart';
import '../../core/models/current_user.dart';
import '../../core/models/quote.dart';
import '../../core/widgets/garaj_skeleton.dart';
import '../reports/reports_screen.dart' show money;
import 'quote_card.dart';

/// Una cotización del taller, fuera de la orden: la misma tarjeta de siempre más lo que
/// solo tiene sentido aquí, que es decidir en qué termina.
class QuoteDetailScreen extends ConsumerWidget {
  const QuoteDetailScreen({required this.id, super.key});

  final String id;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final auth = ref.watch(authControllerProvider);
    final role = auth is AuthSignedIn ? auth.user.role : null;
    final manda = role == AppRole.owner || role == AppRole.manager;

    final quote = ref.watch(quoteDetailProvider(id));

    return Scaffold(
      appBar: AppBar(title: Text(quote.value?.number ?? 'Cotización')),
      body: quote.when(
        loading: () => const GarajSkeletonList(rows: 3),
        error: (e, _) => Center(
          child: Padding(
            padding: const EdgeInsets.all(24),
            child: Text(
              apiErrorMessage(e, 'No se pudo cargar la cotización.'),
              textAlign: TextAlign.center,
            ),
          ),
        ),
        data: (q) => RefreshIndicator(
          onRefresh: () async => ref.invalidate(quoteDetailProvider(id)),
          child: ListView(
            padding: const EdgeInsets.all(12),
            children: [
              if (q.reason case final String motivo)
                Padding(
                  padding: const EdgeInsets.only(bottom: 12),
                  child: Text(motivo, style: Theme.of(context).textTheme.bodyLarge),
                ),
              QuoteCard(
                quote: q,
                workOrderId: q.workOrderId,
                isOwner: manda,
                puedeTocarCatalogo: role == AppRole.owner,
              ),
              if (manda) _Salidas(quote: q),
            ],
          ),
        ),
      ),
    );
  }
}

/// En qué termina la cotización. Son dos caminos y se toma **uno solo**: el servidor
/// responde 409 al segundo, así que en cuanto tiene orden o venta aquí solo queda dicho
/// adónde fue.
class _Salidas extends ConsumerStatefulWidget {
  const _Salidas({required this.quote});

  final Quote quote;

  @override
  ConsumerState<_Salidas> createState() => _SalidasState();
}

class _SalidasState extends ConsumerState<_Salidas> {
  bool _busy = false;

  Future<void> _abrirLaOrden() async {
    final ok = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text('¿Abrir la orden de trabajo?'),
        content: Text(
          'La mano de obra cotizada entra como pasos con su precio. Los repuestos se '
          'traen después desde la orden, para que no salgan de bodega hasta confirmarlos.',
        ),
        actions: [
          TextButton(onPressed: () => Navigator.pop(context, false), child: const Text('No')),
          FilledButton(
            onPressed: () => Navigator.pop(context, true),
            child: const Text('Abrir la orden'),
          ),
        ],
      ),
    );

    if (ok != true) return;

    setState(() => _busy = true);
    try {
      final ordenId =
          await ref.read(quoteRepositoryProvider).convertToWorkOrder(widget.quote.id);

      ref.invalidate(quotesProvider);
      ref.invalidate(myWorkOrdersProvider);

      if (!mounted) return;
      // Lo que sigue —cargar repuestos, asignar técnico— se hace en la orden.
      context.push('/ordenes/$ordenId');
    } catch (e) {
      _snack(apiErrorMessage(e, 'No se pudo abrir la orden.'));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _cobrar() async {
    final cobro = await showModalBottomSheet<_Cobro>(
      context: context,
      isScrollControlled: true,
      builder: (_) => _CobroSheet(quote: widget.quote),
    );

    if (cobro == null) return;

    setState(() => _busy = true);
    try {
      final numero = await ref.read(quoteRepositoryProvider).convertToSale(
            widget.quote.id,
            paymentMethod: cobro.paymentMethod,
            fiscal: cobro.fiscal,
          );

      ref.invalidate(quotesProvider);
      ref.invalidate(quoteDetailProvider(widget.quote.id));

      _snack('Cobrada en la venta $numero.');
    } catch (e) {
      // El servidor dice cuál repuesto falta: ese mensaje es el que sirve, no uno genérico.
      _snack(apiErrorMessage(e, 'No se pudo cobrar la cotización.'));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  void _snack(String message) {
    if (!mounted) return;
    ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(message)));
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final quote = widget.quote;

    if (quote.workOrderNumber case final String orden) {
      return Padding(
        padding: const EdgeInsets.only(top: 12),
        child: Text('Es de la orden $orden.', style: theme.textTheme.bodyMedium),
      );
    }

    if (quote.saleNumber case final String venta) {
      return Padding(
        padding: const EdgeInsets.only(top: 12),
        child: Text('Cobrada en la venta $venta.', style: theme.textTheme.bodyMedium),
      );
    }

    // Un borrador no se convierte: el cliente todavía no lo ha visto. Lo rechazado tampoco.
    if (quote.status == QuoteStatus.draft ||
        quote.status == QuoteStatus.rejected ||
        quote.lines.isEmpty) {
      return const SizedBox.shrink();
    }

    return Padding(
      padding: const EdgeInsets.only(top: 16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            'La cotización sale por uno de los dos lados, y por uno solo.',
            style: theme.textTheme.bodySmall,
          ),
          const SizedBox(height: 8),
          Row(
            children: [
              Expanded(
                child: FilledButton.tonal(
                  onPressed: _busy ? null : _abrirLaOrden,
                  child: const Text('Abrir la orden'),
                ),
              ),
              const SizedBox(width: 8),
              Expanded(
                child: FilledButton(
                  onPressed: _busy ? null : _cobrar,
                  child: const Text('Cobrar ahora'),
                ),
              ),
            ],
          ),
        ],
      ),
    );
  }
}

/// Lo que hay que decidir para cobrar y la cotización no sabe: con qué paga y si lleva CAI.
class _Cobro {
  const _Cobro({required this.paymentMethod, required this.fiscal});

  final int paymentMethod;
  final bool fiscal;
}

class _CobroSheet extends StatefulWidget {
  const _CobroSheet({required this.quote});

  final Quote quote;

  @override
  State<_CobroSheet> createState() => _CobroSheetState();
}

class _CobroSheetState extends State<_CobroSheet> {
  /// Los mismos de la venta de mostrador: efectivo, tarjeta, transferencia, otro.
  static const _formas = {1: 'Efectivo', 2: 'Tarjeta', 3: 'Transferencia', 4: 'Otro'};

  int _forma = 1;
  bool _fiscal = false;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final quote = widget.quote;

    return Padding(
      padding: EdgeInsets.fromLTRB(
        16,
        16,
        16,
        16 + MediaQuery.of(context).viewInsets.bottom,
      ),
      child: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text('Cobrar ${quote.number}', style: theme.textTheme.titleMedium),
          const SizedBox(height: 12),
          DropdownButtonFormField<int>(
            initialValue: _forma,
            decoration: const InputDecoration(labelText: 'Con qué paga'),
            items: [
              for (final forma in _formas.entries)
                DropdownMenuItem(value: forma.key, child: Text(forma.value)),
            ],
            onChanged: (value) => setState(() => _forma = value ?? 1),
          ),
          SwitchListTile(
            contentPadding: EdgeInsets.zero,
            value: _fiscal,
            onChanged: (value) => setState(() => _fiscal = value),
            title: const Text('Con CAI'),
            subtitle: const Text('Consume un número del rango autorizado.'),
          ),
          if (_fiscal && quote.taxRate == 0)
            Text(
              'Esta cotización se armó sin ISV. Si el taller lo cobra por encima del precio, '
              'la factura va a salir por más de lo que el cliente aprobó.',
              style: theme.textTheme.bodySmall?.copyWith(color: theme.colorScheme.error),
            ),
          const SizedBox(height: 8),
          Text(
            'La venta descuenta la bodega en el acto. Si falta existencia de algún repuesto '
            'no se cobra nada y el servidor dice cuál es.',
            style: theme.textTheme.bodySmall,
          ),
          const SizedBox(height: 16),
          SizedBox(
            width: double.infinity,
            child: FilledButton(
              onPressed: () => Navigator.pop(
                context,
                _Cobro(paymentMethod: _forma, fiscal: _fiscal),
              ),
              child: Text('Cobrar ${money(quote.total, quote.currency)}'),
            ),
          ),
        ],
      ),
    );
  }
}
