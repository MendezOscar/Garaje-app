# Contrato de la API

Swagger en desarrollo: <https://localhost:7080/swagger>

Todos los endpoints bajo `/api` requieren `Authorization: Bearer <accessToken>`, salvo los
marcados como anónimos. Los errores salen como `application/problem+json` con el mensaje en
`detail`.

## Perfiles

| Perfil | Qué alcanza |
| --- | --- |
| `Owner` | El Dueño: todo el taller, todas las sucursales |
| `Manager` | **Encargado de sucursal**: manda como el Dueño, pero solo en las sucursales que tiene asignadas |
| `Technician` | Sus asignaciones, las existencias de sus sucursales y los cambios de estado |
| `Customer` | Sus vehículos, sus órdenes y sus facturas |
| `Platform` | Nosotros. No pertenece a ningún taller y no lee datos de ninguno |

**En las tablas de abajo, `Owner` quiere decir «quien manda»**: el Dueño en todo el taller y el
Encargado dentro de sus sucursales. Lo que el Encargado **no** alcanza, y va marcado *solo
Dueño*:

- los ajustes del taller y su ficha fiscal (`/api/tenant`),
- las sucursales (`POST/PUT /api/branches`),
- los catálogos de mano de obra y trabajos frecuentes,
- los gastos y el estado de resultados,
- el libro de ventas del mes,
- el alta, la edición y las contraseñas de los usuarios.

Dentro de lo suyo, el Encargado factura, cobra, anula dentro del plazo, cotiza, reabre órdenes,
atiende reclamos, mueve bodega y ve los reportes de su sucursal. Las sucursales ajenas le
responden **404**, no 403: un 403 confirmaría que esa sucursal existe. El token lleva sus
sucursales, así que la API no depende de que la pantalla filtre bien.

El **estado de cuenta de un cliente** es la excepción conocida: sale completo —es lo que el
cliente mismo ve con su enlace—, aunque alguna de sus facturas sea de otra sucursal.

## Implementado

| Método | Ruta | Auth | Qué hace |
| --- | --- | --- | --- |
| POST | `/api/auth/login` | anónimo | Devuelve access token, refresh token y perfil |
| POST | `/api/auth/refresh` | anónimo | Rota el refresh token y emite un par nuevo |
| POST | `/api/auth/logout` | anónimo | Revoca el refresh token de la sesión |
| GET | `/api/auth/me` | cualquiera | Perfil del usuario autenticado |
| POST | `/api/auth/delete-account` | cualquiera | **Borra la cuenta de quien la pide** |
| GET | `/api/auth/ping-owner` | Owner | Prueba de humo de las policies por rol |
| GET | `/health` | anónimo | Estado de la API y de la base |
| GET | `/api/app/version` | anónimo | Qué versión de la app hace falta y qué le toca a la que pregunta: `pasa`, `avisar` o `bloquear`. Nunca se bloquea: es lo que consulta la app parada |

### Borrar la propia cuenta

`POST /api/auth/delete-account` con `{"confirm":"ELIMINAR"}`. Apple lo exige a toda app con
cuentas, y de paso es lo correcto: quien entra tiene que poder salirse.

- **La fila del usuario no se borra, se anonimiza.** Su nombre está en órdenes, movimientos de
  bodega y facturas emitidas; borrarla dejaría el histórico del taller sin responsable y las
  facturas sin quien las emitió, que además hay que conservar por ley. Lo que se va es lo
  personal: nombre, correo, teléfono y contraseña. La cuenta queda inactiva y sin forma de entrar.
- **Al Cliente se le borra el acceso, no su ficha.** El padrón, los vehículos y las órdenes son
  del taller. `Customer.AppUserId` queda libre, así que el taller puede volver a darle acceso.
- Se cierran **todas** sus sesiones, no solo la que pidió el borrado, y se dan de baja sus
  teléfonos registrados para avisos.
- La confirmación literal (`ELIMINAR`) es un cerrojo contra la llamada por accidente, no un
  trámite: la app la manda sola tras el diálogo.
- **Si el único Dueño borra su cuenta, el taller queda sin quien lo administre.** Los datos
  siguen ahí; lo que falta es la puerta. Se abre con
  `POST /api/platform/tenants/{id}/owner`, que es justo para eso.

### Fase 1 — núcleo operativo

Todas las listas devuelven `PagedResult` (`items`, `total`, `page`, `pageSize`) y aceptan
`page` y `pageSize` (tope 200).

| Método | Ruta | Auth | Qué hace |
| --- | --- | --- | --- |
| GET | `/api/branches` | cualquiera | Sucursales visibles; el Técnico solo ve las suyas |
| POST/PUT | `/api/branches[/{id}]` | solo Dueño | Alta y edición; el código debe ser único |
| GET | `/api/users?role=` | Owner | Usuarios del taller. Al Encargado solo los técnicos de sus sucursales, y sin lo que se les paga |
| POST/PUT | `/api/users[/{id}]` | solo Dueño | Alta y edición, con asignación a sucursales |
| POST | `/api/users/{id}/password` | solo Dueño | Reemplaza la contraseña y cierra sus sesiones |
| GET | `/api/customers?search=` | cualquiera | Busca por nombre, teléfono o placa |
| POST | `/api/customers` | Owner o Técnico | Lo registra quien recibe el vehículo |
| PUT | `/api/customers/{id}` | Owner | Edición |
| POST | `/api/customers/{id}/app-access` | Owner | Le crea el usuario para entrar a la app |
| GET | `/api/vehicles?search=&customerId=` | cualquiera | Vehículos |
| POST | `/api/vehicles` | cualquiera | El Cliente los suyos; el taller, los de cualquiera |
| PUT | `/api/vehicles/{id}` | Owner o Customer | El Técnico no edita |
| GET | `/api/service-requests?status=&branchId=&from=&to=` | cualquiera | Bandeja; pendientes primero. El Técnico ve los de sus sucursales. `from`/`to` filtran por fecha de ingreso |
| POST | `/api/service-requests` | cualquiera | El Técnico solo en sus sucursales |
| POST | `/api/service-requests/{id}/approve` | Owner | Lo convierte en orden y devuelve `workOrderId` |
| GET/PUT | `/api/service-requests/{id}/reception` | Técnico o Dueño | **La hoja llenada al recibir**, antes de que exista la orden |
| GET | `/api/service-requests/{id}/reception/signature` | según perfil | La firma del cliente en esa hoja |
| POST | `/api/service-requests/{id}/reject` | Owner | Lo rechaza con motivo |
| | | | **Al pedir una cita le suena al Dueño y al Encargado de esa sucursal: campana y push.** |
| GET | `/api/appointments?branchId=&status=&from=&to=&includeClosed=` | cualquiera | La agenda. Sin rango, de hoy en adelante y sin lo cerrado. El Cliente ve las suyas; el Técnico, ninguna |
| POST | `/api/appointments/request` | cualquiera | La pide el Cliente sobre uno de **sus** vehículos |
| POST | `/api/appointments` | Owner o Encargado | La anota el taller, por teléfono. Nace confirmada |
| POST | `/api/appointments/{id}/confirm` | Owner o Encargado | Confirma; `day`/`slot` la mueven de día |
| POST | `/api/appointments/{id}/reject` | Owner o Encargado | La rechaza con motivo |
| POST | `/api/appointments/{id}/attended` | Owner o Encargado | Llegó el vehículo; `workOrderId` opcional |
| GET | `/api/work-orders?status=&branchId=&onlyOpen=` | cualquiera | Kanban y bandeja del Técnico |
| GET | `/api/work-orders/{id}` | cualquiera | Detalle con pasos y línea de tiempo |
| POST | `/api/work-orders` | Owner | Abre la orden |
| PUT | `/api/work-orders/{id}` | Owner o Técnico | Descripción y diagnóstico |
| PUT | `/api/work-orders/{id}/assign` | Owner | Asigna o quita el técnico |
| PUT | `/api/work-orders/{id}/labor` | Owner | Modo de mano de obra: `1` catálogo · `2` a mano, con `total` |
| POST | `/api/work-orders/{id}/status` | Owner o Técnico | Cambia estado; 409 si no es válida |
| POST | `/api/work-orders/{id}/reopen` | Owner | Devuelve al taller una orden entregada. 409 con factura viva o fuera de plazo |
| GET | `/api/work-orders/{id}/reception/pdf` | Owner o Técnico | La ficha de recepción en PDF; 404 si no se llenó |
| POST | `/api/work-orders/{id}/time/start` \| `/stop` | Owner o Técnico | **El cronómetro de la orden**: empezar y parar |
| POST/PUT | `/api/work-orders/{id}/tasks[/{taskId}]` | Owner o Técnico | Pasos de la reparación |
| POST | `/api/work-orders/{id}/tasks/{taskId}/complete` | Owner o Técnico | Marca el paso |
| DELETE | `/api/work-orders/{id}/tasks/{taskId}` | Owner | Elimina el paso |
| DELETE | `/api/work-orders/{id}` | Owner | Borra la orden abierta por error; **409** si ya se facturó |

**La hoja de recepción se llena al recibir, no al asignar.** Vive pegada al requerimiento
mientras la orden no existe —que es cuando el cliente está delante y puede firmar— y al
aprobarlo pasa a ser la hoja de la orden: misma fila, misma firma, mismas fotos. Esperar a la
orden significaba llenarla de memoria al día siguiente, que es justo lo que no sirve para
resolver la discusión del rayón.

**Firmada queda cerrada**: `PUT` sobre una hoja con firma responde **409**. Lo que el cliente
firmó no se corrige después; se sigue viendo en la orden y se le sigue pudiendo mandar el PDF.

**Borrar una orden** es para la que se abrió por error —el vehículo equivocado, dos veces la
misma—, no para la que salió mal: esa se cancela y queda. Se lleva sus pasos, sus fotos y su
línea de tiempo, y no se puede deshacer.

Lo que no se lleva:

- **Los repuestos vuelven a bodega**, con su movimiento de entrada. Si no, la orden se iría y
  el faltante se quedaría.
- **La cotización sobrevive** y queda sin orden: el cliente puede tenerla en su teléfono.
- **El requerimiento vuelve a `Approved`**, listo para volver a convertirse. El vehículo sigue
  esperando trabajo.
- **Los movimientos de bodega se quedan**: son la historia del inventario, no de la orden.

Una orden **facturada no se borra**: la venta explica de qué era, y el cliente tiene el papel
en la mano. Responde 409 diciendo que se anule la factura si se hizo por error.

### Fase 2 — evidencia fotográfica

El binario **no pasa por la API**: el cliente pide una URL prefirmada, sube directo al bucket
y confirma. Una foto de 3 MB por la red del taller no ocupa un hilo del servidor, y el móvil
puede reintentar el `PUT` sin repetir la petición completa.

| Método | Ruta | Auth | Qué hace |
| --- | --- | --- | --- |
| POST | `/api/media/upload-url` | cualquiera | Reserva el adjunto y devuelve el `PUT` prefirmado |
| POST | `/api/media/{id}/confirm` | quien la subió | Publica la foto y genera la miniatura |
| GET | `/api/media?ownerType=&ownerId=` | cualquiera | Adjuntos de un recurso |
| GET | `/api/media/work-order/{id}` | cualquiera | Galería: fotos de la orden y de sus pasos |
| DELETE | `/api/media/{id}` | quien la subió, o el Dueño | Borra la foto y sus objetos |

