using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using OIS.Catalog;
using OIS.Core;
using OIS.Generation;
using OIS.Placement;
using OIS.Platform;
using OIS.Scan;
using UnityEngine;
using UnityEngine.UI;

namespace OIS.UI
{
    public enum AppScreen
    {
        Projects,
        CreationMethod,
        Workspace
    }

    public enum DockTab
    {
        Catalog,
        Surfaces,
        AI
    }

    /// <summary>
    /// Mobile-first OIS ("Oriented In Silence") 430x932 portrait application UI:
    /// 1) Projects home screen (hero card + scrollable saved/template rooms)
    /// 2) New Project / Creation Method cards (Scan Room Live, Create Room, Load JSON, AI Studio)
    /// 3) Clean workspace (AR / 3D / Walk / 2D switcher, contextual selection controls,
    ///    bottom action bar, and slide-up half-sheet with 3D furniture icons & hold-and-drag placement).
    /// Displays simulation mode and pre-generated asset badges clearly in the HUD.
    /// </summary>
    public class ARHUDController : MonoBehaviour
    {
        [SerializeField] private CatalogService catalogService;
        [SerializeField] private PlacementController placementController;
        [SerializeField] private SelectionController selectionController;
        [SerializeField] private WallTinter wallTinter;
        [SerializeField] private RoomLayoutExporter layoutExporter;
        [SerializeField] private ARCapabilityProbe capabilityProbe;
        [SerializeField] private ApiKeysConfig apiKeysConfig;
        [SerializeField] private CameraViewController viewController;
        [SerializeField] private RoomLayoutViewer roomViewer;

        private GameObject _projectsScreen;
        private GameObject _creationScreen;
        private GameObject _workspaceScreen;

        private RectTransform _recentListContainer;
        private InputField _projectNameInput;
        private Text _projectTitleText;
        private Text _bannerPillText;
        private Text _statusToastText;
        private GameObject _selectionBar;
        private Text _selectionInfoText;

        private GameObject _studioCamControls;
        private GameObject _walkStepBtnObj;

        private Transform _catalogCardsContainer;
        private Transform _categoryChipsContainer;
        private string _activeCategory = "All";

        private GameObject _bottomSheet;
        private Text _sheetTitleText;
        private GameObject _catalogContent;
        private GameObject _surfacesContent;
        private GameObject _aiContent;
        private bool _sheetOpen;
        private DockTab _currentTab = DockTab.Catalog;

        private readonly Dictionary<WorkspaceViewMode, Button> _viewButtons = new Dictionary<WorkspaceViewMode, Button>();

        private Button _paintToggleButton;
        private Text _paintToggleText;
        private readonly List<RectTransform> _wallSwatchRings = new List<RectTransform>();
        private readonly List<RectTransform> _floorSwatchRings = new List<RectTransform>();

        private InputField _promptInput;
        private Button _generateButton;
        private Text _generateButtonText;

        private Texture2D _heroLivingTex;
        private Texture2D _studioThumbTex;

        private IModelGenerator _generator;
        private CancellationTokenSource _genCts;
        private string _activeProjectName = "Living Room AR";
        private AppScreen _currentScreen = AppScreen.Projects;

        public AppScreen CurrentScreen => _currentScreen;

        public void Configure(
            CatalogService catalog,
            PlacementController placement,
            SelectionController selection,
            WallTinter tinter,
            RoomLayoutExporter exporter,
            ARCapabilityProbe probe,
            ApiKeysConfig keys = null)
        {
            catalogService = catalog;
            placementController = placement;
            selectionController = selection;
            wallTinter = tinter;
            layoutExporter = exporter;
            capabilityProbe = probe;
            apiKeysConfig = keys;
        }

        public void ConfigureApp(CameraViewController vc, RoomLayoutViewer viewer)
        {
            viewController = vc;
            roomViewer = viewer;
        }

        private void Start()
        {
            _generator = new MeshyGenerator(apiKeysConfig);
            _heroLivingTex = Resources.Load<Texture2D>("Thumbnails/hero_living_room");
            _studioThumbTex = Resources.Load<Texture2D>("Thumbnails/thumb_studio");

            BuildAppCanvas();
            BindEvents();
            RebuildCategoryChips();
            RebuildCatalogCards();
            RefreshProjectsList();
            RefreshSelection(selectionController != null ? selectionController.Selected : null);
            CloseBottomSheet();
            UpdateViewModeButtons();
            ShowScreen(AppScreen.Projects);
        }

        private void OnDestroy()
        {
            _genCts?.Cancel();
            _genCts?.Dispose();
            if (catalogService != null) catalogService.OnCatalogChanged -= RebuildCatalogCards;
            if (selectionController != null)
            {
                selectionController.OnSelectionChanged -= RefreshSelection;
                selectionController.OnSelectedModified -= RefreshSelection;
            }
            if (placementController != null) placementController.OnStatusMessage -= SetStatus;
            if (wallTinter != null) wallTinter.OnWallTinted -= SetStatus;
            if (viewController != null) viewController.OnViewModeChanged -= OnViewModeChanged;
        }

        private void Update()
        {
            if (_currentScreen != AppScreen.Workspace || _bannerPillText == null) return;

            WorkspaceViewMode mode = viewController != null ? viewController.CurrentMode : WorkspaceViewMode.ARScan;
            if (mode == WorkspaceViewMode.ARScan)
            {
                string simLabel = capabilityProbe != null ? capabilityProbe.HonestyBannerText : "AR Foundation XR Simulation (Editor)";
                int planes = capabilityProbe != null ? capabilityProbe.DetectedPlaneCount : 0;
                _bannerPillText.text = $"{simLabel} · {planes} planes";
            }
            else
            {
                string dims = roomViewer != null ? $"{roomViewer.RoomWidthMeters:0.0} × {roomViewer.RoomDepthMeters:0.0} m" : "Studio Room";
                string modeLabel = mode == WorkspaceViewMode.TopDown2D ? "2D Floor Plan"
                    : mode == WorkspaceViewMode.Walkthrough ? "Walkthrough" : "3D Orbit";
                _bannerPillText.text = $"{modeLabel} · {dims}";
            }
        }

        private void BindEvents()
        {
            if (catalogService != null) catalogService.OnCatalogChanged += RebuildCatalogCards;
            if (selectionController != null)
            {
                selectionController.OnSelectionChanged += RefreshSelection;
                selectionController.OnSelectedModified += RefreshSelection;
            }
            if (placementController != null) placementController.OnStatusMessage += SetStatus;
            if (wallTinter != null) wallTinter.OnWallTinted += SetStatus;
            if (viewController != null) viewController.OnViewModeChanged += OnViewModeChanged;
        }

        public void ShowScreen(AppScreen screen)
        {
            _currentScreen = screen;
            if (_projectsScreen != null) _projectsScreen.SetActive(screen == AppScreen.Projects);
            if (_creationScreen != null) _creationScreen.SetActive(screen == AppScreen.CreationMethod);
            if (_workspaceScreen != null) _workspaceScreen.SetActive(screen == AppScreen.Workspace);

            if (screen == AppScreen.Projects)
                RefreshProjectsList();
        }

