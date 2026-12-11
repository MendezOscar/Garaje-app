<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { errorMessage } from '@/api/client'
import {
  branchesApi,
  customersApi,
  laborServicesApi,
  salesApi,
  stockApi,
  tenantApi,
  vehiclesApi,
} from '@/api/garaj'
import ErrorNote from '@/components/ErrorNote.vue'
import {
  LineType,
  PAYMENT_METHOD_LABEL,
  PaymentMethod,
  type Branch,
  type Customer,
  type FiscalRange,
  type LaborService,
  type SaleDetail,
  type StockItem,
  type Vehicle,
  VehicleType,
} from '@/types/domain'
import { formatMoney } from '@/utils/format'
import { useTaller } from '@/composables/useTaller'
import { useAuthStore } from '@/stores/auth'

/**
 * Vender un repuesto o cobrar un trabajo corto sin abrirle una orden al vehículo.
 *
 * Pasa todos los días: alguien entra por un filtro o un litro de aceite y se va. Hasta hoy la
 * única forma de registrarlo era abrirle una orden de trabajo a una moto que nunca entró al
 * taller, o no registrarlo —y entonces el repuesto sale de la bodega sin que la caja lo sepa—.
 * `POST /api/sales` existía desde el principio y descuenta la existencia; lo que faltaba era
 * la puerta.
 *
 * La venta se arma desde las existencias de la sucursal, no desde el catálogo: lo que importa
 * en el mostrador es lo que hay para entregar hoy, con su precio y su cantidad.
 *
 * Y el servicio rápido: hay trabajos de veinte minutos —un cambio de aceite, apretar algo—
 * que no justifican recepción, estados ni aprobación. Se cobran aquí, con el vehículo puesto
 * para que queden en su historial, y con la misma garantía que una orden completa.
 */
const auth = useAuthStore()

const { vocabulario, cargar: cargarTaller } = useTaller()

const branches = ref<Branch[]>([])
const branchId = ref('')

/**
 * Qué se está agregando ahora mismo.
 *
 * Uno a la vez: con los tres caminos a la vista —buscar repuesto, elegir del catálogo,
 * escribir el trabajo— había dos botones «Agregar» idénticos y la pantalla no decía cuál era
 * cuál. Empieza en repuesto porque es lo que más se vende en el mostrador.
 */
type Modo = 'repuesto' | 'catalogo' | 'libre' | 'vehiculo'

const MODOS: readonly { clave: Modo; etiqueta: string }[] = [
  { clave: 'repuesto', etiqueta: 'Repuesto' },
  { clave: 'catalogo', etiqueta: 'Trabajo del catálogo' },
  { clave: 'libre', etiqueta: 'Trabajo escrito' },
  // El taller que además vende: la moto se registra aquí, con la venta delante, y de estos
  // datos sale la carta de venta que el comprador se lleva para el traspaso.
  { clave: 'vehiculo', etiqueta: 'Vehículo' },
]

const modos = computed(() =>
  auth.hasVehicleSales ? MODOS : MODOS.filter((m) => m.clave !== 'vehiculo'),
)

const modo = ref<Modo>('repuesto')

const busqueda = ref('')
const resultados = ref<StockItem[]>([])
const buscando = ref(false)

/**
 * Las líneas de la venta: repuestos de bodega y trabajos. El precio y el descuento se pueden
 * tocar porque en el mostrador se regatea.
 *
 * `disponible` va en null en un trabajo: no hay existencia que alcance o falte.
 */
type Linea = {
  clave: string
  tipo: LineType
  partId?: string
  laborServiceId?: string
  sku: string
  nombre: string
  unidad: string
  disponible: number | null
  cantidad: number
  precio: number
  descuento: number
}

const lineas = ref<Linea[]>([])

/** La línea del vehículo es una sola y se reconoce por esta clave: quitarla lo quita todo. */
const CLAVE_VEHICULO = 'vehiculo'

/** El catálogo de mano de obra, para cobrar un trabajo sin escribirlo cada vez. */
const servicios = ref<LaborService[]>([])
const servicioId = ref('')
const trabajoLibre = ref({ descripcion: '', precio: 0 })

/**
 * A quién se le vende. Es opcional a propósito: la mayoría de estas ventas son a alguien que
 * pasaba por la calle, y obligar a crearle una ficha para venderle un empaque de L 40 es lo
 * que hace que la venta no se registre. Se vuelve necesario para facturar con su RTN o para
 * dejarle la compra en su historial.
 */
const cliente = ref<Customer | null>(null)
const buscaCliente = ref('')
const clientes = ref<Customer[]>([])
const buscandoCliente = ref(false)

/**
 * Registrar al cliente aquí mismo, cuando no está en el padrón.
 *
 * Antes había que salirse a Clientes, crearlo y volver a empezar la venta. Se crea de verdad
 * —no es un nombre escrito en la venta— porque es lo que hace que el trabajo le quede en su
 * historial y que después se le pueda facturar con su RTN.
 */
const nuevoCliente = ref({
  abierto: false,
  fullName: '',
  phone: '',
  // Los tres de la carta de venta: sin ellos el papel del traspaso sale con renglones en
  // blanco. En una venta de mostrador corriente se dejan vacíos y no estorban.
  documentId: '',
  taxId: '',
  address: '',
})

function limpiarCliente() {
  nuevoCliente.value = {
    abierto: false,
    fullName: '',
    phone: '',
    documentId: '',
    taxId: '',
    address: '',
  }
}

