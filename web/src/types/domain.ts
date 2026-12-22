// Espejo de los DTOs de la Fase 1. Los enums numéricos coinciden con los de
// Garaj.Domain.Enums: si cambian allá, hay que cambiarlos aquí.

import type { SubscriptionState } from './api'

// Objetos const en vez de `enum`: el tsconfig usa `erasableSyntaxOnly`, que prohíbe la
// sintaxis que emite código en tiempo de ejecución. El uso queda igual (`VehicleType.Car`).

export const VehicleType = {
  Car: 1,
  Motorcycle: 2,
} as const
export type VehicleType = (typeof VehicleType)[keyof typeof VehicleType]

/** Con qué trabaja el taller. De aquí sale qué se da de alta y cómo se llama en pantalla. */
export const WorkshopKind = {
  Vehicles: 1,
  Equipment: 2,
} as const
export type WorkshopKind = (typeof WorkshopKind)[keyof typeof WorkshopKind]

/** Qué entró al taller: el vehículo de siempre o un equipo. */
export const AssetKind = {
  Vehicle: 1,
  Equipment: 2,
} as const
export type AssetKind = (typeof AssetKind)[keyof typeof AssetKind]

export const ServiceRequestStatus = {
  Pending: 1,
  Quoted: 2,
  Approved: 3,
  Rejected: 4,
  Converted: 5,
} as const
export type ServiceRequestStatus = (typeof ServiceRequestStatus)[keyof typeof ServiceRequestStatus]

/** Espejo de `Garaj.Domain.Enums.AppointmentSlot`. */
export const AppointmentSlot = {
  Morning: 1,
  Afternoon: 2,
} as const
export type AppointmentSlot = (typeof AppointmentSlot)[keyof typeof AppointmentSlot]

export const AppointmentStatus = {
  Requested: 1,
  Confirmed: 2,
  Attended: 3,
  Rejected: 4,
  Cancelled: 5,
} as const
export type AppointmentStatus = (typeof AppointmentStatus)[keyof typeof AppointmentStatus]

export const AppointmentSource = {
  PublicLink: 1,
  CustomerApp: 2,
  Workshop: 3,
} as const
export type AppointmentSource = (typeof AppointmentSource)[keyof typeof AppointmentSource]

export const WorkOrderStatus = {
  Received: 1,
  Diagnosing: 2,
  WaitingApproval: 3,
  WaitingParts: 4,
  InProgress: 5,
  Testing: 6,
  Ready: 7,
  Delivered: 8,
  Cancelled: 9,
} as const
export type WorkOrderStatus = (typeof WorkOrderStatus)[keyof typeof WorkOrderStatus]

/**
 * Los pasos opcionales del flujo de una orden, como máscara de bits. Espejo de
 * `Garaj.Domain.Enums.WorkOrderSteps`.
 *
 * Recibida, En proceso, Entregada y Cancelada no están: son el esqueleto y no se apagan.
 * Hay talleres que abren la orden, cargan los pasos y los repuestos y facturan al terminar;
 * a esos no se les enseña un camino que no caminan.
 */
export const WorkOrderSteps = {
  None: 0,
  Diagnosing: 1,
  WaitingApproval: 2,
  WaitingParts: 4,
  Testing: 8,
  Ready: 16,
  All: 31,
} as const
export type WorkOrderSteps = number

/** Qué interruptor manda sobre cada estado. Los que no están aquí no se apagan. */
export const STEP_OF_STATUS: Partial<Record<WorkOrderStatus, number>> = {
  [WorkOrderStatus.Diagnosing]: WorkOrderSteps.Diagnosing,
  [WorkOrderStatus.WaitingApproval]: WorkOrderSteps.WaitingApproval,
  [WorkOrderStatus.WaitingParts]: WorkOrderSteps.WaitingParts,
  [WorkOrderStatus.Testing]: WorkOrderSteps.Testing,
  [WorkOrderStatus.Ready]: WorkOrderSteps.Ready,
}

/** Si el taller usa este estado. Los del esqueleto siempre son verdad. */
export function usaElEstado(estado: WorkOrderStatus, pasos: WorkOrderSteps): boolean {
  const bit = STEP_OF_STATUS[estado]
  return bit === undefined || (pasos & bit) !== 0
}

/** Cómo se cobra la mano de obra de una orden. Espejo de `Garaj.Domain.Enums.LaborMode`. */
export const LaborMode = {
  Catalog: 1,
  Manual: 2,
} as const
export type LaborMode = (typeof LaborMode)[keyof typeof LaborMode]

export const PaymentMethod = {
  Cash: 1,
  Card: 2,
  Transfer: 3,
  Other: 4,
} as const
export type PaymentMethod = (typeof PaymentMethod)[keyof typeof PaymentMethod]

export const PAYMENT_METHOD_LABEL: Record<PaymentMethod, string> = {
  [PaymentMethod.Cash]: 'Efectivo',
  [PaymentMethod.Card]: 'Tarjeta',
  [PaymentMethod.Transfer]: 'Transferencia',
  [PaymentMethod.Other]: 'Otro',
}

export const RevenueGrouping = {
  Day: 1,
  Week: 2,
  Month: 3,
} as const
export type RevenueGrouping = (typeof RevenueGrouping)[keyof typeof RevenueGrouping]

export const QuoteStatus = {
  Draft: 1,
  Sent: 2,
  Approved: 3,
  Rejected: 4,
  Expired: 5,
} as const
export type QuoteStatus = (typeof QuoteStatus)[keyof typeof QuoteStatus]

export const QUOTE_STATUS_LABEL: Record<QuoteStatus, string> = {
  [QuoteStatus.Draft]: 'Borrador',
  [QuoteStatus.Sent]: 'Enviada',
  [QuoteStatus.Approved]: 'Aprobada',
  [QuoteStatus.Rejected]: 'Rechazada',
  [QuoteStatus.Expired]: 'Vencida',
}

export const LineType = {
  Part: 1,
  Labor: 2,
  /** El vehículo mismo, en el taller que además vende. */
  Vehicle: 3,
} as const
export type LineType = (typeof LineType)[keyof typeof LineType]

export const LINE_TYPE_LABEL: Record<LineType, string> = {
  [LineType.Part]: 'Repuesto',
  [LineType.Labor]: 'Mano de obra',
  [LineType.Vehicle]: 'Vehículo',
}

export const StockMovementType = {
  In: 1,
  Out: 2,
  Adjustment: 3,
  TransferIn: 4,
  TransferOut: 5,
} as const
export type StockMovementType = (typeof StockMovementType)[keyof typeof StockMovementType]

export const STOCK_MOVEMENT_LABEL: Record<StockMovementType, string> = {
  [StockMovementType.In]: 'Entrada',
  [StockMovementType.Out]: 'Salida',
  [StockMovementType.Adjustment]: 'Ajuste',
  [StockMovementType.TransferIn]: 'Traslado recibido',
  [StockMovementType.TransferOut]: 'Traslado enviado',
}

export const MediaOwnerType = {
  ServiceRequest: 1,
  WorkOrder: 2,
  WorkOrderTask: 3,
  Quote: 4,
  /** El comprobante del gasto. Es lo que lo respalda. */
  Expense: 5,
  /** Cómo entró el vehículo o el equipo. Son las que salen en la ficha de recepción. */
  Reception: 6,
} as const
export type MediaOwnerType = (typeof MediaOwnerType)[keyof typeof MediaOwnerType]

/** Lo que dejó —o dejaría— la carga de un catálogo desde la plantilla de Excel. */
export interface ImportResult {
  /** Falso en la vista previa: nada se guardó todavía. */
  applied: boolean
  total: number
  created: number
  updated: number
  failed: number
  rows: ImportRow[]
}

export interface ImportRow {
  /** La fila del Excel, para que quien lo llenó la encuentre. */
  row: number
  key: string
  name: string
  /** `nuevo`, `actualiza` o `error`. */
  action: string
  error: string | null
  /** Qué columnas mueve la fila, cuando corrige algo que ya existe. */
  detail: string | null
}

/** El historial que el cliente abre desde el enlace que le manda el taller. */
export interface CustomerHistory {
  tenantName: string
  logoUrl: string | null
  tenantPhone: string | null
  customerName: string
  currency: string
  assets: HistoryAsset[]
}

export interface HistoryAsset {
  label: string
  identifier: string | null
  kind: AssetKind
  visits: HistoryVisit[]
}

export interface HistoryVisit {
  number: string
  openedAt: string
  closedAt: string | null
  description: string
  mileage: number | null
  steps: string[]
  /** Lo que se facturó por esa visita. Null mientras no se haya cobrado. */
  total: number | null
}

