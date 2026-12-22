import axios from 'axios'
import { api, download } from './client'
import type {
  AcceptWorkStepsResult,
  AssemblyContractor,
  AssemblyImportPreview,
  AssemblyIncome,
  AssemblyPage,
  AssemblyPayReport,
  AssemblyRow,
  AssemblySettlement,
  AssemblySettlementKind,
  AssemblyModel,
  AssemblyWarehouse,
  BusinessReading,
  BusinessReadingListItem,
  Conversation,
  ConversationListItem,
  WorkStepsProposal,
  Appointment,
  AppointmentSlot,
  AppointmentStatus,
  ApplyJobTemplateResult,
  BookingPage,
  PublicAppointment,
  Branch,
  CashClose,
  Customer,
  Equipment,
  EquipmentType,
  FiscalRange,
  JobTemplate,
  LaborService,
  MediaAttachment,
  MediaOwnerType,
  Notification,
  QuotePhotoCandidate,
  Dashboard,
  LaborMode,
  OrderMessageKind,
  OrderTracking,
  Paged,
  Part,
  PaymentMethod,
  Collected,
  Income,
  PlatformSettings,
  PlatformTenant,
  InvoiceListItem,
  PlatformProduct,
  PlatformUsage,
  SalesBook,
  PlatformUser,
  PlatformTenantDetail,
  SubscriptionInvoice,
  TechnicianTimeReport,
  CreatedTenant,
  PresignedUpload,
  PublicQuote,
  QuoteDetail,
  QuoteListItem,
  QuoteStatus,
  RevenueGrouping,
  RevenueReport,
  SaleDetail,
  SaleListItem,
  SaveQuoteLine,
  ServiceReminder,
  ServiceRequest,
  StockItem,
  StockMovement,
  StockMovementType,
  TenantSettings,
  User,
  Vehicle,
  VehicleType,
  WorkOrderDetail,
  WorkOrderListItem,
  WorkOrderPart,
  ClaimDetail,
  ClaimListItem,
  ClaimStatus,
  Expense,
  ExpenseCategory,
  TechnicianPayMode,
  TechnicianPayProposal,
  IncomeStatement,
  SaveExpense,
  VehicleReception,
  SaveVehicleReception,
  WorkOrderStatus,
  WorkOrderTask,
  CustomerHistory,
  ImportResult,
  CustomerStatement,
  WhatsAppLink,
  WorkshopKind,
  SubscriptionPlan,
  VehicleScan,
  VehicleScanHit,
} from '@/types/domain'

/** Quita claves vacías para no mandar `?status=` y que el backend lo lea como filtro. */
function params(source: Record<string, unknown>): Record<string, unknown> {
  return Object.fromEntries(
    Object.entries(source).filter(([, v]) => v !== undefined && v !== null && v !== ''),
  )
}

export const branchesApi = {
  async list(includeInactive = false): Promise<Branch[]> {
    const { data } = await api.get<Branch[]>('/api/branches', { params: { includeInactive } })
    return data
  },
  /**
   * Da de alta una sucursal. Solo el Dueño.
   *
   * El `code` prefija los correlativos de orden, cotización y venta de esa sucursal, así que
   * es único en el taller y no se cambia a la ligera: las que ya salieron lo llevan impreso.
   */
  async create(body: {
    name: string
    code?: string | null
    address?: string | null
    city?: string | null
    phone?: string | null
    isActive?: boolean
  }): Promise<Branch> {
    const { data } = await api.post<Branch>('/api/branches', body)
    return data
  },
  async update(
    id: string,
    body: {
      name: string
      code?: string | null
      address?: string | null
      city?: string | null
      phone?: string | null
      isActive?: boolean
    },
  ): Promise<Branch> {
    const { data } = await api.put<Branch>(`/api/branches/${id}`, body)
    return data
  },
}

export const usersApi = {
  async list(role?: string): Promise<User[]> {
    const { data } = await api.get<User[]>('/api/users', { params: params({ role }) })
    return data
  },
  async create(body: {
    email: string
    fullName: string
    role: string
    password: string
    branchIds?: string[]
    customerId?: string
    /** Cómo se le paga. Solo se aplica a técnicos. */
    payMode?: TechnicianPayMode
    payAmount?: number
    /** Lo que se le paga por moto armada. Vacío: la tarifa del modelo. */
    assemblyFixedPay?: number | null
  }) {
    const { data } = await api.post<User>('/api/users', body)
    return data
  },
  async update(
    id: string,
    body: {
      fullName: string
      isActive: boolean
      branchIds?: string[]
      /** Cómo se le paga. Solo se aplica a técnicos. */
      payMode?: TechnicianPayMode
      payAmount?: number
      /** Lo que se le paga por moto armada. Vacío: la tarifa del modelo. */
      assemblyFixedPay?: number | null
    },
  ) {
    const { data } = await api.put<User>(`/api/users/${id}`, body)
    return data
  },
  /** Cuánto le tocaría por el periodo. Es una propuesta: lo que se paga lo escribe el Dueño. */
  async payProposal(id: string, from: string, to: string) {
    const { data } = await api.get<TechnicianPayProposal>(`/api/users/${id}/pay-proposal`, {
      params: { from, to },
    })
    return data
  },
  /** El Dueño no conoce la contraseña actual: la reemplaza y cierra las sesiones abiertas. */
  async resetPassword(id: string, newPassword: string) {
    await api.post(`/api/users/${id}/password`, { newPassword })
  },
}

export const customersApi = {
  async list(query: { search?: string; page?: number; pageSize?: number } = {}) {
    const { data } = await api.get<Paged<Customer>>('/api/customers', { params: params(query) })
    return data
  },
  async get(id: string) {
    const { data } = await api.get<Customer>(`/api/customers/${id}`)
    return data
  },
  /** Lo registra cualquiera del taller: el que recibe el vehículo en el mostrador. */
  async create(body: {
    fullName: string
    phone: string
    email?: string
    documentId?: string
    /** RTN, solo en los clientes que piden factura con CAI. */
    taxId?: string
    /** A nombre de quién sale su factura, si no es a su propio nombre. */
    billingName?: string
    address?: string
    notes?: string
  }) {
    const { data } = await api.post<Customer>('/api/customers', body)
    return data
  },
  async update(id: string, body: {
    fullName: string
    phone: string
    email?: string | null
    documentId?: string | null
    taxId?: string | null
    billingName?: string | null
    address?: string | null
    notes?: string | null
    isActive?: boolean
  }) {
    const { data } = await api.put<Customer>(`/api/customers/${id}`, body)
    return data
  },
  /** Le abre acceso a la app. Opcional: el cliente que no lo pide no lo necesita. */
  async grantAppAccess(id: string, body: { email: string; password: string }) {
    const { data } = await api.post<Customer>(`/api/customers/${id}/app-access`, body)
    return data
  },
}

export const vehiclesApi = {
  async list(query: { search?: string; customerId?: string; page?: number; pageSize?: number } = {}) {
    const { data } = await api.get<Paged<Vehicle>>('/api/vehicles', { params: params(query) })
    return data
  },
  async create(body: {
    customerId: string
    type: VehicleType
    brand: string
    model: string
    year?: number
    plate?: string
    vin?: string
    color?: string
    engineNumber?: string
    displacement?: string
    mileage?: number
  }) {
    const { data } = await api.post<Vehicle>('/api/vehicles', body)
    return data
  },
  /**
   * Llenar el VIN de un vehículo que ya existe, con él delante. Solo ese campo: casi todos se
   * dieron de alta antes de que este se pudiera escribir.
   */
  async setVin(id: string, vin: string | null) {
    const { data } = await api.put<Vehicle>(`/api/vehicles/${id}/vin`, { vin })
    return data
  },
}

/**
 * Los equipos de los clientes en los talleres que reparan equipos. Es el espejo de
 * `vehiclesApi`: un taller de vehículos recibe 404 aquí, porque para él no existen.
 */
export const equipmentApi = {
  async list(query: { search?: string; customerId?: string; page?: number; pageSize?: number } = {}) {
    const { data } = await api.get<Paged<Equipment>>('/api/equipment', { params: params(query) })
    return data
  },
  async create(body: {
    customerId: string
    equipmentTypeId: string
    brand: string
    model: string
    serialNumber?: string
    tag?: string
    color?: string
    accessories?: string
    notes?: string
  }) {
    const { data } = await api.post<Equipment>('/api/equipment', body)
    return data
  },
  async update(id: string, body: {
    customerId: string
    equipmentTypeId: string
    brand: string
    model: string
    serialNumber?: string | null
    tag?: string | null
    color?: string | null
    accessories?: string | null
    notes?: string | null
    isActive?: boolean
  }) {
    const { data } = await api.put<Equipment>(`/api/equipment/${id}`, body)
    return data
  },
  /** Las categorías del taller: "Laptop", "Aire acondicionado", "Celular". */
  async types(includeInactive = false) {
    const { data } = await api.get<EquipmentType[]>('/api/equipment/types', {
      params: params({ includeInactive }),
    })
    return data
  },
  async createType(body: { name: string; icon?: string }) {
    const { data } = await api.post<EquipmentType>('/api/equipment/types', body)
    return data
  },
  async updateType(id: string, body: { name: string; icon?: string | null; isActive: boolean }) {
    const { data } = await api.put<EquipmentType>(`/api/equipment/types/${id}`, body)
    return data
  },
}

