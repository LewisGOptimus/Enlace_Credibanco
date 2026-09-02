using System;
using System.Text;

namespace GestionDatafono.Models
{
    internal class PagoRequest
    {

        public string op { get; set; }
        public string total { get; set; }
        public string iva { get; set; }
        public string caja { get; set; }
        public string recibo { get; set; }
        public string trx { get; set; }
        public string propina { get; set; }
        public string iac { get; set; }
        public string cajero { get; set; }
        public string filler { get; set; }

        public static string CalcularLRC(string data)
        {
            byte lrc = 0;
            foreach (byte b in Encoding.ASCII.GetBytes(data))
            {
                lrc ^= b;
            }
            return lrc.ToString("X2");
        }
    }
}