        private void BuildAppCanvas()
        {
            var canvasGo = new GameObject("OIS_AR_HUD");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(430f, 932f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();

            BuildProjectsScreen(canvasGo.transform);
            BuildCreationScreen(canvasGo.transform);
            BuildWorkspaceScreen(canvasGo.transform);
        }

        // =====================================================================
        // SCREEN 1: MOBILE PORTRAIT PROJECTS HOME
        // =====================================================================
        private void BuildProjectsScreen(Transform root)
        {
            RectTransform screen = OISTheme.CreatePanel(root, "ProjectsScreen",
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, OISTheme.BgIvory);
            _projectsScreen = screen.gameObject;

            RectTransform content = OISTheme.CreatePanel(screen, "SafeContainer",
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Color.clear);
            OISTheme.Stretch(content, 16, 16, 16, 22);

            // Header
            Text eyebrow = OISTheme.CreateText(content, "Eyebrow", "OIS  ·  ORIENTED IN SILENCE",
                10, TextAnchor.UpperLeft, OISTheme.MutedGray, FontStyle.Bold);
            OISTheme.SetRect(eyebrow.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1),
                new Vector2(2, -4), new Vector2(-120, 16));

            Text title = OISTheme.CreateText(content, "ProjectsTitle", "Projects",
                28, TextAnchor.MiddleLeft, OISTheme.Charcoal, FontStyle.Bold);
            OISTheme.SetRect(title.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1),
                new Vector2(0, -18), new Vector2(220, 42));

            OISTheme.CreatePillButton(content, "NewProjectBtn", "+  New",
                new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1),
                new Vector2(0, -16), new Vector2(110, 42),
                OISTheme.ForestGreen, Color.white, 14, 21, () =>
                {
                    if (_projectNameInput != null && string.IsNullOrWhiteSpace(_projectNameInput.text))
                        _projectNameInput.text = "Living Room Redesign";
                    ShowScreen(AppScreen.CreationMethod);
                });

