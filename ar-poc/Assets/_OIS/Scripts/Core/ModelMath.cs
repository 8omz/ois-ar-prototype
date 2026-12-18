using System;
using System.Collections.Generic;

namespace OIS.Core
{
    public readonly struct BoundsSummary
    {
        public float MinX { get; }
        public float MinY { get; }
        public float MinZ { get; }
        public float MaxX { get; }
        public float MaxY { get; }
        public float MaxZ { get; }

        public float SizeX => MaxX - MinX;
        public float SizeY => MaxY - MinY;
        public float SizeZ => MaxZ - MinZ;
        public float CenterX => (MinX + MaxX) * 0.5f;
        public float CenterZ => (MinZ + MaxZ) * 0.5f;

        public BoundsSummary(float minX, float minY, float minZ, float maxX, float maxY, float maxZ)
        {
            MinX = minX;
            MinY = minY;
            MinZ = minZ;
            MaxX = maxX;
            MaxY = maxY;
            MaxZ = maxZ;
        }
    }

    public readonly struct PlaneSample
    {
        public bool IsHorizontalUp { get; }
        public bool IsVertical { get; }
        public float MinX { get; }
        public float MinY { get; }
        public float MinZ { get; }
        public float MaxX { get; }
        public float MaxY { get; }
        public float MaxZ { get; }
        public string ColorHex { get; }

        public PlaneSample(
            bool isHorizontalUp,
            bool isVertical,
            float minX, float minY, float minZ,
            float maxX, float maxY, float maxZ,
            string colorHex = "#E8E4DC")
        {
            IsHorizontalUp = isHorizontalUp;
            IsVertical = isVertical;
            MinX = minX;
            MinY = minY;
            MinZ = minZ;
            MaxX = maxX;
            MaxY = maxY;
            MaxZ = maxZ;
            ColorHex = string.IsNullOrEmpty(colorHex) ? "#E8E4DC" : colorHex;
        }

        public float HorizontalArea => Math.Max(0f, MaxX - MinX) * Math.Max(0f, MaxZ - MinZ);
    }

    /// <summary>
    /// Pure-C# geometric calculations for model normalization and simulated room extraction.
    /// </summary>
    public static class ModelMath
    {
        public static float ComputeUniformScaleForTargetHeight(float currentHeightMeters, float targetHeightMeters)
        {
            if (currentHeightMeters <= 1e-5f || targetHeightMeters <= 1e-5f)
                return 1.0f;
            return targetHeightMeters / currentHeightMeters;
        }

        public static (float OffsetX, float OffsetY, float OffsetZ) ComputeBottomCenterOffset(
            float minY, float centerX, float centerZ, float uniformScale = 1.0f)
        {
            return (-centerX * uniformScale, -minY * uniformScale, -centerZ * uniformScale);
        }

        /// <summary>
        /// Shoelace area in square meters for a 2D [x, z] polygon.
        /// </summary>
        public static float ComputePolygonArea(IReadOnlyList<float[]> polygonXZ)
        {
            if (polygonXZ == null || polygonXZ.Count < 3)
                return 0f;

            double sum = 0.0;
            for (int i = 0; i < polygonXZ.Count; i++)
            {
                float[] a = polygonXZ[i];
                float[] b = polygonXZ[(i + 1) % polygonXZ.Count];
                if (a == null || b == null || a.Length < 2 || b.Length < 2)
                    continue;
                sum += (double)a[0] * b[1] - (double)b[0] * a[1];
            }
            return (float)(Math.Abs(sum) * 0.5);
        }