/**
 * De qué vehículo es el trabajo. Opcional: una venta de mostrador no lo tiene. Puesto, el
 * trabajo aparece en el historial del vehículo igual que una orden, que es donde el taller
 * lo busca cuando el cliente vuelve.
 */
const vehiculos = ref<Vehicle[]>([])
const vehiculoId = ref('')

/** Días de garantía de este trabajo. Nace con la del taller y se puede cambiar aquí. */
const garantiaDias = ref(0)

const paymentMethod = ref<PaymentMethod>(PaymentMethod.Cash)
const notas = ref('')

const tasaImpuesto = ref(0)

/** Si los precios del taller ya llevan el ISV adentro. Lo elige el Dueño en Datos del taller. */
const precioConIsv = ref(true)
const rangos = ref<FiscalRange[]>([])

/**
 * Factura con CAI. Apagada por defecto: cada factura fiscal quema un número del rango
 * autorizado y quien compra un empaque casi nunca la pide. Con CAI la venta lleva ISV; sin
 * CAI, no —la regla es del servidor, esta pantalla solo la enseña—.
 */
const conCai = ref(false)
const rtnFactura = ref('')
const nombreFactura = ref('')

const guardando = ref(false)
const error = ref('')

/** La venta recién hecha. Se queda a la vista para imprimirla y para empezar la siguiente. */
const hecha = ref<SaleDetail | null>(null)

const sucursalesPermitidas = computed(() =>
  auth.user?.branches.length
    ? branches.value.filter((b) => auth.user?.branches.some((suya) => suya.id === b.id))
    : branches.value,
)

const rangoFiscal = computed(
  () => rangos.value.find((r) => r.branchId === branchId.value && r.isActive) ?? null,
)

/** Por qué no se puede emitir con CAI en esta sucursal, o null si sí se puede. */
const impedimentoCai = computed(() => {
  if (!rangoFiscal.value) return 'Esta sucursal no tiene CAI registrado (Taller → Facturación).'
  if (rangoFiscal.value.isExpired) return 'El CAI de esta sucursal venció.'
  if (rangoFiscal.value.isExhausted) return 'Se agotó el rango autorizado de esta sucursal.'
  return null
})

/**
 * Lo que se cobra en cada caso, los dos a la vista.
 *
 * Con el precio llevando el ISV adentro, los dos totales son el mismo y la factura solo lo
 * desglosa. Con el impuesto aparte, con factura se paga más: quien cobra tiene que ver la
 * diferencia antes de marcar la casilla, no deducirla.
 */
const cuenta = computed(() => {
  const subtotal = lineas.value.reduce((suma, l) => suma + l.cantidad * l.precio, 0)
  const descuento = lineas.value.reduce((suma, l) => suma + l.descuento, 0)
  const base = Math.max(0, subtotal - descuento)
  const tasa = tasaImpuesto.value

  const conFactura = precioConIsv.value
    ? { total: base, impuesto: Math.round((base - base / (1 + tasa / 100)) * 100) / 100 }
    : { total: Math.round(base * (1 + tasa / 100) * 100) / 100, impuesto: Math.round(base * tasa / 100 * 100) / 100 }

  const elegido = conCai.value ? conFactura : { total: base, impuesto: 0 }

  return {
    subtotal,
    descuento,
    base,
    impuesto: elegido.impuesto,
    total: elegido.total,
    sinFactura: base,
    conFactura: conFactura.total,
    cambiaElTotal: conFactura.total !== base,
  }
})

/** Lo que se pide de más de lo que hay. El servidor lo rechaza, así que se avisa antes. */
const sinExistencia = computed(() =>
  lineas.value.filter((l) => l.disponible !== null && l.cantidad > l.disponible),
)

const puedeGuardar = computed(
  () => lineas.value.length > 0 && !sinExistencia.value.length && !!branchId.value && !guardando.value,
)

/**
 * Busca en la bodega de la sucursal. No se precarga la lista entera: en el mostrador uno ya
 * sabe qué le están pidiendo, y ocho resultados empujaban el resto de la hoja fuera de la
 * pantalla del teléfono antes de que nadie escribiera nada.
 */
async function buscar() {
  const texto = busqueda.value.trim()
  if (!branchId.value || texto.length < 2) {
    resultados.value = []
    return
  }
  buscando.value = true
  try {
    const page = await stockApi.list({ branchId: branchId.value, search: texto, pageSize: 6 })
    resultados.value = page.items
  } catch (e) {
    error.value = errorMessage(e, 'No se pudo buscar en la bodega.')
  } finally {
    buscando.value = false
  }
}

function agregar(item: StockItem) {
  const ya = lineas.value.find((l) => l.partId === item.partId)
  if (ya) {
    ya.cantidad += 1
    return
  }
  lineas.value.push({
    clave: `repuesto:${item.partId}`,
    tipo: LineType.Part,
    partId: item.partId,
    sku: item.sku,
    nombre: item.partName,
    unidad: item.unit,
    disponible: item.quantity,
    cantidad: 1,
    precio: item.salePrice,
    descuento: 0,
  })
}

/** Un trabajo del catálogo, con el precio que ya tiene puesto. */
function agregarServicio() {
  const servicio = servicios.value.find((s) => s.id === servicioId.value)
  if (!servicio) return

  lineas.value.push({
    clave: `trabajo:${servicio.id}:${Date.now()}`,
    tipo: LineType.Labor,
    laborServiceId: servicio.id,
    sku: servicio.code,
    nombre: servicio.name,
    unidad: 'trabajo',
    disponible: null,
    cantidad: 1,
    precio: servicio.price,
    descuento: 0,
  })
  servicioId.value = ''
}

