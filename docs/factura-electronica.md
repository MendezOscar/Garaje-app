# Factura electrónica (Acuerdo 739-2026)

El 7 de diciembre de 2026 salió en *La Gaceta* No. 37,314 el **Acuerdo No. 739-2026** de la
Secretaría de Finanzas, que reforma el Reglamento del Régimen de Facturación (Acuerdo
481-2017) para habilitar los **Sistemas de Autorización de Emisión Electrónica (SAEE)**: el
sistema del obligado tributario conversa por API con el SAR para crear, firmar, transmitir y
validar cada documento fiscal.

Este documento está escrito para el día que toque implementarlo. No hay nada que programar
todavía, y abajo se explica por qué. Lo que sí hay es una lista de lo que va a cambiar, de lo
que conviene dejar preparado y de las gestiones que no son de código.

Hoy, de todos los talleres, **solo Inversiones Coal tiene un rango de facturación registrado**
(un CAI). El resto emite comprobantes de entrega sin valor fiscal, y GarajApp emite sus propias
facturas de suscripción con su rango aparte ([PlatformFiscalRange](../backend/src/Garaj.Domain/Entities/PlatformBilling.cs)).
Son dos frentes distintos y los dos quedan alcanzados.

---

## 1. Cuándo

| Hito | Fecha |
| --- | --- |
| Publicación en La Gaceta | 7 de diciembre de 2026 |
| Entrada en vigor del Acuerdo | ~6 de enero de 2027 (30 días calendario después) |
| Obligatoriedad de emitir electrónico | **sin fecha**: la fija el SAR en otro Acuerdo (art. 57) |
| Protocolos tecnológicos (JSON Schema, CAEE, plazos) | **sin fecha**: otro Acuerdo del SAR (art. 58) |

La entrada en vigor del 739-2026 solo abre la puerta. Nada obliga a nadie hasta que el SAR
publique:

1. El **Acuerdo de obligatoriedad** (art. 57), que dice quiénes y desde cuándo, y que puede
   venir precedido de **pilotajes** con un grupo reducido de obligados tributarios.
2. Los **protocolos tecnológicos** (art. 58), que definen el formato JSON y su JSON Schema, los
   catálogos de bienes y servicios, el algoritmo del CAEE, el uso del certificado de firma y el
   plazo de transmisión (que por reglamento nunca puede pasar de 24 horas).

**Por eso no se escribe el integrador ahora.** El esqueleto del JSON y el algoritmo del CAEE
los define el SAR; construir contra una suposición es trabajo que se tira. Lo que se hace ahora
es lo que no depende del protocolo (sección 5) y las gestiones (sección 6).

**El disparador del desarrollo es la publicación de esos dos Acuerdos.** Vale la pena revisar
*La Gaceta* y el portal del SAR cada cierto tiempo.

---

## 2. Las piezas nuevas del documento fiscal

### CAEE — Código de Autorización de Emisión Electrónica
Código único por documento, generado con el algoritmo que publique el SAR (art. 4 num. 9).
**No reemplaza al CAI**: conviven. La consulta de validez de un documento electrónico se hace
por CAEE (art. 39).

### Firma Electrónica Avanzada
Certificada por el SAR, creada con medios que el titular mantiene **bajo su control exclusivo**
(art. 4 num. 46). Va en todo documento fiscal electrónico (art. 35-A) y en todo documento de
anulación (art. 41).

> La firma es **siempre del obligado tributario** —el taller—, aunque el CAEE lo genere el
> sistema de un tercero (art. 54 num. 2). Esto es lo que obliga a GarajApp a custodiar o a
> invocar un certificado **por inquilino**, no uno propio.

### Transmisión en 24 horas
Todo documento emitido se transmite al SAR dentro del plazo de los protocolos, que como máximo
es **24 horas después de la emisión** (art. 54). Y lo determinante:

> «Solo se considerarán como Documentos Fiscales Electrónicos válidos aquellos que hayan sido
> recibidos y procesados por la Administración Tributaria» (art. 39 y 54).

Un documento emitido y no transmitido no vale. Eso convierte la transmisión en un asunto de
disponibilidad, no de "mandarlo cuando se pueda".

### Documento Electrónico de Anulación
Reemplaza al sello "ANULADA" del papel (art. 41). No necesita aprobación previa del SAR, pero
lleva firma avanzada y se transmite también en ≤24 h. Contenido obligatorio:

- número correlativo del documento anulado,
- datos y RTN del emisor,
- CAI del documento anulado,
- CAEE del documento anulado, si se generó,
- fecha de emisión de la anulación,
- firma electrónica avanzada.

