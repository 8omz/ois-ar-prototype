using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using OIS.Catalog;
using OIS.Core;
using OIS.Generation;
using OIS.Placement;
using UnityEngine;

namespace OIS.Scan
{
    /// <summary>
    /// 3D/2D Room Viewer: constructs a bright, architectural 3D room (oak plank floor,
    /// auto-cutaway plaster walls, baseboards, timber window, wall art, dark 2D wall caps, and furniture)
    /// from any ois.roomlayout/0.1 layout or preset.
    /// </summary>
    public class RoomLayoutViewer : MonoBehaviour
    {
        public static readonly Vector3 StudioOrigin = new Vector3(0f, 0f, 40f);

        private sealed class StudioWallSegment
        {
            public StudioSurface Surface;
            public Transform WallTransform;
            public GameObject TrimObject;
            public GameObject TopCapObject;
            public readonly List<GameObject> Decoratives = new List<GameObject>();
            public Vector3 OutwardNormal;
            public float SpanX;
            public float SpanZ;
        }

        [SerializeField] private CatalogService catalogService;
        [SerializeField] private PlacementController placementController;
        [SerializeField] private SelectionController selectionController;

        private readonly List<StudioWallSegment> _walls = new List<StudioWallSegment>();
        private StudioSurface _floorSurface;
        private GameObject _roomRoot;
        private Transform _furnitureRoot;
        private Material _sharedWallMat;
        private Material _sharedFloorMat;
        private Material _sharedAccentMat;
        private Texture2D _oakFloorTex;
        private CancellationTokenSource _loadCts;

        public RoomLayout CurrentLayout { get; private set; }
        public bool HasLoadedRoom => _roomRoot != null && CurrentLayout != null;
        public float RoomWidthMeters { get; private set; } = 5.4f;
        public float RoomDepthMeters { get; private set; } = 4.4f;
        public float RoomHeightMeters { get; private set; } = 2.4f;
        public string ActiveWallHex { get; private set; } = "#EFECE6";
        public string ActiveFloorHex { get; private set; } = "#FFFFFF";
        public Vector3 RoomCenterWorld => StudioOrigin;

        public event Action<RoomLayout> OnRoomLoaded;

        public void Configure(
            CatalogService catalog,
            PlacementController placement,
            SelectionController selection)
        {
            catalogService = catalog;
            placementController = placement;
            selectionController = selection;
        }

        private void OnDestroy()
        {
            _loadCts?.Cancel();
            _loadCts?.Dispose();
        }