/** Columnas del tablero, en el orden en que avanza el trabajo. */
export const KANBAN_COLUMNS: WorkOrderStatus[] = [
  WorkOrderStatus.Received,
  WorkOrderStatus.Diagnosing,
  WorkOrderStatus.WaitingApproval,
  WorkOrderStatus.WaitingParts,
  WorkOrderStatus.InProgress,
  WorkOrderStatus.Testing,
  WorkOrderStatus.Ready,
]

export const WORK_ORDER_STATUS_LABEL: Record<WorkOrderStatus, string> = {
  [WorkOrderStatus.Received]: 'Recibida',
  [WorkOrderStatus.Diagnosing]: 'En diagnóstico',
  [WorkOrderStatus.WaitingApproval]: 'Esperando aprobación',
  [WorkOrderStatus.WaitingParts]: 'Esperando repuestos',
  [WorkOrderStatus.InProgress]: 'En proceso',
  [WorkOrderStatus.Testing]: 'En pruebas',
  [WorkOrderStatus.Ready]: 'Lista para entrega',
  [WorkOrderStatus.Delivered]: 'Entregada',
  [WorkOrderStatus.Cancelled]: 'Cancelada',
}

export const APPOINTMENT_SLOT_LABEL: Record<AppointmentSlot, string> = {
  [AppointmentSlot.Morning]: 'Por la mañana',
  [AppointmentSlot.Afternoon]: 'Por la tarde',
}

export const APPOINTMENT_STATUS_LABEL: Record<AppointmentStatus, string> = {
  [AppointmentStatus.Requested]: 'Por confirmar',
  [AppointmentStatus.Confirmed]: 'Confirmada',
  [AppointmentStatus.Attended]: 'Atendida',
  [AppointmentStatus.Rejected]: 'Rechazada',
  [AppointmentStatus.Cancelled]: 'Cancelada',
}

export const APPOINTMENT_SOURCE_LABEL: Record<AppointmentSource, string> = {
  [AppointmentSource.PublicLink]: 'Por el enlace',
  [AppointmentSource.CustomerApp]: 'Desde la app',
  [AppointmentSource.Workshop]: 'La anotó el taller',
}

export const SERVICE_REQUEST_STATUS_LABEL: Record<ServiceRequestStatus, string> = {
  [ServiceRequestStatus.Pending]: 'Pendiente',
  [ServiceRequestStatus.Quoted]: 'Cotizado',
  [ServiceRequestStatus.Approved]: 'Aprobado',
  [ServiceRequestStatus.Rejected]: 'Rechazado',
  [ServiceRequestStatus.Converted]: 'Convertido en orden',
}

export const VEHICLE_TYPE_LABEL: Record<VehicleType, string> = {
  [VehicleType.Car]: 'Vehículo',
  [VehicleType.Motorcycle]: 'Moto',
}

export interface Paged<T> {
  items: T[]
  total: number
  page: number
  pageSize: number
  totalPages: number
}

export interface Branch {
  id: string
  name: string
  code: string | null
  address: string | null
  city: string | null
  phone: string | null
  isActive: boolean
}

export interface User {
  id: string
  email: string
  fullName: string
  role: string
  isActive: boolean
  customerId: string | null
  branchIds: string[]
  lastLoginAt: string | null
  /** Cómo se le paga. Solo tiene sentido en técnicos. */
  payMode: TechnicianPayMode
  payAmount: number
  /** Lo que se le paga por cada moto que arma. Null: la tarifa del modelo. */
  assemblyFixedPay: number | null
}

/** Un abono, como lo ve el cliente en su estado de cuenta: sin quién lo recibió. */
export interface StatementPayment {
  paidAt: string
  method: PaymentMethod
  reference: string | null
  amount: number
}

export interface StatementSale {
  number: string
  workOrderNumber: string | null
  branchName: string
  saleDate: string
  dueDate: string | null
  isOverdue: boolean
  total: number
  amountPaid: number
  balance: number
  payments: StatementPayment[]
}

/** Lo que un cliente debe hoy, factura por factura. Solo las que tienen saldo. */
export interface CustomerStatement {
  customerId: string
  customerName: string
  tenantName: string
  tenantLogoUrl: string | null
  tenantPhone: string | null
  billingName: string | null
  taxId: string | null
  phone: string
  currency: string
  /** El corte: un estado de cuenta es de un momento, no de siempre. */
  asOf: string
  total: number
  overdue: number
  sales: StatementSale[]
}

export interface Customer {
  id: string
  fullName: string
  phone: string
  email: string | null
  documentId: string | null
  /** RTN, para la factura con CAI. Distinto de la identidad. */
  taxId: string | null
  /** A nombre de quién sale su factura, si no es a su propio nombre. */
  billingName: string | null
  address: string | null
  notes: string | null
  isActive: boolean
  vehicleCount: number
  /** Si el cliente puede entrar a la app, y con qué correo. */
  hasAppAccess: boolean
  appUserEmail: string | null
}

export interface Vehicle {
  id: string
  customerId: string
  customerName: string
  type: VehicleType
  brand: string
  model: string
  year: number | null
  plate: string | null
  vin: string | null
  color: string | null
  engineNumber: string | null
  /** El cilindraje como viene en la tarjeta: «150CC». */
  displacement: string | null
  mileage: number | null
  notes: string | null
  isActive: boolean
}

/** Lo que entró al taller, igual para la pantalla sea vehículo o equipo. */
export interface AssetRef {
  kind: AssetKind
  id: string
  /** "Honda CB125F" o "Dell Latitude 5490". */
  label: string
  /** La placa, o la serie —y si no hay serie, la etiqueta de bodega—. */
  identifier: string | null
  /** Qué es: "Laptop", "Aire acondicionado". Null en los vehículos. */
  category: string | null
}

export interface EquipmentType {
  id: string
  name: string
  icon: string | null
  isActive: boolean
}

export interface Equipment {
  id: string
  customerId: string
  customerName: string
  equipmentTypeId: string
  equipmentTypeName: string
  brand: string
  model: string
  serialNumber: string | null
  /** La etiqueta que le pone el taller a lo que llega sin serie legible. */
  tag: string | null
  color: string | null
  accessories: string | null
  /** Lo propio del tipo, como JSON. El servidor no lo interpreta. */
  attributes: string | null
  notes: string | null
  isActive: boolean
}

export interface ServiceRequest {
  id: string
  branchId: string
  branchName: string
  /** Null cuando el requerimiento es de un equipo: entonces lo que vale es `asset`. */
  vehicleId: string | null
  /** Con un equipo trae marca, modelo y serie, para la pantalla que no sabe de equipos. */
  vehicleLabel: string
  asset: AssetRef | null
  customerId: string
  customerName: string
  customerPhone: string
  description: string
  reportedSymptoms: string | null
  status: ServiceRequestStatus
  preferredDate: string | null
  mileage: number | null
  rejectionReason: string | null
  workOrderId: string | null
  workOrderNumber: string | null
  createdAt: string
}

/** Una cita, como la ve el taller. `day` es `YYYY-MM-DD`: una cita es un día, no un instante. */
export interface Appointment {
  id: string
  branchId: string
  branchName: string
  customerId: string | null
  vehicleId: string | null
  contactName: string
  contactPhone: string
  /** El vehículo del padrón cuando lo hay, y si no lo que la persona dijo por el enlace. */
  vehicleLabel: string
  reason: string
  day: string
  slot: AppointmentSlot
  status: AppointmentStatus
  source: AppointmentSource
  responseNote: string | null
  workOrderId: string | null
  workOrderNumber: string | null
  publicToken: string
  createdAt: string
}

/** El taller en el enlace público de citas. */
export interface BookingPage {
  tenantName: string
  hasLogo: boolean
  enabled: boolean
  branches: { id: string; name: string; address: string | null; phone: string | null }[]
  /** Hasta qué día se puede agendar (`YYYY-MM-DD`). */
  lastDay: string
}

/** La cita como la ve su dueño desde el enlace, sin nada del taller por dentro. */
export interface PublicAppointment {
  token: string
  tenantName: string
  branchName: string
  branchAddress: string | null
  branchPhone: string | null
  contactName: string
  vehicleLabel: string
  reason: string
  day: string
  slot: AppointmentSlot
  status: AppointmentStatus
  responseNote: string | null
}

export interface WorkOrderListItem {
  id: string
  number: string
  branchId: string
  branchName: string
  status: WorkOrderStatus
  vehicleId: string | null
  vehicleLabel: string
  asset: AssetRef | null
  vehicleType: VehicleType
  plate: string | null
  customerId: string
  customerName: string
  customerPhone: string
  assignedTechnicianId: string | null
  assignedTechnicianName: string | null
  description: string
  openedAt: string
  promisedAt: string | null
  taskCount: number
  tasksDone: number
  /** Cuándo se le avisó al cliente que estaba listo. De ahí se cuentan los días sin retirar. */
  readyNotifiedAt: string | null
}

