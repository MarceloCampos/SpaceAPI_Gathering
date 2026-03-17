
using Newtonsoft.Json.Linq;
using System.Diagnostics;
using System.Net;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using static SpaceAPI_Gathering.SpaceApiClass;

namespace SpaceAPI_Gathering
{
    public class Configuration
    {
        public static string dbname = Environment.GetEnvironmentVariable("SpaceAPI_Gathering_dbname") ?? "";
        public static string serverAddr = Environment.GetEnvironmentVariable("SpaceAPI_Gathering_serverAddr") ?? "";
        public static int serverPort = Convert.ToInt32( Environment.GetEnvironmentVariable("SpaceAPI_Gathering_serverPort") ?? "");
        public static string serverUser = Environment.GetEnvironmentVariable("SpaceAPI_Gathering_serverUser") ?? "";
        public static string serverPass = Environment.GetEnvironmentVariable("SpaceAPI_Gathering_serverPass") ?? "";
        public static string measurement = "Spaces";
        public static string spaceApiDirectoryUrl = "https://directory.spaceapi.io/";
        public const int spaceApiDirectoryqueryBlockSize = 80;
        public static int spacesActualizationInterval = 60 * 1;         // in seconds please ...va
        public static int directoryActualizationInterval = 3600 * 6;    // in seconds please ...
        public static int connectTimeout = 4;   // in seconds please ...
        public static int connectMaxErrors = 3;
        
    }

    public class Program
    {
        enum SM_STATE
        {
            Undefined,
            Initing,
            GetingSpacesDirectory,
            GetingSpacesDirectoryDone,
            GatheringSpacesInfo,
            GatheringSpacesInfoDone,
            Running,
            StandBy,
            Stoped
        };
        static SM_STATE sm_STATE = SM_STATE.Undefined;

        static InfluxLayer influxLayer;
        static List<String> SpacesNotResponding;

        static DateTime lastSpacesActualization;
        static DateTime lastDirectoryActualization;

        static bool RECORD_METRIC_W_TIMESTAMP = false;

        public static async Task Main(string[] args)
        {
            sm_STATE = SM_STATE.Initing;
            bool b = false;
            bool c = false;
            SpacesNotResponding = new List<String>();

            SpaceApiClass.Init();
            // influxLayer.isConnected

            while (true)
            {
                switch (sm_STATE)
                {
                    case SM_STATE.Undefined:
                        break;

                    case SM_STATE.Initing:
                        Console.WriteLine($"[{DateTime.Now.ToString("yy-MM-dd HH:mm:ss")}] App Init ");
                        influxLayer = new InfluxLayer();
                        // ... ...
                        sm_STATE++;
                        break;

                    case SM_STATE.GetingSpacesDirectory:
                        if (!b)
                        {
                            Console.WriteLine($"\r\n[{DateTime.Now.ToString("yy-MM-dd HH:mm:ss")}] Geting Spaces Directory ... ");
                            SpaceApiClass.GetSpacesDirectoryAsync();
                            lastDirectoryActualization = DateTime.Now;

                            b = true;
                        }

                        if (SpaceApiClass.DirectoryQueryComplete)
                        {
                            sm_STATE++;
                        }
                        break;

                    case SM_STATE.GetingSpacesDirectoryDone:
                        if (SpaceApiClass.GetDirectoryCount() > 0)
                        {
                            Console.WriteLine($"[{DateTime.Now.ToString("yy-MM-dd HH:mm:ss")}] Geting Spaces Directory Done  ");                            
                            sm_STATE++;
                        }
                        else
                        {
                            Console.WriteLine($"[{DateTime.Now.ToString("yy-MM-dd HH:mm:ss")}] ERRO obtendo Spaces Directory: SpaceDataCount = {SpaceApiClass.GetDirectoryCount()} ");
                            b = false;  // TODO: esperar um pouco
                            sm_STATE--;
                        }
                        break;

                    case SM_STATE.GatheringSpacesInfo:
                        if (!c)
                        {
                            StartGetAllSpacesData();
                            c = true;
                        }

                        if (SpaceApiClass.AllSpacesQueryComplete)
                        {
                            Console.WriteLine($"[{DateTime.Now.ToString("yy-MM-dd HH:mm:ss")}] Gathering Spaces Info Done");
                            // PrintList_SpacesNotResponding();
                            sm_STATE++;
                        }
                        break;

                    case SM_STATE.GatheringSpacesInfoDone:
                        sm_STATE++;
                        break;

                    case SM_STATE.Running:

                        if ((int)(DateTime.Now - lastDirectoryActualization).TotalSeconds >= Configuration.directoryActualizationInterval && SpaceApiClass.AllSpacesQueryComplete)
                        {
                            b = false;
                            sm_STATE = SM_STATE.GetingSpacesDirectory;    // Atualiza listagem de Spaces (Directory)
                        }

                        if ((int)(DateTime.Now - lastSpacesActualization).TotalSeconds >= Configuration.spacesActualizationInterval && SpaceApiClass.AllSpacesQueryComplete)
                        {
                            c = false;
                            sm_STATE = SM_STATE.GatheringSpacesInfo;    // StartGetAllSpacesData();
                        }

                        if (SpaceApiClass.spacesQueue.Count > 0)        // pra tirar só um por ciclo da sm_STATE mesmo
                        {
                            SpaceApiClass.SpaceData getObj;

                            if (SpaceApiClass.spacesQueue.TryDequeue(out getObj))
                                if (getObj != null) InfluxDbInsertAsync(getObj);
                        }

                        break;

                    default:
                        break;
                }

                Thread.Sleep(10);
            }

        }

