using GestionDatafono.Helpers;
using GestionDatafono.Models;
using System;
using System.IO;
using System.Web.Script.Serialization;
using TEFII_NET.trx;

namespace GestionDatafono.Services.CrediBancoService
{
    public class CredibancoService : IDatafonoService
    {
        private const string CODIGO_APROBADO = "00";
        private const string CODIGO_SIN_RESPUESTA = "03";
        private const string MENSAJE_SIN_RESPUESTA = "Transacción sin respuesta final del datáfono. Verifique el datáfono manualmente.";
        private const string OP_COMPRA = "01";
        private const string OP_ANULACION = "02";

        private readonly TEFTransactionManager _tm;
        private readonly JavaScriptSerializer _serializer;

        public CredibancoService(TEFTransactionManager tm)
        {
            _tm = tm;
            _serializer = new JavaScriptSerializer();
        }

        public string ProcesarTransaccion(string jsonInput)
        {
            try
            {
                var request = ExceptionsValidate.DeserializeAndValidateRequest(_serializer, jsonInput, OP_COMPRA);
                var rawResponse = ExecuteTransaction(request);
                var finalResponse = BuildFinalResponse(rawResponse, request);

                return Serialize(finalResponse);
            }
            catch (Exception ex)
            {
                return SerializeError(ex);
            }
        }

        public string ProcesarAnulacion(string jsonInput)
        {
            try
            {
                var request = ExceptionsValidate.DeserializeAndValidateRequest(_serializer, jsonInput, OP_ANULACION);
                var rawResponse = ExecuteTransaction(request);
                var finalResponse = BuildFinalResponse(rawResponse, request);

                return Serialize(finalResponse);
            }
            catch (Exception ex)
            {
                return SerializeError(ex);
            }
        }

        #region === Lógica Principal de Negocio ===

        private string ExecuteTransaction(PagoRequest request)
        {
            try
            {
                var originalOut = Console.Out;
                var originalErr = Console.Error;

                try
                {
                    using (var swallow = new StringWriter())
                    {
                        Console.SetOut(swallow);
                        Console.SetError(swallow);

                        object trama = BuildRequestPayload(request);
                        object response = _tm.getTEFAuthorization(ref trama);

                        if (response is string result) return result;
                        return CODIGO_SIN_RESPUESTA;
                    }
                }
                finally
                {
                    Console.SetOut(originalOut);
                    Console.SetError(originalErr);
                }
            }
            catch (FileNotFoundException)
            {
                return CODIGO_SIN_RESPUESTA;
            }
            catch (DirectoryNotFoundException)
            {
                return CODIGO_SIN_RESPUESTA;
            }
            catch
            {
                return CODIGO_SIN_RESPUESTA;
            }
        }

        private PagoResponse BuildFinalResponse(string rawResponse, PagoRequest request)
        {
            var parsed = ParseResponse(rawResponse);
            parsed.Response.Op = request.op;
            parsed.Response.Trx = request.trx;
            parsed.Response.Cajero = request.cajero;
            if (request.op == OP_ANULACION)
            {
                parsed.Response.ConsecutivoRecibo = string.IsNullOrWhiteSpace(parsed.Response.ConsecutivoRecibo)
                    ? FormatReceipt(request.recibo)
                    : parsed.Response.ConsecutivoRecibo;
            }
            parsed.Response.Propina = request.propina;
            parsed.Response.IAC = request.iac;

            if (parsed.Codigo == CODIGO_SIN_RESPUESTA || string.IsNullOrEmpty(parsed.Codigo))
            {
                parsed.Response.Status = false;
                parsed.Response.MessageStatus = MENSAJE_SIN_RESPUESTA;
                return parsed.Response;
            }

            return parsed.Response;
        }

        #endregion

        #region === Parsing y Mapeo de Datos ===

