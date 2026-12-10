using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using HaaleSync.Gui;

namespace HaaleSync.Tests
{
    /// <summary>Svarar på förinställda sökvägar och sparar varje anrop (ingen riktig nätverkstrafik).</summary>
    public class FakeHandler : HttpMessageHandler
    {
        public class Recorded
        {
            public string Method;
            public string Path;
            public string Body;
            public Dictionary<string, string> Headers = new Dictionary<string, string>();
        }

        private readonly Dictionary<string, Func<Recorded, HttpResponseMessage>> _routes =
            new Dictionary<string, Func<Recorded, HttpResponseMessage>>();
        public readonly List<Recorded> Requests = new List<Recorded>();

        public void On(string path, HttpStatusCode status, string json, string setCookie = null)
        {
            _routes[path] = delegate
            {
                var res = new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
                if (setCookie != null)
                    res.Headers.Add("Set-Cookie", setCookie);
                return res;
            };
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var rec = new Recorded { Method = request.Method.Method, Path = request.RequestUri.AbsolutePath };
            foreach (var h in request.Headers)
                rec.Headers[h.Key] = string.Join("; ", h.Value.ToArray());
            if (request.Content != null)
            {
                rec.Body = request.Content.ReadAsStringAsync().Result;
                foreach (var h in request.Content.Headers)
                    rec.Headers[h.Key] = string.Join("; ", h.Value.ToArray());
            }
            Requests.Add(rec);
            Func<Recorded, HttpResponseMessage> route;
            var response = _routes.TryGetValue(rec.Path, out route)
                ? route(rec)
                : new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{\"detail\":\"Not Found\"}") };
            var tcs = new TaskCompletionSource<HttpResponseMessage>();
            tcs.SetResult(response);
            return tcs.Task;
        }