/** Un trabajo que no está en el catálogo: se escribe y se le pone precio. */
function agregarTrabajoLibre() {
  const nombre = trabajoLibre.value.descripcion.trim()
  const precio = Number(trabajoLibre.value.precio) || 0
  if (!nombre || precio <= 0) return

  lineas.value.push({
    clave: `libre:${Date.now()}`,
    tipo: LineType.Labor,
    sku: '',
    nombre,
    unidad: 'trabajo',
    disponible: null,
    cantidad: 1,
    precio,
    descuento: 0,
  })
  trabajoLibre.value = { descripcion: '', precio: 0 }
}

function quitar(clave: string) {
  if (clave === CLAVE_VEHICULO) vehiculoEnVenta.value = null
  lineas.value = lineas.value.filter((l) => l.clave !== clave)
}

async function buscarCliente() {
  const texto = buscaCliente.value.trim()
  if (texto.length < 2) {
    clientes.value = []
    return
  }
  buscandoCliente.value = true
  try {
    clientes.value = (await customersApi.list({ search: texto, pageSize: 6 })).items
  } catch {
    // Es una ayuda para encontrarlo: si falla, la venta se registra igual sin cliente.
  } finally {
    buscandoCliente.value = false
  }
}

/** Lo registra y lo deja elegido, sin salir de la venta. */
/**
 * El vehículo que se está vendiendo, escrito en el paso 1 como una línea más de la venta.
 *
 * Son los datos que lleva la carta de venta —VIN, motor, cilindraje—, el papel con el que el
 * comprador hace el traspaso. No se da de alta al escribirlo: el vehículo es de alguien, y a
 * quién se le vende se dice en el paso 2. Se crea al registrar la venta, a nombre del
 * comprador, y la venta queda apuntando a él.
 */
type VehiculoEnVenta = {
  type: VehicleType
  brand: string
  model: string
  year: number | ''
  displacement: string
  color: string
  vin: string
  engineNumber: string
  plate: string
}

function vehiculoVacio(): VehiculoEnVenta & { precio: number } {
  return {
    type: VehicleType.Motorcycle,
    brand: '',
    model: '',
    year: '',
    displacement: '',
    color: '',
    vin: '',
    engineNumber: '',
    plate: '',
    precio: 0,
  }
}

/** Lo que se está escribiendo en el paso 1. */
const vehiculoNuevo = ref(vehiculoVacio())

/** El que ya quedó en la venta. Uno solo: no se venden dos motos en el mismo documento. */
const vehiculoEnVenta = ref<VehiculoEnVenta | null>(null)

/** Cómo sale escrito en la factura: «Motocicleta Italika Bit 150CC · VIN LLCL…». */
function conceptoDelVehiculo(v: VehiculoEnVenta) {
  const que = v.type === VehicleType.Motorcycle ? 'Motocicleta' : 'Vehículo'
  const partes = [que, v.brand.trim(), v.model.trim(), v.displacement.trim()].filter(Boolean)
  const nombre = partes.join(' ')

  return v.vin.trim() ? `${nombre} · VIN ${v.vin.trim().toUpperCase()}` : nombre
}

function agregarVehiculo() {
  const f = vehiculoNuevo.value
  const precio = Number(f.precio) || 0
  if (!f.brand.trim() || !f.model.trim() || precio <= 0) return

  const { precio: _, ...datos } = f
  vehiculoEnVenta.value = datos

  lineas.value.push({
    clave: CLAVE_VEHICULO,
    tipo: LineType.Vehicle,
    sku: '',
    nombre: conceptoDelVehiculo(datos),
    unidad: 'unidad',
    disponible: null,
    cantidad: 1,
    precio,
    descuento: 0,
  })

  vehiculoNuevo.value = vehiculoVacio()
}

async function registrarCliente() {
  const f = nuevoCliente.value
  if (!f.fullName.trim() || !f.phone.trim()) return

  guardando.value = true
  error.value = ''
  try {
    const creado = await customersApi.create({
      fullName: f.fullName.trim(),
      phone: f.phone.trim(),
      documentId: f.documentId.trim() || undefined,
      taxId: f.taxId.trim() || undefined,
      address: f.address.trim() || undefined,
    })

    await elegirCliente(creado)
    limpiarCliente()
  } catch (e) {
    error.value = errorMessage(e, 'No se pudo registrar el cliente.')
  } finally {
    guardando.value = false
  }
}

async function elegirCliente(elegido: Customer | null) {
  cliente.value = elegido
  clientes.value = []
  buscaCliente.value = ''
  // La factura sale con lo que tenga su ficha, y se puede cambiar aquí para esta venta.
  rtnFactura.value = elegido?.taxId ?? ''
  nombreFactura.value = elegido?.billingName ?? elegido?.fullName ?? ''

  // Sus vehículos, para poder decir de cuál fue el trabajo. Sin cliente no hay de dónde
  // sacarlos: una venta de mostrador no tiene vehículo y no lo necesita.
  vehiculoId.value = ''
  vehiculos.value = elegido
    ? (await vehiclesApi.list({ customerId: elegido.id, pageSize: 20 }).catch(() => null))?.items ?? []
    : []
}

