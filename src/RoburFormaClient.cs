using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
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
        public string Message { get; set; }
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
        public const int DefaultSyncDays = 7;

        private readonly HttpClient _http;
        private string _session;

        public RoburFormaClient() : this(CreateDefaultHandler())
        {
        }

        public RoburFormaClient(HttpMessageHandler handler)
        {
            _http = new HttpClient(handler);
            _http.Timeout = TimeSpan.FromSeconds(60);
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
                return new UploadResult { Success = false, Message = res.Error };
            if (!res.Ok)
                return new UploadResult { Success = false, Message = res.Detail("Uppladdningen misslyckades") };
            return new UploadResult
            {
                Success = true,
                Days = ToInt(res.Field("days")),
                Skipped = ToInt(res.Field("skipped")),
                Message = "Uppladdning klar.",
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
        /// Loggar in, laddar upp de senaste dagarnas dygnsvärden från haale_data.json och loggar ut.
        /// askMfaCode anropas om kontot har tvåfaktor; null/tom kod avbryter.
        /// </summary>
        public RoburFormaSyncResult SyncToCloud(RoburFormaCredentials creds, string dataJsonPath,
            Action<string> log, Func<string> askMfaCode)
        {
            if (log == null)
                log = delegate { };

            if (creds == null || string.IsNullOrWhiteSpace(creds.Email) || string.IsNullOrWhiteSpace(creds.Password))
                return Fail("Inloggningsuppgifter för app.roburformaai.app saknas.");

            if (string.IsNullOrEmpty(dataJsonPath) || !File.Exists(dataJsonPath))
                return Fail("Ingen lokal haale_data.json hittades – synka ringen först.");

            List<RingDay> days;
            SyncDatabase db;
            try
            {
                var ser = new JavaScriptSerializer { MaxJsonLength = 50 * 1024 * 1024 };
                db = ser.Deserialize<SyncDatabase>(File.ReadAllText(dataJsonPath, Encoding.UTF8));
                days = HaaleDailyAggregator.Aggregate(db, DefaultSyncDays, DateTime.Today);
            }
            catch (Exception ex)
            {
                return Fail("Kunde inte läsa haale_data.json: " + ex.Message);
            }
            if (days.Count == 0)
                return Fail("Inga ringvärden från de senaste " + DefaultSyncDays + " dagarna att ladda upp.");

            string baseUrl = string.IsNullOrWhiteSpace(creds.BaseUrl) ? DefaultBaseUrl : creds.BaseUrl.Trim();
            log("Loggar in på " + baseUrl + " som " + creds.Email.Trim() + "...");
            LoginResult login = Login(baseUrl, creds.Email, creds.Password);
            if (login.Status == LoginStatus.MfaRequired)
            {
                string code = askMfaCode != null ? askMfaCode() : null;
                if (string.IsNullOrWhiteSpace(code))
                    return Fail("Inloggningen avbröts: tvåfaktorskod krävs.");
                login = VerifyMfa(baseUrl, login.ChallengeId, code);
            }
            if (login.Status != LoginStatus.Success)
                return Fail("Inloggningen misslyckades: " + login.Message);
            log("Inloggad. Laddar upp " + days.Count + " dagar med ringdata...");

            try
            {
                UploadResult upload = UploadDays(baseUrl, HaaleDailyAggregator.ToJson(days, db.Device));
                if (!upload.Success)
                    return Fail("Uppladdningen misslyckades: " + upload.Message);
                string msg = "Molnsynk klar: " + upload.Days + " dagar sparade i RoburformaAI";
                if (upload.Skipped > 0)
                    msg += " (" + upload.Skipped + " dagar hoppades över)";
                return new RoburFormaSyncResult { Success = true, IsPlaceholder = false, Message = msg + "." };
            }
            finally
            {
                Logout(baseUrl);
                log("Utloggad från " + baseUrl + ".");
            }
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
