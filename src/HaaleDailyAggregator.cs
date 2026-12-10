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
    }

    /// <summary>Ett dygns värden från ringen, i den form RoburformaAI tar emot dem.</summary>
    public class RingDay
    {
        public string Date { get; set; }
        public int? Steps { get; set; }
        public int? Calories { get; set; }
        public int? DistanceMeters { get; set; }
        public int? RestingHr { get; set; }
        public int? AvgHr { get; set; }
        public int? MaxHr { get; set; }
        public double? HrvAvg { get; set; }
        public int? StressAvg { get; set; }
        public int? StressMax { get; set; }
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
            var result = new List<RingDay>();
            if (db == null || days <= 0)
                return result;

            for (int back = days - 1; back >= 0; back--)
            {
                string date = today.Date.AddDays(-back).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var day = BuildDay(db, date);
                if (day != null)
                    result.Add(day);
            }
            return result;
        }

        private static List<double> Values(Dictionary<string, MetricSample> samples, string date)
        {
            if (samples == null)
                return new List<double>();
            return samples.Values
                .Where(s => s != null && s.Date == date && s.Value > 0)
                .Select(s => s.Value)
                .ToList();
        }

        private static RingDay BuildDay(SyncDatabase db, string date)
        {
            var day = new RingDay { Date = date };
            bool any = false;

            var steps = (db.Steps ?? new Dictionary<string, StepInterval>()).Values
                .Where(s => s != null && s.Date == date).ToList();
            if (steps.Count > 0)
            {
                day.Steps = steps.Sum(s => s.Steps);
                day.Calories = steps.Sum(s => s.Calories);
                day.DistanceMeters = steps.Sum(s => s.DistanceMeters);
                any = true;
            }

            var hr = Values(db.HeartRate, date);
            if (hr.Count > 0)
            {
                var sorted = hr.OrderBy(v => v).ToList();
                int lowest = Math.Max(1, sorted.Count / 10);
                day.RestingHr = Round(sorted.Take(lowest).Average());
                day.AvgHr = Round(hr.Average());
                day.MaxHr = Round(hr.Max());
                any = true;
            }

            var hrv = Values(db.Hrv, date);
            if (hrv.Count > 0)
            {
                day.HrvAvg = Math.Round(hrv.Average(), 1);
                any = true;
            }

            var stress = Values(db.Stress, date);
            if (stress.Count > 0)
            {
                day.StressAvg = Round(stress.Average());
                day.StressMax = Round(stress.Max());
                any = true;
            }

            var temp = Values(db.SkinTemperature, date);
            if (temp.Count > 0)
            {
                day.SkinTempAvg = Math.Round(temp.Average(), 2);
                any = true;
            }

            var spo2 = Values(db.SpO2, date);
            if (spo2.Count > 0)
            {
                day.Spo2Avg = Math.Round(spo2.Average(), 1);
                day.Spo2Lowest = spo2.Min();
                any = true;
            }

            SleepNight night;
            if (db.Sleep != null && db.Sleep.TryGetValue(date, out night) && night != null
                && (night.TotalMinutes > 0 || night.DeepMinutes + night.LightMinutes + night.RemMinutes > 0))
            {
                day.Sleep = new RingSleep
                {
                    TotalMinutes = night.TotalMinutes > 0 ? night.TotalMinutes : night.DeepMinutes + night.LightMinutes + night.RemMinutes,
                    DeepMinutes = night.DeepMinutes,
                    LightMinutes = night.LightMinutes,
                    RemMinutes = night.RemMinutes,
                    AwakeMinutes = night.AwakeMinutes,
                };
                any = true;
            }

            return any ? day : null;
        }

        private static int Round(double value)
        {
            return (int)Math.Round(value, MidpointRounding.AwayFromZero);
        }

        // --- JSON till POST /api/datasources/haale_ring/ingest ---------------------------------

        public static string ToJson(List<RingDay> days, DeviceInfoData device)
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
                AddNumber(fields, "avg_hr", day.AvgHr);
                AddNumber(fields, "max_hr", day.MaxHr);
                AddNumber(fields, "hrv_avg", day.HrvAvg);
                AddNumber(fields, "stress_avg", day.StressAvg);
                AddNumber(fields, "stress_max", day.StressMax);
                AddNumber(fields, "skin_temp_avg", day.SkinTempAvg);
                AddNumber(fields, "spo2_avg", day.Spo2Avg);
                AddNumber(fields, "spo2_lowest", day.Spo2Lowest);
                if (day.Sleep != null)
                {
                    fields.Add(Pair("sleep", "{"
                        + Pair("total_min", Num(day.Sleep.TotalMinutes)) + ","
                        + Pair("deep_min", Num(day.Sleep.DeepMinutes)) + ","
                        + Pair("light_min", Num(day.Sleep.LightMinutes)) + ","
                        + Pair("rem_min", Num(day.Sleep.RemMinutes)) + ","
                        + Pair("awake_min", Num(day.Sleep.AwakeMinutes)) + "}"));
                }
                sb.Append('{').Append(string.Join(",", fields.ToArray())).Append('}');
            }
            sb.Append(']');
            if (device != null)
            {
                sb.Append(",\"device\":{")
                  .Append(Pair("name", Str(device.Name))).Append(',')
                  .Append(Pair("firmware", Str(device.FirmwareRevision)))
                  .Append('}');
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
