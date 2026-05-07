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
                    string puerto = "4790";
                    listener.Prefixes.Add($"http://localhost:{puerto}/api/credibanco/");
                    listener.Prefixes.Add($"http://127.0.0.1:{puerto}/api/credibanco/");

                    try
                    {
                        listener.Start();
                        Console.WriteLine($"[+] Servidor GestionDatafono Activo en puerto {puerto}");
                        Console.WriteLine($"[->] Ruta de Pago:      /api/credibanco/pagar");
                        Console.WriteLine($"[->] Ruta de Cierre:    /api/credibanco/cerrar");
    
                        bool cerrarSolicitado = false;
                        while (!cerrarSolicitado)
                        {
                            try
                            {
                                HttpListenerContext context = listener.GetContext();
                                HttpListenerRequest request = context.Request;
                                HttpListenerResponse response = context.Response;

                                if (request.HttpMethod == "OPTIONS")
                                {
                                    ManejarCors(response);
                                    continue;
                                }

                                if (request.HttpMethod != "POST")
                                {
                                    EnviarRespuestaHttp(response, 405, "{\"Status\": false, \"MessageStatus\": \"Error: Solo POST.\"}");
                                    continue;
                                }

                                string rawPath = request.Url.AbsolutePath.ToLower();
                                string resultadoJson = "";

                                // --- RUTEO LÓGICO ---

                                if (rawPath.Contains("/pagar"))
                                {
                                    string contenidoJson = LeerCuerpo(request);
                                    if (ValidarCuerpo(contenidoJson, response))
                                    {
                                        Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Procesando Cobro...");
                                        resultadoJson = servicio.ProcesarTransaccion(contenidoJson);
                                    }
                                    else continue;
                                }
                                else if (rawPath.Contains("/cerrar"))
                                {
                                    EnviarRespuestaHttp(response, 200, "{\"Status\": true, \"MessageStatus\": \"Cierre solicitado. Finalizando proceso.\"}");
                                    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Cierre solicitado. Deteniendo listener...");
                                    cerrarSolicitado = true;
                                    try { listener.Stop(); } catch { }
                                    break;
                                }
                                else
                                {
                                    EnviarRespuestaHttp(response, 404, "{\"Status\": false, \"MessageStatus\": \"Ruta no encontrada.\"}");
                                    continue;
                                }

                                EnviarRespuestaHttp(response, 200, resultadoJson);
                                Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] Respuesta enviada.\n");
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

        private static bool ValidarCuerpo(string contenido, HttpListenerResponse response)
        {
            if (string.IsNullOrWhiteSpace(contenido))
            {
                EnviarRespuestaHttp(response, 400, "{\"Status\": false, \"MessageStatus\": \"JSON vacío.\"}");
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
            response.AddHeader("Access-Control-Allow-Methods", "POST, OPTIONS");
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
