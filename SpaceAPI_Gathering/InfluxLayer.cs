using InfluxData.Net.Common.Enums;
using InfluxData.Net.InfluxDb;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace SpaceAPI_Gathering
{
    public class InfluxLayer
    {
        InfluxDbClient influxDbClient;

        public bool isConnected { get; private set; }

        int connecErrorCumulative = 0;

        DateTime lastDbTryConnect;

        public InfluxLayer()
        {
            if (influxDbClientConecta())
            {

            }

        }

        public bool influxDbClientConecta()
        {
            bool ret = false;

            try
            {
                string serverUrl = Configuration.serverAddr + ":" + Configuration.serverPort.ToString();

                Console.WriteLine("[" + DateTime.Now.ToString("yy-MM-dd HH:mm:ss") + "] " + "Conectando ao InfluxDb: " + serverUrl + " ...");
                lastDbTryConnect = DateTime.Now;

                influxDbClient = new InfluxDbClient(serverUrl, 
                    Configuration.serverUser,
                    Configuration.serverPass, 
                    InfluxDbVersion.v_1_3);

                if (influxDbClient != null)
                {
                    Console.WriteLine("[" + DateTime.Now.ToString("yy-MM-dd HH:mm:ss") + "] " + "InfluxDb Conectado Ok");
                    isConnected = true;
                    connecErrorCumulative = 0;
                    ret = true;
                }
                else
                {
                    isConnected = false;
                    Console.WriteLine("[" + DateTime.Now.ToString("yy-MM-dd HH:mm:ss") + "]" + " InfluxDb NÃO Conetado... ");
                }

            }
            catch (Exception ex)
            {
                string exMessage = ex.Message;

                if (string.IsNullOrEmpty(Configuration.serverAddr.Trim()) || Configuration.serverPort == 0)
                    exMessage = "Configuração server InfluxDB e/ou porta Inexistentes ou Inválidas !";

                isConnected = false;
                
                string msg = $"[{DateTime.Now.ToString("yy-MM-dd HH:mm:ss")}]" + " > Erro Conectando...: " + exMessage;

                Debug.WriteLine(msg);
                Console.WriteLine(msg);
            }

            return ret;
        }

        public async Task<bool> WriteAsync(InfluxData.Net.InfluxDb.Models.Point pointToWrite, string dbName)
        {
            bool ret = false;


            if (connecErrorCumulative >= 3 && DateTime.Now - lastDbTryConnect >= new TimeSpan(0, 0, 5))
            {
                influxDbClientConecta();
            }

            try
            {
                List<string> dbList = await ExecuteRequestAsync();

                if (dbList == null)
                {
                    Debug.WriteLine("[" + millis() + "] " + "> ERRO WriteAsync(): dbList null ..." + dbName + " existe ?)");
                    connecErrorCumulative++;
                }
                else
                {
                    if (!dbList.Contains(dbName))
                    {
                        var resCreateDb = await influxDbClient.Database.CreateDatabaseAsync(dbName);
                        Debug.WriteLine("[" + millis() + "] " + "> Banco de dados " + dbName + " não existe, criando...");

                        if (!resCreateDb.Success)  // Erro no acesso ao db :'-(
                        {
                            ret = false;
                            connecErrorCumulative++;
                        }
                    }
                    else
                    {
                        var response = await influxDbClient.Client.WriteAsync(pointToWrite, dbName);

                        if (response.Success)
                        {
                            connecErrorCumulative = 0;
                            ret = true;
                        }
                    }
                }

            }
            catch (Exception ex)
            {
                Debug.WriteLine("[" + millis() + "] " + "> ERRO WriteAsync() ...");
                connecErrorCumulative++;
            }

            return ret;
        }

        public async Task<List<string>> ExecuteRequestAsync()
        {
            List<string> dbList = new List<string>();

            var databaseNames = await GetDatabaseNamesAsync();

            if (databaseNames == null)
                return null;

            foreach (var dbName in databaseNames) dbList.Add(dbName);

            return dbList;
        }

        public async Task<IEnumerable<string>> GetDatabaseNamesAsync()
        {

            try
            {
                var databases = await influxDbClient.Database.GetDatabasesAsync().ConfigureAwait(false);
                return (from db in databases select db.Name);
            }
            catch (Exception)
            {
                Debug.WriteLine("[" + millis() + "] " + "> ERRO GetDatabaseNamesAsync() ...Banco de dados ");

            }

            return null;
        }

        private string millis()
        {
            return DateTime.Now.ToString("yy-MM-dd HH:mm:ss").ToString(); // Não mais milisegs ...   
        }

    }
}
