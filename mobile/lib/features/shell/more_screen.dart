import 'dart:io' show Platform;

import 'package:material_ui/material_ui.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:package_info_plus/package_info_plus.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../core/api/dashboard_repository.dart';
import '../../core/taller/vocabulario.dart';
import '../../core/api/work_order_repository.dart';
import '../../core/auth/auth_controller.dart';
import '../../core/models/current_user.dart';
import '../reports/reports_screen.dart' show money;
import '../shared/delete_account.dart';

/// El resto de la app, en una pantalla.
///
/// Antes todo esto era un menú «⋯» en la barra de la bandeja: entradas iguales, sin saber si
/// había algo dentro hasta abrirlas. Aquí van agrupadas por lo que se va a hacer y con el dato
/// al lado, para no entrar a ver si hay algo. Lo que aparece depende del perfil: el Dueño
/// administra un taller, el Técnico solo necesita salir de aquí, y el Cliente menos.
class MoreScreen extends ConsumerWidget {
  const MoreScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final auth = ref.watch(authControllerProvider);
    if (auth is! AuthSignedIn) return const SizedBox.shrink();

    final theme = Theme.of(context);
    final vocab = ref.watch(vocabularioProvider);
    final role = auth.user.role;

    // Quien manda: el Dueño en todo el taller, el Encargado en sus sucursales. Al Técnico y
    // al Cliente la API les responde 403, así que ni se pide.
    final manda = auth.user.manda;
    final esDueno = auth.user.esDueno;

    // El armado de motos es de un contrato, no de un plan: existe en el taller que lo tiene
    // y en ningún otro. El técnico también lo lleva, que es quien registra en la bodega.
    final armado = auth.user.assemblyEnabled;

    final d = manda ? ref.watch(dashboardProvider).value : null;
    final recordatorios = manda ? ref.watch(remindersDueProvider).value : null;

    return Scaffold(
      appBar: AppBar(title: const Text('Más')),
      body: ListView(
        padding: const EdgeInsets.fromLTRB(16, 12, 16, 32),
        children: [
          Row(
            children: [
              CircleAvatar(
                backgroundColor: theme.colorScheme.surfaceContainerHighest,
                child: Icon(Icons.person_outline, color: theme.colorScheme.onSurfaceVariant),
              ),
              const SizedBox(width: 12),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(auth.user.fullName, style: theme.textTheme.titleSmall),
                    Text(
                      '${_perfil(role)} · ${auth.user.tenantName}',
                      style: theme.textTheme.bodySmall,
                    ),
                  ],
                ),
              ),
            ],
          ),
          const SizedBox(height: 20),

          // Arriba del todo donde existe: en ese taller es lo que se hace todo el día, no
          // un ajuste que se busca una vez al mes.
          if (armado) ...[
            _Group(
              title: 'Armado de motos',
              rows: [
                _Row(
                  icon: Icons.two_wheeler_outlined,
                  label: 'Armé una moto',
                  route: '/armar-moto',
                ),
                _Row(
                  icon: Icons.fact_check_outlined,
                  label: 'Mis motos armadas',
                  route: '/motos-armadas',
                ),
                // Lo del que factura, en la misma sección: el taller que arma motos lo
                // busca todo junto, y repartirlo entre Dinero y Catálogos obliga a
                // acordarse de en cuál quedó cada cosa.
                if (manda) ...[
                  _Row(
                    icon: Icons.two_wheeler,
                    label: 'Motos del taller',
                    foot: 'corregir, filtrar y ver lo que queda',
                    route: '/motos-del-taller',
                  ),
                  _Row(
                    icon: Icons.receipt_long_outlined,
                    label: 'Cortes y facturas',
                    foot: 'facturar al contratista y anotar el cobro',
                    route: '/cortes-de-armado',
                  ),
                  _Row(
                    icon: Icons.handshake_outlined,
                    label: 'Pago a técnicos',
                    foot: 'por las motos que armaron',
                    route: '/pago-de-armado',
                  ),
                ],
                if (esDueno)
                  _Row(
                    icon: Icons.tune,
                    label: 'Catálogo del armado',
                    foot: 'contratistas, modelos, bodegas y tarifas',
                    route: '/catalogo-de-armado',
                  ),
              ],
            ),
            const SizedBox(height: 20),
          ],