### Representación gráfica
El PDF deja de ser la factura y pasa a ser un **dibujo** de ella (art. 4 num. 47 y art. 35-B).
Lleva todos los requisitos del documento salvo la firma, más:

- el **CAEE**,
- una **URL** al portal del SAR para consultar y descargar el documento y validarlo,
- esta leyenda, literal:

  > «Este documento es una representación gráfica del Documento Fiscal Electrónico, emitida
  > únicamente para facilitar la lectura de su contenido pero que no lo sustituye».

Se pueden agregar logo, eslogan y sitio web. **Ya no es obligatorio resguardarla** (art. 5 y 41):
lo que se resguarda es el documento electrónico. Tampoco hay original y copia en electrónico.

---

## 3. GarajApp es «Prestador de Servicios de Emisión»

El art. 4 num. 51 crea la figura: *la persona natural o jurídica que ofrece su sistema
informático a otros Obligados Tributarios para que emitan y transmitan sus Documentos Fiscales
Electrónicos*. Eso es exactamente lo que GarajApp hace con los talleres. No hay salida por
diseño: aunque el taller "emita con su sistema", el sistema es ajeno.

Lo que implica:

- **Inscribir la actividad económica como PSE** ante el SAR (art. 54-A num. 9).
- **Aprobar las pruebas de autorización** del SAR (num. 8). El SAR publica en su portal la lista
  de los PSE que las superaron.
- El **CAEE lo genera el sistema del PSE**; la **firma sigue siendo la del taller** (art. 54 num. 2).
- El PSE **no sustituye al obligado tributario** ante el SAR, pero **responde civil y penalmente
  frente a él** por las faltas que le sean imputables (art. 54).

Esa última línea cambia la exposición legal del negocio. Antes de ofrecer facturación electrónica
a un cliente conviene tener resuelto el contrato (qué se garantiza y qué no), el SLA de
transmisión y, si aplica, un seguro. Es conversación de ahora, no del día del despliegue.

El caso de las facturas de suscripción de GarajApp es más simple: ahí GarajApp es el obligado
tributario y emite con su propio sistema, así que genera su propio CAEE y firma con su propio
certificado (art. 54 num. 1).

---

## 4. Los requisitos que el SAR va a auditar

Del art. 54-A. Lo que le toca al **taller** (y que conviene pedirle antes de habilitarlo):

1. Estar inscrito en el RTN.
2. Tener **actualizados** domicilio fiscal, teléfono y correo en el RTN.
3. **No tener obligaciones tributarias formales ni materiales pendientes.**
4. Acceso permanente a internet.
5. Registrar los datos del sistema computarizado o el uso del sistema de un tercero —aquí se
   declara que usa GarajApp.
6. Capacidad de transmitir documentos y anulaciones por API dentro del plazo.
7. Que el software cumpla las especificaciones técnicas de la tabla de abajo.
8. Aprobar las pruebas de autorización del SAR.

Lo que le toca al **software** (num. 7):

| Requisito | Dónde está GarajApp |
| --- | --- |
| a. Facturación integrada al menos a un sistema contable o **de inventarios** | ✅ inventario y kardex |
| b. Mecanismos de seguridad y **controles de auditoría** | ⚠️ parcial: hay bitácora de algunas acciones; falta auditoría formal por documento fiscal |
| c. Persistencia y disponibilidad inmediata del histórico | ✅ Postgres, reportes y libro de ventas |
| d. Generar **JSON** y trasladarlo por servicios web | ❌ por construir; el schema aún no existe |
| e. Emitir con todos los requisitos del reglamento | ✅ la base está hecha con el CAI |
| f. Si hay **pago electrónico**, informarlo al SAR | ⚠️ aplica el día que se integre una pasarela |

---

## 5. Qué dejar preparado (no depende del protocolo)

En orden de lo que más cuesta meter después:

1. **Campos en la factura.** Sobre [Sale](../backend/src/Garaj.Domain/Entities/Sale.cs) y
   [SubscriptionInvoice](../backend/src/Garaj.Domain/Entities/PlatformBilling.cs), al lado de la
   fotografía fiscal que ya existe: `Caee`, `SignedAt`, `TransmittedAt` y un estado
   (`pendiente` / `aceptado` / `rechazado` / `anulado`). Agregarlos cuando ya haya facturas
   emitidas es una migración con datos históricos que adivinar.