async function guardar() {
  if (!puedeGuardar.value) return

  // El vehículo se da de alta a nombre de alguien, y la carta de venta la firma un
  // comprador: sin cliente no hay a quién vendérselo.
  if (vehiculoEnVenta.value && !cliente.value) {
    error.value = 'Diga quién compra el vehículo: la carta de venta va a su nombre.'
    return
  }

  guardando.value = true
  error.value = ''
  try {
    // Primero el vehículo, para que la venta pueda apuntar a él. Si esto falla, la venta no
    // se registra: una moto vendida sin su ficha no deja carta ni historial.
    let vendido = vehiculoId.value || undefined

    if (vehiculoEnVenta.value && cliente.value) {
      const v = vehiculoEnVenta.value

      const creado = await vehiclesApi.create({
        customerId: cliente.value.id,
        type: v.type,
        brand: v.brand.trim(),
        model: v.model.trim(),
        year: v.year === '' ? undefined : Number(v.year),
        plate: v.plate.trim() || undefined,
        vin: v.vin.trim() || undefined,
        color: v.color.trim() || undefined,
        engineNumber: v.engineNumber.trim() || undefined,
        displacement: v.displacement.trim() || undefined,
      })

      vendido = creado.id
    }

    hecha.value = await salesApi.create({
      branchId: branchId.value,
      customerId: cliente.value?.id,
      paymentMethod: paymentMethod.value,
      notes: notas.value.trim() || undefined,
      vehicleId: vendido,
      warrantyDays: garantiaDias.value,
      lines: lineas.value.map((l) => ({
        lineType: l.tipo,
        partId: l.partId ?? null,
        laborServiceId: l.laborServiceId ?? null,
        // El trabajo escrito a mano manda su concepto; el del catálogo lo toma de ahí.
        description: l.laborServiceId || l.partId ? undefined : l.nombre,
        quantity: l.cantidad,
        unitPrice: l.precio,
        discount: l.descuento,
      })),
      fiscal: conCai.value,
      customerTaxId: conCai.value ? rtnFactura.value.trim() || undefined : undefined,
      customerName: conCai.value ? nombreFactura.value.trim() || undefined : undefined,
    })
  } catch (e) {
    error.value = errorMessage(e, 'No se pudo registrar la venta.')
  } finally {
    guardando.value = false
  }
}

async function descargar() {
  const venta = hecha.value
  if (!venta) return
  try {
    await salesApi.downloadPdf(venta.id, venta.number)
  } catch (e) {
    error.value = errorMessage(e, 'No se pudo bajar el comprobante.')
  }
}

/**
 * La carta de venta de la venta recién hecha. Es otro papel, no otra versión de la factura:
 * el comprador se lo lleva para el traspaso.
 */
async function descargarCarta() {
  const venta = hecha.value
  if (!venta) return
  try {
    await salesApi.downloadLetter(venta.id, venta.number)
  } catch (e) {
    error.value = errorMessage(e, 'No se pudo bajar la carta de venta.')
  }
}

/** Otra venta: se limpia lo de la anterior y se deja la sucursal, que es la misma todo el día. */
function otra() {
  hecha.value = null
  lineas.value = []
  cliente.value = null
  vehiculos.value = []
  vehiculoId.value = ''
  vehiculoNuevo.value = vehiculoVacio()
  vehiculoEnVenta.value = null
  notas.value = ''
  conCai.value = false
  rtnFactura.value = ''
  nombreFactura.value = ''
  busqueda.value = ''
  buscar()
}

watch(branchId, () => {
  // Las existencias son de la sucursal: cambiarla invalida lo que estaba en la lista.
  lineas.value = []
  conCai.value = false
  resultados.value = []
  buscar()
})

onMounted(async () => {
  await cargarTaller()
  branches.value = await branchesApi.list().catch(() => [])
  // La del menú, si es una concreta y se puede cobrar ahí; si se está viendo «todas»,
  // la primera: una venta se cobra en una sucursal, no en el promedio de las tres.
  branchId.value =
    sucursalesPermitidas.value.find((b) => b.id === auth.activeBranchId)?.id ??
    sucursalesPermitidas.value[0]?.id ??
    ''

  const taller = await tenantApi.get().catch(() => null)
  tasaImpuesto.value = taller?.defaultTaxRate ?? 0
  precioConIsv.value = taller?.pricesIncludeTax ?? true
  garantiaDias.value = taller?.defaultWarrantyDays ?? 0

  rangos.value = await tenantApi.fiscalRanges().catch(() => [])
  servicios.value = await laborServicesApi.list().catch(() => [])
})
</script>