`ownerType`: `1` requerimiento · `2` orden de trabajo · `3` paso de la reparación ·
`4` cotización · `5` comprobante de gasto · `6` recepción (cómo entró, y son las que salen en
la ficha; el id es el de la orden, o el del **requerimiento** mientras la hoja viva ahí: al
aprobarlo las fotos se pasan a la orden con la hoja).

El **Cliente** solo adjunta a sus requerimientos: el proceso de reparación y el presupuesto los
documenta el taller. El **Técnico** no ve cotizaciones, así que tampoco sus fotos.

Los tres pasos de una subida:

1. `POST /api/media/upload-url` → `{ attachmentId, uploadUrl, key, headers, expiresAt }`.
2. `PUT` a `uploadUrl` con el binario y **exactamente** las cabeceras de `headers`: el
   `Content-Type` va dentro de la firma y el bucket devuelve 403 si no coincide. La petición
   al bucket no lleva `Authorization` — si se envía, la firma tampoco valida.
3. `POST /api/media/{attachmentId}/confirm` → devuelve el adjunto ya visible. Responde **409**
   si el archivo todavía no llegó al bucket, para que el cliente reintente sin pedir otra URL.

Un adjunto sin confirmar no aparece en ninguna lista y no lo ve nadie.

Reglas propias de las fotos, además del alcance general:

- El **Cliente** solo adjunta a sus requerimientos: el proceso de reparación lo documenta el
  taller. Y solo ve las fotos con `isVisibleToCustomer: true`.
- El **Técnico** adjunta y borra en las órdenes que tiene asignadas, y solo sus propias fotos.
- El **Dueño** borra cualquier foto del taller.

Se admiten JPEG, PNG, WebP, HEIC y **PDF**, hasta 15 MB (`Storage:MaxUploadBytes`). El PDF
está para el informe del escáner: entra por los mismos tres pasos, con
`contentType: "application/pdf"`. Al confirmarlo se comprueba que el archivo empiece por
`%PDF-` —la firma del `PUT` ata la etiqueta, no el contenido— y lo que no lo sea se borra del
bucket. No lleva miniatura: `thumbnailUrl` repite la del original, y quien pinta la galería
distingue por `contentType`. El PDF de la cotización no lo incrusta —es otro documento, no una
imagen—: avisa de que va adjunto, y el cliente lo descarga del enlace, donde sale en
`documents`. Las URL de lectura
caducan a los 15 minutos (`Storage:PresignedUrlMinutes`): son temporales a propósito, viajan
en JSON y podrían quedar en una caché o en un log.

### El escáner del vehículo

Dos caminos, y la diferencia no es el aparato sino el formato.

El **informe en PDF** de la tableta de diagnóstico entra por `api/media` como un adjunto
cualquiera (arriba): se comparte desde el escáner, se elige la orden y queda ahí. Es un
documento: se enseña y no se consulta.

La **lectura con adaptador OBD2** entra por aquí, código por código, que es lo que permite
preguntar después a qué carros les ha salido un mismo código. La hace la app por Bluetooth LE
desde dentro de la orden —así no hay que preguntar de qué vehículo es— y el servidor arma el
informe en PDF y lo deja adjunto a la orden, de donde sale solo a la cotización por el camino
que ya existía.

| Método | Ruta | Auth | Qué hace |
| --- | --- | --- | --- |
| POST | `/api/vehicle-scans` | el taller | Guarda la lectura y adjunta su informe a la orden |
| GET | `/api/vehicle-scans/work-order/{id}` | cualquiera con la orden | Las lecturas de una orden |
| GET | `/api/vehicle-scans/vehicle/{id}` | cualquiera con la orden | El historial del vehículo |
| GET | `/api/vehicle-scans/search?code=` | cualquiera con la orden | Dónde ha salido un código |
| DELETE | `/api/vehicle-scans/{id}` | Dueño o Encargado | Borra la lectura |

El **Cliente** no registra lecturas: el diagnóstico es el dictamen del taller. El **Técnico**
solo en las órdenes que tiene asignadas, y la búsqueda le devuelve únicamente apariciones en
esas órdenes: el alcance es el mismo que el de la orden, no uno nuevo.

`status` de cada código: `1` confirmada —el vehículo la vio repetirse y encendió la luz—,
`2` pendiente, `3` permanente. El mismo código puede venir en dos memorias; se guarda una vez
por memoria y la lista devuelta ordena por estado.

La **descripción la manda el cliente**, no el servidor. La tabla de códigos vive en la app
porque se escanea con el carro en la rampa, que es donde peor anda la señal, y queda copiada
en la lectura: si mañana se corrige un texto, lo leído ayer sigue diciendo lo que el técnico
leyó. Los códigos propios del fabricante (`P1xxx`) se guardan con `isGeneric: false` y sin
descripción: esa información la vende cada marca con su equipo.

El servidor **limpia lo que entra**: deja los códigos en mayúsculas, descarta lo que no tenga
la forma de la norma (`^[PCBU][0-3][0-9A-F]{3}$`), quita repetidos y corta en 50. Los
adaptadores baratos cuelan restos de la línea serie entre las respuestas, y eso no puede
acabar en el PDF del cliente. Una lectura **sin códigos es válida**: es la evidencia de que el
vehículo salió limpio.

Si la lectura trae VIN y el vehículo no lo tenía escrito, se le rellena; si ya lo tenía, no se
pisa. El `attachmentId` de la respuesta es el informe generado, o `null` si no se pudo armar
—la lectura vale igual, el informe se rehace—.

### Fase 3 — inventario

La regla de la que depende todo lo demás: **el stock no se edita, se mueve**. Cada variación
deja un `StockMovement` con su responsable, su fecha y el saldo resultante;
`StockItem.Quantity` es solo el saldo cacheado, actualizado en la misma transacción. Una
diferencia de inventario siempre tiene autor y hora, en vez de aparecer de la nada.

| Método | Ruta | Auth | Qué hace |
| --- | --- | --- | --- |
| GET | `/api/parts?search=&category=&vehicleId=` | taller | Catálogo con existencia sumada de sus sucursales |
| GET | `/api/parts/categories` | taller | Categorías en uso, para los filtros |
| POST/PUT | `/api/parts[/{id}]` | Owner | Alta y edición; el SKU es único por taller |
| GET | `/api/stock?branchId=&onlyBelowMinimum=` | taller | Existencias por sucursal |
| GET | `/api/stock/alerts?branchId=` | taller | Lo que está en o bajo el mínimo |
| GET | `/api/stock/movements?branchId=&partId=&type=` | taller | Kardex |
| POST | `/api/stock/receive` | Owner | Entrada por compra |
| POST | `/api/stock/adjust` | Owner | Ajuste por conteo físico |
| POST | `/api/stock/transfer` | Owner | Traslado entre sucursales |
| PUT | `/api/stock/settings` | Owner | Mínimo de reposición y ubicación |
| GET | `/api/work-orders/{id}/parts` | cualquiera | Repuestos cargados a la orden |
| POST | `/api/work-orders/{id}/parts` | Owner o Técnico | Con `partId`: descuenta de la bodega. Sin él: línea manual |
| POST | `/api/work-orders/{id}/parts/from-quote` | Owner o Técnico | Trae los repuestos de una cotización **de esa orden**, por confirmar |
| PUT | `/api/work-orders/{id}/parts/{lineId}/price` | Dueño o Encargado | Corrige precio y, con `quantity`, la cantidad: en una línea ya confirmada del catálogo la diferencia **mueve bodega**. Con `updateCatalog` el precio queda también en el catálogo (**solo el Dueño**) |
| DELETE | `/api/work-orders/{id}/parts/{lineId}` | Owner o Técnico | Devuelve a la bodega si había salido de ella |

`StockMovementType`: `1` entrada · `2` salida · `3` ajuste · `4` traslado recibido ·
`5` traslado enviado.

Decisiones que conviene conocer antes de tocar esto:

- **Cada repuesto puede decir a qué vehículos les sirve** (`applications`: marca, modelo,
  años, motor; varias por repuesto). `PUT /api/parts/{id}` con `applications` **reemplaza la
  lista entera**; con `applications: null` —o sin el campo— no la toca, que es lo que permite
  que la carga de Excel corrija un precio sin saber nada de esto.
- **`?vehicleId=` deja solo lo que le sirve a ese vehículo.** La marca tiene que coincidir; la
  aplicación sin modelo vale para toda la marca, y con modelo basta con que el del vehículo
  **empiece** por él —en la ficha el modelo viene como lo dictó el cliente, «Corolla XEI»—;
  los años acotan solo si están puestos de los dos lados. El dato incompleto nunca esconde un
  repuesto que sí sirve, y por eso **en las pantallas el filtro es un interruptor que arranca
  apagado**: se llena a mano y va a estar incompleto mucho tiempo.
- **No se permite saldo negativo.** Consumir o transferir más de lo que hay devuelve **409**
  diciendo cuánto queda. Un stock negativo no se nota hasta que los reportes de costo salen
  mal, y para entonces nadie recuerda qué pasó.
- **El ajuste se envía como cantidad contada, no como diferencia** (`countedQuantity`), que
  es lo que la persona tiene delante al hacer inventario. Exige motivo.
- **En el ajuste, `Quantity` del movimiento lleva signo**: el tipo no distingue un sobrante de
  un faltante. En los demás tipos es positiva y el signo lo da el tipo. `signedQuantity` en el
  DTO ya viene resuelto.
- **La transferencia son dos movimientos** con la misma hora, cada uno apuntando al otro por
  `CounterpartBranchId`: así el kardex de cada sucursal se lee solo.
- **El repuesto se puede cargar a mano**, sin `partId` y con `description` y `unitPrice`. Es
  para lo que se compró de encargo para esa orden y nunca pasó por bodega: no hay existencia
  que descontar, así que **no genera movimiento de kardex** ni al cargarlo ni al quitarlo, y
  el precio no puede salir de ningún catálogo. `unitCost` es opcional y queda en cero si no se
  manda, lo que **infla el margen** de esa orden en los reportes; es preferible a inventarse un
  costo. En el DTO se reconocen por `partId: null` y `sku: ""`.
- **El precio y el costo se congelan** en `WorkOrderPart` al consumir. Cambiar el catálogo
  mañana no debe alterar lo que ya se cobró ni el margen de una orden cerrada.
- **Quitar un repuesto de una orden no borra su movimiento**: entra uno de devolución. El
  histórico es inmutable.
- La entrada con costo actualiza `Part.CostPrice`, que es un costo de referencia; el costo
  histórico de cada compra queda en su movimiento.
- El **Técnico** ve las existencias de sus sucursales y consume en sus órdenes, pero no
  administra el catálogo ni registra entradas, ajustes o traslados. El **Cliente** no ve el
  inventario, y en el detalle de su orden los repuestos llegan con `unitCost: 0`.

### Fase 4 — cotizaciones y WhatsApp

El circuito con el cliente: el taller arma la cotización, la manda por WhatsApp, y el cliente
la abre y la aprueba **sin cuenta ni login**. No se usa la API oficial de Meta: se arma un
link `wa.me` con el mensaje ya escrito y el Dueño lo envía desde su propio WhatsApp.