2. **Cola de transmisión con reintentos.** El riesgo operativo real es el taller sin internet:
   la venta se emite igual y quedan 24 horas. Hace falta cola persistente, reintento con espera
   creciente, y un aviso cuando un documento se acerca al plazo. Nunca un `await` dentro del
   controlador de la venta: si el SAR está caído, el taller no puede dejar de vender.

3. **Separar la representación gráfica del documento fiscal.** Hoy
   [InvoicePdf](../backend/src/Garaj.Infrastructure/Documents/InvoicePdf.cs) *es* la factura.
   Mañana es un dibujo de un JSON firmado. Conviene que el PDF se arme desde los mismos datos
   que se van a serializar, no desde la entidad directamente.

4. **La anulación tiene que emitir un documento.** Hoy anular marca la venta y nada más. Mañana
   genera un documento electrónico de anulación, lo firma y lo encola. Vale la pena que la
   anulación ya pase por un servicio propio y no por un `IsVoided = true` suelto.

5. **Custodia del certificado por inquilino.** Decidir temprano si el certificado del taller
   vive en el servidor (con todo lo que eso implica de resguardo) o si la firma se delega a un
   componente del lado del taller. Es la decisión de arquitectura más cara de revertir.

6. **La pantalla de rangos CAI va a necesitar compañía.** En
   [WorkshopView.vue](../web/src/views/owner/WorkshopView.vue) y
   [BillingView.vue](../web/src/views/platform/BillingView.vue) hay que poder ver el estado de
   transmisión de cada documento y reintentar a mano uno rechazado.

---

## 6. Gestiones que no son de código

- Averiguar en el SAR el trámite de **inscripción como Prestador de Servicios de Emisión**.
- Averiguar cómo se obtiene el **certificado de firma electrónica avanzada** y qué le toca
  tramitar a cada taller.
- **Pedir entrar al pilotaje** si el SAR abre convocatoria (art. 57). Es la mejor forma de llegar
  con el integrador probado antes que la competencia, y el reglamento reconoce eximentes de
  responsabilidad por fallas de los programas que facilite la propia autoridad.
- Revisar el **contrato con los talleres**: qué garantiza GarajApp sobre la transmisión y qué no.
- Vigilar *La Gaceta* por los dos Acuerdos pendientes.

---

## 7. El día de la obligatoriedad: lo que se rompe

Del **art. 76**, y es lo que más le pega a lo que ya existe:

> A partir de la fecha en que sea obligatorio emitir documentos fiscales electrónicos, **no
> podrán utilizarse comprobantes por otra modalidad, aunque no se haya alcanzado la fecha límite
> de emisión ni se haya agotado el rango autorizado.**

O sea: el CAI de Inversiones Coal deja de servir de un día para otro, con números sin usar
adentro. Y hay que **notificar los no utilizados dentro de los primeros 10 días hábiles del mes
siguiente**, por el sistema que el SAR disponga.

Lo que eso exige del sistema:

- un interruptor por taller que corte la emisión con CAI y la pase a electrónica, sin tocar las
  facturas ya emitidas;
- saber cuántos números quedaron sin usar en el rango —eso ya lo da
  [FiscalRange.Remaining](../backend/src/Garaj.Domain/Entities/FiscalRange.cs)— para poder
  notificarlos;
- lo mismo para el rango propio de GarajApp.

Otro detalle menor del mismo artículo: donde los instructivos aduaneros digan "Boleta de Venta",
se entiende **Factura**.

---

## 8. El Acuerdo

El texto completo está en *La Gaceta* No. 37,314 del 7 de diciembre de 2026, páginas 41 a 56.
Artículos que importan para esto:

| Artículo | Qué dice |
| --- | --- |
| 4 num. 9, 46, 47, 50, 51 | Definiciones: CAEE, firma avanzada, representación gráfica, URL, PSE |
| 35-A | Requisitos comunes del documento electrónico: firma + CAEE |
| 35-B | Requisitos de la representación gráfica, con la leyenda literal |
| 39 | Solo vale lo recibido y procesado por el SAR; validación por CAEE |
| 41 | Documento electrónico de anulación |
| 53-A | Oficina Virtual: obligatoria para constancias de donación y recibos por honorarios |
| 54 | Alcance del SAEE: API, quién firma, quién genera el CAEE, las 24 horas |
| 54-A | Requisitos para emitir por SAEE (los de la sección 4) |
| 57 | Incorporación gradual y pilotajes |
| 58 | Protocolos tecnológicos: JSON, JSON Schema, catálogos, CAEE |
| 76 | Período de transición: el corte y los 10 días hábiles |