          if (manda) ...[
            _Group(
              title: 'Trabajo',
              rows: [
                _Row(
                  icon: Icons.inbox_outlined,
                  label: 'Requerimientos',
                  foot: d == null
                      ? null
                      : d.pendingRequests == 0
                          ? 'nada sin atender'
                          : '${d.pendingRequests} sin atender',
                  route: '/requerimientos',
                ),
                _Row(
                  icon: Icons.request_quote_outlined,
                  label: 'Cotizaciones',
                  route: '/cotizaciones',
                ),
                _Row(
                  icon: Icons.event_available_outlined,
                  label: 'Citas',
                  foot: d == null
                      ? null
                      : d.appointmentsToConfirm == 0
                          ? 'ninguna por confirmar'
                          : '${d.appointmentsToConfirm} por confirmar',
                  route: '/citas',
                ),
                _Row(
                  icon: Icons.notifications_active_outlined,
                  label: 'Recordatorios',
                  foot: recordatorios == null
                      ? null
                      : recordatorios.isEmpty
                          ? 'ninguno este mes'
                          : '${recordatorios.length} este mes',
                  route: '/recordatorios',
                ),
                _Row(
                  icon: Icons.report_problem_outlined,
                  label: 'Reclamos',
                  foot: 'cuando el trabajo quedó mal',
                  route: '/reclamos',
                ),
              ],
            ),
            _Group(
              title: 'Dinero',
              rows: [
                _Row(
                  icon: Icons.payments_outlined,
                  label: 'Por cobrar',
                  foot: d == null
                      ? null
                      : d.overdueReceivables > 0
                          ? '${money(d.overdueReceivables, d.currency)} vencido'
                          : money(d.receivables, d.currency),
                  route: '/por-cobrar',
                ),
                _Row(
                  icon: Icons.receipt_long_outlined,
                  label: 'Ventas',
                  foot: 'lo facturado, y vender un repuesto',
                  route: '/ventas',
                ),
                _Row(icon: Icons.insights_outlined, label: 'Reportes', route: '/reportes'),
                // Lo que dejó el mes es del taller entero, y los gastos los carga el Dueño:
                // el Encargado ve lo que entra por su sucursal, no lo que queda.
                if (esDueno)
                  _Row(
                    icon: Icons.account_balance_wallet_outlined,
                    label: 'Resultados y gastos',
                    foot: 'qué dejó el mes',
                    route: '/resultados',
                  ),
              ],
            ),
            _Group(
              title: 'Catálogos y taller',
              rows: [
                _Row(icon: Icons.contacts_outlined, label: 'Clientes', route: '/clientes'),
                _Row(
                  icon: Icons.history,
                  label: 'Historial',
                  foot: 'qué se le hizo a un ${vocab.activo}',
                  route: '/historial',
                ),
                // Los catálogos son del taller: lo que se cobra por cada trabajo es el
                // mismo precio en las tres sucursales, y lo pone el Dueño.
                if (esDueno) ...[
                  _Row(
                    icon: Icons.build_outlined,
                    label: 'Mano de obra',
                    foot: 'lo que se cobra por cada trabajo',
                    route: '/mano-de-obra',
                  ),
                  _Row(
                    icon: Icons.bolt_outlined,
                    label: 'Trabajos frecuentes',
                    foot: 'lo que el taller repite',
                    route: '/trabajos-frecuentes',
                  ),
                ],
                _Row(
                  icon: Icons.inventory_2_outlined,
                  label: 'Inventario',
                  foot: d == null || d.partsBelowMinimum == 0
                      ? null
                      : '${d.partsBelowMinimum} bajo mínimo',
                  route: '/inventario',
                ),
                if (esDueno) ...[
                  _Row(icon: Icons.group_outlined, label: 'Usuarios', route: '/usuarios'),
                  _Row(
                    icon: Icons.storefront_outlined,
                    label: 'Taller',
                    foot: 'ISV, garantía, bodegaje y qué ve el técnico',
                    route: '/ajustes',
                  ),
                ],
              ],
            ),
          ],

          if (role == AppRole.technician)
            _Group(
              title: 'Trabajo',
              rows: [
                // Las citas que el mostrador todavía no ha convertido en orden: el técnico las
                // consulta para saber qué le va a caer.
                _Row(
                  icon: Icons.inbox_outlined,
                  label: 'Requerimientos',
                  route: '/requerimientos',
                ),
                _Row(icon: Icons.notifications_outlined, label: 'Avisos', route: '/avisos'),
                _Row(
                  icon: Icons.search,
                  label: 'Buscar una orden',
                  foot: 'por placa, folio o cliente',
                  route: '/ordenes',
                ),
                // A veces el mostrador es él: recibir un vehículo no es solo del Dueño.
                _Row(
                  icon: Icons.add_circle_outline,
                  label: 'Recibir un ${vocab.activo}',
                  route: '/nueva-cita',
                ),
              ],
            ),

          if (role == AppRole.customer)
            _Group(
              title: 'Su taller',
              rows: [
                _Row(icon: Icons.notifications_outlined, label: 'Avisos', route: '/avisos'),
                _Row(
                  icon: Icons.add_circle_outline,
                  label: 'Pedir una cita',
                  route: '/nueva-cita',
                ),
              ],
            ),