export const serviceRequestsApi = {
  async list(
    query: {
      status?: number
      branchId?: string
      /** Desde cuándo, en ISO. Filtra por fecha de ingreso del requerimiento. */
      from?: string
      to?: string
      page?: number
      pageSize?: number
    } = {},
  ) {
    const { data } = await api.get<Paged<ServiceRequest>>('/api/service-requests', {
      params: params(query),
    })
    return data
  },
  /** Uno de los dos: `vehicleId` en un taller de vehículos, `equipmentId` en uno de equipos. */
  async create(body: {
    branchId: string
    vehicleId?: string
    equipmentId?: string
    description: string
    reportedSymptoms?: string
    preferredDate?: string
    mileage?: number
  }) {
    const { data } = await api.post<ServiceRequest>('/api/service-requests', body)
    return data
  },
  /** Devuelve el id de la orden creada. */
  async approve(id: string, body: { assignedTechnicianId?: string; promisedAt?: string }) {
    const { data } = await api.post<{ workOrderId: string }>(
      `/api/service-requests/${id}/approve`,
      body,
    )
    return data.workOrderId
  },
  async reject(id: string, reason: string) {
    const { data } = await api.post<ServiceRequest>(`/api/service-requests/${id}/reject`, { reason })
    return data
  },
}

export const workOrdersApi = {
  async list(query: {
    status?: WorkOrderStatus
    branchId?: string
    technicianId?: string
    vehicleId?: string
    /** El historial de un equipo, igual que `vehicleId` para un vehículo. */
    equipmentId?: string
    search?: string
    onlyOpen?: boolean
    /** Listos y sin retirar: avisados hace estos días o más. */
    awaitingPickupDays?: number
    page?: number
    pageSize?: number
  } = {}) {
    const { data } = await api.get<Paged<WorkOrderListItem>>('/api/work-orders', {
      params: params(query),
    })
    return data
  },
  async get(id: string) {
    const { data } = await api.get<WorkOrderDetail>(`/api/work-orders/${id}`)
    return data
  },
  /**
   * Abre la orden directo, sin pasar por un requerimiento.
   *
   * Es lo que ocurre en el mostrador: el vehículo ya está ahí y el trabajo empieza. El
   * requerimiento es para lo que se pide desde fuera —el cliente por la app— y hasta hoy era
   * el único camino en el panel, con dos pantallas para la acción más frecuente del taller.
   */
  async create(body: {
    branchId: string
    vehicleId?: string
    equipmentId?: string
    description: string
    assignedTechnicianId?: string | null
    mileageIn?: number
    promisedAt?: string
  }) {
    const { data } = await api.post<WorkOrderDetail>('/api/work-orders', body)
    return data
  },
  async update(id: string, body: { description: string; diagnosis?: string; promisedAt?: string }) {
    const { data } = await api.put<WorkOrderDetail>(`/api/work-orders/${id}`, body)
    return data
  },
  /** Borra la orden abierta por error. 409 si ya se facturó. */
  async remove(id: string) {
    await api.delete(`/api/work-orders/${id}`)
  },
  async assign(id: string, technicianId: string | null) {
    const { data } = await api.put<WorkOrderDetail>(`/api/work-orders/${id}/assign`, { technicianId })
    return data
  },
  /** Elige si la mano de obra sale del catálogo o de un total escrito a mano. */
  async setLaborMode(id: string, body: { mode: LaborMode; total?: number | null }) {
    const { data } = await api.put<WorkOrderDetail>(`/api/work-orders/${id}/labor`, body)
    return data
  },
  async changeStatus(
    id: string,
    body: { status: WorkOrderStatus; note?: string; isVisibleToCustomer?: boolean },
  ) {
    const { data } = await api.post<WorkOrderDetail>(`/api/work-orders/${id}/status`, body)
    return data
  },
  async addTask(
    id: string,
    body: {
      title: string
      description?: string
      /** El servicio del catálogo que le pone precio al paso. */
      laborServiceId?: string | null
      estimatedHours?: number
      /**
       * Precio escrito a mano para este paso, cuando el trabajo no sale del catálogo. Solo
       * cuenta si no se mandó servicio: el servidor se queda con el del catálogo.
       */
      manualLaborPrice?: number | null
    },
  ) {
    const { data } = await api.post<WorkOrderTask>(`/api/work-orders/${id}/tasks`, body)
    return data
  },
  /** Reemplaza el paso completo: lo que se omite se borra. */
  async updateTask(
    id: string,
    taskId: string,
    body: {
      title: string
      description?: string | null
      laborServiceId?: string | null
      estimatedHours?: number | null
      /** El precio escrito a mano. Con servicio del catálogo el servidor lo ignora. */
      manualLaborPrice?: number | null
    },
  ) {
    const { data } = await api.put<WorkOrderTask>(`/api/work-orders/${id}/tasks/${taskId}`, body)
    return data
  },
  async completeTask(
    id: string,
    taskId: string,
    body: { isDone: boolean; actualHours?: number; technicianNotes?: string },
  ) {
    const { data } = await api.post<WorkOrderTask>(
      `/api/work-orders/${id}/tasks/${taskId}/complete`,
      body,
    )
    return data
  },
  async deleteTask(id: string, taskId: string) {
    await api.delete(`/api/work-orders/${id}/tasks/${taskId}`)
  },
  /**
   * Anexa los pasos de un trabajo frecuente y devuelve sus repuestos como sugerencia: hay que
   * cargarlos uno a uno con `addPart`, que es lo que descuenta la bodega.
   */
  async applyTemplate(id: string, templateId: string) {
    const { data } = await api.post<ApplyJobTemplateResult>(
      `/api/work-orders/${id}/apply-template`,
      { templateId },
    )
    return data
  },
  /**
   * Del diagnóstico saca una propuesta de pasos y repuestos. **No escribe en la orden.**
   *
   * Cuando no se puede —sin créditos del día, sin diagnóstico— responde 200 con
   * `available: false` y el motivo: eso no es un error y no tiene por qué verse como uno.
   */
  async proposeSteps(id: string) {
    const { data } = await api.post<WorkStepsProposal>(`/api/work-orders/${id}/assistant/steps`, {})
    return data
  },
  /**
   * Crea los pasos que quedaron después de editar la propuesta. Los repuestos vuelven como
   * sugerencia: hay que cargarlos uno a uno con `addPart`, que es lo que descuenta la bodega.
   */
  async acceptSteps(
    id: string,
    proposalId: string,
    tasks: {
      title: string
      description?: string | null
      laborServiceId?: string | null
      estimatedHours?: number | null
    }[],
  ) {
    const { data } = await api.post<AcceptWorkStepsResult>(
      `/api/work-orders/${id}/assistant/steps/${proposalId}/accept`,
      { tasks },
    )
    return data
  },
  /** Las consultas de esta orden. El técnico ve las suyas; quien manda, las del taller. */
  async queries(id: string) {
    const { data } = await api.get<ConversationListItem[]>(
      `/api/work-orders/${id}/assistant/queries`,
    )
    return data
  },
  async query(id: string, conversationId: string) {
    const { data } = await api.get<Conversation>(
      `/api/work-orders/${id}/assistant/queries/${conversationId}`,
    )
    return data
  },
  /**
   * Pregunta con el vehículo delante. Sin `conversationId` abre una consulta nueva; vale 5
   * créditos y se cierra sola a las seis preguntas.
   */
  async ask(id: string, question: string, conversationId?: string) {
    const { data } = await api.post<Conversation>(`/api/work-orders/${id}/assistant/queries`, {
      question,
      conversationId: conversationId ?? null,
    })
    return data
  },
  /**
   * Con `partId` sale del catálogo y descuenta de la bodega. Sin él se carga a mano —hacen
   * falta `description` y `unitPrice`— y no toca el inventario.
   */
  async addPart(
    id: string,
    body: {
      partId?: string
      description?: string
      quantity: number
      unitPrice?: number
      unitCost?: number
      workOrderTaskId?: string
      /** Comprado en una casa de repuestos: se cobra, pero no entra en la factura. */
      boughtOutside?: boolean
      supplierName?: string
      /** Queda puesto en la orden sin tocar la bodega: se descuenta al confirmarlo. */
      pending?: boolean
    },
  ) {
    const { data } = await api.post<WorkOrderPart>(`/api/work-orders/${id}/parts`, body)
    return data
  },
  /**
   * Trae a la orden los repuestos de una de sus cotizaciones. Entran por confirmar: nada sale
   * de bodega hasta que el taller confirme cada línea. Lo que ya estaba cargado no se duplica.
   */
  async importQuoteParts(id: string, quoteId: string) {
    const { data } = await api.post<{ added: WorkOrderPart[]; skipped: number }>(
      `/api/work-orders/${id}/parts/from-quote`,
      { quoteId },
    )
    return data
  },
  /**
   * Confirma un repuesto que estaba puesto sin haber salido de bodega. Es aquí donde se
   * descuenta, con la existencia de ahora: si ya no alcanza, el servidor corta.
   */
  async confirmPart(id: string, partLineId: string) {
    const { data } = await api.post<WorkOrderPart>(
      `/api/work-orders/${id}/parts/${partLineId}/confirm`,
    )
    return data
  },
  /**
   * Cómo entró el vehículo. Responde 204 sin cuerpo cuando la hoja no se llenó, que es la
   * mayoría: es opcional.
   */
  /**
   * Devuelve al taller una orden entregada, para rehacerla y volver a facturarla. El servidor
   * pide la factura anulada antes y el plazo de garantía vigente.
   */
  async reopen(id: string, reason: string) {
    const { data } = await api.post<WorkOrderDetail>(`/api/work-orders/${id}/reopen`, { reason })
    return data
  },
  /** La ficha de recepción en PDF, para mandársela al cliente o imprimirla. */
  async downloadReceptionPdf(id: string, number: string) {
    await download(`/api/work-orders/${id}/reception/pdf`, `recepcion-${number}.pdf`)
  },
  async reception(id: string): Promise<VehicleReception | null> {
    const { data } = await api.get<VehicleReception | ''>(`/api/work-orders/${id}/reception`)
    return data || null
  },
  async saveReception(id: string, body: SaveVehicleReception) {
    const { data } = await api.put<VehicleReception>(`/api/work-orders/${id}/reception`, body)
    return data
  },
  /**
   * Corrige el precio de una línea de la orden: lo que el técnico cargó sin poder valorarlo, o
   * lo que se trajo de una cotización que después cambió. Con `updateCatalog` el precio queda
   * también en el catálogo —eso solo lo puede hacer el Dueño—.
   */
  async setPartPrice(
    id: string,
    partLineId: string,
    body: {
      unitPrice: number
      unitCost?: number
      updateCatalog?: boolean
      /** La cantidad nueva. Si la línea ya salió de bodega, la diferencia se mueve. */
      quantity?: number
    },
  ) {
    const { data } = await api.put<WorkOrderPart>(
      `/api/work-orders/${id}/parts/${partLineId}/price`,
      body,
    )
    return data
  },
  /**
   * Dice si la orden de un reclamo la cubre la garantía. Cubierta la paga el taller y no se
   * factura; no cubierta se cobra como cualquier otra.
   */
  async setWarrantyDecision(id: string, covered: boolean) {
    const { data } = await api.put<WorkOrderDetail>(`/api/work-orders/${id}/warranty-decision`, {
      covered,
    })
    return data
  },
  async removePart(id: string, partLineId: string) {
    await api.delete(`/api/work-orders/${id}/parts/${partLineId}`)
  },
  /**
   * El enlace de seguimiento con el mensaje de WhatsApp ya escrito. `invoice` responde 400 si
   * la orden todavía no se ha facturado.
   */
  async whatsappLink(id: string, kind: OrderMessageKind) {
    const { data } = await api.get<WhatsAppLink>(`/api/work-orders/${id}/whatsapp`, {
      params: { kind },
    })
    return data
  },
  /** Los vehículos a los que les toca servicio, el más atrasado primero. */
  async reminders(query: {
    branchId?: string
    withinDays?: number
    overdue?: boolean
    includeReminded?: boolean
    search?: string
  } = {}) {
    const { data } = await api.get<ServiceReminder[]>('/api/work-orders/reminders', {
      params: params(query),
    })
    return data
  },
  /** Arma el recordatorio y deja constancia de que ya se le avisó. */
  async serviceReminderLink(id: string) {
    const { data } = await api.post<WhatsAppLink>(`/api/work-orders/${id}/service-reminder`)
    return data
  },
}