        /// <summary>
        /// Extracts an axis-aligned rectangular floor and wall set from detected AR planes.
        /// Uses the largest upward-facing horizontal plane as the floor; falls back to a 4m x 3.6m default.
        /// </summary>
        public static (FloorData Floor, List<WallData> Walls, float Elevation, float CeilingHeight) ExtractAxisAlignedRoom(
            IReadOnlyList<PlaneSample> planes)
        {
            PlaneSample? bestFloor = null;
            float bestArea = 0f;
            var verticalPlanes = new List<PlaneSample>();

            if (planes != null)
            {
                for (int i = 0; i < planes.Count; i++)
                {
                    PlaneSample p = planes[i];
                    if (p.IsHorizontalUp)
                    {
                        float area = p.HorizontalArea;
                        if (area > bestArea)
                        {
                            bestArea = area;
                            bestFloor = p;
                        }
                    }
                    else if (p.IsVertical)
                    {
                        verticalPlanes.Add(p);
                    }
                }
            }

            float minX = 0f, maxX = 4.0f, minZ = 0f, maxZ = 3.6f, elevation = 0f;
            if (bestFloor.HasValue && bestArea > 0.05f)
            {
                minX = bestFloor.Value.MinX;
                maxX = bestFloor.Value.MaxX;
                minZ = bestFloor.Value.MinZ;
                maxZ = bestFloor.Value.MaxZ;
                elevation = bestFloor.Value.MinY;
            }

            float ceilingHeight = 2.5f;
            var walls = new List<WallData>();

            if (verticalPlanes.Count > 0)
            {
                float maxDetectedHeight = 0f;
                for (int i = 0; i < verticalPlanes.Count; i++)
                {
                    PlaneSample vp = verticalPlanes[i];
                    float h = Math.Max(0.5f, vp.MaxY - elevation);
                    if (h > maxDetectedHeight) maxDetectedHeight = h;

                    float spanX = vp.MaxX - vp.MinX;
                    float spanZ = vp.MaxZ - vp.MinZ;
                    float[] a;
                    float[] b;
                    if (spanX >= spanZ)
                    {
                        float midZ = (vp.MinZ + vp.MaxZ) * 0.5f;
                        a = new[] { vp.MinX, midZ };
                        b = new[] { vp.MaxX, midZ };
                    }
                    else
                    {
                        float midX = (vp.MinX + vp.MaxX) * 0.5f;
                        a = new[] { midX, vp.MinZ };
                        b = new[] { midX, vp.MaxZ };
                    }

                    walls.Add(new WallData
                    {
                        Id = $"w{i + 1}",
                        A = a,
                        B = b,
                        Height = (float)Math.Round(h, 3),
                        Thickness = 0.1f,
                        Color = vp.ColorHex
                    });
                }
                if (maxDetectedHeight > 1.2f)
                    ceilingHeight = (float)Math.Round(maxDetectedHeight, 3);
            }
            else
            {
                // Derive the 4 enclosing rectangle walls from the floor bounds
                walls.Add(new WallData { Id = "w1", A = new[] { minX, minZ }, B = new[] { maxX, minZ }, Height = ceilingHeight, Thickness = 0.1f, Color = "#E8E4DC" });
                walls.Add(new WallData { Id = "w2", A = new[] { maxX, minZ }, B = new[] { maxX, maxZ }, Height = ceilingHeight, Thickness = 0.1f, Color = "#E8E4DC" });
                walls.Add(new WallData { Id = "w3", A = new[] { maxX, maxZ }, B = new[] { minX, maxZ }, Height = ceilingHeight, Thickness = 0.1f, Color = "#E8E4DC" });
                walls.Add(new WallData { Id = "w4", A = new[] { minX, maxZ }, B = new[] { minX, minZ }, Height = ceilingHeight, Thickness = 0.1f, Color = "#E8E4DC" });
            }

            var floor = new FloorData
            {
                Polygon = new List<float[]>
                {
                    new[] { (float)Math.Round(minX, 3), (float)Math.Round(minZ, 3) },
                    new[] { (float)Math.Round(maxX, 3), (float)Math.Round(minZ, 3) },
                    new[] { (float)Math.Round(maxX, 3), (float)Math.Round(maxZ, 3) },
                    new[] { (float)Math.Round(minX, 3), (float)Math.Round(maxZ, 3) }
                }
            };

            return (floor, walls, (float)Math.Round(elevation, 3), ceilingHeight);
        }
    }
}
