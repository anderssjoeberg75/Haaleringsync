using System;
using System.IO;
using HaaleSync.Gui;

namespace HaaleSync.Tests
{
    /// <summary>
    /// Om den sparade inloggningen inte kan läsas (t.ex. efter profilflytt eller trasig fil)
    /// ska appen tala om det i stället för att tyst visa tomma fält.
    /// </summary>
    public static class CredentialStoreTests
    {
        static string TempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "haale-creds-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }

        static void Cleanup(string dir)
        {
            try { Directory.Delete(dir, true); }
            catch { }
        }

        [Test]
        public static void LoadWithoutFileHasNoError()
        {
            string dir = TempDir();
            try
            {
                string error;
                var creds = CredentialStore.Load(dir, out error);

                Assert.Equal("", creds.Email ?? "", "email");
                Assert.Null(error, "error");
            }
            finally { Cleanup(dir); }
        }

        [Test]
        public static void UnreadableStoreIsReported()
        {
            string dir = TempDir();
            try
            {
                File.WriteAllBytes(CredentialStore.GetStorePath(dir), new byte[] { 1, 2, 3, 4 });

                string error;
                var creds = CredentialStore.Load(dir, out error);

                Assert.Equal("", creds.Email ?? "", "email");
                Assert.True(error != null, "error set");
                Assert.Contains("Kunde inte läsa", error);
            }
            finally { Cleanup(dir); }
        }

        [Test]
        public static void SaveThenLoadRoundTrips()
        {
            string dir = TempDir();
            try
            {
                CredentialStore.Save(dir, new RoburFormaCredentials
                {
                    BaseUrl = "https://example.test",
                    Email = "nagon@example.test",
                    Password = "hemligt",
                    RememberMe = true,
                });

                string error;
                var creds = CredentialStore.Load(dir, out error);

                Assert.Null(error, "error");
                Assert.Equal("https://example.test", creds.BaseUrl, "base url");
                Assert.Equal("nagon@example.test", creds.Email, "email");
                Assert.Equal("hemligt", creds.Password, "password");
                Assert.Equal(true, creds.RememberMe, "remember");
            }
            finally { Cleanup(dir); }
        }
    }
}