/** La página que abre el cliente desde el enlace. Sin token de sesión, como la cotización. */
export const publicOrdersApi = {
  async get(token: string) {
    const { data } = await axios.get<OrderTracking>(
      `${api.defaults.baseURL}/public/work-orders/${token}`,
    )
    return data
  },
  invoicePdfUrl(token: string) {
    return `${api.defaults.baseURL}/public/work-orders/${token}/invoice.pdf`
  },
}

export const partsApi = {
  async list(query: {
    search?: string
    category?: string
    includeInactive?: boolean
    /** Deja solo lo que le sirve a ese vehículo. Nunca va solo: lo enciende quien busca. */
    vehicleId?: string
    page?: number
    pageSize?: number
  } = {}) {
    const { data } = await api.get<Paged<Part>>('/api/parts', { params: params(query) })
    return data
  },
  async categories(): Promise<string[]> {
    const { data } = await api.get<string[]>('/api/parts/categories')
    return data
  },
  async create(body: Omit<Part, 'id' | 'totalQuantity'>) {
    const { data } = await api.post<Part>('/api/parts', body)
    return data
  },
  async update(id: string, body: Omit<Part, 'id' | 'totalQuantity'>) {
    const { data } = await api.put<Part>(`/api/parts/${id}`, body)
    return data
  },
  /** La plantilla de Excel en blanco, con sus ejemplos y sus instrucciones. */
  async downloadImportTemplate() {
    await download('/api/parts/import/template', 'Plantilla de repuestos.xlsx')
  },
  /**
   * Con `apply` en falso es la vista previa: dice qué entraría, sin guardar nada.
   * `branchId` es la bodega a la que entran la existencia inicial, el mínimo y la ubicación.
   */
  async importCatalog(file: File, apply: boolean, branchId?: string) {
    return subirCatalogo('/api/parts/import', file, apply, branchId)
  },
}

export const stockApi = {
  async list(query: {
    branchId?: string
    partId?: string
    search?: string
    category?: string
    onlyBelowMinimum?: boolean
    page?: number
    pageSize?: number
  } = {}) {
    const { data } = await api.get<Paged<StockItem>>('/api/stock', { params: params(query) })
    return data
  },
  async alerts(branchId?: string): Promise<StockItem[]> {
    const { data } = await api.get<StockItem[]>('/api/stock/alerts', { params: params({ branchId }) })
    return data
  },
  async movements(query: {
    branchId?: string
    partId?: string
    type?: StockMovementType
    page?: number
    pageSize?: number
  } = {}) {
    const { data } = await api.get<Paged<StockMovement>>('/api/stock/movements', {
      params: params(query),
    })
    return data
  },
  async receive(body: {
    branchId: string
    partId: string
    quantity: number
    unitCost?: number
    reference?: string
    notes?: string
  }) {
    const { data } = await api.post<StockItem>('/api/stock/receive', body)
    return data
  },
  /** Se envía lo contado físicamente, no la diferencia. */
  async adjust(body: {
    branchId: string
    partId: string
    countedQuantity: number
    reason: string
  }) {
    const { data } = await api.post<StockItem>('/api/stock/adjust', body)
    return data
  },
  async transfer(body: {
    fromBranchId: string
    toBranchId: string
    partId: string
    quantity: number
    notes?: string
  }) {
    const { data } = await api.post<StockItem[]>('/api/stock/transfer', body)
    return data
  },
  async saveSettings(body: {
    branchId: string
    partId: string
    minQuantity: number
    location?: string
  }) {
    const { data } = await api.put<StockItem>('/api/stock/settings', body)
    return data
  },
}

export const mediaApi = {
  /**
   * Las fotos de la orden de la que salió la cotización, para elegir cuáles mandarle al
   * cliente. El técnico fotografía en la orden —a Cotizaciones no entra— así que sin esto
   * la evidencia que él levantó habría que volver a subirla a mano.
   */
  async quotePhotoCandidates(quoteId: string): Promise<QuotePhotoCandidate[]> {
    const { data } = await api.get<QuotePhotoCandidate[]>(
      `/api/quotes/${quoteId}/work-order-photos`,
    )
    return data
  },

  async copyToQuote(quoteId: string, mediaIds: string[]): Promise<MediaAttachment[]> {
    const { data } = await api.post<MediaAttachment[]>(
      `/api/quotes/${quoteId}/work-order-photos`,
      { mediaIds },
    )
    return data
  },

  /** Galería completa de una orden: sus fotos y las de todos sus pasos. */
  async listForWorkOrder(workOrderId: string): Promise<MediaAttachment[]> {
    const { data } = await api.get<MediaAttachment[]>(`/api/media/work-order/${workOrderId}`)
    return data
  },

  async list(ownerType: MediaOwnerType, ownerId: string): Promise<MediaAttachment[]> {
    const { data } = await api.get<MediaAttachment[]>('/api/media', {
      params: { ownerType, ownerId },
    })
    return data
  },

  /**
   * Sube el archivo en tres pasos: pedir la URL, hacer el PUT directo al bucket y confirmar.
   * El binario nunca pasa por la API, así que una foto grande no ocupa un hilo del servidor.
   */
  async upload(
    file: File,
    owner: { ownerType: MediaOwnerType; ownerId: string },
    options: { caption?: string; isVisibleToCustomer?: boolean } = {},
  ): Promise<MediaAttachment> {
    const { data: presigned } = await api.post<PresignedUpload>('/api/media/upload-url', {
      ...owner,
      contentType: file.type,
      sizeBytes: file.size,
      fileName: file.name,
      caption: options.caption,
      takenAt: new Date(file.lastModified).toISOString(),
      isVisibleToCustomer: options.isVisibleToCustomer ?? true,
    })

    // axios "pelado": el interceptor de `api` añadiría el Authorization del taller a una
    // petición al bucket, y S3 rechaza la firma si llega esa cabecera de más.
    await axios.put(presigned.uploadUrl, file, { headers: presigned.headers })

    const { data } = await api.post<MediaAttachment>(`/api/media/${presigned.attachmentId}/confirm`)
    return data
  },

  async remove(id: string) {
    await api.delete(`/api/media/${id}`)
  },
}

/**
 * Las lecturas del adaptador OBD2. El panel solo consulta: escanear se hace desde la app,
 * que es la que está en el taller con el carro delante.
 */
export const vehicleScansApi = {
  async listForWorkOrder(workOrderId: string): Promise<VehicleScan[]> {
    const { data } = await api.get<VehicleScan[]>(`/api/vehicle-scans/work-order/${workOrderId}`)
    return data
  },

  /** Dónde más ha salido un código. Admite el principio: «P03». */
  async search(code: string): Promise<VehicleScanHit[]> {
    const { data } = await api.get<VehicleScanHit[]>('/api/vehicle-scans/search', {
      params: { code },
    })
    return data
  },
}

