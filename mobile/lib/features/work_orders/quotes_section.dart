import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/api/api_client.dart';
import '../../core/api/quote_repository.dart';
import '../../core/auth/auth_controller.dart';
import '../../core/models/current_user.dart';
import '../../core/models/quote.dart';
import '../quotes/quote_card.dart';

/// Cotizaciones de la orden. Para el Cliente es donde aprueba el trabajo sin salir de la
/// app; para el Dueño, desde donde la arma y la manda por WhatsApp.
class QuotesSection extends ConsumerStatefulWidget {
  const QuotesSection({required this.workOrderId, super.key});

  final String workOrderId;

  @override
  ConsumerState<QuotesSection> createState() => _QuotesSectionState();
}

class _QuotesSectionState extends ConsumerState<QuotesSection> {
  bool _busy = false;

  /// Arma el borrador con lo que la orden ya tiene. Después se le agregan o se le quitan
  /// líneas: casi nunca se cotiza exactamente lo que ya está cargado.
  Future<void> _create() async {
    setState(() => _busy = true);
    try {
      await ref.read(quoteRepositoryProvider).createFromWorkOrder(widget.workOrderId);
      ref.invalidate(workOrderQuotesProvider(widget.workOrderId));
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(apiErrorMessage(e))),
        );
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final auth = ref.watch(authControllerProvider);
    final role = auth is AuthSignedIn ? auth.user.role : null;

    // El técnico no participa en la parte comercial: el backend le devolvería una lista
    // vacía, así que ni se pide.
    if (role == AppRole.technician) return const SizedBox.shrink();

    final theme = Theme.of(context);
    final isOwner = role == AppRole.owner || role == AppRole.manager;
    final quotes = ref.watch(workOrderQuotesProvider(widget.workOrderId));
    final list = quotes.value ?? const <Quote>[];

    // Al Cliente no se le enseña una sección vacía: si no hay nada que aprobar, no hay nada
    // que contarle.
    if (list.isEmpty && !isOwner) return const SizedBox.shrink();

    return Padding(
      padding: const EdgeInsets.only(bottom: 20),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            'COTIZACIONES',
            style: theme.textTheme.labelSmall?.copyWith(
              color: theme.colorScheme.onSurfaceVariant,
              letterSpacing: 0.6,
            ),
          ),
          const SizedBox(height: 8),
          for (final quote in list)
            QuoteCard(
              quote: quote,
              workOrderId: widget.workOrderId,
              isOwner: isOwner,
              // El catálogo del taller lo mueve el Dueño, no el Encargado: el servidor lo
              // exige igual, así que el interruptor tampoco se le ofrece.
              puedeTocarCatalogo: role == AppRole.owner,
            ),
          if (isOwner)
            TextButton.icon(
              onPressed: _busy ? null : _create,
              icon: const Icon(Icons.request_quote_outlined, size: 18),
              label: Text(list.isEmpty ? 'Cotizar' : 'Nueva cotización'),
            ),
          if (isOwner && list.isEmpty)
            Text(
              'Se arma con los repuestos cargados y los pasos que tengan mano de obra.',
              style: theme.textTheme.bodySmall,
            ),
        ],
      ),
    );
  }
}
