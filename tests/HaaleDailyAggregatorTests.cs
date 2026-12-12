using System;
using System.Collections.Generic;
using System.Linq;
using HaaleSync.Gui;

namespace HaaleSync.Tests
{
    public static class HaaleDailyAggregatorTests
    {
        static readonly DateTime Today = new DateTime(2026, 12, 10);

        static void AddSample(Dictionary<string, MetricSample> target, string date, string time, double value)
        {
            target[date + " " + time] = new MetricSample
            {
                Timestamp = date + "T" + time + ":00",
                Date = date,
                Time = time,
                Value = value,
            };
        }

        static SyncDatabase DbWithOneDay()
        {
            var db = new SyncDatabase();
            string d = "2026-12-09";
            // Heart rate: 10 samples, the lowest 10 % (one sample) is the resting HR.
            double[] hr = { 52, 60, 62, 64, 66, 70, 72, 80, 90, 120 };
            for (int i = 0; i < hr.Length; i++)
                AddSample(db.HeartRate, d, (10 + i).ToString("00") + ":00", hr[i]);
            AddSample(db.HeartRate, d, "23:00", 0);               // 0 = no measurement, ignored
            AddSample(db.Hrv, d, "02:00", 40);
            AddSample(db.Hrv, d, "03:00", 50);
            AddSample(db.Stress, d, "10:00", 20);
            AddSample(db.Stress, d, "11:00", 60);
            AddSample(db.SkinTemperature, d, "02:00", 33.0);
            AddSample(db.SkinTemperature, d, "03:00", 33.5);
            AddSample(db.SpO2, d, "02:00", 98);
            AddSample(db.SpO2, d, "03:00", 94);
            db.Steps[d + " 08:00"] = new StepInterval { Date = d, Time = "08:00", Steps = 3000, Calories = 120, DistanceMeters = 2100 };
            db.Steps[d + " 12:00"] = new StepInterval { Date = d, Time = "12:00", Steps = 5000, Calories = 190, DistanceMeters = 3800 };
            db.Sleep[d] = new SleepNight { Date = d, TotalMinutes = 450, DeepMinutes = 80, LightMinutes = 250, RemMinutes = 120, AwakeMinutes = 25 };
            return db;
        }

        [Test]
        public static void SumsStepsCaloriesAndDistancePerDay()
        {
            var day = HaaleDailyAggregator.Aggregate(DbWithOneDay(), 7, Today).Single();
            Assert.Equal("2026-12-09", day.Date);
            Assert.Equal(8000, day.Steps);
            Assert.Equal(310, day.Calories);
            Assert.Equal(5900, day.DistanceMeters);
        }

        [Test]
        public static void HeartRateGivesRestingAverageAndMaxIgnoringZeros()
        {
            var day = HaaleDailyAggregator.Aggregate(DbWithOneDay(), 7, Today).Single();
            Assert.Equal(52, day.RestingHr, "resting");
            Assert.Equal(74, day.AvgHr, "avg");
            Assert.Equal(120, day.MaxHr, "max");
        }

        [Test]
        public static void AveragesHrvStressTemperatureAndSpO2()
        {
            var day = HaaleDailyAggregator.Aggregate(DbWithOneDay(), 7, Today).Single();
            Assert.Near(45, day.HrvAvg, 0.01, "hrv");
            Assert.Equal(40, day.StressAvg, "stress avg");
            Assert.Equal(60, day.StressMax, "stress max");
            Assert.Near(33.25, day.SkinTempAvg, 0.01, "temp");
            Assert.Near(96, day.Spo2Avg, 0.01, "spo2");
            Assert.Near(94, day.Spo2Lowest, 0.01, "spo2 low");
        }

        [Test]
        public static void TakesTheSleepNightOfTheDate()
        {
            var sleep = HaaleDailyAggregator.Aggregate(DbWithOneDay(), 7, Today).Single().Sleep;
            Assert.Equal(450, sleep.TotalMinutes);
            Assert.Equal(80, sleep.DeepMinutes);
            Assert.Equal(25, sleep.AwakeMinutes);
        }