| Método | Ruta | Auth | Qué hace |
| --- | --- | --- | --- |
| GET | `/api/labor-services?includeInactive=` | taller | Catálogo de mano de obra |
| POST/PUT | `/api/labor-services[/{id}]` | solo Dueño | Alta y edición; el código es único |
| GET | `/api/quotes?status=&customerId=&workOrderId=&from=&to=` | Owner o Cliente | Cotizaciones visibles; `from`/`to` por fecha de creación |
| GET | `/api/quotes/{id}` | Owner o Cliente | Detalle con líneas y totales |
| POST | `/api/quotes` | Owner | Cotización en blanco para un cliente. Sin orden: basta el cliente y el motivo |
| POST | `/api/quotes/from-work-order` | Owner | La arma con los repuestos y pasos de la orden |
| PUT | `/api/quotes/{id}` | Owner | Vigencia, notas, motivo e impuesto |
| POST | `/api/quotes/{id}/work-order` | Owner | **Abre la orden** de la cotización y las empareja |
| POST | `/api/quotes/{id}/sale` | Owner | **La cobra** como venta de mostrador, sin abrir orden |
| POST/PUT/DELETE | `/api/quotes/{id}/lines[/{lineId}]` | Owner | Líneas; recalcula totales. Con `updateCatalog` el precio queda también en el repuesto o en el servicio (**solo el Dueño**) |
| POST | `/api/quotes/{id}/send` | Owner | La marca enviada y devuelve el link de WhatsApp |
| GET | `/api/quotes/{id}/work-order-photos` | Owner | Fotos de su orden, para elegir cuáles mandar |
| POST | `/api/quotes/{id}/work-order-photos` | Owner | Trae a la cotización las elegidas |
| GET | `/api/quotes/{id}/whatsapp-link` | Owner | El mismo link sin cambiar el estado |
| GET | `/api/quotes/{id}/pdf?includeReception=` | Owner o Cliente | PDF. Con `includeReception` lleva la ficha de recepción delante |
| POST | `/api/quotes/{id}/respond` | Owner o Cliente | Respuesta desde dentro de la app |
| GET | `/public/booking/{bookingToken}` | **anónimo** | La hoja para pedir cita: nombre del taller, logo y sucursales. El token es del taller y es fijo |
| POST | `/public/booking/{bookingToken}` | **anónimo** | Pide la cita. No crea cliente ni vehículo; tope de 3 abiertas por teléfono |
| GET | `/public/booking/{bookingToken}/logo` | **anónimo** | El logo para esa hoja |
| GET | `/public/booking/appointments/{token}` | **anónimo** | Su cita, por el token que le tocó |
| POST | `/public/booking/appointments/{token}/cancel` | **anónimo** | La cancela el cliente |
| GET | `/public/quotes/{token}` | **anónimo** | La cotización que abre el cliente |
| POST | `/public/quotes/{token}/respond` | **anónimo** | Aprobar o rechazar |
| GET | `/public/quotes/{token}/pdf` | **anónimo** | PDF sin login |

**La cotización puede nacer sin orden y terminar en una de dos cosas.** `POST /api/quotes`
solo necesita el cliente —y el vehículo, si se sabe cuál—: es el presupuesto del que llama a
preguntar cuánto le sale, antes de que nadie abra nada. El `reason` es la falla que reporta,
va aparte de `notes` —que son las condiciones del presupuesto, las que salen impresas al pie—
y es lo que después se vuelve la descripción de la orden.

De ahí salen dos caminos, y una cotización toma **uno solo y una sola vez**: si ya tiene
`workOrderId` o `saleId`, los dos responden 409. No hay estado `Converted` en `QuoteStatus`:
«convertida» se deduce de esos dos campos (`isConverted`), para no tocar un enum que leen el
panel, la app, el PDF y la página pública.

- **`POST /api/quotes/{id}/work-order`** — el vehículo se queda en el taller. Copia la mano de
  obra cotizada como **pasos**, cada uno con el precio que el cliente aprobó escrito a mano:
  manda sobre el del catálogo, porque el catálogo pudo subir entre la cotización y la orden.
  Los repuestos **no** se copian aquí —entran con «traer los de la cotización», que los deja
  por confirmar sin tocar la bodega—. Si la cotización venía de un requerimiento, lo marca
  convertido: la falla no puede quedar en la bandeja esperando que alguien la apruebe otra vez.
- **`POST /api/quotes/{id}/sale`** — mostrador: el cliente se lleva los repuestos o el trabajo
  es de veinte minutos. **Descuenta la bodega en el acto**, así que falla entera y dice cuál
  repuesto si no hay existencia: una venta a medias no se arregla después. Lo que la cotización
  marcó como comprado afuera entra como línea de texto, sin repuesto del catálogo detrás —nunca
  entró a la bodega y no puede salir de ella—. La tasa es la que se congeló al cotizar; **ojo
  con pedir `fiscal: true`** sobre una cotización armada sin ISV en un taller que lo cobra por
  encima: la factura sale por más de lo que el cliente aprobó.

El borrador no se convierte —el cliente no lo ha visto— ni lo rechazado. Lo **vencido sí**: el
que aparece a los veinte días no es un error del sistema.

**Las fotos del técnico llegan a la cotización copiándolas.** El Técnico fotografía en la
orden y en sus pasos; a Cotizaciones no entra —ahí están los precios— y así debe seguir. Pero
esa evidencia es la que convence al cliente de autorizar, así que el panel la trae con
`GET`/`POST /api/quotes/{id}/work-order-photos`: el primero lista las fotos de la orden
marcando las que ya se trajeron, el segundo copia las elegidas.

Es una **copia de verdad** —su propio objeto en el bucket, y `copied_from_id` guarda de cuál
salió— y no un enlace: lo que el cliente ya miró no puede cambiar porque alguien borró después
una foto de la orden. Traer dos veces la misma no duplica nada, y una cotización ya respondida
las rechaza con 400, igual que rechaza que le toquen las líneas.

**Fotos del presupuesto.** Se adjuntan con los mismos endpoints de la fase 2, con
`ownerType=4` y el id de la cotización. El cliente las ve en su página (`photos`, con la URL
prefirmada, la miniatura y el pie) y en el PDF, donde van al final: primero cuánto es, después
por qué. Solo salen las marcadas visibles al cliente, así que una foto interna del taller se
queda dentro; y en el PDF entran las seis primeras, porque es un documento que viaja por
WhatsApp.

Los dos endpoints de PDF autenticados —`/api/quotes/{id}/pdf` y `/api/sales/{id}/pdf`— se
piden **con la cabecera `Authorization`**, no abriendo la URL en una pestaña. El navegador no
manda esa cabecera al navegar, así que un `<a href>` apuntando ahí responde 401; el cliente
web los baja con axios (`responseType: 'blob'`) y guarda el resultado. Lo mismo vale para
`/api/reports/revenue.csv`. La ruta pública de la cotización sí funciona como enlace: no
tiene sesión, y su credencial es el token aleatorio de la propia URL.

`QuoteStatus`: `1` borrador · `2` enviada · `3` aprobada · `4` rechazada · `5` vencida.
`LineType`: `1` repuesto · `2` mano de obra — la misma división que después alimenta los
reportes de ingresos.

Decisiones que conviene conocer antes de tocar esto:

- **El token del link es la única credencial.** La consulta pública corre con
  `IgnoreQueryFilters()` porque el visitante es anónimo y no hay claims de los que sacar el
  taller; el token es un GUID aleatorio, único globalmente y **no se reutiliza entre
  cotizaciones**. La respuesta pública no expone ningún id interno, para que desde ella no se
  pueda navegar a nada más.
- **Los totales se calculan siempre en el servidor** a partir de las líneas. Nunca se aceptan
  del cliente: es el importe que se aprueba y que después se cobra.
- **Una cotización respondida es un documento cerrado.** Editarla devuelve 409: si hay que
  cambiar el precio se crea otra, porque si no el cliente aprobaría una cosa y recibiría otra.
- **Reenviar no reinicia la fecha de envío**, que es lo que dice cuánto lleva esperando.
- **Aprobar propaga**: el requerimiento pasa a aprobado y la orden recibe una entrada visible
  en su línea de tiempo. Una aprobación tiene que verse donde el taller trabaja.
- **Una cotización vencida no se puede aprobar** (409). El precio de hace dos meses no obliga
  al taller.
- El texto de cada línea se **congela** al cotizar: renombrar un repuesto no cambia una
  cotización ya enviada.
- El **Técnico** no participa en la parte comercial: `/api/quotes` le devuelve lista vacía.
- `PublicBaseUrl` debe apuntar al **web**, no a la API: el cliente abre una página, no un JSON.
  Sin ella, enviar falla con un mensaje explícito.

### Fase 5 — ventas y reportes

Una venta es **inmutable**. Si estuvo mal se anula con motivo y se hace otra: editar importes
ya cobrados dejaría los reportes sin forma de cuadrar con la caja.

| Método | Ruta | Auth | Qué hace |
| --- | --- | --- | --- |
| GET | `/api/sales?branchId=&from=&to=&includeVoided=&onlyUnpaid=&search=&overdue=` | Owner o Cliente | Ventas visibles; `onlyUnpaid` son las cuentas por cobrar |
| GET | `/api/sales/{id}` | Owner o Cliente | Detalle con líneas |
| POST | `/api/sales` | Owner | Venta directa de mostrador; descuenta inventario |
| POST | `/api/sales/close-work-order` | Owner | Cierra la orden y factura lo trabajado |
| ↳ | `laborFromQuoteId` | | Cobra la mano de obra de esa cotización en vez de la de los pasos |
| POST | `/api/sales/{id}/payments` | Owner | Registra un abono |
| DELETE | `/api/sales/{id}/payments/{paymentId}` | Owner | Borra un abono mal capturado |
| POST | `/api/sales/{id}/void` | Owner | Anula con motivo. 409 fuera de plazo; 400 si tiene abonos y no se dice qué se hizo con el dinero |
| ↳ | `paymentsNote` | | Obligatorio cuando la venta ya tenía cobrado: devuelto, o aplicado a la factura nueva |
| GET | `/api/sales/{id}/pdf` | Owner o Cliente | La factura en PDF |
| GET | `/api/sales/{id}/carta.pdf` | Owner | La carta de venta del vehículo. 404 si el taller no vende vehículos |
| GET | `/api/reports/revenue?from=&to=&groupBy=&branchId=&technicianId=` | Owner | Ingresos, con reparto por sucursal y por técnico |

`revenue` trae aparte `counterPartsRevenue` y `counterSaleCount`: los repuestos vendidos en
**mostrador**, sin orden de trabajo de por medio. En `partsRevenue` no se distinguen de los que
se le montaron a un vehículo, y son otra pregunta —qué deja solo vender—.
| GET | `/api/reports/revenue.csv?…` | Owner | Lo mismo, para Excel |
| GET | `/api/reports/dashboard?branchId=` | Owner | Tablero del día |

`PaymentMethod`: `1` efectivo · `2` tarjeta · `3` transferencia · `4` otro.
`RevenueGrouping`: `1` día · `2` semana · `3` mes.

Decisiones que conviene conocer antes de tocar esto:

- **La mano de obra se cobra de una de dos maneras, nunca de las dos.** `LaborMode.Catalog`:
  cada paso lleva un servicio del catálogo y la orden cobra la suma; el paso sin servicio no
  entra en la factura. `LaborMode.Manual`: los pasos van sueltos, sin precio, y se cobra
  `manualLaborTotal` como una sola línea llamada "Mano de obra". Son excluyentes porque
  mezclar precios por paso con un total global deja dos maneras de sumar lo mismo y ninguna
  en la que confiar. `laborTotal` en el detalle ya viene resuelto según el modo, y es lo que
  se cobraría hoy. Cambiar de modo no borra lo del otro: se deja de mirar.