            // Featured Hero Card
            var heroCard = OISTheme.CreateOutlinedCard(content, "HeroCard",
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1),
                new Vector2(0, -72), new Vector2(0, 356), OISTheme.CardWhite, OISTheme.BorderWarm, 22, 1.5f);

            RectTransform photoClip = OISTheme.CreateRoundedPanel(heroCard.Inner, "HeroPhotoClip",
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1),
                new Vector2(0, -10), new Vector2(-20, 252), OISTheme.SurfaceCream, 16);
            photoClip.gameObject.AddComponent<RectMask2D>();
            AddThumbnailRawImage(photoClip, _heroLivingTex);

            OISTheme.CreateBadgePill(photoClip, "HeroLivePill", "AR SCAN  ·  LIVE",
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1),
                new Vector2(12, -12), new Vector2(134, 26), new Color(1f, 1f, 1f, 0.92f), OISTheme.ForestGreen, 10);

            Text heroTitle = OISTheme.CreateText(heroCard.Inner, "HeroTitle", "Living Room AR",
                19, TextAnchor.MiddleLeft, OISTheme.Charcoal, FontStyle.Bold);
            OISTheme.SetRect(heroTitle.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 0),
                new Vector2(18, 48), new Vector2(-86, 28));

            Text heroSub = OISTheme.CreateText(heroCard.Inner, "HeroSubtitle", "AR Room Scan  ·  3D Orbit  ·  2D Floor Plan",
                12, TextAnchor.MiddleLeft, OISTheme.MutedGray);
            OISTheme.SetRect(heroSub.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 0),
                new Vector2(18, 20), new Vector2(-86, 22));

            OISTheme.CreateCircleButton(heroCard.Inner, "HeroOpenBtn", ">",
                new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0),
                new Vector2(-16, 24), 48f, OISTheme.ForestGreen, Color.white, 20,
                () => _ = LaunchARWorkspaceAsync("Living Room AR", openCatalog: false));

            // Scrollable Recent & Templates list
            Text recentHeading = OISTheme.CreateText(content, "RecentTitle", "Templates & Saved Rooms",
                16, TextAnchor.MiddleLeft, OISTheme.Charcoal, FontStyle.Bold);
            OISTheme.SetRect(recentHeading.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1),
                new Vector2(2, -444), new Vector2(-4, 28));

            RectTransform scrollArea = OISTheme.CreatePanel(content, "RecentScroll",
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Color.clear);
            OISTheme.Stretch(scrollArea, 0, 0, 0, 480);
            scrollArea.gameObject.AddComponent<RectMask2D>();
            var scroll = scrollArea.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;

            RectTransform listRoot = OISTheme.CreatePanel(scrollArea, "RecentProjectsList",
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1),
                Vector2.zero, new Vector2(0, 0), Color.clear);
            var vlg = listRoot.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 10;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            var csf = listRoot.gameObject.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll.viewport = scrollArea;
            scroll.content = listRoot;
            _recentListContainer = listRoot;
        }

        private void RefreshProjectsList()
        {
            if (_recentListContainer == null) return;

            for (int i = _recentListContainer.childCount - 1; i >= 0; i--)
                Destroy(_recentListContainer.GetChild(i).gameObject);

            AddProjectRowCard("Template_LivingRoom", "Scandinavian Living Room",
                "5.4 × 4.4 m  ·  6 items  ·  3D Template", _heroLivingTex,
                () => _ = OpenTemplateRoomAsync("living_room", "Scandinavian Living Room"));

            AddProjectRowCard("Template_Studio", "Minimalist Dining & Studio",
                "3.8 × 3.2 m  ·  4 items  ·  3D Template", _studioThumbTex != null ? _studioThumbTex : _heroLivingTex,
                () => _ = OpenTemplateRoomAsync("home_studio", "Minimalist Dining & Studio"));

            if (layoutExporter != null)
            {
                List<SavedProjectInfo> saved = layoutExporter.ListSavedLayouts(4);
                for (int i = 0; i < saved.Count; i++)
                {
                    SavedProjectInfo info = saved[i];
                    Texture2D thumb = i % 2 == 0 ? _heroLivingTex : (_studioThumbTex != null ? _studioThumbTex : _heroLivingTex);
                    AddProjectRowCard($"SavedProject_{i}", info.DisplayName, info.Subtitle, thumb,
                        () => _ = OpenSavedJsonAsync(info.FilePath, info.DisplayName));
                }
            }
        }

        private void AddProjectRowCard(string goName, string titleText, string subtitleText, Texture2D thumbTex, Action onClick)
        {
            var card = OISTheme.CreateOutlinedCard(_recentListContainer, goName,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1),
                Vector2.zero, new Vector2(0, 78), OISTheme.CardWhite, OISTheme.BorderWarm, 18, 1.5f);
            var le = card.Outer.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 78f;
            le.minHeight = 78f;

            var btn = card.Outer.gameObject.AddComponent<Button>();
            btn.targetGraphic = card.Inner.GetComponent<Image>();
            btn.onClick.AddListener(() => onClick?.Invoke());

            RectTransform thumbClip = OISTheme.CreateRoundedPanel(card.Inner, "ThumbClip",
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                new Vector2(10, 0), new Vector2(56, 56), OISTheme.SurfaceCream, 12);
            thumbClip.gameObject.AddComponent<RectMask2D>();
            AddThumbnailRawImage(thumbClip, thumbTex);

            Text title = OISTheme.CreateText(card.Inner, "Title", titleText, 15, TextAnchor.MiddleLeft, OISTheme.Charcoal, FontStyle.Bold);
            OISTheme.SetRect(title.rectTransform, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(0, 0.5f),
                new Vector2(78, 11), new Vector2(-114, 22));

            Text sub = OISTheme.CreateText(card.Inner, "Subtitle", subtitleText, 11, TextAnchor.MiddleLeft, OISTheme.MutedGray);
            OISTheme.SetRect(sub.rectTransform, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(0, 0.5f),
                new Vector2(78, -11), new Vector2(-114, 18));

            Text chevron = OISTheme.CreateText(card.Inner, "Chevron", ">", 18, TextAnchor.MiddleCenter, OISTheme.MutedGray, FontStyle.Bold);
            OISTheme.SetRect(chevron.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f),
                new Vector2(-14, 0), new Vector2(24, 24));
        }

        // =====================================================================
        // SCREEN 2: MOBILE PORTRAIT NEW PROJECT / CREATION METHOD
        // =====================================================================
        private void BuildCreationScreen(Transform root)
        {
            RectTransform screen = OISTheme.CreatePanel(root, "CreationScreen",
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, OISTheme.BgIvory);
            _creationScreen = screen.gameObject;

            RectTransform content = OISTheme.CreatePanel(screen, "SafeContainer",
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Color.clear);
            OISTheme.Stretch(content, 18, 18, 18, 22);

            OISTheme.CreateCircleButton(content, "BackToProjectsBtn", "<-",
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1),
                new Vector2(0, -4), 44f, OISTheme.SurfaceCream, OISTheme.Charcoal, 16,
                () => ShowScreen(AppScreen.Projects));

            Text navTitle = OISTheme.CreateText(content, "NavTitle", "New project", 17, TextAnchor.MiddleCenter, OISTheme.Charcoal, FontStyle.Bold);
            OISTheme.SetRect(navTitle.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1),
                new Vector2(0, -10), new Vector2(200, 32));

            Text heading = OISTheme.CreateText(content, "Heading", "Creation method", 26, TextAnchor.MiddleLeft, OISTheme.Charcoal, FontStyle.Bold);
            OISTheme.SetRect(heading.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1),
                new Vector2(2, -68), new Vector2(-4, 34));

            Text sub = OISTheme.CreateText(content, "Subheading", "Choose how to create this project.", 13, TextAnchor.MiddleLeft, OISTheme.MutedGray);
            OISTheme.SetRect(sub.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1),
                new Vector2(2, -104), new Vector2(-4, 22));

            Text nameLabel = OISTheme.CreateText(content, "NameLabel", "Project name (optional)", 12, TextAnchor.MiddleLeft, OISTheme.MutedGray);
            OISTheme.SetRect(nameLabel.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1),
                new Vector2(2, -142), new Vector2(-4, 20));

            _projectNameInput = OISTheme.CreateStyledInputField(content, "ProjectNameInput", "Living Room Redesign", "Untitled project",
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1), new Vector2(0, -166), new Vector2(0, 48));

            BuildMethodCard(content, "Card_ScanRoom", -236, "AR", "Scan Room",
                "Place & hold-drag furniture onto live planes.",
                "Live · AR Sim", OISTheme.ForestGreen, Color.white, true,
                () => _ = LaunchARWorkspaceAsync(GetEnteredProjectName(), openCatalog: false));

            BuildMethodCard(content, "Card_CreateRoom", -340, "3D", "Create a room",
                "Start in 3D Orbit, Walkthrough & 2D Floor Plan.",
                ">", Color.clear, OISTheme.MutedGray, false,
                () => _ = OpenTemplateRoomAsync("living_room", GetEnteredProjectName()));

            BuildMethodCard(content, "Card_ImportJson", -444, "{}", "Open saved room JSON",
                "Load the latest ois.roomlayout/0.1 export.",
                ">", Color.clear, OISTheme.MutedGray, false,
                () => _ = OpenLatestSavedJsonAsync());

            BuildMethodCard(content, "Card_AIStudio", -548, "AI", "AI Furniture Studio",
                "Generate cached 3D GLB items from text.",
                "$0 Cache", OISTheme.SageTint, OISTheme.ForestGreen, true,
                () => _ = LaunchARWorkspaceAsync(GetEnteredProjectName(), openCatalog: false, initialTab: DockTab.AI, openSheet: true));
        }

        private void BuildMethodCard(
            Transform parent, string cardName, float topY,
            string iconText, string titleText, string subtitleText,
            string rightBadgeText, Color badgeBg, Color badgeTextColor, bool showPillBg,
            Action onClick)
        {
            var card = OISTheme.CreateOutlinedCard(parent, cardName,
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1),
                new Vector2(0, topY), new Vector2(0, 90), OISTheme.CardWhite, OISTheme.BorderWarm, 18, 1.5f);

            var btn = card.Outer.gameObject.AddComponent<Button>();
            btn.targetGraphic = card.Inner.GetComponent<Image>();
            btn.onClick.AddListener(() => onClick?.Invoke());

            OISTheme.CreateCircleBadge(card.Inner, "IconBadge", iconText,
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                new Vector2(14, 0), 44f, OISTheme.SageTint, OISTheme.ForestGreen, 13);

            float rightReserve = showPillBg ? -172f : -108f;
            Text t = OISTheme.CreateText(card.Inner, "Title", titleText, 16, TextAnchor.MiddleLeft, OISTheme.Charcoal, FontStyle.Bold);
            OISTheme.SetRect(t.rectTransform, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(0, 0.5f),
                new Vector2(70, 12), new Vector2(rightReserve, 22));

            Text s = OISTheme.CreateText(card.Inner, "Subtitle", subtitleText, 11, TextAnchor.MiddleLeft, OISTheme.MutedGray);
            OISTheme.SetRect(s.rectTransform, new Vector2(0, 0.5f), new Vector2(1, 0.5f), new Vector2(0, 0.5f),
                new Vector2(70, -12), new Vector2(rightReserve, 28));

            if (showPillBg)
            {
                OISTheme.CreateBadgePill(card.Inner, "PillBadge", rightBadgeText,
                    new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f),
                    new Vector2(-12, 0), new Vector2(92, 26), badgeBg, badgeTextColor, 10);
            }
            else
            {
                Text chev = OISTheme.CreateText(card.Inner, "Chevron", rightBadgeText, 18, TextAnchor.MiddleCenter, badgeTextColor, FontStyle.Bold);
                OISTheme.SetRect(chev.rectTransform, new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f),
                    new Vector2(-14, 0), new Vector2(24, 24));
            }
        }

        // =====================================================================
        // SCREEN 3: MOBILE WORKSPACE (Compact Top Bar, Floating Selection, Slide-Up Sheet)
        // =====================================================================
        private void BuildWorkspaceScreen(Transform root)
        {
            RectTransform ws = OISTheme.CreatePanel(root, "WorkspaceScreen",
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Color.clear);
            _workspaceScreen = ws.gameObject;

            // 1. Two-row mobile header (98px)
            RectTransform topBar = OISTheme.CreatePanel(ws, "TopBar",
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1),
                Vector2.zero, new Vector2(0, 98), OISTheme.BgIvoryTranslucent);
            OISTheme.CreatePanel(topBar, "TopBorder",
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0),
                Vector2.zero, new Vector2(0, 1.5f), OISTheme.BorderWarm);

            OISTheme.CreateCircleButton(topBar, "WorkspaceBackBtn", "<-",
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1),
                new Vector2(14, -10), 38f, OISTheme.SurfaceCream, OISTheme.Charcoal, 15,
                () =>
                {
                    if (placementController != null) placementController.WallPaintMode = false;
                    UpdatePaintToggleVisual();
                    selectionController?.Deselect();
                    CloseBottomSheet();
                    ShowScreen(AppScreen.Projects);
                });

            _projectTitleText = OISTheme.CreateText(topBar, "ProjectTitleText", _activeProjectName,
                16, TextAnchor.MiddleLeft, OISTheme.Charcoal, FontStyle.Bold);
            OISTheme.SetRect(_projectTitleText.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1),
                new Vector2(62, -11), new Vector2(-174, 36));

            OISTheme.CreatePillButton(topBar, "ExportBtn", "Export",
                new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1),
                new Vector2(-14, -11), new Vector2(96, 36), OISTheme.ForestGreen, Color.white, 13, 18, OnExportClicked);

            // Row 2: Segmented View Switcher (AR | 3D | Walk | 2D)
            RectTransform segTrack = OISTheme.CreateRoundedPanel(topBar, "ViewSegmentedTrack",
                new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0),
                new Vector2(0, 8), new Vector2(402, 36), OISTheme.SurfaceCream, 18);

            _viewButtons.Clear();
            AddViewSegmentBtn(segTrack, "ViewBtn_AR", "AR", WorkspaceViewMode.ARScan, 5f);
            AddViewSegmentBtn(segTrack, "ViewBtn_3D", "3D", WorkspaceViewMode.Orbit3D, 103f);
            AddViewSegmentBtn(segTrack, "ViewBtn_Walk", "Walk", WorkspaceViewMode.Walkthrough, 201f);
            AddViewSegmentBtn(segTrack, "ViewBtn_2D", "2D", WorkspaceViewMode.TopDown2D, 299f);

            // 2. Honesty Strip Pill (verbatim AR simulation label)
            var bannerPill = OISTheme.CreateBadgePill(ws, "HonestyBannerPill", "AR Foundation XR Simulation (Editor) · 0 planes",
                new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1),
                new Vector2(0, -104), new Vector2(398, 24), OISTheme.SageTint, OISTheme.SageText, 11);
            _bannerPillText = bannerPill.Label;

            // 3. Plain-English Mobile Guidance Pill
            var toastCard = OISTheme.CreateOutlinedCard(ws, "StatusToast",
                new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1),
                new Vector2(0, -134), new Vector2(398, 28), OISTheme.CardWhiteTranslucent, OISTheme.BorderWarm, 14, 1f);
            _statusToastText = OISTheme.CreateText(toastCard.Inner, "StatusText",
                "Tap + Furniture to drag items into your room.",
                11, TextAnchor.MiddleCenter, OISTheme.Charcoal);
            OISTheme.Stretch(_statusToastText.rectTransform, 10, 2, 10, 2);

            // 4. Floating Mobile Studio Camera Buttons (+ / - / Walk Step)
            RectTransform camCtrl = OISTheme.CreatePanel(ws, "StudioCamControls",
                new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0),
                new Vector2(-14, 198), new Vector2(74, 144), Color.clear);
            _studioCamControls = camCtrl.gameObject;

            OISTheme.CreateCircleButton(camCtrl, "ZoomInBtn", "+",
                new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1),
                new Vector2(0, 0), 44f, OISTheme.CardWhiteTranslucent, OISTheme.Charcoal, 22,
                () => viewController?.ZoomStep(1f));
            OISTheme.CreateCircleButton(camCtrl, "ZoomOutBtn", "-",
                new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1),
                new Vector2(0, -52), 44f, OISTheme.CardWhiteTranslucent, OISTheme.Charcoal, 22,
                () => viewController?.ZoomStep(-1f));
            Button walkBtn = OISTheme.CreatePillButton(camCtrl, "WalkStepBtn", "Step",
                new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0),
                new Vector2(0, 0), new Vector2(68, 36), OISTheme.ForestGreen, Color.white, 12, 18,
                () => viewController?.WalkStep(0.65f));
            _walkStepBtnObj = walkBtn.gameObject;
            _studioCamControls.SetActive(false);

            // 5. Contextual Selected-Item Card (anchored above bottom bar when item selected)
            var selCard = OISTheme.CreateOutlinedCard(ws, "SelectionBar",
                new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0),
                new Vector2(0, 82), new Vector2(406, 102), OISTheme.CardWhite, OISTheme.BorderWarm, 18, 1.5f);
            _selectionBar = selCard.Outer.gameObject;

            _selectionInfoText = OISTheme.CreateText(selCard.Inner, "SelectionInfo", "",
                12, TextAnchor.MiddleLeft, OISTheme.Charcoal, FontStyle.Bold);
            OISTheme.SetRect(_selectionInfoText.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1),
                new Vector2(0, -8), new Vector2(-24, 38));

            const float btnY = 12f;
            OISTheme.CreatePillButton(selCard.Inner, "RotLeft", "Rot-",
                new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 0),
                new Vector2(10, btnY), new Vector2(60, 38), OISTheme.SurfaceCream, OISTheme.Charcoal, 11, 14,
                () => selectionController?.RotateSelected(-15f));
            OISTheme.CreatePillButton(selCard.Inner, "RotRight", "Rot+",
                new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 0),
                new Vector2(74, btnY), new Vector2(60, 38), OISTheme.SurfaceCream, OISTheme.Charcoal, 11, 14,
                () => selectionController?.RotateSelected(15f));
            OISTheme.CreatePillButton(selCard.Inner, "ScaleDown", "Size-",
                new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 0),
                new Vector2(138, btnY), new Vector2(62, 38), OISTheme.SurfaceCream, OISTheme.Charcoal, 11, 14,
                () => selectionController?.AdjustScale(-0.1f));
            OISTheme.CreatePillButton(selCard.Inner, "ScaleUp", "Size+",
                new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 0),
                new Vector2(204, btnY), new Vector2(62, 38), OISTheme.SurfaceCream, OISTheme.Charcoal, 11, 14,
                () => selectionController?.AdjustScale(0.1f));
            OISTheme.CreatePillButton(selCard.Inner, "DeleteBtn", "Del",
                new Vector2(0, 0), new Vector2(0, 0), new Vector2(0, 0),
                new Vector2(270, btnY), new Vector2(58, 38), OISTheme.CoralDanger, Color.white, 11, 14,
                () => selectionController?.DeleteSelected());
            OISTheme.CreatePillButton(selCard.Inner, "DoneSelectBtn", "Done",
                new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0),
                new Vector2(-10, btnY), new Vector2(62, 38), OISTheme.ForestGreen, Color.white, 11, 14,
                () => selectionController?.Deselect());

            // 6. Minimal Bottom Mobile Action Bar (72px)
            RectTransform actionBar = OISTheme.CreatePanel(ws, "BottomActionBar",
                new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0),
                Vector2.zero, new Vector2(0, 72), OISTheme.BgIvoryTranslucent);
            OISTheme.CreatePanel(actionBar, "TopBorder",
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1),
                Vector2.zero, new Vector2(0, 1.5f), OISTheme.BorderWarm);

            OISTheme.CreatePillButton(actionBar, "OpenCatalogBtn", "+ Furniture",
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                new Vector2(14, 0), new Vector2(138, 46), OISTheme.ForestGreen, Color.white, 14, 23,
                () => OpenBottomSheet(DockTab.Catalog));

            OISTheme.CreatePillButton(actionBar, "OpenSurfacesBtn", "Surfaces",
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                new Vector2(160, 0), new Vector2(94, 46), OISTheme.SurfaceCream, OISTheme.Charcoal, 13, 23,
                () => OpenBottomSheet(DockTab.Surfaces));

            OISTheme.CreatePillButton(actionBar, "OpenAIBtn", "AI 3D",
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                new Vector2(262, 0), new Vector2(78, 46), OISTheme.SurfaceCream, OISTheme.Charcoal, 13, 23,
                () => OpenBottomSheet(DockTab.AI));

            OISTheme.CreatePillButton(actionBar, "ResetViewBtn", "Reset",
                new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(1, 0.5f),
                new Vector2(-14, 0), new Vector2(68, 46), OISTheme.SurfaceCream, OISTheme.Charcoal, 12, 23,
                () =>
                {
                    viewController?.ResetViewFraming();
                    SetStatus("Camera view reset.");
                });

            // 7. Slide-Up Half-Sheet Drawer (372px tall, hidden by default)
            var sheet = OISTheme.CreateOutlinedCard(ws, "BottomSheet",
                new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0),
                new Vector2(0, 0), new Vector2(430, 384), OISTheme.BgIvory, OISTheme.BorderWarm, 24, 1.5f);
            _bottomSheet = sheet.Outer.gameObject;

            OISTheme.CreateRoundedPanel(sheet.Inner, "HandleBar",
                new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1),
                new Vector2(0, -10), new Vector2(46, 5), OISTheme.BorderWarm, 3);

            _sheetTitleText = OISTheme.CreateText(sheet.Inner, "SheetTitle", "Hold & drag item into room",
                16, TextAnchor.MiddleLeft, OISTheme.Charcoal, FontStyle.Bold);
            OISTheme.SetRect(_sheetTitleText.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1),
                new Vector2(18, -22), new Vector2(-72, 32));

            OISTheme.CreateCircleButton(sheet.Inner, "CloseSheetBtn", "X",
                new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1),
                new Vector2(-14, -20), 34f, OISTheme.SurfaceCream, OISTheme.Charcoal, 13, CloseBottomSheet);

            BuildCatalogSheetContent(sheet.Inner);
            BuildSurfacesSheetContent(sheet.Inner);
            BuildAiSheetContent(sheet.Inner);
        }

        private void AddViewSegmentBtn(Transform track, string name, string label, WorkspaceViewMode mode, float leftX)
        {
            Button btn = OISTheme.CreatePillButton(track, name, label,
                new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f),
                new Vector2(leftX, 0), new Vector2(96, 28), Color.clear, OISTheme.Charcoal, 12, 14,
                () => _ = SwitchWorkspaceViewAsync(mode));
            _viewButtons[mode] = btn;
        }

        private void BuildCatalogSheetContent(Transform sheetInner)
        {
            RectTransform catRoot = OISTheme.CreatePanel(sheetInner, "CatalogContent",
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Color.clear);
            OISTheme.Stretch(catRoot, 14, 14, 14, 60);
            _catalogContent = catRoot.gameObject;

            // Horizontal category filter chips
            RectTransform chipScrollArea = OISTheme.CreatePanel(catRoot, "ChipScroll",
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1),
                Vector2.zero, new Vector2(0, 32), Color.clear);
            chipScrollArea.gameObject.AddComponent<RectMask2D>();
            var chipScroll = chipScrollArea.gameObject.AddComponent<ScrollRect>();
            chipScroll.horizontal = true;
            chipScroll.vertical = false;

            RectTransform chipsRow = OISTheme.CreatePanel(chipScrollArea, "CategoryChips",
                new Vector2(0, 0), new Vector2(0, 1), new Vector2(0, 0.5f),
                Vector2.zero, Vector2.zero, Color.clear);
            var chipsHlg = chipsRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            chipsHlg.spacing = 6;
            chipsHlg.childControlWidth = false;
            chipsHlg.childControlHeight = true;
            chipsHlg.childForceExpandWidth = false;
            var chipsCsf = chipsRow.gameObject.AddComponent<ContentSizeFitter>();
            chipsCsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            chipScroll.viewport = chipScrollArea;
            chipScroll.content = chipsRow;
            _categoryChipsContainer = chipsRow;

            // Vertical 2-column grid of furniture cards with 3D thumbnails
            RectTransform scrollArea = OISTheme.CreatePanel(catRoot, "CatalogScroll",
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Color.clear);
            OISTheme.Stretch(scrollArea, 0, 0, 0, 40);
            scrollArea.gameObject.AddComponent<RectMask2D>();

            var scroll = scrollArea.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;

            RectTransform gridRoot = OISTheme.CreatePanel(scrollArea, "CatalogCards",
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1),
                Vector2.zero, new Vector2(0, 0), Color.clear);
            var grid = gridRoot.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(190f, 146f);
            grid.spacing = new Vector2(12f, 12f);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;
            grid.padding = new RectOffset(2, 2, 2, 8);

            var csf = gridRoot.gameObject.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll.viewport = scrollArea;
            scroll.content = gridRoot;
            _catalogCardsContainer = gridRoot;
        }

        private void BuildSurfacesSheetContent(Transform sheetInner)
        {
            RectTransform surfRoot = OISTheme.CreatePanel(sheetInner, "SurfacesContent",
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Color.clear);
            OISTheme.Stretch(surfRoot, 16, 16, 16, 62);
            _surfacesContent = surfRoot.gameObject;

            _paintToggleButton = OISTheme.CreatePillButton(surfRoot, "WallPaintToggle", "Wall Paint Mode: OFF",
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1),
                new Vector2(0, 0), new Vector2(0, 44), OISTheme.SurfaceCream, OISTheme.Charcoal, 14, 20, OnToggleWallPaint);
            _paintToggleText = _paintToggleButton.GetComponentInChildren<Text>();

            _wallSwatchRings.Clear();
            for (int i = 0; i < WallTinter.Swatches.Length; i++)
            {
                var sw = WallTinter.Swatches[i];
                ColorUtility.TryParseHtmlString(sw.Hex, out Color col);
                string hexCopy = sw.Hex;
                string nameCopy = sw.Name;
                int idx = i;

                RectTransform slot = OISTheme.CreatePanel(surfRoot, $"WallSwatchSlot_{i}",
                    new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1),
                    new Vector2(4 + i * 64, -58), new Vector2(58, 72), Color.clear);

                RectTransform ring = OISTheme.CreatePanel(slot, "Ring",
                    new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1),
                    new Vector2(0, -2), new Vector2(48, 48), i == 1 ? OISTheme.ForestGreen : OISTheme.BorderWarm);
                ring.GetComponent<Image>().sprite = OISTheme.GetCircleSprite();
                _wallSwatchRings.Add(ring);

                OISTheme.CreateCircleButton(ring, $"Swatch_{i}", "",
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    Vector2.zero, 40f, col, Color.clear, 10, () =>
                    {
                        wallTinter?.SetActiveSwatch(hexCopy);
                        HighlightSwatchRing(_wallSwatchRings, idx);
                        if (roomViewer != null && viewController != null && viewController.CurrentMode != WorkspaceViewMode.ARScan)
                            roomViewer.SetAllWallsColor(hexCopy);
                        SetStatus($"Wall swatch: {nameCopy} ({hexCopy})");
                    });

                Text lbl = OISTheme.CreateText(slot, "Name", sw.Name.Split(' ')[0], 10, TextAnchor.MiddleCenter, OISTheme.MutedGray);
                OISTheme.SetRect(lbl.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0),
                    new Vector2(0, 0), new Vector2(0, 18));
            }

            OISTheme.CreatePillButton(surfRoot, "ApplyAllWallsBtn", "Apply Color to All 3D Walls",
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1),
                new Vector2(0, -142), new Vector2(0, 40), OISTheme.SageTint, OISTheme.ForestGreen, 13, 18, () =>
                {
                    if (wallTinter == null) return;
                    if (roomViewer != null && viewController != null && viewController.CurrentMode != WorkspaceViewMode.ARScan)
                    {
                        roomViewer.SetAllWallsColor(wallTinter.ActiveHex);
                        SetStatus($"Applied {wallTinter.ActiveHex} to all 3D room walls.");
                    }
                    else
                    {
                        SetStatus("Wall Paint ON: tap vertical AR walls, or switch to 3D.");
                    }
                });

            Text floorLbl = OISTheme.CreateText(surfRoot, "FloorFinishLabel", "Floor Finish (3D / 2D):",
                13, TextAnchor.MiddleLeft, OISTheme.Charcoal, FontStyle.Bold);
            OISTheme.SetRect(floorLbl.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1),
                new Vector2(2, -196), new Vector2(-4, 24));

            _floorSwatchRings.Clear();
            for (int i = 0; i < WallTinter.FloorSwatches.Length; i++)
            {
                var sw = WallTinter.FloorSwatches[i];
                ColorUtility.TryParseHtmlString(sw.Hex, out Color col);
                string hexCopy = sw.Hex;
                string nameCopy = sw.Name;
                int idx = i;

                RectTransform slot = OISTheme.CreatePanel(surfRoot, $"FloorSwatchSlot_{i}",
                    new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1),
                    new Vector2(6 + i * 94, -224), new Vector2(82, 74), Color.clear);

                RectTransform ring = OISTheme.CreatePanel(slot, "Ring",
                    new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1),
                    new Vector2(0, -2), new Vector2(48, 48), i == 0 ? OISTheme.ForestGreen : OISTheme.BorderWarm);
                ring.GetComponent<Image>().sprite = OISTheme.GetCircleSprite();
                _floorSwatchRings.Add(ring);

                OISTheme.CreateCircleButton(ring, $"FloorSwatch_{i}", "",
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    Vector2.zero, 40f, col, Color.clear, 10, async () =>
                    {
                        HighlightSwatchRing(_floorSwatchRings, idx);
                        if (viewController != null && viewController.CurrentMode == WorkspaceViewMode.ARScan)
                            await SwitchWorkspaceViewAsync(WorkspaceViewMode.Orbit3D);
                        roomViewer?.SetFloorColor(hexCopy);
                        SetStatus($"Floor finish: {nameCopy} ({hexCopy})");
                    });

                Text lbl = OISTheme.CreateText(slot, "Name", sw.Name.Split(' ')[0], 11, TextAnchor.MiddleCenter, OISTheme.MutedGray);
                OISTheme.SetRect(lbl.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0),
                    new Vector2(0, 0), new Vector2(0, 18));
            }
        }

        private void BuildAiSheetContent(Transform sheetInner)
        {
            RectTransform aiRoot = OISTheme.CreatePanel(sheetInner, "AIContent",
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, Color.clear);
            OISTheme.Stretch(aiRoot, 16, 16, 16, 62);
            _aiContent = aiRoot.gameObject;

            OISTheme.CreateBadgePill(aiRoot, "AIHonestyBadge", "Pre-Generated ($0 Cache)  ·  glTFast GLB",
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1),
                new Vector2(0, 0), new Vector2(260, 28), OISTheme.SageTint, OISTheme.SageText, 11);

            Text promptLabel = OISTheme.CreateText(aiRoot, "AIPromptLabel", "Describe any furniture piece to load at $0:",
                13, TextAnchor.MiddleLeft, OISTheme.Charcoal, FontStyle.Bold);
            OISTheme.SetRect(promptLabel.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 1),
                new Vector2(2, -40), new Vector2(-4, 24));

            _promptInput = OISTheme.CreateStyledInputField(aiRoot, "PromptInput",
                "Mid-century modern armchair, walnut wood frame",
                "e.g. Mid-century armchair or Potted fiddle-leaf fig",
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1),
                new Vector2(0, -70), new Vector2(0, 50));

            _generateButton = OISTheme.CreatePillButton(aiRoot, "GenerateBtn", "Generate / Load 3D Model",
                new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1),
                new Vector2(0, -134), new Vector2(0, 48), OISTheme.ForestGreen, Color.white, 15, 22, OnGenerateClicked);
            _generateButtonText = _generateButton.GetComponentInChildren<Text>();
        }

        // =====================================================================
        // CATALOG CHIPS & 3D-ICON HOLD-AND-DRAG CARDS
        // =====================================================================
        private void RebuildCategoryChips()
        {
            if (_categoryChipsContainer == null) return;
            for (int i = _categoryChipsContainer.childCount - 1; i >= 0; i--)
                Destroy(_categoryChipsContainer.GetChild(i).gameObject);

            string[] cats = { "All", "Seating", "Tables", "Storage", "Lighting", "Decor" };
            foreach (string cat in cats)
            {
                string captured = cat;
                bool active = string.Equals(_activeCategory, captured, StringComparison.OrdinalIgnoreCase);
                Button btn = OISTheme.CreatePillButton(_categoryChipsContainer, $"CatFilter_{captured}", captured,
                    Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f),
                    Vector2.zero, new Vector2(72, 28),
                    active ? OISTheme.ForestGreen : OISTheme.SurfaceCream,
                    active ? Color.white : OISTheme.Charcoal, 11, 14,
                    () =>
                    {
                        _activeCategory = captured;
                        RebuildCategoryChips();
                        RebuildCatalogCards();
                    }, active ? FontStyle.Bold : FontStyle.Normal);

                var le = btn.gameObject.AddComponent<LayoutElement>();
                le.preferredWidth = captured.Length > 6 ? 82f : 68f;
                le.preferredHeight = 28f;
            }
        }

        private void RebuildCatalogCards()
        {
            if (_catalogCardsContainer == null || catalogService == null) return;

            for (int i = _catalogCardsContainer.childCount - 1; i >= 0; i--)
                Destroy(_catalogCardsContainer.GetChild(i).gameObject);

            foreach (FurnitureDefinition def in catalogService.Items)
            {
                if (def == null) continue;
                if (!string.Equals(_activeCategory, "All", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(def.Category, _activeCategory, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                FurnitureDefinition captured = def;
                bool isActive = catalogService.ActiveItem == captured;
                Color bg = isActive ? OISTheme.SageTint : OISTheme.CardWhite;
                Color border = isActive ? OISTheme.ForestGreen : OISTheme.BorderWarm;

                var card = OISTheme.CreateOutlinedCard(_catalogCardsContainer, $"Cat_{captured.Id}",
                    Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f),
                    Vector2.zero, new Vector2(190, 146), bg, border, 16, isActive ? 2f : 1.5f);

                // 3D Preview Icon
                string iconKey = captured.Id.StartsWith("ai_", StringComparison.OrdinalIgnoreCase)
                    ? (captured.Id.Contains("plant") || captured.Id.Contains("fig") ? "potted_plant" : "armchair_modern")
                    : captured.Id;
                Texture2D iconTex = Resources.Load<Texture2D>($"Icons/{iconKey}");

                RectTransform iconFrame = OISTheme.CreateRoundedPanel(card.Inner, "IconFrame",
                    new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1),
                    new Vector2(0, -8), new Vector2(-16, 86), new Color(0.957f, 0.945f, 0.918f, 1f), 12);
                iconFrame.gameObject.AddComponent<RectMask2D>();
                AddThumbnailRawImage(iconFrame, iconTex, fitInside: true);

                Text title = OISTheme.CreateText(card.Inner, "Title", captured.DisplayName, 13, TextAnchor.MiddleLeft, OISTheme.Charcoal, FontStyle.Bold);
                OISTheme.SetRect(title.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0),
                    new Vector2(0, 24), new Vector2(-18, 20));

                int hCm = Mathf.RoundToInt(captured.RealWorldSizeMeters.y * 100f);
                string metaStr = captured.Source == ItemSource.Stock
                    ? $"{hCm} cm · Hold & drag"
                    : $"[Pre-Gen] · {hCm} cm";
                Text meta = OISTheme.CreateText(card.Inner, "Meta", metaStr, 10, TextAnchor.MiddleLeft,
                    captured.Source == ItemSource.Stock ? OISTheme.MutedGray : OISTheme.ForestGreen,
                    captured.Source == ItemSource.Stock ? FontStyle.Normal : FontStyle.Bold);
                OISTheme.SetRect(meta.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0),
                    new Vector2(0, 6), new Vector2(-18, 16));

                // Tactile Hold-and-Drag OR Quick-Tap handler
                CatalogDragCard dragComp = card.Outer.gameObject.AddComponent<CatalogDragCard>();
                dragComp.Configure(
                    captured,
                    placementController,
                    onDragStarted: d =>
                    {
                        CloseBottomSheet();
                        RebuildCatalogCards();
                    },
                    onQuickTapped: async d =>
                    {
                        CloseBottomSheet();
                        RebuildCatalogCards();
                        if (placementController != null)
                            await placementController.PlaceInFrontOfCameraAsync(d);
                    });
            }
        }

        // =====================================================================
        // WORKSPACE ACTIONS & BOTTOM SHEET MANAGEMENT
        // =====================================================================
        private async Task LaunchARWorkspaceAsync(string projectName, bool openCatalog, DockTab initialTab = DockTab.Catalog, bool openSheet = false)
        {
            SetActiveProjectTitle(projectName);
            ShowScreen(AppScreen.Workspace);
            if (viewController != null)
                await viewController.SetViewModeAsync(WorkspaceViewMode.ARScan, false);
            UpdateViewModeButtons();
            UpdateStudioCamControls();

            if (openCatalog || openSheet) OpenBottomSheet(initialTab);
            else CloseBottomSheet();

            SetStatus("Tap + Furniture to drag items into your room.");
        }

        private async Task OpenTemplateRoomAsync(string templateId, string projectName)
        {
            SetActiveProjectTitle(projectName);
            ShowScreen(AppScreen.Workspace);
            CloseBottomSheet();
            if (viewController != null)
                await viewController.OpenLayoutInStudioAsync(RoomPresets.CreateTemplateRoom(templateId), WorkspaceViewMode.Orbit3D);
            UpdateViewModeButtons();
            UpdateStudioCamControls();
            SetStatus($"Opened {projectName} — swipe to orbit, tap an item to move.");
        }

        private async Task OpenLatestSavedJsonAsync()
        {
            if (layoutExporter != null)
            {
                List<SavedProjectInfo> list = layoutExporter.ListSavedLayouts(1);
                if (list.Count > 0)
                {
                    await OpenSavedJsonAsync(list[0].FilePath, list[0].DisplayName);
                    return;
                }
            }
            await OpenTemplateRoomAsync("living_room", GetEnteredProjectName());
        }

        private async Task OpenSavedJsonAsync(string filePath, string title)
        {
            try
            {
                string json = File.ReadAllText(filePath);
                RoomLayout layout = RoomLayoutSerializer.Deserialize(json);
                SetActiveProjectTitle(title);
                ShowScreen(AppScreen.Workspace);
                CloseBottomSheet();
                if (viewController != null)
                    await viewController.OpenLayoutInStudioAsync(layout, WorkspaceViewMode.Orbit3D);
                UpdateViewModeButtons();
                UpdateStudioCamControls();
                SetStatus($"Loaded saved room: {Path.GetFileName(filePath)}");
            }
            catch (Exception ex)
            {
                Debug.LogError($"[OIS] Could not open layout {filePath}: {ex.Message}");
                SetStatus($"Failed to load layout: {ex.Message}");
            }
        }

        private async Task SwitchWorkspaceViewAsync(WorkspaceViewMode mode)
        {
            if (viewController == null) return;
            if (placementController != null) placementController.WallPaintMode = false;
            UpdatePaintToggleVisual();
            selectionController?.Deselect();

            await viewController.SetViewModeAsync(mode, syncFromARIfNeeded: mode != WorkspaceViewMode.ARScan);
            UpdateViewModeButtons();
            UpdateStudioCamControls();

            switch (mode)
            {
                case WorkspaceViewMode.ARScan:
                    SetStatus("AR Simulation — tap + Furniture to drag items onto floor.");
                    break;
                case WorkspaceViewMode.Orbit3D:
                    SetStatus("3D Orbit — drag to spin room, hold & drag items to move.");
                    break;
                case WorkspaceViewMode.Walkthrough:
                    SetStatus("Walkthrough — drag to look around, tap Step to walk.");
                    break;
                case WorkspaceViewMode.TopDown2D:
                    SetStatus("2D Top-Down Plan — drag to pan, hold items to reposition.");
                    break;
            }
        }

        private void OnViewModeChanged(WorkspaceViewMode mode)
        {
            UpdateViewModeButtons();
            UpdateStudioCamControls();
        }

        private void UpdateViewModeButtons()
        {
            WorkspaceViewMode current = viewController != null ? viewController.CurrentMode : WorkspaceViewMode.ARScan;
            foreach (var kv in _viewButtons)
            {
                if (kv.Value == null) continue;
                bool active = kv.Key == current;
                Image bg = kv.Value.GetComponent<Image>();
                Text txt = kv.Value.GetComponentInChildren<Text>();
                if (bg != null) bg.color = active ? OISTheme.ForestGreen : Color.clear;
                if (txt != null) txt.color = active ? Color.white : OISTheme.Charcoal;
            }
        }

        private void UpdateStudioCamControls()
        {
            if (_studioCamControls == null) return;
            WorkspaceViewMode mode = viewController != null ? viewController.CurrentMode : WorkspaceViewMode.ARScan;
            _studioCamControls.SetActive(mode != WorkspaceViewMode.ARScan && !_sheetOpen);
            if (_walkStepBtnObj != null)
                _walkStepBtnObj.SetActive(mode == WorkspaceViewMode.Walkthrough);
        }

        public void OpenBottomSheet(DockTab tab)
        {
            if (_sheetOpen && _currentTab == tab)
            {
                CloseBottomSheet();
                return;
            }

            _currentTab = tab;
            _sheetOpen = true;
            if (_bottomSheet != null) _bottomSheet.SetActive(true);
            if (_catalogContent != null) _catalogContent.SetActive(tab == DockTab.Catalog);
            if (_surfacesContent != null) _surfacesContent.SetActive(tab == DockTab.Surfaces);
            if (_aiContent != null) _aiContent.SetActive(tab == DockTab.AI);

            if (_sheetTitleText != null)
            {
                _sheetTitleText.text = tab == DockTab.Catalog ? "Hold & drag item into room"
                    : tab == DockTab.Surfaces ? "Wall & Floor Surfaces"
                    : "AI 3D Furniture ($0 Cache)";
            }

            UpdateStudioCamControls();
        }

        public void CloseBottomSheet()
        {
            _sheetOpen = false;
            if (_bottomSheet != null) _bottomSheet.SetActive(false);
            UpdateStudioCamControls();
        }

        private void RefreshSelection(PlacedFurniture item)
        {
            if (_selectionBar == null || _selectionInfoText == null) return;

            bool hasSelection = item != null;
            _selectionBar.SetActive(hasSelection);
            if (!hasSelection) return;

            string title = item.Definition != null ? item.Definition.DisplayName : item.name;
            string badge = item.Definition != null ? item.Definition.SourceBadgeText : "Stock";
            _selectionInfoText.text = $"{title}  [{badge}]\n{item.GetFormattedDimensionsCm()}  ·  {item.CurrentScaleFactor:0.00}×  (drag to move)";
        }

        private void OnToggleWallPaint()
        {
            if (placementController == null) return;
            placementController.WallPaintMode = !placementController.WallPaintMode;
            UpdatePaintToggleVisual();
            SetStatus(placementController.WallPaintMode
                ? "Wall Paint Mode ON — tap any wall to paint."
                : "Wall Paint Mode OFF — item drag active.");
        }

        private void UpdatePaintToggleVisual()
        {
            if (_paintToggleButton == null || _paintToggleText == null || placementController == null) return;
            bool on = placementController.WallPaintMode;
            _paintToggleText.text = on ? "Wall Paint Mode: ON" : "Wall Paint Mode: OFF";
            _paintToggleButton.GetComponent<Image>().color = on ? OISTheme.ForestGreen : OISTheme.SurfaceCream;
            _paintToggleText.color = on ? Color.white : OISTheme.Charcoal;
        }

        private async void OnGenerateClicked()
        {
            if (_generator == null || catalogService == null) return;

            _genCts?.Cancel();
            _genCts = new CancellationTokenSource();

            string prompt = _promptInput != null ? _promptInput.text : "Mid-century modern armchair";
            if (_generateButton != null) _generateButton.interactable = false;

            try
            {
                var progress = new Progress<float>(p =>
                {
                    if (_generateButtonText != null)
                        _generateButtonText.text = $"Loading {Mathf.RoundToInt(p * 100f)}%...";
                });

                GeneratedModel model = await _generator.GenerateAsync(
                    new GenerationRequest { Prompt = prompt, Textured = true, TargetHeightCm = 82 },
                    progress,
                    _genCts.Token);

                float h = model.TargetHeightCm / 100f;
                FurnitureDefinition def = catalogService.RegisterGeneratedItem(
                    model.Id,
                    model.DisplayName,
                    model.Category,
                    model.GlbPath,
                    new Vector3(h, h, h),
                    model.IsPreGenerated,
                    model.Provider);

                OpenBottomSheet(DockTab.Catalog);
                SetStatus($"Added [{def.SourceBadgeText}]: {def.DisplayName} — drag into room.");
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Debug.LogError($"[OIS] Generation error: {ex.Message}");
                SetStatus($"Generation failed: {ex.Message}");
            }
            finally
            {
                if (_generateButton != null) _generateButton.interactable = true;
                if (_generateButtonText != null) _generateButtonText.text = "Generate / Load 3D Model";
            }
        }

        private void OnExportClicked()
        {
            if (layoutExporter == null) return;
            try
            {
                string path = layoutExporter.ExportToJsonFile();
                SetStatus($"Saved ois.roomlayout/0.1 -> {Path.GetFileName(path)}");
            }
            catch (Exception ex)
            {
                SetStatus($"Export failed: {ex.Message}");
            }
        }

        private string GetEnteredProjectName()
        {
            if (_projectNameInput != null && !string.IsNullOrWhiteSpace(_projectNameInput.text))
                return _projectNameInput.text.Trim();
            return "Living Room Redesign";
        }

        private void SetActiveProjectTitle(string projectName)
        {
            _activeProjectName = string.IsNullOrWhiteSpace(projectName) ? "Untitled project" : projectName.Trim();
            if (_projectTitleText != null) _projectTitleText.text = _activeProjectName;
            if (layoutExporter != null) layoutExporter.ActiveProjectName = _activeProjectName;
        }

        private void SetStatus(string msg)
        {
            if (_statusToastText != null) _statusToastText.text = msg;
        }

        private static void HighlightSwatchRing(List<RectTransform> rings, int activeIdx)
        {
            for (int i = 0; i < rings.Count; i++)
            {
                if (rings[i] == null) continue;
                var img = rings[i].GetComponent<Image>();
                if (img != null)
                    img.color = i == activeIdx ? OISTheme.ForestGreen : OISTheme.BorderWarm;
            }
        }

        private static void AddThumbnailRawImage(RectTransform parent, Texture2D tex, bool fitInside = false)
        {
            var imgGo = new GameObject("Photo");
            imgGo.transform.SetParent(parent, false);
            var raw = imgGo.AddComponent<RawImage>();
            raw.texture = tex;
            raw.color = tex != null ? Color.white : OISTheme.SageTint;
            OISTheme.Stretch(raw.rectTransform, 0, 0, 0, 0);

            if (tex != null && tex.height > 0)
            {
                var arf = imgGo.AddComponent<AspectRatioFitter>();
                arf.aspectMode = fitInside ? AspectRatioFitter.AspectMode.FitInParent : AspectRatioFitter.AspectMode.EnvelopeParent;
                arf.aspectRatio = (float)tex.width / tex.height;
            }
        }
    }
}
