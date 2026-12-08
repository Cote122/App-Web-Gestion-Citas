# Pagos con PayPal Sandbox y Caja

El pago se habilita únicamente cuando el paciente responde **Sí, asistiré** a la solicitud de confirmación. La API crea el registro pendiente con el precio de la especialidad en soles y abre un popup con PayPal Expanded Checkout. PayPal recibe el importe equivalente en dólares. Las credenciales, la conversión, la creación de órdenes y la captura permanecen en el backend.

## Flujo

1. El paciente confirma su asistencia.
2. La aplicación abre el popup de pago dentro de **Mis citas**.
3. El paciente elige **Pagar con PayPal**, **Pagar con tarjeta** o **Cancelar**.
4. El popup muestra el precio en `PEN`, su equivalente en `USD` y el tipo de cambio aplicado.
5. Para tarjeta, los campos de número, vencimiento y CVV son componentes alojados por PayPal; la aplicación no recibe ni almacena esos datos.
6. La API crea una orden con intención `CAPTURE`; después de la aprobación, el backend captura y valida el importe convertido, la moneda y el identificador de captura.
7. Caja ve el precio de la cita en soles y el cargo de PayPal en dólares; además, puede validar, generar otro enlace o registrar efectivo en soles.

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
```

No colocar el secreto en Angular ni subirlo a Git. La configuración no secreta ya está en `appsettings.json`:

```json
"PayPal": {
  "BaseUrl": "https://api-m.sandbox.paypal.com",
  "ClientId": "",
  "ClientSecret": "",
  "Currency": "USD",
  "LocalCurrency": "PEN",
  "PenPerUsd": 3.50
}
```

Los precios de las especialidades permanecen en `PEN`. Para PayPal se calcula `precio en soles / PenPerUsd` y se redondea a dos decimales. Por ejemplo, una cita de `PEN 25.00` con un tipo de cambio de `3.50` genera un cargo de `USD 7.14`.

El tipo de cambio es configurable y se fija al momento de crear cada orden. Así, Caja puede comprobar posteriormente exactamente cuánto se envió a PayPal aunque la configuración cambie. Para una presentación conviene revisar el tipo de cambio antes de iniciar las pruebas y mantenerlo estable durante toda la demostración.

## Configuración del backend publicado

En MonsterASP.NET abrir **Websites → Manage → Scripting → Environment variables** y registrar:

```text
PayPal__ClientId=TU_CLIENT_ID_SANDBOX
PayPal__ClientSecret=TU_CLIENT_SECRET_SANDBOX
PayPal__BaseUrl=https://api-m.sandbox.paypal.com
PayPal__Currency=USD
PayPal__LocalCurrency=PEN
PayPal__PenPerUsd=3.50
```

Los dos guiones bajos representan los `:` de la configuración de ASP.NET Core. Después, usar **Restart application** para que el backend tome los valores. No incluirlos en el paquete publicado ni en `appsettings.Production.json` del repositorio.

## Base de datos

Antes de publicar el backend sobre una base existente, ejecutar `database/15_pagos_paypal_caja.sql`. El script crea `Payments` y `PaymentAttempts` y agrega pagos pendientes para confirmaciones de asistencia ya registradas.

## Prueba Sandbox

1. Iniciar sesión como paciente y usar una cita futura con solicitud de confirmación.
2. Confirmar asistencia y comprobar que el popup se abra automáticamente.
3. Probar **Pagar con PayPal** con una cuenta Sandbox de tipo Personal; no usar una cuenta real.
4. Repetir con otra cita usando **Pagar con tarjeta** y una tarjeta de prueba de PayPal Sandbox.
5. Validar errores de campos, cancelación y un pago aprobado con número de comprobante.
6. Iniciar sesión como Caja (`70000002`) y abrir **Gestión de pagos**.
7. Probar **Validar PayPal**, **Nuevo enlace** sobre un pago no completado y **Registrar efectivo** sobre otro pago pendiente.

Si PayPal devuelve un error, la interfaz muestra una referencia segura cuando existe; el detalle técnico queda en los logs del backend sin exponer el secreto.
