using System;
using System.Collections.Generic;
using OIS.Placement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace OIS.Scan
{
    /// <summary>
    /// Allows tapping vertical AR planes to apply interior paint swatches and tracks wall colors for JSON export.
    /// </summary>
    public class WallTinter : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        public static readonly (string Name, string Hex)[] Swatches =
        {
            ("Warm White", "#E8E4DC"),
            ("Sage Green", "#9FB5A1"),
            ("Slate Blue", "#7A93AC"),
            ("Terracotta", "#C97D63"),
            ("Sand Beige", "#D9C7AC"),
            ("Charcoal", "#4A4E54")
        };

        public static readonly (string Name, string Hex)[] FloorSwatches =
        {
            ("Light Oak", "#FFFFFF"),
            ("Warm Ivory", "#EAE1D2"),
            ("Concrete", "#B8B6B0"),
            ("Walnut", "#7A5C43")
        };

        [SerializeField] private ARRaycastManager raycastManager;
        [SerializeField] private ARPlaneManager planeManager;
        [SerializeField] private PlacementController placementController;
        [SerializeField] private CameraViewController viewController;
        [SerializeField] private RoomLayoutViewer roomViewer;

        private readonly List<ARRaycastHit> _hits = new List<ARRaycastHit>();
        private readonly Dictionary<TrackableId, string> _wallColors = new Dictionary<TrackableId, string>();
        private MaterialPropertyBlock _mpb;

        public string ActiveHex { get; private set; } = Swatches[1].Hex;
        public bool IsPaintMode => placementController != null && placementController.WallPaintMode;

        public event Action<string> OnWallTinted;

        public void Configure(ARRaycastManager raycast, ARPlaneManager planes, PlacementController placement)
        {
            raycastManager = raycast;
            planeManager = planes;
            placementController = placement;
        }

        public void ConfigureStudio(CameraViewController vc, RoomLayoutViewer viewer)
        {
            viewController = vc;
            roomViewer = viewer;
        }

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
        }

        public void SetActiveSwatch(string hex)
        {
            if (!string.IsNullOrEmpty(hex))
                ActiveHex = hex;
        }

        public string GetWallColorHex(TrackableId id)
        {
            return _wallColors.TryGetValue(id, out string hex) ? hex : "#E8E4DC";
        }

        private void Update()
        {
            if (!IsPaintMode) return;

            Pointer pointer = Pointer.current;
            if (pointer == null || !pointer.press.wasPressedThisFrame) return;
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

            Vector2 screenPos = pointer.position.ReadValue();

            if (viewController != null && viewController.CurrentMode != WorkspaceViewMode.ARScan)
            {
                Camera cam = viewController.ActiveCamera;
                if (cam == null) return;
                Ray ray = cam.ScreenPointToRay(screenPos);
                if (Physics.Raycast(ray, out RaycastHit studioHit, 50f))
                {
                    StudioSurface surf = studioHit.collider.GetComponent<StudioSurface>();
                    if (surf != null && surf.IsWall)
                    {
                        surf.ApplyColor(ActiveHex);
                        OnWallTinted?.Invoke($"Painted studio wall {surf.WallId} -> {ActiveHex}");
                    }
                }
                return;
            }

            if (raycastManager == null || planeManager == null) return;

            _hits.Clear();
            if (!raycastManager.Raycast(screenPos, _hits, TrackableType.PlaneWithinPolygon))
                return;

            foreach (ARRaycastHit hit in _hits)
            {
                ARPlane plane = planeManager.GetPlane(hit.trackableId);
                if (plane == null || plane.alignment != PlaneAlignment.Vertical)
                    continue;

                ApplyColorToPlane(plane, ActiveHex);
                OnWallTinted?.Invoke($"Tinted wall plane {plane.trackableId.subId1} -> {ActiveHex}");
                return;
            }
        }

        public void ApplyColorToPlane(ARPlane plane, string hex)
        {
            if (plane == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();

            if (!ColorUtility.TryParseHtmlString(hex, out Color color))
                color = new Color(0.91f, 0.89f, 0.86f, 1f);
            color.a = 0.65f;

            Renderer rend = plane.GetComponentInChildren<Renderer>();
            if (rend != null)
            {
                rend.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, color);
                _mpb.SetColor(ColorId, color);
                rend.SetPropertyBlock(_mpb);
            }

            _wallColors[plane.trackableId] = hex;
        }
    }
}
