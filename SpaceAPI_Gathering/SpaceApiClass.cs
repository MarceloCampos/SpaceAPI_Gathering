using Newtonsoft.Json;
using System.Diagnostics;
using System.Net.Security;
using System.Text.Json.Serialization;


namespace SpaceAPI_Gathering
{
    public class SpaceApiClass
    {
        static List<SpaceApiDirectory> SpaceDirectory;
        static List<SpaceData> spaces;
        public static Queue<SpaceData> spacesQueue;


        public static bool AllSpacesQueryComplete = false;
        public static bool DirectoryQueryComplete = false;     // sinaliza que capturou diretório de Spaces

        static HttpClient httpClient2;// = new HttpClient();
        static int spacesConnectMaxErrorsExced = 0;

        #region SpaceApiDirectory
        private class SpaceApiDirectory
        {
            public bool IsResponding { get; set; }
            public bool QueryComplete { get; set; }
            public string Name { get; set; }
            public string Url { get; set; }
            public int ConnectErrors { get; set; }
        }
        #endregion

        #region SpaceData
        public class SpaceData
        {
            [JsonPropertyName("space")]
            public int? IsActualized { get; set; }

            [JsonPropertyName("api_compatibility")]
            public List<string>? ApiCompatibility { get; set; }

            [JsonPropertyName("space")]
            public string? Space { get; set; }

            [JsonPropertyName("logo")]
            public string? Logo { get; set; }

            [JsonPropertyName("url")]
            public string? Url { get; set; }

            [JsonPropertyName("location")]
            public Location? Location { get; set; }

            [JsonPropertyName("contact")]
            public Contact? Contact { get; set; }

            [JsonPropertyName("state")]
            public State? State { get; set; }

            [JsonPropertyName("projects")]
            public List<string>? Projects { get; set; }

            [JsonPropertyName("sensors")]
            public Sensors? Sensors { get; set; }
        }

        public class Location
        {
            [JsonPropertyName("address")]
            public string? Address { get; set; }

            [JsonPropertyName("lat")]
            public double Lat { get; set; }

            [JsonPropertyName("lon")]
            public double Lon { get; set; }
        }

        public class Contact
        {
            [JsonPropertyName("email")]
            public string? Email { get; set; }

            [JsonPropertyName("irc")]
            public string? Irc { get; set; }

            [JsonPropertyName("twitter")]
            public string? Twitter { get; set; }
        }

        public class State
        {
            [JsonPropertyName("open")]
            public bool Open { get; set; }

            [JsonPropertyName("message")]
            public string? Message { get; set; }

            [JsonPropertyName("lastchange")]
            public long? LastChange { get; set; }

            [JsonPropertyName("icon")]
            public Icon? Icon { get; set; }
        }

        public class Icon
        {
            [JsonPropertyName("open")]
            public string? Open { get; set; }

            [JsonPropertyName("closed")]
            public string? Closed { get; set; }
        }

        public class Sensors
        {
            [JsonPropertyName("temperature")]
            public List<Temperature>? Temperature { get; set; }
        }

        public class Temperature
        {
            [JsonPropertyName("value")]
            public double? Value { get; set; }

            [JsonPropertyName("unit")]
            public string? Unit { get; set; }

            [JsonPropertyName("location")]
            public string? Location { get; set; }
        }
        #endregion

        public static void Init()
        {
            try
            {
                spaces = new List<SpaceData>();
                spacesQueue = new Queue<SpaceData>();

                var socketsHandler = new SocketsHttpHandler
                {
                    ConnectCallback = async (context, ct) =>
                    {
                        var socket = new System.Net.Sockets.Socket(
                            System.Net.Sockets.AddressFamily.InterNetwork,  // Importante: Força IPv4
                            System.Net.Sockets.SocketType.Stream,           // senão dá erro somente em alguns sites devido IPV6...
                            System.Net.Sockets.ProtocolType.Tcp);           // ... Sad but true
                        try
                        {
                            await socket.ConnectAsync(context.DnsEndPoint.Host, context.DnsEndPoint.Port, ct);
                            return new System.Net.Sockets.NetworkStream(socket, ownsSocket: true);
                        }
                        catch (Exception ex)
                        {
                            string msg = $"[{DateTime.Now.ToString("yy-MM-dd HH:mm:ss")}] ERRO ConnectCallback: " + ex.Message + ", url: " + context?.DnsEndPoint?.Host?.ToString() + ":" + context?.DnsEndPoint?.Port.ToString();

                            // Program.Add_SpacesNotResponding(context?.DnsEndPoint?.Host?.ToString() + ":" + context?.DnsEndPoint?.Port.ToString());  // add on list of "non responding guys"
                            Debug.WriteLine(msg);

                            // Console.WriteLine(msg);

                            return null;
                        }

                    }

                };

                httpClient2 = new HttpClient(socketsHandler);
                httpClient2.Timeout = TimeSpan.FromSeconds(Configuration.connectTimeout);

                httpClient2.DefaultRequestHeaders.UserAgent.ParseAdd("\"Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:135.0) Gecko/20100101 Firefox/135.0\""
                    /*"Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36"*/);


            }
            catch (Exception ex)
            {

            }

        }

