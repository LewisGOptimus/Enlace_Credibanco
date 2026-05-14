using System;

namespace GestionDatafono.Models
{
    public class PagoResponse
    {
        public bool Status { get; set; }

        public String MessageStatus { get; set; }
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
    }
}
