using System;
using System.Collections.Generic;

namespace OIS.Core
{
    /// <summary>
    /// Parametric interior room templates and room-geometry query helpers for the 3D/2D Room Viewer.
    /// Pure C# (no Unity dependencies) so logic is covered by EditMode tests.
    /// </summary>
    public static class RoomPresets
    {
        public static RoomLayout CreateTemplateRoom(string templateId, string wallHex = "#EFECE6")
        {
            string color = string.IsNullOrEmpty(wallHex) ? "#EFECE6" : wallHex;
            float width = 4.8f;
            float depth = 3.8f;
            float height = 2.6f;
            var furniture = new List<FurnitureInstanceData>();

            string key = (templateId ?? "living_room").Trim().ToLowerInvariant();
            if (key == "home_studio" || key == "studio")
            {
                width = 3.8f;
                depth = 3.2f;
                height = 2.5f;
                furniture.Add(new FurnitureInstanceData
                {
                    Id = "f1", CatalogId = "work_desk", Source = "stock",
                    Position = new[] { 0.0f, 0f, 1.05f }, RotationY = 0f, Scale = new[] { 1f, 1f, 1f }
                });
                furniture.Add(new FurnitureInstanceData
                {
                    Id = "f2", CatalogId = "armchair_modern", Source = "stock",
                    Position = new[] { 0.0f, 0f, 0.25f }, RotationY = 180f, Scale = new[] { 1f, 1f, 1f }
                });
                furniture.Add(new FurnitureInstanceData
                {
                    Id = "f3", CatalogId = "bookcase_open", Source = "stock",
                    Position = new[] { -1.35f, 0f, -0.55f }, RotationY = 90f, Scale = new[] { 1f, 1f, 1f }
                });
                furniture.Add(new FurnitureInstanceData
                {
                    Id = "f4", CatalogId = "potted_plant", Source = "stock",
                    Position = new[] { 1.30f, 0f, 1.05f }, RotationY = 15f, Scale = new[] { 1f, 1f, 1f }
                });
            }
            else if (key == "empty_room" || key == "empty")
            {
                width = 4.4f;
                depth = 3.6f;
                height = 2.5f;
            }
            else
            {
                // Default: sunlit Scandinavian Living Room
                width = 5.4f;
                depth = 4.4f;
                height = 2.4f;
                furniture.Add(new FurnitureInstanceData
                {
                    Id = "f1", CatalogId = "area_rug", Source = "stock",
                    Position = new[] { 0.0f, 0f, 0.25f }, RotationY = 0f, Scale = new[] { 1.15f, 1f, 1.15f }
                });
                furniture.Add(new FurnitureInstanceData
                {
                    Id = "f2", CatalogId = "sofa_modern", Source = "stock",
                    Position = new[] { 0.0f, 0f, 1.25f }, RotationY = 0f, Scale = new[] { 1f, 1f, 1f }
                });
                furniture.Add(new FurnitureInstanceData
                {
                    Id = "f3", CatalogId = "coffee_table", Source = "stock",
                    Position = new[] { 0.0f, 0f, 0.15f }, RotationY = 0f, Scale = new[] { 1f, 1f, 1f }
                });
                furniture.Add(new FurnitureInstanceData
                {
                    Id = "f4", CatalogId = "armchair_modern", Source = "stock",
                    Position = new[] { 1.35f, 0f, 0.10f }, RotationY = 65f, Scale = new[] { 1f, 1f, 1f }
                });
                furniture.Add(new FurnitureInstanceData
                {
                    Id = "f5", CatalogId = "floor_lamp", Source = "stock",
                    Position = new[] { -1.35f, 0f, 1.20f }, RotationY = 30f, Scale = new[] { 1f, 1f, 1f }
                });
                furniture.Add(new FurnitureInstanceData
                {
                    Id = "f6", CatalogId = "potted_plant", Source = "stock",
                    Position = new[] { 1.55f, 0f, 1.25f }, RotationY = 0f, Scale = new[] { 1f, 1f, 1f }
                });
            }

            float hx = width * 0.5f;
            float hz = depth * 0.5f;

            return new RoomLayout
            {
                Schema = "ois.roomlayout/0.1",
                Units = "meters",
                CoordinateSystem = "unity-lh-yup",
                Source = new RoomSource
                {
                    Kind = "ois-template",
                    Device = "3d-designer",
                    CapturedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
                },
                Levels = new List<RoomLevel>
                {
                    new RoomLevel
                    {
                        Id = "L0",
                        Elevation = 0f,
                        CeilingHeight = height,
                        Floor = new FloorData
                        {
                            Polygon = new List<float[]>
                            {
                                new[] { -hx, -hz },
                                new[] {  hx, -hz },
                                new[] {  hx,  hz },
                                new[] { -hx,  hz }
                            }
                        },
                        Walls = new List<WallData>
                        {
                            new WallData { Id = "w1", A = new[] { -hx, -hz }, B = new[] {  hx, -hz }, Height = height, Thickness = 0.12f, Color = color },
                            new WallData { Id = "w2", A = new[] {  hx, -hz }, B = new[] {  hx,  hz }, Height = height, Thickness = 0.12f, Color = color },
                            new WallData { Id = "w3", A = new[] {  hx,  hz }, B = new[] { -hx,  hz }, Height = height, Thickness = 0.12f, Color = color },
                            new WallData { Id = "w4", A = new[] { -hx,  hz }, B = new[] { -hx, -hz }, Height = height, Thickness = 0.12f, Color = color }
                        },
                        Openings = new List<OpeningData>(),
                        Furniture = furniture
                    }
                }
            };
        }

        public static (float MinX, float MaxX, float MinZ, float MaxZ) ComputeFloorBounds(RoomLevel level)
        {
            if (level?.Floor?.Polygon == null || level.Floor.Polygon.Count == 0)
                return (-2.2f, 2.2f, -1.8f, 1.8f);

            float minX = float.MaxValue, maxX = float.MinValue;
            float minZ = float.MaxValue, maxZ = float.MinValue;
            int validCount = 0;

            foreach (float[] pt in level.Floor.Polygon)
            {
                if (pt == null || pt.Length < 2) continue;
                if (pt[0] < minX) minX = pt[0];
                if (pt[0] > maxX) maxX = pt[0];
                if (pt[1] < minZ) minZ = pt[1];
                if (pt[1] > maxZ) maxZ = pt[1];
                validCount++;
            }

            if (validCount < 2 || (maxX - minX) < 0.5f || (maxZ - minZ) < 0.5f)
                return (-2.2f, 2.2f, -1.8f, 1.8f);

            return (minX, maxX, minZ, maxZ);
        }

        public static string GetDominantWallColor(RoomLevel level, string fallbackHex = "#EFECE6")
        {
            if (level?.Walls == null || level.Walls.Count == 0)
                return fallbackHex;

            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            string bestHex = fallbackHex;
            int bestCount = 0;

            foreach (WallData w in level.Walls)
            {
                if (w == null || string.IsNullOrWhiteSpace(w.Color)) continue;
                string key = w.Color.Trim();
                int c = counts.TryGetValue(key, out int prev) ? prev + 1 : 1;
                counts[key] = c;
                if (c > bestCount)
                {
                    bestCount = c;
                    bestHex = key;
                }
            }

            return bestHex;
        }
    }
}