<template>
  <section>
    <header>
      <RouterLink :to="{ name: 'sales' }" class="volver" aria-label="Volver a Ventas">‹</RouterLink>
      <div>
        <h1>Venta rápida</h1>
        <p class="muted small">
          Un repuesto de mostrador o un trabajo corto, sin abrirle orden al vehículo. Sale de
          la bodega de la sucursal y entra a la caja del día.
        </p>
      </div>
    </header>

    <ErrorNote v-if="error" :message="error" />

    <!-- Ya se registró: lo que queda es el comprobante y empezar la siguiente. -->
    <article v-if="hecha" class="marco recien">
      <h2>Venta {{ hecha.number }}</h2>
      <p class="total-hecho num">{{ formatMoney(hecha.total) }}</p>
      <p v-if="hecha.fiscalNumber" class="muted small">
        Factura fiscal <strong>{{ hecha.fiscalNumber }}</strong> · CAI {{ hecha.fiscalCai }}
      </p>
      <p v-else class="muted small">
        Comprobante de entrega, sin CAI: no lleva ISV.
      </p>
      <p class="muted small">Los repuestos ya salieron de la bodega.</p>
      <div class="acciones">
        <button type="button" @click="descargar">Bajar el comprobante</button>
        <!-- La carta solo tiene sentido con vehículo: sin él no hay nada que traspasar. -->
        <button
          v-if="auth.hasVehicleSales && hecha.vehicleId"
          type="button"
          class="btn-ghost"
          @click="descargarCarta"
        >
          Bajar la carta de venta
        </button>
        <button type="button" class="btn-ghost" @click="otra">Otra venta</button>
      </div>
    </article>

    <form v-else class="hoja-y-lado" @submit.prevent="guardar">
      <article class="marco">
        <label v-if="sucursalesPermitidas.length > 1" class="campo">
          Sucursal
          <select v-model="branchId">
            <option v-for="branch in sucursalesPermitidas" :key="branch.id" :value="branch.id">
              {{ branch.name }}
            </option>
          </select>
        </label>

        <section class="paso">
          <h2><span class="numero">1</span> Qué se vende o se hace</h2>
          <!-- Un camino a la vez. Antes los tres estaban a la vista al mismo tiempo, con
               dos botones «Agregar» idénticos uno debajo del otro, y no se entendía cuál
               agregaba qué. -->
          <div class="modos" role="tablist" aria-label="Qué se agrega">
            <button
              v-for="m in modos"
              :key="m.clave"
              type="button"
              role="tab"
              :aria-selected="modo === m.clave"
              :class="{ on: modo === m.clave }"
              @click="modo = m.clave"
            >
              {{ m.etiqueta }}
            </button>
          </div>

          <template v-if="modo === 'repuesto'">
            <div class="buscador">
              <input
                v-model="busqueda"
                type="search"
                placeholder="Buscar por nombre o código"
                @input="buscar"
                @keydown.enter.prevent="buscar"
              />
              <button type="button" class="btn-ghost" @click="buscar">Buscar</button>
            </div>

            <p v-if="buscando" class="muted small">Buscando…</p>
            <ul v-else-if="resultados.length" class="resultados">
              <li v-for="item in resultados" :key="item.partId">
                <button type="button" class="resultado" @click="agregar(item)">
                  <span class="nombre">{{ item.partName }}</span>
                  <span class="meta muted small">
                    <span class="num">{{ item.sku }}</span>
                    · <span class="num">{{ formatMoney(item.salePrice) }}</span>
                    ·
                    <span :class="{ nada: item.quantity <= 0 }">
                      quedan {{ item.quantity }} {{ item.unit }}
                    </span>
                  </span>
                </button>
              </li>
            </ul>
            <p v-else-if="busqueda.trim().length >= 2" class="muted small">
              Nada con ese nombre en esta sucursal.
            </p>
            <p v-else class="muted small">
              Escriba el nombre o el código, y toque el repuesto para agregarlo.
            </p>
          </template>

          <!-- El trabajo: del catálogo si está, y si no se escribe. Es lo que convierte esto
               en un servicio rápido y no solo en la venta de una pieza. -->
          <template v-else-if="modo === 'catalogo'">
            <div class="buscador">
              <select v-model="servicioId" aria-label="Trabajo del catálogo">
                <option value="">— elija el trabajo —</option>
                <option v-for="s in servicios" :key="s.id" :value="s.id">
                  {{ s.name }} · {{ formatMoney(s.price) }}
                </option>
              </select>
              <button
                type="button"
                class="btn-ghost"
                :disabled="!servicioId"
                @click="agregarServicio"
              >
                Agregar
              </button>
            </div>
            <p v-if="!servicios.length" class="muted small">
              Todavía no hay nada en el catálogo de mano de obra. Se arma en
              <RouterLink :to="{ name: 'labor-services' }">Mano de obra</RouterLink>, o escriba
              el trabajo aquí mismo.
            </p>
            <p v-else class="muted small">El precio sale del catálogo.</p>
          </template>

          <template v-else-if="modo === 'libre'">
            <div class="buscador">
              <input
                v-model="trabajoLibre.descripcion"
                placeholder="Cambio de aceite, revisión, diagnóstico…"
                maxlength="200"
                aria-label="El trabajo"
              />
              <input
                v-model.number="trabajoLibre.precio"
                type="number"
                min="0"
                step="0.01"
                placeholder="Precio"
                class="precio-libre"
                aria-label="Precio del trabajo"
              />
              <button
                type="button"
                class="btn-ghost"
                :disabled="!trabajoLibre.descripcion.trim() || !trabajoLibre.precio"
                @click="agregarTrabajoLibre"
              >
                Agregar
              </button>
            </div>
            <p class="muted small">
              Para lo que no está en el catálogo. El precio lo pone usted.
            </p>
          </template>

          <!-- El vehículo que se vende. Estos son los datos que lleva la carta de venta, así
               que se escriben con la tarjeta de la moto delante, en el momento de la venta. -->
          <template v-else>
            <div class="campos">
              <label class="campo">
                Tipo
                <select v-model.number="vehiculoNuevo.type">
                  <option :value="VehicleType.Motorcycle">Motocicleta</option>
                  <option :value="VehicleType.Car">Vehículo</option>
                </select>
              </label>
              <label class="campo">
                Marca
                <input v-model="vehiculoNuevo.brand" placeholder="Italika" maxlength="80" />
              </label>
              <label class="campo">
                Modelo
                <input v-model="vehiculoNuevo.model" placeholder="Bit" maxlength="80" />
              </label>
              <label class="campo">
                Cilindraje
                <input v-model="vehiculoNuevo.displacement" placeholder="150CC" maxlength="20" />
              </label>
              <label class="campo">
                Color
                <input v-model="vehiculoNuevo.color" placeholder="Blanca" maxlength="40" />
              </label>
              <label class="campo">
                Año
                <input v-model.number="vehiculoNuevo.year" type="number" min="1900" max="2100" />
              </label>
              <label class="campo ancho">
                VIN
                <input
                  v-model="vehiculoNuevo.vin"
                  placeholder="LLCLTJVC5TCK09968"
                  maxlength="25"
                />
              </label>
              <label class="campo ancho">
                Motor
                <input
                  v-model="vehiculoNuevo.engineNumber"
                  placeholder="LC157QMJT4040019"
                  maxlength="40"
                />
              </label>
              <label class="campo">
                Placa
                <input v-model="vehiculoNuevo.plate" placeholder="todavía sin placa" maxlength="15" />
              </label>
              <label class="campo">
                Precio
                <input v-model.number="vehiculoNuevo.precio" type="number" min="0" step="0.01" />
              </label>
            </div>

            <div class="acciones">
              <button
                type="button"
                class="btn-ghost"
                :disabled="
                  !!vehiculoEnVenta ||
                  !vehiculoNuevo.brand.trim() ||
                  !vehiculoNuevo.model.trim() ||
                  !vehiculoNuevo.precio
                "
                @click="agregarVehiculo"
              >
                Agregar
              </button>
            </div>

            <p v-if="vehiculoEnVenta" class="muted small">
              Ya hay un vehículo en esta venta. Quítelo de la lista para cambiarlo.
            </p>
            <p v-else class="muted small">
              Se registra a nombre de quien compra —paso 2— al guardar la venta, y de aquí sale
              la carta de venta.
            </p>
          </template>

          <div v-if="lineas.length" class="tabla">
            <table>
              <thead>
                <tr>
                  <th scope="col">Concepto</th>
                  <th scope="col" class="num">Cantidad</th>
                  <th scope="col" class="num">Precio</th>
                  <th scope="col" class="num">Descuento</th>
                  <th scope="col" class="num">Total</th>
                  <th scope="col"><span class="sr-only">Acciones</span></th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="linea in lineas" :key="linea.clave">
                  <td>
                    {{ linea.nombre }}
                    <span class="muted small num">
                      {{ linea.sku || (linea.tipo === LineType.Labor ? 'trabajo' : '') }}
                    </span>
                  </td>
                  <td class="num">
                    <input v-model.number="linea.cantidad" type="number" min="0.01" step="0.01" />
                    <span
                      v-if="linea.disponible !== null && linea.cantidad > linea.disponible"
                      class="falta small"
                    >
                      hay {{ linea.disponible }}
                    </span>
                  </td>
                  <td class="num">
                    <input v-model.number="linea.precio" type="number" min="0" step="0.01" />
                  </td>
                  <td class="num">
                    <input v-model.number="linea.descuento" type="number" min="0" step="0.01" />
                  </td>
                  <td class="num">
                    {{ formatMoney(Math.max(0, linea.cantidad * linea.precio - linea.descuento)) }}
                  </td>
                  <td>
                    <button
                      type="button"
                      class="quitar"
                      aria-label="Quitar de la venta"
                      @click="quitar(linea.clave)"
                    >
                      <span aria-hidden="true">×</span>
                    </button>
                  </td>
                </tr>
              </tbody>
            </table>
          </div>
          <p v-else class="muted small">Todavía no hay nada en la venta.</p>
        </section>

        <section class="paso">
          <h2><span class="numero">2</span> Quién compra</h2>
          <p v-if="cliente" class="elegido">
            <strong>{{ cliente.fullName }}</strong>
            <span class="muted small"> · {{ cliente.phone }}</span>
            <button
              type="button"
              class="quitar"
              aria-label="Quitar el cliente"
              @click="elegirCliente(null)"
            >
              <span aria-hidden="true">×</span>
            </button>
          </p>
          <template v-else>
            <div class="buscador">
              <input
                v-model="buscaCliente"
                type="search"
                placeholder="Buscar por nombre o teléfono"
                @input="buscarCliente"
              />
            </div>
            <ul v-if="clientes.length" class="resultados">
              <li v-for="posible in clientes" :key="posible.id">
                <button type="button" class="resultado" @click="elegirCliente(posible)">
                  <span class="nombre">{{ posible.fullName }}</span>
                  <span class="meta muted small">{{ posible.phone }}</span>
                </button>
              </li>
            </ul>
            <p v-else-if="buscandoCliente" class="muted small">Buscando…</p>
            <p v-else class="muted small">
              Opcional. Sin cliente la venta es a alguien de paso; con cliente le queda en su
              historial y se le puede facturar con su RTN.
            </p>

            <!-- No está en el padrón: se registra aquí mismo. Antes había que salirse a
                 Clientes, crearlo y volver a empezar la venta. -->
            <button
              v-if="!nuevoCliente.abierto"
              type="button"
              class="link"
              @click="
                ((nuevoCliente.abierto = true), (nuevoCliente.fullName = buscaCliente.trim()))
              "
            >
              ¿No está registrado? Agregarlo
            </button>
            <div v-else class="nuevo-cliente">
              <div class="buscador">
                <input v-model="nuevoCliente.fullName" placeholder="Nombre y apellido" />
                <input v-model="nuevoCliente.phone" placeholder="Teléfono" inputmode="tel" />
              </div>

              <!-- Lo que pide la carta de venta. En una venta de mostrador se deja vacío. -->
              <div class="campos">
                <label class="campo">
                  DNI
                  <input v-model="nuevoCliente.documentId" placeholder="0501-2000-06472" />
                </label>
                <label class="campo">
                  RTN
                  <input v-model="nuevoCliente.taxId" placeholder="05012000064724" />
                </label>
                <label class="campo">
                  Dirección
                  <input v-model="nuevoCliente.address" placeholder="San Pedro Sula" />
                </label>
              </div>

              <div class="acciones">
                <button
                  type="button"
                  :disabled="
                    guardando || !nuevoCliente.fullName.trim() || !nuevoCliente.phone.trim()
                  "
                  @click="registrarCliente"
                >
                  Registrar y usarlo
                </button>
                <button type="button" class="link" @click="limpiarCliente">Cancelar</button>
              </div>
            </div>
          </template>

          <!-- Con vehículo, el trabajo entra al historial del carro como una orden. Sin él,
               es la venta de mostrador de siempre. -->
          <label v-if="vehiculos.length" class="campo">
            De qué {{ vocabulario.activo }}
            <select v-model="vehiculoId">
              <option value="">— ninguno, es venta de mostrador —</option>
              <option v-for="v in vehiculos" :key="v.id" :value="v.id">
                {{ v.brand }} {{ v.model }}<template v-if="v.plate"> · {{ v.plate }}</template>
              </option>
            </select>
          </label>

        </section>

        <section class="paso">
          <h2><span class="numero">3</span> Cómo paga</h2>
          <div class="campos">
            <label class="campo">
              Garantía (días)
              <input v-model.number="garantiaDias" type="number" min="0" max="730" />
            </label>
            <label class="campo">
              Forma de pago
              <select v-model.number="paymentMethod">
                <option
                  v-for="(label, value) in PAYMENT_METHOD_LABEL"
                  :key="value"
                  :value="Number(value)"
                >
                  {{ label }}
                </option>
              </select>
            </label>
          </div>

          <label class="checkbox" :class="{ apagado: impedimentoCai }">
            <input v-model="conCai" type="checkbox" :disabled="!!impedimentoCai" />
            Factura con CAI
            <span v-if="rangoFiscal && !impedimentoCai" class="muted small">
              · siguiente {{ rangoFiscal.nextFiscalNumber }}<template v-if="tasaImpuesto">
              · {{ precioConIsv
                ? `desglosa el ISV ${tasaImpuesto}%, que ya va dentro del precio`
                : `le suma el ISV ${tasaImpuesto}%` }}</template>
            </span>
          </label>
          <p v-if="impedimentoCai" class="muted small">{{ impedimentoCai }}</p>

          <label v-if="conCai" class="campo">
            A nombre de
            <input v-model="nombreFactura" placeholder="Nombre o razón social" />
          </label>
          <label v-if="conCai" class="campo">
            RTN del cliente
            <input v-model="rtnFactura" placeholder="Sin RTN: consumidor final" />
          </label>

          <label class="campo">
            Nota
            <input v-model="notas" placeholder="Opcional" />
          </label>
        </section>

        <div class="acciones">
          <button type="submit" :disabled="!puedeGuardar">
            {{ guardando ? 'Registrando…' : 'Registrar la venta' }}
          </button>
        </div>
        <p v-if="sinExistencia.length" class="falta small">
          No hay tanto de: {{ sinExistencia.map((l) => l.nombre).join(', ') }}. Registre la entrada
          o ajuste el inventario antes de venderlo.
        </p>
      </article>

      <aside>
        <article class="card">
          <h2>Cobro</h2>
          <dl class="cuentas">
            <dt>Repuestos</dt>
            <dd class="num">{{ formatMoney(cuenta.subtotal) }}</dd>
            <template v-if="cuenta.descuento">
              <dt>Descuento</dt>
              <dd class="num">−{{ formatMoney(cuenta.descuento) }}</dd>
            </template>
            <template v-if="tasaImpuesto && conCai">
              <dt>ISV {{ tasaImpuesto }}% {{ precioConIsv ? 'incluido' : 'agregado' }}</dt>
              <dd class="num">{{ formatMoney(cuenta.impuesto) }}</dd>
            </template>
            <dt class="fuerte">Total</dt>
            <dd class="fuerte num grande">{{ formatMoney(cuenta.total) }}</dd>
          </dl>
          <!-- Los dos números, siempre: es lo que cambia al marcar la casilla del CAI. -->
          <p v-if="tasaImpuesto && cuenta.base" class="muted small">
            <template v-if="cuenta.cambiaElTotal">
              Sin factura, {{ formatMoney(cuenta.sinFactura) }}. Con factura,
              {{ formatMoney(cuenta.conFactura) }}: sus precios no llevan el ISV adentro y se
              le suma al facturar.
            </template>
            <template v-else>
              Con factura el total es el mismo, {{ formatMoney(cuenta.sinFactura) }}: el ISV ya
              va dentro del precio y la factura solo lo desglosa.
            </template>
          </p>
        </article>

        <article class="card">
          <h2>Lo que va a pasar</h2>
          <ol>
            <li>Los repuestos salen de la bodega de la sucursal</li>
            <li>La venta entra a la caja del día como pagada</li>
            <li v-if="conCai">Se emite la factura con el siguiente número del CAI</li>
            <li v-else>Sale un comprobante de entrega, sin CAI y sin ISV</li>
            <li v-if="cliente">Le queda en el historial de {{ cliente.fullName }}</li>
          </ol>
        </article>
      </aside>
    </form>
  </section>
