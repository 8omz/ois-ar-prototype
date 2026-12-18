using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.Management;

namespace OIS.Platform
{
    /// <summary>
    /// Isolated provider-inspection point. Keeps all other modules cross-platform
    /// and drives the on-screen AR mode banner.
    /// </summary>
    public class ARCapabilityProbe : MonoBehaviour
    {
        [SerializeField] private ARPlaneManager planeManager;
        [SerializeField] private ARMeshManager meshManager;

        public void Configure(ARPlaneManager planes, ARMeshManager meshes = null)
        {
            planeManager = planes;
            meshManager = meshes;
        }

        public string ActiveLoaderName
        {
            get
            {
                XRManagerSettings mgr = XRGeneralSettings.Instance != null ? XRGeneralSettings.Instance.Manager : null;
                return mgr != null && mgr.activeLoader != null ? mgr.activeLoader.name : "None";
            }
        }

        public bool IsSimulation => ActiveLoaderName.IndexOf("Simulation", System.StringComparison.OrdinalIgnoreCase) >= 0
                                    || Application.isEditor;

        public string HonestyBannerText
        {
            get
            {
                if (IsSimulation)
                    return "AR Foundation XR Simulation (Editor)";
                if (ActiveLoaderName.IndexOf("ARKit", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return "ARKit (iOS Device)";
                if (ActiveLoaderName.IndexOf("ARCore", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return "ARCore (Android Device)";
                return $"AR Session ({ActiveLoaderName})";
            }
        }

        public string ExportSourceKind => IsSimulation ? "xr-simulation" : ActiveLoaderName.ToLowerInvariant();

        public string ExportDeviceName => Application.isEditor ? "editor" : SystemInfo.deviceModel;

        public int DetectedPlaneCount => planeManager != null ? planeManager.trackables.count : 0;

        public bool IsMeshingAvailable => meshManager != null && meshManager.enabled;
    }
}
