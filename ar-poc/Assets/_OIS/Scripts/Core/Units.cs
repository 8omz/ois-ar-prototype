using System;
using System.Globalization;

namespace OIS.Core
{
    /// <summary>
    /// Unit conversions and scale clamp helpers. All internal values are meters.
    /// </summary>
    public static class Units
    {
        public const float MinScaleFactor = 0.5f;
        public const float MaxScaleFactor = 2.0f;

        public static float MetersToCm(float meters) => meters * 100f;

        public static float CmToMeters(float cm) => cm / 100f;

        public static float ClampScale(float factor, float min = MinScaleFactor, float max = MaxScaleFactor)
        {
            if (float.IsNaN(factor) || float.IsInfinity(factor))
                return 1.0f;
            if (factor < min) return min;
            if (factor > max) return max;
            return factor;
        }

        public static string FormatDimensionsCm(float widthMeters, float depthMeters, float heightMeters)
        {
            int w = (int)Math.Round(Math.Max(0f, MetersToCm(widthMeters)));
            int d = (int)Math.Round(Math.Max(0f, MetersToCm(depthMeters)));
            int h = (int)Math.Round(Math.Max(0f, MetersToCm(heightMeters)));
            return string.Format(CultureInfo.InvariantCulture, "{0} x {1} x {2} cm", w, d, h);
        }
    }
}
