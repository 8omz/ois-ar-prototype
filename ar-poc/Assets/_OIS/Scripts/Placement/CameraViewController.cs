using System;
using System.Threading.Tasks;
using OIS.Core;
using OIS.Platform;
using OIS.Scan;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;

namespace OIS.Placement
{
    public enum WorkspaceViewMode
    {
        ARScan,
        Orbit3D,
        Walkthrough,
        TopDown2D
    }

    /// <summary>
    /// Coordinates switching between the AR Foundation camera and the isolated 3D/2D Studio
    /// camera views (3D Orbit, Walkthrough, Top-Down 2D Orthographic).
    /// </summary>
    public class CameraViewController : MonoBehaviour
    {
        [SerializeField] private Camera arCamera;
        [SerializeField] private Camera studioCamera;
        [SerializeField] private ARPlaneManager planeManager;
        [SerializeField] private RoomLayoutViewer roomViewer;
        [SerializeField] private PlaneRoomExtractor extractor;
        [SerializeField] private ARCapabilityProbe capabilityProbe;
        [SerializeField] private PlacementController placementController;

        private float _orbitYaw = 34f;
        private float _orbitPitch = 28f;
        private float _orbitDistance = 5.4f;

        private Vector3 _walkPos;
        private float _walkYaw = 28f;
        private float _walkPitch = 9f;

        private Vector2 _topDownPan;
        private float _topDownSize = 3.2f;

        public WorkspaceViewMode CurrentMode { get; private set; } = WorkspaceViewMode.ARScan;
        public Camera ActiveCamera => CurrentMode == WorkspaceViewMode.ARScan ? arCamera : studioCamera;

        public event Action<WorkspaceViewMode> OnViewModeChanged;

        public void Configure(
            Camera arCam,
            Camera studioCam,
            ARPlaneManager planes,
            RoomLayoutViewer viewer,
            PlaneRoomExtractor roomExtractor,
            ARCapabilityProbe probe)
        {
            arCamera = arCam;
            studioCamera = studioCam;
            planeManager = planes;
            roomViewer = viewer;
            extractor = roomExtractor;
            capabilityProbe = probe;
        }

        public void ConfigurePlacement(PlacementController placement)
        {
            placementController = placement;
        }

        private void Awake()
        {
            ApplyCameraEnableState(WorkspaceViewMode.ARScan);
        }

        public async Task SetViewModeAsync(WorkspaceViewMode mode, bool syncFromARIfNeeded = true)
        {
            if (mode != WorkspaceViewMode.ARScan && roomViewer != null)
            {
                bool shouldSyncFromAR = syncFromARIfNeeded && (CurrentMode == WorkspaceViewMode.ARScan || !roomViewer.HasLoadedRoom);
                if (shouldSyncFromAR)
                {
                    RoomLayout layout = null;
                    if (extractor != null && capabilityProbe != null && capabilityProbe.DetectedPlaneCount > 0)
                    {
                        layout = extractor.ExtractLayout(capabilityProbe.ExportSourceKind, capabilityProbe.ExportDeviceName);
                    }
                    else
                    {
                        layout = RoomPresets.CreateTemplateRoom("living_room");
                    }

                    await roomViewer.LoadLayoutAsync(layout);
                    ResetViewFraming();
                }
            }

            CurrentMode = mode;
            ApplyCameraEnableState(mode);
            if (mode == WorkspaceViewMode.TopDown2D)
            {
                float roomW = roomViewer != null ? roomViewer.RoomWidthMeters : 4.8f;
                float roomD = roomViewer != null ? roomViewer.RoomDepthMeters : 3.8f;
                float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 0.466f;
                float fitHalfWidth = (roomW * 0.62f) / Mathf.Max(0.35f, aspect);
                float fitHalfDepth = roomD * 0.68f;
                _topDownSize = Mathf.Clamp(Mathf.Max(fitHalfWidth, fitHalfDepth), 3.0f, 10.0f);
                if (aspect < 0.8f) _topDownPan = new Vector2(0f, 0.10f);
            }
            ApplyModeCameraPose(mode);
            OnViewModeChanged?.Invoke(mode);
        }

        public async Task OpenLayoutInStudioAsync(RoomLayout layout, WorkspaceViewMode targetMode = WorkspaceViewMode.Orbit3D)
        {
            if (targetMode == WorkspaceViewMode.ARScan)
                targetMode = WorkspaceViewMode.Orbit3D;

            if (roomViewer != null)
                await roomViewer.LoadLayoutAsync(layout);

            ResetViewFraming();
            CurrentMode = targetMode;
            ApplyCameraEnableState(targetMode);
            ApplyModeCameraPose(targetMode);
            OnViewModeChanged?.Invoke(targetMode);
        }

