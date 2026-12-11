// Espejo de los DTOs de Garaj.Application. A partir de la Fase 1 conviene generarlos desde
// el OpenAPI del backend (`openapi-typescript`) para que no se desincronicen.

import type { WorkshopKind } from '@/types/domain'

export const Roles = {
  Owner: 'Owner',
  /** Encargado de sucursal: manda en la suya como el Dueño manda en el taller. */
  Manager: 'Manager',
  Technician: 'Technician',
  Customer: 'Customer',
  /** Nosotros: damos de alta talleres y les cobramos. No pertenece a ningún taller. */
  Platform: 'Platform',
} as const

export type Role = (typeof Roles)[keyof typeof Roles]

export interface BranchSummary {
  id: string
  name: string
  code: string | null
}

export interface CurrentUser {
  id: string
  email: string
  fullName: string
  role: Role
  tenantId: string
  tenantName: string
  /** Ruta del logo del taller relativa a la base de la API, o null si no ha subido ninguno. */
  tenantLogoUrl: string | null
  branches: BranchSummary[]
  customerId: string | null
  /** Cómo va el taller con su mensualidad. Null salvo para el Dueño: el backend no lo manda. */
  subscription: SubscriptionInfo | null
  /**
   * Con qué trabaja el taller: vehículos o equipos. Viene en la sesión porque de aquí salen
   * las palabras de todas las pantallas, y la ficha del taller solo la lee el Dueño.
   */
  worksWith: WorkshopKind
  /**
   * Si este usuario ve precios. Falso solo para el técnico de un taller que los apagó: el
   * servidor ya se los quita de la respuesta, y la pantalla lo mira para no pintar «L 0.00»
   * donde iba un precio.
   */
  seesPrices: boolean
  /**
   * Si el taller tiene el asistente. Dice eso, no qué puede hacer cada quien con él: proponer
   * los pasos es de quien manda, preguntar es también del técnico. Al cliente le llega en
   * false siempre.
   */
  assistantEnabled: boolean
  /**
   * Si el taller tiene el armado de motos. El técnico también lo lleva: es él quien registra
   * la moto en la bodega. Lo que no ve es lo que el taller cobra, y eso no depende de este
   * interruptor sino de que ese número no salga del servidor cuando pregunta un técnico.
   */
  assemblyEnabled: boolean
  /**
   * Si el taller vende vehículos, y no solo los repara. De esto sale el botón de la carta de
   * venta. Solo lo llevan el Dueño y el Encargado: vender es del mostrador.
   */
  vehicleSalesEnabled: boolean
  /**
   * Los pasos opcionales que usa el taller, como máscara. Viene en la sesión por lo mismo que
   * `worksWith`: la ficha del taller solo la lee el Dueño y el Encargado también mueve
   * órdenes. Es la forma del camino que se pinta, no un permiso: lo que se puede hacer lo
   * decide el servidor en cada cambio de estado.
   */
  workOrderSteps: number
}

export type SubscriptionState = 'Active' | 'DueSoon' | 'Grace' | 'ReadOnly' | 'Suspended'

export interface SubscriptionInfo {
  state: SubscriptionState
  /** Si el taller puede registrar trabajo. En false, la API responde 402 a todo lo que escribe. */
  canWrite: boolean
  paidThrough: string | null
  daysLeft: number | null
  readOnlyOn: string | null
  agreementThrough: string | null
  agreementNote: string | null
  /** El texto ya redactado por el backend: los tres clientes dicen lo mismo. */
  message: string
}

export interface AuthResponse {
  accessToken: string
  refreshToken: string
  expiresAt: string
  user: CurrentUser
}

/** Forma del ProblemDetails que devuelve ExceptionHandlingMiddleware. */
export interface ProblemDetails {
  status: number
  title: string
  detail: string
  instance?: string
  /** Solo en los 500: la misma traza que quedó en el log del servidor. */
  traceId?: string
}
