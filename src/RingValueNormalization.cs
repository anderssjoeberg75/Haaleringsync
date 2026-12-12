using System;

namespace HaaleSync.Gui
{
    /// <summary>
    /// Räknar om värden från ringens egna skalor till de enheter RoburformaAI tar emot.
    /// </summary>
    public static class RingValueNormalization
    {
        /// <summary>
        /// Ringen rapporterar kalorier i hundradels kcal i 0x43-paketen (t.ex. 1388 för
        /// 254 steg), medan API:t vill ha aktiva kcal som heltal per dag.
        /// </summary>
        public const double RingCaloriesPerKcal = 100.0;

        public static double ActiveCaloriesFromRing(int rawValue)
        {
            return rawValue <= 0 ? 0 : rawValue / RingCaloriesPerKcal;
        }
    }
}
