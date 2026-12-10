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
    }
}
