<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { errorMessage } from '@/api/client'
import { quotesApi, serviceRequestsApi, usersApi } from '@/api/garaj'
import ErrorNote from '@/components/ErrorNote.vue'
import FilterBar from '@/components/FilterBar.vue'
import FilterChip from '@/components/FilterChip.vue'
import PeriodSelect from '@/components/PeriodSelect.vue'
import ViewTabs from '@/components/ViewTabs.vue'
import NewServiceRequestForm from '@/components/NewServiceRequestForm.vue'
import SkeletonList from '@/components/SkeletonList.vue'
import { useAuthStore } from '@/stores/auth'
import {
  SERVICE_REQUEST_STATUS_LABEL,
  ServiceRequestStatus,
  type ServiceRequest,
  type User,
} from '@/types/domain'
import { formatDate, relativeTime, whatsappLink } from '@/utils/format'

const router = useRouter()
const auth = useAuthStore()

const requests = ref<ServiceRequest[]>([])
const technicians = ref<User[]>([])
const loading = ref(false)
const error = ref('')
const busyId = ref<string | null>(null)

/** Filtro de fechas. Arranca en el mes: la bandeja de un taller con meses de uso es larga. */
const desde = ref('')

/**
 * Los que ya se convirtieron en orden salen de la lista por defecto: ese vehículo ya está
 * en el tablero, y la bandeja se llenaba de renglones que no piden nada.
 */
const verCerrados = ref(false)

const visibles = computed(() =>
  verCerrados.value
    ? requests.value
    : requests.value.filter(
        (r) =>
          r.status !== ServiceRequestStatus.Converted &&
          r.status !== ServiceRequestStatus.Rejected,
      ),
)

const cerrados = computed(() => requests.value.length - visibles.value.length)

/** Técnico elegido por requerimiento, para poder asignar en el mismo gesto que se aprueba. */
const chosenTechnician = ref<Record<string, string>>({})

/** El periodo lo pone el selector de la barra; aquí solo se guarda y se recarga. */
function cambiarPeriodo(rango: { desde: string; hasta: string }) {
  desde.value = rango.desde
  load()
}

async function load() {
  loading.value = true
  try {
    const result = await serviceRequestsApi.list({
      pageSize: 100,
      from: desde.value || undefined,
    })
    requests.value = result.items
  } catch (e) {
    error.value = errorMessage(e, 'No se pudieron cargar los requerimientos.')
  } finally {
    loading.value = false
  }
}

async function approve(request: ServiceRequest) {
  busyId.value = request.id
  error.value = ''

  try {
    const workOrderId = await serviceRequestsApi.approve(request.id, {
      assignedTechnicianId: chosenTechnician.value[request.id] || undefined,
    })
    // Aprobar lleva directo a la orden recién creada: es el siguiente paso natural.
    await router.push({ name: 'work-order', params: { id: workOrderId } })
  } catch (e) {
    error.value = errorMessage(e, 'No se pudo aprobar el requerimiento.')
  } finally {
    busyId.value = null
  }
}

/**
 * Cotizar la falla sin abrir orden: el cliente quiere saber cuánto le sale antes de dejar el
 * vehículo. El requerimiento se queda pendiente —todavía no entró nada al taller— y la
 * cotización queda amarrada a él, así que al convertirla después la bandeja se limpia sola.
 */
async function cotizar(request: ServiceRequest) {
  busyId.value = request.id
  error.value = ''

  try {
    const cotizacion = await quotesApi.create({
      customerId: request.customerId,
      branchId: request.branchId,
      ...(request.vehicleId
        ? { vehicleId: request.vehicleId }
        : request.asset
          ? { equipmentId: request.asset.id }
          : {}),
      serviceRequestId: request.id,
      reason: request.description,
    })

    await router.push({ name: 'quotes', query: { id: cotizacion.id } })
  } catch (e) {
    error.value = errorMessage(e, 'No se pudo crear la cotización.')
  } finally {
    busyId.value = null
  }
}

async function reject(request: ServiceRequest) {
  const reason = window.prompt(`Motivo del rechazo para ${request.customerName}:`)
  if (!reason?.trim()) return

  busyId.value = request.id
  try {
    await serviceRequestsApi.reject(request.id, reason.trim())
    await load()
  } catch (e) {
    error.value = errorMessage(e, 'No se pudo rechazar el requerimiento.')
  } finally {
    busyId.value = null
  }
}

function techniciansFor(request: ServiceRequest) {
  return technicians.value.filter((t) => t.isActive && t.branchIds.includes(request.branchId))
}

onMounted(async () => {
  // El técnico no puede listar usuarios: el catch deja la lista vacía y el selector de
  // asignación no se pinta, que es lo correcto porque tampoco puede aprobar.
  technicians.value = await usersApi.list('Technician').catch(() => [])
  await load()
})
</script>