        public static SpaceData GetSpaceData(int index)
        {
            if (spaces.Count <= index || spaces.Count == 0 || spaces == null)
                return null;    // ohhh no rsrs

            return spaces[index];
        }

        public static int GetSpaceDataCount()
        {
            if (spaces == null)
                return -1;    // ohhh no rsrs

            return spaces.Count;
        }

        public static void SpaceDataClear()
        {
            if (spaces != null)
                spaces.Clear();
        }

        public static int GetDirectoryCount()
        {
            if (SpaceDirectory == null)
                return -1;    // ohhh no rsrs

            return SpaceDirectory.Count;
        }

        public static async Task GetSpacesDirectoryAsync()  // TODO: Error Try Catch
        {
            DirectoryQueryComplete = false;

            SpaceDirectory?.Clear();

            // HttpClient spaceApiDirectory = new() { BaseAddress = new Uri(SpaceAPI_Gathering.Configuration.spaceApiDirectoryUrl), };
            if(httpClient2.BaseAddress == null)
                httpClient2.BaseAddress = new Uri(SpaceAPI_Gathering.Configuration.spaceApiDirectoryUrl);

            SpaceDirectory = await GetAsync(/*spaceApiDirectory*/ httpClient2, "/");

            DirectoryQueryComplete = true;

            string msg = $"[{DateTime.Now.ToString("yy-MM-dd HH:mm:ss")}] Spaces DirectoryQueryComplete, Qtd Spaces: " + SpaceDirectory.Count.ToString();
            Debug.WriteLine(msg);
            Console.WriteLine(msg);
        }

        public static async Task GetAllSpacesDataAsync(int directoryItemQty) //int directoryItemQty = 12; // SpaceDirectory.Count;
        {
            int count = 0;
            int queryBlockSize = SpaceAPI_Gathering.Configuration.spaceApiDirectoryqueryBlockSize;
            int queryBlockInit = 0;
            int spacesRespondingOK = 0;
            spacesConnectMaxErrorsExced = 0;

            AllSpacesQueryComplete = false;

            if(queryBlockSize > directoryItemQty)
                queryBlockSize = directoryItemQty;

            for (queryBlockInit = 0; queryBlockInit < directoryItemQty; queryBlockInit += queryBlockSize)
            {
                int queryBlocklast = queryBlockInit + queryBlockSize;

                if (queryBlocklast > directoryItemQty)   // último block ? se valor menor não deixa ultrapassar
                    queryBlocklast = directoryItemQty;

                for (int i = queryBlockInit; i < queryBlocklast; i++)
                {
                    Uri uri = new Uri(SpaceDirectory[i].Url);
                    GetSpaceAsync(uri, "", count++);
                }

                DirectoryQueryComplete = false;

                while (!DirectoryQueryComplete)
                {
                    for (int i = queryBlockInit; i < queryBlocklast; i++)
                    {
                        Thread.Sleep(5);
                        if (!SpaceDirectory[i].QueryComplete)
                            i = 0;
                    }

                    DirectoryQueryComplete = true;
                    string m = $"[{DateTime.Now.ToString("yy-MM-dd HH:mm:ss")}] SpacesQueryComplete, Directory Block {queryBlockInit}-{queryBlocklast - 1} ";
                    Debug.WriteLine(m);
                    Console.WriteLine(m);
                }

            }

            for (int i = 0; i < directoryItemQty; i++)  // aguarda todos responderem assincronamente
            {
                Thread.Sleep(1);
                if (!SpaceDirectory[i].QueryComplete)
                    i = 0;
            }

            for (int i = 0; i < directoryItemQty; i++)
            {
                if (SpaceDirectory[i].IsResponding)
                    spacesRespondingOK++;
            }

            string msg = $"[{DateTime.Now.ToString("yy-MM-dd HH:mm:ss")}] All SpacesQueryComplete, Total in Directory: {directoryItemQty}, Responding OK: {spacesRespondingOK}, Ignorados (MaxErrorsExced): {spacesConnectMaxErrorsExced} ";
            Debug.WriteLine(msg);
            Console.WriteLine(msg);

            AllSpacesQueryComplete = true;
        }

