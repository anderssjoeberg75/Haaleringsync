using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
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
        private readonly Dictionary<string, Queue<Reply>> _sequences =
            new Dictionary<string, Queue<Reply>>();
        public readonly List<Recorded> Requests = new List<Recorded>();

        public class Reply
        {
            public HttpStatusCode Status;
            public string Json;
            public string SetCookie;

            public Reply(HttpStatusCode status, string json, string setCookie = null)
            {
                Status = status;
                Json = json;
                SetCookie = setCookie;
            }

            internal HttpResponseMessage Build()
            {
                var res = new HttpResponseMessage(Status) { Content = new StringContent(Json ?? "", Encoding.UTF8, "application/json") };
                if (SetCookie != null)
                    res.Headers.Add("Set-Cookie", SetCookie);
                return res;
            }
        }

        public void On(string path, HttpStatusCode status, string json, string setCookie = null)
        {
            _routes[path] = delegate { return new Reply(status, json, setCookie).Build(); };
        }

        /// <summary>Svarar med angivna svar i tur och ordning för en sökväg.</summary>
        public void OnSequence(string path, params Reply[] replies)
        {
            _sequences[path] = new Queue<Reply>(replies);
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
            HttpResponseMessage response;
            Queue<Reply> sequence;
            Func<Recorded, HttpResponseMessage> route;
            if (_sequences.TryGetValue(rec.Path, out sequence) && sequence.Count > 0)
                response = sequence.Dequeue().Build();
            else if (_routes.TryGetValue(rec.Path, out route))
                response = route(rec);
            else
                response = new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{\"detail\":\"Not Found\"}") };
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

        static string WriteDataFile(int dayCount)
        {
            var db = new SyncDatabase();
            for (int i = 0; i < dayCount; i++)
            {
                string date = DateTime.Today.AddDays(-i).ToString("yyyy-MM-dd");
                db.Steps[date + " 08:00"] = new StepInterval { Date = date, Time = "08:00", Steps = 1000 + i };
            }
            string path = Path.Combine(Path.GetTempPath(), "haale_test_" + Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllText(path, new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(db));
            return path;
        }

        static int DateCount(string body)
        {
            return Regex.Matches(body ?? "", "\"date\":").Count;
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
                var result = new RoburFormaClient(fake, delegate { }).SyncToCloud(Creds(), path, null, null);
                Assert.False(result.Success);
                Assert.Equal("/api/auth/logout", fake.Requests.Last().Path);
            }
            finally { File.Delete(path); }
        }

        [Test]
        public static void SyncToCloudSplitsMoreThan31DaysIntoSeveralRequests()
        {
            var fake = SignedInServer();
            string path = WriteDataFile(32);
            try
            {
                var result = new RoburFormaClient(fake).SyncToCloud(Creds(), path, null, null, 32);
                Assert.True(result.Success, result.Message);

                var ingest = fake.Requests.Where(r => r.Path == "/api/datasources/haale_ring/ingest").ToList();
                Assert.Equal(2, ingest.Count);
                Assert.Equal(31, DateCount(ingest[0].Body));
                Assert.Equal(1, DateCount(ingest[1].Body));
            }
            finally { File.Delete(path); }
        }

        [Test]
        public static void SyncToCloudRetriesServerErrorsWithBackoff()
        {
            var fake = new FakeHandler();
            fake.On("/api/auth/login", HttpStatusCode.OK, "{\"status\":\"success\"}", SessionCookie);
            fake.OnSequence("/api/datasources/haale_ring/ingest",
                new FakeHandler.Reply(HttpStatusCode.InternalServerError, "{\"detail\":\"Serverfel\"}"),
                new FakeHandler.Reply((HttpStatusCode)429, "{\"detail\":\"För många anrop.\"}"),
                new FakeHandler.Reply(HttpStatusCode.OK, "{\"status\":\"success\",\"days\":1,\"skipped\":0,\"conflicts\":0}"));
            fake.On("/api/auth/logout", HttpStatusCode.OK, "{\"status\":\"success\"}");
            string path = WriteDataFile();
            try
            {
                var waits = new List<TimeSpan>();
                var client = new RoburFormaClient(fake, waits.Add);
                var result = client.SyncToCloud(Creds(), path, null, null);

                Assert.True(result.Success, result.Message);
                Assert.Equal(3, fake.Requests.Count(r => r.Path == "/api/datasources/haale_ring/ingest"));
                Assert.Equal(2, waits.Count);
                Assert.Equal(TimeSpan.FromSeconds(30), waits[0]);
                Assert.Equal(TimeSpan.FromMinutes(2), waits[1]);
            }
            finally { File.Delete(path); }
        }

        [Test]
        public static void SyncToCloudLogsInAgainOn401AndResends()
        {
            var fake = new FakeHandler();
            fake.On("/api/auth/login", HttpStatusCode.OK, "{\"status\":\"success\"}", SessionCookie);
            fake.OnSequence("/api/datasources/haale_ring/ingest",
                new FakeHandler.Reply(HttpStatusCode.Unauthorized, "{\"detail\":\"Sessionen har gått ut.\"}"),
                new FakeHandler.Reply(HttpStatusCode.OK, "{\"status\":\"success\",\"days\":1,\"skipped\":0,\"conflicts\":0}"));
            fake.On("/api/auth/logout", HttpStatusCode.OK, "{\"status\":\"success\"}");
            string path = WriteDataFile();
            try
            {
                var result = new RoburFormaClient(fake).SyncToCloud(Creds(), path, null, null);

                Assert.True(result.Success, result.Message);
                Assert.Equal(2, fake.Requests.Count(r => r.Path == "/api/auth/login"));
                Assert.Equal(2, fake.Requests.Count(r => r.Path == "/api/datasources/haale_ring/ingest"));
            }
            finally { File.Delete(path); }
        }

        [Test]
        public static void SyncToCloudSplitsOn413()
        {
            var fake = new FakeHandler();
            fake.On("/api/auth/login", HttpStatusCode.OK, "{\"status\":\"success\"}", SessionCookie);
            fake.OnSequence("/api/datasources/haale_ring/ingest",
                new FakeHandler.Reply((HttpStatusCode)413, "{\"detail\":\"För stort anrop.\"}"),
                new FakeHandler.Reply(HttpStatusCode.OK, "{\"status\":\"success\",\"days\":1,\"skipped\":0,\"conflicts\":0}"),
                new FakeHandler.Reply(HttpStatusCode.OK, "{\"status\":\"success\",\"days\":1,\"skipped\":0,\"conflicts\":0}"));
            fake.On("/api/auth/logout", HttpStatusCode.OK, "{\"status\":\"success\"}");
            string path = WriteDataFile(2);
            try
            {
                var result = new RoburFormaClient(fake).SyncToCloud(Creds(), path, null, null);

                Assert.True(result.Success, result.Message);
                var ingest = fake.Requests.Where(r => r.Path == "/api/datasources/haale_ring/ingest").ToList();
                Assert.Equal(3, ingest.Count);
                Assert.Equal(1, DateCount(ingest[1].Body));
                Assert.Equal(1, DateCount(ingest[2].Body));
            }
            finally { File.Delete(path); }
        }

        [Test]
        public static void SyncToCloudReportsConflicts()
        {
            var fake = SignedInServer();
            fake.On("/api/datasources/haale_ring/ingest", HttpStatusCode.OK,
                "{\"status\":\"success\",\"days\":1,\"skipped\":0,\"conflicts\":4,\"written\":{}}");
            string path = WriteDataFile();
            try
            {
                var result = new RoburFormaClient(fake).SyncToCloud(Creds(), path, null, null);
                Assert.True(result.Success, result.Message);
                Assert.Contains("4 värden skiljer sig från Garmin", result.Message);
                Assert.Contains("Datakällor", result.Message);
            }
            finally { File.Delete(path); }
        }

        [Test]
        public static void ResendsTheLastThreeDaysPlusToday()
        {
            Assert.Equal(4, RoburFormaClient.DefaultSyncDays);
        }

        [Test]
        public static void RetryLogsTheServersErrorMessage()
        {
            var fake = new FakeHandler();
            fake.On("/api/auth/login", HttpStatusCode.OK, "{\"status\":\"success\"}", SessionCookie);
            fake.OnSequence("/api/datasources/haale_ring/ingest",
                new FakeHandler.Reply(HttpStatusCode.InternalServerError, "{\"detail\":\"Databasen är låst\"}"),
                new FakeHandler.Reply(HttpStatusCode.OK, "{\"status\":\"success\",\"days\":1,\"skipped\":0,\"conflicts\":0}"));
            fake.On("/api/auth/logout", HttpStatusCode.OK, "{\"status\":\"success\"}");
            string path = WriteDataFile();
            try
            {
                var logs = new List<string>();
                var result = new RoburFormaClient(fake, delegate { }).SyncToCloud(Creds(), path, logs.Add, null);

                Assert.True(result.Success, result.Message);
                Assert.Contains("Databasen är låst", string.Join("\n", logs.ToArray()));
            }
            finally { File.Delete(path); }
        }

        [Test]
        public static void SyncToCloudUploadsEveryLocalDayWhenAskedForAllHistory()
        {
            var fake = SignedInServer();
            string path = WriteDataFile(5);
            try
            {
                var result = new RoburFormaClient(fake).SyncToCloud(
                    Creds(), path, null, null, RoburFormaClient.AllHistoryDays);

                Assert.True(result.Success, result.Message);
                var ingest = fake.Requests.Where(r => r.Path == "/api/datasources/haale_ring/ingest").ToList();
                Assert.Equal(1, ingest.Count, "one batch");
                Assert.Equal(5, DateCount(ingest[0].Body), "all five days");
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
