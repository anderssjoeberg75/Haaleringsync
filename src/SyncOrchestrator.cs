using System;

namespace HaaleSync.Gui
{
    public enum CombinedSyncOutcome
    {
        Success,
        RingUnreachable,
        CloudFailed
    }

    public class CombinedSyncResult
    {
        public CombinedSyncOutcome Outcome { get; set; }
        public bool LocalOk { get; set; }
        public bool CloudOk { get; set; }
        public string CloudMessage { get; set; }
    }

    /// <summary>
    /// Koordinerar den tvåstegs-synkronisering (lokal BLE-synk i samma process + molnuppladdning)
    /// och BLE-skanning som körs från GUI:t.
    /// </summary>
    public static class SyncOrchestrator
    {
        public static CombinedSyncResult RunSync(
            Func<Action<string>, bool> localSync,
            Action afterLocalSync,
            Func<Action<string>, Func<string>, RoburFormaSyncResult> cloudSync,
            Action<string> log,
            Func<string> askMfaCode)
        {
            Action<string> safeLog = log ?? delegate { };

            bool localOk = false;
            try
            {
                safeLog("Steg 1/2: Läser in data från HAALE II-ring via BLE...");
                localOk = localSync != null && localSync(delegate(string line)
                {
                    if (!string.IsNullOrWhiteSpace(line))
                        safeLog("  " + line);
                });

                if (localOk)
                    safeLog("Lokal ringsynk klar.");
                else
                    safeLog("Lokal ringsynk misslyckades (kontrollera att ringen är inom räckvidd).");
            }
            catch (Exception ex)
            {
                localOk = false;
                safeLog("Fel vid lokal ringsynk: " + ex.Message);
            }

            if (afterLocalSync != null)
                afterLocalSync();

            safeLog("Steg 2/2: Molnsynk mot app.roburformaai.app...");
            var cloudRes = cloudSync != null
                ? cloudSync(safeLog, askMfaCode)
                : new RoburFormaSyncResult { Success = false, Message = "Molnsynk saknas." };

            if (cloudRes == null)
                cloudRes = new RoburFormaSyncResult { Success = false, Message = "Inget svar från molnsynk." };

            if (!string.IsNullOrEmpty(cloudRes.Message))
                safeLog(cloudRes.Message);

            CombinedSyncOutcome outcome;
            if (localOk && cloudRes.Success)
                outcome = CombinedSyncOutcome.Success;
            else if (cloudRes.Success)
                outcome = CombinedSyncOutcome.RingUnreachable;
            else
                outcome = CombinedSyncOutcome.CloudFailed;

            return new CombinedSyncResult
            {
                Outcome = outcome,
                LocalOk = localOk,
                CloudOk = cloudRes.Success,
                CloudMessage = cloudRes.Message
            };
        }

        public static bool RunScan(Func<Action<string>, bool> localScan, Action<string> log)
        {
            Action<string> safeLog = log ?? delegate { };
            try
            {
                return localScan != null && localScan(delegate(string line)
                {
                    if (!string.IsNullOrWhiteSpace(line))
                        safeLog("  " + line);
                });
            }
            catch (Exception ex)
            {
                safeLog("Skanningsfel: " + ex.Message);
                return false;
            }
        }
    }
}