- **Al facturar se puede cobrar la mano de obra de la cotización aprobada** (`laborFromQuoteId`)
  en lugar de la de los pasos. Es el precio que el cliente vio y aceptó, y suele incluir cosas
  que nunca se registraron como paso. Los repuestos no salen de ahí: esos se cobran como
  salieron de la bodega, porque es lo que de verdad se consumió.
- **Lo cobrado sale de los abonos, no de un campo en la venta.** Cada venta tiene su lista
  de `payments`, y `amountPaid` / `balance` se calculan sumándolos —igual que el stock se
  deriva de los movimientos—. Una venta de contado también genera su abono, por el total y
  con la fecha de la venta: si el contado no dejara rastro habría dos maneras distintas de
  saber qué entró en caja, y el corte del día dependería de cuál se mirara.
- **Un abono nunca puede superar el saldo** (400). Cobrar de más no es un abono: o el total
  está mal —y entonces se anula la venta— o hay que devolver la diferencia. Aceptarlo dejaría
  un saldo negativo que ningún reporte sabe leer.
- **Borrar un abono es corregir una captura, no devolver dinero.** Para eso último se anula
  la venta entera, que es lo que también devuelve los repuestos a la bodega.
- **El reporte de ingresos es de lo facturado, no de lo cobrado.** Una venta a crédito cuenta
  entera el día que se emitió; lo que falta por entrar está en `onlyUnpaid` y en los dos
  campos `receivables` del tablero. Son dos preguntas distintas y mezclarlas haría que ningún
  número sirviera para ninguna.
- **Los abonos solo salen en el detalle** (`GET /api/sales/{id}`), no en el listado: traerlos
  en cada fila serían todos los abonos de todas las facturas en cada carga. Las dos pantallas
  de Por cobrar los piden al desplegar una.
- **Las cuentas por cobrar se buscan, no se recorren.** `search` cruza el nombre y el teléfono
  del cliente, a nombre de quién salió la factura, el número de venta y el de la orden: es lo
  que el cliente dicta cuando llama a preguntar por su saldo, y ninguno de esos datos es un
  identificador que alguien pueda teclear. El teléfono compara solo dígitos y exige al menos
  cuatro, porque se dicta con guiones y se guarda en E.164.
- **`overdue` separa vencidas de por vencer.** `true` las que tenían fecha acordada y ya pasó,
  `false` el resto —incluidas las entregadas **sin** fecha acordada, que no vencen: el taller
  las entregó sin plazo, así que no se puede decir que el cliente se atrasó—. Ordenadas por
  vencimiento, que es el orden en que hay que cobrar, y las sin fecha al final.
- **El reparto por técnico se atribuye por la orden, no por el paso.** Cuenta el técnico
  responsable de la orden que se facturó: es quien responde por el trabajo completo, y es la
  única atribución que reparte también los repuestos, que no cuelgan de un paso. Lo vendido
  en mostrador no pasó por nadie y sale agrupado como «Sin técnico»; filtrar por técnico lo
  deja fuera, porque sumárselo a alguien sería inventarle trabajo.
- **La factura en PDF no es un documento fiscal.** Lleva el nombre, el RTN y el correlativo
  del taller. Sin CAI registrado sirve como comprobante de entrega
  para el cliente, no sustituye a la factura del talonario mientras no se implemente la
  facturación autorizada.
- **Cerrar una orden no vuelve a descontar los repuestos.** Salieron de la bodega cuando el
  técnico los cargó a la orden (Fase 3); aquí solo se facturan. La venta de mostrador sí
  descuenta, porque ahí nadie pasó por una orden.
- **Una orden solo se factura una vez** (409 si ya tiene venta no anulada). Para corregir, se
  anula primero.
- Al cerrar se cobran las **horas reales** del paso si el técnico las registró; si no, las
  estimadas, y si tampoco, las estándar del catálogo.
- El cierre marca la orden como entregada **saltándose la validación de transiciones**: cobrar
  y entregar es un acto único y la orden puede estar en cualquier estado abierto.
- **Anular devuelve el stock solo en las ventas de mostrador.** Los repuestos de una orden se
  devuelven quitándolos de la orden, que es donde salieron.
- **Las ventas anuladas no cuentan en los reportes**: uno que las incluyera mentiría.
- El desglose repuestos/mano de obra sale de `SaleLine.LineType`, no de una clasificación
  aparte: por eso siempre cuadra con lo facturado.
- **El día contable es el del taller** (UTC−6, sin horario de verano en Honduras), no UTC: una
  venta de las 7 de la noche aparecería al día siguiente si se agrupara por fecha UTC. Los
  límites del rango se normalizan a UTC solo al tocar la base, porque Npgsql no acepta otro
  desfase en `timestamptz`.
- El **Técnico** no ve ventas ni reportes (403). El **Cliente** ve sus facturas, pero con
  `costTotal` y `margin` en cero.
- El CSV va con BOM: sin él, Excel en Windows abre los acentos rotos.

### Fase 6 — avisos y app del cliente

Todo aviso queda **guardado** aunque el push falle o el usuario no tenga la app: la campana
dentro de la aplicación es el canal principal y el push solo empuja a abrirla. Al revés, un
aviso perdido no se recupera nunca.

| Método | Ruta | Auth | Qué hace |
| --- | --- | --- | --- |
| GET | `/api/notifications?onlyUnread=` | cualquiera | Avisos del usuario, del más nuevo al más viejo |
| GET | `/api/notifications/unread-count` | cualquiera | Solo el número del globo rojo |
| POST | `/api/notifications/{id}/read` | cualquiera | Marca uno leído |
| POST | `/api/notifications/read-all` | cualquiera | Marca todos y devuelve cuántos |
| POST | `/api/notifications/devices` | cualquiera | Registra el token de push del aparato |
| DELETE | `/api/notifications/devices/{token}` | cualquiera | Da de baja el aparato |

`NotificationType`: `1` requerimiento nuevo · `2` orden asignada · `3` cambio de estado ·
`4` cotización enviada · `5` cotización respondida · `6` cita pedida · `7` cita contestada ·
`8` toca servicio · `9` orden parada · `10` cita mañana · `11` saldo vencido ·
`12` se pasó del tiempo · `13` diagnóstico listo · `14` cambió la orden.
`DevicePlatform`: `1` Android · `2` iOS · `3` web.

Quién recibe qué:

| Hecho | Avisa a |
| --- | --- |
| El Cliente abre un requerimiento desde su app | Todos los Dueños activos |
| Se asigna o reasigna una orden | El Técnico asignado |
| Cambia el estado de una orden (visible al cliente) | El Cliente del vehículo |
| Se envía una cotización | El Cliente |
| El cliente aprueba o rechaza | Todos los Dueños activos |
| Se pide una cita por el enlace público | El Dueño y el Encargado de esa sucursal |
| El taller confirma o rechaza la cita | El Cliente, si la pidió desde la app |
| El trabajo pasa de las horas presupuestadas | El Dueño y el Encargado de esa sucursal |
| A un vehículo le toca servicio | El Dueño (resumen) y el Cliente con app |
| Una orden lleva 3 días sin moverse | El Dueño y el Encargado de esa sucursal |
| Hay citas confirmadas para mañana | El Dueño (resumen) y el Cliente con app |
| Un saldo pasó de su fecha acordada | El Dueño, el Encargado y el Cliente con app |
| El Técnico escribe el diagnóstico de una orden | El Dueño y el Encargado de esa sucursal |
| Le agregan un paso o un repuesto a una orden | El Técnico asignado, si no fue él |

#### La orden que pasa de una mano a la otra

Los dos últimos son el relevo dentro del taller: el técnico diagnostica y la orden se queda
esperando a que alguien la valore; el dueño carga repuestos y el técnico no se entera de que
ya puede seguir. Entre un paso y el siguiente se perdían horas.

- **El diagnóstico avisa una sola vez por orden** (`diagnostico:{orderId}`) y solo cuando
  pasa de vacío a escrito: corregirle una palabra después no es noticia para nadie. Si lo
  escribe quien manda, no se avisa —sería avisarse a sí mismo—.
- **Cargar ocho repuestos no son ocho avisos.** La clave lleva la ventana de quince minutos
  (`cambio:{orderId}:{yyyyMMddHHmm}`), así que dentro de ella es siempre el mismo aviso. Y
  como el draft va con `Replaces`, al aviso que ya está se le **reescribe el texto** con lo
  que lleva acumulado —«le agregaron 3 repuestos y 1 paso»— y vuelve a quedar sin leer, sin
  mandar otro push: el teléfono ya timbró por esto.
- **A quien hizo el cambio no se le avisa**, y a una orden entregada o anulada tampoco: ya no
  hay nada que seguir.

#### El repaso del calendario

Los cinco últimos de esa tabla no los provoca nadie: pasan porque el día cambió. Un
`BackgroundService` los mira **una vez al día a las 7 de la mañana de Honduras**, que es
cuando el taller abre: a las 3 de la madrugada el aviso se lee entre veinte más.

| Método | Ruta | Auth | Qué hace |
| --- | --- | --- | --- |
| POST | `/api/platform/repaso-de-avisos` | Plataforma | Corre el repaso ahora, sin esperar a mañana |

- Se apaga con `Notifications__DailyPass=false` y la hora se mueve con
  `Notifications__DailyPassHour`.
- Cada aviso del repaso lleva una **clave de deduplicación** (`dedupe_key`, única por
  destinatario). Sin ella, la misma orden parada sonaría todas las mañanas hasta que alguien
  la tocara, y a los tres días nadie miraría la campana. La clave lleva dentro lo que hace
  distinto al hecho —la orden y el día en que se detuvo— así que un parón nuevo sí vuelve a
  avisar.
- El servicio que toca **no se desentierra hacia atrás sin límite**: solo los últimos 30
  días. Si no, el primer repaso después de desplegar esto llamaría a todos los clientes que
  el taller ha tenido.
- El que ya recibió su WhatsApp de recordatorio (`NextServiceRemindedAt`) no entra.
- **Un taller dado de baja no recibe nada**: sus órdenes viejas parecerían paradas para
  siempre.

Decisiones que conviene conocer antes de tocar esto:

- **Un aviso nunca tumba la operación que lo originó.** Si falla el guardado o el push, se
  registra un warning y el cambio de estado —o la venta, o la cotización— sigue adelante.
- **Solo se avisa de lo que el cliente puede ver.** Un cambio de estado marcado
  `isVisibleToCustomer: false` no genera notificación: mandarla lo delataría igual.
- **Un requerimiento creado por el Dueño no le avisa a él mismo.** Avisar de la propia captura
  del mostrador es ruido que enseña a ignorar la campana.
- **El aviso de otro usuario devuelve 404, no 403**, igual que el resto de la API.
- **El token de dispositivo es único en todo el sistema, no por taller.** Si un teléfono
  cambia de manos, la fila se reasigna en lugar de duplicarse; si no, el dueño anterior
  seguiría recibiendo los avisos del nuevo.
- Las apps **sondean** el contador cada minuto en vez de mantener un WebSocket abierto: son
  tres o cuatro personas por taller y el servidor del plan gratuito duerme.
