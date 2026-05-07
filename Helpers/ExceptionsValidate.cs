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
            "op","total","iva","caja","trx","propina","iac","cajero","filler"
        };

        public static PagoRequest DeserializeAndValidateRequest(JavaScriptSerializer serializer, string json)
        {
            if (serializer == null) throw new ArgumentException("Serializer no inicializado.");
            if (string.IsNullOrWhiteSpace(json)) throw new ArgumentException("JSON inválido o vacío.");

            ValidateNoUnknownFields(serializer, json);

            var request = serializer.Deserialize<PagoRequest>(json);
            if (request == null) throw new ArgumentException("JSON inválido o vacío.");

            ValidateRequest(request);
            return request;
        }

        public static void ValidateRequest(PagoRequest request)
        {
            if (request == null) throw new ArgumentException("JSON inválido o vacío.");

            var fieldErrors = new List<string>();

            // Trim global: quitar espacios al inicio/fin de cada campo
            request.op = request.op?.Trim();
            request.total = request.total?.Trim();
            request.iva = request.iva?.Trim();
            request.caja = request.caja?.Trim();
            request.trx = request.trx?.Trim();
            request.propina = request.propina?.Trim();
            request.iac = request.iac?.Trim();
            request.cajero = request.cajero?.Trim();
            request.filler = request.filler?.Trim();

            // Campos requeridos (no pueden faltar ni venir vacíos)
            // Nota: interpretamos "opt" del requerimiento como `op` (propiedad real del modelo).
            RequireNonEmpty(request.op, "op", fieldErrors);
            RequireNonEmpty(request.total, "total", fieldErrors);
            RequireNonEmpty(request.caja, "caja", fieldErrors);
            RequireNonEmpty(request.trx, "trx", fieldErrors);
            RequireNonEmpty(request.cajero, "cajero", fieldErrors);

            // Sanitización: el datáfono/TEF suele requerir ASCII (evitar tildes/ñ y símbolos raros)
            if (!string.IsNullOrWhiteSpace(request.caja) && !IsAsciiPrintable(request.caja))
                fieldErrors.Add(FieldError("caja", "Solo se permiten caracteres ASCII (sin tildes/ñ)."));
            if (!string.IsNullOrWhiteSpace(request.cajero) && !IsAsciiPrintable(request.cajero))
                fieldErrors.Add(FieldError("cajero", "Solo se permiten caracteres ASCII (sin tildes/ñ)."));

            // Normalización: permitir omisión de opcionales como 0
            request.iva = string.IsNullOrWhiteSpace(request.iva) ? "0" : request.iva;
            request.iac = string.IsNullOrWhiteSpace(request.iac) ? "0" : request.iac;
            request.propina = string.IsNullOrWhiteSpace(request.propina) ? "0" : request.propina;

            // Reglas numéricas (propina/iva/iac pueden ser 0)
            if (!TryParseNonNegativeInt(request.total, out var total)) fieldErrors.Add(FieldError("total", "Debe ser numérico (solo dígitos)."));
            else if (total <= 0) fieldErrors.Add(FieldError("total", "Debe ser mayor a 0."));

            if (!TryParseNonNegativeInt(request.iva, out var iva)) fieldErrors.Add(FieldError("iva", "Debe ser numérico (solo dígitos)."));
            if (!TryParseNonNegativeInt(request.iac, out var iac)) fieldErrors.Add(FieldError("iac", "Debe ser numérico (solo dígitos)."));
            if (!TryParseNonNegativeInt(request.propina, out var propina)) fieldErrors.Add(FieldError("propina", "Debe ser numérico (solo dígitos)."));

            // Reglas de relación (solo si total/iva/iac fueron parseables)
            if (fieldErrors.Count == 0)
            {
                if (iva > total) fieldErrors.Add(FieldError("iva", "No puede ser mayor al Total."));
                if (iac > total) fieldErrors.Add(FieldError("iac", "No puede ser mayor al Total."));
            }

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

        private static string FieldLabel(string fieldName)
        {
            switch (fieldName?.Trim().ToLowerInvariant())
            {
                case "op": return "`op` (operación)";
                case "total": return "`total` (total)";
                case "iva": return "`iva` (IVA)";
                case "caja": return "`caja` (caja)";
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
