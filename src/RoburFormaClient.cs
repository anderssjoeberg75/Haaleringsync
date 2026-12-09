using System;
using System.IO;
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

    /// <summary>
    /// Förberedd klient för kommande synkronisering mot https://app.roburformaai.app.
    /// Bakomvarande API-anrop (inloggning och uppladdning av ringdata) byggs här i nästa steg.
    /// </summary>
    public class RoburFormaClient
    {
        public const string DefaultBaseUrl = "https://app.roburformaai.app";

        public RoburFormaSyncResult SyncToCloud(RoburFormaCredentials creds, string dataJsonPath, Action<string> log)
        {
            if (creds == null || string.IsNullOrWhiteSpace(creds.Email) || string.IsNullOrWhiteSpace(creds.Password))
            {
                return new RoburFormaSyncResult
                {
                    Success = false,
                    IsPlaceholder = true,
                    Message = "Inloggningsuppgifter för app.roburformaai.app saknas."
                };
            }

            string targetUrl = string.IsNullOrWhiteSpace(creds.BaseUrl) ? DefaultBaseUrl : creds.BaseUrl.Trim();
            if (log != null)
            {
                log("Förbereder uppladdning mot " + targetUrl + " för konto: " + creds.Email.Trim());
                if (File.Exists(dataJsonPath))
                {
                    var fi = new FileInfo(dataJsonPath);
                    log("Hittade lokal synkdata (" + fi.Name + ", " + fi.Length + " byte).");
                }
                else
                {
                    log("Ingen lokal haale_data.json hittades ännu.");
                }
                log("OBS: Backend-integrationen mot app.roburformaai.app är inte kopplad ännu (byggs i nästa steg).");
            }

            // TODO: Implementera autentisering och API-uppladdning mot app.roburformaai.app
            return new RoburFormaSyncResult
            {
                Success = true,
                IsPlaceholder = true,
                Message = "Redo för molnsynk mot " + targetUrl + " (backend byggs i nästa steg)."
            };
        }
    }
}