export interface WorkOrderTask {
  id: string
  title: string
  description: string | null
  sequence: number
  isDone: boolean
  assignedTechnicianId: string | null
  assignedTechnicianName: string | null
  /** El servicio del catálogo que le pone precio al paso. Sin él, el paso no se cobra. */
  laborServiceId: string | null
  laborServiceName: string | null
  laborPrice: number | null
  estimatedHours: number | null
  actualHours: number | null
  technicianNotes: string | null
  startedAt: string | null
  completedAt: string | null
  /** El precio escrito a mano del paso, cuando no sale del catálogo. */
  manualLaborPrice: number | null
}

export interface WorkOrderStatusEntry {
  fromStatus: WorkOrderStatus | null
  toStatus: WorkOrderStatus
  changedAt: string
  changedByName: string
  note: string | null
  isVisibleToCustomer: boolean
}

export interface Part {
  id: string
  sku: string
  name: string
  description: string | null
  brand: string | null
  category: string | null
  unit: string
  costPrice: number
  salePrice: number
  isActive: boolean
  /** Suma de existencias en las sucursales que el usuario puede ver. */
  totalQuantity: number
  /** A qué vehículos les sirve. Vacío mientras nadie lo llene. */
  applications: PartApplication[]
}

/** A qué vehículo le sirve un repuesto. Todo es opcional menos la marca. */
export interface PartApplication {
  brand: string
  /** Sin modelo, aplica a toda la marca. */
  model: string | null
  /** Sin años, aplica a todos los años de ese modelo. */
  yearFrom: number | null
  yearTo: number | null
  /** «1.8», «diésel»: solo cuando el motor cambia el repuesto. */
  engine: string | null
}

export interface StockItem {
  partId: string
  sku: string
  partName: string
  brand: string | null
  category: string | null
  unit: string
  branchId: string
  branchName: string
  quantity: number
  minQuantity: number
  location: string | null
  costPrice: number
  salePrice: number
  isBelowMinimum: boolean
  /** A qué vehículos les sirve. Vacío mientras nadie lo llene. */
  applications: PartApplication[]
}

export interface StockMovement {
  id: string
  partId: string
  sku: string
  partName: string
  branchId: string
  branchName: string
  type: StockMovementType
  quantity: number
  /** Con signo: lo que sumó o restó al saldo. */
  signedQuantity: number
  unitCost: number | null
  resultingQuantity: number
  reference: string | null
  notes: string | null
  workOrderNumber: string | null
  counterpartBranchName: string | null
  movedAt: string
  movedByName: string
}

export interface WorkOrderPart {
  id: string
  /** Null en un repuesto cargado a mano: ese no está en el catálogo. */
  partId: string | null
  /** Vacío en uno cargado a mano, que no tiene código. */
  sku: string
  partName: string
  unit: string
  quantity: number
  unitPrice: number
  /** Llega en cero para el Cliente: el costo del taller no es asunto suyo. */
  unitCost: number
  total: number
  workOrderTaskId: string | null
  taskTitle: string | null
  /** Comprado en una casa de repuestos: se le cobra al cliente pero no va en la factura. */
  boughtOutside: boolean
  /** En cuál casa se compró, si se anotó. */
  supplierName: string | null
  /**
   * Está puesto en la orden y cuenta en la cotización, pero todavía no salió de bodega. El
   * descuento corre al confirmarlo.
   */
  porConfirmar: boolean
  /** Existencia de hoy en la bodega de la sucursal. Solo llega en los que están por confirmar. */
  available: number | null
}

export interface LaborService {
  id: string
  code: string
  name: string
  description: string | null
  category: string | null
  standardHours: number
  hourlyRate: number
  isFixedPrice: boolean
  fixedPrice: number
  isActive: boolean
  /** Lo que se cobra por una unidad, ya resuelto por el backend. */
  price: number
}

/**
 * Un trabajo que el taller repite, guardado con sus pasos y sus repuestos.
 *
 * Los totales vienen **a precios de hoy**: la plantilla guarda referencias al catálogo, no
 * importes, así que subir mañana el precio de un repuesto no la deja mintiendo.
 */
export interface JobTemplate {
  id: string
  name: string
  description: string | null
  isActive: boolean
  usageCount: number
  lastUsedAt: string | null
  tasks: JobTemplateTask[]
  parts: JobTemplatePart[]
  laborTotal: number
  partsTotal: number
  total: number
}

export interface JobTemplateTask {
  id: string
  title: string
  description: string | null
  sequence: number
  laborServiceId: string | null
  laborServiceName: string | null
  estimatedHours: number | null
  price: number | null
  /** Precio escrito a mano, para el paso que no sale del catálogo. */
  manualLaborPrice: number | null
}

export interface JobTemplatePart {
  id: string
  partId: string | null
  sku: string
  partName: string
  unit: string
  quantity: number
  unitPrice: number
  total: number
}

/**
 * Lo que dejó aplicar la plantilla: los pasos ya creados y los repuestos **propuestos**.
 * No se cargan solos porque cargarlos descuenta bodega, y al aplicarla el trabajo todavía no
 * se ha hecho.
 */
export interface ApplyJobTemplateResult {
  templateName: string
  tasks: WorkOrderTask[]
  suggestedParts: SuggestedPart[]
}

/**
 * Lo que el asistente propone a partir del diagnóstico. Es un borrador: nada de esto está en
 * la orden hasta que alguien lo acepta.
 */
export interface WorkStepsProposal {
  id: string | null
  /**
   * En false no hay error que enseñar: es que el taller no tiene el asistente, que se acabaron
   * las consultas del día, o que falta el diagnóstico. El porqué viene en `message`.
   */
  available: boolean
  message: string | null
  tasks: ProposedTask[]
  parts: ProposedPart[]
  /** Lo que el asistente quiso aclarar: qué falta averiguar, qué repuesto no estaba. */
  note: string | null
  creditsLeftToday: number
  /**
   * Lo que el trabajo lleva y el taller no tiene en catálogo. Va aparte de `parts` para que
   * nadie los confunda con existencia: estos hay que comprarlos o darlos de alta.
   */
  missing: MissingPart[] | null
}

/** Una consulta del técnico sobre la orden. */
export interface ConversationListItem {
  id: string
  title: string
  isClosed: boolean
  /** Cuántas preguntas lleva. Se cierra a las seis. */
  turns: number
  createdAt: string
}

export interface Conversation {
  /** Null cuando no llegó a abrirse: entonces manda `message`. */
  id: string | null
  title: string | null
  isClosed: boolean
  turns: ConversationTurn[]
  /** Por qué no se pudo preguntar. Nunca un error. */
  message: string | null
  /** Una consulta vale 5 créditos, así que el que pregunta tiene que poder decidir. */
  creditsLeftToday: number
}

export interface ConversationTurn {
  fromUser: boolean
  content: string
  at: string
}

/** Una lectura del negocio guardada. `kind`: 1 semana, 2 mes. */
export interface BusinessReadingListItem {
  id: string
  kind: 1 | 2
  periodFrom: string
  periodTo: string
  createdAt: string
}

export interface BusinessReading {
  /** Null cuando no hubo lectura: entonces manda `message`. */
  id: string | null
  kind: 1 | 2
  periodFrom: string
  periodTo: string
  /** Markdown sencillo: `##`, `-` y `**`. Lo pinta el panel; nadie lo edita. */
  content: string | null
  /** Por qué no hay lectura. Sin volumen no se genera, y decirlo es parte de la respuesta. */
  message: string | null
  createdAt: string | null
}

export interface MissingPart {
  /** Con el nombre con el que se pide en una casa de repuestos. */
  name: string
  quantity: number
  forTask: string
}

/**
 * Lo que el taller ha cobrado por este mismo trabajo. Lo calcula el servidor con las órdenes
 * que ya entregó: no es un precio que la IA se saque de la manga.
 */
export interface TaskHistory {
  times: number
  priceFrom: number | null
  priceTo: number | null
  typicalHours: number | null
}

export interface ProposedTask {
  title: string
  description: string | null
  /** El servicio del catálogo con el que se cobra. Null es correcto y pasa seguido. */
  laborServiceId: string | null
  laborServiceName: string | null
  hours: number
  /** Null cuando el taller nunca lo ha hecho, o cuando el paso no salió del catálogo. */
  history: TaskHistory | null
}

export interface ProposedPart {
  partId: string
  sku: string
  name: string
  unit: string
  quantity: number
  /** Existencia en la bodega de la sucursal de la orden. */
  available: number
  /** Para qué paso es, con las palabras del asistente. */
  forTask: string
}

export interface AcceptWorkStepsResult {
  tasks: WorkOrderTask[]
  suggestedParts: SuggestedPart[]
}

