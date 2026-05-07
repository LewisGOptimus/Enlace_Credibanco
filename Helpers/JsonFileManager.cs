using System;
using System.IO;

namespace GestionDatafono.Helpers
{
    public class JsonFileManager
    {
        private readonly string _carpetaData;
        private readonly string _rutaRequest;
        private readonly string _rutaResponse;

        public JsonFileManager()
        {
            // Define las rutas una sola vez al inicio
            _carpetaData = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data");
            _rutaRequest = Path.Combine(_carpetaData, "request.json");
            _rutaResponse = Path.Combine(_carpetaData, "response.json");
        }

        public void PrepararEntorno()
        {
            if (!Directory.Exists(_carpetaData))
            {
                Directory.CreateDirectory(_carpetaData);
            }
        }

        public bool ExisteSolicitud() => File.Exists(_rutaRequest);

        public string LeerSolicitud() => File.ReadAllText(_rutaRequest);

        public void EscribirRespuesta(string json)
        {
            try
            {
                File.WriteAllText(_rutaResponse, json);
                // Imprimimos en consola por si necesitas capturar la salida desde otro software
                Console.Write(json);
            }
            catch (Exception ex)
            {
                Console.WriteLine("Error crítico al escribir el archivo de respuesta: " + ex.Message);
            }
        }

        public void LimpiarSolicitud()
        {
            try
            {
                if (File.Exists(_rutaRequest))
                {
                    // Creamos un JSON con los campos vacíos
                    string jsonVacio = "{\n" +
                                       "  \"op\": \"\",\n" +
                                       "  \"total\": \"\",\n" +
                                       "  \"iva\": \"\",\n" +
                                       "  \"caja\": \"\",\n" +
                                       "  \"trx\": \"\",\n" +
                                       "  \"propina\": \"\",\n" +
                                       "  \"iac\": \"\",\n" +
                                       "  \"cajero\": \"\",\n" +
                                       "  \"filler\": \"\"\n" +
                                       "}";

                    File.WriteAllText(_rutaRequest, jsonVacio);
                }
            }
            catch (Exception ex)
            {
                // Si hay un error al limpiar, lo ideal es no detener el flujo principal
                Console.WriteLine("No se pudo limpiar el request.json: " + ex.Message);
            }
        }
    }
}