import 'dart:async';

import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../core/api/api_client.dart';
import '../../core/api/quote_repository.dart';
import '../../core/api/service_request_repository.dart';
import '../../core/taller/vocabulario.dart';
import '../../core/widgets/garaj_skeleton.dart';

/// Cotizar sin abrir nada: el que llama a preguntar cuánto le sale.
///
/// Se busca igual que en el mostrador —por placa, marca o dueño—, porque es la misma
/// pregunta: de qué vehículo estamos hablando. De ahí sale el cliente, que es a nombre de
/// quien va la cotización.
class NewQuoteScreen extends ConsumerStatefulWidget {
  const NewQuoteScreen({super.key});

  @override
  ConsumerState<NewQuoteScreen> createState() => _NewQuoteScreenState();
}

class _NewQuoteScreenState extends ConsumerState<NewQuoteScreen> {
  final _reason = TextEditingController();
  final _searchController = TextEditingController();

  String _search = '';
  Timer? _searchDebounce;

  String? _vehicleId;
  String? _branchId;
  bool _saving = false;
  String? _error;

  @override
  void dispose() {
    _searchDebounce?.cancel();
    _searchController.dispose();
    _reason.dispose();
    super.dispose();
  }

  Future<void> _submit(List<VehicleOption> opciones) async {
    final elegido = opciones.where((v) => v.id == _vehicleId).firstOrNull;

    if (elegido == null || _branchId == null) {
      setState(() => _error =
          'Elija el ${ref.read(vocabularioProvider).activo} y la sucursal.');
      return;
    }

    // La cotización va a nombre del cliente, no del vehículo: sin saber de quién es, no hay
    // a quién cotizarle.
    if (elegido.customerId == null) {
      setState(() => _error = 'No se pudo saber de quién es ese vehículo.');
      return;
    }

    if (_reason.text.trim().isEmpty) {
      setState(() => _error = 'Escriba qué se cotiza: es lo que después dice la orden.');
      return;
    }

    setState(() {
      _saving = true;
      _error = null;
    });

    try {
      final esEquipos = ref.read(esDeEquiposProvider);

      final cotizacion = await ref.read(quoteRepositoryProvider).create(
            customerId: elegido.customerId!,
            vehicleId: esEquipos ? null : elegido.id,
            equipmentId: esEquipos ? elegido.id : null,
            branchId: _branchId,
            reason: _reason.text.trim(),
          );

      ref.invalidate(quotesProvider);

      if (!mounted) return;
      // Se entra a ponerle líneas, que es lo único que le falta.
      context.pushReplacement('/cotizaciones/${cotizacion.id}');
    } catch (e) {
      setState(() => _error = apiErrorMessage(e, 'No se pudo crear la cotización.'));
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final vocab = ref.watch(vocabularioProvider);
    final vehicles = ref.watch(vehicleOptionsProvider(_search));
    final branches = ref.watch(branchOptionsProvider);

    return Scaffold(
      appBar: AppBar(title: const Text('Nueva cotización')),
      body: Column(
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 16, 16, 0),
            child: TextField(
              controller: _searchController,
              decoration: InputDecoration(
                labelText: 'Buscar ${vocab.activo}',
                hintText: '${vocab.identificador}, marca, modelo o nombre del dueño',
                prefixIcon: const Icon(Icons.search),
              ),
              textInputAction: TextInputAction.search,
              onChanged: (value) {
                _searchDebounce?.cancel();
                _searchDebounce = Timer(
                  const Duration(milliseconds: 400),
                  () => setState(() => _search = value.trim()),
                );
              },
              onSubmitted: (value) {
                _searchDebounce?.cancel();
                setState(() => _search = value.trim());
              },
            ),
          ),
          Expanded(
            child: vehicles.when(
              loading: () => const GarajSkeletonList(rows: 3),
              error: (e, _) => Center(
                child: Padding(
                  padding: const EdgeInsets.all(24),
                  child: Text(
                    apiErrorMessage(e, 'No se pudo cargar la información.'),
                    textAlign: TextAlign.center,
                  ),
                ),
              ),
              data: (lista) {
                // Si lo elegido ya no está en la lista —cambió la búsqueda— se vuelve al
                // primero: cotizarle a un vehículo que no se ve en pantalla es un error caro.
                if (!lista.any((v) => v.id == _vehicleId)) {
                  _vehicleId = lista.firstOrNull?.id;
                }
                _branchId ??= branches.value?.firstOrNull?.id;

                return ListView(
                  padding: const EdgeInsets.all(16),
                  children: [
                    if (lista.isEmpty)
                      Padding(
                        padding: const EdgeInsets.only(bottom: 8),
                        child: Text(
                          'Ningún ${vocab.activo} coincide con la búsqueda. Si el cliente es '
                          'nuevo, dé de alta su ${vocab.activo} primero.',
                        ),
                      ),

                    if (lista.isNotEmpty)
                      DropdownButtonFormField<String>(
                        initialValue: _vehicleId,
                        isExpanded: true,
                        decoration: InputDecoration(labelText: vocab.activoMayus),
                        items: [
                          for (final vehicle in lista)
                            DropdownMenuItem(
                              value: vehicle.id,
                              child: Text(
                                vehicle.customerName.isEmpty
                                    ? vehicle.label
                                    : '${vehicle.label} · ${vehicle.customerName}',
                                overflow: TextOverflow.ellipsis,
                              ),
                            ),
                        ],
                        onChanged: (value) => setState(() {
                          _vehicleId = value;
                          _error = null;
                        }),
                      ),
                    const SizedBox(height: 12),

                    DropdownButtonFormField<String>(
                      initialValue: _branchId,
                      decoration: const InputDecoration(labelText: 'Sucursal'),
                      items: [
                        for (final branch in branches.value ?? <BranchOption>[])
                          DropdownMenuItem(value: branch.id, child: Text(branch.name)),
                      ],
                      onChanged: (value) => setState(() {
                        _branchId = value;
                        _error = null;
                      }),
                    ),
                    const SizedBox(height: 12),

                    TextField(
                      controller: _reason,
                      textCapitalization: TextCapitalization.sentences,
                      minLines: 2,
                      maxLines: 4,
                      decoration: const InputDecoration(
                        labelText: 'Qué se cotiza',
                        hintText: 'Cambio de aceite, revisión de frenos…',
                        helperText: 'Es lo que va a decir la orden si el cliente aprueba.',
                      ),
                      onChanged: (_) {
                        if (_error != null) setState(() => _error = null);
                      },
                    ),

                    if (_error case final String error)
                      Padding(
                        padding: const EdgeInsets.only(top: 12),
                        child: Text(
                          error,
                          style: TextStyle(color: Theme.of(context).colorScheme.error),
                        ),
                      ),

                    const SizedBox(height: 20),
                    FilledButton(
                      onPressed: _saving || lista.isEmpty ? null : () => _submit(lista),
                      child: Text(_saving ? 'Creando…' : 'Crear la cotización'),
                    ),
                    const SizedBox(height: 8),
                    Text(
                      'Nace en borrador: lo siguiente es ponerle las líneas y mandársela al '
                      'cliente por WhatsApp.',
                      style: Theme.of(context).textTheme.bodySmall,
                    ),
                  ],
                );
              },
            ),
          ),
        ],
      ),
    );
  }
}