export interface SuggestedPart {
  partId: string | null
  sku: string
  partName: string
  unit: string
  quantity: number
  unitPrice: number
  /** Existencia en la bodega de la sucursal de la orden. */
  available: number
  description: string | null
}

export interface QuoteLine {
  id: string
  lineType: LineType
  partId: string | null
  laborServiceId: string | null
  description: string
  sequence: number
  quantity: number
  unitPrice: number
  discount: number
  total: number
  /** Se compra en una casa de repuestos: cuenta en el total, pero el taller no lo factura. */
  boughtOutside: boolean
  supplierName: string | null
}

export interface QuoteListItem {
  id: string
  number: string
  status: QuoteStatus
  branchId: string
  branchName: string
  customerId: string
  customerName: string
  customerPhone: string
  vehicleLabel: string | null
  workOrderId: string | null
  workOrderNumber: string | null
  total: number
  validUntil: string | null
  sentAt: string | null
  respondedAt: string | null
  createdAt: string
  isExpired: boolean
  /** La venta en que se cobró, si se convirtió en venta de mostrador. */
  saleId: string | null
  saleNumber: string | null
}

export interface QuoteDetail extends Omit<QuoteListItem, 'vehicleLabel'> {
  vehicleId: string | null
  vehicleLabel: string | null
  plate: string | null
  serviceRequestId: string | null
  notes: string | null
  /** La falla reportada: lo que se cotiza, y después la descripción de la orden. */
  reason: string | null
  /** Si ya terminó en una orden o en una venta. Se deduce, no es un estado. */
  isConverted: boolean
  subtotal: number
  discountTotal: number
  taxRate: number
  taxTotal: number
  /** Si los precios llevaban el ISV adentro cuando se armó. */
  pricesIncludedTax: boolean
  currency: string
  customerResponseNote: string | null
  isEditable: boolean
  /** Link que se comparte por WhatsApp. Null mientras sea un borrador. */
  publicUrl: string | null
  lines: QuoteLine[]
}

export interface SaveQuoteLine {
  lineType: LineType
  partId?: string | null
  laborServiceId?: string | null
  /** Si va vacío se toma el del catálogo. Se congela en la línea. */
  description?: string
  quantity: number
  unitPrice?: number
  discount?: number
  /** Solo en repuestos sin catálogo: se compra en una casa de repuestos. */
  boughtOutside?: boolean
  supplierName?: string
  /**
   * Que el precio escrito aquí quede también en el catálogo —el repuesto o el servicio de mano
   * de obra del que salió la línea—. Solo lo puede hacer el Dueño.
   */
  updateCatalog?: boolean
}

export interface WhatsAppLink {
  url: string
  phone: string
  message: string
}

/** Lo que ve el cliente en `/q/:token`, sin login y sin ids internos. */
export interface PublicQuote {
  number: string
  status: QuoteStatus
  tenantName: string
  /** Ruta del logo bajo el token de la cotización, relativa a la base de la API. */
  tenantLogoUrl: string | null
  tenantPhone: string | null
  branchName: string
  customerName: string
  vehicleLabel: string | null
  plate: string | null
  notes: string | null
  subtotal: number
  discountTotal: number
  taxRate: number
  taxTotal: number
  /** Si los precios llevaban el ISV adentro cuando se armó. */
  pricesIncludedTax: boolean
  total: number
  currency: string
  validUntil: string | null
  respondedAt: string | null
  isExpired: boolean
  canRespond: boolean
  lines: {
    lineType: LineType
    description: string
    quantity: number
    unitPrice: number
    discount: number
    total: number
    /** Repuesto que el taller compra afuera: no va en su factura, el cliente lo paga aparte. */
    seCompraAfuera: boolean
    /** La casa de repuestos, cuando el taller la anotó. */
    casaDeRepuestos: string | null
  }[]
  /** Las fotos del daño que el taller adjuntó al presupuesto. */
  photos: {
    url: string
    thumbnailUrl: string
    caption: string | null
  }[]
  /** Los informes adjuntos —el del escáner—. No se miran: se descargan. */
  documents: {
    url: string
    fileName: string
    sizeBytes: number
    caption: string | null
  }[]
  /**
   * El token del seguimiento, cuando la cotización ya se convirtió en orden. Con esto el
   * cliente sigue con el mismo enlace: ve avanzar su vehículo y descarga la factura al final.
   */
  trackingToken: string | null
  /** Vehículo o equipo: la página lo llama por su nombre. */
  kind: AssetKind
}

/**
 * Un vehículo al que le toca servicio, según lo que el taller recomendó al entregarlo.
 *
 * Lo que dispara el recordatorio es la fecha. El kilometraje se muestra como contexto: hasta
 * que el vehículo no vuelve, el taller no sabe cuánto ha rodado.
 */
export interface ServiceReminder {
  workOrderId: string
  orderNumber: string
  customerId: string
  customerName: string
  customerPhone: string
  vehicleId: string
  vehicleLabel: string
  plate: string | null
  branchName: string
  /** Qué se le hizo la última vez. Da de qué hablar al llamarlo. */
  lastService: string
  closedAt: string | null
  nextServiceAt: string
  /** Días hasta que toque. Negativo si ya pasó. */
  daysUntil: number
  nextServiceMileage: number | null
  lastMileage: number | null
  remindedAt: string | null
}

/** Cuál de los tres mensajes se le arma al cliente. Espejo de `OrderMessageKind`. */
export type OrderMessageKind = 'received' | 'ready' | 'invoice'

/**
 * Lo que ve el cliente en `/o/:token`: en qué va su vehículo. Sin ids, sin costo del taller y
 * solo con las fotos que el taller marcó como visibles para él.
 */
export interface OrderTracking {
  number: string
  tenantName: string
  /** Ruta del logo bajo el token de la orden, relativa a la base de la API. */
  tenantLogoUrl: string | null
  tenantPhone: string | null
  branchName: string
  customerName: string
  vehicleLabel: string
  plate: string | null
  status: WorkOrderStatus
  statusLabel: string
  description: string
  openedAt: string
  promisedAt: string | null
  closedAt: string | null
  currency: string
  steps: { title: string; isDone: boolean; completedAt: string | null }[]
  timeline: {
    status: WorkOrderStatus
    statusLabel: string
    changedAt: string
    note: string | null
  }[]
  photos: {
    url: string
    thumbnailUrl: string
    caption: string | null
    takenAt: string
    stepTitle: string | null
  }[]
  /** La factura, cuando ya se cerró. Null mientras el vehículo está en el taller. */
  invoice: {
    number: string
    total: number
    paid: number
    balance: number
    dueDate: string | null
  } | null
  /** Vehículo o equipo: la página lo llama por su nombre. */
  kind: AssetKind
}

export interface SaleLine {
  id: string
  lineType: LineType
  partId: string | null
  laborServiceId: string | null
  description: string
  sequence: number
  quantity: number
  unitPrice: number
  /** Llega en cero para el Cliente: el costo del taller no es asunto suyo. */
  unitCost: number
  discount: number
  total: number
}

export interface SaleListItem {
  id: string
  number: string
  branchId: string
  branchName: string
  customerId: string | null
  customerName: string | null
  workOrderId: string | null
  workOrderNumber: string | null
  saleDate: string
  paymentMethod: PaymentMethod
  total: number
  amountPaid: number
  /** Lo que falta por cobrar. Cero en una venta de contado. */
  balance: number
  dueDate: string | null
  isOverdue: boolean
  isVoided: boolean
  /** Hasta cuándo vale la garantía del trabajo. Null es sin garantía. */
  warrantyUntil: string | null
  /** De qué vehículo fue. Con él, la venta puede llevar carta. */
  vehicleId: string | null
}

export interface SalePayment {
  id: string
  amount: number
  method: PaymentMethod
  paidAt: string
  reference: string | null
  notes: string | null
  registeredByName: string | null
}

export interface SaleDetail extends SaleListItem {
  customerPhone: string | null
  vehicleId: string | null
  vehicleLabel: string | null
  /** Garantía del trabajo. Null es sin garantía. */
  warrantyDays: number | null
  warrantyUntil: string | null
  subtotal: number
  discountTotal: number
  taxRate: number
  taxTotal: number
  /** Si los precios llevaban el ISV adentro cuando se armó. */
  pricesIncludedTax: boolean
  costTotal: number
  margin: number
  currency: string
  notes: string | null
  voidReason: string | null
  /** Régimen de facturación: null en la venta sin CAI, que es comprobante de entrega. */
  fiscalNumber: string | null
  fiscalCai: string | null
  fiscalRangeText: string | null
  fiscalIssueDeadline: string | null
  customerTaxId: string | null
  lines: SaleLine[]
  payments: SalePayment[]
}