export const laborServicesApi = {
  async list(includeInactive = false): Promise<LaborService[]> {
    const { data } = await api.get<LaborService[]>('/api/labor-services', {
      params: { includeInactive },
    })
    return data
  },
  async create(body: Omit<LaborService, 'id' | 'price'>) {
    const { data } = await api.post<LaborService>('/api/labor-services', body)
    return data
  },
  async update(id: string, body: Omit<LaborService, 'id' | 'price'>) {
    const { data } = await api.put<LaborService>(`/api/labor-services/${id}`, body)
    return data
  },
  /** La plantilla de Excel en blanco, con sus ejemplos y sus instrucciones. */
  async downloadImportTemplate() {
    await download('/api/labor-services/import/template', 'Plantilla de mano de obra.xlsx')
  },
  /** Con `apply` en falso es la vista previa: dice qué entraría, sin guardar nada. */
  async importCatalog(file: File, apply: boolean) {
    return subirCatalogo('/api/labor-services/import', file, apply)
  },
}

/**
 * Sube la plantilla llena. Multipart y no JSON: el que lee el Excel es el servidor, que es
 * donde viven las reglas de qué es un renglón válido.
 */
async function subirCatalogo(url: string, file: File, apply: boolean, branchId?: string) {
  const form = new FormData()
  form.append('file', file)

  const { data } = await api.post<ImportResult>(url, form, {
    params: { apply, branchId },
    // Sin Content-Type explícito: axios le pone el boundary que necesita el multipart.
    headers: { 'Content-Type': undefined },
  })
  return data
}

/**
 * Trabajos frecuentes. Listarlos lo puede hacer el Técnico —es quien los aplica en el patio—;
 * crearlos y darlos de baja es del Dueño, como el resto del catálogo.
 */
export const jobTemplatesApi = {
  async list(includeInactive = false): Promise<JobTemplate[]> {
    const { data } = await api.get<JobTemplate[]>('/api/job-templates', {
      params: { includeInactive },
    })
    return data
  },
  async create(body: SaveJobTemplate) {
    const { data } = await api.post<JobTemplate>('/api/job-templates', body)
    return data
  },
  async update(id: string, body: SaveJobTemplate) {
    const { data } = await api.put<JobTemplate>(`/api/job-templates/${id}`, body)
    return data
  },
  /** Guarda una orden ya hecha como trabajo frecuente, con sus pasos y sus repuestos. */
  async createFromWorkOrder(body: {
    workOrderId: string
    name: string
    description?: string | null
  }) {
    const { data } = await api.post<JobTemplate>('/api/job-templates/from-work-order', body)
    return data
  },
  async deactivate(id: string) {
    await api.delete(`/api/job-templates/${id}`)
  },
}

export interface SaveJobTemplate {
  name: string
  description?: string | null
  isActive: boolean
  tasks: {
    title: string
    description?: string | null
    laborServiceId?: string | null
    estimatedHours?: number | null
  }[]
  parts: { partId?: string | null; description?: string | null; quantity: number }[]
}

export const quotesApi = {
  async list(query: {
    status?: QuoteStatus
    customerId?: string
    workOrderId?: string
    /** Desde cuándo, en ISO. Filtra por fecha de creación de la cotización. */
    from?: string
    to?: string
    page?: number
    pageSize?: number
  } = {}) {
    const { data } = await api.get<Paged<QuoteListItem>>('/api/quotes', { params: params(query) })
    return data
  },
  async get(id: string) {
    const { data } = await api.get<QuoteDetail>(`/api/quotes/${id}`)
    return data
  },
  /** Arma la cotización con lo que la orden ya tiene: repuestos consumidos y pasos. */
  async createFromWorkOrder(body: {
    workOrderId: string
    validUntil?: string
    notes?: string
    includeParts?: boolean
    includeTasks?: boolean
  }) {
    const { data } = await api.post<QuoteDetail>('/api/quotes/from-work-order', body)
    return data
  },
  /**
   * La cotización suelta: la del que llama a preguntar cuánto le sale, antes de que nadie
   * abra una orden. `reason` es la falla que reporta.
   */
  async create(body: {
    customerId: string
    vehicleId?: string
    equipmentId?: string
    branchId?: string
    serviceRequestId?: string
    reason?: string
    notes?: string
  }) {
    const { data } = await api.post<QuoteDetail>('/api/quotes', body)
    return data
  },
  async update(
    id: string,
    body: { validUntil?: string; notes?: string; taxRate?: number; reason?: string },
  ) {
    const { data } = await api.put<QuoteDetail>(`/api/quotes/${id}`, body)
    return data
  },
  /** Abre la orden de trabajo de la cotización y las empareja. */
  async convertToWorkOrder(
    id: string,
    body: {
      description?: string
      assignedTechnicianId?: string | null
      promisedAt?: string
      mileageIn?: number
      copyTasks?: boolean
    } = {},
  ) {
    const { data } = await api.post<WorkOrderDetail>(`/api/quotes/${id}/work-order`, body)
    return data
  },
  /** La cobra como venta de mostrador. Descuenta bodega: falla si no hay existencia. */
  async convertToSale(
    id: string,
    body: {
      paymentMethod: PaymentMethod
      fiscal?: boolean
      initialPayment?: number | null
      dueDate?: string | null
      customerTaxId?: string | null
      warrantyDays?: number | null
    },
  ) {
    const { data } = await api.post<SaleDetail>(`/api/quotes/${id}/sale`, body)
    return data
  },
  async addLine(id: string, body: SaveQuoteLine) {
    const { data } = await api.post<QuoteDetail>(`/api/quotes/${id}/lines`, body)
    return data
  },
  async updateLine(id: string, lineId: string, body: SaveQuoteLine) {
    const { data } = await api.put<QuoteDetail>(`/api/quotes/${id}/lines/${lineId}`, body)
    return data
  },
  async removeLine(id: string, lineId: string) {
    const { data } = await api.delete<QuoteDetail>(`/api/quotes/${id}/lines/${lineId}`)
    return data
  },
  /** La marca como enviada y devuelve el link de WhatsApp con el mensaje ya armado. */
  async send(id: string) {
    const { data } = await api.post<WhatsAppLink>(`/api/quotes/${id}/send`)
    return data
  },
  async whatsappLink(id: string) {
    const { data } = await api.get<WhatsAppLink>(`/api/quotes/${id}/whatsapp-link`)
    return data
  },
  /**
   * Baja el PDF con la sesión puesta. Un enlace directo respondería 401.
   *
   * Con `includeReception` le cose delante la ficha de recepción de la orden: el cliente
   * recibe un archivo en vez de dos. Si la orden no tiene ficha, sale el presupuesto solo.
   */
  async downloadPdf(id: string, number: string, includeReception = false) {
    await download(
      `/api/quotes/${id}/pdf${includeReception ? '?includeReception=true' : ''}`,
      `${number}.pdf`,
    )
  },
  async respond(id: string, approve: boolean, note?: string) {
    const { data } = await api.post<QuoteDetail>(`/api/quotes/${id}/respond`, { approve, note })
    return data
  },
}

/**
 * La cotización vista desde el link de WhatsApp. Usa axios pelado a propósito: la página es
 * anónima y el interceptor de `api` mandaría el token de quien tuviera sesión abierta en ese
 * navegador, que no tiene nada que ver con quien abre el enlace.
 */
export const statementsApi = {
  /** Lo que un cliente debe hoy, factura por factura y con sus abonos. */
  async get(customerId: string) {
    const { data } = await api.get<CustomerStatement>(
      `/api/customers/${customerId}/statement`,
    )
    return data
  },
  async downloadPdf(customerId: string, customerName: string) {
    await download(
      `/api/customers/${customerId}/statement/pdf`,
      `Estado de cuenta - ${customerName}.pdf`,
    )
  },
  /** El enlace de WhatsApp con el mensaje ya escrito. 400 si el cliente no debe nada. */
  async whatsappLink(customerId: string) {
    const { data } = await api.get<WhatsAppLink>(
      `/api/customers/${customerId}/statement/whatsapp`,
    )
    return data
  },
}

export const historyApi = {
  /** El enlace de WhatsApp con el historial del cliente. 400 si todavía no tiene visitas. */
  async whatsappLink(customerId: string) {
    const { data } = await api.get<WhatsAppLink>(
      `/api/customers/${customerId}/history/whatsapp`,
    )
    return data
  },
}

/** El historial que abre el cliente desde WhatsApp. Mismo token que su estado de cuenta. */
export const publicHistoryApi = {
  async get(token: string) {
    const { data } = await axios.get<CustomerHistory>(
      `${api.defaults.baseURL}/public/history/${token}`,
    )
    return data
  },
}

/** El estado de cuenta que abre el cliente desde WhatsApp. Sin sesión: el token es la llave. */
export const publicStatementsApi = {
  async get(token: string) {
    const { data } = await axios.get<CustomerStatement>(
      `${api.defaults.baseURL}/public/statements/${token}`,
    )
    return data
  },
  pdfUrl(token: string) {
    return `${api.defaults.baseURL}/public/statements/${token}/pdf`
  },
}

export const appointmentsApi = {
  async list(
    query: {
      branchId?: string
      status?: AppointmentStatus
      /** Rango de días, `YYYY-MM-DD`. Sin rango, de hoy en adelante. */
      from?: string
      to?: string
      includeClosed?: boolean
      page?: number
      pageSize?: number
    } = {},
  ) {
    const { data } = await api.get<Paged<Appointment>>('/api/appointments', {
      params: params(query),
    })
    return data
  },
  /** La anota el taller, por teléfono o en el mostrador. Nace confirmada. */
  async create(body: {
    branchId: string
    contactName: string
    contactPhone: string
    vehicleNote?: string | null
    customerId?: string | null
    vehicleId?: string | null
    reason: string
    day: string
    slot: AppointmentSlot
  }) {
    const { data } = await api.post<Appointment>('/api/appointments', body)
    return data
  },
  /** Confirmar puede mover el día: «ese día no, pero el jueves sí». */
  async confirm(id: string, body: { day?: string; slot?: AppointmentSlot; note?: string } = {}) {
    const { data } = await api.post<Appointment>(`/api/appointments/${id}/confirm`, body)
    return data
  },
  async reject(id: string, reason: string) {
    const { data } = await api.post<Appointment>(`/api/appointments/${id}/reject`, { reason })
    return data
  },
  async attended(id: string, workOrderId?: string) {
    const { data } = await api.post<Appointment>(`/api/appointments/${id}/attended`, {
      workOrderId: workOrderId ?? null,
    })
    return data
  },
}

