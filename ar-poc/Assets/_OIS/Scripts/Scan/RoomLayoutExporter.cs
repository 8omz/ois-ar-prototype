using System;
using System.Collections.Generic;
using System.IO;
using OIS.Core;
using OIS.Placement;
using OIS.Platform;
using UnityEngine;

namespace OIS.Scan
{
    public class SavedProjectInfo
    {
        public string DisplayName;
        public string FilePath;
        public string Subtitle;
    }

    public class RoomLayoutExporter : MonoBehaviour
    {
        [SerializeField] private PlaneRoomExtractor extractor;
        [SerializeField] private ARCapabilityProbe capabilityProbe;
        [SerializeField] private CameraViewController viewController;
        [SerializeField] private RoomLayoutViewer roomViewer;

        public string ActiveProjectName { get; set; } = "Living Room Redesign";
        public string LastExportPath { get; private set; }

        public void Configure(PlaneRoomExtractor planeExtractor, ARCapabilityProbe probe)
        {
            extractor = planeExtractor;
            capabilityProbe = probe;
        }

        public void ConfigureStudio(CameraViewController vc, RoomLayoutViewer viewer)
        {
            viewController = vc;
            roomViewer = viewer;
        }

        public string ExportToJsonFile()
        {
            RoomLayout layout;
            if (viewController != null && viewController.CurrentMode != WorkspaceViewMode.ARScan &&
                roomViewer != null && roomViewer.HasLoadedRoom)
            {
                layout = roomViewer.CaptureCurrentStudioLayout(ActiveProjectName);
            }
            else
            {
                if (extractor == null)
                    throw new InvalidOperationException("PlaneRoomExtractor is not configured.");

                string kind = capabilityProbe != null ? capabilityProbe.ExportSourceKind : "xr-simulation";
                string device = capabilityProbe != null ? capabilityProbe.ExportDeviceName : "editor";
                layout = extractor.ExtractLayout(kind, device);
            }

            string json = RoomLayoutSerializer.Serialize(layout);

            string exportDir = Path.Combine(Application.persistentDataPath, "Exports");
            Directory.CreateDirectory(exportDir);

            string slug = SanitizeSlug(ActiveProjectName);
            string fileName = $"{slug}_{DateTime.UtcNow:yyyyMMdd_HHmmss}.json";
            string path = Path.Combine(exportDir, fileName);
            File.WriteAllText(path, json);

#if UNITY_EDITOR
            try
            {
                string repoSamplesDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "samples"));
                if (Directory.Exists(repoSamplesDir))
                {
                    File.WriteAllText(Path.Combine(repoSamplesDir, "last_exported_room_layout.json"), json);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[OIS] Could not mirror export to samples/: {ex.Message}");
            }
#endif

            LastExportPath = path;
            Debug.Log($"[OIS] Exported room layout to {path}");
            return path;
        }

        public List<SavedProjectInfo> ListSavedLayouts(int maxItems = 4)
        {
            var candidates = new List<(DateTime Stamp, string Label, string Path)>();
            string exportDir = Path.Combine(Application.persistentDataPath, "Exports");
            if (Directory.Exists(exportDir))
            {
                foreach (string f in Directory.GetFiles(exportDir, "*.json"))
                {
                    string name = Path.GetFileNameWithoutExtension(f);
                    candidates.Add((File.GetLastWriteTimeUtc(f), FormatProjectLabel(name), f));
                }
            }

#if UNITY_EDITOR
            string samplesDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "samples"));
            string latestSample = Path.Combine(samplesDir, "last_exported_room_layout.json");
            if (File.Exists(latestSample))
                candidates.Add((File.GetLastWriteTimeUtc(latestSample), "Last Exported AR Scan", latestSample));

            string exampleSample = Path.Combine(samplesDir, "room_layout_example.json");
            if (File.Exists(exampleSample))
                candidates.Add((File.GetLastWriteTimeUtc(exampleSample), "Reference Sample Layout", exampleSample));
#endif

            candidates.Sort((a, b) => b.Stamp.CompareTo(a.Stamp));

            var results = new List<SavedProjectInfo>();
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var c in candidates)
            {
                if (results.Count >= maxItems) break;
                try
                {
                    RoomLayout layout = RoomLayoutSerializer.Deserialize(File.ReadAllText(c.Path));
                    if (layout?.Levels == null || layout.Levels.Count == 0) continue;

                    string dedupeKey = $"{c.Label}_{Path.GetFileName(c.Path)}";
                    if (!seenNames.Add(dedupeKey)) continue;

                    RoomLevel lvl = layout.Levels[0];
                    var bounds = RoomPresets.ComputeFloorBounds(lvl);
                    float w = Mathf.Abs(bounds.MaxX - bounds.MinX);
                    float d = Mathf.Abs(bounds.MaxZ - bounds.MinZ);
                    int furnCount = lvl.Furniture != null ? lvl.Furniture.Count : 0;

                    results.Add(new SavedProjectInfo
                    {
                        DisplayName = c.Label,
                        FilePath = c.Path,
                        Subtitle = $"{furnCount} items · {w:0.0} × {d:0.0} m · JSON"
                    });
                }
                catch
                {
                    // Skip unreadable files gracefully
                }
            }

            return results;
        }

        private static string FormatProjectLabel(string fileNameWithoutExt)
        {
            if (string.IsNullOrWhiteSpace(fileNameWithoutExt)) return "Saved Room";
            string clean = fileNameWithoutExt.Replace("room_layout_", "AR Scan ").Replace('_', ' ');
            if (clean.Length > 26) clean = clean.Substring(0, 26).TrimEnd();
            return clean;
        }

        private static string SanitizeSlug(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "room_layout";
            var chars = new char[name.Length];
            int idx = 0;
            foreach (char ch in name.Trim().ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(ch)) chars[idx++] = ch;
                else if (idx > 0 && chars[idx - 1] != '_') chars[idx++] = '_';
            }
            string s = new string(chars, 0, idx).Trim('_');
            return string.IsNullOrEmpty(s) ? "room_layout" : (s.Length > 28 ? s.Substring(0, 28) : s);
        }
    }
}
