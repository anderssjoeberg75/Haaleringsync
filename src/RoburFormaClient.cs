using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace HaaleSync.Gui
{
    public class RoburFormaCredentials
    {
        public string BaseUrl { get; set; }
        public string Email { get; set; }
        public string Password { get; set; }
        public bool RememberMe { get; set; }

        public RoburFormaCredentials()
        {
            BaseUrl = "https://app.roburformaai.app";
            Email = "";
            Password = "";
            RememberMe = true;
        }
    }

    public class RoburFormaSyncResult
    {
        public bool Success { get; set; }
        public bool IsPlaceholder { get; set; }
        public string Message { get; set; }
    }

    /// <summary>
    /// Sparar inloggningsuppgifter krypterat lokalt med Windows DPAPI (knutet till aktuell Windows-användare).
    /// </summary>
    public static class CredentialStore
    {
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("HaaleSync.RoburFormaAI.v1");

        public static string GetStorePath(string baseDir)
        {
            return Path.Combine(baseDir, "roburforma_credentials.dat");
        }

        public static RoburFormaCredentials Load(string baseDir)
        {
            string ignored;
            return Load(baseDir, out ignored);
        }

        /// <summary>
        /// Läser sparade uppgifter. <paramref name="error"/> får en förklaring om filen finns
        /// men inte kan dekrypteras (t.ex. efter profilflytt eller användarbyte).
        /// </summary>
        public static RoburFormaCredentials Load(string baseDir, out string error)
        {
            error = null;
            string path = GetStorePath(baseDir);
            if (!File.Exists(path))
                return new RoburFormaCredentials();

            try
            {
                byte[] encrypted = File.ReadAllBytes(path);
                byte[] plain = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
                string json = Encoding.UTF8.GetString(plain);
                var ser = new JavaScriptSerializer();
                var creds = ser.Deserialize<RoburFormaCredentials>(json);
                if (creds == null)
                    return new RoburFormaCredentials();
                if (string.IsNullOrEmpty(creds.BaseUrl))
                    creds.BaseUrl = "https://app.roburformaai.app";
                return creds;
            }
            catch
            {
                error = "Kunde inte läsa sparad inloggning. Den kan ha skapats av en annan Windows-användare eller flyttats hit. Ange uppgifterna igen och spara.";
                return new RoburFormaCredentials();
            }
        }

        public static void Save(string baseDir, RoburFormaCredentials creds)
        {
            string path = GetStorePath(baseDir);
            var ser = new JavaScriptSerializer();
            string json = ser.Serialize(creds);
            byte[] plain = Encoding.UTF8.GetBytes(json);
            byte[] encrypted = ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(path, encrypted);
        }

        public static void Delete(string baseDir)
        {
            string path = GetStorePath(baseDir);
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    public enum LoginStatus
    {
        Success,
        MfaRequired,
        Failed
    }

    public class LoginResult
    {
        public LoginStatus Status { get; set; }
        public string ChallengeId { get; set; }
        public string Message { get; set; }
    }

    public class UploadResult
    {
        public bool Success { get; set; }
        public int Days { get; set; }
        public int Skipped { get; set; }
        public int Conflicts { get; set; }
        public int StatusCode { get; set; }
        public string Message { get; set; }
        public string ResponseBody { get; set; }
    }

    /// <summary>
    /// Klient mot RoburformaAI (https://app.roburformaai.app, projektet Healthchat).
    ///
    /// Flöde: POST /api/auth/login (e-post + lösenord, ev. tvåfaktor via /api/auth/mfa/verify)
    /// ger sessionskakan healthchat_session. Ringens dygnsvärden skickas sedan till
    /// POST /api/datasources/haale_ring/ingest, där servern skriver dem i samma tabeller och på
    /// samma sätt som Garmin-datakällan. Till sist loggas sessionen ut (POST /api/auth/logout).
    /// Origin-huvudet sätts till serverns adress eftersom servern kräver det (CSRF-skydd) för
    /// alla POST-anrop med sessionskaka.
    /// </summary>
    public class RoburFormaClient : IDisposable
    {
        public const string DefaultBaseUrl = "https://app.roburformaai.app";
        public const string SessionCookieName = "healthchat_session";
        public const string LoginPath = "/api/auth/login";
        public const string MfaVerifyPath = "/api/auth/mfa/verify";
        public const string LogoutPath = "/api/auth/logout";
        public const string IngestPath = "/api/datasources/haale_ring/ingest";
        /// <summary>Senaste tre dagarna plus dagens hittills skickas om vid en vanlig synk.</summary>
        public const int DefaultSyncDays = 4;
        /// <summary>All historik som finns i haale_data.json (API:t tillåter max 400 dagar).</summary>
        public const int AllHistoryDays = MaxHistoryDays;
        public const int MaxDaysPerRequest = 31;
        public const int MaxBytesPerRequest = 256 * 1024;
        public const int MaxHistoryDays = 400;

        private static readonly TimeSpan[] RetryDelays =
        {
            TimeSpan.FromSeconds(30),
            TimeSpan.FromMinutes(2),
            TimeSpan.FromMinutes(10),
        };

        private readonly HttpClient _http;
        private readonly Action<TimeSpan> _delay;
        private string _session;

        public RoburFormaClient() : this(CreateDefaultHandler())
        {
        }

        public RoburFormaClient(HttpMessageHandler handler) : this(handler, Thread.Sleep)
        {
        }

        public RoburFormaClient(HttpMessageHandler handler, Action<TimeSpan> delay)
        {
            _http = new HttpClient(handler);
            _http.Timeout = TimeSpan.FromSeconds(60);
            _delay = delay ?? Thread.Sleep;
        }

        private static HttpMessageHandler CreateDefaultHandler()
        {
            // .NET Framework 4.x använder inte TLS 1.2 som standard - servern kräver det.
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch (NotSupportedException) { }
            // Sessionskakan hanteras själv (se ReadSessionCookie), så att den alltid skickas.
            return new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false };
        }

        public bool IsSignedIn
        {
            get { return !string.IsNullOrEmpty(_session); }
        }

        public void Dispose()
        {
            _http.Dispose();
        }

        // --- Inloggning ------------------------------------------------------------------------

        public LoginResult Login(string baseUrl, string email, string password)
        {
            string body = "{\"email\":" + HaaleDailyAggregator.Str((email ?? "").Trim())
                + ",\"password\":" + HaaleDailyAggregator.Str(password ?? "") + "}";
            return SignInStep(baseUrl, LoginPath, body);
        }

        public LoginResult VerifyMfa(string baseUrl, string challengeId, string code)
        {
            string body = "{\"mfa_challenge_id\":" + HaaleDailyAggregator.Str(challengeId ?? "")
                + ",\"code\":" + HaaleDailyAggregator.Str((code ?? "").Trim()) + "}";
            return SignInStep(baseUrl, MfaVerifyPath, body);
        }

        private LoginResult SignInStep(string baseUrl, string path, string body)
        {
            _session = null;
            ApiResponse res = Post(baseUrl, path, body);
            if (res.Error != null)
                return new LoginResult { Status = LoginStatus.Failed, Message = res.Error };
            if (!res.Ok)
                return new LoginResult { Status = LoginStatus.Failed, Message = res.Detail("Inloggningen misslyckades") };

            string status = res.Field("status") as string;
            if (status == "mfa_required")
            {
                return new LoginResult
                {
                    Status = LoginStatus.MfaRequired,
                    ChallengeId = res.Field("mfa_challenge_id") as string,
                    Message = "Tvåfaktorskod krävs.",
                };
            }
            if (string.IsNullOrEmpty(res.SessionCookie))
            {
                return new LoginResult
                {
                    Status = LoginStatus.Failed,
                    Message = "Servern svarade utan inloggningssession (" + res.StatusCode + ").",
                };
            }
            _session = res.SessionCookie;
            return new LoginResult { Status = LoginStatus.Success, Message = "Inloggad." };
        }

        // --- Uppladdning och utloggning ---------------------------------------------------------

        public UploadResult UploadDays(string baseUrl, string json)
        {
            if (!IsSignedIn)
                return new UploadResult { Success = false, Message = "Inte inloggad." };
            ApiResponse res = Post(baseUrl, IngestPath, json);
            if (res.Error != null)
                return new UploadResult { Success = false, Message = res.Error, StatusCode = res.StatusCode, ResponseBody = res.Text };
            if (!res.Ok)
                return new UploadResult
                {
                    Success = false,
                    StatusCode = res.StatusCode,
                    Message = res.Detail("Uppladdningen misslyckades"),
                    ResponseBody = res.Text,
                };
            return new UploadResult
            {
                Success = true,
                StatusCode = res.StatusCode,
                Days = ToInt(res.Field("days")),
                Skipped = ToInt(res.Field("skipped")),
                Conflicts = ToInt(res.Field("conflicts")),
                Message = "Uppladdning klar.",
                ResponseBody = res.Text,
            };
        }

        public void Logout(string baseUrl)
        {
            if (!IsSignedIn)
                return;
            try
            {
                Post(baseUrl, LogoutPath, "{}");
            }
            finally
            {
                _session = null;
            }
        }

        // --- Hela molnsynken ---------------------------------------------------------------------

        /// <summary>
        /// Loggar in, laddar upp dygnsvärdena från haale_data.json (senaste 3 dagarna plus idag
        /// som standard) i batchar om högst 31 dagar och loggar ut.
        /// askMfaCode anropas om kontot har tvåfaktor; null/tom kod avbryter.
        /// </summary>
        public RoburFormaSyncResult SyncToCloud(RoburFormaCredentials creds, string dataJsonPath,
            Action<string> log, Func<string> askMfaCode, int days = DefaultSyncDays)
        {
            if (log == null)
                log = delegate { };

            if (creds == null || string.IsNullOrWhiteSpace(creds.Email) || string.IsNullOrWhiteSpace(creds.Password))
                return Fail("Inloggningsuppgifter för app.roburformaai.app saknas.");

            if (string.IsNullOrEmpty(dataJsonPath) || !File.Exists(dataJsonPath))
                return Fail("Ingen lokal haale_data.json hittades – synka ringen först.");

            int requestedDays = Math.Max(1, Math.Min(days, MaxHistoryDays));
            List<RingDay> ringDays;
            SyncDatabase db;
            try
            {
                var ser = new JavaScriptSerializer { MaxJsonLength = 50 * 1024 * 1024 };
                db = ser.Deserialize<SyncDatabase>(File.ReadAllText(dataJsonPath, Encoding.UTF8));
                ringDays = HaaleDailyAggregator.Aggregate(db, requestedDays, DateTime.Today, log);
            }
            catch (Exception ex)
            {
                return Fail("Kunde inte läsa haale_data.json: " + ex.Message);
            }
            if (ringDays.Count == 0)
                return Fail("Inga ringvärden från de senaste " + requestedDays + " dagarna att ladda upp.");

            string baseUrl = string.IsNullOrWhiteSpace(creds.BaseUrl) ? DefaultBaseUrl : creds.BaseUrl.Trim();
            log("Loggar in på " + baseUrl + " som " + creds.Email.Trim() + "...");
            LoginResult login = SignIn(baseUrl, creds, askMfaCode);
            if (login.Status != LoginStatus.Success)
                return Fail("Inloggningen misslyckades: " + login.Message);
            log("Inloggad. Laddar upp " + ringDays.Count + " dagar med ringdata...");

            try
            {
                int totalDays = 0;
                int totalSkipped = 0;
                int totalConflicts = 0;

                foreach (var batch in BatchDays(ringDays, MaxDaysPerRequest))
                {
                    log("Skickar " + batch.Count + " dagar (" + batch[0].Date + " till "
                        + batch[batch.Count - 1].Date + ")...");
                    UploadResult upload = UploadBatch(baseUrl, batch, db.Device, db.Battery, db.LastSyncedAt, creds, askMfaCode, log, true);
                    if (!upload.Success)
                        return Fail("Uppladdningen misslyckades: " + upload.Message);

                    log("  Servern: " + upload.Days + " dagar sparade, " + upload.Skipped
                        + " överhoppade, " + upload.Conflicts + " konflikter.");
                    totalDays += upload.Days;
                    totalSkipped += upload.Skipped;
                    totalConflicts += upload.Conflicts;
                }

                string msg = "Molnsynk klar: " + totalDays + " dagar sparade i RoburformaAI";
                if (totalSkipped > 0)
                    msg += " (" + totalSkipped + " dagar hoppades över)";
                msg += ".";
                if (totalConflicts > 0)
                    msg += " " + totalConflicts + " värden skiljer sig från Garmin. Välj vilken enhet som ska gälla i RoburformaAI under Datakällor.";
                return new RoburFormaSyncResult { Success = true, IsPlaceholder = false, Message = msg };
            }
            finally
            {
                Logout(baseUrl);
                log("Utloggad från " + baseUrl + ".");
            }
        }

        private LoginResult SignIn(string baseUrl, RoburFormaCredentials creds, Func<string> askMfaCode)
        {
            LoginResult login = Login(baseUrl, creds.Email, creds.Password);
            if (login.Status == LoginStatus.MfaRequired)
            {
                string code = askMfaCode != null ? askMfaCode() : null;
                if (string.IsNullOrWhiteSpace(code))
                    return new LoginResult { Status = LoginStatus.Failed, Message = "Tvåfaktorskod krävs." };
                login = VerifyMfa(baseUrl, login.ChallengeId, code);
            }
            return login;
        }

        /// <summary>Delar upp dagarna i anrop om högst maxDays dagar (API:t tillåter 31).</summary>
        internal static List<List<RingDay>> BatchDays(List<RingDay> days, int maxDays)
        {
            var batches = new List<List<RingDay>>();
            if (days == null || maxDays <= 0)
                return batches;

            for (int i = 0; i < days.Count; i += maxDays)
                batches.Add(days.GetRange(i, Math.Min(maxDays, days.Count - i)));
            return batches;
        }

        /// <summary>
        /// Skickar en batch. Hanterar 401 (logga in igen och skicka om), 413 (dela upp),
        /// 429/5xx (vänta och försök igen) samt för stora JSON-payloads.
        /// </summary>
        private UploadResult UploadBatch(string baseUrl, List<RingDay> batch, DeviceInfoData device,
            BatteryData battery, string lastSyncedAt,
            RoburFormaCredentials creds, Func<string> askMfaCode, Action<string> log, bool canRelogin)
        {
            string json = HaaleDailyAggregator.ToJson(batch, device, battery, lastSyncedAt);
            if (batch.Count > 1 && Encoding.UTF8.GetByteCount(json) > MaxBytesPerRequest)
                return UploadSplit(baseUrl, batch, device, battery, lastSyncedAt, creds, askMfaCode, log, canRelogin);

            int attempt = 0;
            while (true)
            {
                UploadResult upload = UploadDays(baseUrl, json);
                if (upload.Success)
                    return upload;

                if (upload.StatusCode == 401 && canRelogin)
                {
                    LoginResult login = SignIn(baseUrl, creds, askMfaCode);
                    if (login.Status != LoginStatus.Success)
                        return upload;
                    canRelogin = false;
                    attempt = 0;
                    log("Sessionen har gått ut, loggar in igen och skickar om...");
                    continue;
                }

                if (upload.StatusCode == 413 && batch.Count > 1)
                    return UploadSplit(baseUrl, batch, device, battery, lastSyncedAt, creds, askMfaCode, log, canRelogin);

                if (IsRetryable(upload.StatusCode) && attempt < RetryDelays.Length)
                {
                    log("Servern svarade " + upload.StatusCode + DescribeResponse(upload.ResponseBody)
                        + ", försöker igen...");
                    _delay(RetryDelays[attempt]);
                    attempt++;
                    continue;
                }

                return upload;
            }
        }

        private UploadResult UploadSplit(string baseUrl, List<RingDay> batch, DeviceInfoData device,
            BatteryData battery, string lastSyncedAt,
            RoburFormaCredentials creds, Func<string> askMfaCode, Action<string> log, bool canRelogin)
        {
            int mid = batch.Count / 2;
            UploadResult first = UploadBatch(baseUrl, batch.GetRange(0, mid), device, battery, lastSyncedAt, creds, askMfaCode, log, canRelogin);
            if (!first.Success)
                return first;

            UploadResult second = UploadBatch(baseUrl, batch.GetRange(mid, batch.Count - mid), device, battery, lastSyncedAt, creds, askMfaCode, log, canRelogin);
            if (!second.Success)
                return second;

            return new UploadResult
            {
                Success = true,
                Days = first.Days + second.Days,
                Skipped = first.Skipped + second.Skipped,
                Conflicts = first.Conflicts + second.Conflicts,
                StatusCode = second.StatusCode,
                Message = "Uppladdning klar.",
            };
        }

        private static bool IsRetryable(int statusCode)
        {
            return statusCode == 429 || (statusCode >= 500 && statusCode <= 599);
        }

        /// <summary>Kortar serverns svarsbody så att felorsaken syns i loggen utan att spamma den.</summary>
        private static string DescribeResponse(string body)
        {
            if (string.IsNullOrEmpty(body))
                return "";

            string flat = body.Replace("\r", " ").Replace("\n", " ").Trim();
            if (flat.Length > 400)
                flat = flat.Substring(0, 400) + "…";
            return ": " + flat;
        }

        private static RoburFormaSyncResult Fail(string message)
        {
            return new RoburFormaSyncResult { Success = false, IsPlaceholder = false, Message = message };
        }

        // --- HTTP ---------------------------------------------------------------------------------

        private class ApiResponse
        {
            public bool Ok;
            public int StatusCode;
            public string Error;
            public string SessionCookie;
            public string Text;
            public Dictionary<string, object> Json;

            public object Field(string name)
            {
                object value;
                return Json != null && Json.TryGetValue(name, out value) ? value : null;
            }

            public string Detail(string fallback)
            {
                string detail = Field("detail") as string ?? Field("message") as string;
                if (!string.IsNullOrEmpty(detail))
                    return detail;
                return fallback + " (HTTP " + StatusCode + ").";
            }
        }

        private ApiResponse Post(string baseUrl, string path, string json)
        {
            string root = (baseUrl ?? DefaultBaseUrl).Trim().TrimEnd('/');
            var request = new HttpRequestMessage(HttpMethod.Post, root + path);
            request.Content = new StringContent(json ?? "{}", Encoding.UTF8, "application/json");
            request.Headers.TryAddWithoutValidation("Origin", root);
            request.Headers.TryAddWithoutValidation("Accept", "application/json");
            request.Headers.TryAddWithoutValidation("User-Agent", "HaaleSync/1.0");
            if (IsSignedIn)
                request.Headers.TryAddWithoutValidation("Cookie", SessionCookieName + "=" + _session);

            HttpResponseMessage response;
            string text;
            try
            {
                response = _http.SendAsync(request).Result;
                text = response.Content == null ? "" : response.Content.ReadAsStringAsync().Result;
            }
            catch (Exception ex)
            {
                Exception inner = ex is AggregateException && ex.InnerException != null ? ex.InnerException : ex;
                return new ApiResponse { Error = "Kunde inte nå " + root + ": " + inner.Message };
            }

            var result = new ApiResponse
            {
                Ok = response.IsSuccessStatusCode,
                StatusCode = (int)response.StatusCode,
                SessionCookie = ReadSessionCookie(response),
                Text = text,
            };
            try
            {
                result.Json = new JavaScriptSerializer().DeserializeObject(text) as Dictionary<string, object>;
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            return result;
        }

        private static string ReadSessionCookie(HttpResponseMessage response)
        {
            IEnumerable<string> values;
            if (!response.Headers.TryGetValues("Set-Cookie", out values))
                return null;
            string prefix = SessionCookieName + "=";
            foreach (string header in values)
            {
                foreach (string part in header.Split(';', ','))
                {
                    string p = part.Trim();
                    if (p.StartsWith(prefix, StringComparison.Ordinal) && p.Length > prefix.Length)
                        return p.Substring(prefix.Length);
                }
            }
            return null;
        }

        private static int ToInt(object value)
        {
            try
            {
                return value == null ? 0 : Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture);
            }
            catch (FormatException) { return 0; }
            catch (InvalidCastException) { return 0; }
        }
    }
}