/** Rango de facturación autorizado por el SAR para una sucursal. */
export interface FiscalRange {
  id: string
  branchId: string
  branchName: string
  cai: string
  establishmentCode: string
  pointOfSaleCode: string
  documentType: string
  rangeStart: number
  rangeEnd: number
  nextNumber: number
  remaining: number
  rangeText: string
  nextFiscalNumber: string
  issueDeadline: string
  isActive: boolean
  isExpired: boolean
  isExhausted: boolean
}

export interface RevenuePoint {
  periodStart: string
  /** Ya formateado por el backend: "08/08", "sem. 32", "ago 2026". */
  periodLabel: string
  partsRevenue: number
  laborRevenue: number
  total: number
  cost: number
  margin: number
  saleCount: number
  /** Lo facturado por armar motos en ese periodo. Es la tercera barra de la gráfica. */
  assemblyRevenue: number
}

export interface RevenueReport {
  from: string
  to: string
  groupBy: RevenueGrouping
  currency: string
  partsRevenue: number
  laborRevenue: number
  total: number
  cost: number
  margin: number
  marginPercent: number
  saleCount: number
  /** Repuestos vendidos en mostrador, sin pasar por una orden de trabajo. */
  counterPartsRevenue: number
  counterSaleCount: number
  /** Lo facturado por armar motos en el rango. Ya está dentro de `total`. */
  assemblyRevenue: number
  assemblySettlementCount: number
  points: RevenuePoint[]
  branches: {
    branchId: string
    branchName: string
    partsRevenue: number
    laborRevenue: number
    total: number
    saleCount: number
  }[]
  /**
   * Reparto por técnico responsable de la orden. `technicianId` es null en lo vendido en
   * mostrador, que no pasó por nadie.
   */
  technicians: {
    technicianId: string | null
    technicianName: string
    partsRevenue: number
    laborRevenue: number
    total: number
    cost: number
    margin: number
    saleCount: number
  }[]
  topParts: {
    partId: string
    sku: string
    name: string
    quantity: number
    revenue: number
    margin: number
  }[]
}

/**
 * Lo **cobrado** en un día, que no es lo facturado: una venta a crédito suma en los ingresos
 * el día que se emite y aquí el día que el cliente paga.
 */
export interface CashClose {
  day: string
  dayLabel: string
  branchId: string | null
  branchName: string | null
  currency: string
  total: number
  paymentCount: number
  byMethod: { method: PaymentMethod; total: number; count: number }[]
  byReceiver: { receiverName: string; total: number; count: number }[]
  payments: {
    paidAt: string
    saleNumber: string
    customerName: string | null
    branchName: string
    method: PaymentMethod
    reference: string | null
    receiverName: string
    amount: number
  }[]
  /** Abonos que quedaron fuera porque su venta está anulada. Se informan, no se esconden. */
  voidedCount: number
  voidedAmount: number
}

export interface Dashboard {
  currency: string
  revenueToday: number
  revenueWeek: number
  revenueMonth: number
  marginMonth: number
  openWorkOrders: number
  pendingRequests: number
  lateWorkOrders: number
  quotesAwaitingResponse: number
  partsBelowMinimum: number
  /** Citas que esperan respuesta del taller, y las apartadas para hoy. */
  appointmentsToConfirm: number
  appointmentsToday: number
  /** Facturado y no cobrado, y cuánto de eso ya venció. */
  receivables: number
  overdueReceivables: number
  workOrdersByStatus: { status: WorkOrderStatus; count: number }[]
  lastDays: RevenuePoint[]
}

export interface MediaAttachment {
  id: string
  ownerType: MediaOwnerType
  ownerId: string
  /** URL prefirmada temporal: caduca, así que no se guarda ni se comparte. */
  url: string
  thumbnailUrl: string
  contentType: string
  sizeBytes: number
  /** Cómo se llamaba el archivo al llegar. Es el nombre de lo que no tiene miniatura. */
  fileName: string | null
  caption: string | null
  uploadedByUserId: string
  uploadedByName: string
  takenAt: string
  uploadedAt: string
  isVisibleToCustomer: boolean
  taskTitle: string | null
}

/** Una foto de la orden, ofrecida para traerla a la cotización. */
export interface QuotePhotoCandidate {
  photo: MediaAttachment
  /** Ya está en la cotización. Se dice y no se esconde, para que la galería se vea completa. */
  alreadyCopied: boolean
}

export interface PresignedUpload {
  attachmentId: string
  uploadUrl: string
  key: string
  headers: Record<string, string>
  expiresAt: string
}

export interface WorkOrderDetail {
  id: string
  number: string
  branchId: string
  branchName: string
  status: WorkOrderStatus
  allowedNextStatuses: WorkOrderStatus[]
  vehicleId: string | null
  vehicleLabel: string
  asset: AssetRef | null
  vehicleType: VehicleType
  plate: string | null
  /** VIN o número de serie del chasis. En la moto sin placa es el único identificador. */
  vin: string | null
  vehicleMileage: number | null
  customerId: string
  customerName: string
  customerPhone: string
  assignedTechnicianId: string | null
  assignedTechnicianName: string | null
  description: string
  diagnosis: string | null
  mileageIn: number | null
  openedAt: string
  promisedAt: string | null
  closedAt: string | null
  /** Cuándo se le avisó al cliente que estaba listo. De ahí salen los días sin retirar. */
  readyNotifiedAt: string | null
  serviceRequestId: string | null
  tasks: WorkOrderTask[]
  timeline: WorkOrderStatusEntry[]
  parts: WorkOrderPart[]
  partsTotal: number
  /** La mano de obra que se cobraría hoy: la suma de los pasos, o el total escrito a mano. */
  laborTotal: number
  laborMode: LaborMode
  /** El total escrito a mano. Solo cuenta en modo manual. */
  manualLaborTotal: number | null
  /** El reclamo que originó la orden. Null en una orden normal. */
  claimId: string | null
  claimNumber: string | null
  /**
   * Si la cubre la garantía. Null mientras no se decide: se decide con el diagnóstico hecho.
   * True la paga el taller y no se factura.
   */
  warrantyCovered: boolean | null
  /** Si el trabajo original estaba en garantía el día del reclamo. Viene congelado. */
  claimWasUnderWarranty: boolean | null
  /** Si el reclamo sigue abierto. Con la orden entregada, la pantalla ofrece cerrarlo. */
  claimIsOpen: boolean | null
  /** El cronómetro de la orden. Null para el cliente, que no lo ve. */
  time: WorkOrderTime | null
}

export const NotificationType = {
  ServiceRequestCreated: 1,
  WorkOrderAssigned: 2,
  WorkOrderStatusChanged: 3,
  QuoteSent: 4,
  QuoteAnswered: 5,
  AppointmentRequested: 6,
  AppointmentAnswered: 7,
  ServiceReminderDue: 8,
  WorkOrderStalled: 9,
  AppointmentTomorrow: 10,
  PaymentOverdue: 11,
  TimeOverBudget: 12,
  DiagnosisReady: 13,
  WorkOrderChanged: 14,
} as const
export type NotificationType = (typeof NotificationType)[keyof typeof NotificationType]

export const NOTIFICATION_ICON: Record<NotificationType, string> = {
  [NotificationType.ServiceRequestCreated]: '📥',
  [NotificationType.WorkOrderAssigned]: '🔧',
  [NotificationType.WorkOrderStatusChanged]: '🚗',
  [NotificationType.QuoteSent]: '📄',
  [NotificationType.QuoteAnswered]: '✅',
  [NotificationType.AppointmentRequested]: '📅',
  [NotificationType.AppointmentAnswered]: '📅',
  [NotificationType.ServiceReminderDue]: '🛢️',
  [NotificationType.WorkOrderStalled]: '⏳',
  [NotificationType.AppointmentTomorrow]: '📅',
  [NotificationType.PaymentOverdue]: '💸',
  [NotificationType.TimeOverBudget]: '⏱️',
  [NotificationType.DiagnosisReady]: '🔎',
  [NotificationType.WorkOrderChanged]: '✏️',
}

export interface Notification {
  id: string
  type: NotificationType
  title: string
  body: string
  workOrderId: string | null
  quoteId: string | null
  serviceRequestId: string | null
  appointmentId: string | null
  isRead: boolean
  createdAt: string
}

/**
 * La ficha del taller. Estos datos se imprimen en la cotización y en la factura que recibe
 * el cliente final, así que el Dueño los corrige desde la pantalla «Taller».
 */