- El envío push está **apagado mientras no haya proyecto de Firebase** (`Push__ProjectId` y
  `Push__ServiceAccountJson`). Ver [push.md](push.md).
- El **Cliente** puede crear requerimientos y adjuntarles fotos; el **Técnico** no participa
  en esa etapa y no recibe nada de ella.

### Ficha del taller y su marca

El taller es el tenant, así que su ficha es una sola fila y no hay listado: todas las rutas
operan sobre el taller de la sesión.

| Método | Ruta | Auth | Qué hace |
| --- | --- | --- | --- |
| GET | `/api/tenant` | solo Dueño | Nombre, razón social, RTN, teléfonos, moneda e ISV por defecto |
| PUT | `/api/tenant` | solo Dueño | Los guarda. Nombre obligatorio, ISV entre 0 y 100. `workOrderSteps` omitido o nulo deja los pasos como estaban |
| POST | `/api/tenant/logo` | solo Dueño | `multipart/form-data` con `file`. PNG o JPEG, hasta 2 MB |
| DELETE | `/api/tenant/logo` | solo Dueño | Quita el logo |
| GET | `/api/tenants/{tenantId}/logo` | **ninguna** | Los bytes del logo, o 404 |
| GET | `/public/quotes/{token}/logo` | **ninguna** | El mismo logo, bajo el token de la cotización |

`tenantLogoUrl` aparece en `/api/auth/me` y en la cotización pública como **ruta relativa** a
la base de la API; el panel y la app la vuelven absoluta con la URL que ya tienen configurada.

Decisiones que conviene conocer:

- **Las dos rutas del logo son anónimas.** Una etiqueta `<img>` no manda la cabecera
  `Authorization`, y una URL prefirmada caduca a los 15 minutos: dejaría el logo roto en un
  panel abierto toda la tarde. Ese logo, además, ya viaja en cada cotización que el taller
  manda por WhatsApp.
- **La página pública sirve el logo por el token de la cotización**, no por el id del taller:
  en esa página el token es la única credencial y no se filtra ningún id interno.
- **El logo se normaliza en el servidor**: se decodifica —si no decodifica, no es una imagen y
  responde 400—, se reduce a 512 px de lado mayor y se reencoda PNG, que conserva la
  transparencia. SVG queda fuera: puede traer script y se serviría desde el origen de la API.
- **El logo del PDF va como bytes**, leídos del almacenamiento al generar el documento, y
  envueltos en `try/catch`: un bucket caído no puede impedir facturar.
- **Los datos de esta ficha son los que imprime la cotización y la factura.** Antes solo los
  ponía el instalador, y quedaban los de demostración.