        public void ResetViewFraming()
        {
            float maxDim = roomViewer != null ? Mathf.Max(roomViewer.RoomWidthMeters, roomViewer.RoomDepthMeters) : 5.4f;
            float roomW = roomViewer != null ? roomViewer.RoomWidthMeters : 5.4f;
            float roomD = roomViewer != null ? roomViewer.RoomDepthMeters : 4.4f;
            float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 0.466f;
            bool isPortrait = aspect < 0.8f;

            _orbitYaw = 34f;
            _orbitPitch = isPortrait ? 31f : 28f;
            _orbitDistance = Mathf.Clamp(maxDim * (isPortrait ? 1.58f : 1.10f), 4.6f, 10.6f);

            Vector3 center = roomViewer != null ? roomViewer.RoomCenterWorld : RoomLayoutViewer.StudioOrigin;
            float backOffset = -roomD * 0.38f;
            float leftOffset = -roomW * 0.36f;
            _walkPos = center + new Vector3(leftOffset, 1.48f, backOffset);
            _walkYaw = 34f;
            _walkPitch = 14f;

            _topDownPan = new Vector2(0f, isPortrait ? 0.10f : -0.04f);
            float fitHalfWidth = (roomW * 0.58f) / Mathf.Max(0.38f, aspect);
            float fitHalfDepth = roomD * 0.65f;
            _topDownSize = Mathf.Clamp(Mathf.Max(fitHalfWidth, fitHalfDepth), 2.8f, 9.2f);

            if (CurrentMode != WorkspaceViewMode.ARScan)
                ApplyModeCameraPose(CurrentMode);
        }

        public void ZoomStep(float delta)
        {
            if (CurrentMode == WorkspaceViewMode.Orbit3D)
            {
                _orbitDistance = Mathf.Clamp(_orbitDistance - delta * 0.65f, 2.8f, 13f);
                ApplyModeCameraPose(WorkspaceViewMode.Orbit3D);
            }
            else if (CurrentMode == WorkspaceViewMode.TopDown2D)
            {
                _topDownSize = Mathf.Clamp(_topDownSize - delta * 0.45f, 2.0f, 10.5f);
                ApplyModeCameraPose(WorkspaceViewMode.TopDown2D);
            }
        }

        public void WalkStep(float forwardMeters)
        {
            if (CurrentMode != WorkspaceViewMode.Walkthrough) return;
            Vector3 fwd = Quaternion.Euler(0f, _walkYaw, 0f) * Vector3.forward;
            _walkPos += fwd * forwardMeters;
            ClampWalkInsideRoom();
            ApplyModeCameraPose(WorkspaceViewMode.Walkthrough);
        }

        public void SetOrbitAngles(float yaw, float pitch, float distance)
        {
            _orbitYaw = yaw;
            _orbitPitch = Mathf.Clamp(pitch, 16f, 80f);
            _orbitDistance = Mathf.Clamp(distance, 2.5f, 12f);
            if (CurrentMode == WorkspaceViewMode.Orbit3D)
                ApplyModeCameraPose(WorkspaceViewMode.Orbit3D);
        }

        public void SetWalkPose(Vector3 studioLocalPos, float yaw, float pitch)
        {
            Vector3 center = roomViewer != null ? roomViewer.RoomCenterWorld : RoomLayoutViewer.StudioOrigin;
            _walkPos = center + studioLocalPos;
            _walkYaw = yaw;
            _walkPitch = Mathf.Clamp(pitch, -45f, 45f);
            if (CurrentMode == WorkspaceViewMode.Walkthrough)
                ApplyModeCameraPose(WorkspaceViewMode.Walkthrough);
        }

        private void ApplyCameraEnableState(WorkspaceViewMode mode)
        {
            bool isAr = mode == WorkspaceViewMode.ARScan;
            if (arCamera != null) arCamera.enabled = isAr;
            if (studioCamera != null) studioCamera.enabled = !isAr;

            if (planeManager != null)
            {
                foreach (ARPlane plane in planeManager.trackables)
                {
                    if (plane != null)
                        plane.gameObject.SetActive(isAr);
                }
            }
        }

        private void ApplyModeCameraPose(WorkspaceViewMode mode)
        {
            if (studioCamera == null) return;

            Vector3 center = roomViewer != null ? roomViewer.RoomCenterWorld : RoomLayoutViewer.StudioOrigin;

            switch (mode)
            {
                case WorkspaceViewMode.Orbit3D:
                {
                    studioCamera.orthographic = false;
                    float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 0.466f;
                    studioCamera.fieldOfView = aspect < 0.8f ? 56f : 48f;
                    studioCamera.backgroundColor = new Color(0.949f, 0.937f, 0.914f, 1f);
                    Vector3 target = center + new Vector3(0f, 0.50f, 0f);
                    Quaternion rot = Quaternion.Euler(_orbitPitch, _orbitYaw, 0f);
                    studioCamera.transform.position = target - rot * Vector3.forward * _orbitDistance;
                    studioCamera.transform.rotation = Quaternion.LookRotation(target - studioCamera.transform.position, Vector3.up);
                    break;
                }
                case WorkspaceViewMode.Walkthrough:
                {
                    studioCamera.orthographic = false;
                    float aspect = studioCamera.aspect > 0.1f ? studioCamera.aspect : 0.466f;
                    studioCamera.fieldOfView = aspect < 0.8f ? 68f : 62f;
                    studioCamera.backgroundColor = new Color(0.949f, 0.937f, 0.914f, 1f);
                    studioCamera.transform.position = _walkPos;
                    studioCamera.transform.rotation = Quaternion.Euler(_walkPitch, _walkYaw, 0f);
                    break;
                }
                case WorkspaceViewMode.TopDown2D:
                {
                    studioCamera.orthographic = true;
                    studioCamera.orthographicSize = _topDownSize;
                    studioCamera.backgroundColor = new Color(0.980f, 0.973f, 0.957f, 1f);
                    studioCamera.transform.position = center + new Vector3(_topDownPan.x, 9.5f, _topDownPan.y);
                    studioCamera.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                    break;
                }
            }

            if (roomViewer != null && mode != WorkspaceViewMode.ARScan)
                roomViewer.UpdateWallCutaway(mode, studioCamera.transform.position);
        }