export interface TenantSettings {
  id: string
  name: string
  legalName: string | null
  taxId: string | null
  phone: string | null
  email: string | null
  /** Dirección de la casa matriz. La factura fiscal la pide aparte de la de la sucursal. */
  address: string | null
  currency: string
  /** Si el taller repara vehículos o equipos. */
  worksWith: WorkshopKind
  defaultTaxRate: number
  /** Si los precios del catálogo ya llevan el ISV adentro. */
  pricesIncludeTax: boolean
  defaultPhoneCountryCode: string
  /** Días de garantía que lleva un trabajo por defecto. Cero es sin garantía. */
  defaultWarrantyDays: number
  /** Si el técnico ve precios de repuestos, de mano de obra y los totales de la orden. */
  techniciansSeePrices: boolean
  /** Si el taller cobra bodegaje por el vehículo que nadie retira. */
  chargesStorage: boolean
  /** Días de gracia desde el aviso de que está listo. Dentro de ellos no se cobra. */
  storageFreeDays: number
  storageDailyRate: number
  /** Token del enlace público de citas, y si está recibiendo solicitudes. */
  bookingToken: string
  bookingEnabled: boolean
  /** El enlace ya armado por la API. Null si al servidor le falta `PublicBaseUrl`. */
  bookingUrl: string | null
  /** Ruta relativa a la base de la API, o null. Se abre con `apiUrl()`. */
  logoUrl: string | null
  /** Si el taller tiene el asistente. Lo enciende la plataforma, no el taller. */
  assistantEnabled: boolean
  assistantCreditsPerMonth: number
  assistantCreditsPerDay: number
  /** Los pasos opcionales que usa el taller, como máscara. `All` es el flujo completo. */
  workOrderSteps: WorkOrderSteps
  /** Cuántas sucursales activas puede tener. Null es sin tope. Solo lectura. */
  branchLimit: number | null
}

/**
 * Un taller visto desde nuestro lado, el de GarajApp: no lo que hace, sino cómo va con la
 * mensualidad. Solo lo recibe el perfil Plataforma.
 */
/**
 * Cómo está usando GarajApp un taller. Contesta tres cosas antes de llamar a nadie: si
 * entran, si trabajan adentro, y qué partes no tocan.
 */
/** Un servicio que cobramos: GarajApp, StockRuta, Profeapp y los que vengan. */
export interface PlatformProduct {
  id: string
  name: string
  isActive: boolean
  /** Las cuatro últimas de su llave. Null si no tiene llave todavía. */
  apiKeyHint: string | null
  apiKeyIssuedOn: string | null
  invoiceCount: number
  /** Factura desde esta misma consola y por eso no lleva llave: es el caso de GarajApp. */
  billsFromConsole: boolean
}

/** Una fila de la lista de documentos emitidos. */
export interface InvoiceListItem {
  id: string
  number: string
  issuedOn: string
  productName: string | null
  customerName: string
  customerTaxId: string | null
  total: number
  currency: string
  isFiscal: boolean
  isVoided: boolean
}

/** Una línea del libro de ventas. */
export interface SalesBookRow {
  issuedOn: string
  number: string
  cai: string | null
  productName: string | null
  customerName: string
  customerTaxId: string | null
  /** Gravado: el total menos el ISV, en los documentos con impuesto. */
  taxable: number
  /** Exento: el total de los documentos que salieron sin impuesto. */
  exempt: number
  tax: number
  total: number
  isVoided: boolean
  voidReason: string | null
}

/** El libro de ventas del mes: lo que se le entrega al contador. */
export interface SalesBook {
  from: string
  to: string
  rows: SalesBookRow[]
  /** Números del rango que se tomaron y no llegaron a documento. */
  missingNumbers: string[]
  taxable: number
  exempt: number
  tax: number
  total: number
  count: number
  voidedCount: number
  currency: string
}

/**
 * Lo que entró por un servicio en un mes. `fiscal` separa la factura con CAI del comprobante:
 * las dos son venta, pero solo la primera va al libro del SAR.
 */
export interface IncomeRow {
  month: number
  productId: string | null
  productName: string
  /** El cliente, como quedó escrito en el documento. Con el servicio arma la procedencia. */
  customerName: string
  fiscal: boolean
  /** Sin ISV. Es lo que de verdad entra: el impuesto se cobra y se entrega. */
  net: number
  tax: number
  total: number
  count: number
}

export interface Income {
  year: number
  rows: IncomeRow[]
}

/** Lo que de verdad entró en un mes por mensualidades: pagos registrados y no anulados. */
export interface Collected {
  year: number
  month: number
  total: number
  count: number
}

export interface PlatformUsage {
  id: string
  name: string
  isActive: boolean
  plan: SubscriptionPlan
  activeUsers: number
  /** Los que dio de baja. Junto a las órdenes dice si reacomodó o si se está apagando. */
  inactiveUsers: number
  technicianCount: number
  usersSignedIn: number
  lastLoginAt: string | null
  workOrders: number
  workOrdersEver: number
  lastWorkOrderAt: string | null
  sales: number
  billed: number
  quotes: number
  photos: number
  scans: number
  assistantCalls: number
  appointments: number
  motorcycles: number
  /** Para llamarlo: esta pantalla termina en una llamada. */
  phone: string | null
}

export interface PlatformTenant {
  id: string
  name: string
  legalName: string | null
  phone: string | null
  email: string | null
  planName: string | null
  monthlyFee: number
  currency: string
  paidThrough: string | null
  graceDays: number
  unblockedThrough: string | null
  unblockNote: string | null
  isActive: boolean
  state: SubscriptionState
  daysLeft: number | null
  readOnlyOn: string | null
  lastPaymentOn: string | null
  branchCount: number
  /** Técnicos activos. Es lo que el plan limita: el Dueño y los Encargados no cuentan. */
  technicianCount: number
  /** Qué plan contrató. De él salieron los topes de abajo, que después se ajustan aparte. */
  plan: SubscriptionPlan
  /** Tope de técnicos activos. Null es sin tope: el plan Pro y los talleres de antes. */
  technicianLimit: number | null
  /** Tope de sucursales activas. Null es sin tope. La cuota del Básico es por una. */
  branchLimit: number | null
  /** Si tiene el módulo de diagnóstico con escáner. */
  diagnosticsEnabled: boolean
  /** Si tiene el asistente. Es otro interruptor: el de arriba es el del escáner. */
  assistantEnabled: boolean
  assistantCreditsPerMonth: number
  assistantCreditsPerDay: number
  /** Tope de gasto en lempiras al mes. Este número no lo ve el taller. */
  assistantMonthlyCapHnl: number
  /** Lo que lleva gastado este mes. Es contra esto que se revisa el tope. */
  assistantSpentHnl: number
  createdAt: string
  /** Con qué trabaja el taller. Lo decidimos nosotros al darlo de alta. */
  worksWith: WorkshopKind
  /** Su RTN: es lo que lleva impreso la factura que le emitimos. */
  taxId: string | null
  address: string | null
  /** El armado de motos. No sale de ningún plan: es un módulo de contrato. */
  assemblyEnabled: boolean
  /** Si vende vehículos: entonces puede imprimir la carta de venta. Igual, por contrato. */
  vehicleSalesEnabled: boolean
}

/**
 * El plan contratado. `Legacy` son los talleres de antes de que existieran los planes: todo
 * incluido y sin topes, porque es lo que se les ofreció.
 */
export const SubscriptionPlan = {
  Legacy: 0,
  Basic: 1,
  Pro: 2,
} as const
export type SubscriptionPlan = (typeof SubscriptionPlan)[keyof typeof SubscriptionPlan]

export const PLAN_LABEL: Record<SubscriptionPlan, string> = {
  [SubscriptionPlan.Legacy]: 'Heredado',
  [SubscriptionPlan.Basic]: 'Básico',
  [SubscriptionPlan.Pro]: 'Pro',
}

/**
 * Con qué nace cada plan. Los mismos números que `Planes` en el backend, que es quien manda:
 * esto solo sirve para proponerlos en la pantalla al elegir el plan.
 */
export const PLAN_DEFAULTS: Record<SubscriptionPlan, { fee: number; technicians: number | null; diagnostics: boolean }> = {
  [SubscriptionPlan.Legacy]: { fee: 0, technicians: null, diagnostics: false },
  [SubscriptionPlan.Basic]: { fee: 850, technicians: 3, diagnostics: false },
  [SubscriptionPlan.Pro]: { fee: 1250, technicians: null, diagnostics: true },
}

export interface PlatformTenantDetail {
  tenant: PlatformTenant
  payments: SubscriptionPayment[]
}

export interface SubscriptionPayment {
  id: string
  paidOn: string
  amount: number
  currency: string
  method: string | null
  reference: string | null
  /** A qué fecha quedó corrida la suscripción con este pago. */
  coversThrough: string
  note: string | null
  createdAt: string
  /** El documento que dejó este pago, o null si se registró sin emitir. */
  invoiceId: string | null
  invoiceNumber: string | null
  invoiceIsFiscal: boolean
  invoiceIsVoided: boolean
  /** Registrado por error: no cuenta, pero queda escrito con su motivo. */
  isVoided: boolean
  voidReason: string | null
  /** Meses regalados: no entró dinero y no hay documento que emitir. */
  isCourtesy: boolean
}