        [Test]
        public static void OnlyTheRequestedDaysUpToTodayOldestFirst()
        {
            var db = DbWithOneDay();
            AddSample(db.HeartRate, "2026-12-10", "08:00", 60);   // today
            AddSample(db.HeartRate, "2026-12-01", "08:00", 60);   // too old for 7 days
            AddSample(db.HeartRate, "2026-12-11", "08:00", 60);   // future (wrong ring clock)
            var days = HaaleDailyAggregator.Aggregate(db, 7, Today);
            Assert.Equal("2026-12-09,2026-12-10", string.Join(",", days.Select(d => d.Date).ToArray()));
        }

        [Test]
        public static void AMetricWithoutSamplesIsLeftOut()
        {
            var db = new SyncDatabase();
            AddSample(db.HeartRate, "2026-12-09", "08:00", 61);
            var day = HaaleDailyAggregator.Aggregate(db, 7, Today).Single();
            Assert.Null(day.Steps, "steps");
            Assert.Null(day.HrvAvg, "hrv");
            Assert.Null(day.Sleep, "sleep");
        }

        [Test]
        public static void PayloadUsesTheServerFieldNames()
        {
            var days = HaaleDailyAggregator.Aggregate(DbWithOneDay(), 7, Today);
            var device = new DeviceInfoData { Name = "HAALE II", FirmwareRevision = "1.2.3" };
            string json = HaaleDailyAggregator.ToJson(days, device);
            Assert.Contains("\"days\":[{\"date\":\"2026-12-09\"", json);
            Assert.Contains("\"steps\":8000", json);
            Assert.Contains("\"distance_m\":5900", json);
            Assert.Contains("\"resting_hr\":52", json);
            Assert.Contains("\"hrv_avg\":45", json);
            Assert.Contains("\"skin_temp_avg\":33.25", json);
            Assert.Contains("\"spo2_lowest\":94", json);
            Assert.Contains("\"sleep\":{\"total_min\":450,\"deep_min\":80,\"light_min\":250,\"rem_min\":120,\"awake_min\":25}", json);
            Assert.Contains("\"device\":{\"name\":\"HAALE II\",\"firmware\":\"1.2.3\"}", json);
        }

        [Test]
        public static void PayloadLeavesOutMissingValues()
        {
            var db = new SyncDatabase();
            AddSample(db.HeartRate, "2026-12-09", "08:00", 61);
            string json = HaaleDailyAggregator.ToJson(HaaleDailyAggregator.Aggregate(db, 7, Today), null);
            Assert.False(json.Contains("\"steps\""), "steps left out");
            Assert.False(json.Contains("\"sleep\""), "sleep left out");
        }

        [Test]
        public static void SleepTotalIsDeepLightAndRemWithoutAwake()
        {
            var db = DbWithOneDay();
            db.Sleep["2026-12-09"] = new SleepNight
            {
                Date = "2026-12-09",
                TotalMinutes = 475, // ringens total inkluderar vaken tid
                DeepMinutes = 80,
                LightMinutes = 250,
                RemMinutes = 120,
                AwakeMinutes = 25,
            };

            var sleep = HaaleDailyAggregator.Aggregate(db, 7, Today).Single().Sleep;
            Assert.Equal(450, sleep.TotalMinutes, "total = djup + lätt + REM");
        }

        [Test]
        public static void SleepWithOnlyAwakeMinutesIsLeftOut()
        {
            var db = new SyncDatabase();
            AddSample(db.HeartRate, "2026-12-09", "08:00", 61);
            db.Sleep["2026-12-09"] = new SleepNight { Date = "2026-12-09", TotalMinutes = 20, AwakeMinutes = 20 };

            var day = HaaleDailyAggregator.Aggregate(db, 7, Today).Single();
            Assert.Null(day.Sleep, "sleep");
            Assert.False(HaaleDailyAggregator.ToJson(new List<RingDay> { day }, null).Contains("\"sleep\""), "sleep left out");
        }

