using System.Collections.Generic;
using System.IO;
using OIS.Catalog;
using OIS.Generation;
using OIS.Placement;
using OIS.Platform;
using OIS.Scan;
using OIS.UI;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace OIS.Editor
{
    /// <summary>
    /// One-click Editor builder that constructs Stock prefabs, Catalog ScriptableObjects,
    /// AR_Sandbox.unity, and Secrets/ApiKeys.example.asset via official Unity Editor APIs
    /// (avoiding hand-edited .unity/.prefab YAML).
    /// </summary>
    public static class OISSceneSetup
    {
        private const string ScenePath = "Assets/_OIS/Scenes/AR_Sandbox.unity";
        private const string PrefabDir = "Assets/_OIS/Prefabs/Stock";
        private const string PlanePrefabPath = "Assets/_OIS/Prefabs/OIS_ARPlaneVisualizer.prefab";
        private const string PlaneMaterialPath = "Assets/_OIS/Prefabs/OIS_ARPlaneMat.mat";
        private const string SimEnvPrefabPath = "Assets/_OIS/Prefabs/OIS_ScandinavianRoom_SimEnv.prefab";
        private const string MaterialsDir = "Assets/_OIS/Materials";
        private const string FurnitureMatsDir = "Assets/_OIS/Materials/Furniture";
        private const string ResourcesMatsDir = "Assets/_OIS/Resources/Materials";
        private const string IconsDir = "Assets/_OIS/Resources/Icons";
        private const string OakTexResourcePath = "Assets/_OIS/Resources/Materials/OIS_OakFloorTex.png";
        private const string OakMatPath = "Assets/_OIS/Materials/OIS_OakFloorMat.mat";
        private const string CatalogDir = "Assets/_OIS/Data/Catalog";
        private const string ModelsDir = "Assets/_OIS/Models/Stock";
        private const string SecretsDir = "Assets/_OIS/Secrets";
        private const string SettingsDir = "Assets/_OIS/Settings";
        private const string UrpAssetPath = "Assets/_OIS/Settings/OIS_URPAsset.asset";
        private const string UrpRendererPath = "Assets/_OIS/Settings/OIS_URPAsset_Renderer.asset";

        private struct StockSpec
        {
            public string Id;
            public string DisplayName;
            public string Category;
            public string FbxFile;
            public float TargetHeightMeters;
        }

        private static readonly StockSpec[] StockSpecs =
        {
            new StockSpec { Id = "sofa_modern", DisplayName = "Modern Sofa", Category = "Seating", FbxFile = "loungeDesignSofa.fbx", TargetHeightMeters = 0.64f },
            new StockSpec { Id = "armchair_modern", DisplayName = "Lounge Chair", Category = "Seating", FbxFile = "chairModernFrameCushion.fbx", TargetHeightMeters = 0.76f },
            new StockSpec { Id = "coffee_table", DisplayName = "Coffee Table", Category = "Tables", FbxFile = "tableCoffee.fbx", TargetHeightMeters = 0.36f },
            new StockSpec { Id = "bookcase_open", DisplayName = "Open Bookcase", Category = "Storage", FbxFile = "bookcaseOpen.fbx", TargetHeightMeters = 1.60f },
            new StockSpec { Id = "floor_lamp", DisplayName = "Floor Lamp", Category = "Lighting", FbxFile = "lampRoundFloor.fbx", TargetHeightMeters = 1.50f },
            new StockSpec { Id = "potted_plant", DisplayName = "Potted Plant", Category = "Decor", FbxFile = "pottedPlant.fbx", TargetHeightMeters = 0.85f },
            new StockSpec { Id = "work_desk", DisplayName = "Work Desk", Category = "Tables", FbxFile = "desk.fbx", TargetHeightMeters = 0.75f },
            new StockSpec { Id = "area_rug", DisplayName = "Area Rug", Category = "Decor", FbxFile = "rugRectangle.fbx", TargetHeightMeters = 0.015f }
        };

        [MenuItem("OIS/Configure URP + AR Background", priority = 5)]
        public static void ConfigureUrpForAR()
        {
            EnsureFolders();

            UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(UrpRendererPath);
            if (rendererData == null)
            {
                rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                rendererData.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(
                    "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
                AssetDatabase.CreateAsset(rendererData, UrpRendererPath);
                ResourceReloader.ReloadAllNullIn(rendererData, "Packages/com.unity.render-pipelines.universal");
            }

            bool hasArFeature = false;
            foreach (ScriptableRendererFeature feature in rendererData.rendererFeatures)
            {
                if (feature is ARBackgroundRendererFeature)
                {
                    hasArFeature = true;
                    break;
                }
            }

            if (!hasArFeature)
            {
                var arFeature = ScriptableObject.CreateInstance<ARBackgroundRendererFeature>();
                arFeature.name = "ARBackgroundRendererFeature";
                AssetDatabase.AddObjectToAsset(arFeature, rendererData);
                rendererData.rendererFeatures.Add(arFeature);
                EditorUtility.SetDirty(rendererData);
                rendererData.SetDirty();
            }

            UniversalRenderPipelineAsset urpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(UrpAssetPath);
            if (urpAsset == null)
            {
                urpAsset = UniversalRenderPipelineAsset.Create(rendererData);
                AssetDatabase.CreateAsset(urpAsset, UrpAssetPath);
            }

            // Ensure crisp soft shadows are enabled for realistic grounded furniture
            var urpSo = new SerializedObject(urpAsset);
            var mainShadows = urpSo.FindProperty("m_MainLightShadowsSupported");
            if (mainShadows != null) mainShadows.boolValue = true;
            var softShadows = urpSo.FindProperty("m_SoftShadowsSupported");
            if (softShadows != null) softShadows.boolValue = true;
            var shadowDist = urpSo.FindProperty("m_ShadowDistance");
            if (shadowDist != null && shadowDist.floatValue < 20f) shadowDist.floatValue = 30f;
            urpSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(urpAsset);

            GraphicsSettings.defaultRenderPipeline = urpAsset;

            int originalQuality = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = urpAsset;
            }
            QualitySettings.SetQualityLevel(originalQuality, false);
            QualitySettings.renderPipeline = urpAsset;

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[OIS] URP + ARBackgroundRendererFeature configured and assigned to GraphicsSettings & QualitySettings.");
        }

        [MenuItem("OIS/Setup AR Sandbox (Full Auto)", priority = 10)]
        public static void SetupFullSandbox()
        {
            ConfigureUrpForAR();
            EnsureFolders();
            CreateExampleSecretsAsset();
            Material oakFloorMat = CreateOrLoadOakFloorResources();
            Dictionary<string, Material> oisMats = BuildScandinavianMaterials();
            CreateScandinavianSimEnvironment(oakFloorMat, oisMats);
            GameObject planePrefab = CreateOrLoadPlaneVisualizerPrefab();
            List<FurnitureDefinition> catalogItems = BuildStockPrefabsAndCatalog(oisMats);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Warm sunlit Trilight ambient + directional light (balanced Linear PBR exposure, zero whiteout)
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.50f, 0.49f, 0.46f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.43f, 0.41f, 0.38f, 1f);
            RenderSettings.ambientGroundColor = new Color(0.32f, 0.29f, 0.25f, 1f);

            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1.0f, 0.968f, 0.918f, 1f);
            light.intensity = 0.72f;
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.45f;
            lightGo.transform.rotation = Quaternion.Euler(44f, -34f, 0f);
            RenderSettings.sun = light;

            // AR Session
            var arSessionGo = new GameObject("AR Session");
            arSessionGo.AddComponent<ARSession>();
            arSessionGo.AddComponent<ARInputManager>();

            // XR Origin + Camera
            var xrOriginGo = new GameObject("XR Origin");
            var xrOrigin = xrOriginGo.AddComponent<XROrigin>();
            var cameraOffset = new GameObject("Camera Offset");
            cameraOffset.transform.SetParent(xrOriginGo.transform, false);
            xrOrigin.CameraFloorOffsetObject = cameraOffset;

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(cameraOffset.transform, false);
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 100f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.12f, 0.14f, 0.18f, 1f);
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<ARCameraManager>();
            camGo.AddComponent<ARCameraBackground>();
            camGo.AddComponent<UniversalAdditionalCameraData>();
            var poseDriver = camGo.AddComponent<UnityEngine.InputSystem.XR.TrackedPoseDriver>();
            var positionAction = new InputAction("Position", binding: "<XRHMD>/centerEyePosition");
            positionAction.AddBinding("<HandheldARInputDevice>/devicePosition");
            var rotationAction = new InputAction("Rotation", binding: "<XRHMD>/centerEyeRotation");
            rotationAction.AddBinding("<HandheldARInputDevice>/deviceRotation");
            poseDriver.positionInput = new InputActionProperty(positionAction);
            poseDriver.rotationInput = new InputActionProperty(rotationAction);
            xrOrigin.Camera = cam;

            // AR Managers on XR Origin
            var planeMgr = xrOriginGo.AddComponent<ARPlaneManager>();
            planeMgr.requestedDetectionMode = PlaneDetectionMode.Horizontal | PlaneDetectionMode.Vertical;
            planeMgr.planePrefab = planePrefab;

            var raycastMgr = xrOriginGo.AddComponent<ARRaycastManager>();
            xrOriginGo.AddComponent<ARAnchorManager>();

            // Studio Camera for 3D Orbit, Walkthrough & 2D Top-Down Floor Plan views
            var studioCamGo = new GameObject("Studio Camera");
            var studioCam = studioCamGo.AddComponent<Camera>();
            studioCam.nearClipPlane = 0.05f;
            studioCam.farClipPlane = 100f;
            studioCam.clearFlags = CameraClearFlags.SolidColor;
            studioCam.backgroundColor = new Color(0.949f, 0.937f, 0.914f, 1f);
            studioCamGo.AddComponent<UniversalAdditionalCameraData>();
            studioCam.enabled = false;

            // EventSystem (New Input System UI module)
            var eventGo = new GameObject("EventSystem");
            eventGo.AddComponent<EventSystem>();
            eventGo.AddComponent<InputSystemUIInputModule>();

            // OIS Application Root
            var appGo = new GameObject("OIS_App");
            var catalog = appGo.AddComponent<CatalogService>();
            catalog.SetInitialItems(catalogItems);

            var glbLoader = appGo.AddComponent<GlbLoader>();
            var selection = appGo.AddComponent<SelectionController>();
            var placement = appGo.AddComponent<PlacementController>();
            var wallTinter = appGo.AddComponent<WallTinter>();
            var extractor = appGo.AddComponent<PlaneRoomExtractor>();
            var probe = appGo.AddComponent<ARCapabilityProbe>();
            var exporter = appGo.AddComponent<RoomLayoutExporter>();
            var roomViewer = appGo.AddComponent<RoomLayoutViewer>();
            var viewController = appGo.AddComponent<CameraViewController>();
            var hud = appGo.AddComponent<ARHUDController>();

            placement.Configure(raycastMgr, planeMgr, catalog, selection, glbLoader, cam);
            placement.ConfigureStudio(viewController, roomViewer);
            wallTinter.Configure(raycastMgr, planeMgr, placement);
            wallTinter.ConfigureStudio(viewController, roomViewer);
            extractor.Configure(planeMgr, placement, wallTinter);
            probe.Configure(planeMgr);
            exporter.Configure(extractor, probe);
            exporter.ConfigureStudio(viewController, roomViewer);
            roomViewer.Configure(catalog, placement, selection);
            viewController.Configure(cam, studioCam, planeMgr, roomViewer, extractor, probe);
            viewController.ConfigurePlacement(placement);
            hud.Configure(catalog, placement, selection, wallTinter, exporter, probe);
            hud.ConfigureApp(viewController, roomViewer);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[OIS] AR_Sandbox.unity setup complete! Next: enable XR Simulation in Project Settings > XR Plug-in Management and enter Play Mode.");
        }

        private static List<FurnitureDefinition> BuildStockPrefabsAndCatalog(Dictionary<string, Material> oisMats)
        {
            var results = new List<FurnitureDefinition>();

            foreach (StockSpec spec in StockSpecs)
            {
                string fbxPath = $"{ModelsDir}/{spec.FbxFile}";
                GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
                if (modelAsset == null)
                {
                    Debug.LogWarning($"[OIS] Missing stock FBX at {fbxPath}");
                    continue;
                }

                GameObject instance = Object.Instantiate(modelAsset);
                GameObject normalized = ModelNormalizer.NormalizeToFloorPivot(instance, spec.TargetHeightMeters, spec.Id);
                ApplyOISMaterialsToStockItem(spec.Id, normalized, oisMats);
                normalized.AddComponent<PlacedFurniture>();

                string prefabPath = $"{PrefabDir}/{spec.Id}.prefab";
                GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(normalized, prefabPath);
                Object.DestroyImmediate(normalized);
                RenderFurnitureIcon(savedPrefab, spec.Id);

                Vector3 approxSize = ModelNormalizer.TryGetCombinedBounds(savedPrefab, out Bounds b)
                    ? b.size
                    : new Vector3(0.8f, spec.TargetHeightMeters, 0.8f);

                string assetPath = $"{CatalogDir}/{spec.Id}.asset";
                FurnitureDefinition def = AssetDatabase.LoadAssetAtPath<FurnitureDefinition>(assetPath);
                if (def == null)
                {
                    def = ScriptableObject.CreateInstance<FurnitureDefinition>();
                    AssetDatabase.CreateAsset(def, assetPath);
                }

                def.Id = spec.Id;
                def.DisplayName = spec.DisplayName;
                def.Category = spec.Category;
                def.Prefab = savedPrefab;
                def.GlbPath = "";
                def.RealWorldSizeMeters = approxSize;
                def.Source = ItemSource.Stock;
                def.ProviderName = "Kenney CC0";
                EditorUtility.SetDirty(def);

                results.Add(def);
            }

            return results;
        }

        private static void RenderFurnitureIcon(GameObject prefab, string iconId)
        {
            if (prefab == null || string.IsNullOrEmpty(iconId)) return;

            GameObject previewRoot = Object.Instantiate(prefab, new Vector3(0f, -60f, 0f), Quaternion.identity);
            var placedComp = previewRoot.GetComponent<PlacedFurniture>();
            if (placedComp != null) Object.DestroyImmediate(placedComp);

            var lightGo = new GameObject("TempIconLight");
            lightGo.transform.position = new Vector3(2f, -56f, -2f);
            lightGo.transform.rotation = Quaternion.Euler(40f, -35f, 0f);
            Light iconLight = lightGo.AddComponent<Light>();
            iconLight.type = LightType.Directional;
            iconLight.intensity = 0.85f;
            iconLight.color = new Color(1.0f, 0.97f, 0.92f, 1f);

            var camGo = new GameObject("TempIconCamera");
            Camera iconCam = camGo.AddComponent<Camera>();
            iconCam.clearFlags = CameraClearFlags.SolidColor;
            iconCam.backgroundColor = new Color(0.957f, 0.945f, 0.918f, 1f); // #F4F1EA soft cream
            iconCam.fieldOfView = 32f;
            iconCam.nearClipPlane = 0.05f;
            iconCam.farClipPlane = 50f;
            camGo.AddComponent<UniversalAdditionalCameraData>();

            Bounds bounds = ModelNormalizer.TryGetCombinedBounds(previewRoot, out Bounds b)
                ? b
                : new Bounds(previewRoot.transform.position + Vector3.up * 0.4f, Vector3.one * 0.8f);

            float maxExtent = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z, 0.35f);
            float dist = (maxExtent * 0.94f) / Mathf.Tan(iconCam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            Quaternion angle = Quaternion.Euler(24f, 38f, 0f);
            camGo.transform.position = bounds.center - (angle * Vector3.forward) * dist;
            camGo.transform.LookAt(bounds.center);

            const int iconSize = 256;
            RenderTexture rt = RenderTexture.GetTemporary(iconSize, iconSize, 24, RenderTextureFormat.ARGB32);
            iconCam.targetTexture = rt;
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            iconCam.Render();

            var tex = new Texture2D(iconSize, iconSize, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, iconSize, iconSize), 0, 0);
            tex.Apply();

            RenderTexture.active = prev;
            iconCam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);

            string iconAssetPath = $"{IconsDir}/{iconId}.png";
            string fullPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", iconAssetPath));
            File.WriteAllBytes(fullPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(lightGo);
            Object.DestroyImmediate(previewRoot);
        }

        private static Material CreateOrLoadOakFloorResources()
        {
            string fullTexPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", OakTexResourcePath));
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(OakTexResourcePath) == null || !File.Exists(fullTexPath))
            {
                const int size = 512;
                var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
                var pixels = new Color32[size * size];
                const int plankRows = 6;
                int rowHeight = size / plankRows;

                for (int y = 0; y < size; y++)
                {
                    int row = Mathf.Min(plankRows - 1, y / rowHeight);
                    int yInRow = y - row * rowHeight;
                    bool horizSeam = yInRow <= 1 || yInRow >= rowHeight - 1;
                    int xOffset = (row * 173) % size;
                    float rowTone = ((row % 3) - 1) * 0.025f;

                    for (int x = 0; x < size; x++)
                    {
                        int plankX = (x + xOffset) % (size / 2);
                        bool vertSeam = plankX <= 1;
                        int tileIdx = ((x + xOffset) / (size / 2)) + row * 7;
                        float tileTone = ((tileIdx % 5) - 2) * 0.015f;

                        // Subtle organic oak wood grain along X
                        float grain = Mathf.Sin((y * 0.42f) + Mathf.Sin(x * 0.045f + row) * 3.0f) * 0.022f
                                    + Mathf.Sin((y * 1.15f) + x * 0.015f) * 0.010f;

                        float shade = rowTone + tileTone + grain;
                        if (horizSeam || vertSeam) shade -= 0.14f;

                        float r = Mathf.Clamp01(0.76f + shade);
                        float g = Mathf.Clamp01(0.65f + shade * 0.88f);
                        float b = Mathf.Clamp01(0.51f + shade * 0.74f);
                        pixels[y * size + x] = new Color(r, g, b, 1f);
                    }
                }

                tex.SetPixels32(pixels);
                tex.Apply();
                File.WriteAllBytes(fullTexPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(OakTexResourcePath, ImportAssetOptions.ForceUpdate);
            }

            if (AssetImporter.GetAtPath(OakTexResourcePath) is TextureImporter importer)
            {
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.filterMode = FilterMode.Bilinear;
                importer.anisoLevel = 4;
                importer.SaveAndReimport();
            }

            Texture2D oakTex = AssetDatabase.LoadAssetAtPath<Texture2D>(OakTexResourcePath);
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material oakMat = AssetDatabase.LoadAssetAtPath<Material>(OakMatPath);
            if (oakMat == null)
            {
                oakMat = new Material(shader);
                AssetDatabase.CreateAsset(oakMat, OakMatPath);
            }

            oakMat.shader = shader;
            oakMat.mainTexture = oakTex;
            oakMat.mainTextureScale = new Vector2(3f, 3f);
            if (oakMat.HasProperty("_BaseMap")) oakMat.SetTexture("_BaseMap", oakTex);
            if (oakMat.HasProperty("_BaseColor")) oakMat.SetColor("_BaseColor", Color.white);
            if (oakMat.HasProperty("_Color")) oakMat.SetColor("_Color", Color.white);
            if (oakMat.HasProperty("_Smoothness")) oakMat.SetFloat("_Smoothness", 0.14f);
            EditorUtility.SetDirty(oakMat);
            return oakMat;
        }

        private static Dictionary<string, Material> BuildScandinavianMaterials()
        {
            var dict = new Dictionary<string, Material>();
            dict["CreamLinen"] = CreateOrUpdateLitMat("OIS_CreamLinen", "#DDD4C4", 0.06f, 0f);
            dict["WarmOak"] = CreateOrUpdateLitMat("OIS_WarmOak", "#BC976E", 0.20f, 0f);
            dict["Walnut"] = CreateOrUpdateLitMat("OIS_Walnut", "#74563C", 0.22f, 0f);
            dict["SageFabric"] = CreateOrUpdateLitMat("OIS_SageFabric", "#768D7C", 0.10f, 0f);
            dict["CharcoalMetal"] = CreateOrUpdateLitMat("OIS_CharcoalMetal", "#3A3F42", 0.35f, 0.25f);
            dict["Brass"] = CreateOrUpdateLitMat("OIS_Brass", "#C4A46A", 0.50f, 0.55f);
            dict["BotanicalGreen"] = CreateOrUpdateLitMat("OIS_BotanicalGreen", "#4C6A4F", 0.16f, 0f);
            dict["CeramicStone"] = CreateOrUpdateLitMat("OIS_CeramicStone", "#D6CFC2", 0.22f, 0f);
            dict["WovenRug"] = CreateOrUpdateLitMat("OIS_WovenRug", "#C4BCAD", 0.04f, 0f);
            dict["RugTrim"] = CreateOrUpdateLitMat("OIS_RugTrim", "#8B9F8E", 0.06f, 0f);
            dict["PlasterWall"] = CreateOrUpdateLitMat("OIS_PlasterWall", "#E5DFD3", 0.05f, 0f);
            dict["Baseboard"] = CreateOrUpdateLitMat("OIS_Baseboard", "#F4F0E8", 0.12f, 0f);
            return dict;
        }

        private static Material CreateOrUpdateLitMat(string assetName, string hex, float smoothness, float metallic)
        {
            string path = $"{FurnitureMatsDir}/{assetName}.mat";
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }

            ColorUtility.TryParseHtmlString(hex, out Color col);
            mat.shader = shader;
            mat.color = col;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", col);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void ApplyOISMaterialsToStockItem(string specId, GameObject root, Dictionary<string, Material> mats)
        {
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                Material[] src = r.sharedMaterials;
                if (src == null || src.Length == 0) continue;
                var updated = new Material[src.Length];

                for (int i = 0; i < src.Length; i++)
                {
                    string slot = src[i] != null ? src[i].name.ToLowerInvariant() : "";
                    if (specId == "sofa_modern")
                        updated[i] = slot.Contains("metal") ? mats["Walnut"] : mats["CreamLinen"];
                    else if (specId == "armchair_modern")
                        updated[i] = slot.Contains("metal") ? mats["WarmOak"] : mats["SageFabric"];
                    else if (specId == "coffee_table")
                        updated[i] = mats["WarmOak"];
                    else if (specId == "work_desk")
                        updated[i] = slot.Contains("metal") ? mats["Brass"] : mats["WarmOak"];
                    else if (specId == "bookcase_open")
                        updated[i] = mats["WarmOak"];
                    else if (specId == "floor_lamp")
                        updated[i] = slot.Contains("lamp") ? mats["CreamLinen"] : mats["CharcoalMetal"];
                    else if (specId == "potted_plant")
                    {
                        if (slot.Contains("plant")) updated[i] = mats["BotanicalGreen"];
                        else if (slot.Contains("dark")) updated[i] = mats["Walnut"];
                        else updated[i] = mats["CeramicStone"];
                    }
                    else if (specId == "area_rug")
                        updated[i] = slot.Contains("darker") ? mats["RugTrim"] : mats["WovenRug"];
                    else
                        updated[i] = mats["WarmOak"];
                }

                r.sharedMaterials = updated;
            }
        }

        private static void CreateScandinavianSimEnvironment(Material oakFloorMat, Dictionary<string, Material> mats)
        {
            const float w = 5.6f;
            const float d = 4.6f;
            const float h = 2.8f;
            const float t = 0.12f;

            var root = new GameObject("OIS_ScandinavianRoom_SimEnv");

            // Floor slab top at y = 0 (with BoxCollider for AR plane detection)
            CreateRoomBox(root.transform, "SimFloor", new Vector3(0f, -0.05f, 0f), new Vector3(w + t * 2f, 0.10f, d + t * 2f), oakFloorMat, keepCollider: true);

            // Ceiling slab above view (no collider needed)
            CreateRoomBox(root.transform, "SimCeiling", new Vector3(0f, h + 0.05f, 0f), new Vector3(w + t * 2f, 0.10f, d + t * 2f), mats["Baseboard"], keepCollider: false);

            // 4 warm ivory plaster walls with colliders for vertical ARPlane detection
            CreateRoomBox(root.transform, "Wall_North", new Vector3(0f, h * 0.5f, d * 0.5f + t * 0.5f), new Vector3(w + t * 2f, h, t), mats["PlasterWall"], keepCollider: true);
            CreateRoomBox(root.transform, "Wall_South", new Vector3(0f, h * 0.5f, -d * 0.5f - t * 0.5f), new Vector3(w + t * 2f, h, t), mats["PlasterWall"], keepCollider: true);
            CreateRoomBox(root.transform, "Wall_East", new Vector3(w * 0.5f + t * 0.5f, h * 0.5f, 0f), new Vector3(t, h, d), mats["PlasterWall"], keepCollider: true);
            CreateRoomBox(root.transform, "Wall_West", new Vector3(-w * 0.5f - t * 0.5f, h * 0.5f, 0f), new Vector3(t, h, d), mats["PlasterWall"], keepCollider: true);

            // Crisp architectural baseboards (no colliders so wall planes stay unfragmented)
            CreateRoomBox(root.transform, "Trim_North", new Vector3(0f, 0.05f, d * 0.5f - 0.01f), new Vector3(w, 0.10f, 0.02f), mats["Baseboard"], keepCollider: false);
            CreateRoomBox(root.transform, "Trim_South", new Vector3(0f, 0.05f, -d * 0.5f + 0.01f), new Vector3(w, 0.10f, 0.02f), mats["Baseboard"], keepCollider: false);
            CreateRoomBox(root.transform, "Trim_East", new Vector3(w * 0.5f - 0.01f, 0.05f, 0f), new Vector3(0.02f, 0.10f, d), mats["Baseboard"], keepCollider: false);
            CreateRoomBox(root.transform, "Trim_West", new Vector3(-w * 0.5f + 0.01f, 0.05f, 0f), new Vector3(0.02f, 0.10f, d), mats["Baseboard"], keepCollider: false);

            // Sunlit Scandinavian timber window on North wall (soft diffused daylight pane, no black void)
            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            Material skyPaneMat = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsDir}/OIS_DaylightWindowMat.mat");
            if (skyPaneMat == null)
            {
                skyPaneMat = new Material(unlitShader);
                AssetDatabase.CreateAsset(skyPaneMat, $"{MaterialsDir}/OIS_DaylightWindowMat.mat");
            }
            ColorUtility.TryParseHtmlString("#DCE5DE", out Color daySky);
            skyPaneMat.shader = unlitShader;
            skyPaneMat.color = daySky;
            if (skyPaneMat.HasProperty("_BaseColor")) skyPaneMat.SetColor("_BaseColor", daySky);
            EditorUtility.SetDirty(skyPaneMat);

            float winZ = d * 0.5f - 0.015f;
            CreateRoomBox(root.transform, "WindowGlass", new Vector3(0.35f, 1.45f, winZ), new Vector3(2.45f, 1.95f, 0.02f), skyPaneMat, keepCollider: false);
            CreateRoomBox(root.transform, "WinFrame_Top", new Vector3(0.35f, 2.45f, winZ - 0.01f), new Vector3(2.60f, 0.08f, 0.04f), mats["WarmOak"], keepCollider: false);
            CreateRoomBox(root.transform, "WinFrame_Bottom", new Vector3(0.35f, 0.45f, winZ - 0.01f), new Vector3(2.60f, 0.08f, 0.05f), mats["WarmOak"], keepCollider: false);
            CreateRoomBox(root.transform, "WinFrame_Left", new Vector3(-0.91f, 1.45f, winZ - 0.01f), new Vector3(0.08f, 2.08f, 0.04f), mats["WarmOak"], keepCollider: false);
            CreateRoomBox(root.transform, "WinFrame_Right", new Vector3(1.61f, 1.45f, winZ - 0.01f), new Vector3(0.08f, 2.08f, 0.04f), mats["WarmOak"], keepCollider: false);
            CreateRoomBox(root.transform, "WinMullion_1", new Vector3(-0.07f, 1.45f, winZ - 0.01f), new Vector3(0.05f, 1.96f, 0.03f), mats["WarmOak"], keepCollider: false);
            CreateRoomBox(root.transform, "WinMullion_2", new Vector3(0.77f, 1.45f, winZ - 0.01f), new Vector3(0.05f, 1.96f, 0.03f), mats["WarmOak"], keepCollider: false);

            // Minimalist framed sage wall art on West wall
            float artX = -w * 0.5f + 0.015f;
            CreateRoomBox(root.transform, "ArtFrame", new Vector3(artX, 1.55f, 0.25f), new Vector3(0.03f, 0.92f, 0.72f), mats["WarmOak"], keepCollider: false);
            CreateRoomBox(root.transform, "ArtMat", new Vector3(artX + 0.012f, 1.55f, 0.25f), new Vector3(0.02f, 0.82f, 0.62f), mats["Baseboard"], keepCollider: false);
            CreateRoomBox(root.transform, "ArtCanvas", new Vector3(artX + 0.018f, 1.55f, 0.25f), new Vector3(0.015f, 0.58f, 0.42f), mats["SageFabric"], keepCollider: false);

            // Room Sunlight & Soft Fill inside isolated SimEnv scene
            var simSunGo = new GameObject("SimSunlight");
            simSunGo.transform.SetParent(root.transform, false);
            simSunGo.transform.rotation = Quaternion.Euler(42f, -34f, 0f);
            var simSun = simSunGo.AddComponent<Light>();
            simSun.type = LightType.Directional;
            simSun.color = new Color(1.0f, 0.97f, 0.92f, 1f);
            simSun.intensity = 0.72f;
            simSun.shadows = LightShadows.Soft;
            simSun.shadowStrength = 0.45f;

            var fillGo = new GameObject("SimCeilingFill");
            fillGo.transform.SetParent(root.transform, false);
            fillGo.transform.localPosition = new Vector3(0f, 2.55f, 0f);
            var fillLight = fillGo.AddComponent<Light>();
            fillLight.type = LightType.Point;
            fillLight.color = new Color(1.0f, 0.98f, 0.94f, 1f);
            fillLight.intensity = 0.55f;
            fillLight.range = 10f;
            fillLight.shadows = LightShadows.None;

            // Attach internal SimulationEnvironment component from Unity.XR.Simulation assembly
            System.Type simEnvType = typeof(UnityEngine.XR.Simulation.SimulationCameraPoseProvider).Assembly
                .GetType("UnityEngine.XR.Simulation.SimulationEnvironment");
            if (simEnvType != null)
            {
                Component simEnv = root.AddComponent(simEnvType);
                Vector3 startPos = new Vector3(-2.15f, 1.62f, -1.85f);
                Vector3 lookAt = new Vector3(0.15f, 0.38f, 0.45f);
                Quaternion startRot = Quaternion.LookRotation((lookAt - startPos).normalized, Vector3.up);

                var so = new SerializedObject(simEnv);
                SetPoseProp(so.FindProperty("m_CameraStartingPose"), startPos, startRot);
                SetPoseProp(so.FindProperty("m_DefaultViewPose"), startPos, startRot);
                var boundsProp = so.FindProperty("m_CameraMovementBounds");
                if (boundsProp != null)
                    boundsProp.boundsValue = new Bounds(new Vector3(0f, 1.35f, 0f), new Vector3(w - 0.6f, 2.2f, d - 0.6f));

                SerializedProperty rs = so.FindProperty("m_RenderSettings");
                if (rs != null)
                {
                    rs.FindPropertyRelative("m_AmbientMode").intValue = (int)AmbientMode.Trilight;
                    rs.FindPropertyRelative("m_AmbientSkyColor").colorValue = new Color(0.50f, 0.49f, 0.46f, 1f);
                    rs.FindPropertyRelative("m_AmbientEquatorColor").colorValue = new Color(0.43f, 0.41f, 0.38f, 1f);
                    rs.FindPropertyRelative("m_AmbientGroundColor").colorValue = new Color(0.32f, 0.29f, 0.25f, 1f);
                    rs.FindPropertyRelative("m_UseSceneSun").boolValue = false;
                    rs.FindPropertyRelative("m_Sun").objectReferenceValue = simSun;
                }
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            else
            {
                Debug.LogError("[OIS] Could not resolve UnityEngine.XR.Simulation.SimulationEnvironment type!");
            }

            GameObject savedSimEnv = PrefabUtility.SaveAsPrefabAsset(root, SimEnvPrefabPath);
            Object.DestroyImmediate(root);

            // Point XRSimulationPreferences.asset -> OIS_ScandinavianRoom_SimEnv.prefab
            Object prefs = AssetDatabase.LoadAssetAtPath<Object>("Assets/XR/UserSimulationSettings/Resources/XRSimulationPreferences.asset");
            if (prefs != null && savedSimEnv != null)
            {
                var prefsSo = new SerializedObject(prefs);
                SerializedProperty envProp = prefsSo.FindProperty("m_EnvironmentPrefab");
                if (envProp != null)
                {
                    envProp.objectReferenceValue = savedSimEnv;
                    prefsSo.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(prefs);
                }
            }
        }

        private static void CreateRoomBox(Transform parent, string name, Vector3 localPos, Vector3 scale, Material mat, bool keepCollider)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!keepCollider)
            {
                Collider col = go.GetComponent<Collider>();
                if (col != null) Object.DestroyImmediate(col);
            }
        }

        private static void SetPoseProp(SerializedProperty poseProp, Vector3 pos, Quaternion rot)
        {
            if (poseProp == null) return;
            SerializedProperty p = poseProp.FindPropertyRelative("position");
            SerializedProperty r = poseProp.FindPropertyRelative("rotation");
            if (p != null) p.vector3Value = pos;
            if (r != null) r.quaternionValue = rot;
        }

        private static GameObject CreateOrLoadPlaneVisualizerPrefab()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(PlaneMaterialPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, PlaneMaterialPath);
            }

            // Subtle translucent OIS sage plane overlay so the room stays clean & bright
            Color subtleSage = new Color(0.54f, 0.67f, 0.57f, 0.14f);
            mat.shader = shader;
            mat.color = subtleSage;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", subtleSage);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", subtleSage);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);

            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(PlanePrefabPath);
            if (existing != null) return existing;

            var go = new GameObject("OIS_ARPlaneVisualizer");
            go.AddComponent<ARPlane>();
            go.AddComponent<ARPlaneMeshVisualizer>();
            go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            go.AddComponent<MeshCollider>();

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(go, PlanePrefabPath);
            Object.DestroyImmediate(go);
            return saved;
        }

        private static void CreateExampleSecretsAsset()
        {
            string examplePath = $"{SecretsDir}/ApiKeys.example.asset";
            if (AssetDatabase.LoadAssetAtPath<ApiKeysConfig>(examplePath) == null)
            {
                var cfg = ScriptableObject.CreateInstance<ApiKeysConfig>();
                cfg.MeshyApiKey = "REPLACE_WITH_LOCAL_MESHY_KEY_IN_GITIGNORED_ApiKeys.asset";
                AssetDatabase.CreateAsset(cfg, examplePath);
            }
        }

        private static void AddSceneToBuildSettings(string scenePath)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            foreach (var s in scenes)
            {
                if (s.path == scenePath) return;
            }
            scenes.Insert(0, new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static void EnsureFolders()
        {
            CreateFolderRecursive("Assets/_OIS/Scenes");
            CreateFolderRecursive(PrefabDir);
            CreateFolderRecursive(CatalogDir);
            CreateFolderRecursive(SecretsDir);
            CreateFolderRecursive(SettingsDir);
            CreateFolderRecursive(MaterialsDir);
            CreateFolderRecursive(FurnitureMatsDir);
            CreateFolderRecursive(ResourcesMatsDir);
            CreateFolderRecursive(IconsDir);
        }

        private static void CreateFolderRecursive(string assetFolderPath)
        {
            string full = Path.GetFullPath(Path.Combine(Application.dataPath, "..", assetFolderPath));
            Directory.CreateDirectory(full);
        }
    }
}