        static async Task GetSpaceAsync(Uri uriBase, string path, int directoryIndex)
        {
            string uri = uriBase.ToString() + path;
            string msg = $"[{DateTime.Now.ToString("yy-MM-dd HH:mm:ss")}] GET Space[{directoryIndex}]: " + uri;

            try
            {
                // PROTO
                if (SpaceDirectory[directoryIndex].ConnectErrors >= Configuration.connectMaxErrors)
                {
                    spacesConnectMaxErrorsExced++;
                    SpaceDirectory[directoryIndex].QueryComplete = true;
                    SpaceDirectory[directoryIndex].IsResponding = false;

                    Debug.WriteLine(msg + $" Ignored: ConnectErrors = {SpaceDirectory[directoryIndex].ConnectErrors}");

                    return;
                }

                var data = await httpClient2.GetStringAsync(uri);

                if (data == null)
                {
                    bool istoBreak = true;
                }

                if (String.IsNullOrEmpty(data))
                {
                    Debug.WriteLine(msg + " IsNullOrEmpty !");
                }
                else
                {
                    // spaces.Add(JsonConvert.DeserializeObject<SpaceData>(data));
                    spacesQueue.Enqueue(JsonConvert.DeserializeObject<SpaceData>(data));
                    SpaceDirectory[directoryIndex].IsResponding = true;
                    SpaceDirectory[directoryIndex].ConnectErrors = 0;

                    Debug.WriteLine(msg + " OK ");
                }

            }
            catch (Exception ex)
            {
                string errMsg = string.Empty;

                switch (ex.HResult)
                {
                    case -2146233029:
                        errMsg = ": Timeout";
                        break;

                    case -2146233088:
                        errMsg = ": 404 - Not Found";
                        break;

                    default:
                        errMsg = ": " + ex?.InnerException?.ToString();
                        bool isToBreak = true;
                        break;
                }

                SpaceDirectory[directoryIndex].ConnectErrors++;
                SpaceDirectory[directoryIndex].IsResponding = false;

                Program.Add_SpacesNotResponding(uri + ";" + SpaceDirectory[directoryIndex].ConnectErrors);

                Debug.WriteLine(msg + " | ERRO" + errMsg);
            }

            SpaceDirectory[directoryIndex].QueryComplete = true;
        }

        static async Task<List<SpaceApiDirectory>> GetAsync(HttpClient httpClient, string path)
        {
            using HttpResponseMessage response = await httpClient.GetAsync(path);

            var jsonResponse = await response.Content.ReadAsStringAsync();

            for (int i = 0; i < jsonResponse.Length; i++)  // remove eventuais "," que possa ter no txt sem ser o separador
            {
                string s = jsonResponse.Substring(i, 1);
                if (s == "," && jsonResponse.Substring(i + 1, 1) != "\n")
                    jsonResponse = jsonResponse.Remove(i, 1);
            }

            jsonResponse = jsonResponse.Replace(": ", ",\r\n \"Url\": ");
            jsonResponse = jsonResponse.Replace(",\n", "\r\n},\r\n{\r\n \"Name\":");

            jsonResponse = "[\r\n" + jsonResponse + "]";

            jsonResponse = jsonResponse.Replace("[\r\n{\n  \"", "[\r\n{\n \"Name\": \"");

            List<SpaceApiDirectory> spaceApiDirectory = JsonConvert.DeserializeObject<List<SpaceApiDirectory>>(jsonResponse);
            // ou Array: SpaceApiDirectory[] spaceApiDirectory = JsonConvert.DeserializeObject<SpaceApiDirectory[]>(jsonResponse);

            Debug.Print(jsonResponse);

            return spaceApiDirectory;
        }


    }


}
