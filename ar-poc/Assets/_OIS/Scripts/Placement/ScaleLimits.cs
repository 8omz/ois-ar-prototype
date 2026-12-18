using OIS.Core;

namespace OIS.Placement
{
    public static class ScaleLimits
    {
        public const float MinFactor = Units.MinScaleFactor;
        public const float MaxFactor = Units.MaxScaleFactor;

        public static float Clamp(float factor) => Units.ClampScale(factor, MinFactor, MaxFactor);
    }
}