/** El enlace de citas: sin sesión, igual que la cotización que se manda por WhatsApp. */
export const publicBookingApi = {
  async page(bookingToken: string): Promise<BookingPage> {
    const { data } = await axios.get<BookingPage>(
      `${api.defaults.baseURL}/public/booking/${bookingToken}`,
    )
    return data
  },
  async book(
    bookingToken: string,
    body: {
      branchId: string
      contactName: string
      contactPhone: string
      vehicleNote?: string | null
      reason: string
      day: string
      slot: AppointmentSlot
    },
  ): Promise<PublicAppointment> {
    const { data } = await axios.post<PublicAppointment>(
      `${api.defaults.baseURL}/public/booking/${bookingToken}`,
      body,
    )
    return data
  },
  async mine(token: string): Promise<PublicAppointment> {
    const { data } = await axios.get<PublicAppointment>(
      `${api.defaults.baseURL}/public/booking/appointments/${token}`,
    )
    return data
  },
  async cancel(token: string): Promise<PublicAppointment> {
    const { data } = await axios.post<PublicAppointment>(
      `${api.defaults.baseURL}/public/booking/appointments/${token}/cancel`,
      {},
    )
    return data
  },
  logoUrl(bookingToken: string) {
    return `${api.defaults.baseURL}/public/booking/${bookingToken}/logo`
  },
}

export const publicQuotesApi = {
  async get(token: string): Promise<PublicQuote> {
    const { data } = await axios.get<PublicQuote>(
      `${api.defaults.baseURL}/public/quotes/${token}`,
    )
    return data
  },
  async respond(token: string, approve: boolean, note?: string): Promise<PublicQuote> {
    const { data } = await axios.post<PublicQuote>(
      `${api.defaults.baseURL}/public/quotes/${token}/respond`,
      { approve, note },
    )
    return data
  },
  pdfUrl(token: string) {
    return `${api.defaults.baseURL}/public/quotes/${token}/pdf`
  },
}

export const salesApi = {
  async list(query: {
    branchId?: string
    customerId?: string
    workOrderId?: string
    /** Todo lo que se le hizo a un vehículo: órdenes facturadas y servicios rápidos. */
    vehicleId?: string
    from?: string
    to?: string
    includeVoided?: boolean
    onlyUnpaid?: boolean
    /** Cliente, a nombre de quién salió, número de venta o número de orden. */
    search?: string
    /** `true` solo vencidas, `false` solo las que aún no vencen, omitido todas. */
    overdue?: boolean
    /** Solo los trabajos cuya garantía sigue viva. */
    onlyUnderWarranty?: boolean
    page?: number
    pageSize?: number
  } = {}) {
    const { data } = await api.get<Paged<SaleListItem>>('/api/sales', { params: params(query) })
    return data
  },
  async get(id: string) {
    const { data } = await api.get<SaleDetail>(`/api/sales/${id}`)
    return data
  },
  /** Venta directa de mostrador. Descuenta los repuestos de la bodega. */
  async create(body: {
    branchId: string
    customerId?: string
    paymentMethod: PaymentMethod
    notes?: string
    lines: {
      lineType: number
      partId?: string | null
      laborServiceId?: string | null
      description?: string
      quantity: number
      unitPrice?: number
      discount?: number
    }[]
    /** Consume un número del rango autorizado por el SAR. Sin CAI la venta no lleva ISV. */
    fiscal?: boolean
    /** RTN para esta factura. Vacío = el de la ficha del cliente. */
    customerTaxId?: string
    /** A nombre de quién sale. Vacío = el de la ficha, o el nombre del cliente. */
    customerName?: string
    /** De qué vehículo es el trabajo: lo que convierte la venta en un servicio rápido. */
    vehicleId?: string
    /** Días de garantía. Omitido toma el del taller; cero es sin garantía. */
    warrantyDays?: number
    /** Bodegaje ya calculado y revisado: el sistema lo propone, nunca lo cobra solo. */
    storageCharge?: number
    storageDays?: number
  }) {
    const { data } = await api.post<SaleDetail>('/api/sales', body)
    return data
  },
  /** Factura lo trabajado en la orden y, si se pide, la marca como entregada. */
  async closeWorkOrder(body: {
    workOrderId: string
    paymentMethod: PaymentMethod
    notes?: string
    includeLabor?: boolean
    /** Cobra la mano de obra de esta cotización en vez de la de los pasos. */
    laborFromQuoteId?: string | null
    markAsDelivered?: boolean
    /** Solo a crédito: fecha acordada de pago. */
    dueDate?: string
    /** Lo que el cliente deja al recoger. Omitido = paga todo. */
    initialPayment?: number
    /** Consume un número del rango autorizado por el SAR. */
    fiscal?: boolean
    /** RTN para esta factura. Vacío = el de la ficha del cliente. */
    customerTaxId?: string
    /** A nombre de quién sale. Vacío = el de la ficha, o el nombre del cliente. */
    customerName?: string
    /** Cuándo le toca el próximo servicio. Vacío = este trabajo no se repite. */
    nextServiceAt?: string
    nextServiceMileage?: number
    /** Cobra también lo comprado en casa de repuestos: solo si esa factura salió al taller. */
    includeOutsideParts?: boolean
    /** Días de garantía. Omitido toma el del taller; cero es sin garantía. */
    warrantyDays?: number
    /** Bodegaje ya calculado y revisado: el sistema lo propone, nunca lo cobra solo. */
    storageCharge?: number
    storageDays?: number
  }) {
    const { data } = await api.post<SaleDetail>('/api/sales/close-work-order', body)
    return data
  },
  /** Un abono a una venta con saldo. Nunca por encima de lo que falta. */
  /**
   * Le crea un Dueño a un taller que ya existe: el rescate cuando se quedó sin nadie que
   * pueda entrar. La contraseña vuelve una sola vez, igual que en el alta.
   */
  async createOwner(
    id: string,
    body: { email: string; fullName: string; password?: string | null },
  ): Promise<CreatedTenant> {
    const { data } = await api.post<CreatedTenant>(`/api/platform/tenants/${id}/owner`, body)
    return data
  },
  async registerPayment(id: string, body: {
    amount: number
    method: PaymentMethod
    paidAt?: string
    reference?: string
    notes?: string
  }) {
    const { data } = await api.post<SaleDetail>(`/api/sales/${id}/payments`, body)
    return data
  },
  /** Borra un abono mal capturado. Para devolver dinero se anula la venta. */
  async removePayment(id: string, paymentId: string) {
    const { data } = await api.delete<SaleDetail>(`/api/sales/${id}/payments/${paymentId}`)
    return data
  },
  /**
   * Anula con su motivo. `paymentsNote` es obligatorio cuando la venta ya tenía abonos
   * cobrados: qué se hizo con ese dinero. El servidor lo exige, y también el plazo —mismo mes
   * fiscal con CAI, treinta días sin él—, que vuelve como 409 con el mensaje ya escrito.
   */
  async void(id: string, reason: string, paymentsNote?: string) {
    const { data } = await api.post<SaleDetail>(`/api/sales/${id}/void`, {
      reason,
      paymentsNote: paymentsNote?.trim() || null,
    })
    return data
  },
  /** La factura en PDF, para imprimirla o mandarla por WhatsApp. */
  async downloadPdf(id: string, number: string) {
    await download(`/api/sales/${id}/pdf`, `${number}.pdf`)
  },
  /**
   * La carta de venta del vehículo, para el traspaso. Solo existe en los talleres que venden
   * vehículos: en los demás el servidor contesta 404.
   */
  async downloadLetter(id: string, number: string) {
    await download(`/api/sales/${id}/carta.pdf`, `Carta de venta ${number}.pdf`)
  },
}

export const reportsApi = {
  async revenue(query: {
    from?: string
    to?: string
    groupBy?: RevenueGrouping
    branchId?: string
    technicianId?: string
  } = {}) {
    const { data } = await api.get<RevenueReport>('/api/reports/revenue', { params: params(query) })
    return data
  },
  /** Cuánto tarda cada técnico. Sale de los tramos del cronómetro, no de la hora de reloj. */
  async technicianTime(query: {
    from?: string
    to?: string
    branchId?: string
    technicianId?: string
  }): Promise<TechnicianTimeReport> {
    const { data } = await api.get<TechnicianTimeReport>('/api/reports/technician-time', {
      params: query,
    })
    return data
  },
  async dashboard(branchId?: string) {
    const { data } = await api.get<Dashboard>('/api/reports/dashboard', {
      params: params({ branchId }),
    })
    return data
  },
  async downloadCsv(query: {
    from?: string
    to?: string
    groupBy?: RevenueGrouping
    branchId?: string
    technicianId?: string
  }) {
    await download('/api/reports/revenue.csv', 'ingresos.csv', params(query))
  },
  /** El libro de ventas de un mes, para el contador. */
  async downloadSalesBook(query: { year: number; month: number; branchId?: string }) {
    await download(
      '/api/reports/sales-book.csv',
      `Libro de ventas ${query.year}-${String(query.month).padStart(2, '0')}.csv`,
      params(query),
    )
  },
  /** Lo cobrado en un día. Sin fecha, hoy. */
  async cashClose(query: { date?: string; branchId?: string } = {}) {
    const { data } = await api.get<CashClose>('/api/reports/cash-close', {
      params: params(query),
    })
    return data
  },
  async downloadCashClosePdf(query: { date?: string; branchId?: string }, day: string) {
    await download('/api/reports/cash-close.pdf', `Cierre de caja ${day}.pdf`, params(query))
  },
}