        public Recorded Last(string path)
        {
            return Requests.Last(r => r.Path == path);
        }
    }

    public static class RoburFormaClientTests
    {
        const string Base = "https://app.example.test";
        const string SessionCookie = "healthchat_session=abc123; HttpOnly; Path=/; SameSite=lax; Secure";

        static FakeHandler SignedInServer()
        {
            var fake = new FakeHandler();
            fake.On("/api/auth/login", HttpStatusCode.OK, "{\"status\":\"success\",\"user_id\":1}", SessionCookie);
            fake.On("/api/datasources/haale_ring/ingest", HttpStatusCode.OK,
                "{\"status\":\"success\",\"days\":2,\"skipped\":0,\"written\":{}}");
            fake.On("/api/auth/logout", HttpStatusCode.OK, "{\"status\":\"success\"}");
            return fake;
        }

        static RoburFormaCredentials Creds()
        {
            return new RoburFormaCredentials { BaseUrl = Base, Email = " ring@example.com ", Password = "hemligt\"lösen" };
        }

        // --- Inloggning -----------------------------------------------------------------------

        [Test]
        public static void LoginPostsEmailAndPasswordAsJsonWithOrigin()
        {
            var fake = SignedInServer();
            var result = new RoburFormaClient(fake).Login(Base, Creds().Email, Creds().Password);
            Assert.Equal(LoginStatus.Success, result.Status);
            var req = fake.Last("/api/auth/login");
            Assert.Equal("POST", req.Method);
            Assert.Equal("{\"email\":\"ring@example.com\",\"password\":\"hemligt\\\"lösen\"}", req.Body);
            Assert.Equal(Base, req.Headers["Origin"], "Origin (serverns CSRF-kontroll)");
            Assert.Contains("application/json", req.Headers["Content-Type"]);
        }

        [Test]
        public static void LoginFailureShowsTheServersMessage()
        {
            var fake = new FakeHandler();
            fake.On("/api/auth/login", HttpStatusCode.Unauthorized, "{\"detail\":\"Fel e-postadress eller lösenord.\"}");
            var result = new RoburFormaClient(fake).Login(Base, "a@b.se", "x");
            Assert.Equal(LoginStatus.Failed, result.Status);
            Assert.Equal("Fel e-postadress eller lösenord.", result.Message);
        }

        [Test]
        public static void LoginRateLimitedSaysSo()
        {
            var fake = new FakeHandler();
            fake.On("/api/auth/login", (HttpStatusCode)429, "{\"detail\":\"För många inloggningsförsök. Vänta en minut och försök igen.\"}");
            var result = new RoburFormaClient(fake).Login(Base, "a@b.se", "x");
            Assert.Equal(LoginStatus.Failed, result.Status);
            Assert.Contains("För många", result.Message);
        }

        [Test]
        public static void LoginWithMfaReturnsTheChallenge()
        {
            var fake = new FakeHandler();
            fake.On("/api/auth/login", HttpStatusCode.OK, "{\"status\":\"mfa_required\",\"mfa_challenge_id\":\"ch-1\"}");
            var result = new RoburFormaClient(fake).Login(Base, "a@b.se", "x");
            Assert.Equal(LoginStatus.MfaRequired, result.Status);
            Assert.Equal("ch-1", result.ChallengeId);
        }

        [Test]
        public static void MfaVerifySendsChallengeAndCodeAndKeepsTheSession()
        {
            var fake = SignedInServer();
            fake.On("/api/auth/mfa/verify", HttpStatusCode.OK, "{\"status\":\"success\"}", SessionCookie);
            var client = new RoburFormaClient(fake);
            var result = client.VerifyMfa(Base, "ch-1", " 123456 ");
            Assert.Equal(LoginStatus.Success, result.Status);
            Assert.Equal("{\"mfa_challenge_id\":\"ch-1\",\"code\":\"123456\"}", fake.Last("/api/auth/mfa/verify").Body);
            Assert.True(client.IsSignedIn);
        }

        [Test]
        public static void SuccessWithoutSessionCookieIsAFailure()
        {
            var fake = new FakeHandler();
            fake.On("/api/auth/login", HttpStatusCode.OK, "{\"status\":\"success\"}");
            var client = new RoburFormaClient(fake);
            Assert.Equal(LoginStatus.Failed, client.Login(Base, "a@b.se", "x").Status);
            Assert.False(client.IsSignedIn);
        }

        // --- Uppladdning och utloggning --------------------------------------------------------

        [Test]
        public static void UploadSendsTheSessionCookieAndOrigin()
        {
            var fake = SignedInServer();
            var client = new RoburFormaClient(fake);
            client.Login(Base, "a@b.se", "x");
            var result = client.UploadDays(Base, "{\"days\":[]}");
            Assert.True(result.Success);
            Assert.Equal(2, result.Days);
            var req = fake.Last("/api/datasources/haale_ring/ingest");
            Assert.Equal("healthchat_session=abc123", req.Headers["Cookie"]);
            Assert.Equal(Base, req.Headers["Origin"]);
            Assert.Equal("{\"days\":[]}", req.Body);
        }

        [Test]
        public static void UploadErrorShowsTheServersMessage()
        {
            var fake = SignedInServer();
            fake.On("/api/datasources/haale_ring/ingest", HttpStatusCode.BadRequest, "{\"detail\":\"Högst 31 dagar per uppladdning.\"}");
            var client = new RoburFormaClient(fake);
            client.Login(Base, "a@b.se", "x");
            var result = client.UploadDays(Base, "{\"days\":[]}");
            Assert.False(result.Success);
            Assert.Contains("Högst 31 dagar", result.Message);
        }

        [Test]
        public static void LogoutSendsTheCookieAndForgetsIt()
        {
            var fake = SignedInServer();
            var client = new RoburFormaClient(fake);
            client.Login(Base, "a@b.se", "x");
            client.Logout(Base);
            Assert.Equal("healthchat_session=abc123", fake.Last("/api/auth/logout").Headers["Cookie"]);
            Assert.False(client.IsSignedIn);
        }

        [Test]
        public static void ANetworkErrorIsAFailureNotACrash()
        {
            var client = new RoburFormaClient(new ThrowingHandler());
            var result = client.Login(Base, "a@b.se", "x");
            Assert.Equal(LoginStatus.Failed, result.Status);
            Assert.Contains("Kunde inte nå", result.Message);
        }

        // --- Hela flödet: SyncToCloud ---------------------------------------------------------

        static string WriteDataFile()
        {
            var db = new SyncDatabase();
            string yesterday = DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd");
            db.HeartRate[yesterday + " 08:00"] = new MetricSample { Date = yesterday, Time = "08:00", Value = 61 };
            db.Steps[yesterday + " 08:00"] = new StepInterval { Date = yesterday, Time = "08:00", Steps = 4321 };
            string path = Path.Combine(Path.GetTempPath(), "haale_test_" + Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(path, new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(db));
            return path;
        }

        [Test]
        public static void SyncToCloudLogsInUploadsTheDaysAndLogsOut()
        {
            var fake = SignedInServer();
            string path = WriteDataFile();
            try
            {
                var log = new List<string>();
                var result = new RoburFormaClient(fake).SyncToCloud(Creds(), path, log.Add, null);
                Assert.True(result.Success, result.Message);
                Assert.False(result.IsPlaceholder);
                Assert.Equal("/api/auth/login,/api/datasources/haale_ring/ingest,/api/auth/logout",
                    string.Join(",", fake.Requests.Select(r => r.Path).ToArray()));
                Assert.Contains("\"steps\":4321", fake.Last("/api/datasources/haale_ring/ingest").Body);
                Assert.Contains("2 dagar", result.Message);
            }
            finally { File.Delete(path); }
        }

        [Test]
        public static void SyncToCloudAsksForTheMfaCode()
        {
            var fake = SignedInServer();
            fake.On("/api/auth/login", HttpStatusCode.OK, "{\"status\":\"mfa_required\",\"mfa_challenge_id\":\"ch-9\"}");
            fake.On("/api/auth/mfa/verify", HttpStatusCode.OK, "{\"status\":\"success\"}", SessionCookie);
            string path = WriteDataFile();
            try
            {
                int asked = 0;
                var result = new RoburFormaClient(fake).SyncToCloud(Creds(), path, null, delegate { asked++; return "654321"; });
                Assert.True(result.Success, result.Message);
                Assert.Equal(1, asked);
                Assert.Contains("654321", fake.Last("/api/auth/mfa/verify").Body);
            }
            finally { File.Delete(path); }
        }

        [Test]
        public static void SyncToCloudStopsWhenTheMfaCodeIsCancelled()
        {
            var fake = SignedInServer();
            fake.On("/api/auth/login", HttpStatusCode.OK, "{\"status\":\"mfa_required\",\"mfa_challenge_id\":\"ch-9\"}");
            string path = WriteDataFile();
            try
            {
                var result = new RoburFormaClient(fake).SyncToCloud(Creds(), path, null, delegate { return null; });
                Assert.False(result.Success);
                Assert.False(fake.Requests.Any(r => r.Path == "/api/datasources/haale_ring/ingest"));
            }
            finally { File.Delete(path); }
        }

        [Test]
        public static void SyncToCloudWithoutCredentialsDoesNotCallTheServer()
        {
            var fake = SignedInServer();
            var result = new RoburFormaClient(fake).SyncToCloud(new RoburFormaCredentials(), "nope.json", null, null);
            Assert.False(result.Success);
            Assert.Equal(0, fake.Requests.Count);
        }

        [Test]
        public static void SyncToCloudWithoutDataFileDoesNotSignIn()
        {
            var fake = SignedInServer();
            var result = new RoburFormaClient(fake).SyncToCloud(Creds(), Path.Combine(Path.GetTempPath(), "saknas.json"), null, null);
            Assert.False(result.Success);
            Assert.Contains("haale_data.json", result.Message);
            Assert.Equal(0, fake.Requests.Count);
        }

        [Test]
        public static void SyncToCloudLogsOutEvenWhenTheUploadFails()
        {
            var fake = SignedInServer();
            fake.On("/api/datasources/haale_ring/ingest", HttpStatusCode.InternalServerError, "{\"detail\":\"Serverfel\"}");
            string path = WriteDataFile();
            try
            {
                var result = new RoburFormaClient(fake).SyncToCloud(Creds(), path, null, null);
                Assert.False(result.Success);
                Assert.Equal("/api/auth/logout", fake.Requests.Last().Path);
            }
            finally { File.Delete(path); }
        }
    }

    public class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            throw new HttpRequestException("Name or service not known");
        }
    }
}
