using System.Collections.Generic;

namespace OIS.Core
{
    public class RoomLayout
    {
        public string Schema { get; set; } = "ois.roomlayout/0.1";
        public string Units { get; set; } = "meters";
        public string CoordinateSystem { get; set; } = "unity-lh-yup";
        public RoomSource Source { get; set; } = new RoomSource();
        public List<RoomLevel> Levels { get; set; } = new List<RoomLevel>();
    }

    public class RoomSource
    {
        public string Kind { get; set; } = "xr-simulation";
        public string Device { get; set; } = "editor";
        public string CapturedUtc { get; set; } = "";
    }

    public class RoomLevel
    {
        public string Id { get; set; } = "L0";
        public float Elevation { get; set; }
        public float CeilingHeight { get; set; } = 2.5f;
        public FloorData Floor { get; set; } = new FloorData();
        public List<WallData> Walls { get; set; } = new List<WallData>();
        public List<OpeningData> Openings { get; set; } = new List<OpeningData>();
        public List<FurnitureInstanceData> Furniture { get; set; } = new List<FurnitureInstanceData>();
    }

    public class FloorData
    {
        public List<float[]> Polygon { get; set; } = new List<float[]>();
    }

    public class WallData
    {
        public string Id { get; set; } = "";
        public float[] A { get; set; } = new float[2];
        public float[] B { get; set; } = new float[2];
        public float Height { get; set; } = 2.5f;
        public float Thickness { get; set; } = 0.1f;
        public string Color { get; set; } = "#E8E4DC";
    }

    public class OpeningData
    {
        public string Type { get; set; } = "door";
        public string Wall { get; set; } = "";
        public float Offset { get; set; }
        public float Width { get; set; } = 0.9f;
        public float Height { get; set; } = 2.0f;
    }

    public class FurnitureInstanceData
    {
        public string Id { get; set; } = "";
        public string CatalogId { get; set; } = "";
        public string Source { get; set; } = "stock";
        public float[] Position { get; set; } = new float[3];
        public float RotationY { get; set; }
        public float[] Scale { get; set; } = new[] { 1f, 1f, 1f };
    }
}