export const notificationsApi = {
  async list(query: { onlyUnread?: boolean; page?: number; pageSize?: number } = {}) {
    const { data } = await api.get<Paged<Notification>>('/api/notifications', {
      params: params(query),
    })
    return data
  },
  async unreadCount(): Promise<number> {
    const { data } = await api.get<{ unread: number }>('/api/notifications/unread-count')
    return data.unread
  },
  async markRead(id: string) {
    await api.post(`/api/notifications/${id}/read`)
  },
  async markAllRead() {
    await api.post('/api/notifications/read-all')
  },
}

/**
 * Reclamos. Solo el Dueño: decidir si algo entra en garantía no es de quien hizo el trabajo.
 */
export const claimsApi = {
  async list(query: {
    status?: ClaimStatus
    onlyOpen?: boolean
    customerId?: string
    from?: string
    to?: string
    page?: number
    pageSize?: number
  } = {}) {
    const { data } = await api.get<Paged<ClaimListItem>>('/api/claims', { params: params(query) })
    return data
  },
  async get(id: string) {
    const { data } = await api.get<ClaimDetail>(`/api/claims/${id}`)
    return data
  },
  async create(body: { saleId: string; reason: string }) {
    const { data } = await api.post<ClaimDetail>('/api/claims', body)
    return data
  },
  /** Lo cierra. Con `openRepairOrder` abre la orden de la reparación, ligada al reclamo. */
  async resolve(
    id: string,
    body: { status: ClaimStatus; resolution: string; openRepairOrder?: boolean },
  ) {
    const { data } = await api.post<ClaimDetail>(`/api/claims/${id}/resolve`, body)
    return data
  },
  async reopen(id: string) {
    const { data } = await api.post<ClaimDetail>(`/api/claims/${id}/reopen`)
    return data
  },
  /**
   * Abre la orden con la que se va a reparar, y deja el reclamo abierto. Si la cubre la
   * garantía se decide después, en esa orden, con el diagnóstico hecho.
   */
  async openRepairOrder(id: string) {
    const { data } = await api.post<ClaimDetail>(`/api/claims/${id}/repair-order`)
    return data
  },
}

/** Gastos y estado de resultados. Solo el Dueño. */
export const expensesApi = {
  async list(query: {
    branchId?: string
    category?: ExpenseCategory
    from?: string
    to?: string
    search?: string
    page?: number
    pageSize?: number
  } = {}) {
    const { data } = await api.get<Paged<Expense>>('/api/expenses', { params: params(query) })
    return data
  },
  async create(body: SaveExpense) {
    const { data } = await api.post<Expense>('/api/expenses', body)
    return data
  },
  async update(id: string, body: SaveExpense) {
    const { data } = await api.put<Expense>(`/api/expenses/${id}`, body)
    return data
  },
  async remove(id: string) {
    await api.delete(`/api/expenses/${id}`)
  },
  /** Sin fechas, el mes corriente. */
  async incomeStatement(query: {
    from?: string
    to?: string
    branchId?: string
    comparePrevious?: boolean
  } = {}) {
    const { data } = await api.get<IncomeStatement>('/api/expenses/income-statement', {
      params: params(query),
    })
    return data
  },
}

/**
 * La lectura del negocio. Solo el Dueño: es un reporte sobre su negocio y sobre su gente.
 */
export const businessReadingsApi = {
  async list() {
    const { data } = await api.get<BusinessReadingListItem[]>('/api/assistant/business-readings')
    return data
  },
  async get(id: string) {
    const { data } = await api.get<BusinessReading>(`/api/assistant/business-readings/${id}`)
    return data
  },
  /**
   * Arma la del periodo cerrado. Si ya existe devuelve la que hay sin volver a llamar al
   * modelo, y sin volumen responde 200 con el motivo en `message`.
   */
  async generate(kind: 1 | 2) {
    const { data } = await api.post<BusinessReading>(
      `/api/assistant/business-readings?kind=${kind}`,
    )
    return data
  },
  /**
   * Pasa por `download` y no por un enlace suelto: la ruta pide sesión, y un `<a href>` la
   * abre en una pestaña nueva que no manda la cabecera Authorization. Eso daba un 401.
   */
  async downloadPdf(id: string, nombre: string) {
    await download(`/api/assistant/business-readings/${id}/pdf`, `${nombre}.pdf`)
  },
}

export const tenantApi = {
  async get(): Promise<TenantSettings> {
    const { data } = await api.get<TenantSettings>('/api/tenant')
    return data
  },
  async update(body: {
    name: string
    legalName: string | null
    taxId: string | null
    phone: string | null
    email: string | null
    address: string | null
    defaultTaxRate: number
    /** Si los precios del catálogo ya llevan el ISV adentro. */
    pricesIncludeTax: boolean
    defaultPhoneCountryCode: string | null
    defaultWarrantyDays: number
    techniciansSeePrices: boolean
    chargesStorage: boolean
    storageFreeDays: number
    storageDailyRate: number
    /** Si el enlace público de citas recibe solicitudes. */
    bookingEnabled: boolean
    /** Los pasos opcionales que usa el taller, como máscara. Omitirlo deja los que había. */
    workOrderSteps?: number
  }): Promise<TenantSettings> {
    const { data } = await api.put<TenantSettings>('/api/tenant', body)
    return data
  },
  /**
   * El logo sí pasa por la API, al revés que las fotos: es un archivo pequeño que se sube
   * una vez, y el servidor lo valida y lo normaliza a PNG de 512 px.
   */
  async setLogo(file: File): Promise<TenantSettings> {
    const form = new FormData()
    form.append('file', file)

    // Sin Content-Type explícito: axios le pone el boundary que necesita el multipart.
    const { data } = await api.post<TenantSettings>('/api/tenant/logo', form, {
      headers: { 'Content-Type': undefined },
    })
    return data
  },
  async removeLogo(): Promise<TenantSettings> {
    const { data } = await api.delete<TenantSettings>('/api/tenant/logo')
    return data
  },
  /** El afiche del enlace de citas, para imprimirlo y pegarlo en el mostrador. */
  async downloadBookingPoster() {
    await download('/api/tenant/booking-poster.pdf', 'afiche-citas.pdf')
  },

  async fiscalRanges(): Promise<FiscalRange[]> {
    const { data } = await api.get<FiscalRange[]>('/api/tenant/fiscal-ranges')
    return data
  },
  /** Registrar uno nuevo desactiva el que la sucursal tuviera: el SAR autoriza uno a la vez. */
  async saveFiscalRange(body: {
    branchId: string
    cai: string
    establishmentCode: string
    pointOfSaleCode: string
    documentType: string
    rangeStart: number
    rangeEnd: number
    issueDeadline: string
  }): Promise<FiscalRange> {
    const { data } = await api.post<FiscalRange>('/api/tenant/fiscal-ranges', body)
    return data
  },
  async deactivateFiscalRange(id: string) {
    await api.delete(`/api/tenant/fiscal-ranges/${id}`)
  },
}

/**
 * Lo nuestro: los talleres como clientes y su mensualidad. Solo responde al perfil Plataforma;
 * a cualquier otro le devuelve 403.
 */
