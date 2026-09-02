using GestionDatafono.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;

namespace GestionDatafono.Helpers
{
    internal static class ExceptionsValidate
    {
        private static readonly HashSet<string> AllowedFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "op","total","iva","caja","recibo","trx","propina","iac","cajero","filler"
        };

        public static PagoRequest DeserializeAndValidateRequest(JavaScriptSerializer serializer, string json, string expectedOp = null)
        {
            if (serializer == null) throw new ArgumentException("Serializer no inicializado.");
            if (string.IsNullOrWhiteSpace(json)) throw new ArgumentException("JSON inválido o vacío.");

            ValidateNoUnknownFields(serializer, json);

            var request = serializer.Deserialize<PagoRequest>(json);
            if (request == null) throw new ArgumentException("JSON inválido o vacío.");

            ValidateRequest(request, expectedOp);
            return request;
        }

        public static void ValidateRequest(PagoRequest request, string expectedOp = null)
        {
            if (request == null) throw new ArgumentException("JSON inválido o vacío.");

            var fieldErrors = new List<string>();

            // Trim global: quitar espacios al inicio/fin de cada campo
            request.op = request.op?.Trim();
            request.total = request.total?.Trim();
            request.iva = request.iva?.Trim();
            request.caja = request.caja?.Trim();
            request.recibo = request.recibo?.Trim();
            request.trx = request.trx?.Trim();
            request.propina = request.propina?.Trim();
            request.iac = request.iac?.Trim();
            request.cajero = request.cajero?.Trim();
            request.filler = request.filler?.Trim();

            // Campos requeridos (no pueden faltar ni venir vacíos)
            // Nota: interpretamos "opt" del requerimiento como `op` (propiedad real del modelo).
            RequireNonEmpty(request.op, "op", fieldErrors);
            RequireNonEmpty(request.caja, "caja", fieldErrors);
            RequireNonEmpty(request.trx, "trx", fieldErrors);
            RequireNonEmpty(request.cajero, "cajero", fieldErrors);

            if (!string.IsNullOrWhiteSpace(expectedOp) &&
                !string.Equals(request.op, expectedOp, StringComparison.OrdinalIgnoreCase))
            {
                fieldErrors.Add(FieldError("op", $"Debe ser `{expectedOp}` para este endpoint."));
            }

            var isAnulacion = string.Equals(request.op, "02", StringComparison.OrdinalIgnoreCase);
            if (isAnulacion)
            {
                RequireNonEmpty(request.recibo, "recibo", fieldErrors);
                RejectIfProvided(request.total, "total", fieldErrors);
                RejectIfProvided(request.iva, "iva", fieldErrors);
                RejectIfProvided(request.propina, "propina", fieldErrors);
                RejectIfProvided(request.iac, "iac", fieldErrors);
            }
            else
            {
                RequireNonEmpty(request.total, "total", fieldErrors);
            }

            // Sanitización: el datáfono/TEF suele requerir ASCII (evitar tildes/ñ y símbolos raros)
            if (!string.IsNullOrWhiteSpace(request.caja) && !IsAsciiPrintable(request.caja))
                fieldErrors.Add(FieldError("caja", "Solo se permiten caracteres ASCII (sin tildes/ñ)."));
            if (!string.IsNullOrWhiteSpace(request.trx) && !IsAsciiPrintable(request.trx))
                fieldErrors.Add(FieldError("trx", "Solo se permiten caracteres ASCII (sin tildes/ñ)."));
            if (!string.IsNullOrWhiteSpace(request.cajero) && !IsAsciiPrintable(request.cajero))
                fieldErrors.Add(FieldError("cajero", "Solo se permiten caracteres ASCII (sin tildes/ñ)."));

            // Normalización: permitir omisión de opcionales como 0
            request.filler = string.IsNullOrWhiteSpace(request.filler) ? "0" : request.filler;
            request.iva = string.IsNullOrWhiteSpace(request.iva) ? "0" : request.iva;
            request.iac = string.IsNullOrWhiteSpace(request.iac) ? "0" : request.iac;
            request.propina = string.IsNullOrWhiteSpace(request.propina) ? "0" : request.propina;

            if (!TryParseNonNegativeInt(request.filler, out var filler)) fieldErrors.Add(FieldError("filler", "Debe ser numérico (solo dígitos)."));
            else if (request.filler.Length > 12) fieldErrors.Add(FieldError("filler", "No puede exceder 12 dígitos."));

            if (isAnulacion)
            {
                if (!TryParseNonNegativeInt(request.recibo, out var recibo)) fieldErrors.Add(FieldError("recibo", "Debe ser numérico (solo dígitos)."));
                else if (request.recibo.Length > 6) fieldErrors.Add(FieldError("recibo", "No puede exceder 6 dígitos."));
            }
            else
            {
                // Reglas numéricas (propina/iva/iac pueden ser 0)
                if (!TryParseNonNegativeInt(request.total, out var total)) fieldErrors.Add(FieldError("total", "Debe ser numérico (solo dígitos)."));
                else if (total <= 0) fieldErrors.Add(FieldError("total", "Debe ser mayor a 0."));
                else if (request.total.Length > 12) fieldErrors.Add(FieldError("total", "No puede exceder 12 dígitos."));

                if (!TryParseNonNegativeInt(request.iva, out var iva)) fieldErrors.Add(FieldError("iva", "Debe ser numérico (solo dígitos)."));
                else if (request.iva.Length > 12) fieldErrors.Add(FieldError("iva", "No puede exceder 12 dígitos."));

                if (!TryParseNonNegativeInt(request.iac, out var iac)) fieldErrors.Add(FieldError("iac", "Debe ser numérico (solo dígitos)."));
                else if (request.iac.Length > 12) fieldErrors.Add(FieldError("iac", "No puede exceder 12 dígitos."));

                if (!TryParseNonNegativeInt(request.propina, out var propina)) fieldErrors.Add(FieldError("propina", "Debe ser numérico (solo dígitos)."));
                else if (request.propina.Length > 12) fieldErrors.Add(FieldError("propina", "No puede exceder 12 dígitos."));

                // Reglas de relación (solo si total/iva/iac fueron parseables)
                if (fieldErrors.Count == 0)
                {
                    if (iva > total) fieldErrors.Add(FieldError("iva", "No puede ser mayor al Total."));
                    if (iac > total) fieldErrors.Add(FieldError("iac", "No puede ser mayor al Total."));
                }
            }

            if (!string.IsNullOrWhiteSpace(request.caja) && request.caja.Length > 10)
                fieldErrors.Add(FieldError("caja", "No puede exceder 10 caracteres."));
            if (!string.IsNullOrWhiteSpace(request.trx) && request.trx.Length > 10)
                fieldErrors.Add(FieldError("trx", "No puede exceder 10 caracteres."));
            if (!string.IsNullOrWhiteSpace(request.cajero) && request.cajero.Length > 12)
                fieldErrors.Add(FieldError("cajero", "No puede exceder 12 caracteres."));

            if (fieldErrors.Count > 0)
            {
                throw new ArgumentException("Error de validación: " + string.Join(" | ", fieldErrors));
            }
        }