/** Nuestros datos de emisor: lo que sale en el documento que recibe el taller. */
export interface PlatformSettings {
  name: string
  legalName: string | null
  taxId: string | null
  phone: string | null
  email: string | null
  address: string | null
  defaultTaxRate: number
  /** Falso —como cobramos— significa que el ISV se le suma a la mensualidad. */
  pricesIncludeTax: boolean
  invoicePrefix: string
  nextInvoiceNumber: number
  currency: string
  /** El rango autorizado vigente, o null mientras no haya CAI. */
  fiscalRange: PlatformFiscalRange | null
}

export interface PlatformFiscalRange {
  id: string
  cai: string
  establishmentCode: string
  pointOfSaleCode: string
  documentType: string
  rangeStart: number
  rangeEnd: number
  nextNumber: number
  nextFiscalNumber: string
  rangeText: string
  issueDeadline: string
  isActive: boolean
  remaining: number
  isExpired: boolean
  isExhausted: boolean
}

export interface SubscriptionInvoice {
  id: string
  tenantId: string
  number: string
  issuedOn: string
  customerName: string
  customerLegalName: string | null
  customerTaxId: string | null
  subtotal: number
  taxRate: number
  taxTotal: number
  total: number
  pricesIncludedTax: boolean
  currency: string
  note: string | null
  /** Con CAI es factura; sin él, comprobante con numeración propia. */
  fiscal: boolean
  fiscalCai: string | null
  fiscalRangeText: string | null
  fiscalIssueDeadline: string | null
  isVoided: boolean
  voidReason: string | null
  lines: SubscriptionInvoiceLine[]
}

export interface SubscriptionInvoiceLine {
  description: string
  quantity: number
  unitPrice: number
  total: number
}

/**
 * Lo que devuelve el alta de un taller. La contraseña viene **una sola vez**: no se guarda en
 * claro en ninguna parte y no hay forma de volver a consultarla.
 */
export interface CreatedTenant {
  tenantId: string
  branchId: string
  ownerEmail: string
  password: string
}

/**
 * Cuánta gasolina traía al entrar. En cuartos: es lo que se lee de la aguja con el carro
 * delante, y lo que después se puede comparar al entregarlo.
 */
export const FuelLevel = {
  Unknown: 0,
  Empty: 1,
  Quarter: 2,
  Half: 3,
  ThreeQuarters: 4,
  Full: 5,
} as const
export type FuelLevel = (typeof FuelLevel)[keyof typeof FuelLevel]

export const FUEL_LEVEL_LABEL: Record<FuelLevel, string> = {
  [FuelLevel.Unknown]: 'Sin anotar',
  [FuelLevel.Empty]: 'Vacío',
  [FuelLevel.Quarter]: 'Un cuarto',
  [FuelLevel.Half]: 'Medio',
  [FuelLevel.ThreeQuarters]: 'Tres cuartos',
  [FuelLevel.Full]: 'Lleno',
}

/** Cómo entró el vehículo al taller. Es la hoja que decide la discusión de después. */
export interface VehicleReception {
  workOrderId: string
  fuelLevel: FuelLevel
  damages: string | null
  belongings: string | null
  notes: string | null
  deliveredByName: string | null
  /** Ruta relativa a la base de la API, o null si no firmó. Se abre con `apiUrl()`. */
  signatureUrl: string | null
  mileageIn: number | null
  receivedByName: string | null
  receivedAt: string
  /** Firmada por el cliente: lo que firmó no se corrige después. */
  isSigned: boolean
}

/** El cronómetro de la orden: lo trabajado en tramos, sin las noches ni las pausas. */
export interface WorkOrderTime {
  minutes: number
  /** Las horas de los pasos. Null en el trabajo de precio fijo. */
  budgetedHours: number | null
  runningSince: string | null
  runningByName: string | null
  byTechnician: { userId: string; name: string; minutes: number }[]
}

/** Cuánto tarda cada técnico, y en qué órdenes se fue el tiempo. */
export interface TechnicianTimeReport {
  from: string
  to: string
  totalMinutes: number
  rows: {
    userId: string
    name: string
    orders: number
    minutes: number
    budgetedHours: number
    /** Tramos que cerró el sistema porque nadie los paró: ese tiempo es un techo. */
    autoClosed: number
  }[]
  orders: {
    workOrderId: string
    number: string
    assetLabel: string
    technicians: string
    openedAt: string
    minutes: number
    budgetedHours: number
    isRunning: boolean
  }[]
}

export interface SaveVehicleReception {
  fuelLevel: FuelLevel
  damages?: string | null
  belongings?: string | null
  notes?: string | null
  deliveredByName?: string | null
  mileageIn?: number | null
  /** PNG en base64 sin el prefijo `data:`. Omitido deja la que ya hubiera. */
  signature?: string | null
}

/**
 * En qué va un reclamo. Nace abierto y termina de una de tres formas, porque son las tres
 * cosas que de verdad pasan.
 */
export const ClaimStatus = {
  Open: 1,
  RepairedUnderWarranty: 2,
  RepairedAndCharged: 3,
  Rejected: 4,
} as const
export type ClaimStatus = (typeof ClaimStatus)[keyof typeof ClaimStatus]

export const CLAIM_STATUS_LABEL: Record<ClaimStatus, string> = {
  [ClaimStatus.Open]: 'Abierto',
  [ClaimStatus.RepairedUnderWarranty]: 'Reparado en garantía',
  [ClaimStatus.RepairedAndCharged]: 'Reparado y cobrado',
  [ClaimStatus.Rejected]: 'No procede',
}

export interface ClaimListItem {
  id: string
  number: string
  status: ClaimStatus
  saleId: string
  saleNumber: string
  workOrderId: string | null
  workOrderNumber: string | null
  customerName: string | null
  customerPhone: string | null
  vehicleLabel: string | null
  reason: string
  /** Si estaba en garantía el día que se recibió. Se congela a propósito. */
  wasUnderWarranty: boolean
  receivedAt: string
  resolvedAt: string | null
  repairWorkOrderId: string | null
  repairWorkOrderNumber: string | null
}

export interface ClaimDetail extends ClaimListItem {
  customerId: string | null
  warrantyUntil: string | null
  receivedByName: string | null
  resolution: string | null
  resolvedByName: string | null
  /** Lo que costó repararlo, cuando se abrió orden de garantía. */
  repairCost: number
  /** Si la orden de reparación la cubre la garantía. Null mientras no se decide. */
  repairWarrantyCovered: boolean | null
}

/**
 * En qué se le va la plata al taller. Lista fija a propósito: con categorías libres el mismo
 * gasto termina escrito de tres formas y el mes deja de poder compararse contra el anterior.
 *
 * La compra de repuestos no está: eso es inventario, y se vuelve costo cuando se vende.
 */
export const ExpenseCategory = {
  Salaries: 1,
  Rent: 2,
  Utilities: 3,
  Tools: 4,
  Transport: 5,
  TaxesAndPermits: 6,
  Advertising: 7,
  Maintenance: 8,
  Other: 9,
} as const
export type ExpenseCategory = (typeof ExpenseCategory)[keyof typeof ExpenseCategory]

export const EXPENSE_CATEGORY_LABEL: Record<ExpenseCategory, string> = {
  [ExpenseCategory.Salaries]: 'Salarios',
  [ExpenseCategory.Rent]: 'Alquiler',
  [ExpenseCategory.Utilities]: 'Servicios (agua, luz, internet)',
  [ExpenseCategory.Tools]: 'Herramienta y equipo',
  [ExpenseCategory.Transport]: 'Transporte',
  [ExpenseCategory.TaxesAndPermits]: 'Impuestos y permisos',
  [ExpenseCategory.Advertising]: 'Publicidad',
  [ExpenseCategory.Maintenance]: 'Mantenimiento del local',
  [ExpenseCategory.Other]: 'Otros',
}

export interface Expense {
  id: string
  branchId: string
  branchName: string
  category: ExpenseCategory
  description: string
  amount: number
  paymentMethod: PaymentMethod
  supplierName: string | null
  expenseDate: string
  notes: string | null
  createdByName: string | null
  /** Comprobantes adjuntos. Un gasto sin comprobante se puede discutir. */
  photoCount: number
  /** A quién se le pagó, en los gastos de salario. */
  employeeUserId: string | null
  employeeName: string | null
}

export interface SaveExpense {
  branchId: string
  category: ExpenseCategory
  description: string
  amount: number
  paymentMethod: PaymentMethod
  supplierName?: string | null
  expenseDate?: string | null
  notes?: string | null
  /** El empleado al que se le paga. Solo en los gastos de salario. */
  employeeUserId?: string | null
}