<template>
  <section>
    <h1>Requerimientos</h1>
    <p class="muted">
      Los pendientes aparecen primero.
      <template v-if="!auth.isOwner"> El Dueño es quien los aprueba.</template>
    </p>

    <ViewTabs
      :pestanas="[
        { to: { name: 'work-orders' }, label: 'En el taller' },
        { to: { name: 'service-requests' }, label: 'Por recibir' },
      ]"
    />


    <FilterBar>
      <PeriodSelect inicial="mes" @cambio="cambiarPeriodo" />
      <FilterChip v-model="verCerrados" :cuantos="cerrados">
        Ver los ya recibidos
      </FilterChip>
    </FilterBar>

    <NewServiceRequestForm @created="load" />

    <ErrorNote v-if="error" :message="error" />
    <SkeletonList v-if="loading" :rows="4" variant="lista" />

    <ul class="list">
      <li v-for="request in visibles" :key="request.id" class="card">
        <div class="head">
          <div>
            <strong>{{ request.vehicleLabel }}</strong>
            <div class="muted small">
              {{ request.customerName }} · {{ request.branchName }} ·
              {{ relativeTime(request.createdAt) }}
            </div>
          </div>
          <span class="badge" :data-pending="request.status === ServiceRequestStatus.Pending">
            {{ SERVICE_REQUEST_STATUS_LABEL[request.status] }}
          </span>
        </div>

        <p class="description">{{ request.description }}</p>
        <p v-if="request.reportedSymptoms" class="muted small">
          Síntomas: {{ request.reportedSymptoms }}
        </p>
        <p v-if="request.preferredDate" class="muted small">
          Fecha preferida: {{ formatDate(request.preferredDate) }}
        </p>

        <p v-if="request.rejectionReason" class="rejected">
          Rechazado: {{ request.rejectionReason }}
        </p>

        <div v-if="auth.isOwner && request.status === ServiceRequestStatus.Pending" class="actions">
          <select v-model="chosenTechnician[request.id]">
            <option value="">Asignar después</option>
            <option v-for="t in techniciansFor(request)" :key="t.id" :value="t.id">
              {{ t.fullName }}
            </option>
          </select>

          <button type="button" :disabled="busyId === request.id" @click="approve(request)">
            Aprobar y abrir orden
          </button>
          <!-- El que primero quiere saber cuánto: se cotiza y el requerimiento espera. -->
          <button
            type="button"
            class="secondary"
            :disabled="busyId === request.id"
            @click="cotizar(request)"
          >
            Cotizar
          </button>
          <button
            type="button"
            class="secondary"
            :disabled="busyId === request.id"
            @click="reject(request)"
          >
            Rechazar
          </button>
          <a
            :href="whatsappLink(request.customerPhone, `Hola ${request.customerName}, recibimos su solicitud para ${request.vehicleLabel}.`)"
            target="_blank"
            rel="noopener"
          >
            WhatsApp
          </a>
        </div>

        <RouterLink
          v-else-if="request.workOrderId"
          :to="{ name: 'work-order', params: { id: request.workOrderId } }"
        >
          Ver orden {{ request.workOrderNumber }}
        </RouterLink>
      </li>
    </ul>

    <p v-if="!requests.length && !loading" class="muted">No hay requerimientos.</p>
  </section>
</template>

<style scoped>
.periods {
  display: flex;
  flex-wrap: wrap;
  gap: 0.375rem;
  margin: 0.75rem 0;
}

.chip {
  padding: 0.25rem 0.75rem;
  border: 1px solid var(--border);
  border-radius: 999px;
  background: var(--surface);
  color: var(--text-muted);
  font-size: 0.8125rem;
  cursor: pointer;
}

.chip.on {
  border-color: var(--accent);
  background: var(--accent);
  color: var(--on-accent);
}

h1 {
  margin: 0;
}

.list {
  list-style: none;
  margin: 1rem 0 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 0.75rem;
}

.card {
  display: flex;
  flex-direction: column;
  gap: 0.375rem;
  padding: 1rem;
  border: 1px solid var(--border);
  border-radius: 8px;
  background: var(--surface);
}

.head {
  display: flex;
  justify-content: space-between;
  align-items: flex-start;
  gap: 1rem;
}

.badge {
  padding: 0.125rem 0.5rem;
  border-radius: 999px;
  background: var(--surface-alt);
  color: var(--text-muted);
  font-size: 0.75rem;
  white-space: nowrap;
}

.badge[data-pending='true'] {
  background: color-mix(in srgb, var(--accent) 18%, transparent);
  color: var(--accent);
}

.description {
  margin: 0;
}

.rejected {
  margin: 0;
  color: var(--danger);
  font-size: 0.875rem;
}

.actions {
  display: flex;
  align-items: center;
  gap: 0.5rem;
  flex-wrap: wrap;
  margin-top: 0.5rem;
}

.secondary {
  background: transparent;
  border-color: var(--border);
  color: var(--text);
}

</style>
