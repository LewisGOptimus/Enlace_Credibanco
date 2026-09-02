using System;
using System.ComponentModel;

namespace GestionDatafono.Models
{
    public enum StatusTransaccion
    {
        [Description("Transaccion Aprobada")]
        Aprobada = 00,

        [Description("La transacción no pudo ser completada")]
        NegadaOnline = 02,

        [Description("Sin respuesta final del datáfono")]
        SinRespuesta = 03,

        [Description("Timeout: Falla de comunicación con el puerto (El datáfono no responde)")]
        ErrorComunicacion = 05,

        [Description("Estructura de mensaje enviada al datáfono es incorrecta")]
        MensajeIncorrecto = 06,

        [Description("Datáfono desconectado, apagado o puerto serial en uso")]
        PuertoOcupado = 99
    }
}