</template>

<style scoped>
header {
  display: flex;
  align-items: flex-start;
  gap: 0.625rem;
  margin-bottom: 1.25rem;
}

header h1 {
  margin: 0 0 0.25rem;
}

.volver {
  padding: 0 0.375rem;
  font-size: 1.5rem;
  line-height: 1.2;
  color: var(--text-muted);
}

.volver:hover {
  color: var(--accent);
  text-decoration: none;
}

.hoja-y-lado {
  display: grid;
  grid-template-columns: minmax(0, 1.6fr) minmax(0, 1fr);
  gap: 1rem;
  align-items: start;
}

@media (max-width: 60rem) {
  .hoja-y-lado {
    grid-template-columns: minmax(0, 1fr);
  }
}

.marco,
.card {
  padding: 1.25rem;
  border: 1px solid var(--border);
  border-radius: var(--radius-md);
  background: var(--surface);
}

.recien {
  border-color: var(--accent);
}

.total-hecho {
  margin: 0.25rem 0;
  font-size: 1.75rem;
  font-weight: 600;
}

aside {
  display: flex;
  flex-direction: column;
  gap: 1rem;
  min-width: 0;
}

.card {
  padding: 1rem;
}

.card h2 {
  margin: 0 0 0.625rem;
  font-size: 0.8125rem;
  text-transform: uppercase;
  letter-spacing: 0.03em;
  color: var(--text-muted);
}