        public async Task LoadLayoutAsync(RoomLayout layout, string fallbackFloorHex = "#FFFFFF")
        {
            if (layout == null || layout.Levels == null || layout.Levels.Count == 0)
                layout = RoomPresets.CreateTemplateRoom("living_room");

            _loadCts?.Cancel();
            _loadCts?.Dispose();
            _loadCts = new CancellationTokenSource();
            CancellationToken ct = _loadCts.Token;

            ClearRoom();
            CurrentLayout = layout;

            RoomLevel level = layout.Levels[0];
            var bounds = RoomPresets.ComputeFloorBounds(level);
            RoomWidthMeters = Mathf.Clamp(bounds.MaxX - bounds.MinX, 4.8f, 12f);
            RoomDepthMeters = Mathf.Clamp(bounds.MaxZ - bounds.MinZ, 3.8f, 12f);
            RoomHeightMeters = Mathf.Clamp(level.CeilingHeight > 0.5f ? level.CeilingHeight : 2.35f, 2.20f, 2.45f);

            float cx = (bounds.MinX + bounds.MaxX) * 0.5f;
            float cz = (bounds.MinZ + bounds.MaxZ) * 0.5f;

            ActiveWallHex = RoomPresets.GetDominantWallColor(level, "#EFECE6");
            if (string.IsNullOrEmpty(ActiveFloorHex))
                ActiveFloorHex = fallbackFloorHex;

            EnsureMaterials();

            _roomRoot = new GameObject("OIS_StudioRoomRoot");
            _roomRoot.transform.position = StudioOrigin;

            _furnitureRoot = new GameObject("StudioFurniture").transform;
            _furnitureRoot.SetParent(_roomRoot.transform, false);

            BuildArchitecturalShell();
            BuildStudioLighting();

            if (level.Furniture != null && placementController != null)
            {
                foreach (FurnitureInstanceData item in level.Furniture)
                {
                    if (ct.IsCancellationRequested) break;
                    if (item == null || string.IsNullOrEmpty(item.CatalogId)) continue;

                    FurnitureDefinition def = ResolveCatalogDefinition(item.CatalogId, item.Source);
                    if (def == null) continue;

                    float px = item.Position != null && item.Position.Length > 0 ? item.Position[0] : cx;
                    float pz = item.Position != null && item.Position.Length > 2 ? item.Position[2] : cz;
                    float scale = item.Scale != null && item.Scale.Length > 0 && item.Scale[0] > 0.1f ? item.Scale[0] : 1f;

                    float halfInnerW = RoomWidthMeters * 0.5f - 0.45f;
                    float halfInnerD = RoomDepthMeters * 0.5f - 0.45f;
                    float localX = Mathf.Clamp(px - cx, -halfInnerW, halfInnerW);
                    float localZ = Mathf.Clamp(pz - cz, -halfInnerD, halfInnerD);

                    Vector3 worldPos = StudioOrigin + new Vector3(localX, 0f, localZ);
                    await placementController.PlaceStudioItemAsync(def, worldPos, item.RotationY, scale, _furnitureRoot);
                }
            }

            selectionController?.Deselect();
            OnRoomLoaded?.Invoke(CurrentLayout);
        }

        public void UpdateWallCutaway(WorkspaceViewMode mode, Vector3 cameraWorldPos)
        {
            if (_walls.Count == 0) return;

            Vector3 camDir = (cameraWorldPos - RoomCenterWorld);
            camDir.y = 0f;
            if (camDir.sqrMagnitude > 1e-4f) camDir.Normalize();

            foreach (StudioWallSegment seg in _walls)
            {
                if (seg?.WallTransform == null) continue;

                bool cutaway = mode == WorkspaceViewMode.Orbit3D && Vector3.Dot(seg.OutwardNormal, camDir) > 0.18f;
                float targetHeight = mode == WorkspaceViewMode.TopDown2D ? 0.55f
                    : (cutaway ? 0.14f : RoomHeightMeters);

                Vector3 sc = seg.WallTransform.localScale;
                sc.y = targetHeight;
                seg.WallTransform.localScale = sc;

                Vector3 lp = seg.WallTransform.localPosition;
                lp.y = targetHeight * 0.5f;
                seg.WallTransform.localPosition = lp;

                bool showFullDetails = !cutaway && mode != WorkspaceViewMode.TopDown2D;
                if (seg.TrimObject != null) seg.TrimObject.SetActive(showFullDetails);
                foreach (GameObject dec in seg.Decoratives)
                {
                    if (dec != null) dec.SetActive(showFullDetails);
                }

                if (seg.TopCapObject != null)
                {
                    bool showCap = mode == WorkspaceViewMode.TopDown2D || cutaway;
                    seg.TopCapObject.SetActive(showCap);
                    if (showCap)
                    {
                        Vector3 cp = seg.TopCapObject.transform.localPosition;
                        cp.y = targetHeight + 0.01f;
                        seg.TopCapObject.transform.localPosition = cp;
                    }
                }
            }
        }

