using System;

namespace GestionDatafono.Services.CrediBancoService
{
    public interface IDatafonoService
    {
        string ProcesarTransaccion(string jsonInput);
        string ProcesarAnulacion(string jsonInput);
    }
}