/* Los pasos numerados: el mostrador va de arriba hacia abajo, no de tarjeta en tarjeta. */
.paso {
  padding-top: 1rem;
  margin-top: 1rem;
  border-top: 1px solid var(--border);
}

.paso:first-of-type {
  padding-top: 0;
  margin-top: 0;
  border-top: 0;
}

.paso h2 {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  margin: 0 0 0.75rem;
  font-size: 1rem;
}

.numero {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 1.5rem;
  height: 1.5rem;
  border-radius: 50%;
  background: var(--surface-alt);
  color: var(--text-muted);
  font-size: 0.8125rem;
}

.campos {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(9rem, 1fr));
  gap: 0.75rem;
}

.campo {
  display: flex;
  flex-direction: column;
  gap: 0.25rem;
  margin-bottom: 0.75rem;
  font-size: 0.875rem;
  color: var(--text-muted);
}

.buscador {
  display: flex;
  gap: 0.5rem;
  margin-bottom: 0.5rem;
}

.buscador input {
  flex: 1;
  min-width: 0;
}

/* Los tres caminos, como pestañas: se ve cuál está activo y no hay dos «Agregar» a la vez. */
.nuevo-cliente {
  display: grid;
  gap: var(--space-2);
  margin-top: var(--space-2);
  padding: var(--space-3);
  border: 1px dashed var(--border);
  border-radius: var(--radius-sm);
}