export const platformApi = {
  /**
   * Corre el repaso de avisos del calendario ahora, sin esperar a la mañana. Lo que ya se
   * avisó no se repite, así que tocarlo de más no le suena el teléfono a nadie dos veces.
   */
  async repasoDeAvisos(): Promise<void> {
    await api.post('/api/platform/repaso-de-avisos')
  },
  async list(): Promise<PlatformTenant[]> {
    const { data } = await api.get<PlatformTenant[]>('/api/platform/tenants')
    return data
  },
  /**
   * El uso de cada taller en los últimos `days` días. El que menos se mueve sale primero: es
   * la lista de a quién hay que llamar.
   */
  async usage(days = 30): Promise<PlatformUsage[]> {
    const { data } = await api.get<PlatformUsage[]>('/api/platform/usage', { params: { days } })
    return data
  },
  /**
   * Lo cobrado en el mes: la suma de los pagos que entraron y no se anularon. Se cuenta por
   * el día en que el taller pagó, que es lo que hace que cuadre con el banco.
   */
  async collected(year?: number, month?: number): Promise<Collected> {
    const { data } = await api.get<Collected>('/api/platform/collected', { params: { year, month } })
    return data
  },
  async get(id: string): Promise<PlatformTenantDetail> {
    const { data } = await api.get<PlatformTenantDetail>(`/api/platform/tenants/${id}`)
    return data
  },
  /** La contraseña del Dueño vuelve una sola vez: hay que entregarla en el momento. */
  async create(body: {
    name: string
    legalName?: string | null
    /** El RTN del taller: lo que lleva impreso la factura de su mensualidad. */
    taxId?: string | null
    email?: string | null
    ownerEmail: string
    ownerName: string
    branchName: string
    branchCode?: string | null
    city?: string | null
    address?: string | null
    phone?: string | null
    /** Qué plan contrata. De él salen la cuota sugerida, el tope de técnicos y el diagnóstico. */
    plan: SubscriptionPlan
    monthlyFee: number
    paidThrough?: string | null
    /** Vacía: el servidor genera una y la devuelve una sola vez. */
    password?: string | null
    /** Con qué trabaja el taller. Se decide aquí: el Dueño no lo cambia desde su panel. */
    worksWith?: WorkshopKind
  }): Promise<CreatedTenant> {
    const { data } = await api.post<CreatedTenant>('/api/platform/tenants', body)
    return data
  },
  /**
   * Le crea un Dueño a un taller que ya existe: el rescate cuando se quedó sin nadie que
   * pueda entrar. La contraseña vuelve una sola vez, igual que en el alta.
   */
  async createOwner(
    id: string,
    body: { email: string; fullName: string; password?: string | null },
  ): Promise<CreatedTenant> {
    const { data } = await api.post<CreatedTenant>(`/api/platform/tenants/${id}/owner`, body)
    return data
  },
  /** Los usuarios del taller: con quién se está hablando cuando llama a soporte. */
  async users(id: string) {
    const { data } = await api.get<PlatformUser[]>(`/api/platform/tenants/${id}/users`)
    return data
  },
  /**
   * Contraseña nueva para un usuario del taller. Último recurso: lo normal es que el Dueño
   * se la cambie a su gente. Existe porque cuando el que no puede entrar es el Dueño, no hay
   * nadie dentro de ese taller que pueda ayudarlo. Vuelve una sola vez.
   */
  async resetUserPassword(id: string, userId: string, password?: string | null) {
    const { data } = await api.post<{ email: string; password: string }>(
      `/api/platform/tenants/${id}/users/${userId}/password`,
      { password: password || null },
    )
    return data
  },
  async registerPayment(
    id: string,
    body: {
      amount: number
      paidOn?: string | null
      method?: string | null
      reference?: string | null
      months: number
      note?: string | null
      /** Si el pago deja documento. Verdadero salvo que ya se haya facturado por fuera. */
      invoice?: boolean
      /** Con CAI. Sin rango vigente el servidor lo niega en vez de emitir un comprobante. */
      fiscal?: boolean
      /** Vacío factura una sola línea «Mensualidad» por el neto de lo que entró. */
      lines?: { description: string; quantity: number; unitPrice: number }[]
    },
  ): Promise<PlatformTenantDetail> {
    const { data } = await api.post<PlatformTenantDetail>(
      `/api/platform/tenants/${id}/payments`,
      body,
    )
    return data
  },
  /** Corrige la ficha del taller: nombre, razón social, RTN y contactos. */
  async updateTenant(
    id: string,
    body: {
      name: string
      legalName?: string | null
      taxId?: string | null
      phone?: string | null
      email?: string | null
      address?: string | null
    },
  ): Promise<PlatformTenant> {
    const { data } = await api.put<PlatformTenant>(`/api/platform/tenants/${id}`, body)
    return data
  },
  /** Anula un pago registrado por error. No se borra: el historial de cobro se conserva. */
  async voidPayment(id: string, paymentId: string, reason: string): Promise<PlatformTenantDetail> {
    const { data } = await api.post<PlatformTenantDetail>(
      `/api/platform/tenants/${id}/payments/${paymentId}/void`,
      { reason },
    )
    return data
  },
  async billingSettings(): Promise<PlatformSettings> {
    const { data } = await api.get<PlatformSettings>('/api/platform/billing/settings')
    return data
  },
  async saveBillingSettings(body: {
    name: string
    legalName?: string | null
    taxId?: string | null
    phone?: string | null
    email?: string | null
    address?: string | null
    defaultTaxRate: number
    pricesIncludeTax: boolean
    invoicePrefix: string
  }): Promise<PlatformSettings> {
    const { data } = await api.put<PlatformSettings>('/api/platform/billing/settings', body)
    return data
  },
  /** Registra el CAI nuevo del SAR. El anterior queda dado de baja. */
  async saveFiscalRange(body: {
    cai: string
    establishmentCode: string
    pointOfSaleCode: string
    documentType: string
    rangeStart: number
    rangeEnd: number
    issueDeadline: string
  }): Promise<PlatformSettings> {
    const { data } = await api.post<PlatformSettings>('/api/platform/billing/fiscal-range', body)
    return data
  },
  /** Los servicios que cobramos, con cuántos documentos lleva cada uno. */
  async products(): Promise<PlatformProduct[]> {
    const { data } = await api.get<PlatformProduct[]>('/api/platform/billing/products')
    return data
  },
  async saveProduct(
    id: string | null,
    body: { name: string; isActive?: boolean },
  ): Promise<PlatformProduct> {
    const { data } = id
      ? await api.put<PlatformProduct>(`/api/platform/billing/products/${id}`, body)
      : await api.post<PlatformProduct>('/api/platform/billing/products', body)
    return data
  },
  /**
   * Le da una llave nueva al servicio y deja la anterior sin valor. **Vuelve en claro una sola
   * vez**: después solo queda su hash.
   */
  async rotateProductKey(id: string): Promise<{ productId: string; name: string; apiKey: string }> {
    const { data } = await api.post<{ productId: string; name: string; apiKey: string }>(
      `/api/platform/billing/products/${id}/key`,
    )
    return data
  },
  /** Los documentos emitidos: por número, por cliente o por RTN. */
  async invoices(query: {
    search?: string
    productId?: string
    from?: string
    to?: string
    onlyVoided?: boolean
    page?: number
    pageSize?: number
  }): Promise<Paged<InvoiceListItem>> {
    const { data } = await api.get<Paged<InvoiceListItem>>('/api/platform/billing/invoices', {
      params: params(query),
    })
    return data
  },
  /** Emite a mano: el servicio sin integrar y la factura suelta. Consume un número igual. */
  async issueByHand(body: {
    productId: string
    customer: { name: string; legalName?: string | null; taxId?: string | null }
    lines: { description: string; quantity: number; unitPrice: number }[]
    fiscal?: boolean
    issuedOn?: string | null
    paymentReference?: string | null
    externalCustomerRef?: string | null
    note?: string | null
  }): Promise<SubscriptionInvoice> {
    const { data } = await api.post<SubscriptionInvoice>(
      '/api/platform/billing/invoices',
      body,
    )
    return data
  },
  /** El libro de ventas del mes, con sus totales y los números que faltan. */
  /**
   * Lo que entró en el año por los tres servicios, mes a mes. Es el control propio: entran
   * los comprobantes y se suma el neto, sin el ISV.
   */
  async income(year: number): Promise<Income> {
    const { data } = await api.get<Income>('/api/platform/billing/income', { params: { year } })
    return data
  },
  async salesBook(year: number, month: number, productId?: string): Promise<SalesBook> {
    const { data } = await api.get<SalesBook>('/api/platform/billing/sales-book', {
      params: params({ year, month, productId }),
    })
    return data
  },
  /** El mismo libro en Excel, que es como lo quiere el contador. */
  salesBookSheet(year: number, month: number, productId?: string) {
    const query = new URLSearchParams({ year: String(year), month: String(month) })
    if (productId) query.set('productId', productId)

    return download(
      `/api/platform/billing/sales-book.xlsx?${query}`,
      `Libro de ventas ${year}-${String(month).padStart(2, '0')}.xlsx`,
    )
  },
  async invoice(id: string): Promise<SubscriptionInvoice> {
    const { data } = await api.get<SubscriptionInvoice>(`/api/platform/billing/invoices/${id}`)
    return data
  },
  /** Baja el PDF del documento para mandárselo al taller. */
  invoicePdf(id: string, number: string) {
    return download(`/api/platform/billing/invoices/${id}.pdf`, `${number}.pdf`)
  },
  async voidInvoice(id: string, reason: string): Promise<SubscriptionInvoice> {
    const { data } = await api.post<SubscriptionInvoice>(
      `/api/platform/billing/invoices/${id}/void`,
      { reason },
    )
    return data
  },
  /**
   * Le emite el documento a un pago que se registró sin él. Consume un número igual que
   * cualquier otra emisión.
   */
  async issuePaymentInvoice(
    tenantId: string,
    paymentId: string,
    body: { fiscal?: boolean },
  ): Promise<PlatformTenantDetail> {
    const { data } = await api.post<PlatformTenantDetail>(
      `/api/platform/tenants/${tenantId}/payments/${paymentId}/invoice`,
      body,
    )
    return data
  },
  /** Acuerdo de pago: el taller sigue trabajando hasta la fecha acordada aunque deba. */
  /** Meses regalados al taller que no puede pagar: sin dinero y sin documento. */
  async grantCourtesy(
    id: string,
    body: { months: number; reason: string },
  ): Promise<PlatformTenantDetail> {
    const { data } = await api.post<PlatformTenantDetail>(
      `/api/platform/tenants/${id}/courtesy`,
      body,
    )
    return data
  },
  async setAgreement(id: string, body: { unblockedThrough: string; note?: string | null }) {
    const { data } = await api.put<PlatformTenant>(
      `/api/platform/tenants/${id}/agreement`,
      body,
    )
    return data
  },
  async clearAgreement(id: string) {
    const { data } = await api.delete<PlatformTenant>(`/api/platform/tenants/${id}/agreement`)
    return data
  },
  async updateSubscription(
    id: string,
    body: {
      /** Cambiarlo reescribe el tope de técnicos y el diagnóstico con los del plan nuevo. */
      plan: SubscriptionPlan
      monthlyFee: number
      paidThrough?: string | null
      graceDays: number
      /** Null es sin tope. Se ignora si el plan cambia en esta misma llamada. */
      technicianLimit?: number | null
      /** Tope de sucursales activas. Null es sin tope. */
      branchLimit?: number | null
      diagnosticsEnabled?: boolean
      /** El asistente va aparte del diagnóstico: aquel es el del escáner. */
      assistantEnabled?: boolean
      assistantCreditsPerMonth?: number
      assistantCreditsPerDay?: number
      /** Tope de gasto en lempiras al mes. El taller no lo ve. */
      assistantMonthlyCapHnl?: number
      /** El armado de motos. No se reescribe al cambiar de plan: no sale de ninguno. */
      assemblyEnabled?: boolean
      /** Si vende vehículos. Como el armado: por contrato, no por plan. */
      vehicleSalesEnabled?: boolean
    },
  ) {
    const { data } = await api.put<PlatformTenant>(
      `/api/platform/tenants/${id}/subscription`,
      body,
    )
    return data
  },
  /** Corrige con qué trabaja el taller: el error de dedo del día del alta. */
  async setWorksWith(id: string, worksWith: WorkshopKind) {
    const { data } = await api.put<PlatformTenant>(
      `/api/platform/tenants/${id}/works-with`,
      { worksWith },
    )
    return data
  },
  /** Suspender corta el acceso entero: el taller ni entra. Es el último recurso. */
  async suspend(id: string) {
    const { data } = await api.post<PlatformTenant>(`/api/platform/tenants/${id}/suspend`)
    return data
  },
  async reactivate(id: string) {
    const { data } = await api.post<PlatformTenant>(`/api/platform/tenants/${id}/reactivate`)
    return data
  },
}

