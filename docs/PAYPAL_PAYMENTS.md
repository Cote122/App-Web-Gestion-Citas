# Pagos con PayPal Sandbox y Caja

El pago se habilita cuando el paciente responde **Sí, asistiré**. Esa respuesta expresa la intención de asistir, pero la asistencia permanece pendiente hasta que PayPal o Caja acreditan el pago. La API crea el registro pendiente con el precio de la especialidad en soles y abre un popup con PayPal Expanded Checkout. PayPal recibe el importe equivalente en dólares. Las credenciales, la conversión, la creación de órdenes y la captura permanecen en el backend.

## Flujo

1. El paciente indica que asistirá; la asistencia continúa pendiente de pago.
2. La aplicación abre el popup de pago dentro de **Mis citas**.
3. El paciente elige **Pagar con PayPal**, **Pagar con tarjeta** o **Cancelar**.
4. El popup muestra el precio en `PEN`, su equivalente en `USD` y el tipo de cambio aplicado.
5. Para tarjeta, los campos de número, vencimiento y CVV son componentes alojados por PayPal; la aplicación no recibe ni almacena esos datos.
6. La API crea una orden con intención `CAPTURE`; después de la aprobación, el backend captura y valida el importe convertido, la moneda y el identificador de captura.
7. Cuando el pago queda `Pagado`, la API confirma la asistencia en la misma operación. Cerrar o cancelar el popup no confirma la asistencia.
8. Caja ve el precio de la cita en soles y el cargo de PayPal en dólares; además, puede generar otro enlace o registrar efectivo en soles. La validación manual solo aparece después de un error automático.

Cada orden se guarda como un intento independiente. Al generar otra orden o enlace, el intento anterior queda como `Reemplazado`. Un pago confirmado genera un número de comprobante interno y no puede registrarse por segunda vez.

La interfaz usa **PayPal JavaScript SDK v6**. El backend genera un token de cliente efímero y seguro para el navegador; nunca expone `ClientSecret`. El flujo por enlace y la pantalla `/app/payments/paypal-return` se mantienen para los enlaces que Caja envíe manualmente.

## Habilitar pagos directos con tarjeta

En el PayPal Developer Dashboard, abrir la aplicación REST Sandbox usada por el proyecto y habilitar **Expanded Credit and Debit Card Payments**. La disponibilidad final depende de la elegibilidad que PayPal devuelve para la cuenta, país y moneda.

Si esa capacidad todavía no está activa, el popup seguirá mostrando la opción PayPal y deshabilitará únicamente **Pagar con tarjeta**, indicando el motivo. No se deben crear inputs propios para número de tarjeta o CVV.

## Credenciales locales

Crear una aplicación REST en el PayPal Developer Dashboard en modo **Sandbox**. Desde la carpeta `backend/GestionCitas.Api`, guardar sus valores con User Secrets:

```bash
dotnet user-secrets set "PayPal:ClientId" "TU_CLIENT_ID_SANDBOX"
dotnet user-secrets set "PayPal:ClientSecret" "TU_CLIENT_SECRET_SANDBOX"
dotnet user-secrets set "PayPal:WebhookId" "TU_WEBHOOK_ID_SANDBOX"
```

No colocar el secreto en Angular ni subirlo a Git. La configuración no secreta ya está en `appsettings.json`:

```json
"PayPal": {
  "BaseUrl": "https://api-m.sandbox.paypal.com",
  "ClientId": "",
  "ClientSecret": "",
  "WebhookId": "",
  "Currency": "USD",
  "LocalCurrency": "PEN",
  "PenPerUsd": 3.50
}
```

Los precios de las especialidades permanecen en `PEN`. Para PayPal se calcula `precio en soles / PenPerUsd` y se redondea a dos decimales. Por ejemplo, una cita de `PEN 25.00` con un tipo de cambio de `3.50` genera un cargo de `USD 7.14`.

El tipo de cambio es configurable y se fija al momento de crear cada orden. Así, Caja puede comprobar posteriormente exactamente cuánto se envió a PayPal aunque la configuración cambie. Para una presentación conviene revisar el tipo de cambio antes de iniciar las pruebas y mantenerlo estable durante toda la demostración.

## Configuración del backend publicado

### Webhook Sandbox

En la aplicación REST Sandbox de PayPal registrar esta URL pública HTTPS:

```text
https://app-web-gestion-citas.runasp.net/api/paypal/webhook
```

Suscribir estos eventos:

- `CHECKOUT.ORDER.APPROVED`
- `PAYMENT.CAPTURE.COMPLETED`
- `PAYMENT.CAPTURE.PENDING`
- `PAYMENT.CAPTURE.DENIED`
- `PAYMENT.CAPTURE.REFUNDED`

`CHECKOUT.PAYMENT-APPROVAL.REVERSED` es opcional: el backend sabe procesarlo, pero no todas las aplicaciones Sandbox lo muestran en el selector. Los cuatro eventos anteriores son suficientes para la demostración.

Copiar el **Webhook ID** generado por PayPal. No es el `ClientId`. El backend verifica cada firma mediante la API oficial de PayPal antes de procesar el evento. Los eventos duplicados son seguros: si el pago ya está confirmado, no se vuelve a cobrar ni se genera otro comprobante.

PayPal no puede enviar webhooks a `localhost`. Para pruebas locales, el retorno `/app/payments/paypal-return` continúa capturando y confirmando el pago. Para probar el webhook se necesita el backend publicado en HTTPS o un túnel HTTPS temporal.

### Variables de producción

En MonsterASP.NET abrir **Websites → Manage → Scripting → Environment variables** y registrar:

```text
PayPal__ClientId=TU_CLIENT_ID_SANDBOX
PayPal__ClientSecret=TU_CLIENT_SECRET_SANDBOX
PayPal__WebhookId=TU_WEBHOOK_ID_SANDBOX
PayPal__BaseUrl=https://api-m.sandbox.paypal.com
PayPal__Currency=USD
PayPal__LocalCurrency=PEN
PayPal__PenPerUsd=3.50
```

Los dos guiones bajos representan los `:` de la configuración de ASP.NET Core. Después, usar **Restart application** para que el backend tome los valores. No incluirlos en el paquete publicado ni en `appsettings.Production.json` del repositorio.

## Base de datos

Antes de publicar el backend sobre una base existente, ejecutar `database/15_pagos_paypal_caja.sql`. El script crea o actualiza `Payments`, `PaymentAttempts` y `PaymentRefunds`, conserva la información existente y agrega el canal `PayPal`, `Tarjeta` o `Efectivo` necesario para los reportes.

## Cuadre de Caja y reportes

- **Caja** visualiza el total acreditado del día, efectivo total, efectivo registrado por su propio usuario, pagos con cuenta PayPal y pagos con tarjeta vía PayPal.
- **Administrador** dispone de reportes de hoy, semana, mes, año y rango personalizado, con detalle diario y cuadre de efectivo por usuario de Caja.
- Los importes del reporte se expresan en la moneda local de la cita (`PEN`). El cargo equivalente enviado a PayPal continúa guardándose en `USD` dentro de cada intento.
- El canal se toma de la opción elegida en el popup y, cuando PayPal devuelve `payment_source`, el backend usa esa información como confirmación del medio real.
- Los reportes separan el ingreso bruto, los extornos completados y el ingreso neto. Una devolución se contabiliza en la fecha en que se completa, aunque el cobro original sea anterior.

## Extornos desde Caja

Caja puede realizar un **extorno total** de cualquier pago confirmado. No se admiten devoluciones parciales en este entregable.

- Para cuenta PayPal o tarjeta, el backend usa el identificador de captura y solicita la devolución mediante `POST /v2/payments/captures/{capture_id}/refund`. El dinero vuelve al medio de pago original y en la misma moneda cobrada por PayPal (`USD`).
- Para efectivo, Caja debe confirmar en el popup que ya entregó al paciente el importe completo en soles.
- El motivo es obligatorio y cada pago admite un único extorno. Si PayPal devuelve un error, el mismo registro puede reintentarse de forma segura sin crear una segunda devolución.
- Al completarse, la asistencia cambia a **No asistirá**, se registra auditoría y se encola una constancia de devolución por correo.
- Cuando el pago ya fue extornado, Caja muestra **Reenviar devolución** en lugar de reenviar la constancia de pago. Se puede conservar el correo del paciente o indicar otro destinatario y el reenvío también queda auditado.
- El evento `PAYMENT.CAPTURE.REFUNDED` permite completar automáticamente una devolución que PayPal hubiera dejado pendiente.
- El reporte del Administrador incluye un historial de todas las solicitudes de extorno del período —completadas, pendientes o fallidas— con identificadores, paciente, canal, importe, usuario de Caja, fecha, motivo y referencia de PayPal.

La constancia de extorno también es interna para la demostración y no constituye una nota de crédito electrónica SUNAT.

## Constancia de pago por correo

Al acreditarse un pago por cuenta PayPal, tarjeta o efectivo, el backend confirma la asistencia y agrega una notificación `PaymentConfirmationReceipt` a `NotificationOutbox`. El correo incluye el número interno de constancia, datos de la cita, importe local, medio de pago y el cargo en dólares cuando corresponde.

La constancia se crea una sola vez por cita y se envía mediante el trabajador de correos existente. Un error del servidor SMTP no revierte ni invalida el pago: la notificación conserva su estado para revisión o reintento. Para el despacho automático deben estar activos `Email:Enabled` y `Email:AutomaticDispatchEnabled`.

Después de un pago, **Mis citas** actualiza por AJAX el pago y la asistencia sin exigir `F5`. Caja puede usar **Reenviar constancia** sobre cualquier pago confirmado, conservar el correo del paciente o indicar otro destinatario. Cada reenvío queda en `NotificationOutbox` y genera una entrada de auditoría sin modificar el pago original.

Este mensaje es una constancia interna para la demostración y no una boleta de venta electrónica SUNAT.

## Prueba Sandbox

1. Iniciar sesión como paciente y usar una cita futura con solicitud de confirmación.
2. Indicar **Sí, asistiré** y comprobar que el popup se abra, manteniendo la asistencia pendiente.
3. Probar **Pagar con PayPal** con una cuenta Sandbox de tipo Personal; no usar una cuenta real.
4. Repetir con otra cita usando **Pagar con tarjeta** y una tarjeta de prueba de PayPal Sandbox.
5. Validar que cancelar o cerrar mantenga la asistencia pendiente y que un pago aprobado genere comprobante, confirme la asistencia y encole una sola constancia por correo.
6. Iniciar sesión como Caja (`70000002`) y abrir **Gestión de pagos**.
7. Probar **Nuevo enlace** y **Registrar efectivo**. **Reintentar validación** debe aparecer únicamente cuando la comprobación automática haya fallado.
8. Sobre un pago confirmado, probar **Extornar pago**. Validar la devolución en PayPal Sandbox, el correo, el estado **No asistirá** y los importes bruto/devuelto/neto de Caja y Administración.

Si PayPal devuelve un error, la interfaz muestra una referencia segura cuando existe; el detalle técnico queda en los logs del backend sin exponer el secreto.