          _Group(
            title: 'Cuenta',
            rows: [
              // Las dos páginas viven en el sitio y no dentro de la app: así se corrigen sin
              // publicar una versión nueva, y siguen abriendo aunque la API esté caída.
              _Row(
                icon: Icons.help_outline,
                label: 'Ayuda y soporte',
                onTap: () => _abrir('https://www.garajeapp.com/soporte'),
              ),
              _Row(
                icon: Icons.privacy_tip_outlined,
                label: 'Política de privacidad',
                onTap: () => _abrir('https://www.garajeapp.com/privacidad'),
              ),
              // Sin diálogo que interrumpa ni recordatorios: el que quiera calificar entra
              // aquí y lo hace. Una app recién publicada vive de las primeras reseñas, pero
              // pedirlas a media orden es estorbar a alguien que está trabajando.
              _Row(
                icon: Icons.star_outline,
                label: 'Califique la app',
                onTap: () => _abrir(_fichaEnLaTienda),
              ),
              _Row(
                icon: Icons.logout,
                label: 'Salir',
                onTap: () => ref.read(authControllerProvider.notifier).logout(),
              ),
              // Quien entra tiene que poder salirse del todo, no solo cerrar la sesión: es lo
              // que Apple exige, y aquí es donde el revisor la va a buscar.
              _Row(
                icon: Icons.person_remove_outlined,
                label: 'Eliminar mi cuenta',
                danger: true,
                onTap: () => confirmarEliminarCuenta(context, ref, role),
              ),
            ],
          ),

          const _PieDeVersion(),
        ],
      ),
    );
  }
}

/// La versión instalada, al pie de la pantalla.
///
/// Parece un detalle y no lo es: cuando alguien reporta que algo no funciona, lo primero que hay
/// que saber es qué versión tiene en la mano. Sale del paquete instalado, así que no se queda
/// vieja cuando se sube la versión en el pubspec.
class _PieDeVersion extends ConsumerWidget {
  const _PieDeVersion();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final info = ref.watch(_versionProvider).asData?.value;
    final theme = Theme.of(context);

    return Padding(
      padding: const EdgeInsets.only(top: 8),
      child: Center(
        child: Text(
          info == null
              ? 'GarajApp'
              : 'GarajApp ${info.version} (${info.buildNumber})\n'
                  'Óscar Armando Cruz Méndez · garajeapp.com',
          textAlign: TextAlign.center,
          style: theme.textTheme.bodySmall?.copyWith(
            color: theme.colorScheme.onSurfaceVariant,
          ),
        ),
      ),
    );
  }
}

final _versionProvider =
    FutureProvider<PackageInfo>((ref) => PackageInfo.fromPlatform());

/// La ficha de la app en la tienda del aparato. Son dos direcciones distintas y no hay una
/// que sirva para las dos: en iPhone lleva el id que Apple asignó, en Android el nombre del
/// paquete.
String get _fichaEnLaTienda => Platform.isIOS
    ? 'https://apps.apple.com/app/id6805656010?action=write-review'
    : 'https://play.google.com/store/apps/details?id=com.garaj.garaj_app';

Future<void> _abrir(String url) =>
    launchUrl(Uri.parse(url), mode: LaunchMode.externalApplication);

String _perfil(AppRole role) => switch (role) {
      AppRole.owner => 'Dueño',
      AppRole.manager => 'Encargado',
      AppRole.technician => 'Mecánico',
      AppRole.customer => 'Cliente',
    };

class _Group extends StatelessWidget {
  const _Group({required this.title, required this.rows});

  final String title;
  final List<_Row> rows;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);

    return Padding(
      padding: const EdgeInsets.only(bottom: 18),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            title.toUpperCase(),
            style: theme.textTheme.labelSmall?.copyWith(
              color: theme.colorScheme.onSurfaceVariant,
              letterSpacing: 0.6,
            ),
          ),
          const SizedBox(height: 6),
          Card(
            clipBehavior: Clip.antiAlias,
            child: Column(
              children: [
                for (var i = 0; i < rows.length; i++) ...[
                  if (i > 0) Divider(height: 1, color: theme.dividerColor),
                  rows[i],
                ],
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class _Row extends StatelessWidget {
  const _Row({
    required this.icon,
    required this.label,
    this.foot,
    this.route,
    this.onTap,
    this.danger = false,
  });

  final IconData icon;
  final String label;

  /// El dato de la entrada. Null mientras el resumen va en camino: aparece al llegar en vez
  /// de reservar un hueco vacío.
  final String? foot;

  final String? route;
  final VoidCallback? onTap;
  final bool danger;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final color = danger ? theme.colorScheme.error : null;

    return ListTile(
      leading: Icon(icon, color: color ?? theme.colorScheme.onSurfaceVariant),
      title: Text(label, style: TextStyle(color: color)),
      subtitle: foot == null ? null : Text(foot!),
      trailing: Icon(Icons.chevron_right, size: 18, color: theme.colorScheme.onSurfaceVariant),
      onTap: onTap ?? (route == null ? null : () => context.push(route!)),
    );
  }
}
