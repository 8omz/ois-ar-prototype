using System.Collections.Generic;
using NUnit.Framework;
using OIS.Core;

namespace OIS.Tests.EditMode
{
    public class RoomLayoutTests
    {
        [Test]
        public void SerializeAndDeserialize_RoundTripPreservesAllFields()
        {
            var original = new RoomLayout
            {
                Schema = "ois.roomlayout/0.1",
                Units = "meters",
                CoordinateSystem = "unity-lh-yup",
                Source = new RoomSource
                {
                    Kind = "xr-simulation",
                    Device = "editor",
                    CapturedUtc = "2026-12-17T23:45:00Z"
                },
                Levels = new List<RoomLevel>
                {
                    new RoomLevel
                    {
                        Id = "L0",
                        Elevation = 0.0f,
                        CeilingHeight = 2.6f,
                        Floor = new FloorData
                        {
                            Polygon = new List<float[]>
                            {
                                new[] { 0f, 0f },
                                new[] { 4.4f, 0f },
                                new[] { 4.4f, 3.8f },
                                new[] { 0f, 3.8f }
                            }
                        },
                        Walls = new List<WallData>
                        {
                            new WallData { Id = "w1", A = new[] { 0f, 0f }, B = new[] { 4.4f, 0f }, Height = 2.6f, Thickness = 0.1f, Color = "#D4DDD3" }
                        },
                        Openings = new List<OpeningData>
                        {
                            new OpeningData { Type = "door", Wall = "w1", Offset = 1.1f, Width = 0.9f, Height = 2.05f }
                        },
                        Furniture = new List<FurnitureInstanceData>
                        {
                            new FurnitureInstanceData
                            {
                                Id = "f1",
                                CatalogId = "ai_mid_century_armchair",
                                Source = "pre-generated",
                                Position = new[] { 1.2f, 0f, 2.1f },
                                RotationY = 90f,
                                Scale = new[] { 1.1f, 1.1f, 1.1f }
                            }
                        }
                    }
                }
            };

            string json = RoomLayoutSerializer.Serialize(original);
            RoomLayout parsed = RoomLayoutSerializer.Deserialize(json);

            Assert.AreEqual("ois.roomlayout/0.1", parsed.Schema);
            Assert.AreEqual("meters", parsed.Units);
            Assert.AreEqual("unity-lh-yup", parsed.CoordinateSystem);
            Assert.AreEqual("xr-simulation", parsed.Source.Kind);
            Assert.AreEqual(1, parsed.Levels.Count);

            RoomLevel lvl = parsed.Levels[0];
            Assert.AreEqual(4, lvl.Floor.Polygon.Count);
            Assert.AreEqual(1, lvl.Walls.Count);
            Assert.AreEqual("#D4DDD3", lvl.Walls[0].Color);
            Assert.AreEqual(1, lvl.Openings.Count);
            Assert.AreEqual(1, lvl.Furniture.Count);
            Assert.AreEqual("ai_mid_century_armchair", lvl.Furniture[0].CatalogId);
            Assert.AreEqual("pre-generated", lvl.Furniture[0].Source);
            Assert.AreEqual(90f, lvl.Furniture[0].RotationY, 1e-3f);
            Assert.AreEqual(1.1f, lvl.Furniture[0].Scale[0], 1e-3f);
        }

        [Test]
        public void ComputePolygonArea_ReturnsExpectedRectangleArea()
        {
            var rect = new List<float[]>
            {
                new[] { 0f, 0f },
                new[] { 4.4f, 0f },
                new[] { 4.4f, 3.8f },
                new[] { 0f, 3.8f }
            };

            float area = ModelMath.ComputePolygonArea(rect);
            Assert.AreEqual(16.72f, area, 1e-3f);
        }

        [Test]
        public void ExtractAxisAlignedRoom_SelectsLargestFloorAndPreservesWallColors()
        {
            var planes = new List<PlaneSample>
            {
                new PlaneSample(true, false, 0f, 0.75f, 0f, 1f, 0.75f, 0.8f), // small table
                new PlaneSample(true, false, -2f, 0f, -1.5f, 2f, 0f, 2.5f),  // 4m x 4m floor
                new PlaneSample(false, true, -2f, 0f, 2.5f, 2f, 2.6f, 2.5f, "#7FA38D")
            };

            var (floor, walls, elevation, ceilingHeight) = ModelMath.ExtractAxisAlignedRoom(planes);

            Assert.AreEqual(0f, elevation, 1e-3f);
            Assert.AreEqual(2.6f, ceilingHeight, 1e-3f);
            Assert.AreEqual(16.0f, ModelMath.ComputePolygonArea(floor.Polygon), 1e-3f);
            Assert.AreEqual(1, walls.Count);
            Assert.AreEqual("#7FA38D", walls[0].Color);
        }

        [Test]
        public void RoomPresets_LivingRoom_SerializesAndRoundTripsCleanly()
        {
            RoomLayout layout = RoomPresets.CreateTemplateRoom("living_room", "#9FB5A1");
            string json = RoomLayoutSerializer.Serialize(layout);
            RoomLayout parsed = RoomLayoutSerializer.Deserialize(json);

            Assert.AreEqual("ois.roomlayout/0.1", parsed.Schema);
            Assert.AreEqual(1, parsed.Levels.Count);
            Assert.AreEqual(4, parsed.Levels[0].Walls.Count);
            Assert.AreEqual(6, parsed.Levels[0].Furniture.Count);
            Assert.AreEqual("#9FB5A1", parsed.Levels[0].Walls[0].Color);
        }

        [Test]
        public void RoomPresets_ComputeFloorBounds_AndDominantWallColor_AreAccurate()
        {
            RoomLayout layout = RoomPresets.CreateTemplateRoom("home_studio", "#EFECE6");
            RoomLevel lvl = layout.Levels[0];
            lvl.Walls[0].Color = "#9FB5A1";
            lvl.Walls[1].Color = "#9FB5A1";
            lvl.Walls[2].Color = "#9FB5A1";

            var (minX, maxX, minZ, maxZ) = RoomPresets.ComputeFloorBounds(lvl);
            Assert.AreEqual(3.8f, maxX - minX, 1e-3f);
            Assert.AreEqual(3.2f, maxZ - minZ, 1e-3f);
            Assert.AreEqual("#9FB5A1", RoomPresets.GetDominantWallColor(lvl));

            var fallback = RoomPresets.ComputeFloorBounds(new RoomLevel());
            Assert.AreEqual(4.4f, fallback.MaxX - fallback.MinX, 1e-3f);
        }
    }
}
