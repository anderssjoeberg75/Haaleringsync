using System;
using System.Collections.Generic;
using HaaleSync.Gui;

namespace HaaleSync.Tests
{
    public static class SyncOrchestratorTests
    {
        [Test]
        public static void BothLocalAndCloudSucceedReturnsSuccess()
        {
            var calls = new List<string>();
            var logs = new List<string>();

            var result = SyncOrchestrator.RunSync(
                log => { calls.Add("local"); log("ble ok"); return true; },
                () => calls.Add("refresh"),
                (log, askMfa) => { calls.Add("cloud"); return new RoburFormaSyncResult { Success = true, Message = "Uppladdad 3 dagar." }; },
                logs.Add,
                () => null);

            Assert.Equal(CombinedSyncOutcome.Success, result.Outcome);
            Assert.True(result.LocalOk);
            Assert.True(result.CloudOk);
            Assert.Equal("local,refresh,cloud", string.Join(",", calls));
            Assert.True(logs.Exists(l => l.Contains("ble ok")), "local log forwarded");
            Assert.True(logs.Exists(l => l.Contains("Uppladdad 3 dagar.")), "cloud log forwarded");
        }

        [Test]
        public static void LocalFailureWithCloudSuccessReturnsRingUnreachable()
        {
            var calls = new List<string>();
            var logs = new List<string>();

            var result = SyncOrchestrator.RunSync(
                log => { calls.Add("local"); return false; },
                () => calls.Add("refresh"),
                (log, askMfa) => { calls.Add("cloud"); return new RoburFormaSyncResult { Success = true, Message = "Uppladdad." }; },
                logs.Add,
                () => null);

            Assert.Equal(CombinedSyncOutcome.RingUnreachable, result.Outcome);
            Assert.False(result.LocalOk);
            Assert.True(result.CloudOk);
            Assert.Equal("local,refresh,cloud", string.Join(",", calls));
        }

        [Test]
        public static void LocalSuccessWithCloudFailureReturnsCloudFailed()
        {
            var logs = new List<string>();

            var result = SyncOrchestrator.RunSync(
                log => true,
                () => { },
                (log, askMfa) => new RoburFormaSyncResult { Success = false, Message = "Fel lösenord." },
                logs.Add,
                () => null);

            Assert.Equal(CombinedSyncOutcome.CloudFailed, result.Outcome);
            Assert.True(result.LocalOk);
            Assert.False(result.CloudOk);
            Assert.True(logs.Exists(l => l.Contains("Fel lösenord.")));
        }

        [Test]
        public static void LocalExceptionIsLoggedAndStillAttemptsCloudSync()
        {
            var logs = new List<string>();
            bool cloudCalled = false;

            var result = SyncOrchestrator.RunSync(
                log => { throw new InvalidOperationException("Bluetooth avstängd"); },
                () => { },
                (log, askMfa) => { cloudCalled = true; return new RoburFormaSyncResult { Success = true, Message = "Moln ok." }; },
                logs.Add,
                () => null);

            Assert.True(cloudCalled, "cloud sync should still run using cached local data");
            Assert.Equal(CombinedSyncOutcome.RingUnreachable, result.Outcome);
            Assert.False(result.LocalOk);
            Assert.True(result.CloudOk);
            Assert.True(logs.Exists(l => l.Contains("Bluetooth avstängd")));
        }

        [Test]
        public static void ScanSuccessReturnsTrueAndForwardsLogs()
        {
            var logs = new List<string>();

            bool ok = SyncOrchestrator.RunScan(
                log => { log("Hittade HAALE II"); return true; },
                logs.Add);

            Assert.True(ok);
            Assert.True(logs.Exists(l => l.Contains("Hittade HAALE II")));
        }

        [Test]
        public static void ScanExceptionReturnsFalseAndLogsError()
        {
            var logs = new List<string>();

            bool ok = SyncOrchestrator.RunScan(
                log => { throw new Exception("BLE adapter saknas"); },
                logs.Add);

            Assert.False(ok);
            Assert.True(logs.Exists(l => l.Contains("BLE adapter saknas")));
        }
    }
}
