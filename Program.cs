using System;
using GestionDatafono.Helpers;
using GestionDatafono.Services.CrediBancoService;
using Microsoft.Extensions.DependencyInjection;
using TEFII_NET.trx;
using System.Net;
using System.IO;
using System.Text;

namespace GestionDatafono
{
    class Program
    {
        private const string Puerto = "4790";
        private const string BasePath = "/api/credibanco/";
        private const string RutaHealth = "health";
        private const string RutaPago = "pagar";
        private const string RutaAnulacion = "anular";
        private const string RutaCierre = "cerrar";

        private const string JsonSoloPost = "{\"Status\": false, \"MessageStatus\": \"Error: Solo POST.\"}";
        private const string JsonRutaNoEncontrada = "{\"Status\": false, \"MessageStatus\": \"Ruta no encontrada.\"}";
        private const string JsonVacio = "{\"Status\": false, \"MessageStatus\": \"JSON vacío.\"}";
        private const string JsonInicioOk = "{\"status\": true}";
        private const string JsonCierreOk = "{\"Status\": true, \"MessageStatus\": \"Cierre solicitado. Finalizando proceso.\"}";

        static void Main(string[] args)
        {
            using (ServiceProvider serviceProvider = ConfigurarServicios())
            {
                var servicio = serviceProvider.GetService<IDatafonoService>();
                if (servicio == null)
                {
                    Console.WriteLine("Error: Servicio de datáfono no inicializado.");
                    return;
                }

                using (HttpListener listener = new HttpListener())
                {
                    listener.Prefixes.Add($"http://localhost:{Puerto}{BasePath}");
                    listener.Prefixes.Add($"http://127.0.0.1:{Puerto}{BasePath}");

                    try
                    {
                        listener.Start();
                        Console.WriteLine($"[+] Servidor GestionDatafono Activo en puerto {Puerto}");
                        Console.WriteLine($"[->] Ruta Health:       {BasePath}{RutaHealth}");
                        Console.WriteLine($"[->] Ruta de Pago:      {BasePath}{RutaPago}");
                        Console.WriteLine($"[->] Ruta de Anulación: {BasePath}{RutaAnulacion}");
                        Console.WriteLine($"[->] Ruta de Cierre:    {BasePath}{RutaCierre}");
    
                        bool cerrarSolicitado = false;
                        while (!cerrarSolicitado)
                        {
                            try
                            {
                                HttpListenerContext context = listener.GetContext();
                                cerrarSolicitado = ProcesarContexto(servicio, listener, context);
                            }
                            catch (HttpListenerException)
                            {
                                if (cerrarSolicitado)
                                {
                                    break;
                                }
                                Console.WriteLine("Error en listener: HttpListenerException.");
                            }
                            catch (Exception reqEx)
                            {
                                Console.WriteLine("Error en petición: " + reqEx.Message);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine("Error crítico: " + ex.Message);
                        Console.ReadLine();
                    }
                }
            }
        }

        // --- HELPERS ---

        private static bool ProcesarContexto(IDatafonoService servicio, HttpListener listener, HttpListenerContext context)
        {
            HttpListenerRequest request = context.Request;
            HttpListenerResponse response = context.Response;

            if (request.HttpMethod == "OPTIONS")
            {
                ManejarCors(response);
                return false;
            }

            string rawPath = (request.Url?.AbsolutePath ?? "").ToLowerInvariant();

            if (rawPath.Contains("/" + RutaHealth))
            {
                if (request.HttpMethod != "GET" && request.HttpMethod != "POST")
                {
                    EnviarRespuestaHttp(response, 405, JsonSoloPost);
                    return false;
                }

                return HandleHealth(response);
            }

            if (rawPath.Contains("/" + RutaPago))
            {
                if (request.HttpMethod != "POST")
                {
                    EnviarRespuestaHttp(response, 405, JsonSoloPost);
                    return false;
                }

                return HandlePago(servicio, request, response);
            }

            if (rawPath.Contains("/" + RutaAnulacion))
            {
                if (request.HttpMethod != "POST")
                {
                    EnviarRespuestaHttp(response, 405, JsonSoloPost);
                    return false;
                }

                return HandleAnulacion(servicio, request, response);
            }

            if (rawPath.Contains("/" + RutaCierre))
            {
                if (request.HttpMethod != "POST")
                {
                    EnviarRespuestaHttp(response, 405, JsonSoloPost);
                    return false;
                }

                HandleCierre(listener, response);
                return true;
            }

            if (request.HttpMethod != "POST")
            {
                EnviarRespuestaHttp(response, 405, JsonSoloPost);
                return false;
            }

            EnviarRespuestaHttp(response, 404, JsonRutaNoEncontrada);
            return false;
        }

        private static bool HandleHealth(HttpListenerResponse response)
        {
            EnviarRespuestaHttp(response, 200, JsonInicioOk);
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Confirmación health enviada.");
            return false;
        }

        private static bool HandlePago(IDatafonoService servicio, HttpListenerRequest request, HttpListenerResponse response)
        {
            string contenidoJson = LeerCuerpo(request);
            if (!ValidarCuerpo(contenidoJson, response)) return false;

            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Procesando Cobro...");
            string resultadoJson = servicio.ProcesarTransaccion(contenidoJson);
            EnviarRespuestaHttp(response, 200, resultadoJson);
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Respuesta enviada.\n");
            return false;
        }

        private static bool HandleAnulacion(IDatafonoService servicio, HttpListenerRequest request, HttpListenerResponse response)
        {
            string contenidoJson = LeerCuerpo(request);
            if (!ValidarCuerpo(contenidoJson, response)) return false;

            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Procesando Anulación...");
            string resultadoJson = servicio.ProcesarAnulacion(contenidoJson);
            EnviarRespuestaHttp(response, 200, resultadoJson);
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Respuesta enviada.\n");
            return false;
        }

        private static void HandleCierre(HttpListener listener, HttpListenerResponse response)
        {
            EnviarRespuestaHttp(response, 200, JsonCierreOk);
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Cierre solicitado. Deteniendo listener...");
            try { listener.Stop(); } catch { }
        }

        private static bool ValidarCuerpo(string contenido, HttpListenerResponse response)
        {
            if (string.IsNullOrWhiteSpace(contenido))
            {
                EnviarRespuestaHttp(response, 400, JsonVacio);
                return false;
            }
            return true;
        }

        private static string LeerCuerpo(HttpListenerRequest request)
        {
            using (var reader = new StreamReader(request.InputStream, request.ContentEncoding))
            {
                return reader.ReadToEnd();
            }
        }

        private static void ManejarCors(HttpListenerResponse response)
        {
            response.AddHeader("Access-Control-Allow-Origin", "*");
            response.AddHeader("Access-Control-Allow-Methods", "GET, POST, OPTIONS");
            response.AddHeader("Access-Control-Allow-Headers", "Content-Type");
            response.StatusCode = 204;
            response.Close();
        }

        private static void EnviarRespuestaHttp(HttpListenerResponse response, int statusCode, string jsonResponse)
        {
            response.StatusCode = statusCode;
            response.ContentType = "application/json";
            response.AddHeader("Access-Control-Allow-Origin", "*");

            byte[] buffer = Encoding.UTF8.GetBytes(jsonResponse);
            response.ContentLength64 = buffer.Length;

            try
            {
                using (Stream output = response.OutputStream)
                {
                    output.Write(buffer, 0, buffer.Length);
                }
            }
            catch { }
        }

        private static ServiceProvider ConfigurarServicios()
        {
            return new ServiceCollection()
                .AddSingleton<TEFTransactionManager>()
                .AddTransient<IDatafonoService, CredibancoService>()
                .BuildServiceProvider();
        }
    }
}
