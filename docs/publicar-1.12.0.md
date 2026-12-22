# Publicar la 1.12.0 (26)

Lo que hay que hacer, en orden, para que la 1.12.0 llegue a las dos tiendas. Los textos de la
ficha no se tocan: siguen sirviendo los de [app-store.md](app-store.md) y
[play-store.md](play-store.md). Lo que cambia en cada versión son las **notas** y el paquete.

Qué lleva esta versión **en la app**: la cotización que nace sin orden —la del que llama solo
a preguntar cuánto le sale—, y los dos destinos de una cotización aprobada: abrirla como orden
de trabajo o cobrarla de una vez como venta rápida. Más la pantalla propia de **Cotizaciones**,
con el editor de líneas que antes solo existía dentro de la orden.

Qué **no** va por la tienda, porque es del panel y ya está desplegado: el alta de cotizaciones
desde la vista de Cotizaciones, el botón «Cotizar» de la bandeja de Requerimientos y los dos
botones de salida de la cotización.

> **La 1.11.0 (25) ya está en las dos tiendas.** Por eso esta sube a la 26 y las notas hablan
> solo de lo nuevo. Si al terminar el escalonado todavía no se puso
> `AppVersion__RecommendedBuild = 25` en Render, ya no hace falta: se pone 26 al final de esta
> lista.

---

## 1. Antes de compilar

| Comprobación | Cómo |
| --- | --- |
| El móvil analiza limpio | `cd mobile && flutter analyze` |
| Las pruebas del móvil pasan | `cd mobile && flutter test` — incluye la del router, la que caza una pantalla nueva que no está en las listas de rutas y termina mandando al inicio |
| Las pruebas del servidor pasan | `cd backend && dotnet test` (las de `RequiereBaseLocal` necesitan la base local del puerto 5434) |
| El panel compila **de verdad** | `cd web && npm run build` — `vue-tsc --noEmit` deja pasar errores que tumban el despliegue |
| Los recorridos a mano | §5 de este documento |

**El servidor va primero.** La app nueva llama a `POST /api/quotes`, a
`POST /api/quotes/{id}/work-order` y a `POST /api/quotes/{id}/sale`, y lee `reason`, `saleId`
y `saleNumber` del detalle. Si la API de producción no los entiende todavía, la pantalla carga
pero los dos botones nuevos dan error desde el primer toque. Eso ya se desplegó con el commit
`9d0463a`, que además lleva la migración `LaCotizacionSuelta` —Render la aplica al arrancar—.

---

## 2. Compilar

```bash
# Cambió `version:`, así que el clean no es opcional
cd mobile && flutter clean && flutter pub get

# iOS — App Store
flutter build ipa

# Android — Google Play
flutter build appbundle --release
```

**En ese orden.** `flutter clean` borra `build/ios/`, así que un clean después del `ipa` se
lleva el paquete que se acaba de hacer.

> **Esta versión subió las herramientas de Android.** Flutter 3.50.1 trae un plugin de Gradle
> compilado contra AGP 9, y el proyecto venía en Gradle 8.12 + AGP 8.9.1 + Kotlin 2.1.0: el
> `.ipa` salía sin problema pero `bundleRelease` ni arrancaba. Se subió a lo que pide esa
> versión de Flutter —**Gradle 9.5.0, AGP 9.3.1, Kotlin 2.4.20**— copiando lo que ya estaba
> probado en StockRuta, que publicó en Play con este mismo Flutter. Con eso vinieron tres
> cambios más: Java 17 en vez de 11, el `jvmTarget` fuera del bloque `android` —AGP 9 ya no
> acepta `kotlinOptions` ahí—, y subirles el `compileSdk` a 36 a los plugins que todavía se
> declaran contra uno más viejo, porque AGP 9 se niega a compilar con una dependencia atrás.
> El apaño de `receive_sharing_intent` sigue, pero ahora en la 11: su Java dejó de ser 1.8.
>
> **Es un cambio de toolchain, no de código**, pero el paquete de Android se armó entero con
> herramientas nuevas. Antes de subirlo a Play conviene instalar el `.aab` en un teléfono
> Android de verdad y dar una vuelta —abrir una orden, una foto, un aviso y compartir un
> informe al escáner, que es lo que toca `receive_sharing_intent`—. El escalonado de §4 es la
> otra red: esta vez no es una formalidad.

Dos comprobaciones que cuestan una tarde si se olvidan:

- **El número de compilación.** Xcode lo sube solo al exportar si ese número ya existe en App
  Store Connect. Hay que **leerlo del paquete**, no del `pubspec.yaml`:

  ```bash
  cd /tmp && rm -rf ipacheck && mkdir ipacheck && cd ipacheck
  unzip -q ~/dev/garaj-app/mobile/build/ios/ipa/*.ipa "Payload/*/Info.plist"
  /usr/libexec/PlistBuddy -c "Print :CFBundleShortVersionString" -c "Print :CFBundleVersion" Payload/*.app/Info.plist
  ```

  El `.aab` no tiene ese problema: Gradle usa el del `pubspec`.

- **Que el paquete lleve el código nuevo.** Mirar la versión no sirve. Hay que buscar un texto
  del código nuevo dentro del binario, y en Latin-1 **y** UTF-16 —Dart guarda en UTF-16 lo que
  lleva tildes—. De esta versión sirven `/work-order`, `Cobrada en la venta`,
  `Nace en borrador` y, con tilde, `Qué se cotiza`.

---

## 3. Lo que se pega en cada consola

Las dos notas están en [notas-de-version.md](notas-de-version.md), bloque **1.12.0 (26)**: la
de Play son 436 caracteres de los 500 que deja, y la de App Store va entera.

| Dónde | Qué |
| --- | --- |
| App Store Connect → la versión 1.12.0 | Novedades de esta versión; subir el `.ipa` con Transporter |
| Play Console → Producción → Nueva versión | El `.aab`; «Novedades» en es-419 |

Nada que declarar de nuevo en **Play → Seguridad de los datos**: esta versión no pide un
permiso más ni manda nada a ningún tercero. Lo que se agregó son pantallas que hablan con la
misma API.

---

## 4. Al publicar

**Lanzamiento escalonado, siempre.** No existe volver atrás: lo único que se puede hacer con
una versión mala es detenerla, y si salió al 100% no hay nada que detener. Los umbrales están
en [deployment.md §8](deployment.md#umbrales-para-seguir-subiendo).

Y cuando las dos consolas enseñen que la mayoría ya está en la 26, en Render:

```
AppVersion__RecommendedBuild = 26
AppVersion__Message = Actualice para cotizar sin abrir una orden.
```

`AppVersion__MinimumBuild` no se pone. Esa es para el día que algo rompa de verdad.

---

## 5. Los recorridos a mano

La cotización suelta, de punta a punta:

1. **Nace sin orden.** Más → Trabajo → **Cotizaciones** → «Cotizar». Busque el vehículo,
   elija la sucursal, escriba el motivo y créela. Tiene que quedar en **borrador** y abrirse
   su detalle.
2. **Desde el requerimiento.** En la bandeja de Requerimientos del panel, «Cotizar». La
   cotización tiene que nacer con lo que reportó el cliente de motivo, y el requerimiento
   quedar en **Cotizado**.
3. **Las líneas.** Agregue un repuesto del catálogo y una mano de obra. La bodega **no se
   mueve**: compruébelo en Inventario antes y después.
4. **El borrador no se convierte.** Con la cotización todavía en borrador, los dos botones de
   salida no tienen que ofrecerse.
5. **Mandarla y aprobarla.** Mándela por WhatsApp y apruébela desde el enlace público.
6. **Abrir la orden.** «Abrir la orden». El motivo tiene que ser la descripción de la orden y
   la mano de obra entrar como tarea **con el precio cotizado**, aunque el catálogo diga otro.
   Los repuestos **no** entran solos: se traen con «Traer los N de COT-…», y siguen sin mover
   bodega hasta confirmarlos.
7. **No se convierte dos veces.** Vuelva a la cotización: tiene que decir «Es de la orden N» y
   ya no ofrecer ninguna de las dos salidas.
8. **Cobrar ahora.** Con otra cotización aprobada, «Cobrar ahora»: forma de pago, abono y la
   casilla del CAI. Esa sí **baja la existencia en el acto** —compruébelo en Inventario— y la
   cotización tiene que decir «Cobrada en la venta N».
9. **Lo comprado afuera.** Si la cotización lleva un repuesto marcado como comprado afuera, la
   venta tiene que pasar igual y ese renglón **no** puede tocar la bodega: nunca entró.
10. **Sin existencia.** Cotice más repuesto del que hay y cóbrela: tiene que cortar diciendo
    cuánto queda y cuánto se pide, y no dejar la venta a medias.
11. **El CAI.** Marque «Con CAI» en un taller con tasa 0: la pantalla tiene que avisar antes
    de dejarlo seguir.
12. **El Técnico no manda.** Con sesión de Técnico, el renglón de Cotizaciones no tiene que
    salir en «Más», y entrar a `/cotizaciones` a la fuerza tiene que devolver al inicio.

Y lo de siempre antes de soltar: abrir una orden, cargar un repuesto del catálogo, cotizar,
mandar por WhatsApp, aprobar desde el enlace y facturar.