/* El VIN y el número de motor son largos: dos columnas para que quepan completos. */
.campo.ancho {
  grid-column: span 2;
}

.modos {
  display: flex;
  flex-wrap: wrap;
  gap: var(--space-1);
  margin-bottom: var(--space-3);
  padding: 0.1875rem;
  border: 1px solid var(--border);
  border-radius: var(--radius-sm);
  background: var(--surface-alt);
}

.modos button {
  flex: 1;
  min-width: 8rem;
  padding: 0.375rem 0.625rem;
  border: none;
  background: none;
  color: var(--text-muted);
  font-size: var(--text-sm);
  font-weight: 500;
}

.modos button.on {
  background: var(--surface);
  color: var(--text);
  box-shadow: 0 1px 2px rgb(0 0 0 / 10%);
}

.precio-libre {
  max-width: 7rem;
}

.resultados {
  list-style: none;
  margin: 0 0 0.75rem;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 0.25rem;
}

.resultado {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 0.125rem;
  width: 100%;
  padding: 0.5rem 0.625rem;
  border: 1px solid var(--border);
  border-radius: var(--radius-sm);
  background: var(--surface);
  color: inherit;
  text-align: left;
  font: inherit;
}

.resultado:hover {
  border-color: var(--accent);
}

.resultado .nombre {
  min-width: 0;
}

.nada {
  color: var(--danger);
}

/* La tabla se desborda en el teléfono si no se la deja correr dentro de su caja. */
.tabla {
  overflow-x: auto;
}

table {
  width: 100%;
  min-width: 22rem;
  border-collapse: collapse;
  font-size: 0.875rem;
}

th,
td {
  padding: 0.375rem 0.5rem;
  border-bottom: 1px solid var(--border);
  text-align: left;
}

th.num,
td.num {
  text-align: right;
}

/* El nombre del repuesto necesita su ancho: sin esto parte en tres renglones de dos letras. */
th:first-child,
td:first-child {
  min-width: 9rem;
}

/* El código debajo del nombre, no peleando con él por la misma línea. */
td:first-child .small {
  display: block;
}

td input {
  width: 5.5rem;
  text-align: right;
}

.quitar {
  padding: 0 0.375rem;
  border: 0;
  background: none;
  color: var(--text-muted);
  font-size: 1.125rem;
  line-height: 1;
}

.quitar:hover {
  color: var(--danger);
}

.elegido {
  display: flex;
  align-items: center;
  gap: 0.375rem;
  margin: 0;
}

.checkbox {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  margin-bottom: 0.75rem;
  font-size: 0.9375rem;
}

.checkbox.apagado {
  color: var(--text-muted);
}

.cuentas {
  display: grid;
  grid-template-columns: 1fr auto;
  gap: 0.25rem 1rem;
  margin: 0;
  font-size: 0.9375rem;
}

.cuentas dt,
.cuentas dd {
  margin: 0;
}

.cuentas .fuerte {
  padding-top: 0.375rem;
  border-top: 1px solid var(--border);
  font-weight: 600;
}

.cuentas .grande {
  font-size: 1.125rem;
}

.acciones {
  display: flex;
  flex-wrap: wrap;
  gap: 0.5rem;
  margin-top: 1rem;
}

.falta {
  color: var(--danger);
}

.error {
  margin: 0 0 0.75rem;
  color: var(--danger);
}
</style>