export interface ExpenseGroup {
  category: ExpenseCategory
  amount: number
  count: number
}

/** Lo mínimo del periodo anterior para poner al lado: contra qué se compara. */
export interface IncomeStatementSummary {
  revenue: number
  grossProfit: number
  expenseTotal: number
  netProfit: number
}

/** Qué dejó el taller en un periodo. */
export interface IncomeStatement {
  from: string
  to: string
  currency: string
  revenue: number
  partsRevenue: number
  laborRevenue: number
  costOfSales: number
  grossProfit: number
  grossMarginPercent: number
  expenseTotal: number
  netProfit: number
  netMarginPercent: number
  expenses: ExpenseGroup[]
  previous: IncomeStatementSummary | null
  /** El armado de motos del periodo. Null en el taller que no arma. */
  assembly: AssemblyResult | null
}

/**
 * Lo que el armado aportó al periodo. Ya está dentro de `revenue` y de `costOfSales`: esto
 * es el desglose, y sobre todo cuánto de lo facturado todavía no ha entrado a la caja.
 */
export interface AssemblyResult {
  count: number
  billed: number
  collected: number
  pending: number
  cost: number
}

/**
 * Cómo se le paga a un técnico. Son las tres formas que se usan en un taller; sin definir es
 * como nace, y entonces el sistema no propone nada al pagarle.
 */
export const TechnicianPayMode = {
  Undefined: 0,
  Fixed: 1,
  Percentage: 2,
  Hourly: 3,
} as const
export type TechnicianPayMode = (typeof TechnicianPayMode)[keyof typeof TechnicianPayMode]

export const PAY_MODE_LABEL: Record<TechnicianPayMode, string> = {
  [TechnicianPayMode.Undefined]: 'Sin definir',
  [TechnicianPayMode.Fixed]: 'Sueldo fijo',
  [TechnicianPayMode.Percentage]: 'Porcentaje de la mano de obra',
  [TechnicianPayMode.Hourly]: 'Por hora trabajada',
}

/** Cuánto le tocaría a un técnico por el periodo, según cómo se le paga. */
export interface TechnicianPayProposal {
  technicianId: string
  technicianName: string
  payMode: TechnicianPayMode
  payAmount: number
  from: string
  to: string
  /** La mano de obra facturada de sus órdenes en el periodo. */
  laborRevenue: number
  /** Las horas que registró en los pasos que completó. */
  hours: number
  proposal: number
  /** Lo que ya se le pagó en el periodo, de los gastos de salario. */
  alreadyPaid: number
}

/** En qué memoria del vehículo estaba el código. Coincide con `Garaj.Domain.Enums.DtcStatus`. */
export const DtcStatus = {
  Stored: 1,
  Pending: 2,
  Permanent: 3,
} as const
export type DtcStatus = (typeof DtcStatus)[keyof typeof DtcStatus]

export const DTC_STATUS_LABEL: Record<DtcStatus, string> = {
  [DtcStatus.Stored]: 'Confirmada',
  [DtcStatus.Pending]: 'Pendiente',
  [DtcStatus.Permanent]: 'Permanente',
}

export interface VehicleScanCode {
  code: string
  status: DtcStatus
  /** Qué significa, en español. Null en los códigos propios del fabricante. */
  description: string | null
  isGeneric: boolean
}

/** Una lectura del vehículo hecha con el adaptador OBD2 desde la app. */
export interface VehicleScan {
  id: string
  workOrderId: string
  scannedAt: string
  scannedByName: string
  codes: VehicleScanCode[]
  vin: string | null
  mileage: number | null
  deviceName: string | null
  protocol: string | null
  notes: string | null
  /** El informe en PDF que quedó adjunto a la orden. */
  attachmentId: string | null
}

/** Dónde ha salido un código en el taller. */
export interface VehicleScanHit {
  scanId: string
  workOrderId: string
  workOrderNumber: string
  scannedAt: string
  code: string
  status: DtcStatus
  description: string | null
  vehicleId: string | null
  plate: string | null
  vehicleLabel: string
  customerName: string
}

/** Un contratista del armado de motos, con su tabla de precios por modelo. */
export interface AssemblyContractor {
  id: string
  name: string
  notes: string | null
  isActive: boolean
  rates: AssemblyRate[]
  /**
   * La sucursal del taller que lleva el contrato. De aquí sale la de cada moto armada: al
   * técnico no se le pregunta, porque está en la bodega del contratista y no la sabe.
   */
  branchId: string | null
}

export interface AssemblyRate {
  modelId: string
  modelName: string
  /** Lo que el contratista paga por armar una. El técnico no lo ve. */
  charge: number
  /** Lo que el taller le paga al técnico que la arma. */
  technicianPay: number
}

export interface AssemblyModel {
  id: string
  name: string
  isActive: boolean
  /** Los primeros caracteres del VIN de este modelo, para proponerlo desde la primera moto. */
  vinPrefix: string | null
}

export interface AssemblyWarehouse {
  id: string
  name: string
  isActive: boolean
}

/** Una moto armada, como la ve el dueño en el panel. */
export interface AssemblyRow {
  id: string
  assembledOn: string
  serial: string
  modelName: string
  contractorName: string
  warehouseName: string
  technicianName: string
  /** Lo que se le cobra al contratista. Solo llega a quien manda. */
  charge: number
  technicianPay: number
  notes: string | null
  /** Ya entró en un corte de facturación: congelada. */
  billed: boolean
  /** Ya entró en un corte de pago. */
  paid: boolean
  /** Lo que le costó al taller, aparte del pago al técnico. Nunca viaja al contratista. */
  expense: number
  /** Los ids, para precargar el formulario de corrección. */
  modelId: string
  contractorId: string
  warehouseId: string
  technicianUserId: string
}

/**
 * El dinero del armado, para las pantallas que ya hablan de dinero.
 *
 * `billed` es lo facturado en el rango, cobrado o no. `collected` es lo que entró a la caja
 * en el rango, se haya facturado cuando sea. `pending` es lo que sigue por cobrar **hoy**, de
 * cualquier periodo: una deuda vieja no deja de existir por estar mirando otro mes.
 */
export interface AssemblyIncome {
  billedCount: number
  billed: number
  collectedCount: number
  collected: number
  pendingCount: number
  pending: number
  oldestPendingDays: number
  pendingInvoices: AssemblyInvoice[]
  collectedInvoices: AssemblyInvoice[]
}

/** Un corte de facturación visto como lo que es: una factura al contratista. */
export interface AssemblyInvoice {
  id: string
  contractorName: string
  periodFrom: string
  periodTo: string
  count: number
  total: number
  reference: string | null
  closedAt: string
  collectedOn: string | null
  collectedReference: string | null
}

/** Un usuario de un taller, como lo ve la plataforma para poder auxiliarlo. */
export interface PlatformUser {
  id: string
  email: string
  fullName: string
  role: string
  isActive: boolean
  lastLoginAt: string | null
  /** Bloqueado ahora mismo por intentos fallidos. Se le quita al cambiarle la contraseña. */
  lockedOut: boolean
}

/** La página, con lo que suma el filtro entero y no solo lo que se ve. */
export interface AssemblyPage {
  items: AssemblyRow[]
  total: number
  page: number
  pageSize: number
  totalCharge: number
  totalPay: number
  totalExpense: number
}

export const AssemblySettlementKind = { Billing: 1, TechnicianPay: 2 } as const
export type AssemblySettlementKind =
  (typeof AssemblySettlementKind)[keyof typeof AssemblySettlementKind]

/** Un corte cerrado: el periodo que ya se facturó, o el que ya se pagó. */
export interface AssemblySettlement {
  id: string
  kind: AssemblySettlementKind
  periodFrom: string
  periodTo: string
  contractorId: string | null
  contractorName: string | null
  technicianUserId: string | null
  technicianName: string | null
  count: number
  total: number
  reference: string | null
  closedAt: string
  closedByName: string | null
  /**
   * El día en que el contratista pagó esa factura, o null mientras siga por cobrar. Cerrar
   * el corte es facturar; cobrar es otra cosa y pasa semanas después.
   */
  collectedOn: string | null
  collectedReference: string | null
}

export interface AssemblyPayLine {
  technicianUserId: string
  technicianName: string
  count: number
  pay: number
}

export interface AssemblyPayReport {
  tenantName: string
  from: string
  to: string
  count: number
  total: number
  lines: AssemblyPayLine[]
}

/** Una fila del Excel histórico, ya leída y con su veredicto. */
export interface AssemblyImportRow {
  row: number
  serial: string
  model: string
  technician: string
  warehouse: string
  assembledOn: string | null
  charge: number | null
  /** Por qué no entra, o null si entra. */
  problem: string | null
}

export interface AssemblyImportPreview {
  willImport: number
  rejected: number
  rows: AssemblyImportRow[]
}
