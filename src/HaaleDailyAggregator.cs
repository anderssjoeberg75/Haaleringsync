using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace HaaleSync.Gui
{
    public class RingSleep
    {
        public int TotalMinutes { get; set; }
        public int DeepMinutes { get; set; }
        public int LightMinutes { get; set; }
        public int RemMinutes { get; set; }
        public int AwakeMinutes { get; set; }
        public string Bedtime { get; set; }
        public string WakeTime { get; set; }
        public int? AwakeCount { get; set; }
        public List<SleepSegment> Segments { get; set; }
    }

    /// <summary>Ett dygns värden från ringen, i den form RoburformaAI tar emot dem.</summary>
    public class RingDay
    {
        public string Date { get; set; }
        public int? Steps { get; set; }
        public int? Calories { get; set; }
        public int? DistanceMeters { get; set; }
        public int? RestingHr { get; set; }
        public int? MinHr { get; set; }
        public int? AvgHr { get; set; }
        public int? MaxHr { get; set; }
        public double? HrvAvg { get; set; }
        public int? StressAvg { get; set; }
        public int? StressMax { get; set; }
        public int? StressRestMinutes { get; set; }
        public int? StressLowMinutes { get; set; }
        public int? StressMediumMinutes { get; set; }
        public int? StressHighMinutes { get; set; }
        public double? SkinTempAvg { get; set; }
        public double? Spo2Avg { get; set; }
        public double? Spo2Lowest { get; set; }
        public RingSleep Sleep { get; set; }
    }

    /// <summary>
    /// Summerar ringens mätpunkter (haale_data.json) per dygn, på samma sätt som Garmin
    /// levererar dygnsvärden: steg/kalorier/distans summeras, puls ger vilopuls (snittet av de
    /// lägsta 10 %), snitt och max, HRV/stress/temperatur/SpO2 medelvärdesbildas och sömnen
    /// tas från natten med samma datum. Värdet 0 betyder "ingen mätning" och räknas inte.
    /// </summary>
    public static class HaaleDailyAggregator
    {
        public static List<RingDay> Aggregate(SyncDatabase db, int days, DateTime today)
        {
            return Aggregate(db, days, today, null);
        }

        /// <summary>
        /// Aggregerar dagarna och skriver till <paramref name="log"/> när värden filtrerats bort,
        /// när HRV ser misstänkt högt ut eller när en natt bara innehåller vaken tid.
        /// </summary>
        public static List<RingDay> Aggregate(SyncDatabase db, int days, DateTime today, Action<string> log)
        {
            var result = new List<RingDay>();
            if (db == null || days <= 0)
                return result;

            var stats = new FilterStats();
            for (int back = days - 1; back >= 0; back--)
            {
                string date = today.Date.AddDays(-back).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var day = BuildDay(db, date, stats, log);
                if (day != null)
                    result.Add(day);
            }
            stats.Report(log);
            return result;
        }

        /// <summary>Räknar bortfiltrerade värden per mättyp så att loggen kan förklara dem.</summary>
        private sealed class FilterStats
        {
            public int HeartRate;
            public int Hrv;
            public int Stress;
            public int Temperature;
            public int Spo2;

            public int Total
            {
                get { return HeartRate + Hrv + Stress + Temperature + Spo2; }
            }

            public void Report(Action<string> log)
            {
                if (log == null || Total == 0)
                    return;

                var parts = new List<string>();
                if (HeartRate > 0) parts.Add("puls: " + HeartRate);
                if (Hrv > 0) parts.Add("HRV: " + Hrv);
                if (Stress > 0) parts.Add("stress: " + Stress);
                if (Temperature > 0) parts.Add("hudtemperatur: " + Temperature);
                if (Spo2 > 0) parts.Add("SpO2: " + Spo2);
                log("Rensade bort " + Total + " värden utanför tillåtet intervall ("
                    + string.Join(", ", parts.ToArray()) + ").");
            }
        }

        private static List<double> Values(Dictionary<string, MetricSample> samples, string date,
            double min, double max, out int filtered)
        {
            filtered = 0;
            var result = new List<double>();
            if (samples == null)
                return result;

            foreach (var sample in samples.Values)
            {
                if (sample == null || sample.Date != date)
                    continue;
                // 0 och 0xFF betyder "ingen mätning", inte ett felaktigt värde.
                if (sample.Value == 0 || sample.RawValue == 0xFF)
                    continue;
                if (sample.Value >= min && sample.Value <= max)
                    result.Add(sample.Value);
                else
                    filtered++;
            }
            return result;
        }

        private static RingDay BuildDay(SyncDatabase db, string date, FilterStats stats, Action<string> log)
        {
            var day = new RingDay { Date = date };
            bool any = false;

            var steps = (db.Steps ?? new Dictionary<string, StepInterval>()).Values
                .Where(s => s != null && s.Date == date).ToList();
            if (steps.Count > 0)
            {
                int totalSteps = steps.Sum(s => s.Steps);
                int totalCalories = Round(steps.Sum(s => s.Calories));
                int totalDistance = steps.Sum(s => s.DistanceMeters);

                if (totalSteps >= 0 && totalSteps <= 200000)
                {
                    day.Steps = totalSteps;
                    any = true;
                }
                if (totalCalories > 0 && totalCalories <= 20000)
                {
                    day.Calories = totalCalories;
                    any = true;
                }
                if (totalDistance > 0 && totalDistance <= 300000)
                {
                    day.DistanceMeters = totalDistance;
                    any = true;
                }
            }

            int filteredHr;
            var hr = Values(db.HeartRate, date, 20, 250, out filteredHr);
            stats.HeartRate += filteredHr;
            if (hr.Count > 0)
            {
                var sorted = hr.OrderBy(v => v).ToList();
                int lowest = Math.Max(1, sorted.Count / 10);
                day.RestingHr = Round(sorted.Take(lowest).Average());
                day.MinHr = Round(sorted[0]);
                day.AvgHr = Round(hr.Average());
                day.MaxHr = Round(hr.Max());
                any = true;
            }

            int filteredHrv;
            var hrv = Values(db.Hrv, date, 1, 400, out filteredHrv);
            stats.Hrv += filteredHrv;
            if (hrv.Count > 0)
            {
                WarnAboutSuspiciousHrv(hrv, date, log);
                day.HrvAvg = Math.Round(hrv.Average(), 1);
                any = true;
            }

            int filteredStress;
            var stress = Values(db.Stress, date, 1, 100, out filteredStress);
            stats.Stress += filteredStress;
            if (stress.Count > 0)
            {
                day.StressAvg = Round(stress.Average());
                day.StressMax = Round(stress.Max());
                int restMin = 0, lowMin = 0, medMin = 0, highMin = 0;
                foreach (double s in stress)
                {
                    if (s <= 25) restMin += 30;
                    else if (s <= 50) lowMin += 30;
                    else if (s <= 75) medMin += 30;
                    else highMin += 30;
                }
                day.StressRestMinutes = restMin;
                day.StressLowMinutes = lowMin;
                day.StressMediumMinutes = medMin;
                day.StressHighMinutes = highMin;
                any = true;
            }

            int filteredTemp;
            var temp = Values(db.SkinTemperature, date, 20, 45, out filteredTemp);
            stats.Temperature += filteredTemp;
            if (temp.Count > 0)
            {
                day.SkinTempAvg = Math.Round(temp.Average(), 2);
                any = true;
            }

            int filteredSpo2;
            var spo2 = Values(db.SpO2, date, 50, 100, out filteredSpo2);
            stats.Spo2 += filteredSpo2;
            if (spo2.Count > 0)
            {
                day.Spo2Avg = Math.Round(spo2.Average(), 1);
                day.Spo2Lowest = spo2.Min();
                any = true;
            }

            SleepNight night;
            if (db.Sleep != null && db.Sleep.TryGetValue(date, out night) && night != null)
            {
                bool hasSleepData = night.TotalMinutes > 0 || night.DeepMinutes > 0
                    || night.LightMinutes > 0 || night.RemMinutes > 0 || night.AwakeMinutes > 0;

                if (hasSleepData)
                {
                    // total_min är faktisk sovtid: djup + lätt + REM, aldrig vaken tid.
                    int sleepMinutes = night.DeepMinutes + night.LightMinutes + night.RemMinutes;
                    if (sleepMinutes <= 0 && night.TotalMinutes > night.AwakeMinutes)
                        sleepMinutes = night.TotalMinutes - night.AwakeMinutes;

                    if (sleepMinutes > 0)
                    {
                        string bedtime = night.Bedtime;
                        string wakeTime = night.WakeTime;
                        if (string.IsNullOrEmpty(bedtime) || string.IsNullOrEmpty(wakeTime))
                            TryDecodeSleepWindow(night.RawHex, ref bedtime, ref wakeTime);

                        List<SleepSegment> segments = null;
                        int? awakeCount = null;
                        if (night.Segments != null && night.Segments.Count > 0)
                        {
                            segments = new List<SleepSegment>();
                            int awakenings = 0;
                            foreach (var seg in night.Segments)
                            {
                                if (seg == null || seg.DurationMinutes <= 0)
                                    continue;
                                segments.Add(seg);
                                if (seg.StageCode == 5 || string.Equals(seg.Stage, "Awake", StringComparison.OrdinalIgnoreCase))
                                    awakenings++;
                            }
                            if (segments.Count == 0)
                                segments = null;
                            else
                                awakeCount = awakenings;
                        }

                        day.Sleep = new RingSleep
                        {
                            TotalMinutes = Math.Min(sleepMinutes, 1440),
                            DeepMinutes = night.DeepMinutes,
                            LightMinutes = night.LightMinutes,
                            RemMinutes = night.RemMinutes,
                            AwakeMinutes = night.AwakeMinutes,
                            Bedtime = bedtime,
                            WakeTime = wakeTime,
                            AwakeCount = awakeCount,
                            Segments = segments,
                        };
                        any = true;
                    }
                    else if (log != null)
                    {
                        log("Natten " + date + " saknar faktisk sömn (bara vaken tid) – inget sömnvärde skickas.");
                    }
                }
            }

            return any ? day : null;
        }

        private static void WarnAboutSuspiciousHrv(List<double> values, string date, Action<string> log)
        {
            if (log == null || values == null || values.Count == 0)
                return;

            double highest = values.Max();
            if (highest <= 200)
                return;

            log("Varning: HRV " + highest.ToString("0.#", CultureInfo.InvariantCulture)
                + " ms (" + date + ") är misstänkt högt för RMSSD (förväntat under ca 200 ms)."
                + " Kontrollera ringens skala.");
        }

        private static int Round(double value)
        {
            return (int)Math.Round(value, MidpointRounding.AwayFromZero);
        }

        private static void TryDecodeSleepWindow(string rawHex, ref string bedtime, ref string wakeTime)
        {
            if (string.IsNullOrWhiteSpace(rawHex))
                return;
            string[] parts = rawHex.Split('-');
            if (parts.Length < 6)
                return;
            try
            {
                int b2 = Convert.ToInt32(parts[2], 16);
                int b3 = Convert.ToInt32(parts[3], 16);
                int b4 = Convert.ToInt32(parts[4], 16);
                int b5 = Convert.ToInt32(parts[5], 16);
                int startMin = b2 | (b3 << 8);
                int endMin = b4 | (b5 << 8);
                if (startMin >= 0 && startMin < 1440 && endMin >= 0 && endMin < 1440 && (startMin != 0 || endMin != 0))
                {
                    if (string.IsNullOrEmpty(bedtime))
                        bedtime = string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", startMin / 60, startMin % 60);
                    if (string.IsNullOrEmpty(wakeTime))
                        wakeTime = string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", endMin / 60, endMin % 60);
                }
            }
            catch (FormatException) { }
            catch (OverflowException) { }
        }

        // --- JSON till POST /api/datasources/haale_ring/ingest ---------------------------------

        public static string ToJson(List<RingDay> days, DeviceInfoData device)
        {
            return ToJson(days, device, null, null);
        }

        public static string ToJson(List<RingDay> days, DeviceInfoData device, BatteryData battery, string lastSyncedAt)
        {
            var sb = new StringBuilder();
            sb.Append("{\"days\":[");
            bool firstDay = true;
            foreach (var day in days ?? new List<RingDay>())
            {
                if (!firstDay) sb.Append(',');
                firstDay = false;
                var fields = new List<string>();
                fields.Add(Pair("date", Str(day.Date)));
                AddNumber(fields, "steps", day.Steps);
                AddNumber(fields, "calories", day.Calories);
                AddNumber(fields, "distance_m", day.DistanceMeters);
                AddNumber(fields, "resting_hr", day.RestingHr);
                AddNumber(fields, "min_hr", day.MinHr);
                AddNumber(fields, "avg_hr", day.AvgHr);
                AddNumber(fields, "max_hr", day.MaxHr);
                AddNumber(fields, "hrv_avg", day.HrvAvg);
                AddNumber(fields, "stress_avg", day.StressAvg);
                AddNumber(fields, "stress_max", day.StressMax);
                AddNumber(fields, "stress_rest_min", day.StressRestMinutes);
                AddNumber(fields, "stress_low_min", day.StressLowMinutes);
                AddNumber(fields, "stress_medium_min", day.StressMediumMinutes);
                AddNumber(fields, "stress_high_min", day.StressHighMinutes);
                AddNumber(fields, "skin_temp_avg", day.SkinTempAvg);
                AddNumber(fields, "spo2_avg", day.Spo2Avg);
                AddNumber(fields, "spo2_lowest", day.Spo2Lowest);
                if (day.Sleep != null)
                {
                    var sleepFields = new List<string>
                    {
                        Pair("total_min", Num(day.Sleep.TotalMinutes)),
                        Pair("deep_min", Num(day.Sleep.DeepMinutes)),
                        Pair("light_min", Num(day.Sleep.LightMinutes)),
                        Pair("rem_min", Num(day.Sleep.RemMinutes)),
                        Pair("awake_min", Num(day.Sleep.AwakeMinutes)),
                    };
                    if (!string.IsNullOrEmpty(day.Sleep.Bedtime))
                        sleepFields.Add(Pair("bedtime", Str(day.Sleep.Bedtime)));
                    if (!string.IsNullOrEmpty(day.Sleep.WakeTime))
                        sleepFields.Add(Pair("wake_time", Str(day.Sleep.WakeTime)));
                    AddNumber(sleepFields, "awake_count", day.Sleep.AwakeCount);
                    if (day.Sleep.Segments != null && day.Sleep.Segments.Count > 0)
                    {
                        var segSb = new StringBuilder("[");
                        for (int i = 0; i < day.Sleep.Segments.Count; i++)
                        {
                            if (i > 0) segSb.Append(',');
                            var seg = day.Sleep.Segments[i];
                            segSb.Append('{')
                                .Append(Pair("stage", Str(seg.Stage ?? ""))).Append(',')
                                .Append(Pair("min", Num(seg.DurationMinutes)))
                                .Append('}');
                        }
                        segSb.Append(']');
                        sleepFields.Add(Pair("segments", segSb.ToString()));
                    }
                    fields.Add(Pair("sleep", "{" + string.Join(",", sleepFields.ToArray()) + "}"));
                }
                sb.Append('{').Append(string.Join(",", fields.ToArray())).Append('}');
            }
            sb.Append(']');
            if (device != null || battery != null || !string.IsNullOrEmpty(lastSyncedAt))
            {
                var devFields = new List<string>();
                if (device != null)
                {
                    devFields.Add(Pair("name", Str(device.Name)));
                    devFields.Add(Pair("firmware", Str(device.FirmwareRevision)));
                    if (!string.IsNullOrEmpty(device.HardwareRevision))
                        devFields.Add(Pair("hardware", Str(device.HardwareRevision)));
                    if (!string.IsNullOrEmpty(device.MacAddress))
                        devFields.Add(Pair("mac", Str(device.MacAddress)));
                }
                if (battery != null && (battery.Percent > 0 || !string.IsNullOrEmpty(battery.MeasuredAt)))
                {
                    devFields.Add(Pair("battery_pct", Num(battery.Percent)));
                    devFields.Add(Pair("charging", battery.Charging ? "true" : "false"));
                    if (!string.IsNullOrEmpty(battery.MeasuredAt))
                        devFields.Add(Pair("battery_measured_at", Str(battery.MeasuredAt)));
                }
                if (!string.IsNullOrEmpty(lastSyncedAt))
                    devFields.Add(Pair("last_synced_at", Str(lastSyncedAt)));

                sb.Append(",\"device\":{").Append(string.Join(",", devFields.ToArray())).Append('}');
            }
            sb.Append('}');
            return sb.ToString();
        }

        private static void AddNumber(List<string> fields, string name, double? value)
        {
            if (value.HasValue)
                fields.Add(Pair(name, Num(value.Value)));
        }

        private static void AddNumber(List<string> fields, string name, int? value)
        {
            if (value.HasValue)
                fields.Add(Pair(name, Num(value.Value)));
        }

        private static string Pair(string name, string jsonValue)
        {
            return "\"" + name + "\":" + jsonValue;
        }

        private static string Num(double value)
        {
            return value.ToString("0.##", CultureInfo.InvariantCulture);
        }

        internal static string Str(string value)
        {
            if (value == null)
                return "null";
            var sb = new StringBuilder("\"");
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                            sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else
                            sb.Append(c);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }
    }
}