        private (string Codigo, PagoResponse Response) ParseResponse(string raw)
        {
            var response = new PagoResponse();

            if (string.IsNullOrWhiteSpace(raw)) return ("", response);

            var cleaned = CleanRawResponse(raw);

            // Extraer LRC (último campo) y validar integridad si la sarta viene en formato CSV completo.
            // Para el cálculo se incluye la coma previa al LRC, igual que en el payload de request.
            var payload = cleaned;
            bool? estadoLrc;
            TryExtractAndValidateLrc(cleaned, response, out payload, out estadoLrc);
            response.Estado_LRC = estadoLrc;

            var campos = SplitFields(payload);

            if (campos.Length == 0) return ("", response);

            var codigo = GetField(campos, 0);
            response.Status = (codigo == CODIGO_APROBADO);
            response.MessageStatus = GetStatusMessage(codigo);

            // Si falla integridad, devolvemos Status=false para que el consumidor NO confíe en la respuesta.
            if (estadoLrc == false)
            {
                response.Status = false;
                response.MessageStatus = "Error de integridad: LRC inválido (la respuesta pudo corromperse en el transporte).";
            }

            if (campos.Length < 10) return (codigo, response);

            // Mapeo con limpieza de ceros a la izquierda para el JSON de salida
            response.CodigoAutorizacion = GetField(campos, 1);
            response.Total = FormatOutputNumber(GetField(campos, 2)); // <--- CAMBIO AQUÍ
            response.Iva = FormatOutputNumber(GetField(campos, 3));   // <--- CAMBIO AQUÍ
            response.CajaId = GetField(campos, 4);
            response.ConsecutivoRecibo = GetField(campos, 5).PadLeft(6, '0');
            response.CodigoRrn = GetField(campos, 6);
            response.TerminalId = GetField(campos, 7);

            // Dejar la fecha tal como la envía el datáfono (sin re-formatear aquí).
            response.Fecha = GetField(campos, 8);
            response.Hora = GetField(campos, 9);

            // Campo 48: código de respuesta del host financiero (00, 05, etc.)
            if (campos.Length >= 11)
            {
                response.Codigo_Respuesta_Host = GetField(campos, 10);
            }

            if (campos.Length >= 15)
            {
                response.Franquicia = TranslateBrand(GetField(campos, 11));
                response.TipoCuenta = TranslateAccountType(GetField(campos, 12));
                response.Cuotas = GetField(campos, 13);
                response.NumeroTarjeta = GetField(campos, 14);
            }

            // Campos extendidos (si vienen en la configuración del datáfono / DLL)
            if (campos.Length >= 20)
            {
                response.Bin_Tarjeta = GetField(campos, 15);
                response.Fecha_Vencimiento_Tarjeta = GetField(campos, 16);
                response.Codigo_Unico_Establecimiento = GetField(campos, 17);
                response.Direccion_Establecimiento = GetField(campos, 18);
            }

            return (codigo, response);
        }

        #endregion

        #region === Helpers Técnicos ===

        private string CleanRawResponse(string raw)
        {
            // Importante: NO usar Trim() completo porque algunos campos (ej. dirección) pueden contener espacios.
            return (raw ?? "").Replace("\x02", "").Replace("\x03", "").TrimEnd('\r', '\n');
        }

        private void TryExtractAndValidateLrc(string cleanedRaw, PagoResponse response, out string payloadWithoutLrc, out bool? estadoLrc)
        {
            payloadWithoutLrc = cleanedRaw;
            estadoLrc = null;

            int lastComma = cleanedRaw.LastIndexOf(',');
            if (lastComma < 0 || lastComma >= cleanedRaw.Length - 1) return;

            var possibleLrc = cleanedRaw.Substring(lastComma + 1).Trim();
            if (!IsLikelyHexByte(possibleLrc)) return;

            var dataForLrc = cleanedRaw.Substring(0, lastComma + 1);
            var lrcCalculated = PagoRequest.CalcularLRC(dataForLrc);
            var lrcOk = string.Equals(possibleLrc, lrcCalculated, StringComparison.OrdinalIgnoreCase);
            estadoLrc = lrcOk;
            response.LRC = possibleLrc.ToUpperInvariant();

            payloadWithoutLrc = cleanedRaw.Substring(0, lastComma);

        }

        private bool IsLikelyHexByte(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            var v = value.Trim();
            if (v.Length != 2) return false;

            bool IsHexChar(char c)
                => (c >= '0' && c <= '9')
                   || (c >= 'a' && c <= 'f')
                   || (c >= 'A' && c <= 'F');

            return IsHexChar(v[0]) && IsHexChar(v[1]);
        }

        // Nuevo Helper para quitar ceros a la izquierda en la respuesta JSON
        private string FormatOutputNumber(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "0";

            // 1. Quitamos cualquier cosa que no sea número
            var clean = System.Text.RegularExpressions.Regex.Replace(value, @"[^\d]", "");

            // 2. Convertimos a long y luego a string para eliminar ceros iniciales
            if (long.TryParse(clean, out long numericValue))
            {
                return numericValue.ToString();
            }
            return "0";
        }

