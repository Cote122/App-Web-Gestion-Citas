# Pagos con PayPal Sandbox y Caja

El pago se habilita únicamente cuando el paciente responde **Sí, asistiré** a la solicitud de confirmación. La API crea el registro pendiente con el precio de la especialidad y el paciente puede solicitar un enlace de PayPal. Las credenciales y las llamadas de Orders v2 permanecen en el backend.

## Flujo

1. El paciente confirma su asistencia.
2. En **Mis citas** aparece el bloque de pago.
3. La API crea una orden PayPal con intención `CAPTURE` y redirige al enlace de aprobación.
4. PayPal devuelve al paciente a `/app/payments/paypal-return`; el backend captura y valida monto, moneda e identificador de captura.
5. Caja ve el estado, puede validarlo nuevamente en PayPal, generar otro enlace o registrar efectivo.

Cada enlace se guarda como un intento independiente. Al regenerarlo, el intento anterior queda como `Reemplazado`. Un pago confirmado genera un número de comprobante interno y no puede registrarse por segunda vez.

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
  "Currency": "USD"
}
```

Se utiliza `USD` para que la demostración funcione con cuentas Sandbox estándar. El valor numérico se toma del precio de la especialidad.

## Configuración del backend publicado

En MonsterASP.NET abrir **Websites → Manage → Scripting → Environment variables** y registrar:

```text
PayPal__ClientId=TU_CLIENT_ID_SANDBOX
PayPal__ClientSecret=TU_CLIENT_SECRET_SANDBOX
PayPal__BaseUrl=https://api-m.sandbox.paypal.com
PayPal__Currency=USD
```

Los dos guiones bajos representan los `:` de la configuración de ASP.NET Core. Después, usar **Restart application** para que el backend tome los valores. No incluirlos en el paquete publicado ni en `appsettings.Production.json` del repositorio.

## Base de datos

Antes de publicar el backend sobre una base existente, ejecutar `database/15_pagos_paypal_caja.sql`. El script crea `Payments` y `PaymentAttempts` y agrega pagos pendientes para confirmaciones de asistencia ya registradas.

## Prueba Sandbox

1. Iniciar sesión como paciente y usar una cita futura con solicitud de confirmación.
2. Confirmar asistencia y pulsar **Pagar con PayPal**.
3. Iniciar sesión en PayPal con una cuenta Sandbox de tipo Personal; no usar una cuenta real.
4. Aprobar el pago y comprobar el mensaje con número de comprobante.
5. Iniciar sesión como Caja (`70000002`) y abrir **Gestión de pagos**.
6. Probar **Validar PayPal**, **Nuevo enlace** sobre un pago no completado y **Registrar efectivo** sobre otro pago pendiente.

Si PayPal devuelve un error, la interfaz muestra una referencia segura cuando existe; el detalle técnico queda en los logs del backend sin exponer el secreto.
