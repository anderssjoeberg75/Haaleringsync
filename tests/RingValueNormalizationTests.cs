using System;
using System.Linq;
using HaaleSync.Gui;

namespace HaaleSync.Tests
{
    public static class RingValueNormalizationTests
    {
        [Test]
        public static void RingCaloriesAreHundredthsOfAKcal()
        {
            Assert.Near(13.88, RingValueNormalization.ActiveCaloriesFromRing(1388), 0.001, "1388");
            Assert.Near(13.68, RingValueNormalization.ActiveCaloriesFromRing(1368), 0.001, "1368");
            Assert.Near(0, RingValueNormalization.ActiveCaloriesFromRing(0), 0.001, "0");
        }

        [Test]
        public static void AggregatedCaloriesAreRoundedOnce()
        {
            var db = new SyncDatabase();
            db.Steps["2026-12-09 18:00"] = new StepInterval
            {
                Date = "2026-12-09",
                Time = "18:00",
                Steps = 254,
                Calories = RingValueNormalization.ActiveCaloriesFromRing(1388),
            };
            db.Steps["2026-12-09 19:00"] = new StepInterval
            {
                Date = "2026-12-09",
                Time = "19:00",
                Steps = 246,
                Calories = RingValueNormalization.ActiveCaloriesFromRing(1368),
            };

            var day = HaaleDailyAggregator.Aggregate(db, 1, new DateTime(2026, 12, 9)).Single();
            Assert.Equal(28, day.Calories, "13,88 + 13,68 = 27,56 -> 28");
        }
    }
}