Un taller nuevo no se crea por la API: se da de alta con
`dotnet run --project src/Garaj.Api -- provision-tenant …`, que crea el taller, su primera
sucursal y el usuario Dueño. Ver [deployment.md](deployment.md#6-alta-de-un-taller).

### Facturación con CAI

Opcional: un taller sin CAI factura igual, pero su PDF es un comprobante de entrega. Con el
CAI registrado, la factura sale con correlativo del SAR, rango autorizado, fecha límite, RTN
del cliente, desglose de exento y gravado, valor en letras y «Original: Cliente».

| Método | Ruta | Auth | Qué hace |
| --- | --- | --- | --- |
| GET | `/api/tenant/fiscal-ranges` | solo Dueño | Rangos del taller, el vigente de cada sucursal primero |
| POST | `/api/tenant/fiscal-ranges` | solo Dueño | Registra uno y desactiva el anterior de esa sucursal |
| DELETE | `/api/tenant/fiscal-ranges/{id}` | solo Dueño | Deja de emitir con él |

`POST /api/sales` y `POST /api/sales/close-work-order` aceptan `fiscal` (falso por defecto),
`customerTaxId` y `customerName`.

Decisiones que conviene conocer:

- **Un rango activo por sucursal**, con índice único parcial: dos activos dejarían el
  correlativo a suerte de cuál se lea primero.
- **La venta guarda una fotografía** del CAI, del rango y de la fecha límite, no una
  referencia: el rango se agota y se reemplaza, y una factura impresa no puede cambiar.
- **Un número consumido no vuelve**, ni cuando la factura se anula: eso es lo que exige el
  régimen, y la anulada ya se imprime con su sello.
- **Índice único sobre `(TenantId, FiscalNumber)`** filtrado a los no nulos: si dos cajas
  emiten a la vez, la segunda falla en la base en lugar de repetir un correlativo.
- **Rango agotado o CAI vencido no facturan**: responden 400 diciendo qué pasó. El Dueño
  puede emitir sin CAI mientras consigue el nuevo.
- **`fiscal` es falso por defecto** porque cada factura fiscal quema un número, y en un taller
  la mayoría de los clientes no la pide.
- **El ISV lo lleva solo la factura con CAI.** Con `fiscal: false` la venta se guarda con
  `taxRate` en cero, aunque el taller tenga ISV en su ficha y aunque se mande `taxRate` en el
  cuerpo. El impuesto se traslada al SAR con la factura que lo respalda: sin CAI no hay esa
  factura, y cobrarlo igual sería cobrarle al cliente un impuesto que nadie va a declarar.
- **El ISV va dentro del precio, no encima.** El precio del catálogo es lo que el cliente paga
  —así cotiza un taller por teléfono— y el documento lo desglosa hacia atrás:
  `total = subtotal − descuentos`, y `taxTotal = total − total / (1 + tasa)`. El total es el
  mismo con factura o sin ella; lo único que cambia es que aparezca el desglose. Antes se
  sumaba al final y el cliente que pedía factura pagaba un 15% más por la misma reparación.
- **Lo comprado en una casa de repuestos no se factura.** La línea se marca al cargarla
  (`boughtOutside`, con `supplierName` opcional) y el cierre la deja fuera de la venta: el
  cliente se la paga a la casa de repuestos, no al taller, así que no entra a caja ni a
  cuentas por cobrar. Sigue en la orden y en la cotización, con la casa escrita en la línea,
  porque el cliente tiene que ver el costo completo del trabajo.

  La bandera se pregunta y **no se deduce de que la línea sea manual**: a mano también se
  carga un repuesto del taller que sencillamente no está en el catálogo, y ese sí se factura.

  Al cerrar se puede pedir cobrarlos igual (`includeOutsideParts`). El criterio es a nombre de
  quién salió la factura de esa compra: si se la dieron al taller, ese repuesto es un gasto
  suyo y tiene que volver a salir como venta o queda un gasto sin ingreso que lo respalde; si
  salió a nombre del cliente, el taller nunca fue dueño. Por eso se pregunta y nace apagado.
- **El ISV de una cotización se prende por cotización.** Nace sin tasa. Con el impuesto dentro
  del precio, prenderla no cambia el total: cambia lo que el documento dice —cuánto lleva
  incluido, o que no lleva—, y eso depende de si ese trabajo se va a facturar con CAI.
- El RTN sale del que se mande, y si no del de la ficha del cliente; sin ninguno, la factura
  va a **consumidor final**.
- **A nombre de quién sale** es lo mismo: `customerName` manda, y si va vacío se usa el
  `billingName` de la ficha y, en su defecto, el nombre del cliente. Es para el caso de todos
  los días —el cliente pide la factura con el RTN de la empresa donde trabaja—, y **no toca el
  padrón**: la empresa no pasa a ser dueña del carro. Para que salga solo cada vez, se guarda
  en la ficha (`billingName` en `POST`/`PUT /api/customers`).
- **El nombre se congela en la venta** (`Sale.CustomerName`), como el CAI: si mañana corrigen
  el nombre del cliente, una factura ya emitida sigue diciendo a nombre de quién salió.
- **Arriba de L 10,000 no hay consumidor final**: sin RTN, la factura se emite con el número de
  identidad de la ficha del cliente, y sin ninguno de los dos responde 400 (Acuerdo 481-2017,
  art. 11). El rechazo ocurre antes de guardar, así que no quema ningún correlativo.
- La ficha del taller (`PUT /api/tenant`) tiene `address`, la **casa matriz**, que el régimen
  pide aparte de la dirección del establecimiento que emite —esa sale de la sucursal—.

### Estado de cuenta

Lo que un cliente debe hoy, factura por factura y con los abonos de cada una. Es la respuesta a
«¿cuánto le debo?», que antes había que armar a mano abriendo cada venta.

| Método | Ruta | Auth | Qué hace |
| --- | --- | --- | --- |
| GET | `/api/customers/{id}/statement` | Owner | El estado de cuenta |
| GET | `/api/customers/{id}/statement/pdf` | Owner | El mismo en PDF |
| GET | `/api/customers/{id}/statement/whatsapp` | Owner | Enlace de WhatsApp con el mensaje escrito |
| GET | `/public/statements/{token}` | — | Lo que abre el cliente, sin sesión |
| GET | `/public/statements/{token}/pdf` | — | Su PDF |
| GET | `/public/statements/{token}/logo` | — | El logo del taller para esa página |

Decisiones que conviene conocer:

- **Solo las facturas con saldo.** Una pagada ya no es una cuenta pendiente, y meterlas todas
  convertiría una hoja en el historial de todo lo que el cliente ha gastado en su vida.
- **`Customer.PublicToken` es la credencial**, igual que en la cotización: quien tenga el enlace
  ve lo que ese cliente debe, sin cuenta ni contraseña. Es lo que permite mandárselo a alguien
  que nunca va a instalar la app. Expone su nombre y sus facturas con saldo, nada más: ni el
  costo del taller, ni quién recibió cada abono, ni un id con el que llegar a otra parte de la
  API. Si un enlace se filtra, se corta cambiando el token de la fila.
- **La página pública es del web, no de la API** (`/c/{token}`), como `/q/{token}`: el cliente
  abre una página, no un JSON. Sale de `PublicBaseUrl`.
- **Sin saldo no hay enlace**: `whatsapp` responde 400. Mandarle un estado de cuenta en cero a
  alguien solo lo confunde.
- **No es documento fiscal** y el PDF lo dice en el pie: la factura es la de cada venta.
- **Es del Dueño.** El saldo de un cliente no es asunto del técnico, y el cliente lo ve por su
  enlace, no por la ruta del taller.

### Cargar el catálogo desde Excel

Un taller que arranca tiene su catálogo en un cuaderno o en una hoja de cálculo. La carga
existe para que no haya que teclearlo renglón por renglón.

| Método | Ruta | Auth | Qué hace |
| --- | --- | --- | --- |
| GET | `/api/parts/import/template` | Dueño o Encargado | La plantilla de repuestos en blanco (.xlsx) |
| POST | `/api/parts/import?apply=&branchId=` | Dueño o Encargado | Lee la plantilla llena; con `apply=false` es la vista previa |
| | | | La fila con un SKU que ya existe **corrige solo las columnas llenas**: la celda vacía no borra |
| GET | `/api/labor-services/import/template` | Dueño | La plantilla de mano de obra |
| POST | `/api/labor-services/import?apply=` | Dueño | Igual, para mano de obra |

Decisiones que conviene conocer:

- **La plantilla la genera el mismo código que la lee**
  ([CatalogSheets.cs](../backend/src/Garaj.Infrastructure/Documents/CatalogSheets.cs)): no hay
  un archivo suelto en el repositorio que se quede atrás cuando cambie una columna.
- **Las columnas se buscan por el nombre del encabezado**, sin acentos ni mayúsculas: alguien
  va a mover una columna o a agregar la suya, y eso no tiene por qué romper la carga.
- **Primero la vista previa.** El panel sube el archivo con `apply=false`, enseña fila por fila
  qué entra y qué está mal escrito, y solo entonces guarda. Cargar a ciegas trescientos
  renglones y descubrir después que la mitad tenía el precio en blanco es peor que no cargar.
- **Se actualiza por SKU o por código**, no se duplica: volver a subir el archivo con los
  precios corregidos es la forma de actualizarlos en bloque.
- **Las filas con error no entran, las demás sí.** Un archivo no se rechaza entero porque tres
  renglones estén mal: se corrigen y se vuelve a subir.
- **Mano de obra: «Cómo se cobra» decide**. Con `fijo` manda el precio fijo; con `hora`, la
  tarifa por hora y las horas que el sistema propone en cada trabajo.
- **Repuestos: las tres últimas columnas son de una bodega.** El catálogo es del taller, pero
  la existencia inicial, el mínimo y la ubicación son de una sucursal, y por eso la carga pide
  `branchId`. Sin él, una fila que las traiga se marca con error en vez de perderlas.
- **La existencia inicial entra como movimiento**, con su referencia «Carga inicial» y a
  nombre de quien sube el archivo: el stock no se edita, se mueve. Volver a subir el mismo
  archivo la suma otra vez —para corregir una cantidad mal contada está el ajuste por conteo—,
  y la plantilla lo advierte en su hoja de instrucciones.
- **Cada fila pasa por el validador de su DTO** (`SavePartValidator`,
  `SaveLaborServiceValidator`), el mismo que usa la pantalla: una celda más larga que su
  columna sale como el error de esa fila y no como un 500 de Npgsql a media carga.
- **Hasta 5,000 filas por archivo**, y la respuesta trae una muestra de 200 renglones de cada
  clase —los errores primero— en vez del archivo entero: los totales ya dicen cuántos son, y
  pintar tres mil renglones en pantalla no le sirve a nadie.
- **Dos consultas, no una por fila**: los SKU que ya existen y las existencias de esos mismos
  repuestos en esa bodega. Durante la carga se apaga la autodetección de cambios de EF —con
  tres mil filas el tiempo crecía con el cuadrado— y se pide una sola vez antes de guardar.

### Historial que se le manda al cliente

Lo que el taller le ha hecho a lo suyo, visita por visita. Es la otra mitad de la pregunta del
mostrador: el taller ya podía mirarlo en pantalla, pero no mandárselo.

| Método | Ruta | Auth | Qué hace |
| --- | --- | --- | --- |
| GET | `/api/customers/{id}/history/whatsapp` | Dueño o Encargado | Enlace de WhatsApp con el mensaje escrito |
| GET | `/public/history/{token}` | — | Lo que abre el cliente, sin sesión |

Decisiones que conviene conocer:

- **El token es el del estado de cuenta** (`Customer.PublicToken`): es el mismo cliente y el
  mismo enlace de siempre, así que no hay un token más que cuidar. El logo lo sirve
  `/public/statements/{token}/logo`, que usa ese mismo token.
- **Es del cliente, no del vehículo.** La página enseña todo lo que trae —el carro, la moto de
  la muchacha, el equipo—, agrupado, con el que vino hace menos primero. Un enlace por vehículo
  habría obligado a darle token propio a `Vehicle` y a `Equipment`.
- **Qué expone**: qué se le hizo, cuándo, el kilometraje de entrada y lo que se le facturó por
  esa visita. Ni el costo del taller, ni quién lo atendió, ni notas internas, ni un id con el
  que llegar a otra parte de la API. Las órdenes canceladas no salen: no se le hizo nada.
- **Sin visitas no hay enlace**: `whatsapp` responde 400.
- **La página pública es del web** (`/h/{token}`), como `/c/` y `/q/`. Sale de `PublicBaseUrl`.

### Libro de ventas

Lo que el contador pide cada mes para la declaración: factura por factura, con su CAI, el RTN
del cliente y el ISV.

| Método | Ruta | Auth | Qué hace |
| --- | --- | --- | --- |
| GET | `/api/reports/sales-book.csv?year=&month=&branchId=` | solo Dueño | El mes en CSV. Sin fechas, el mes en curso |

Decisiones que conviene conocer:

- **No es `revenue.csv`.** Aquel agrupa por periodo y por técnico y sirve para el negocio; este
  va factura por factura y sirve para el SAR. Son dos lectores distintos.
- **Las anuladas van incluidas y marcadas** en la columna `Estado`: el régimen exige reportar el
  número anulado, no esconderlo. El total del pie solo suma las vivas y dice cuántas se anularon.
- **El mes es el del taller** (−06:00): una factura del 31 a las siete de la noche pertenece a
  ese mes, no al siguiente.
- **Exento va en cero** porque todo se factura gravado al 15%. Si algún día hay líneas exentas,
  esa es la columna que cambia.
- **`;` y BOM**, como el otro CSV: es lo que abre Excel en español sin romper los acentos.

### Recordatorios del próximo servicio

A quién le toca servicio, según lo que el taller anotó al entregar el vehículo. Es trabajo que
hoy se pierde por no acordarse: el cliente vuelve cuando algo suena, no cuando le toca.

| Método | Ruta | Auth | Qué hace |
| --- | --- | --- | --- |
| GET | `/api/work-orders/reminders` | Owner | A quién llamar, el más atrasado primero |
| POST | `/api/work-orders/{id}/service-reminder` | Owner | El enlace de WhatsApp, y sella el aviso |

El próximo servicio se escribe al cerrar la orden: `nextServiceAt` y `nextServiceMileage` en
`POST /api/sales/close-work-order`. La pantalla de cierre los propone —tres meses y +5,000 km
sobre la lectura de la visita— y deja borrarlos.

Decisiones que conviene conocer:

- **Es opcional, y por eso se propone en vez de imponerse**: un cambio de aceite vuelve en tres
  meses, una reparación de frenos no vuelve. Sin `nextServiceAt` la orden no genera recordatorio.
- **La fecha manda; el kilometraje se muestra** («a los 45,000, última lectura 43,120»). No puede
  disparar el aviso: hasta que el vehículo no vuelve, el taller no sabe cuánto ha rodado.
- **Se cae solo cuando el cliente vuelve.** Si el vehículo tiene una orden abierta después de ese
  cierre, deja de aparecer: sin eso, la lista recordaría llamar a quien está en el taller.
- **Solo la última recomendación de cada vehículo**, no una por visita.
- **Avisar deja constancia** (`NextServiceRemindedAt`) y lo saca de la lista. Se sella al armar
  el enlace, no al enviarlo: no hay forma de saber si el mensaje salió, y de las dos
  equivocaciones posibles es mejor no volver a llamar que llamar dos veces. Con
  `includeReminded=true` se vuelven a ver.
- **Nada de mensajes automáticos.** Mandarlos solos exige la API de WhatsApp Business, plantillas
  aprobadas y pago por mensaje: es otro proyecto. Esto es una lista que el Dueño abre.

### Cierre de caja

Lo **cobrado** en un día, para cuadrarlo contra el efectivo del cajón al cerrar.

| Método | Ruta | Auth | Qué hace |
| --- | --- | --- | --- |
| GET | `/api/reports/cash-close?date=&branchId=` | Owner | El cierre del día. Sin `date`, hoy |
| GET | `/api/reports/cash-close.pdf` | Owner | El mismo en PDF, para archivarlo o firmarlo |

Decisiones que conviene conocer:

- **Cobrado no es facturado.** Una venta a crédito suma en `revenue` el día que se emite y aquí
  el día que el cliente paga; el abono de una factura de hace tres meses solo aparece aquí. Son
  dos preguntas distintas y por eso son dos reportes distintos.
- **La fuente son los abonos** (`SalePayment`), que ya son la única verdad del dinero: no hay
  ningún total que mantener al día.
- **El día es el del taller** (−06:00), no UTC: un abono de las 7 de la noche pertenece a la caja
  de ese día. Mande `date` a mediodía para no depender del desplazamiento del cliente.
- **Las ventas anuladas no suman, pero se informan** (`voidedCount`, `voidedAmount`): una caja
  que no dice lo que dejó fuera no sirve para cuadrar.
- **Trae quién recibió cada abono**, que es la pregunta de a quién se le pide la caja. Es un dato
  interno: no sale en el estado de cuenta del cliente.

### Seguimiento de la orden

El enlace que el taller manda por WhatsApp al recibir el vehículo y que sirve toda la
reparación: el cliente ve en qué va sin cuenta ni app. Responde a «¿ya está listo mi carro?»,
que es la llamada que más interrumpe al taller.

| Método | Ruta | Auth | Qué hace |
| --- | --- | --- | --- |
| GET | `/api/work-orders/{id}/whatsapp?kind=…` | Owner o Técnico | Enlace con el mensaje escrito |
| GET | `/public/work-orders/{token}` | — | Lo que abre el cliente, sin sesión |
| GET | `/public/work-orders/{token}/invoice.pdf` | — | Su factura, cuando ya se cerró |
| GET | `/public/work-orders/{token}/logo` | — | El logo del taller para esa página |

`kind` es `received` al recibir el vehículo, `ready` cuando está listo —lleva el total si ya se
facturó— e `invoice` para mandar la factura, que responde 400 si la orden no se ha cerrado.

Decisiones que conviene conocer:

- **`WorkOrder.PublicToken` es la credencial**, igual que en la cotización y el estado de cuenta.
  La página expone estado, pasos, fotos y —al cerrar— total y saldo. Nada más: ni el costo del
  taller, ni el precio de cada paso, ni el nombre del técnico, ni un id con el que llegar a otra
  parte de la API. Si un enlace se filtra, se corta cambiando el token de la fila.
- **Solo las fotos marcadas como visibles al cliente**, el mismo criterio que aplica el perfil
  Cliente, y siempre por URL prefirmada de 15 minutos: el bucket sigue siendo privado.
- **La línea de tiempo va curada**: las notas internas del taller no salen de ahí.
- **El Técnico también manda el enlace**: muchas veces es él quien entrega el carro. El Cliente
  no: el enlace es el que el taller le manda a él.
- **La página pública es del web** (`/o/{token}`), como `/q/{token}` y `/c/{token}`. Sale de
  `PublicBaseUrl`.

### Trabajos frecuentes

Lo que el taller repite —el cambio de aceite, las pastillas de adelante— guardado con sus pasos
y sus repuestos, para armar la orden de un toque en vez de teclearla. Hasta ahora no existía
ninguna plantilla: cada orden se escribía paso por paso, costara lo mismo el trabajo de todos
los días que el irrepetible.

| Método | Ruta | Auth | Qué hace |
| --- | --- | --- | --- |
| GET | `/api/job-templates?includeInactive=` | Owner o Técnico | La lista, el más usado primero |
| GET | `/api/job-templates/{id}` | Owner o Técnico | Uno, con sus pasos y repuestos |
| POST | `/api/job-templates` | solo Dueño | Alta a mano |
| POST | `/api/job-templates/from-work-order` | solo Dueño | **Guarda una orden ya hecha como plantilla** |
| PUT | `/api/job-templates/{id}` | solo Dueño | Reemplaza la plantilla entera |
| DELETE | `/api/job-templates/{id}` | solo Dueño | La da de baja (no la borra) |
| POST | `/api/work-orders/{id}/apply-template` | Owner o Técnico | Anexa los pasos y propone los repuestos |

Decisiones que conviene conocer:

- **El camino principal es `from-work-order`.** Los pasos, sus `LaborServiceId`, sus horas y los
  `PartId` ya están ahí y ya están bien porque salieron de un trabajo real que se cobró; teclear
  una plantilla desde cero es el camino secundario, para corregir. Los repuestos repetidos se
  agrupan: si se pidió más a media reparación, la plantilla dice cuántos lleva el trabajo, no
  repite el renglón.
- **Lo del catálogo no guarda precio, guarda la referencia.** El importe sale de
  `Part.SalePrice` y `LaborService.PriceFor` en cada consulta, así que subir mañana el precio de
  un repuesto no deja veinte plantillas mintiendo. Los totales del DTO son «a precios de hoy».
  Lo que **no** está en el catálogo sí guarda el suyo —`ManualLaborPrice` en el paso y
  `UnitPrice` en el repuesto—: no hay de dónde sacarlo después, y sin él el trabajo decía costar
  menos de lo que cuesta. Del catálogo esos campos se guardan en null: dos precios para la misma
  línea serían dos respuestas a la misma pregunta.
- **Aplicarla no mueve el inventario.** Cargar un repuesto del catálogo descuenta la bodega en
  ese momento, y al aplicar la plantilla el trabajo todavía no se ha hecho: se consumirían piezas
  que siguen en el estante, y una sola sin existencia haría fallar la aplicación entera dejando
  al técnico sin sus pasos por culpa de un empaque. Por eso vuelven en `suggestedParts`, con la
  existencia de esa sucursal en `available`, y se cargan uno a uno con `POST {id}/parts`.
  Los que están fuera del catálogo no traen precio —la plantilla no lo guarda— y hay que
  cargarlos a mano.
- **Se anexa, no se reemplaza.** Un trabajo real es «aceite *y* frenos»: dos plantillas seguidas
  suman pasos y la secuencia queda continua.
- **Aplicar es del Técnico también** —es quien arma el trabajo, como en `tasks` y `parts`—;
  administrarlas es del Dueño, como el resto del catálogo. Al Cliente se le niegan las dos cosas.
- **No se borran, se dan de baja**: `UsageCount` es histórico y hay órdenes que se armaron con
  ellas. Aplicar una dada de baja responde 409.
- Son del **tenant**, no de la sucursal: el trabajo se hace igual en las dos.

### Suscripción y plataforma

Lo nuestro, no del taller: hasta cuándo tiene pagada la mensualidad cada cliente, el aviso antes
de que se venza y el bloqueo si no paga. Antes de esto un taller dado de alta trabajaba para
siempre, pagara o no: `Tenant.IsActive` existía pero no lo consultaba nadie.

| Método | Ruta | Auth | Qué hace |
| --- | --- | --- | --- |
| GET | `/api/platform/tenants` | Plataforma | Los talleres, lo que vence primero arriba |
| GET | `/api/platform/usage?days=` | Plataforma | Uso por taller (7–365 días, 30 por omisión); el que menos se mueve, primero |
| GET | `/api/platform/tenants/{id}` | Plataforma | Ficha de cobro con el historial de pagos |
| POST | `/api/platform/tenants` | Plataforma | **Da de alta un taller**, su sucursal y su Dueño |
| POST | `/api/platform/tenants/{id}/owner` | Plataforma | Le crea un Dueño a un taller que ya existe |
| PUT | `/api/platform/tenants/{id}` | Plataforma | Corrige nombre, razón social, RTN y contactos |
| POST | `/api/platform/tenants/{id}/payments` | Plataforma | Registra el pago y corre el vencimiento |
| POST | `/api/platform/tenants/{id}/payments/{paymentId}/invoice` | Plataforma | Le emite el documento a un pago que se registró sin él |
| POST | `/api/platform/tenants/{id}/payments/{paymentId}/void` | Plataforma | Anula un pago registrado por error |
| POST | `/api/platform/tenants/{id}/courtesy` | Plataforma | Le regala meses: corre el vencimiento sin dinero y sin documento |
| PUT/DELETE | `/api/platform/tenants/{id}/agreement` | Plataforma | Acuerdo de pago, y quitarlo |
| PUT | `/api/platform/tenants/{id}/subscription` | Plataforma | Plan, cuota, vencimiento, gracia y los topes |
| POST | `/api/platform/repaso-de-avisos` | Plataforma | Corre el repaso de avisos del calendario |
| POST | `/api/platform/tenants/{id}/suspend` \| `/reactivate` | Plataforma | El corte definitivo |
| GET/PUT | `/api/platform/billing/settings` | Plataforma | Nuestros datos de emisor y el ISV con que facturamos |
| POST | `/api/platform/billing/fiscal-range` | Plataforma | Registra nuestro CAI y da de baja el anterior |
| GET | `/api/platform/billing/invoices/{id}` | Plataforma | El documento emitido |
| GET | `/api/platform/billing/invoices/{id}.pdf` | Plataforma | Su PDF, para mandárselo al taller |
| POST | `/api/platform/billing/invoices/{id}/void` | Plataforma | Lo anula. El pago queda |

### La API de facturación

Lo que llama el portal de otro servicio. **No lleva sesión**: la llave del servicio va en la
cabecera `X-Billing-Key` —nunca en la URL, que queda escrita en los registros—.

| Método | Ruta | Quién | Qué |
| --- | --- | --- | --- |
| POST | `/api/billing/invoices` | Llave del servicio | Emite el documento y devuelve su número |
| GET | `/api/billing/invoices/{id}.pdf` | Llave del servicio | El PDF de **su** documento; el de otro servicio responde 404 |

```http
POST /api/billing/invoices
X-Billing-Key: gbk_…
Idempotency-Key: pago-91823

{ "customer": { "name": "Distribuidora X", "legalName": "…", "taxId": "0801…" },
  "lines": [ { "description": "Mensualidad de noviembre", "quantity": 1, "unitPrice": 500 } ],
  "externalCustomerRef": "cli-0001",
  "fiscal": true,
  "paidOn": "2026-11-24",
  "paymentReference": "DEP-77123" }
```

- **`Idempotency-Key` es obligatoria.** El mismo valor del mismo servicio devuelve el documento
  que ya salió, con `alreadyIssued: true`. Se manda **una por cobro** —el id del pago en su
  sistema sirve—, no una por intento: sin esto, una respuesta perdida quema un segundo número
  del SAR por el mismo dinero. Hay índice único sobre (servicio, clave), así que ni dos
  reintentos simultáneos lo logran.
- **La llave se enseña una sola vez**, al generarla en Facturación → Servicios. Se guarda en
  hash —SHA-256 sobre 32 bytes de azar: no es una contraseña elegida por nadie, así que no hay
  diccionario que recorrer— y rotarla deja la anterior sin valor en el mismo acto.
- **`unitPrice` es el precio, no el total cobrado.** Con `fiscal: false` el documento sale por
  la suma de las líneas y sin impuesto; con `fiscal: true` se le suma el ISV encima, así que el
  `total` que vuelve es mayor que lo que suman las líneas. El portal enseña ese total, no el
  suyo.
- **Apagar el servicio le corta la emisión** sin borrarle el historial.
- El tope de peticiones va **por servicio**, partido por el hash de su llave: un portal con un
  bucle no deja sin facturar al otro.

| Método | Ruta | Quién | Qué |
| --- | --- | --- | --- |
| GET/POST/PUT | `/api/platform/billing/products[/{id}]` | Plataforma | Los servicios que cobramos |
| POST | `/api/platform/billing/products/{id}/key` | Plataforma | Llave nueva; **vuelve en claro una sola vez** |
| GET | `/api/platform/billing/invoices?search=&productId=&from=&to=&onlyVoided=` | Plataforma | Los documentos emitidos; se busca por número, cliente o RTN |
| POST | `/api/platform/billing/invoices` | Plataforma | **Emite a mano**: el servicio sin integrar y la factura suelta |
| GET | `/api/platform/billing/sales-book?year=&month=&productId=` | Plataforma | El libro de ventas del mes |
| GET | `/api/platform/billing/sales-book.xlsx?year=&month=` | Plataforma | El mismo libro en Excel, para el contador |

### La facturación de los tres servicios

El CAI es **uno solo para todo lo que cobramos** —GarajApp, StockRuta, Profeapp y lo que
venga—, porque el emisor es el mismo: la misma empresa y el mismo RTN. Lo que **no** vive aquí
es el padrón de clientes de los otros servicios: cada portal tiene el suyo, y lo que comparte
con esta consola es el número del documento.

- **`platform_products`** son los servicios, en tabla y no en un enum: el cuarto no puede pedir
  un despliegue. Cada uno lleva su llave de API en hash, para que su portal pida número.
- **La factura** quedó con dos orígenes posibles: `tenant_id` y `subscription_payment_id` son
  **nullables**. En GarajApp la factura nace del pago que corre el vencimiento del taller; en
  los otros servicios el cobro lo hizo su portal y aquí solo se emite, con
  `payment_reference` como texto y `external_customer_ref` para juntar los documentos de un
  mismo cliente sin tener su ficha.
- **`product_name` se copia en el documento**, como el nombre del cliente: renombrar el
  servicio mañana no reescribe lo emitido.

**El número se toma con un solo UPDATE atómico** (`NumeracionDePlataforma`), no leyendo y
sumando en memoria. Mientras las emitía una persona de a una daba igual; con tres portales
pidiendo número a la vez, dos leerían el mismo `next_number` y saldrían **dos documentos con el
mismo número del SAR**. Las condiciones del tope y de la fecha van en el `WHERE` del UPDATE
para que Postgres las reevalúe sobre la fila ya bloqueada. Si el guardado posterior falla queda
un hueco: un hueco se explica, un número repetido no.

### Los planes y los topes

`SubscriptionPlan`: `0` Heredado · `1` Básico · `2` Pro. El plan dice **con qué topes nace** el
taller; lo que manda después son los dos campos del taller, que se ajustan sin moverlo de plan:

| Campo del taller | Qué hace |
| --- | --- |
| `technicianLimit` | Cuántos técnicos **activos** admite. `null` es sin tope |
| `diagnosticsEnabled` | Si tiene el módulo de diagnóstico con escáner |

- **Heredado es el cero a propósito.** Los talleres de antes de que existieran los planes
  quedaron ahí con la migración: todo incluido y sin topes, que es lo que se les ofreció.
  Cambiarles el trato con un `ALTER TABLE` habría sido cobrarles por algo que ya tenían.
- **Con qué nace cada plan** —cuota sugerida, técnicos y diagnóstico— vive en un solo sitio,
  `Application/Common/Planes.cs`. Cambiar la oferta es cambiar ese archivo.
- **Cambiar de plan reescribe los dos topes** con los del plan nuevo, y entonces se ignora lo
  que venga en `technicianLimit` y `diagnosticsEnabled`: es lo que se espera al subir a alguien
  a Pro. Para mover solo un tope —el técnico de más que el taller paga— se manda el mismo plan
  y el número nuevo.
- **El tope se impone al crear y al reactivar un técnico**, no solo al crearlo: si no, se
  esquivaba dando de baja a uno, creando otro y volviendo a activar al primero. Responde **409**
  con el número incluido, y el mensaje no manda al Dueño a ninguna pantalla porque el tope no lo
  puede mover él.
- **El Dueño y los Encargados no ocupan lugar** —no son técnicos— y el cliente con app tampoco:
  cobrar por eso sería cobrarle al taller por tener clientes.

### Nuestra factura, la que recibe el taller

El documento **nace con el pago**: `POST /api/platform/tenants/{id}/payments` registra el
depósito y emite en la misma transacción. No hay facturas por cobrar que después haya que
anular, y no hay pago sin documento esperando a que alguien se acuerde.

- **Con CAI es factura; sin él, comprobante.** Mientras no haya rango vigente, el número sale
  de nuestra propia numeración (`C-000008`) y el PDF dice que no sustituye una factura fiscal.
  Pedir `fiscal: true` sin rango vigente **falla**, en vez de emitir en silencio un comprobante
  donde se esperaba una factura.
- **El ISV solo entra en la factura con CAI.** El comprobante no desglosa impuesto: sale por el
  precio pelado, con `taxRate` y `taxTotal` en cero. Con CAI, y cobrando el ISV por encima
  (`pricesIncludeTax: false`), el impuesto se suma al precio y el total sale más alto —el que
  quiere factura paga el 15% encima—. **El monto que se registra es el precio, no el depósito**:
  sin conceptos escritos se factura una línea por ese monto, y el total del documento es esa
  línea más el ISV cuando lo lleva.
- **Lo del taller se copia al emitir** —nombre, razón social y RTN—: si corrige su RTN el mes
  que viene, el documento de este mes tiene que seguir diciendo lo que decía.
- **El número de depósito es la llave contra el doble registro.** Si ya hay un pago de ese
  taller con esa referencia, el servidor responde 409: el doble clic corría el vencimiento dos
  meses y quemaba dos números del CAI.
- **Se anula, no se borra.** El documento sale marcado con su motivo: un número autorizado que
  desaparece es el que el SAR viene a preguntar. El **pago** también se anula en vez de
  borrarse, y al anularlo el vencimiento vuelve a donde estaba —cada pago guarda
  `PreviousPaidThrough`, porque restar meses no sirve: la fecha se corre desde donde estaba y
  no desde hoy—. Con pagos posteriores encima la fecha no se toca, para no quitarle al taller
  meses que sí pagó.
- **Los meses de cortesía son otra cosa que un pago en cero.** `POST
  /api/platform/tenants/{id}/courtesy` corre el vencimiento sin dinero, queda marcado
  (`isCourtesy`) y **nunca lleva documento**: emitirle un comprobante por cero al taller sería
  declararle al SAR una venta que no existió, y por eso emitirle uno después también falla. Se
  corre desde donde estaba el vencimiento, igual que un pago, así que el que arrastra tres
  meses y recibe uno sigue vencido: para que trabaje mientras tanto está el acuerdo de pago,
  que es la otra herramienta y no se confunde con esta. Como no hay documento, **no aparece en
  Ingresos**, que es lo correcto: regalar un mes no es facturar cero.

### El cronómetro de la orden

El tiempo de trabajo se mide en **tramos** (`work_order_time_entries`): el técnico toca
«Empezar» y «Parar» en la app, y cada tramo guarda de cuándo a cuándo. Es por orden y no por
paso, porque un cronómetro por cada paso se queda sin tocar.

- **La noche no cuenta.** El trabajo que sigue al día siguiente son dos tramos, no uno largo.
- **Empezar en otra orden cierra el anterior**: nadie trabaja en dos carros a la vez, y el
  tramo olvidado se comería la tarde entera. Queda marcado `AutoClosed`.
- **Ningún tramo pasa de 12 horas** al sumarse. El cronómetro que nadie paró el viernes no
  puede decir que se trabajaron sesenta horas; el reporte avisa cuántos quedaron sin parar,
  porque ese número es un techo y no el dato.
- **Lo presupuestado** sale de las horas de los pasos. El trabajo de precio fijo no las tiene
  y no se compara: no hay contra qué medirlo. Pasarse **no bloquea ni avisa**, solo se ve.

### El portón de versión

La app manda su versión en cada petición (`X-Garaj-Cliente: GarajApp/1.3.0+12`). Por debajo de
`AppVersion__MinimumBuild` la API responde **426** y la app enseña una pantalla que no deja pasar;
por debajo de `AppVersion__RecommendedBuild`, una franja que se puede cerrar. En cero —como vienen
las dos— no estorban a nadie.

No se bloquean nunca: `/api/app/version`, `/public/*`, `/health`, y todo lo que no manda la
cabecera, que es el panel web. Cómo y cuándo se suben los números está en
[deployment.md](deployment.md#forzar-la-actualización).

Decisiones que conviene conocer:

- **El estado se calcula, no se guarda.** `SubscriptionRules.For(tenant, hoy)` devuelve `Active`,
  `DueSoon`, `Grace`, `ReadOnly` o `Suspended` a partir de las fechas. Así no hace falta ningún
  proceso nocturno que un día no corra, y las tres bocas que lo preguntan —el bloqueo, el
  `/auth/me` y la lista del panel— contestan lo mismo por construcción.
- **Vencer no es quedarse sin datos.** Pasada la gracia, el taller **sigue consultando todo lo
  suyo**: lo que se corta es escribir. `GET` siempre pasa; `POST`, `PUT`, `PATCH` y `DELETE`
  responden **402** con el motivo en `detail`. El filtro va por método y no por lista de rutas
  para que la función que se escriba mañana quede cubierta el día que nace.
- **`/api/auth/*` nunca se bloquea**, o el taller vencido no podría ni entrar a leer. Y las
  peticiones anónimas tampoco: que el cliente final apruebe su cotización mientras el taller debe
  es deliberado —la deuda es del taller, no suya—.
- **Suspender es otra cosa**: corta el login (401), no solo la escritura. Es una decisión a mano
  y gana incluso sobre un acuerdo de pago vigente.
- **El acuerdo de pago** (`UnblockedThrough` + nota) devuelve el trabajo a un taller vencido hasta
  la fecha acordada. Se cancela solo al registrar el pago.
- **El aviso solo le llega al Dueño**: `/auth/me` trae `subscription` con el texto ya redactado, y
  al Técnico y al Cliente les llega `null`. Lo que no se manda no se puede enseñar por error.
- **Registrar un pago corre la fecha desde el vencimiento anterior**, no desde hoy: quien paga
  tarde no pierde los días que ya pagó, y quien arrastra meses sigue debiendo.
- **Un taller sin `paidThrough` no se bloquea nunca.** Es el caso de los que existían antes de
  esto: el silencio no puede convertirse en un corte.

Sobre el perfil `Platform`, que es la llave maestra del sistema:

- **No pertenece a ningún taller** y por eso no ve los datos de ninguno: su token va sin taller,
  así que el global query filter le devuelve cero órdenes, cero clientes y cero existencias. No es
  una regla que haya que recordar escribir en cada endpoint nuevo; es la estructura.
- **Solo se crea por consola**, con `dotnet run --project src/Garaj.Api -- create-platform-user`.
  Si el panel pudiera crear otro, una sesión robada bastaría para fabricarse llaves nuevas.
- El alta de talleres desde el panel llama al **mismo `TenantProvisioner`** que el comando de
  consola, que sigue existiendo. La contraseña del Dueño vuelve **una sola vez** en la respuesta.
- **`{id}/owner` es el rescate.** Un taller puede quedarse sin nadie que entre: el Dueño perdió la
  contraseña, borró su cuenta desde la app o se fue del negocio. Sus datos están intactos y desde
  adentro no hay forma de abrirlo, porque restablecer contraseñas es una acción del propio taller.
  No toca al Dueño que exista: agrega otro.

### Datos de demostración

| Método | Ruta | Auth | Qué hace |
| --- | --- | --- | --- |
| POST | `/api/demo/seed` | Owner | **Borra todo** y siembra un taller con semanas de historia |

Apagado por defecto: sin la configuración `Demo:AllowSeeding` responde 404 y no existe para
nadie. Además exige rol Dueño y la frase `BORRAR Y SEMBRAR` en el cuerpo. Los tres cerrojos
están porque la operación no tiene vuelta atrás. Ver [demo.md](demo.md).

### Reglas de alcance

Son la parte que hay que respetar al agregar endpoints nuevos. Viven en
[AccessScope](../backend/src/Garaj.Application/Common/AccessScope.cs) y se aplican en cada
servicio, no en los controladores.

| Perfil | Qué ve |
| --- | --- |
| Dueño | Todo el taller |
| Técnico | Solo las órdenes asignadas a él y las sucursales donde trabaja |
| Cliente | Solo sus datos, sus vehículos y las órdenes de esos vehículos |

Pedir un recurso fuera del alcance devuelve **404, no 403**: un 403 confirmaría que el id
existe. Las entradas de la línea de tiempo marcadas `isVisibleToCustomer: false` se omiten
para el Cliente.

### Verificación

```bash
# Con la API corriendo y el seeder aplicado
python3 backend/tests/smoke/fase1_smoke.py

# Fase 2: sube archivos de verdad a MinIO, así que hace falta `docker compose up -d`
python3 backend/tests/smoke/fase2_smoke.py

# Fase 3: inventario
python3 backend/tests/smoke/fase3_smoke.py

# Fase 4: cotizaciones, PDF y el link público
python3 backend/tests/smoke/fase4_smoke.py

# Fase 5: ventas y reportes
python3 backend/tests/smoke/fase5_smoke.py

# Fase 6: avisos, dispositivos y la cita que pide el cliente
python3 backend/tests/smoke/fase6_smoke.py

# Fase 7: recepción en el mostrador, diagnóstico y documentos en PDF
python3 backend/tests/smoke/fase7_smoke.py

# Fase 8: crédito, abonos y costo en existencias
python3 backend/tests/smoke/fase8_smoke.py

# Fase 13: el cobro de la suscripción, el aviso, el bloqueo y el acuerdo de pago
python3 backend/tests/smoke/fase13_smoke.py

# Postventa: reabrir una orden, anular con plazo y la ficha de recepción
python3 backend/tests/smoke/fase14_postventa.py
```

Se pueden encadenar en ese orden sobre una base recién sembrada.

**El script escribe en la base**: entrega órdenes, aprueba requerimientos y crea clientes.
Está pensado para correr contra la base local, no contra Supabase. Para dejarla como estaba
hay que recrearla — y el `DROP DATABASE` falla en silencio si la API sigue conectada, así
que primero se detiene:

```bash
pkill -f "Garaj.Api"
docker exec garaj-postgres psql -U garaj -d postgres \
  -c "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname='garaj';" \
  -c "DROP DATABASE IF EXISTS garaj;" -c "CREATE DATABASE garaj OWNER garaj;"
```

El mismo cuidado aplica a las pruebas del móvil: si el smoke corre en paralelo, las órdenes
que el test espera encontrar abiertas ya estarán entregadas.

### Claims del access token

| Claim | Contenido |
| --- | --- |
| `sub` / `nameidentifier` | Id del usuario |
| `role` | `Owner`, `Technician` o `Customer` |
| `tenant_id` | Taller del usuario; el DbContext filtra por él |
| `branch_ids` | Sucursales asignadas, separadas por coma (vacío en el Dueño: las ve todas) |
| `customer_id` | Solo en perfil Cliente |

### Rotación de tokens

El access token dura 30 minutos y el refresh 30 días. Cada refresco **revoca** el token usado
y emite uno nuevo. Si llega un refresh token ya revocado se cierran todas las sesiones del
usuario: significa que alguien lo interceptó. Por eso web y móvil serializan el refresco en
una sola petición en vuelo.