        [Test]
        public static void OutOfRangeValuesAreIgnored()
        {
            var db = new SyncDatabase();
            AddSample(db.HeartRate, "2026-12-09", "08:00", 300);
            AddSample(db.Hrv, "2026-12-09", "02:00", 500);
            AddSample(db.Stress, "2026-12-09", "10:00", 120);
            AddSample(db.SkinTemperature, "2026-12-09", "02:00", 50);
            AddSample(db.SpO2, "2026-12-09", "02:00", 120);
            db.Steps["2026-12-09 08:00"] = new StepInterval { Date = "2026-12-09", Time = "08:00", Steps = 100 };

            var day = HaaleDailyAggregator.Aggregate(db, 7, Today).Single();
            Assert.Null(day.RestingHr, "hr");
            Assert.Null(day.HrvAvg, "hrv");
            Assert.Null(day.StressAvg, "stress");
            Assert.Null(day.SkinTempAvg, "temp");
            Assert.Null(day.Spo2Avg, "spo2");
        }

        [Test]
        public static void LogsFilteredOutOfRangeValues()
        {
            var db = new SyncDatabase();
            AddSample(db.HeartRate, "2026-12-09", "08:00", 61);
            AddSample(db.Hrv, "2026-12-09", "02:00", 500);
            AddSample(db.Stress, "2026-12-09", "10:00", 0);
            AddSample(db.Stress, "2026-12-09", "11:00", 120);
            AddSample(db.SpO2, "2026-12-09", "02:00", 120);

            var log = new List<string>();
            HaaleDailyAggregator.Aggregate(db, 7, Today, log.Add);
            string text = string.Join("\n", log);

            Assert.Contains("utanför tillåtet intervall", text);
            Assert.Contains("HRV: 1", text);
            Assert.Contains("stress: 1", text);
            Assert.Contains("SpO2: 1", text);
        }

        [Test]
        public static void LogsSuspiciousHrvButKeepsTheValue()
        {
            var db = new SyncDatabase();
            AddSample(db.Hrv, "2026-12-09", "02:00", 250);

            var log = new List<string>();
            var day = HaaleDailyAggregator.Aggregate(db, 7, Today, log.Add).Single();

            Assert.Near(250, day.HrvAvg, 0.01, "hrv");
            string text = string.Join("\n", log);
            Assert.Contains("misstänkt högt", text);
            Assert.Contains("250", text);
        }

        [Test]
        public static void LogsNightWithoutRealSleep()
        {
            var db = new SyncDatabase();
            AddSample(db.HeartRate, "2026-12-09", "08:00", 61);
            db.Sleep["2026-12-09"] = new SleepNight { Date = "2026-12-09", TotalMinutes = 20, AwakeMinutes = 20 };

            var log = new List<string>();
            HaaleDailyAggregator.Aggregate(db, 7, Today, log.Add);

            Assert.Contains("saknar faktisk sömn", string.Join("\n", log));
        }

        [Test]
        public static void HeartRateIncludesMinHrInDayAndJson()
        {
            var days = HaaleDailyAggregator.Aggregate(DbWithOneDay(), 7, Today);
            var day = days.Single();
            Assert.Equal(52, day.MinHr, "min_hr");

            string json = HaaleDailyAggregator.ToJson(days, null);
            Assert.Contains("\"min_hr\":52", json);
        }

        [Test]
        public static void StressSamplesProduceZoneDurationsInMinutes()
        {
            var db = new SyncDatabase();
            string d = "2026-12-09";
            AddSample(db.Stress, d, "08:00", 20);  // rest (1-25) -> 30 min
            AddSample(db.Stress, d, "08:30", 25);  // rest (1-25) -> 30 min (total 60)
            AddSample(db.Stress, d, "09:00", 40);  // low (26-50) -> 30 min
            AddSample(db.Stress, d, "09:30", 65);  // medium (51-75) -> 30 min
            AddSample(db.Stress, d, "10:00", 85);  // high (76-100) -> 30 min

            var days = HaaleDailyAggregator.Aggregate(db, 7, Today);
            var day = days.Single();
            Assert.Equal(60, day.StressRestMinutes, "rest");
            Assert.Equal(30, day.StressLowMinutes, "low");
            Assert.Equal(30, day.StressMediumMinutes, "medium");
            Assert.Equal(30, day.StressHighMinutes, "high");

            string json = HaaleDailyAggregator.ToJson(days, null);
            Assert.Contains("\"stress_rest_min\":60", json);
            Assert.Contains("\"stress_low_min\":30", json);
            Assert.Contains("\"stress_medium_min\":30", json);
            Assert.Contains("\"stress_high_min\":30", json);
        }

