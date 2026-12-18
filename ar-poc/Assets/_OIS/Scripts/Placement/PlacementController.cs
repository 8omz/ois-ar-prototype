using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using OIS.Catalog;
using OIS.Generation;
using OIS.Scan;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace OIS.Placement
{
    /// <summary>
    /// Tap-to-place stock or AI GLB furniture on horizontal AR planes, select existing items,
    /// and drag selected items constrained to detected floor/horizontal planes.
    /// </summary>
    public class PlacementController : MonoBehaviour
    {
        [SerializeField] private ARRaycastManager raycastManager;
        [SerializeField] private ARPlaneManager planeManager;
        [SerializeField] private CatalogService catalogService;
        [SerializeField] private SelectionController selectionController;
        [SerializeField] private GlbLoader glbLoader;
        [SerializeField] private Camera arCamera;
        [SerializeField] private CameraViewController viewController;
        [SerializeField] private RoomLayoutViewer roomViewer;

        private readonly List<ARRaycastHit> _hits = new List<ARRaycastHit>();
        private readonly List<PlacedFurniture> _placedItems = new List<PlacedFurniture>();
        private readonly List<PlacedFurniture> _studioItems = new List<PlacedFurniture>();

        private int _nextInstanceNumber = 1;
        private bool _isDragging;
        private bool _isCatalogDragging;
        private bool _pendingEmptyTap;
        private Vector2 _pointerDownPos;
        private PlacedFurniture _catalogDraggedItem;
        private bool _isSpawning;
        private bool _wallPaintMode;
        private GameObject _placementReticle;

        public bool IsDraggingItem => _isDragging || _isCatalogDragging;

        public IReadOnlyList<PlacedFurniture> PlacedItems
        {
            get
            {
                if (IsStudioMode) return StudioItems;
                _placedItems.RemoveAll(item => item == null);
                return _placedItems;
            }
        }

        public IReadOnlyList<PlacedFurniture> ARPlacedItems
        {
            get
            {
                _placedItems.RemoveAll(item => item == null);
                return _placedItems;
            }
        }

        public IReadOnlyList<PlacedFurniture> StudioItems
        {
            get
            {
                _studioItems.RemoveAll(item => item == null);
                return _studioItems;
            }
        }

        public bool IsStudioMode => viewController != null && viewController.CurrentMode != WorkspaceViewMode.ARScan;

        public void ClearStudioItems()
        {
            _studioItems.Clear();
        }

        public bool WallPaintMode
        {
            get => _wallPaintMode;
            set => _wallPaintMode = value;
        }

        public event Action<string> OnStatusMessage;

        public void Configure(
            ARRaycastManager raycast,
            ARPlaneManager planes,
            CatalogService catalog,
            SelectionController selection,
            GlbLoader loader,
            Camera cam)
        {
            raycastManager = raycast;
            planeManager = planes;
            catalogService = catalog;
            selectionController = selection;
            glbLoader = loader;
            arCamera = cam;
        }

        public void ConfigureStudio(CameraViewController vc, RoomLayoutViewer viewer)
        {
            viewController = vc;
            roomViewer = viewer;
        }

        private void Awake()
        {
            if (arCamera == null) arCamera = Camera.main;
        }

        private void Update()
        {
            if (_wallPaintMode || _isSpawning)
            {
                if (_placementReticle != null) _placementReticle.SetActive(false);
                return;
            }

            if (_isCatalogDragging)
            {
                if (_placementReticle != null) _placementReticle.SetActive(false);
                return;
            }

            Pointer pointer = Pointer.current;
            if (pointer == null) return;

            var press = pointer.press;
            Vector2 screenPos = pointer.position.ReadValue();
            bool overUI = IsPointerOverUI();

            UpdateReticle(screenPos, overUI);

            if (press.wasPressedThisFrame)
            {
                if (overUI) return;
                HandlePointerDown(screenPos);
            }
            else if (_isDragging && press.isPressed)
            {
                HandleDrag(screenPos);
            }
            else if (_isDragging && press.wasReleasedThisFrame)
            {
                _isDragging = false;
                if (selectionController?.Selected != null)
                {
                    var item = selectionController.Selected;
                    OnStatusMessage?.Invoke($"Placed {(item.Definition != null ? item.Definition.DisplayName : "item")} — drag to move.");
                }
            }
            else if (_pendingEmptyTap && press.isPressed)
            {
                if (Vector2.Distance(screenPos, _pointerDownPos) > 12f)
                    _pendingEmptyTap = false; // User is orbiting/panning the camera
            }
            else if (_pendingEmptyTap && press.wasReleasedThisFrame)
            {
                _pendingEmptyTap = false;
                HandleEmptyFloorTap(screenPos);
            }
        }

        private void UpdateReticle(Vector2 screenPos, bool overUI)
        {
            if (overUI || _isDragging)
            {
                if (_placementReticle != null) _placementReticle.SetActive(false);
                return;
            }

            if (TryGetPlacementPose(screenPos, out Pose pose))
            {
                if (_placementReticle == null)
                {
                    _placementReticle = new GameObject("OIS_PlacementReticle");
                    _placementReticle.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                    _placementReticle.transform.localScale = new Vector3(0.42f, 0.42f, 1f);
                    _placementReticle.AddComponent<MeshFilter>().sharedMesh = PlacedFurniture.BuildQuadMesh();
                    var mr = _placementReticle.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = PlacedFurniture.CreateRingMaterial(new Color32(67, 89, 74, 175));
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                _placementReticle.transform.position = pose.position + new Vector3(0f, 0.012f, 0f);
                _placementReticle.SetActive(true);
            }
            else if (_placementReticle != null)
            {
                _placementReticle.SetActive(false);
            }
        }

        private bool IsPointerOverUI()
        {
            return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        }

        private Camera ActiveCamera
        {
            get
            {
                if (viewController != null && viewController.ActiveCamera != null)
                    return viewController.ActiveCamera;
                return arCamera != null ? arCamera : Camera.main;
            }
        }

        private void HandlePointerDown(Vector2 screenPos)
        {
            Camera cam = ActiveCamera;
            if (cam == null) return;

            // 1. Check if user grabbed an existing placed item (with touch-friendly sphere fallback)
            Ray ray = cam.ScreenPointToRay(screenPos);
            PlacedFurniture hitFurniture = null;
            if (Physics.Raycast(ray, out RaycastHit hit, 50f))
            {
                hitFurniture = hit.collider.GetComponentInParent<PlacedFurniture>();
            }
            else if (Physics.SphereCast(ray, 0.09f, out RaycastHit sphereHit, 50f))
            {
                hitFurniture = sphereHit.collider.GetComponentInParent<PlacedFurniture>();
            }

            if (hitFurniture != null)
            {
                selectionController?.Select(hitFurniture);
                _isDragging = true;
                _pendingEmptyTap = false;
                OnStatusMessage?.Invoke($"Moving {(hitFurniture.Definition != null ? hitFurniture.Definition.DisplayName : "item")}...");
                return;
            }

            // Defer empty-floor tap until release so 1-finger drag can orbit/pan cleanly
            _pointerDownPos = screenPos;
            _pendingEmptyTap = true;
        }

        private void HandleEmptyFloorTap(Vector2 screenPos)
        {
            if (selectionController != null && selectionController.Selected != null)
            {
                selectionController.Deselect();
                OnStatusMessage?.Invoke("Tap + Furniture to place, or tap any item to move.");
                return;
            }

            if (!TryGetPlacementPose(screenPos, out Pose pose))
            {
                OnStatusMessage?.Invoke(IsStudioMode
                    ? "Tap the room floor or drag from + Furniture to place."
                    : "Aim at a floor plane or tap + Furniture to place.");
                return;
            }

            FurnitureDefinition active = catalogService != null ? catalogService.ActiveItem : null;
            if (active == null)
            {
                OnStatusMessage?.Invoke("Tap + Furniture to pick or drag an item.");
                return;
            }

            _ = SpawnItemAsync(active, pose);
        }

        public async System.Threading.Tasks.Task BeginCatalogDragAsync(FurnitureDefinition def, Vector2 screenPos)
        {
            if (def == null) return;
            _wallPaintMode = false;
            _pendingEmptyTap = false;
            _isCatalogDragging = true;
            _catalogDraggedItem = null;
            catalogService?.SelectItem(def);

            Pose pose = TryGetPlacementPose(screenPos, out Pose hitPose) ? hitPose : GetFallbackCenterPose();
            PlacedFurniture spawned = await PlaceAtPoseAsync(def, pose);
            if (_isCatalogDragging && spawned != null)
            {
                _catalogDraggedItem = spawned;
                selectionController?.Select(spawned);
                OnStatusMessage?.Invoke($"Dragging {def.DisplayName} — slide across floor & release");
            }
            else if (spawned != null)
            {
                OnStatusMessage?.Invoke($"Placed {def.DisplayName} — drag item to reposition");
            }
        }

        public void UpdateCatalogDrag(Vector2 screenPos)
        {
            if (!_isCatalogDragging || _catalogDraggedItem == null) return;
            if (TryGetPlacementPose(screenPos, out Pose pose))
            {
                _catalogDraggedItem.transform.position = pose.position;
            }
        }

        public void EndCatalogDrag()
        {
            if (_catalogDraggedItem != null)
            {
                string name = _catalogDraggedItem.Definition != null ? _catalogDraggedItem.Definition.DisplayName : "item";
                OnStatusMessage?.Invoke($"Placed {name} — drag to move or rotate/scale below.");
            }
            _isCatalogDragging = false;
            _catalogDraggedItem = null;
        }

        public async System.Threading.Tasks.Task<PlacedFurniture> PlaceInFrontOfCameraAsync(FurnitureDefinition def)
        {
            if (def == null) return null;
            _wallPaintMode = false;
            catalogService?.SelectItem(def);

            Vector2 centerScreen = new Vector2(Screen.width * 0.5f, Screen.height * 0.48f);
            Pose pose = TryGetPlacementPose(centerScreen, out Pose hitPose) ? hitPose : GetFallbackCenterPose();
            PlacedFurniture placed = await PlaceAtPoseAsync(def, pose);
            if (placed != null)
                OnStatusMessage?.Invoke($"Placed {def.DisplayName} — hold & drag it anywhere on the floor.");
            return placed;
        }

        private Pose GetFallbackCenterPose()
        {
            if (IsStudioMode)
                return new Pose(RoomLayoutViewer.StudioOrigin + new Vector3(0f, 0f, 0.1f), Quaternion.identity);

            Camera cam = ActiveCamera;
            if (cam != null)
            {
                Vector3 fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
                if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
                Vector3 p = cam.transform.position + fwd * 1.85f;
                return new Pose(new Vector3(p.x, 0f, p.z), Quaternion.identity);
            }
            return new Pose(new Vector3(0f, 0f, 0.5f), Quaternion.identity);
        }

        private void HandleDrag(Vector2 screenPos)
        {
            if (selectionController == null || selectionController.Selected == null)
            {
                _isDragging = false;
                return;
            }

            if (TryGetPlacementPose(screenPos, out Pose pose))
            {
                selectionController.Selected.transform.position = pose.position;
            }
        }

        private bool TryGetPlacementPose(Vector2 screenPos, out Pose pose)
        {
            if (IsStudioMode)
                return TryGetStudioFloorPose(screenPos, out pose);
            return TryGetHorizontalPlanePose(screenPos, out pose);
        }

        private bool TryGetStudioFloorPose(Vector2 screenPos, out Pose pose)
        {
            pose = default;
            Camera cam = ActiveCamera;
            if (cam == null) return false;

            Ray ray = cam.ScreenPointToRay(screenPos);
            RaycastHit[] hits = Physics.RaycastAll(ray, 50f);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            foreach (RaycastHit h in hits)
            {
                StudioSurface surf = h.collider.GetComponent<StudioSurface>();
                if (surf != null && !surf.IsWall)
                {
                    Vector3 p = h.point;
                    if (roomViewer != null)
                    {
                        float halfW = Mathf.Max(0.5f, roomViewer.RoomWidthMeters * 0.5f - 0.35f);
                        float halfD = Mathf.Max(0.5f, roomViewer.RoomDepthMeters * 0.5f - 0.35f);
                        p.x = Mathf.Clamp(p.x, RoomLayoutViewer.StudioOrigin.x - halfW, RoomLayoutViewer.StudioOrigin.x + halfW);
                        p.z = Mathf.Clamp(p.z, RoomLayoutViewer.StudioOrigin.z - halfD, RoomLayoutViewer.StudioOrigin.z + halfD);
                    }
                    pose = new Pose(new Vector3(p.x, RoomLayoutViewer.StudioOrigin.y, p.z), Quaternion.identity);
                    return true;
                }
            }
            return false;
        }

        private bool TryGetHorizontalPlanePose(Vector2 screenPos, out Pose pose)
        {
            pose = default;
            if (raycastManager == null) return false;

            _hits.Clear();
            if (!raycastManager.Raycast(screenPos, _hits, TrackableType.PlaneWithinPolygon))
                return false;

            foreach (ARRaycastHit hit in _hits)
            {
                if (planeManager != null)
                {
                    ARPlane plane = planeManager.GetPlane(hit.trackableId);
                    if (plane != null && plane.alignment != PlaneAlignment.HorizontalUp)
                        continue;
                }
                pose = hit.pose;
                return true;
            }

            return false;
        }

        private async System.Threading.Tasks.Task SpawnItemAsync(FurnitureDefinition def, Pose pose)
        {
            await PlaceAtPoseAsync(def, pose);
        }

        public Task<PlacedFurniture> PlaceAtPoseAsync(FurnitureDefinition def, Pose pose)
        {
            bool studio = IsStudioMode;
            Transform parent = studio && roomViewer != null ? roomViewer.transform : null;
            return InstantiateItemAsync(def, pose.position, 0f, 1.0f, parent, studio, selectOnSpawn: true);
        }

        public Task<PlacedFurniture> PlaceStudioItemAsync(
            FurnitureDefinition def,
            Vector3 worldPos,
            float rotationY,
            float scaleFactor,
            Transform parent)
        {
            return InstantiateItemAsync(def, worldPos, rotationY, scaleFactor, parent, trackAsStudio: true, selectOnSpawn: false);
        }

        private async Task<PlacedFurniture> InstantiateItemAsync(
            FurnitureDefinition def,
            Vector3 worldPos,
            float rotationY,
            float scaleFactor,
            Transform parent,
            bool trackAsStudio,
            bool selectOnSpawn)
        {
            if (def == null) return null;
            _isSpawning = true;
            try
            {
                string instanceId = $"f{_nextInstanceNumber++}";
                PlacedFurniture placed = null;

                if (def.Prefab != null)
                {
                    GameObject go = Instantiate(def.Prefab, worldPos, Quaternion.Euler(0f, rotationY, 0f), parent);
                    go.name = $"{def.Id}_{instanceId}";
                    placed = EnsurePlacedComponent(go, instanceId, def);
                }
                else if (!string.IsNullOrEmpty(def.GlbPath) && glbLoader != null)
                {
                    OnStatusMessage?.Invoke($"Loading {def.DisplayName}...");
                    GameObject raw = await glbLoader.LoadAsync(def.GlbPath, destroyCancellationToken);
                    if (raw == null)
                    {
                        OnStatusMessage?.Invoke($"Failed to load GLB: {def.GlbPath}");
                        return null;
                    }

                    float targetHeight = def.RealWorldSizeMeters.y > 0.05f ? def.RealWorldSizeMeters.y : 0.8f;
                    GameObject normalized = ModelNormalizer.NormalizeToFloorPivot(raw, targetHeight, $"{def.Id}_{instanceId}");
                    if (parent != null)
                        normalized.transform.SetParent(parent, true);
                    normalized.transform.position = worldPos;
                    normalized.transform.rotation = Quaternion.Euler(0f, rotationY, 0f);
                    placed = EnsurePlacedComponent(normalized, instanceId, def);
                }

                if (placed != null)
                {
                    if (Mathf.Abs(scaleFactor - 1f) > 0.001f)
                        placed.SetScaleFactor(scaleFactor);

                    if (trackAsStudio)
                        _studioItems.Add(placed);
                    else
                        _placedItems.Add(placed);

                    if (selectOnSpawn)
                    {
                        selectionController?.Select(placed);
                        OnStatusMessage?.Invoke($"Placed {def.DisplayName} ({placed.GetFormattedDimensionsCm()})");
                    }
                }
                return placed;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[OIS] Spawn failed: {ex.Message}");
                OnStatusMessage?.Invoke($"Spawn failed: {ex.Message}");
                return null;
            }
            finally
            {
                _isSpawning = false;
            }
        }

        private static PlacedFurniture EnsurePlacedComponent(GameObject go, string instanceId, FurnitureDefinition def)
        {
            if (go.GetComponentInChildren<Collider>() == null)
            {
                ModelNormalizer.AddFittedBoxCollider(go);
            }

            PlacedFurniture placed = go.GetComponent<PlacedFurniture>();
            if (placed == null)
                placed = go.AddComponent<PlacedFurniture>();

            placed.Initialize(instanceId, def, go.transform.localScale);
            return placed;
        }
    }
}