        private static void ValidateNoUnknownFields(JavaScriptSerializer serializer, string json)
        {
            object raw;
            try
            {
                raw = serializer.DeserializeObject(json);
            }
            catch (Exception ex)
            {
                throw new ArgumentException("JSON inválido: " + ex.Message);
            }

            if (!(raw is Dictionary<string, object> dict))
            {
                throw new ArgumentException("JSON inválido: se esperaba un objeto JSON con propiedades.");
            }

            var unknown = dict.Keys.Where(k => !AllowedFields.Contains(k)).OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
            if (unknown.Count > 0)
            {
                var unknownPretty = unknown.Select(FieldLabel).ToList();
                throw new ArgumentException("Campos desconocidos en el JSON: " + string.Join(", ", unknownPretty));
            }
        }

        private static void RequireNonEmpty(string value, string fieldName, List<string> errors)
        {
            if (string.IsNullOrWhiteSpace(value)) errors.Add(FieldError(fieldName, "Es obligatorio y no puede venir vacío."));
        }

        private static void RejectIfProvided(string value, string fieldName, List<string> errors)
        {
            if (!string.IsNullOrWhiteSpace(value)) errors.Add(FieldError(fieldName, "No debe enviarse para una anulación."));
        }

        private static string FieldLabel(string fieldName)
        {
            switch (fieldName?.Trim().ToLowerInvariant())
            {
                case "op": return "`op` (operación)";
                case "total": return "`total` (total)";
                case "iva": return "`iva` (IVA)";
                case "caja": return "`caja` (caja)";
                case "recibo": return "`recibo` (consecutivo/recibo)";
                case "trx": return "`trx` (consecutivo de factura)";
                case "propina": return "`propina` (propina)";
                case "iac": return "`iac` (impuesto al consumo)";
                case "cajero": return "`cajero` (cajero)";
                case "filler": return "`filler` (relleno)";
                default: return $"`{fieldName}`";
            }
        }

        private static string FieldError(string fieldName, string message) => $"{FieldLabel(fieldName)}: {message}";

        private static bool TryParseNonNegativeInt(string value, out long result)
        {
            result = 0;
            if (string.IsNullOrWhiteSpace(value)) return false;
            foreach (var c in value.Trim())
            {
                if (c < '0' || c > '9') return false;
            }
            return long.TryParse(value.Trim(), out result) && result >= 0;
        }

        private static bool IsAsciiPrintable(string value)
        {
            // Permitimos ASCII imprimible + espacios; rechazamos cualquier carácter fuera de 0x20..0x7E
            // (incluye tildes, ñ, y otros caracteres Unicode).
            foreach (var c in value)
            {
                if (c == '\t' || c == '\r' || c == '\n') return false;
                if (c < 0x20 || c > 0x7E) return false;
            }
            return true;
        }
    }
}