        private static void StartGetAllSpacesData()
        {
            Console.WriteLine($"\r\n[{DateTime.Now.ToString("yy-MM-dd HH:mm:ss")}] Gathering Spaces Info ... ");

            SpacesNotResponding.Clear();
            lastSpacesActualization = DateTime.Now; // na realidade estou usando o time que startou e não o que concluiu...
            SpaceApiClass.SpaceDataClear();
            SpaceApiClass.GetAllSpacesDataAsync(GetDirectoryCount()/*32 20*/);
        }
      
        private static async Task InfluxDbInsertAsync(SpaceApiClass.SpaceData data) // TODO: try catch
        {
            InfluxData.Net.InfluxDb.Models.Point pointToWrite = new InfluxData.Net.InfluxDb.Models.Point()
            {
                Name = Configuration.measurement, // serie/measurement/table to write into
                Tags = new Dictionary<string, object>()
                {
                    { "state_open", data.State?.Open ?? false  == true ? 1 : 0 },
                    { "space", data.Space ?? " " },
                },
                Fields = new Dictionary<string, object>()
                {
                    { "state_open", data.State?.Open ?? false  == true ? 1 : 0 },
                    { "space", data.Space ?? " " },
                    { "location_address", data.Location?.Address ?? " " },
                    { "logo", data.Logo ?? " " },
                    { "address", data.Location?.Address ?? " " },
                    { "location_lat", data.Location?.Lat ?? 0 },
                    { "location_lon", data.Location?.Lon ?? 0 },
                },
                // movido p/ condicional abaixo Timestamp = DateTime.UtcNow // optional (can be set to any DateTime moment)
            };

            if (RECORD_METRIC_W_TIMESTAMP)
                pointToWrite.Timestamp = DateTime.UtcNow;

            bool resultado = await influxLayer.WriteAsync(pointToWrite, Configuration.dbname);
        }

        private static async Task InfluxDbInsertAsync(InfluxData.Net.InfluxDb.Models.Point Tag, InfluxData.Net.InfluxDb.Models.Point Fields)
        {

            InfluxData.Net.InfluxDb.Models.Point pointToWrite = new InfluxData.Net.InfluxDb.Models.Point()
            {
                Name = Configuration.measurement, // serie/measurement/table to write into
                Tags = new Dictionary<string, object>()
                {
                    { "AircraftId", 1 },
                    { "SerialNumber", "0F14" }
                },
                Fields = new Dictionary<string, object>()
                {
                    //{ "IsValid", Airplane.IsValid },
                    //{ "Altitude", Airplane.Altitude },
                    //{ "AirSpeed", Airplane.AirSpeed },
                    //{ "GndSpeed", Airplane.GndSpeed },
                    //{ "WndSpeed", Airplane.WndSpeed },
                    //{ "Lat", Airplane.CoordLat },
                    //{ "Long", Airplane.CoordLng },
                    //{ "Heading", Airplane.Heading },
                    //{ "EngineRPM", Airplane.EngineRpm },
                    //{ "VerticalSpeed", Airplane.VSpeed },
                    //{ "Yaw", Airplane.Yaw },
                    //{ "Pitch", Airplane.Pitch },
                    //{ "Rool", Airplane.Roll },
                    //{ "HeadingTrue", Airplane.HeadingTrue },
                    //{ "HeadingMagn", Airplane.HeadingMagn }
                },

                // movido p/ condicional abaixo Timestamp = DateTime.UtcNow // optional (can be set to any DateTime moment)
            };

            if (RECORD_METRIC_W_TIMESTAMP)
                pointToWrite.Timestamp = DateTime.UtcNow;


            bool resultado = await influxLayer.WriteAsync(pointToWrite, Configuration.dbname);
        }
   
        public static void Add_SpacesNotResponding(string item)
        {
            SpacesNotResponding?.Add(item);
        }

        private static void PrintList_SpacesNotResponding() // TODO: try catch
        {

            string m = string.Empty;
            //if(SpacesNotResponding.Count == 0)
            //{
            //    m = $"[{DateTime.Now.ToString("yy-MM-dd HH:mm:ss")}]\r\n\tSpacesNotResponding.Count == 0 (??!!) ";
            //    Console.WriteLine(m);
            //    return;
            //}

            m = $"[{DateTime.Now.ToString("yy-MM-dd HH:mm:ss")}] SpacesNotResponding List: ";
            Console.WriteLine(m);
            Debug.WriteLine(m);

            for (int i = 0; i < SpacesNotResponding.Count; i++)
            {
                m = $"\t\t\t" + SpacesNotResponding[i];
                Console.WriteLine(m);
                Debug.WriteLine(m);
            }
        }

    }

}
