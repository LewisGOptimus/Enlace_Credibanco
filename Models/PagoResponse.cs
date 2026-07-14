using System;

namespace GestionDatafono.Models
{
    public class PagoResponse
    {
        public bool Status { get; set; }

        public String MessageStatus { get; set; }
        public string Op { get; set; }
        public string Trx { get; set; }
        public string Cajero { get; set; }
        public string Propina { get; set; }
        public string IAC { get; set; }
        public string CodigoAutorizacion { get; set; }
        public string Total { get; set; }
        public string Iva { get; set; }
        public string CajaId { get; set; }
        public string ConsecutivoRecibo { get; set; }
        public string CodigoRrn { get; set; }
        public string TerminalId { get; set; }
        public string Fecha { get; set; }
        public string Hora { get; set; }
        public string Franquicia { get; set; }
        public string TipoCuenta { get; set; }
        public string Cuotas { get; set; }
        public string NumeroTarjeta { get; set; }

        // Campo 48 (código de respuesta del host financiero)
        public string Codigo_Respuesta_Host { get; set; }

        public string Bin_Tarjeta { get; set; }

        public string Fecha_Vencimiento_Tarjeta { get; set; }

        public string Codigo_Unico_Establecimiento { get; set; }

        public string Direccion_Establecimiento { get; set; }

        // LRC (Longitudinal Redundancy Check) recibido al final de la sarta de respuesta (2 chars hex).
        // Vacío cuando la respuesta no trae LRC o no aplica (ej. viene solo un código como "03").
        public string LRC { get; set; }

        // Confirmación de integridad (comparación del LRC recibido vs el calculado).
        // `null` cuando la respuesta no trae LRC o no aplica (ej. viene solo un código como "03").
        public bool? Estado_LRC { get; set; }

    }
}