/**
 * El catálogo del contrato de armado de motos. Responde 404 entero en el taller que no lo
 * tiene contratado, que es la mayoría.
 */
export const assemblyApi = {
  async contractors() {
    const { data } = await api.get<AssemblyContractor[]>('/api/assembly/contractors')
    return data
  },
  async settings() {
    const { data } = await api.get<{ expensePerMotorcycle: number }>('/api/assembly/settings')
    return data
  },
  async saveSettings(expensePerMotorcycle: number) {
    const { data } = await api.put<{ expensePerMotorcycle: number }>('/api/assembly/settings', {
      expensePerMotorcycle,
    })
    return data
  },
  async createContractor(body: { name: string; notes: string | null; branchId?: string | null }) {
    const { data } = await api.post<AssemblyContractor>('/api/assembly/contractors', body)
    return data
  },
  async updateContractor(
    id: string,
    body: { name: string; notes: string | null; isActive: boolean; branchId?: string | null },
  ) {
    const { data } = await api.put<AssemblyContractor>(`/api/assembly/contractors/${id}`, body)
    return data
  },
  /** La tabla entera de un contratista: reemplaza lo que había. */
  async saveRates(
    id: string,
    rates: { modelId: string; charge: number; technicianPay: number }[],
  ) {
    const { data } = await api.put<AssemblyContractor>(
      `/api/assembly/contractors/${id}/rates`,
      { rates },
    )
    return data
  },
  async models() {
    const { data } = await api.get<AssemblyModel[]>('/api/assembly/models')
    return data
  },
  async createModel(name: string, vinPrefix?: string) {
    const { data } = await api.post<AssemblyModel>('/api/assembly/models', { name, vinPrefix })
    return data
  },
  async updateModel(id: string, name: string, isActive: boolean, vinPrefix?: string | null) {
    const { data } = await api.put<AssemblyModel>(`/api/assembly/models/${id}`, {
      name,
      isActive,
      vinPrefix,
    })
    return data
  },
  async warehouses() {
    const { data } = await api.get<AssemblyWarehouse[]>('/api/assembly/warehouses')
    return data
  },
  async createWarehouse(name: string) {
    const { data } = await api.post<AssemblyWarehouse>('/api/assembly/warehouses', { name })
    return data
  },
  async updateWarehouse(id: string, name: string, isActive: boolean) {
    const { data } = await api.put<AssemblyWarehouse>(`/api/assembly/warehouses/${id}`, {
      name,
      isActive,
    })
    return data
  },
}

/** Lo que el dueño filtra cuando va a facturar o a pagar. */
export type AssemblyFilter = {
  from?: string
  to?: string
  contractorId?: string
  technicianUserId?: string
  warehouseId?: string
  modelId?: string
  onlyUnbilled?: boolean
  onlyUnpaid?: boolean
  serial?: string
  page?: number
  pageSize?: number
}

/**
 * El lado del dueño del armado de motos: revisar, corregir, cerrar cortes y bajar reportes.
 *
 * Todo esto lleva el cobro al contratista, así que todo es de quien manda. El técnico tiene
 * su propia puerta en la app y por ahí ese número no sale.
 */
export const assemblyAdminApi = {
  /**
   * Registrar una moto desde el panel: la que el técnico reportó por teléfono, y la que se
   * carga mientras se prueba el módulo sin andar saltando al celular.
   */
  async register(body: {
    serial: string
    modelId: string
    contractorId: string
    warehouseId: string
    technicianUserId?: string
    assembledOn?: string
    branchId?: string
    notes?: string
  }) {
    const { data } = await api.post<{ id: string; serial: string }>(
      '/api/assembly/motorcycles',
      body,
    )
    return data
  },
  /** Qué modelo suele llevar una serie así, aprendido de lo ya registrado. */
  async guessModel(serial: string) {
    const { data } = await api.get<{ modelId: string | null; modelName: string | null; seenBefore: number }>(
      '/api/assembly/motorcycles/guess-model',
      { params: { serial } },
    )
    return data
  },
  async list(filtro: AssemblyFilter = {}) {
    const { data } = await api.get<AssemblyPage>('/api/assembly/admin/motorcycles', {
      params: params(filtro),
    })
    return data
  },
  async correct(
    id: string,
    body: {
      serial: string
      modelId: string
      contractorId: string
      warehouseId: string
      technicianUserId: string
      assembledOn: string
      notes?: string | null
      charge?: number | null
      technicianPay?: number | null
    },
  ) {
    const { data } = await api.put<AssemblyRow>(`/api/assembly/admin/motorcycles/${id}`, body)
    return data
  },
  async remove(id: string) {
    await api.delete(`/api/assembly/admin/motorcycles/${id}`)
  },
  /** Lo facturado y lo cobrado del armado en un rango, más lo que sigue por cobrar hoy. */
  async income(from: string, to: string) {
    const { data } = await api.get<AssemblyIncome>('/api/assembly/admin/income', {
      params: { from, to },
    })
    return data
  },
  async technicians() {
    const { data } = await api.get<{ id: string; name: string }[]>(
      '/api/assembly/admin/technicians',
    )
    return data
  },
  async settlements() {
    const { data } = await api.get<AssemblySettlement[]>('/api/assembly/admin/settlements')
    return data
  },
  /** Cerrar un corte congela lo que incluyó: es lo que impide cobrar o pagar dos veces. */
  async close(body: {
    kind: AssemblySettlementKind
    from: string
    to: string
    contractorId?: string
    technicianUserId?: string
    reference?: string
    /** Lo que de verdad se le paga, si no es la suma de sus motos. Solo en corte de pago. */
    total?: number
  }) {
    const { data } = await api.post<AssemblySettlement>('/api/assembly/admin/settlements', body)
    return data
  },
  /**
   * La hoja de un corte ya cerrado: exactamente las motos que entraron en el. Es la que se le
   * manda al contratista, y la que se vuelve a sacar el dia que discuta la factura.
   */
  async downloadSettlement(id: string, formato: 'xlsx' | 'pdf', nombre: string) {
    await download(`/api/assembly/admin/settlements/${id}/report.${formato}`, `${nombre}.${formato}`)
  },
  /** Anotar que el contratista pago esa factura. Cerrar el corte era facturar, no cobrar. */
  async collect(id: string, body: { on?: string; reference?: string }) {
    const { data } = await api.post<AssemblySettlement>(
      `/api/assembly/admin/settlements/${id}/collect`,
      body,
    )
    return data
  },
  /** Quitarle el cobro: se anoto por error, o el cheque reboto. */
  async uncollect(id: string) {
    const { data } = await api.delete<AssemblySettlement>(
      `/api/assembly/admin/settlements/${id}/collect`,
    )
    return data
  },
  /** Reabrirlo suelta las motos. Es la única manera honesta de corregir un corte. */
  async reopen(id: string) {
    await api.delete(`/api/assembly/admin/settlements/${id}`)
  },
  async payReport(filtro: AssemblyFilter = {}) {
    const { data } = await api.get<AssemblyPayReport>('/api/assembly/admin/reports/pay', {
      params: params(filtro),
    })
    return data
  },
  async downloadBilling(filtro: AssemblyFilter, formato: 'xlsx' | 'pdf', nombre: string) {
    await download(`/api/assembly/admin/reports/billing.${formato}`, `${nombre}.${formato}`, params(filtro))
  },
  /**
   * El reporte del taller: cobro, pago, gasto y lo que queda. No sale de la oficina —ni el
   * contratista ni el técnico tienen por qué ver lo que el taller gana con ellos—.
   */
  async downloadShop(filtro: AssemblyFilter, formato: 'xlsx' | 'pdf', nombre: string) {
    await download(`/api/assembly/admin/reports/shop.${formato}`, `${nombre}.${formato}`, params(filtro))
  },
  async downloadPay(filtro: AssemblyFilter, formato: 'xlsx' | 'pdf', nombre: string) {
    await download(`/api/assembly/admin/reports/pay.${formato}`, `${nombre}.${formato}`, params(filtro))
  },
  /** El Excel de antes. Con `apply` en false solo enseña qué entraría. */
  async import(file: File, contractorId: string, apply: boolean) {
    const body = new FormData()
    body.append('file', file)

    const { data } = await api.post<AssemblyImportPreview>('/api/assembly/admin/import', body, {
      params: { contractorId, apply },
    })
    return data
  },
}