        [Test]
        public static void SleepExtractsBedtimeWakeTimeAwakeCountAndSegmentsFromRawHex()
        {
            var db = new SyncDatabase();
            string d = "2026-12-09";
            db.Sleep[d] = new SleepNight
            {
                Date = d,
                TotalMinutes = 522,
                DeepMinutes = 112,
                LightMinutes = 289,
                RemMinutes = 121,
                AwakeMinutes = 15,
                // Real header from HAALE II: start=0x0551 (1361 -> 22:41), end=0x01CA (458 -> 07:38)
                RawHex = "00-34-51-05-CA-01-02-26-05-04-03-27-05-07",
                Segments = new List<SleepSegment>
                {
                    new SleepSegment { Stage = "Light", StageCode = 2, DurationMinutes = 38 },
                    new SleepSegment { Stage = "Awake", StageCode = 5, DurationMinutes = 4 },
                    new SleepSegment { Stage = "Deep", StageCode = 3, DurationMinutes = 39 },
                    new SleepSegment { Stage = "Awake", StageCode = 5, DurationMinutes = 7 },
                },
            };

            var days = HaaleDailyAggregator.Aggregate(db, 7, Today);
            var sleep = days.Single().Sleep;
            Assert.Equal("22:41", sleep.Bedtime, "bedtime");
            Assert.Equal("07:38", sleep.WakeTime, "wake_time");
            Assert.Equal(2, sleep.AwakeCount, "awake_count");
            Assert.Equal(4, sleep.Segments.Count, "segments");

            string json = HaaleDailyAggregator.ToJson(days, null);
            Assert.Contains("\"bedtime\":\"22:41\"", json);
            Assert.Contains("\"wake_time\":\"07:38\"", json);
            Assert.Contains("\"awake_count\":2", json);
            Assert.Contains("\"segments\":[{\"stage\":\"Light\",\"min\":38}", json);
        }

        [Test]
        public static void PayloadIncludesDeviceBatteryAndSyncTimestamp()
        {
            var db = DbWithOneDay();
            db.LastSyncedAt = "2026-12-09 21:15:00";
            db.Device = new DeviceInfoData
            {
                Name = "HAALE II",
                MacAddress = "32:32:43:33:BA:05",
                HardwareRevision = "RT01HI_V1.0",
                FirmwareRevision = "RT01HI_1.00.08_251217",
            };
            db.Battery = new BatteryData
            {
                Percent = 87,
                Charging = false,
                MeasuredAt = "2026-12-09T21:15:00",
            };

            var days = HaaleDailyAggregator.Aggregate(db, 7, Today);
            string json = HaaleDailyAggregator.ToJson(days, db.Device, db.Battery, db.LastSyncedAt);
            Assert.Contains("\"name\":\"HAALE II\"", json);
            Assert.Contains("\"firmware\":\"RT01HI_1.00.08_251217\"", json);
            Assert.Contains("\"hardware\":\"RT01HI_V1.0\"", json);
            Assert.Contains("\"mac\":\"32:32:43:33:BA:05\"", json);
            Assert.Contains("\"battery_pct\":87", json);
            Assert.Contains("\"charging\":false", json);
            Assert.Contains("\"battery_measured_at\":\"2026-12-09T21:15:00\"", json);
            Assert.Contains("\"last_synced_at\":\"2026-12-09 21:15:00\"", json);
        }
    }
}