        public void SetAllWallsColor(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return;
            ActiveWallHex = hex.Trim();

            foreach (StudioWallSegment seg in _walls)
            {
                if (seg?.Surface != null)
                    seg.Surface.ApplyColor(ActiveWallHex);
            }

            if (CurrentLayout?.Levels != null && CurrentLayout.Levels.Count > 0)
            {
                foreach (WallData w in CurrentLayout.Levels[0].Walls)
                {
                    if (w != null) w.Color = ActiveWallHex;
                }
            }
        }

        public void SetFloorColor(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return;
            ActiveFloorHex = hex.Trim();
            if (_floorSurface != null)
                _floorSurface.ApplyColor(ActiveFloorHex);
        }

        public RoomLayout CaptureCurrentStudioLayout(string projectName)
        {
            float hx = RoomWidthMeters * 0.5f;
            float hz = RoomDepthMeters * 0.5f;
            string wallHex = ActiveWallHex;

            var walls = new List<WallData>();
            if (_walls.Count >= 4)
            {
                walls.Add(new WallData { Id = "w1", A = new[] { -hx, -hz }, B = new[] {  hx, -hz }, Height = RoomHeightMeters, Thickness = 0.12f, Color = _walls[1].Surface.CurrentHex });
                walls.Add(new WallData { Id = "w2", A = new[] {  hx, -hz }, B = new[] {  hx,  hz }, Height = RoomHeightMeters, Thickness = 0.12f, Color = _walls[2].Surface.CurrentHex });
                walls.Add(new WallData { Id = "w3", A = new[] {  hx,  hz }, B = new[] { -hx,  hz }, Height = RoomHeightMeters, Thickness = 0.12f, Color = _walls[0].Surface.CurrentHex });
                walls.Add(new WallData { Id = "w4", A = new[] { -hx,  hz }, B = new[] { -hx, -hz }, Height = RoomHeightMeters, Thickness = 0.12f, Color = _walls[3].Surface.CurrentHex });
            }
            else
            {
                walls.Add(new WallData { Id = "w1", A = new[] { -hx, -hz }, B = new[] {  hx, -hz }, Height = RoomHeightMeters, Thickness = 0.12f, Color = wallHex });
                walls.Add(new WallData { Id = "w2", A = new[] {  hx, -hz }, B = new[] {  hx,  hz }, Height = RoomHeightMeters, Thickness = 0.12f, Color = wallHex });
                walls.Add(new WallData { Id = "w3", A = new[] {  hx,  hz }, B = new[] { -hx,  hz }, Height = RoomHeightMeters, Thickness = 0.12f, Color = wallHex });
                walls.Add(new WallData { Id = "w4", A = new[] { -hx,  hz }, B = new[] { -hx, -hz }, Height = RoomHeightMeters, Thickness = 0.12f, Color = wallHex });
            }

            var furnitureList = new List<FurnitureInstanceData>();
            if (placementController != null)
            {
                foreach (PlacedFurniture item in placementController.StudioItems)
                {
                    if (item == null) continue;
                    Vector3 rel = item.transform.position - StudioOrigin;
                    float s = item.CurrentScaleFactor;
                    furnitureList.Add(new FurnitureInstanceData
                    {
                        Id = item.InstanceId,
                        CatalogId = item.Definition != null ? item.Definition.Id : item.name,
                        Source = item.Definition != null ? item.Definition.ExportSourceTag : "stock",
                        Position = new[] { Round3(rel.x), Round3(rel.y), Round3(rel.z) },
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
                    Kind = "ois-studio-3d",
                    Device = string.IsNullOrWhiteSpace(projectName) ? "studio-editor" : projectName.Trim(),
                    CapturedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
                },
                Levels = new List<RoomLevel>
                {
                    new RoomLevel
                    {
                        Id = "L0",
                        Elevation = 0f,
                        CeilingHeight = RoomHeightMeters,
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
                        Walls = walls,
                        Openings = new List<OpeningData>(),
                        Furniture = furnitureList
                    }
                }
            };
        }

        public void ClearRoom()
        {
            _walls.Clear();
            _floorSurface = null;
            placementController?.ClearStudioItems();

            if (_roomRoot != null)
            {
                Destroy(_roomRoot);
                _roomRoot = null;
                _furnitureRoot = null;
            }
        }

        private void BuildArchitecturalShell()
        {
            float w = RoomWidthMeters;
            float d = RoomDepthMeters;
            float h = RoomHeightMeters;
            float wallT = 0.14f;

            // Floor slab (top flush at local y = 0, textured with oak planks)
            GameObject floorGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floorGo.name = "StudioFloor";
            floorGo.transform.SetParent(_roomRoot.transform, false);
            floorGo.transform.localPosition = new Vector3(0f, -0.04f, 0f);
            floorGo.transform.localScale = new Vector3(w + wallT * 2f, 0.08f, d + wallT * 2f);
            floorGo.GetComponent<Renderer>().sharedMaterial = _sharedFloorMat;
            _floorSurface = floorGo.AddComponent<StudioSurface>();
            _floorSurface.IsWall = false;
            _floorSurface.ApplyColor(ActiveFloorHex);

            StudioWallSegment north = CreateWallSegment("Wall_North",
                new Vector3(0f, h * 0.5f, d * 0.5f + wallT * 0.5f), new Vector3(w + wallT * 2f, h, wallT),
                "w3", Vector3.forward, new Vector3(0f, 0.045f, d * 0.5f - 0.008f), new Vector3(w, 0.09f, 0.016f));

            StudioWallSegment south = CreateWallSegment("Wall_South",
                new Vector3(0f, h * 0.5f, -d * 0.5f - wallT * 0.5f), new Vector3(w + wallT * 2f, h, wallT),
                "w1", Vector3.back, new Vector3(0f, 0.045f, -d * 0.5f + 0.008f), new Vector3(w, 0.09f, 0.016f));

            StudioWallSegment east = CreateWallSegment("Wall_East",
                new Vector3(w * 0.5f + wallT * 0.5f, h * 0.5f, 0f), new Vector3(wallT, h, d),
                "w2", Vector3.right, new Vector3(w * 0.5f - 0.008f, 0.045f, 0f), new Vector3(0.016f, 0.09f, d));

            StudioWallSegment west = CreateWallSegment("Wall_West",
                new Vector3(-w * 0.5f - wallT * 0.5f, h * 0.5f, 0f), new Vector3(wallT, h, d),
                "w4", Vector3.left, new Vector3(-w * 0.5f + 0.008f, 0.045f, 0f), new Vector3(0.016f, 0.09f, d));

            // Add Scandinavian daylight window on North wall + minimalist wall art on East & West walls
            float winZ = d * 0.5f - 0.01f;
            north.Decoratives.Add(CreateDecorBox("StudioWinGlass", new Vector3(0.25f, 1.32f, winZ), new Vector3(Mathf.Min(2.3f, w * 0.45f), 1.65f, 0.02f), "#DCE5DE", unlit: true));
            north.Decoratives.Add(CreateDecorBox("StudioWinFrameTop", new Vector3(0.25f, 2.17f, winZ - 0.01f), new Vector3(Mathf.Min(2.42f, w * 0.47f), 0.07f, 0.03f), "#C4A078"));
            north.Decoratives.Add(CreateDecorBox("StudioWinFrameBot", new Vector3(0.25f, 0.47f, winZ - 0.01f), new Vector3(Mathf.Min(2.42f, w * 0.47f), 0.07f, 0.04f), "#C4A078"));
            north.Decoratives.Add(CreateDecorBox("StudioWinFrameL", new Vector3(0.25f - Mathf.Min(1.18f, w * 0.23f), 1.32f, winZ - 0.01f), new Vector3(0.07f, 1.76f, 0.03f), "#C4A078"));
            north.Decoratives.Add(CreateDecorBox("StudioWinFrameR", new Vector3(0.25f + Mathf.Min(1.18f, w * 0.23f), 1.32f, winZ - 0.01f), new Vector3(0.07f, 1.76f, 0.03f), "#C4A078"));

            float westX = -w * 0.5f + 0.012f;
            west.Decoratives.Add(CreateDecorBox("WestArtFrame", new Vector3(westX, 1.42f, 0.20f), new Vector3(0.025f, 0.85f, 0.65f), "#C4A078"));
            west.Decoratives.Add(CreateDecorBox("WestArtMat", new Vector3(westX + 0.010f, 1.42f, 0.20f), new Vector3(0.016f, 0.76f, 0.56f), "#FAF8F4"));
            west.Decoratives.Add(CreateDecorBox("WestArtSage", new Vector3(westX + 0.016f, 1.42f, 0.20f), new Vector3(0.012f, 0.52f, 0.36f), "#7E9484"));

            float eastX = w * 0.5f - 0.012f;
            east.Decoratives.Add(CreateDecorBox("EastArtFrame", new Vector3(eastX, 1.42f, -0.10f), new Vector3(0.025f, 0.78f, 0.60f), "#C4A078"));
            east.Decoratives.Add(CreateDecorBox("EastArtMat", new Vector3(eastX - 0.010f, 1.42f, -0.10f), new Vector3(0.016f, 0.69f, 0.51f), "#FAF8F4"));
            east.Decoratives.Add(CreateDecorBox("EastArtSand", new Vector3(eastX - 0.016f, 1.42f, -0.10f), new Vector3(0.012f, 0.45f, 0.33f), "#C9B39B"));
        }

        private StudioWallSegment CreateWallSegment(
            string name, Vector3 wallPos, Vector3 wallScale,
            string wallId, Vector3 outwardNormal,
            Vector3 trimPos, Vector3 trimScale)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(_roomRoot.transform, false);
            go.transform.localPosition = wallPos;
            go.transform.localScale = wallScale;
            go.GetComponent<Renderer>().sharedMaterial = _sharedWallMat;

            var surf = go.AddComponent<StudioSurface>();
            surf.IsWall = true;
            surf.WallId = wallId;
            surf.ApplyColor(ActiveWallHex);

            // Baseboard trim
            GameObject trim = CreateDecorBox($"{name}_Trim", trimPos, trimScale, "#FAF8F4");

            // Architectural dark charcoal top-cap for clean cutaway & 2D Top-Down plan edges
            GameObject cap = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cap.name = $"{name}_Cap";
            cap.transform.SetParent(_roomRoot.transform, false);
            cap.transform.localPosition = new Vector3(wallPos.x, wallScale.y + 0.01f, wallPos.z);
            cap.transform.localScale = new Vector3(wallScale.x + 0.005f, 0.02f, wallScale.z + 0.005f);
            cap.GetComponent<Renderer>().sharedMaterial = _sharedAccentMat;
            Collider col = cap.GetComponent<Collider>();
            if (col != null) Destroy(col);
            var capSurf = cap.AddComponent<StudioSurface>();
            capSurf.ApplyColor("#36453C");
            cap.SetActive(false);

            var seg = new StudioWallSegment
            {
                Surface = surf,
                WallTransform = go.transform,
                TrimObject = trim,
                TopCapObject = cap,
                OutwardNormal = outwardNormal,
                SpanX = wallScale.x,
                SpanZ = wallScale.z
            };
            _walls.Add(seg);
            return seg;
        }

        private GameObject CreateDecorBox(string name, Vector3 localPos, Vector3 scale, string hex, bool unlit = false)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(_roomRoot.transform, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            if (unlit)
            {
                Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
                var uMat = new Material(unlitShader);
                ColorUtility.TryParseHtmlString(hex, out Color c);
                uMat.color = c;
                if (uMat.HasProperty("_BaseColor")) uMat.SetColor("_BaseColor", c);
                go.GetComponent<Renderer>().sharedMaterial = uMat;
            }
            else
            {
                go.GetComponent<Renderer>().sharedMaterial = _sharedAccentMat;
                var surf = go.AddComponent<StudioSurface>();
                surf.ApplyColor(hex);
            }

            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            return go;
        }

        private void BuildStudioLighting()
        {
            var keyGo = new GameObject("StudioFillLight");
            keyGo.transform.SetParent(_roomRoot.transform, false);
            keyGo.transform.localPosition = new Vector3(0.3f, RoomHeightMeters + 1.4f, 0.2f);
            Light light = keyGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 14f;
            light.intensity = 0.20f;
            light.color = new Color(1.0f, 0.98f, 0.94f, 1f);
            light.shadows = LightShadows.None;
        }

        private void EnsureMaterials()
        {
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            if (_sharedWallMat == null)
            {
                _sharedWallMat = new Material(litShader) { name = "OIS_StudioWallMat" };
                if (_sharedWallMat.HasProperty("_Smoothness")) _sharedWallMat.SetFloat("_Smoothness", 0.06f);
            }

            if (_sharedAccentMat == null)
            {
                _sharedAccentMat = new Material(litShader) { name = "OIS_StudioAccentMat" };
                if (_sharedAccentMat.HasProperty("_Smoothness")) _sharedAccentMat.SetFloat("_Smoothness", 0.14f);
            }

            if (_oakFloorTex == null)
                _oakFloorTex = Resources.Load<Texture2D>("Materials/OIS_OakFloorTex");

            if (_sharedFloorMat == null)
            {
                _sharedFloorMat = new Material(litShader) { name = "OIS_StudioFloorMat" };
                _sharedFloorMat.mainTexture = _oakFloorTex;
                _sharedFloorMat.mainTextureScale = new Vector2(3f, 3f);
                if (_sharedFloorMat.HasProperty("_BaseMap")) _sharedFloorMat.SetTexture("_BaseMap", _oakFloorTex);
                if (_sharedFloorMat.HasProperty("_Smoothness")) _sharedFloorMat.SetFloat("_Smoothness", 0.12f);
            }
        }

        private FurnitureDefinition ResolveCatalogDefinition(string catalogId, string sourceTag)
        {
            if (catalogService == null) return null;

            foreach (FurnitureDefinition item in catalogService.Items)
            {
                if (item != null && string.Equals(item.Id, catalogId, StringComparison.OrdinalIgnoreCase))
                    return item;
            }

            if (catalogId.StartsWith("ai_", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(sourceTag, "pre-generated", StringComparison.OrdinalIgnoreCase))
            {
                string generatedDir = Path.Combine(Application.streamingAssetsPath, "Generated");
                string manifestPath = Path.Combine(generatedDir, "manifest.json");
                if (File.Exists(manifestPath))
                {
                    try
                    {
                        CachedManifest manifest = JsonConvert.DeserializeObject<CachedManifest>(File.ReadAllText(manifestPath));
                        if (manifest?.items != null)
                        {
                            foreach (CachedManifestEntry entry in manifest.items)
                            {
                                if (entry == null) continue;
                                if (string.Equals(entry.id, catalogId, StringComparison.OrdinalIgnoreCase))
                                {
                                    float h = (entry.targetHeightCm > 0 ? entry.targetHeightCm : 82) / 100f;
                                    string glbFull = Path.Combine(generatedDir, entry.glbFile);
                                    return catalogService.RegisterGeneratedItem(
                                        entry.id,
                                        entry.displayName,
                                        entry.category,
                                        glbFull,
                                        new Vector3(h, h, h),
                                        true,
                                        entry.provider);
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"[OIS] Could not resolve AI catalog entry {catalogId}: {ex.Message}");
                    }
                }
            }

            return null;
        }

        private static float Round3(float v) => (float)Math.Round(v, 3);
    }
}
