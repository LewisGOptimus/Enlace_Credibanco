# GestionDatafono

Consola **.NET Framework 4.8** con `HttpListener` que traduce **JSON ↔ trama TEF** mediante `TEFII_NET.dll` (Credibanco). Suele ejecutarse en el mismo equipo donde corre el datáfono o donde la DLL tenga acceso al recurso (puerto serial/USB, según instalación del proveedor).

### Cómo leer este documento

- **Inicio rápido:** propósito, integración, requisitos, compilar, ejecutar y **API HTTP**.
- **Mantenimiento:** estructura de carpetas y **Guía de modificación** (nuevos campos, puerto, rutas).
- **Referencia profunda:** el apartado *Detalle método por método* de `CredibancoService` es largo a propósito; úsalo cuando toques la trama, el parseo CSV o el manejo del código `03`.

### Índice

1. [Propósito del repositorio](#proposito-del-repositorio)
2. [Cómo se logra la integración](#como-se-logra-la-integracion-vision-general)
3. [Documentación externa TEF](#documentacion-externa-tef)
4. [Requisitos del entorno](#requisitos-del-entorno)
5. [Compilar y generar el ejecutable](#compilar-y-generar-el-ejecutable)
6. [Ejecutar](#ejecutar)
7. [API HTTP](#api-http)
8. [Errores y por qué ocurren](#errores-y-por-que-ocurren)
9. [Estructura del proyecto y responsabilidades](#estructura-del-proyecto-y-responsabilidades)
10. [Guía de modificación (casos comunes)](#guia-de-modificacion-casos-comunes)
11. [Flujo general (resumen)](#flujo-general-resumen)
12. [Puntos a tener en cuenta](#puntos-a-tener-en-cuenta)

## Propósito del repositorio

Este repositorio contiene un **servicio local** (aplicación de consola `.exe`) que funciona como **capa de integración** entre un sistema de la empresa y un **datáfono Credibanco**.

En términos prácticos:
- El sistema de la empresa consume **una API HTTP local** (muy simple).
- Este proyecto recibe la solicitud, valida el JSON, construye la “trama” requerida y delega el procesamiento al componente **`TEFII_NET.dll`**.
- Luego traduce la respuesta del datáfono a un **JSON legible** para el sistema consumidor.

## Cómo se logra la integración (visión general)

- Se expone un `HttpListener` en:
  - `http://localhost:4790/api/credibanco/`
  - `http://127.0.0.1:4790/api/credibanco/`
- Se implementa un ruteo mínimo:
  - `GET|POST /api/credibanco/health` → confirma que el `.exe` inició y el listener está respondiendo.
  - `POST /api/credibanco/pagar` → ejecuta la transacción en el datáfono.
  - `POST /api/credibanco/anular` → ejecuta la anulación de una transacción aprobada.
  - `POST /api/credibanco/cerrar` → detiene el servicio.
- La comunicación con el datáfono ocurre a través de `TEFII_NET.dll` (método usado en pago/anulación: `getTEFAuthorization(...)`).

## Documentación externa TEF

La especificación oficial de la DLL (formato de trama, códigos, comportamiento) suele entregarse como PDF por el proveedor. Si el equipo la versiona en el repo, un lugar habitual es:

- `docs/Especificacion_TEF_DLL_1.21.pdf` *(opcional; puede no existir en un clon si el PDF no se sube por licencia o tamaño).*

> Este README describe lo **implementado en código**. Para el protocolo TEF completo, usa la documentación del proveedor (PDF u otro medio interno).

## Requisitos del entorno

- Windows.
- .NET Framework **4.8** (runtime).
- SDK para compilar con `dotnet` o **Visual Studio** (Windows).
- Dependencia externa **obligatoria**: ensamblado **`TEFII_NET.dll`** (Credibanco).
  - En `GestionDatafono.csproj` la referencia usa un **`HintPath` relativo** hacia `TEFII_NET\Bin\TEFII_NET.dll` (varía según dónde clones el repo). Debes tener la DLL en la ruta que resuelva ese `HintPath`, **o** editar el `HintPath` para que apunte a tu instalación local (por ejemplo `C:\TEFII_NET\Bin\TEFII_NET.dll`).
  - Con `<Private>true</Private>`, al compilar se intenta **copiar** la DLL al directorio de salida junto al `.exe`.

### Nota de permisos (HttpListener)

En algunos equipos `HttpListener` puede requerir reservar el URL (URLACL). Si al iniciar falla con error de permisos, ejecutar (PowerShell como Admin):

```powershell
netsh http add urlacl url=http://localhost:4790/api/credibanco/ user=Everyone
netsh http add urlacl url=http://127.0.0.1:4790/api/credibanco/ user=Everyone
```

## Compilar y generar el ejecutable

### Visual Studio

- Abrir `GestionDatafono.slnx` (formato de solución actual del proyecto).
- Configuración **Release** y compilar el proyecto `GestionDatafono`.

### Línea de comandos (`dotnet`)

Desde la carpeta del proyecto:

```powershell
dotnet restore .\GestionDatafono.csproj
dotnet build .\GestionDatafono.csproj -c Release
```

### Paquetes NuGet (referencia)

Además de `System.Web.Extensions` (ensamblado del framework) y la referencia a `TEFII_NET`, el `.csproj` declara:

| Paquete | Uso típico en este proyecto |
|--------|-----------------------------|
| `Microsoft.Extensions.DependencyInjection` (+ abstracciones) | Registro de `TEFTransactionManager` y `CredibancoService` en `Program.cs`. |
| `Microsoft.Bcl.AsyncInterfaces`, `System.Threading.Tasks.Extensions`, `System.Runtime.CompilerServices.Unsafe` | Dependencias transitivas del stack anterior / compatibilidad con `net48`. |

Salida (Release, con `AppendTargetFrameworkToOutputPath` en `false`):

- `bin\Release\GestionDatafono.exe` (y `GestionDatafono.exe.config`, etc.).

> `bin/` y `obj/` están en `.gitignore`: el ejecutable se genera solo en tu máquina al compilar.

## Ejecutar

```powershell
.\bin\Release\GestionDatafono.exe
```

Al iniciar imprime en consola las rutas disponibles.

### Prueba rápida (PowerShell)

Con el `.exe` en ejecución, desde **otra** ventana de PowerShell (ajusta la ruta si compilaste en otra carpeta):

```powershell
Invoke-RestMethod -Uri "http://localhost:4790/api/credibanco/health" -Method Get
```

Si el proceso inició correctamente, responde:

```json
{"status": true}
```

> Nota: este endpoint confirma que el `.exe` ya está corriendo. Si el `.exe` no inició, no habrá servidor HTTP disponible para responder y el cliente recibirá error de conexión.

```powershell
$body = @'
{
  "op": "01",
  "total": "100000",
  "iva": "19000",
  "caja": "CAJA01",
  "trx": "T01",
  "propina": "5000",
  "iac": "8000",
  "cajero": "BRAYAN",
  "filler": "0"
}
'@
Invoke-RestMethod -Uri "http://localhost:4790/api/credibanco/pagar" -Method Post -ContentType "application/json; charset=utf-8" -Body $body
```

La respuesta depende del datáfono y de la DLL; si solo validas el pipeline sin hardware, aún puedes comprobar errores de validación (por ejemplo, JSON vacío o campos extra).

## API HTTP

### CORS (preflight)

- `OPTIONS /api/credibanco/pagar`
  - Status: `204`
  - Headers:
    - `Access-Control-Allow-Origin: *`
    - `Access-Control-Allow-Methods: GET, POST, OPTIONS`
    - `Access-Control-Allow-Headers: Content-Type`

### `GET|POST /api/credibanco/health`

- Status: `200`
- Body: `{"status": true}`
- No requiere body.
- Sirve como confirmación liviana de que el `.exe` exportado inició correctamente y el `HttpListener` está aceptando peticiones.
- Si el `.exe` no está corriendo, no existe servidor HTTP que pueda responder. En ese caso, el sistema consumidor debe capturar el error de conexión y usar `{"status": false}` como valor por defecto.

Ejemplo de consumo desde JavaScript:

```javascript
async function checkGestionDatafonoHealth(timeoutMs = 1500) {
  const controller = new AbortController();
  const timeoutId = setTimeout(() => controller.abort(), timeoutMs);

  try {
    const response = await fetch("http://localhost:4790/api/credibanco/health", {
      method: "GET",
      signal: controller.signal,
    });

    if (!response.ok) {
      return { status: false };
    }

    return await response.json();
  } catch {
    return { status: false };
  } finally {
    clearTimeout(timeoutId);
  }
}
```

Ejemplo de consumo desde PowerShell:

```powershell
try {
  Invoke-RestMethod -Uri "http://localhost:4790/api/credibanco/health" -Method Get -TimeoutSec 2
} catch {
  @{ status = $false } | ConvertTo-Json -Compress
}
```

### `POST /api/credibanco/pagar`

- Content-Type: `application/json`
- Si el body viene vacío o whitespace:
  - Status: `400`
  - Body: `{"Status": false, "MessageStatus": "JSON vacío."}`
- Si el método no es `POST`:
  - Status: `405`
  - Body: `{"Status": false, "MessageStatus": "Error: Solo POST."}`
- Si la ruta no existe bajo `/api/credibanco/`:
  - Status: `404`
  - Body: `{"Status": false, "MessageStatus": "Ruta no encontrada."}`

#### Request (JSON)

Ejemplo de cuerpo válido (mismos valores que en la **Prueba rápida**):

```json
{
  "op": "01",
  "total": "100000",
  "iva": "19000",
  "caja": "CAJA01",
  "trx": "T01",
  "propina": "5000",
  "iac": "8000",
  "cajero": "BRAYAN",
  "filler": "0"
}
```

Campos permitidos (si llega un campo adicional, se rechaza):
- `op`, `total`, `iva`, `caja`, `recibo`, `trx`, `propina`, `iac`, `cajero`, `filler`

Campos requeridos (no pueden faltar ni venir vacíos):
- `op`, `total`, `caja`, `trx`, `cajero`

Tabla de campos (request):

| Campo | Requerido | Tipo / formato esperado | Significado | Validación (resumen) | Ejemplo |
|---|---:|---|---|---|---|
| `op` | Sí | `string` | Código/indicador de operación (lo consume TEF). | No vacío (`Trim()`); debe venir en el JSON. | `"01"` |
| `total` | Sí | `string` numérico (solo dígitos) | Total de la compra. | Debe ser numérico y `> 0`. | `"100000"` |
| `iva` | No | `string` numérico (solo dígitos) | IVA. | Si viene vacío → `"0"`; debe ser numérico; no puede ser `> total` (si todo parsea). | `"19000"` |
| `caja` | Sí | `string` ASCII imprimible | Identificador de caja/punto. | No vacío; debe ser ASCII (sin tildes/ñ/Unicode). | `"CAJA01"` |
| `trx` | Sí | `string` | Consecutivo de factura / transacción (del sistema). | No vacío. | `"T01"` |
| `propina` | No | `string` numérico (solo dígitos) | Propina. | Si viene vacío → `"0"`; debe ser numérico. | `"5000"` |
| `iac` | No | `string` numérico (solo dígitos) | Impuesto al consumo. | Si viene vacío → `"0"`; debe ser numérico; no puede ser `> total` (si todo parsea). | `"8000"` |
| `cajero` | Sí | `string` ASCII imprimible | Identificador/nombre del cajero. | No vacío; debe ser ASCII (sin tildes/ñ/Unicode). | `"BRAYAN"` |
| `filler` | No | `string` | Campo de relleno requerido por TEF (según integración). | Puede venir vacío; se envía tal cual al payload. | `"0"` |

Reglas principales:
- `total` debe ser numérico (solo dígitos) y `> 0`.
- `iva`, `iac`, `propina` si vienen vacíos se normalizan a `"0"` y deben ser numéricos (solo dígitos).
- `iva` y `iac` no pueden ser mayores que `total` (si ambos parsean correctamente).
- `caja` y `cajero` deben ser ASCII imprimible (sin tildes/ñ/Unicode).

La sarta técnica de compra conserva el formato usado por `INPUT_FIELDS_01` en `functionsFields.ini`:

```text
01,100000,0,CAJA01,T01,0,0,USER01,0,,,[LRC]
```

### `POST /api/credibanco/anular`

Ejemplo de cuerpo válido:

```json
{
  "op": "02",
  "caja": "CAJA01",
  "recibo": "000081",
  "trx": "T01",
  "cajero": "USER01",
  "filler": "0"
}
```

Reglas principales:
- `op` debe ser `"02"`.
- `recibo` es obligatorio, numérico y máximo de 6 dígitos; se rellena con ceros a la izquierda.
- `total`, `iva`, `propina` e `iac` no deben enviarse en una anulación.
- `caja`, `trx` y `cajero` conservan sus límites TEF: 10, 10 y 12 caracteres.
- El LRC se calcula por XOR ASCII sobre toda la sarta base, incluyendo comas, y se anexa como byte hexadecimal de 2 caracteres.

Sarta técnica de ejemplo:

```text
02,CAJA01,000081,T01,USER01,000000000000,46
```

#### Response (JSON)

Siempre se responde JSON con la forma:

```json
{
  "Status": true,
  "MessageStatus": "Transaccion Aprobada",
  "CodigoAutorizacion": "....",
  "Total": "....",
  "Iva": "....",
  "CajaId": "....",
  "ConsecutivoRecibo": "....",
  "CodigoRrn": "....",
  "TerminalId": "....",
  "Fecha": "....",
  "Hora": "....",
  "Codigo_Respuesta_Host": "....",
  "Franquicia": "....",
  "TipoCuenta": "....",
  "Cuotas": "....",
  "NumeroTarjeta": "....",
  "Bin_Tarjeta": "....",
  "Fecha_Vencimiento_Tarjeta": "....",
  "Codigo_Unico_Establecimiento": "....",
  "Direccion_Establecimiento": "....",
  "LRC": "7E",
  "Estado_LRC": true
}
```

Tabla de campos (response):

| Campo | Siempre | Tipo | Significado | Fuente / reglas | Ejemplo |
|---|---:|---|---|---|---|
| `Status` | Sí | `bool` | Indica si la transacción fue aprobada. | `true` cuando el código de TEF es `"00"`. En errores de validación/comunicación será `false`. | `true` |
| `MessageStatus` | Sí | `string` | Mensaje humano del resultado. | Se traduce desde `StatusTransaccion` si aplica; si no, `"Error (XX)"` o mensaje de validación/recuperación. | `"Transaccion Aprobada"` |
| `CodigoAutorizacion` | Cond. | `string` | Código de autorización. | Solo se mapea cuando la respuesta trae suficientes campos (mínimo ~10). | `"982772"` |
| `Total` | Cond. | `string` | Total (normalizado) de la transacción. | Se limpia a dígitos y se quitan ceros a la izquierda. | `"105000"` |
| `Iva` | Cond. | `string` | IVA (normalizado). | Se limpia a dígitos y se quitan ceros a la izquierda. | `"19000"` |
| `CajaId` | Cond. | `string` | Id de caja retornado por TEF. | Mapeo directo desde respuesta TEF. | `"CAJA01"` |
| `ConsecutivoRecibo` | Cond. | `string` | Consecutivo/recibo. | Se hace `PadLeft(6,'0')` para asegurar 6 dígitos. | `"000123"` |
| `CodigoRrn` | Cond. | `string` | RRN (referencia). | Mapeo directo desde respuesta TEF. | `"123456789012"` |
| `TerminalId` | Cond. | `string` | Id del terminal. | Mapeo directo desde respuesta TEF. | `"TERM01"` |
| `Fecha` | Cond. | `string` | Fecha retornada por el datáfono. | Se deja tal cual la envía TEF (sin reformatear). | `"20260514"` |
| `Hora` | Cond. | `string` | Hora retornada por el datáfono. | Se deja tal cual la envía TEF (sin reformatear). | `"103015"` |
| `Codigo_Respuesta_Host` | Cond. | `string` | Código de respuesta del host financiero (Campo 48). | Mapeo directo desde respuesta TEF (posición 10 en `ParseResponse`). | `"00"` |
| `Franquicia` | Cond. | `string` | Franquicia/tipo de tarjeta. | Se traduce código (ej. `VI`→`VISA`, `MC`→`MASTERCARD`). | `"VISA"` |
| `TipoCuenta` | Cond. | `string` | Tipo de cuenta. | Traducción (`CR`→`CREDITO`, `DB/AH/CC`→`DEBITO`, `DP`→`DEPOSITO ELECTRONICO`). | `"DEBITO"` |
| `Cuotas` | Cond. | `string` | Número de cuotas. | Mapeo directo desde respuesta TEF si existen campos extendidos. | `"1"` |
| `NumeroTarjeta` | Cond. | `string` | Número de tarjeta (generalmente enmascarado). | Mapeo directo desde respuesta TEF si existen campos extendidos. | `"************1234"` |
| `Bin_Tarjeta` | Cond. | `string` | BIN de la tarjeta (primeros 6/8 dígitos). | Mapeo directo desde respuesta TEF si existen campos extendidos. | `"424242"` |
| `Fecha_Vencimiento_Tarjeta` | Cond. | `string` | Fecha de vencimiento (MMAA). | Mapeo directo desde respuesta TEF si existen campos extendidos. | `"0528"` |
| `Codigo_Unico_Establecimiento` | Cond. | `string` | Identificador del comercio ante CredibanCo (23 chars). | Mapeo directo desde respuesta TEF si existen campos extendidos. | `"ABCD1234..."` |
| `Direccion_Establecimiento` | Cond. | `string` | Dirección/ubicación configurada en el terminal. | Mapeo directo desde respuesta TEF si existen campos extendidos. | `"CRA 7 # 10-20"` |
| `LRC` | Cond. | `string` | LRC (Longitudinal Redundancy Check) recibido al final de la sarta de respuesta. | Se extrae del último campo cuando viene en formato CSV completo (2 chars hex). Si no coincide con el cálculo interno, se fuerza `Status=false` con error de integridad. | `"7E"` |
| `Estado_LRC` | Cond. | `bool` | Confirmación de integridad de la sarta de respuesta. | Se calcula comparando el LRC recibido (último campo) vs el LRC calculado localmente (XOR ASCII). Si es `false`, se fuerza `Status=false` y `MessageStatus` indica error de integridad. | `true` |

Notas:
- `Status` es `true` cuando el código del datáfono es `"00"`.
- `MessageStatus` se traduce desde el enum `StatusTransaccion` (si existe) o cae en `"Error (XX)"`.
- `Total` e `Iva` se normalizan en salida quitando ceros a la izquierda (y caracteres no numéricos).
- `LRC` se extrae cuando la respuesta viene con LRC al final (sarta CSV completa).
- `Estado_LRC` confirma si el LRC recibido coincide con el cálculo interno; si no coincide, la respuesta se considera no confiable.
- Si el datáfono no responde (código `"03"` o vacío): retorna `Status=false` sin ejecutar recuperación automática:
  - `"Transacción sin respuesta final del datáfono. Verifique el datáfono manualmente."`

## Errores y por qué ocurren

Esta integración maneja **dos niveles** de error:

### 1) Errores HTTP (antes de llegar al datáfono)

Los siguientes casos devuelven status HTTP diferente de 200 porque el request no cumple condiciones mínimas:

| Caso | Status | Body | Por qué |
|---|---:|---|---|
| `OPTIONS` (preflight) | 204 | *(sin body)* | Responder CORS para navegadores. |
| Método diferente de `POST` | 405 | `{"Status": false, "MessageStatus": "Error: Solo POST."}` | La API solo soporta `POST`. |
| Body vacío en `/pagar` | 400 | `{"Status": false, "MessageStatus": "JSON vacío."}` | Se requiere JSON para procesar la transacción. |
| Ruta no encontrada | 404 | `{"Status": false, "MessageStatus": "Ruta no encontrada."}` | Solo existen `health`, `pagar` y `cerrar`. |

### 2) Errores “de negocio” (se responde 200, pero `Status=false`)

Una vez se llega a `CredibancoService`, **siempre se serializa un JSON** con `Status` y `MessageStatus`.

Los principales tipos:

1. **Validación de entrada (JSON)**
   - Se devuelve `Status=false` y `MessageStatus` con prefijo `Error de validación:`.
   - Ejemplos típicos:
     - Campo desconocido: “Campos desconocidos en el JSON: ...”.
     - Campo requerido vacío: “... es obligatorio y no puede venir vacío.”
     - `total` no numérico o `<= 0`.
     - `caja`/`cajero` con caracteres no ASCII.

2. **Falla de comunicación / sin respuesta**
   - El servicio interpreta “sin respuesta” cuando el código recibido es `"03"` o viene vacío.
   - En ese caso no ejecuta recuperación automática; responde:
     - `Status=false`
     - `MessageStatus="Transacción sin respuesta final del datáfono. Verifique el datáfono manualmente."`

3. **Errores inesperados**
   - Cualquier excepción no esperada se serializa como:
     - `Status=false`
     - `MessageStatus="Error crítico API: ..."`

### Códigos de transacción (traducción a `MessageStatus`)

El enum `StatusTransaccion` define descripciones para algunos códigos que pueden provenir del datáfono/TEF:

| Código | Enum | MessageStatus |
|---:|---|---|
| 00 | `Aprobada` | `Transaccion Aprobada` |
| 02 | `NegadaOnline` | `Rechazada por el banco` |
| 03 | `SinRespuesta` | `Sin respuesta final del datáfono` |
| 05 | `ErrorComunicacion` | `Timeout: Falla de comunicación con el puerto (El datáfono no responde)` |
| 06 | `MensajeIncorrecto` | `Estructura de mensaje enviada al datáfono es incorrecta` |
| 99 | `PuertoOcupado` | `Datáfono desconectado, apagado o puerto serial en uso` |

> Si llega un código no contemplado en el enum, `MessageStatus` será `Error (XX)`.

### `POST /api/credibanco/cerrar`

- Status: `200`
- Body: `{"Status": true, "MessageStatus": "Cierre solicitado. Finalizando proceso."}`
- Detiene el `HttpListener` y el proceso termina.

## Estructura del proyecto y responsabilidades

```
.
├─ GestionDatafono.slnx
├─ Program.cs
├─ GestionDatafono.csproj
├─ App.config
├─ docs/                    (opcional: PDF de especificación TEF del proveedor)
├─ Helpers/
│  ├─ ExceptionsValidate.cs
│  └─ EnumExtensions.cs
├─ Models/
│  ├─ PagoRequest.cs
│  ├─ PagoResponse.cs
│  └─ StatusTransaccion.cs
└─ Services/
   └─ CrediBancoService/
      ├─ IDatafonoService.cs
      └─ CredibancoService.cs
```

### `Program.cs` (entrypoint + HTTP)

Responsabilidad: levantar el listener HTTP, rutear y devolver respuestas.

Métodos principales:
- `Main(...)`: configura DI, inicia `HttpListener` y procesa requests en loop.
- `ProcesarContexto(...)`: router principal (`OPTIONS`, `health`, `pagar`, `cerrar`).
- `HandleHealth(...)`: responde `{"status": true}` para confirmar que el proceso está activo.
- `HandlePago(...)`: lee body, valida no-vacío, llama `IDatafonoService.ProcesarTransaccion(...)` y responde 200.
- `HandleCierre(...)`: responde 200 y detiene listener.
- `ManejarCors(...)`: headers CORS y `204`.
- `EnviarRespuestaHttp(...)`: escribe JSON al response output stream.
- `ConfigurarServicios()`: registra `TEFTransactionManager` y `CredibancoService`.

Parámetros configurables (constantes):
- `Puerto`: actualmente `"4790"`.
- `BasePath`: actualmente `"/api/credibanco/"`.
- `RutaHealth` / `RutaPago` / `RutaCierre`: segmentos `"health"`, `"pagar"` y `"cerrar"`.

> Importante: el ruteo usa `rawPath.Contains("/" + Ruta...)`. Esto significa que cualquier path que contenga `"/health"`, `"/pagar"` o `"/cerrar"` hará match.

### `Services/CrediBancoService/IDatafonoService.cs`

Contrato mínimo para servicios de datáfono:
- `string ProcesarTransaccion(string jsonInput);`

### `Services/CrediBancoService/CredibancoService.cs` (lógica de negocio)

Responsabilidad: validar request, construir trama, invocar `TEFII_NET`, parsear respuesta y serializar JSON.

En este repositorio, `CredibancoService` es la “capa de negocio” que **convierte JSON ⇄ TEF**. Dicho de forma simple: recibe un JSON plano desde `Program.cs`, lo valida, arma una trama (string CSV + LRC) que entiende la DLL de Credibanco (`TEFII_NET`), ejecuta la autorización y luego vuelve a mapear la respuesta a un objeto `PagoResponse` que se serializa nuevamente como JSON para el consumidor.

La clase, por dentro, se puede entender con este “esqueleto” (simplificado):

```csharp
public class CredibancoService : IDatafonoService
{
    public string ProcesarTransaccion(string jsonInput) { /* ... */ }

    private string ExecuteTransaction(PagoRequest request) { /* ... */ }
    private PagoResponse BuildFinalResponse(string rawResponse) { /* ... */ }

    private object BuildRequestPayload(PagoRequest request) { /* ... */ }
    private (string Codigo, PagoResponse Response) ParseResponse(string raw) { /* ... */ }

    private string Serialize(PagoResponse r) { /* ... */ }
    private string SerializeError(Exception ex) { /* ... */ }
}
```

#### Flujo real (paso a paso)

Cuando llega una petición a `POST /api/credibanco/pagar`, `Program.cs` llama `IDatafonoService.ProcesarTransaccion(json)`. A partir de ahí, `CredibancoService` realiza el siguiente flujo:

1) **Validación + deserialización**  
Primero valida y deserializa el JSON con `ExceptionsValidate.DeserializeAndValidateRequest(...)`. Este paso es crítico porque asegura que el request tiene exactamente los campos esperados (whitelist), que no hay campos desconocidos y que los valores cumplen reglas básicas (requeridos, numéricos, ASCII, etc.). Si algo falla, se lanza una excepción de validación y el servicio responderá con `Status=false` y un mensaje “Error de validación: ...”.

2) **Ejecución TEF (autorización)**  
Si el JSON es válido, se ejecuta el datáfono en `ExecuteTransaction(request)`, que:
- construye el “payload” TEF (`BuildRequestPayload(...)`),
- invoca `_tm.getTEFAuthorization(ref trama)` de `TEFII_NET`,
- y retorna un string “crudo” (`rawResponse`) que viene del TEF (o `"03"` si se interpreta como “sin respuesta”).

> Nota técnica: durante la llamada a la DLL se suprime `Console.Out`/`Console.Error` para que la librería no “ensucie” la salida de este proceso.

3) **Sin respuesta final**  
Si el TEF devuelve `"03"` o un código vacío, `BuildFinalResponse(...)` no ejecuta recuperación automática. Devuelve un `PagoResponse` con `Status=false` y un mensaje fijo para que el operador verifique el datáfono manualmente.

4) **Parseo + mapeo a `PagoResponse`**  
`ParseResponse(raw)` toma el string que devuelve el TEF, lo limpia (remueve `\x02` y `\x03`), lo separa por comas y mapea índices a propiedades del response. Aquí se traducen y normalizan campos como:
- `MessageStatus` usando el enum `StatusTransaccion` (cuando aplica),
- `Total` / `Iva` quitando ceros a la izquierda y caracteres no numéricos,
- `ConsecutivoRecibo` garantizando longitud con `PadLeft(6,'0')`.

5) **Serialización final (JSON de salida)**  
Finalmente, el objeto `PagoResponse` se serializa con `JavaScriptSerializer` y se devuelve a `Program.cs`, que lo envía como body HTTP.

#### Detalle método por método (documentación operativa)

Esta sección documenta **cada método** de `CredibancoService` (firma, qué hace, qué devuelve y dónde se ajusta si se requiere modificar el comportamiento). La intención es que un desarrollador nuevo pueda ubicar rápidamente *dónde tocar* para un cambio.

> Archivo: `Services/CrediBancoService/CredibancoService.cs`

##### `CredibancoService(TEFTransactionManager tm)` (constructor)

- **Firma:** `public CredibancoService(TEFTransactionManager tm)`
- **Responsabilidad:** inyecta la dependencia `TEFTransactionManager` y crea el `JavaScriptSerializer` usado en todo el flujo.
- **Entrada:** `tm` (instancia provista por DI en `Program.cs`).
- **Salida:** instancia lista para procesar transacciones.
- **Puntos de cambio:** si se requiere configuración global del serializer (ej. `MaxJsonLength` o `RecursionLimit`), es el lugar para hacerlo.

Extracto relevante:
```csharp
public CredibancoService(TEFTransactionManager tm)
{
    _tm = tm;
    _serializer = new JavaScriptSerializer();
}
```

##### `ProcesarTransaccion(string jsonInput)` (método fachada)

- **Firma:** `public string ProcesarTransaccion(string jsonInput)`
- **Responsabilidad:** orquesta todo el flujo JSON → TEF → JSON y encapsula el manejo de errores para que el caller (HTTP) solo tenga que devolver el string.
- **Entrada:** `jsonInput` (string con JSON recibido en el body del request).
- **Salida:** string JSON serializado de `PagoResponse` (siempre).
- **Errores:** captura **todas** las excepciones; si es `ArgumentException` lo trata como error de validación (mensaje amigable), de lo contrario lo reporta como “Error crítico API: ...”.
- **Dónde modificar si se agrega un campo nuevo al request:** en paralelo con `ExceptionsValidate` y `BuildRequestPayload` (y potencialmente `ParseResponse` si también cambia la salida).

Extracto relevante:
```csharp
public string ProcesarTransaccion(string jsonInput)
{
    try
    {
        var request = ExceptionsValidate.DeserializeAndValidateRequest(_serializer, jsonInput);
        var rawResponse = ExecuteTransaction(request);
        var finalResponse = BuildFinalResponse(rawResponse);
        return Serialize(finalResponse);
    }
    catch (Exception ex)
    {
        return SerializeError(ex);
    }
}
```

##### `ExecuteTransaction(PagoRequest request)` (invocación a TEF)

- **Firma:** `private string ExecuteTransaction(PagoRequest request)`
- **Responsabilidad:** ejecuta `_tm.getTEFAuthorization(ref trama)` del proveedor. La salida se maneja como string “crudo” para ser parseado después.
- **Entrada:** `request` ya validado.
- **Salida:** string “raw” devuelto por TEF (o `"03"` si se interpreta como “sin respuesta”).
- **Side effects:** temporalmente redirige `Console.Out` y `Console.Error` para suprimir prints del proveedor.
- **Errores:** ante fallas frecuentes relacionadas con librerías/paths (`FileNotFoundException`, `DirectoryNotFoundException`) y cualquier otra excepción, retorna `"03"`.
- **Dónde modificar:** si `TEFII_NET` cambia la firma o el método de autorización, este es el punto.

Extracto relevante:
```csharp
object trama = BuildRequestPayload(request);
object response = _tm.getTEFAuthorization(ref trama);
if (response is string result) return result;
return CODIGO_SIN_RESPUESTA; // "03"
```

##### `BuildFinalResponse(string rawResponse)` (normalización de respuesta)

- **Firma:** `private PagoResponse BuildFinalResponse(string rawResponse)`
- **Responsabilidad:** parsea el `rawResponse` y, si no hay respuesta final, devuelve un error controlado sin invocar recuperación automática.
- **Entrada:** `rawResponse` (string) proveniente de TEF.
- **Salida:** `PagoResponse` listo para serializar.
- **Regla clave:** si el código es `"03"` o vacío, responde `Status=false` con mensaje de verificación manual.
- **Dónde modificar:** si se cambia la estrategia de manejo del código `03` o el mensaje de sin respuesta.

Extracto relevante:
```csharp
if (parsed.Codigo == CODIGO_SIN_RESPUESTA || string.IsNullOrEmpty(parsed.Codigo))
{
    parsed.Response.Status = false;
    parsed.Response.MessageStatus = MENSAJE_SIN_RESPUESTA;
    return parsed.Response;
}
```

##### `ParseResponse(string raw)` (parseo CSV de TEF → `PagoResponse`)

- **Firma:** `private (string Codigo, PagoResponse Response) ParseResponse(string raw)`
- **Responsabilidad:** interpretar el string del proveedor (campos separados por coma) y mapear índices a propiedades del response.
- **Entrada:** `raw` (incluye potencialmente STX/ETX y comas).
- **Salida:** tupla con:
  - `Codigo`: campo 0
  - `Response`: objeto `PagoResponse` parcialmente o totalmente mapeado
- **Dónde modificar:** si el proveedor cambia la estructura/posiciones del CSV o se requieren más campos en salida.

Extracto relevante:
```csharp
var campos = SplitFields(raw);
var codigo = GetField(campos, 0);
response.Status = (codigo == CODIGO_APROBADO);
response.MessageStatus = GetStatusMessage(codigo);
...
response.Total = FormatOutputNumber(GetField(campos, 2));
response.Iva = FormatOutputNumber(GetField(campos, 3));
```

##### `FormatOutputNumber(string value)` (normalización de números en respuesta)

- **Firma:** `private string FormatOutputNumber(string value)`
- **Responsabilidad:** limpiar cualquier carácter no numérico y devolver el número sin ceros a la izquierda.
- **Entrada:** `value` (string, potencialmente con ceros y/o caracteres no numéricos).
- **Salida:** string numérico normalizado; si no parsea, devuelve `"0"`.
- **Dónde modificar:** si la salida debe preservar formato original, o si se introduce soporte de decimales.

##### `BuildRequestPayload(PagoRequest request)` (payload CSV + LRC)

- **Firma:** `private object BuildRequestPayload(PagoRequest request)`
- **Responsabilidad:** construir el string base (CSV) con el **orden exacto** que espera TEF y anexar el LRC al final.
- **Entrada:** `request`.
- **Salida:** objeto que se pasa por `ref` al proveedor (en la práctica, un string).
- **Dónde modificar:** si se agrega/reordena un campo del request que deba viajar al TEF, o si el TEF cambia el formato del payload.

Extracto relevante:
```csharp
string[] campos = { request.op, CleanNumber(request.total), ... };
var baseTrama = string.Join(",", campos) + ",,,";
return baseTrama + PagoRequest.CalcularLRC(baseTrama);
```

##### `CleanNumber(string value)` (limpieza de números para TEF)

- **Firma:** `private string CleanNumber(string value)`
- **Responsabilidad:** elimina todo lo que no sean dígitos; si queda vacío, retorna `"0"`.
- **Dónde modificar:** si el TEF llega a aceptar separadores, decimales o signos.

##### `SplitFields(string raw)` (tokenización de respuesta)

- **Firma:** `private string[] SplitFields(string raw)`
- **Responsabilidad:** remueve `\x02`/`\x03` y separa por coma.
- **Salida:** arreglo de strings; si viene vacío devuelve arreglo vacío.

##### `GetField(string[] fields, int index)` (acceso seguro por índice)

- **Firma:** `private string GetField(string[] fields, int index)`
- **Responsabilidad:** evitar `IndexOutOfRange` y retornar `Trim()` del campo.

##### `TranslateBrand(string code)` (traducción de franquicia)

- **Firma:** `private string TranslateBrand(string code)`
- **Responsabilidad:** mapear códigos cortos (`VI`, `MC`, `AM`, etc.) a nombres (`VISA`, `MASTERCARD`, ...).
- **Dónde modificar:** si aparecen códigos nuevos o si se requiere nomenclatura diferente.

##### `TranslateAccountType(string code)` (traducción tipo de cuenta)

- **Firma:** `private string TranslateAccountType(string code)`
- **Responsabilidad:** convertir códigos (`CR`, `DB`, `AH`, `CC`, `DP`) a texto (`CREDITO`, `DEBITO`, ...).

##### `GetStatusMessage(string codigo)` (mensaje humano del código)

- **Firma:** `private string GetStatusMessage(string codigo)`
- **Responsabilidad:** si el código existe en `StatusTransaccion`, usa `GetDescription()`; si no, retorna `"Error (XX)"` o `"Error de comunicación"` cuando viene vacío.
- **Dónde modificar:** si se desea cambiar el texto por defecto o registrar más códigos.

##### `Serialize(PagoResponse r)` (serialización)

- **Firma:** `private string Serialize(PagoResponse r)`
- **Responsabilidad:** wrapper para `_serializer.Serialize(r)`.

##### `SerializeError(Exception ex)` (normalización de errores)

- **Firma:** `private string SerializeError(Exception ex)`
- **Responsabilidad:** transformar excepciones en un `PagoResponse` serializado con `Status=false` y mensaje consistente.
- **Regla clave:** si es `ArgumentException`, lo trata como error de validación (para no mezclarlo con “error crítico”).
- **Dónde modificar:** si se quiere estandarizar códigos/estructuras de error o añadir telemetría.

### `Helpers/ExceptionsValidate.cs` (validaciones de entrada)

Responsabilidad: deserializar y validar el JSON de entrada.

En términos de “manual de desarrollo”, este archivo es el **firewall del JSON**: todo lo que entra por `/pagar` se valida aquí antes de tocar el datáfono. La intención es fallar rápido y con un error explicable cuando el consumidor envía algo incompleto o fuera del contrato.

La validación está organizada en dos pasos:

1) `DeserializeAndValidateRequest(serializer, json)`  
Este método recibe el `JavaScriptSerializer` y el string JSON. Primero valida que el JSON sea un objeto con propiedades; luego compara las llaves contra `AllowedFields` (whitelist) para rechazar campos desconocidos; después deserializa a `PagoRequest` y, por último, llama a `ValidateRequest(request)` para validar reglas de negocio.

2) `ValidateRequest(request)`  
Aquí se aplican las reglas de integridad del request:
- Se hace `Trim()` de campos (evita errores por espacios).
- Se valida presencia de requeridos (`op`, `total`, `caja`, `trx`, `cajero`).
- Se valida que `caja` y `cajero` sean ASCII imprimible (por compatibilidad TEF/datáfono).
- Se normalizan opcionales a `"0"` (`iva`, `iac`, `propina`) cuando vienen vacíos.
- Se valida que `total` sea numérico y mayor a 0, y que `iva/iac` no superen `total` (cuando todo parsea).

Si se necesita **agregar un campo nuevo** al JSON, este es el checklist recomendado:
- Agregar la propiedad al modelo `PagoRequest`.
- Agregar la llave a `AllowedFields` (si no, se rechazará como “campo desconocido”).
- Definir si es requerido u opcional y su regla (tipo, rango, ASCII).
- Si ese campo debe viajar al TEF, entonces también se debe incorporar en `BuildRequestPayload(...)` (en `CredibancoService`).

### `Helpers/EnumExtensions.cs`

Método de extensión **`GetDescription(this Enum value)`** que devuelve un texto “humano” asociado a un valor de enum:

1. Obtiene el `FieldInfo` del enum con `value.GetType().GetField(value.ToString())`.
2. Lee el atributo **`[Description("...")]`** (`System.ComponentModel.DescriptionAttribute`) aplicado a ese miembro del enum.
3. Si **no** hay atributo, devuelve `value.ToString()` (nombre del miembro en código).

**Uso en este proyecto:** solo se consume desde `CredibancoService.GetStatusMessage(...)` sobre valores de `StatusTransaccion` ya resueltos (cuando el código del TEF coincide con un miembro definido del enum). No participa en la deserialización del JSON ni en la trama hacia el datáfono.

**Si añades un miembro nuevo al enum:** decora el miembro con `[Description("Texto para MessageStatus")]` para que `GetDescription()` devuelva ese texto; si olvidas el atributo, el usuario verá el nombre del enum (`MiNuevoEstado`) en lugar de un mensaje claro.

### `Models/PagoRequest.cs`

Clase **`internal`** que representa el **cuerpo JSON de entrada** de `POST .../pagar` tras deserializar con `JavaScriptSerializer`. Las propiedades son **`string`** y los **nombres en código coinciden con las claves del JSON** (minúsculas: `op`, `total`, `iva`, `caja`, `trx`, `propina`, `iac`, `cajero`, `filler`), que es lo que espera el contrato documentado en validación (`AllowedFields`, etc.).

| Propiedad | Rol en el modelo |
|-----------|------------------|
| `op` | Código de operación enviado al TEF (tras validación). |
| `total`, `iva`, `propina`, `iac` | Montos en string numérico; opcionales vacíos se normalizan antes del datáfono. |
| `caja`, `trx`, `cajero` | Identificación de caja, transacción y cajero (ASCII imprimible). |
| `filler` | Campo de relleno según contrato JSON/TEF. |

**`CalcularLRC(string data)`** calcula el **LRC (Longitudinal Redundancy Check)** que exige la trama hacia `TEFII_NET`:

- Convierte `data` a bytes con **`Encoding.ASCII.GetBytes(data)`** (caracteres fuera de ASCII pueden comportarse de forma no deseada; la trama previa al LRC debe ser ASCII acorde al protocolo).
- Inicializa `lrc` en `0` y para **cada byte** hace **`lrc ^= b`** (XOR acumulado de todos los bytes de la cadena).
- Devuelve ese byte como **cadena hexadecimal en mayúsculas de exactamente 2 caracteres** (`lrc.ToString("X2")`), por ejemplo `0A`, `FF`.

En `CredibancoService.BuildRequestPayload` se arma la trama base (CSV + sufijos), se concatena el resultado de `CalcularLRC` al final y **ese string completo** es el que viaja a `getTEFAuthorization`. Si cambias el contenido o el orden de los campos del CSV base, el LRC debe recalcularse sobre el **mismo** string que envía el protocolo.

### `Models/PagoResponse.cs`

Clase **`public`**: es el **DTO de salida** que `CredibancoService` rellena tras parsear la respuesta del TEF y que luego se serializa a JSON con `JavaScriptSerializer` para responder al cliente HTTP. Todas las propiedades son públicas para que el serializador las incluya en el JSON.

| Propiedad | Uso |
|-----------|-----|
| `Status` | `true` cuando el código de respuesta del TEF es el de **aprobación** (`"00"` en la lógica actual de `CredibancoService`); `false` en cualquier otro caso manejado como no exitoso. |
| `MessageStatus` | Mensaje legible: enum `StatusTransaccion` + `GetDescription`, texto fijo de sin respuesta, validación o `Error (código)`. |
| `CodigoAutorizacion`, `Total`, `Iva`, `CajaId`, `ConsecutivoRecibo`, `CodigoRrn`, `TerminalId`, `Fecha`, `Hora` | Campos mapeados desde la respuesta en formato separado por comas (posiciones concretas en `ParseResponse`). |
| `Franquicia`, `TipoCuenta` | Texto ya traducido desde códigos cortos del TEF (no siempre son el “raw” del proveedor). |
| `Cuotas`, `NumeroTarjeta` | Información adicional expuesta al consumidor HTTP. |

Cualquier **nueva propiedad** que quieras exponer al cliente debe añadirse aquí **y** poblarse en el parseo (`CredibancoService`) para no quedar siempre nula o desactualizada respecto al contrato documentado en la sección **Response (JSON)** de este README.

### `Models/StatusTransaccion.cs`

Enum **`public`** cuyos valores numéricos coinciden con **códigos de resultado** que puede devolver el TEF/datáfono en el primer campo del mensaje parseado. Cada miembro lleva **`[Description("...")]`**, que es el texto que debe mostrarse en `PagoResponse.MessageStatus` cuando ese código aplica.

| Valor numérico del enum (C#) | Nombre del miembro | Texto en `[Description]` (resumen) |
|---:|---|---|
| `0` | `Aprobada` | Transaccion Aprobada |
| `2` | `NegadaOnline` | Rechazada por el banco |
| `3` | `SinRespuesta` | Sin respuesta final del datáfono |
| `5` | `ErrorComunicacion` | Timeout / falla de comunicación con el puerto |
| `6` | `MensajeIncorrecto` | Estructura de mensaje incorrecta |
| `99` | `PuertoOcupado` | Datáfono desconectado, apagado o puerto en uso |

**Importante — cómo se enlaza con el código real:** en `CredibancoService.GetStatusMessage(string codigo)` el string viene del TEF (p. ej. `"00"`, `"02"`). El flujo es:

1. `int.TryParse(codigo, out var num)` convierte el código a entero (`"00"` → `0`, `"02"` → `2`).
2. **`Enum.IsDefined(typeof(StatusTransaccion), num)`** comprueba si ese entero es un valor definido del enum.
3. Si es válido, hace cast a `StatusTransaccion` y devuelve **`GetDescription()`** (texto del `DescriptionAttribute`).
4. Si **no** está definido (códigos `01`, `04`, `07`, etc.), devuelve **`"Error (XX)"`** donde `XX` es el código original; si el código viene vacío, devuelve **`"Error de comunicación"`**.

Por tanto el enum **no lista “todos los códigos posibles del banco”**, solo los que este proyecto decidió nombrar y mostrar con texto fijo. Para un código nuevo reconocido por el proveedor hay que **añadir un miembro al enum** (con el entero correcto) y su `[Description]`, o seguirá apareciendo el fallback `Error (XX)`.

### `GestionDatafono.csproj` (configuración de build)

- Proyecto SDK-style `.NET Framework`:
  - `TargetFramework=net48`
  - `PackageReference` para dependencias administradas (DI y utilidades).
  - `Reference` a `TEFII_NET.dll` (ruta local).
  - `System.Web.Extensions` para `JavaScriptSerializer`.

## Guía de modificación (casos comunes)

### Agregar un nuevo parámetro en el JSON de entrada

Supongamos que necesitamos agregar el campo `nuevoCampo`. Lo primero es decidir si `nuevoCampo` es un dato que **solo usa el sistema consumidor** (y no debe viajar al datáfono) o si también forma parte de la **trama TEF**. Con esa decisión clara, el cambio típico se hace en estas piezas:

En `Models/PagoRequest.cs` se agrega una propiedad pública con el mismo nombre que se espera en el JSON. Luego, en `Helpers/ExceptionsValidate.cs` se agrega la llave en `AllowedFields` para no rechazar el request, y se escriben las reglas de validación (si es requerido u opcional, formato, ASCII, etc.). Finalmente, si el dato debe viajar al datáfono, en `Services/CrediBancoService/CredibancoService.cs` se incorpora en `BuildRequestPayload(...)` respetando el **orden requerido por TEF** y verificando que el cálculo del LRC siga siendo correcto.

Al final, conviene probar con un JSON válido (como el de la sección **Request (JSON)** o el de la prueba rápida en PowerShell) y un smoke test HTTP para confirmar que el contrato se mantiene estable.

> Si el campo es solo “control interno” y no debe ir al datáfono, se valida y se ignora en el payload (pero debe documentarse explícitamente para evitar confusión futura).

### Cambiar puerto o base path

- Editar constantes en `Program.cs`:
  - `Puerto`
  - `BasePath`

Luego reconstruir y actualizar cualquier consumidor del endpoint.

## Flujo general (resumen)

Esta sección describe **qué ocurre de punta a punta** cuando un sistema llama a `POST /api/credibanco/pagar`. El orden importa: primero se valida el JSON; solo si es válido se habla con el datáfono; al final siempre se intenta devolver un JSON al cliente (salvo errores HTTP previos como body vacío o método incorrecto).

### Flujo (paso a paso)

1. **El cliente envía la petición**  
   Una aplicación (navegador, otro servicio, script) hace `POST` a `http://localhost:4790/api/credibanco/pagar` (o `127.0.0.1`) con cuerpo `application/json`.

2. **`Program.cs` recibe y enruta**  
   `HttpListener` entrega el contexto HTTP. El código comprueba método, ruta y que el body no esté vacío. Si algo de eso falla, responde con el **status HTTP** correspondiente (`400`, `405`, `404`, etc.) y no entra al servicio de pago.

3. **Se delega en el servicio de negocio**  
   Si el `POST` a `/pagar` es aceptable, `Program` lee el body como texto y llama a `IDatafonoService.ProcesarTransaccion(json)` —en la práctica, `CredibancoService`.

4. **Validación del JSON (`ExceptionsValidate`)**  
   Se deserializa a `PagoRequest` y se aplican reglas (campos permitidos, obligatorios, montos, ASCII en caja/cajero, etc.). Si falla, **no** se llama al datáfono: se captura la excepción dentro del servicio y se devuelve un JSON con `Status: false` y mensaje de validación (el HTTP suele ser **200** con cuerpo de error de negocio; ver sección *Errores*).

5. **Construcción de la trama y llamada al TEF**  
   Con un `PagoRequest` válido, `CredibancoService` arma el string que espera la DLL (CSV + **LRC**), suprime temporalmente la salida de consola del proveedor y ejecuta `getTEFAuthorization`. El resultado es un **string crudo** devuelto por el TEF (o un código especial como `"03"` si no hay respuesta clara).

6. **Respuesta final**  
   Se interpreta el string: si indica “sin respuesta” (`"03"` o vacío), el servicio devuelve `Status=false` sin ejecutar recuperación automática. Si trae una respuesta parseable, se rellenan los campos de `PagoResponse` (códigos, montos formateados, franquicia traducida, etc.).

7. **Serialización y respuesta HTTP**  
   `PagoResponse` se serializa con `JavaScriptSerializer` a texto JSON. `Program` escribe ese texto en el stream de respuesta. El cliente recibe **HTTP 200** con el JSON (éxito o fallo de negocio según `Status`).

**Cierre del proceso:** `POST /api/credibanco/cerrar` no sigue este flujo de pago; solo ordena detener el listener y terminar la aplicación (ver sección de API).

### Diagrama (vista rápida)

El mismo recorrido en una vista esquemática:

```
Cliente HTTP          Program.cs              CredibancoService
    |                 (HttpListener)                  |
    | POST /pagar          |                          |
    |--------------------->|                          |
    |      body JSON       |--ProcesarTransaccion---->|
    |                      |                          |
    |                      |     ExceptionsValidate   |
    |                      |     (si falla: JSON      |
    |                      |      error, sin TEF)     |
    |                      |                          |
    |                      |     BuildRequestPayload  |
    |                      |     + LRC -> TEF DLL     |
    |                      |                          |
    |                      |     ParseResponse        |
    |                      |     (sin respuesta ->    |
    |                      |      verificación manual)|
    |                      |<----- JSON string -------|
    |<---- HTTP 200 -------|                          |
    |     + JSON body      |                          |
```

## Puntos a tener en cuenta

- El puerto es fijo (`4790`): si está ocupado, el proceso no iniciará.
- `GET|POST /api/credibanco/health` solo confirma un proceso ya activo; no puede levantar el `.exe` si este aún no está ejecutándose.
- `TEFII_NET.dll` debe existir en la ruta indicada para compilar/ejecutar.
- Validación estricta: si llega un campo extra en el JSON, se rechaza como error de validación.
- `caja` y `cajero` deben ser ASCII sin tildes/ñ: esto es intencional para compatibilidad con datáfono.
- El proceso se detiene únicamente por:
  - `POST /api/credibanco/cerrar`
  - excepción no manejada/crítica
- En escenarios de “sin respuesta” (`"03"`), no se intenta recuperación automática; el operador debe verificar el datáfono manualmente.