        private object BuildRequestPayload(PagoRequest request)
        {
            string[] campos;

            if (request.op == OP_ANULACION)
            {
                campos = new[]
                {
                    request.op,
                    CleanAlpha(request.caja, 10, "caja"),
                    FormatReceipt(request.recibo),
                    CleanAlpha(request.trx, 10, "trx"),
                    CleanAlpha(request.cajero, 12, "cajero"),
                    FormatAmount(request.filler)
                };

                var baseTramaAnulacion = string.Join(",", campos) + ",";
                return baseTramaAnulacion + PagoRequest.CalcularLRC(baseTramaAnulacion);
            }

            campos = new[]
            {
                request.op,
                CleanNumber(request.total),
                CleanNumber(request.iva),
                request.caja,
                request.trx,
                CleanNumber(request.propina),
                CleanNumber(request.iac),
                request.cajero,
                request.filler
            };

            var baseTrama = string.Join(",", campos) + ",,,";
            return baseTrama + PagoRequest.CalcularLRC(baseTrama);
        }

        private string CleanNumber(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "0";
            var clean = System.Text.RegularExpressions.Regex.Replace(value, @"[^\d]", "");
            return string.IsNullOrEmpty(clean) ? "0" : clean;
        }

        private string FormatAmount(string value)
        {
            var clean = CleanNumber(value);
            if (clean.Length > 12)
            {
                throw new ArgumentException("El campo numérico excede 12 dígitos.");
            }

            return clean.PadLeft(12, '0');
        }

        private string FormatReceipt(string value)
        {
            var clean = CleanNumber(value);
            if (clean.Length > 6)
            {
                throw new ArgumentException("El campo `recibo` excede 6 dígitos.");
            }

            return clean.PadLeft(6, '0');
        }

        private string CleanAlpha(string value, int maxLength, string fieldName)
        {
            var clean = (value ?? "").Trim();
            if (clean.Length > maxLength)
            {
                throw new ArgumentException($"El campo `{fieldName}` excede {maxLength} caracteres.");
            }

            return clean;
        }

        private string[] SplitFields(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return new string[0];
            return raw.Split(',');
        }

        private string GetField(string[] fields, int index)
            => (index >= fields.Length) ? "" : fields[index].Trim();

        private string TranslateBrand(string code)
        {
            switch (code?.Trim().ToUpper())
            {
                case "VI": return "VISA";
                case "MC": return "MASTERCARD";
                case "AM": return "AMEX";
                case "DC": return "DINERS";
                case "QR": return "PAGO QR";
                default: return string.IsNullOrEmpty(code) ? "OTRA" : code.Trim();
            }
        }

        private string TranslateAccountType(string code)
        {
            string clean = code?.Trim().ToUpper();
            if (clean == "CR") return "CREDITO";
            if (clean == "DB" || clean == "AH" || clean == "CC") return "DEBITO";
            if (clean == "DP") return "DEPOSITO ELECTRONICO";
            return "OTRO";
        }

        private string GetStatusMessage(string codigo)
        {
            if (int.TryParse(codigo, out var num) && Enum.IsDefined(typeof(StatusTransaccion), num))
                return ((StatusTransaccion)num).GetDescription();
            return string.IsNullOrEmpty(codigo) ? "Error de comunicación" : $"Error ({codigo})";
        }

        private string Serialize(PagoResponse r) => _serializer.Serialize(r);
        private string SerializeError(Exception ex)
        {
            var raw = (ex?.Message ?? "Error desconocido").Replace("\"", "'");

            // Validaciones y errores esperados de entrada
            if (ex is ArgumentException)
            {
                // Si ya viene con "Error de validación:" lo respetamos.
                var msg = raw.StartsWith("Error de validación:", StringComparison.OrdinalIgnoreCase)
                    ? raw
                    : "Error de validación: " + raw;

                return Serialize(new PagoResponse
                {
                    Status = false,
                    MessageStatus = msg
                });
            }

            // Cualquier otro caso: error inesperado
            return Serialize(new PagoResponse
            {
                Status = false,
                MessageStatus = "Error crítico API: " + raw
            });
        }

        #endregion
    }
}
