using System;
using System.Collections.Generic;
using OIS.Core;
using OIS.Placement;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace OIS.Scan
{
    /// <summary>
    /// Extracts an axis-aligned rectangular RoomLayout (ois.roomlayout/0.1) from detected ARPlanes
    /// and currently placed furniture instances.
    /// </summary>
    public class PlaneRoomExtractor : MonoBehaviour
    {
        [SerializeField] private ARPlaneManager planeManager;
        [SerializeField] private PlacementController placementController;
        [SerializeField] private WallTinter wallTinter;

        public void Configure(ARPlaneManager planes, PlacementController placement, WallTinter tinter)
        {
            planeManager = planes;
            placementController = placement;
            wallTinter = tinter;
        }

        public RoomLayout ExtractLayout(string sourceKind, string deviceLabel)
        {
            var samples = new List<PlaneSample>();

            if (planeManager != null)
            {
                foreach (ARPlane plane in planeManager.trackables)
                {
                    if (plane == null || plane.trackingState == TrackingState.None) continue;

                    Bounds b = ComputePlaneWorldBounds(plane);
                    bool isFloor = plane.alignment == PlaneAlignment.HorizontalUp;
                    bool isWall = plane.alignment == PlaneAlignment.Vertical;
                    string hex = isWall && wallTinter != null ? wallTinter.GetWallColorHex(plane.trackableId) : "#E8E4DC";

                    samples.Add(new PlaneSample(
                        isFloor,
                        isWall,
                        b.min.x, b.min.y, b.min.z,
                        b.max.x, b.max.y, b.max.z,
                        hex));
                }
            }

            var (floor, walls, elevation, ceilingHeight) = ModelMath.ExtractAxisAlignedRoom(samples);

            var furnitureList = new List<FurnitureInstanceData>();
            if (placementController != null)
            {
                foreach (PlacedFurniture item in placementController.PlacedItems)
                {
                    if (item == null) continue;
                    Vector3 p = item.transform.position;
                    float s = item.CurrentScaleFactor;
                    furnitureList.Add(new FurnitureInstanceData
                    {
                        Id = item.InstanceId,
                        CatalogId = item.Definition != null ? item.Definition.Id : item.name,
                        Source = item.Definition != null ? item.Definition.ExportSourceTag : "stock",
                        Position = new[] { Round3(p.x), Round3(p.y), Round3(p.z) },
                        RotationY = Round3(item.transform.eulerAngles.y),
                        Scale = new[] { Round3(s), Round3(s), Round3(s) }
                    });
                }
            }

            return new RoomLayout
            {
                Schema = "ois.roomlayout/0.1",
                Units = "meters",
                CoordinateSystem = "unity-lh-yup",
                Source = new RoomSource
                {
                    Kind = string.IsNullOrEmpty(sourceKind) ? "xr-simulation" : sourceKind,
                    Device = string.IsNullOrEmpty(deviceLabel) ? "editor" : deviceLabel,
                    CapturedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
                },
                Levels = new List<RoomLevel>
                {
                    new RoomLevel
                    {
                        Id = "L0",
                        Elevation = elevation,
                        CeilingHeight = ceilingHeight,
                        Floor = floor,
                        Walls = walls,
                        Openings = new List<OpeningData>(),
                        Furniture = furnitureList
                    }
                }
            };
        }

        private static Bounds ComputePlaneWorldBounds(ARPlane plane)
        {
            Renderer r = plane.GetComponentInChildren<Renderer>();
            if (r != null && r.bounds.size.sqrMagnitude > 1e-4f)
                return r.bounds;

            Vector2 size = plane.size;
            Vector3 extents = new Vector3(Mathf.Max(0.1f, size.x) * 0.5f, 0.02f, Mathf.Max(0.1f, size.y) * 0.5f);
            Vector3 rotatedExtents = plane.transform.rotation * extents;
            return new Bounds(plane.center, new Vector3(Mathf.Abs(rotatedExtents.x) * 2f, Mathf.Abs(rotatedExtents.y) * 2f, Mathf.Abs(rotatedExtents.z) * 2f));
        }

        private static float Round3(float v) => (float)Math.Round(v, 3);
    }
}