        private void Update()
        {
            if (CurrentMode == WorkspaceViewMode.ARScan || studioCamera == null) return;
            if (placementController != null && placementController.IsDraggingItem) return;
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

            Pointer pointer = Pointer.current;
            Mouse mouse = Mouse.current;
            Keyboard kb = Keyboard.current;

            bool touchOrLeftDrag = pointer != null && pointer.press.isPressed;
            Vector2 pointerDelta = pointer != null ? pointer.delta.ReadValue() : Vector2.zero;

            if (CurrentMode == WorkspaceViewMode.Orbit3D)
            {
                bool rightDrag = mouse != null && mouse.rightButton.isPressed;
                if (rightDrag || touchOrLeftDrag)
                {
                    Vector2 delta = rightDrag ? mouse.delta.ReadValue() : pointerDelta;
                    if (delta.sqrMagnitude > 0.01f)
                    {
                        _orbitYaw += delta.x * 0.28f;
                        _orbitPitch = Mathf.Clamp(_orbitPitch - delta.y * 0.22f, 16f, 80f);
                        ApplyModeCameraPose(WorkspaceViewMode.Orbit3D);
                    }
                }
                float scroll = mouse != null ? mouse.scroll.ReadValue().y : 0f;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    _orbitDistance = Mathf.Clamp(_orbitDistance - Mathf.Sign(scroll) * 0.35f, 2.5f, 13f);
                    ApplyModeCameraPose(WorkspaceViewMode.Orbit3D);
                }
            }
            else if (CurrentMode == WorkspaceViewMode.Walkthrough)
            {
                bool changed = false;
                bool rightDrag = mouse != null && mouse.rightButton.isPressed;
                if (rightDrag || touchOrLeftDrag)
                {
                    Vector2 delta = rightDrag ? mouse.delta.ReadValue() : pointerDelta;
                    if (delta.sqrMagnitude > 0.01f)
                    {
                        _walkYaw += delta.x * 0.24f;
                        _walkPitch = Mathf.Clamp(_walkPitch - delta.y * 0.18f, -45f, 45f);
                        changed = true;
                    }
                }
                if (kb != null)
                {
                    Vector3 move = Vector3.zero;
                    Vector3 fwd = Quaternion.Euler(0f, _walkYaw, 0f) * Vector3.forward;
                    Vector3 right = Quaternion.Euler(0f, _walkYaw, 0f) * Vector3.right;
                    if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move += fwd;
                    if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move -= fwd;
                    if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move += right;
                    if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move -= right;
                    if (move.sqrMagnitude > 0.001f)
                    {
                        _walkPos += move.normalized * (2.2f * Time.deltaTime);
                        ClampWalkInsideRoom();
                        changed = true;
                    }
                }
                if (changed) ApplyModeCameraPose(WorkspaceViewMode.Walkthrough);
            }
            else if (CurrentMode == WorkspaceViewMode.TopDown2D)
            {
                bool rightDrag = mouse != null && mouse.rightButton.isPressed;
                if (rightDrag || touchOrLeftDrag)
                {
                    Vector2 delta = rightDrag ? mouse.delta.ReadValue() : pointerDelta;
                    if (delta.sqrMagnitude > 0.01f)
                    {
                        _topDownPan -= new Vector2(delta.x, delta.y) * 0.008f;
                        ApplyModeCameraPose(WorkspaceViewMode.TopDown2D);
                    }
                }
                float scroll = mouse != null ? mouse.scroll.ReadValue().y : 0f;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    _topDownSize = Mathf.Clamp(_topDownSize - Mathf.Sign(scroll) * 0.25f, 2.0f, 10.5f);
                    ApplyModeCameraPose(WorkspaceViewMode.TopDown2D);
                }
            }
        }

        private void ClampWalkInsideRoom()
        {
            Vector3 center = roomViewer != null ? roomViewer.RoomCenterWorld : RoomLayoutViewer.StudioOrigin;
            float hx = roomViewer != null ? roomViewer.RoomWidthMeters * 0.45f : 2.0f;
            float hz = roomViewer != null ? roomViewer.RoomDepthMeters * 0.45f : 1.6f;
            _walkPos.x = Mathf.Clamp(_walkPos.x, center.x - hx, center.x + hx);
            _walkPos.z = Mathf.Clamp(_walkPos.z, center.z - hz, center.z + hz);
            _walkPos.y = center.y + 1.55f;
        }
    }
}
