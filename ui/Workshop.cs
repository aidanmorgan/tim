using Godot;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using System.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace CuriousContraptions;

public partial class Workshop : Node3D
{
    private static readonly Color Navy = new("#293954"), Muted = new("#48556a"), Cream = new("#25344b"), Mint = new("#326537");
    /// <summary>The label the picker and the title show for the free workshop, which has no authored puzzle.</summary>
    internal const string FreeWorkshopTitle = "Free workshop";
    private ICoreServices _core = null!;
    private IBundleServices _bundle = null!;
    public IWorkshopDiagnostics Diagnostics { get; private set; } = null!;
    public MachineWorld World { get; private set; } = null!;
    private Camera3D _camera = null!;
    private CanvasLayer _canvas = null!;
    private VBoxContainer _palette = null!;
    private ScrollContainer _paletteScroll = null!;
    private Label _title = null!, _task = null!, _status = null!, _detail = null!, _state = null!, _precisionText = null!, _depthText = null!, _time = null!, _hint = null!, _slowRun = null!;
    private readonly WorkshopSpeedWatch _speed = new();
    /// <summary>The wall time of a display frame.</summary>
    internal Func<MonotonicNanoseconds> FrameClock { get; set; } = () => new(checked((long)Time.GetTicksUsec() * 1000));
    private WorkshopButton _run = null!;
    private Button _cancelButton = null!, _removeButton = null!;
    private Control _optionsPanel = null!, _objectivePanel = null!;
    private Button _hintButton = null!;
    private Vector3 _cameraPan;
    private readonly HashSet<Key> _cameraKeys = new(4);
    private VBoxContainer _optionsContents = null!, _partDockContents = null!;
    private Button _menuButton = null!, _goalButton = null!;
    private HBoxContainer _mainActions = null!;
    private OptionButton _picker = null!;
    private HSlider _precision = null!;
    private CheckButton _friction = null!;
    private MachinePart? _selected;
    private PartId? _tool;
    private bool _dragging, _dragMoved, _orbiting, _inRun;
    private WorkshopSimulationPhase _displayedWorkshopPhase;
    private WorkshopTransportState _displayedTransportState = WorkshopTransportState.Ready;
    private Vector2 _dragPressScreen;
    private const float PartDragThresholdPixels = 6;
    private Metres _depth;
    private float _azimuth, _elevation, _zoom = AngledZoom;
    private GpuBodyId _nextId = new(1);
    private IReadOnlyDictionary<PartId, PartAllowance> _inventory = new Dictionary<PartId, PartAllowance>(16);
    private readonly List<WorkshopConstruction> _undo = new(16);
    private bool _gpuPending = true;
    private bool _workshopUiRemoved;
    /// <summary>Whether the player is building, also while the last change is on its way. What the page offers follows this and not
    /// <see cref="CanEdit"/>: a button that is off for a moment loses a click without a word, and one that is on answers it (<see cref="TakesEdit"/>).</summary>
    private bool Builds => !_inRun &&
        World.WorkshopPhase is WorkshopSimulationPhase.Building or WorkshopSimulationPhase.Admitting or WorkshopSimulationPhase.Resetting;
    private bool CanEdit => Builds && World.WorkshopPhase == WorkshopSimulationPhase.Building && !_gpuPending && _finishing is null;
    /// <summary>Whether the last change is on its way: from the search for the place of a click or a release until the machine's answer.</summary>
    private bool Checks => Builds && !CanEdit;

    /// <summary>Whether what the player asks for can be done now. Where only the last change is in the way, it says so.</summary>
    private bool TakesEdit()
    {
        if (!CanEdit && Checks) Refuse("The last change is still being checked. Try again in a moment.");
        return CanEdit;
    }
    private bool CanResetAuthority => World.AuthorityFault != WorkshopRejection.IdentityExhausted;

    internal string BundleResourcePath { get; set; } = PartRegistry.BundlePath;
    private WorkshopObservation? _observation;
    internal IWorkshopObservation? Observation => _observation;
    private Func<Task<IWorkshopClient>>? _clientFactory;
    internal Func<Task<IWorkshopClient>> ClientFactory
    {
        get => _clientFactory ?? (async () => await BrowserWorkshopClient.Create(_core, _bundle, _observation ?? throw new InvalidOperationException("Observation session has not started."), Diagnostics));
        set => _clientFactory = value;
    }
    private Func<IWorkshopObservation, Task>? _startObservation;
    internal Func<IWorkshopObservation, Task> StartObservation
    {
        get => _startObservation ?? StartBrowserObservation;
        set => _startObservation = value;
    }
    private Task StartBrowserObservation(IWorkshopObservation port)
    {
        if (!OperatingSystem.IsBrowser())
            throw new PlatformNotSupportedException("Workshop observation requires a browser document.");
        return BrowserWorkshopObservation.Start(_core.Presentation, port);
    }
    private Func<string, Task>? _showStartupFailure;
    /// <summary>Tells the player why the game could not start. In a browser the page's loading screen covers the canvas, so the page
    /// must show the reason; a native window has nothing over its own labels.</summary>
    internal Func<string, Task> ShowStartupFailure
    {
        get => _showStartupFailure ?? (reason => OperatingSystem.IsBrowser() ? BrowserWorkshopStartup.Fail(reason) : Task.CompletedTask);
        set => _showStartupFailure = value;
    }
    private Func<Task>? _completeStartup;
    /// <summary>Tells the page that the game has started, so its loading screen leaves. A native window has no such screen.</summary>
    internal Func<Task> CompleteStartup
    {
        get => _completeStartup ?? (() => OperatingSystem.IsBrowser() ? BrowserWorkshopStartup.Complete() : Task.CompletedTask);
        set => _completeStartup = value;
    }
    internal Func<ICoreServices> CoreProvider { get; set; } = RuntimeProviders.Core;
    internal Task Startup { get; private set; } = Task.CompletedTask;
    internal IWorkshopSaveStore SaveStore { get; set; } = new BrowserWorkshopSaveStore();

    public override async void _Ready()
    {
        try { Startup = ReadyAsync(); await Startup; }
        catch (Exception error) { HandlerFailed(nameof(_Ready), error); }
    }
    protected void RefuseStartup(EngineProviderException error)
    {
        ProcessMode = ProcessModeEnum.Disabled;
        GD.PushError(error.ToString());
        AddChild(new Label { Text = error.Message });
    }

    private async Task ReadyAsync()
    {
        // The one boundary of a start: whatever stops it is logged in full, and the player is told the reason.
        try { await StartWorkshop(); }
        catch (EngineProviderException error)
        {
            RefuseStartup(error);
            await ShowStartupFailure(error.Message);
        }
        catch (Exception error)
        {
            // Without a machine there is nothing to process or draw.
            if (World is null) ProcessMode = ProcessModeEnum.Disabled;
            // Once diagnostics exist, StartWorkshop has recorded the failure as a fault.
            if (Diagnostics is null) GD.PushError(error.ToString());
            await ShowStartupFailure(error.Message);
        }
    }

    private async Task StartWorkshop()
    {
        var core = CoreProvider();
        var bundle = RuntimeProviders.Bundle();
        var diagnostics = core.CreateDiagnostics();
        _core = core; _bundle = bundle; Diagnostics = diagnostics;
        var unavailable = "INTERFACE UNAVAILABLE";
        try
        {
            _observation = WorkshopObservation.Begin(core, diagnostics);
            World = new MachineWorld { Core = core, Bundle = bundle, Registry = new(core.Presentation, bundle), Placement = new(core.Geometry, bundle), Name = "Machine", Diagnostics = diagnostics };
            AddChild(World);
            MakeStage();
            MakeInterface();
            InitializeUiAnimations();
            MakeGuidance();
            unavailable = "OBSERVATION UNAVAILABLE";
            await StartObservation(_observation);
            if (_workshopUiRemoved) return;
            // Story 9A.14: the catalogue is the generated element bundle alone; a missing or invalid bundle stops start-up here.
            // Story 9A.17: its declared ports are the only port source; construction validation reads them once installed.
            unavailable = "PARTS UNAVAILABLE";
            World.Registry.LoadFile(BundleResourcePath); DeclaredPorts.Install(World.Registry.Ports); DeclaredPhysics.Install(_bundle, World.Registry.Physics);
            unavailable = "PUZZLES UNAVAILABLE";
            PuzzleCatalogue.Install(core, bundle);
            var authoredChoices = PuzzleCatalogue.Playable;
            var choices = new List<PuzzleId>(authoredChoices);
            choices.Insert(Math.Min(1, choices.Count), default);
            _puzzleChoices = choices.ToArray();
            foreach (var choice in _puzzleChoices)
                _picker.AddItem(choice.IsAuthored ? PuzzleCatalogue.Presentation(choice).Title : FreeWorkshopTitle);
            PresentMode();
            _picker.Select(Array.IndexOf(_puzzleChoices, default(PuzzleId)));
            unavailable = "GPU UNAVAILABLE";
            await World.InitializeWorkshop(ClientFactory);
            if (_workshopUiRemoved) return;
            _gpuPending = false;
            unavailable = "INTERFACE UNAVAILABLE";
            SetBuildUi(); RefreshPalette(); RefreshLayers();
            // Only a built interface is a started game: until here a failure still replaces the loading screen.
            await CompleteStartup();
        }
        catch (Exception error)
        {
            // A Workshop that cannot start is a fault, not a refused edit. ReadyAsync tells the player.
            Diagnostics.Fault(FaultSite.Startup, error);
            _observation?.Retire(error.ToString());
            if (_workshopUiRemoved) return;
            // The labels do not exist yet when making the interface is what failed.
            if (_status is not null) _status.Text = error.Message;
            if (_state is not null) _state.Text = unavailable;
            throw;
        }
    }

    private void MakeStage()
    {
        var environment = new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new("#91cbed"),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new("#fff5dd"), AmbientLightEnergy = .65f,
                TonemapMode = Godot.Environment.ToneMapper.Linear
            }
        };
        AddChild(environment);
        AddChild(new DirectionalLight3D
        {
            RotationDegrees = new(-38, -28, 0), LightColor = new("#fff0d6"),
            LightEnergy = 1.3f, ShadowEnabled = true, DirectionalShadowMaxDistance = 45
        });
        AddChild(new DirectionalLight3D { RotationDegrees = new(-10, 145, 0), LightColor = new("#b7ddea"), LightEnergy = .45f });
        var stage = new Node3D { Name = "Workbench" };
        AddChild(stage);
        WorkshopArtwork.Box(stage, Workbench.Base.HalfExtent * 2, new("#b77c42"), Workbench.Base.At);
        WorkshopArtwork.Box(stage, Workbench.Deck.HalfExtent * 2, new("#ead39b"), Workbench.Deck.At);
        // A toy workbench, not a permanent drafting grid.
        foreach (var x in new[] { -8f, 8f })
            foreach (var z in new[] { -4.5f, 4.5f })
                WorkshopArtwork.Sphere(stage, .09f, new("#9c743f"), new(x, -.43f, z));
        _camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Near = .1f, Far = 100 };
        AddChild(_camera);
        UpdateCamera();
    }
    /// <summary>The window shape the views are made for (width over height). A narrower window shows as much from side to side.</summary>
    private const float ViewAspect = 1.6f;
    private void UpdateCamera()
    {
        var focus = _cameraFocus + _cameraPan;
        var window = GetViewport().GetVisibleRect().Size;
        _camera.Position = focus + new Vector3(Mathf.Sin(_azimuth) * Mathf.Cos(_elevation), Mathf.Sin(_elevation), Mathf.Cos(_azimuth) * Mathf.Cos(_elevation)) * 26;
        _camera.LookAt(focus);
        _camera.Size = _zoom * Mathf.Max(1f, ViewAspect * window.Y / window.X);
        _camera.HOffset = -_cameraAside * _zoom;
    }
    private static StyleBoxFlat Style(Color color, Color border = default)
    {
        var style = new StyleBoxFlat
        {
            BgColor = color, BorderColor = border,
            ContentMarginLeft = 16, ContentMarginRight = 16, ContentMarginTop = 12, ContentMarginBottom = 12
        };
        style.SetCornerRadiusAll(10);
        style.BorderColor = border.A > 0 ? border : new("#867961");
        style.SetBorderWidthAll(1);
        style.ShadowColor = new("#3e342a55");
        style.ShadowSize = 0;
        style.ShadowOffset = new(2, 3);
        return style;
    }
    private static Label Text(string text, int size = 16, Color? color = null)
    {
        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color ?? Cream);
        return label;
    }
    private static WorkshopButton Button(string text, Action? action, bool accent = false, Texture2D? icon = null)
    {
        var button = new WorkshopButton { Text = text, CustomMinimumSize = new(40, 40), MouseDefaultCursorShape = Control.CursorShape.PointingHand };
        button.AddThemeFontSizeOverride("font_size", 15);
        button.AddThemeColorOverride("font_color", Navy);
        button.AddThemeColorOverride("font_hover_color", Navy);
        button.AddThemeColorOverride("font_pressed_color", Navy);
        button.AddThemeStyleboxOverride("normal", Style(accent ? new("#f7cb52") : new("#ffffff00")));
        button.AddThemeStyleboxOverride("hover", Style(accent ? new("#ffe38a") : new("#fff4d8")));
        button.AddThemeStyleboxOverride("pressed", Style(accent ? new("#dbae38") : new("#cbbd9b")));
        foreach (var state in new[] { "normal", "hover", "pressed" })
        {
            var style = (StyleBoxFlat)button.GetThemeStylebox(state);
            style.ContentMarginLeft = style.ContentMarginRight = 10;
            style.SetBorderWidthAll(0);
        }
        if (icon == null) WorkshopIcons.Apply(button, text);
        else
        {
            button.SetMeta("action_label", text);
            button.Text = "";
            button.Icon = icon;
            button.ExpandIcon = false;
            button.TooltipText = "";
            button.AddThemeConstantOverride("icon_max_width", 20);
        }
        if (action is not null) button.Pressed += action;
        return button;
    }
    private VBoxContainer Panel(Vector2 at, Vector2 size)
    {
        var panel = new PanelContainer { Position = at, Size = size };
        panel.AddThemeStyleboxOverride("panel", Style(new("#fff8e9eb"), new("#c5bca8")));
        _canvas.AddChild(panel);
        var contents = new VBoxContainer();
        contents.AddThemeConstantOverride("separation", 10);
        panel.AddChild(contents);
        return contents;
    }
    private static Label Paragraph(string text, int size, Color color, Vector2 minimum)
    {
        var label = Text(text, size, color);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = minimum;
        return label;
    }
    private void MakeInterface()
    {
        _canvas = new CanvasLayer();
        AddChild(_canvas);
        var heading = Text("CURIOUS CONTRAPTIONS", 18);
        heading.Position = new(28, 23);
        _canvas.AddChild(heading);
        // Pointer-only: a focused picker would consume Space (ui_accept) before the Run/Reset shortcut reaches _UnhandledInput.
        _picker = new OptionButton { Name = WorkshopUiControlBoundary.NodeName(WorkshopUiControl.LevelPicker),
            Position = new(470, 24), Size = new(350, 42), FocusMode = Control.FocusModeEnum.None };
        _picker.AddThemeFontSizeOverride("font_size", 16);
        _picker.AddThemeColorOverride("font_color", Navy);
        _picker.AddThemeColorOverride("font_hover_color", Navy);
        _picker.AddThemeStyleboxOverride("normal", Style(new("#eee5cc")));
        _picker.ItemSelected += index => SelectModeFromPicker((int)index);
        _canvas.AddChild(_picker);
        _state = Text("BUILD MODE", 13, Mint);
        _state.Name = "WorkshopState";
        _state.Position = new(1050, 36);
        _state.Visible = false;
        _canvas.AddChild(_state);
        _menuButton = Button("Menu", () =>
        {
            _optionsPanel.Visible = !_optionsPanel.Visible;
            _objectivePanel.Visible = false;
        });
        _menuButton.Name = WorkshopUiControlBoundary.NodeName(WorkshopUiControl.Menu);
        _menuButton.Size = new(44, 44);
        _canvas.AddChild(_menuButton);
        var left = Panel(new(24, 94), new(PartsPanelWidth, 0));
        _partDockContents = left;
        left.AddChild(Text("PARTS", 11, Muted));
        _paletteScroll = new SwipeList { Name = "PartsScroll" };
        left.AddChild(_paletteScroll);
        _palette = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _palette.AddThemeConstantOverride("separation", 7);
        _paletteScroll.AddChild(_palette);
        _detail = Paragraph("Choose a part, then click the workbench.", 14, Muted, new(180, 0));
        left.AddChild(_detail);
        _connectionChoices = new VBoxContainer { Name = "ConnectionChoices" }; left.AddChild(_connectionChoices);
        _cancelButton = Button("Cancel / deselect", CancelTool);
        _cancelButton.Visible = false;
        left.AddChild(_cancelButton);
        var objective = Panel(new(1150, 94), new(266, 0));
        _objectivePanel = objective.GetParent<Control>();
        _objectivePanel.Name = "PuzzleInfo";
        _title = Paragraph("", 16, Navy, new(230, 0));
        objective.AddChild(_title);
        _goalButton = Button("Goal", () =>
        {
            _objectivePanel.Visible = !_objectivePanel.Visible;
            _task.Visible = _hintButton.Visible = _objectivePanel.Visible;
            _optionsPanel.Visible = false;
            if (!_objectivePanel.Visible) HideHint();
            _objectivePanel.Size = new(266, 0);
        });
        _goalButton.Name = WorkshopUiControlBoundary.NodeName(WorkshopUiControl.Goal);
        _goalButton.Size = new(44, 44);
        _canvas.AddChild(_goalButton);
        _task = Paragraph("", 14, Muted, new(230, 0));
        _task.Name = "PuzzleIntroduction";
        objective.AddChild(_task);
        _hintButton = Button("Show hint", ShowHint);
        _hintButton.Name = WorkshopUiControlBoundary.NodeName(WorkshopUiControl.ShowHint);
        objective.AddChild(_hintButton);
        _hint = Paragraph("", 14, Mint, new(230, 0));
        _hint.Name = WorkshopUiControlBoundary.NodeName(WorkshopUiControl.Hint);
        _hint.Visible = false;
        objective.AddChild(_hint);
        _objectivePanel.Visible = false;

        _mainActions = new HBoxContainer();
        _mainActions.AddThemeConstantOverride("separation", 8);
        _canvas.AddChild(_mainActions);
        _run = Button("▶  Run machine", ToggleRun, true);
        _run.Name = WorkshopUiControlBoundary.NodeName(WorkshopUiControl.Run);
        _run.CustomMinimumSize = new(56, 48);
        _mainActions.AddChild(_run);
        _mainActions.AddChild(Button("↺ Undo", Undo));
        _time = Text("00.00 s", 13, Muted);
        _mainActions.AddChild(_time);
        _status = Paragraph("Choose a part to get started.", 12, Muted, new(480, 28));
        _status.Name = "WorkshopStatus";
        _status.HorizontalAlignment = HorizontalAlignment.Center;
        _status.MouseFilter = Control.MouseFilterEnum.Ignore;
        _canvas.AddChild(_status);
        _slowRun = Paragraph("Running slowly: this device needs more time for this machine.", 12, Muted, Vector2.Zero);
        _slowRun.Name = "WorkshopSlowRun";
        _slowRun.HorizontalAlignment = HorizontalAlignment.Center;
        _slowRun.MouseFilter = Control.MouseFilterEnum.Ignore;
        _slowRun.Visible = false;
        _canvas.AddChild(_slowRun);
        _success = Text("SOLVED!", 26, Mint); _success.Name = WorkshopUiControlBoundary.NodeName(WorkshopUiControl.Solved);
        _canvas.AddChild(_success);
        // Secondary actions live in one scrollable menu, closed by default.
        var options = Panel(new(1020, 90), new(396, 680));
        _optionsPanel = options.GetParent<Control>();
        _optionsPanel.Name = "WorkshopMenu";
        var optionsScroll = new SwipeList { Name = "MenuScroll", CustomMinimumSize = new(360, 650) };
        options.AddChild(optionsScroll);
        _optionsContents = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _optionsContents.AddThemeConstantOverride("separation", 10);
        optionsScroll.AddChild(_optionsContents);
        _optionsContents.AddChild(Text("WORKSHOP", 16));
        var files = new HBoxContainer();
        files.AddChild(Button("Save", Save));
        files.AddChild(Button("Load", LoadSave));
        _reset = Button("↶ Reset", ResetRun);
        files.AddChild(_reset);
        _optionsContents.AddChild(files);
        AddPlaybackControls(_optionsContents);
        AddAtmosphereControl(_optionsContents);
        _optionsContents.AddChild(Text("Difficulty", 14));
        _precisionText = Text("Balanced");
        _optionsContents.AddChild(_precisionText);
        _precision = new HSlider { MinValue = 0, MaxValue = 100, Value = 45 };
        _precision.ValueChanged += ChangePrecision;
        _optionsContents.AddChild(_precision);
        _optionsContents.AddChild(Text("Forgiving                         Precise", 12, Muted));
        _friction = new CheckButton { Text = "More surface friction" };
        _friction.AddThemeColorOverride("font_color", Navy);
        _friction.Toggled += _ => _status.Text = "Each part keeps the friction its declared material gives it.";
        _optionsContents.AddChild(_friction);
        _depthText = Text("", 13, Muted);
        _depthText.Visible = false;
        _optionsContents.AddChild(_depthText);
        _optionsPanel.Visible = false;
        var refusal = Panel(Vector2.Zero, Vector2.Zero);
        _refusalNotice = refusal.GetParent<PanelContainer>();
        _refusalNotice.Name = "Refusal";
        _refusalNotice.MouseFilter = refusal.MouseFilter = Control.MouseFilterEnum.Ignore; // It never takes the click meant for the bench.
        _refusalNotice.Visible = false;
        _refusalText = Paragraph("", 14, Navy, new(RefusalWidth, 0));
        refusal.AddChild(_refusalText);
        GetViewport().SizeChanged += ResizeInterface;
        ResizeInterface();
    }
    private void ResizeInterface()
    {
        var size = GetViewport().GetVisibleRect().Size;
        var factor = Mathf.Min(size.X / 1440, size.Y / 900);
        _canvas.Transform = new Transform2D(0, Vector2.One * factor, 0, Vector2.Zero);
        var layout = size / factor;
        _picker.Position = new(layout.X / 2 - 175, 24);
        _success.Position = new(_picker.Position.X + _picker.Size.X + 30, 30);
        _menuButton.Position = new(layout.X - 68, 24);
        _goalButton.Position = new(layout.X - 122, 24);
        _optionsPanel.Position = new(layout.X - 420, 94);
        _objectivePanel.Position = new(layout.X - 290, 94);
        _mainActions.Position = new(layout.X / 2 - 60, layout.Y - 88);
        _status.Position = new(layout.X / 2 - 240, layout.Y - 32);
        // On a small screen the whole interface shrinks; this line keeps the size of its letters there. A larger font draws them sharp,
        // where a larger scale would only enlarge the picture of small ones.
        var shrunk = Mathf.Max(1, DisplayServer.ScreenGetScale() / (factor * GetViewport().GetStretchTransform().Scale.X));
        _slowRun.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(12 * shrunk));
        ResizePartsToolbox();
        UpdateCamera();
        PlaceSlowRun();
    }

    /// <summary>The line stands centred above Run, no wider than the parts list leaves room for. Where that is too narrow for one line
    /// it breaks into more and grows upwards.</summary>
    private void PlaceSlowRun()
    {
        var layout = GetViewport().GetVisibleRect().Size / _canvas.Transform.Scale;
        var list = _partDockContents.GetParent<PanelContainer>();
        var half = layout.X / 2 - list.Position.X - list.Size.X - 16;
        _slowRun.Size = new(2 * half, 0);
        _slowRun.Position = new(layout.X / 2 - half, layout.Y - 96 - _slowRun.Size.Y);
    }

    private const float RefusalWidth = 240;
    private PanelContainer _refusalNotice = null!;
    private Label _refusalText = null!;

    /// <summary>Says why an edit was not made: on the status line, and beside the pointer, where the player is looking. The next press
    /// or key puts the words beside the pointer away.</summary>
    private void Refuse(string reason)
    {
        _status.Text = _refusalText.Text = reason;
        var scale = _canvas.Transform.Scale.X;
        var room = GetViewport().GetVisibleRect().Size / scale - new Vector2(RefusalWidth + 40, 120);
        _refusalNotice.Size = Vector2.Zero;
        _refusalNotice.Position = (GetViewport().GetMousePosition() / scale + new Vector2(18, 18)).Clamp(Vector2.Zero, room);
        _refusalNotice.Visible = true;
    }

    /// <summary>The parts panel's one width: it covers this much of the bench and no more, whatever settings it shows.</summary>
    private const float PartsPanelWidth = 220;
    private void ResizePartsToolbox()
    {
        if (_paletteScroll == null || _partDockContents == null) return;
        var panel = _partDockContents.GetParent<PanelContainer>();
        var layoutHeight = GetViewport().GetVisibleRect().Size.Y / _canvas.Transform.Scale.Y;
        var children = _partDockContents.GetChildren().OfType<Control>().Where(c => c.Visible).ToArray();
        var chromeHeight = panel.GetThemeStylebox("panel").GetMinimumSize().Y +
            children.Where(c => c != _paletteScroll).Sum(c => c.GetCombinedMinimumSize().Y) +
            Mathf.Max(0, children.Length - 1) * _partDockContents.GetThemeConstant("separation");
        var available = Mathf.Max(40, layoutHeight - panel.Position.Y - 24 - chromeHeight);
        var height = Mathf.Clamp(_palette.GetCombinedMinimumSize().Y, 40, available);
        _paletteScroll.CustomMinimumSize = new(180, height);
        // Containers grow automatically but do not otherwise shrink after changing
        // from a full inventory to a small puzzle or hiding contextual controls.
        var targetHeight = height + chromeHeight;
        if (Mathf.Abs(panel.Size.Y - targetHeight) > .1f || panel.Size.X != PartsPanelWidth)
            panel.Size = new(PartsPanelWidth, targetHeight);
    }

    private void RefreshPalette()
    {
        RefreshAtmosphere();
        foreach (var child in _palette.GetChildren()) { _palette.RemoveChild(child); child.QueueFree(); }
        foreach (var group in _inventory.Keys.GroupBy(key => World.Registry.Definitions[key].Category).OrderBy(group => group.Key))
        {
            _palette.AddChild(Text(group.Key.ToString(), 13, Muted));
            foreach (var key in group)
            {
                var definition = World.Registry.Definitions[key];
                var remaining = Remaining(key);
                var countText = remaining.Kind == PartAllowanceKind.Unlimited ? "∞" : remaining.Count.ToString(CultureInfo.CurrentCulture);
                var button = Button(definition.Title + "  × " + countText, () => ChooseTool(key));
                button.Disabled = remaining.Exhausted || !Builds;
                button.TooltipText = ""; // Description already appears in the drawer when chosen.
                button.Icon = WorkshopIcons.Element(definition.IconPath);
                button.SetMeta("part_kind", definition.Id);
                button.CustomMinimumSize = new(180, 40);
                button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                button.IconAlignment = HorizontalAlignment.Left;
                // The single button owns the whole row. Decorative labels ignore
                // mouse input so the name/count activate the same placement preview.
                var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
                button.AddChild(row);
                row.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
                row.OffsetLeft = 40;
                row.OffsetRight = -6;
                var name = Text(definition.Title, 14, button.Disabled ? Muted : Navy);
                name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                name.ClipText = true;
                name.MouseFilter = Control.MouseFilterEnum.Ignore;
                row.AddChild(name);
                var countLabel = Text(countText, 14, Muted);
                countLabel.MouseFilter = Control.MouseFilterEnum.Ignore;
                row.AddChild(countLabel);
                _palette.AddChild(button);
            }
        }
    }
    private PartAllowance Remaining(PartId id) => _inventory.GetValueOrDefault(id, PartAllowance.None)
        .Less(World.Parts.Count(p => !p.Locked && p.Definition.PartId == id));
    private void ChooseTool(PartId id)
    {
        if (!TakesEdit()) return;
        CancelPosePreview();
        ClearPreview();
        _previewOrientation = CanonicalRotation.Identity;
        _placementRise = default;
        _previewScreen = null;
        _tool = id;
        Select(null);
        _detail.Text = World.Registry.Definitions[id].Title;
        CreatePreview(id);
        _status.Text = "Click to place. Escape cancels.";
    }
    private void Select(MachinePart? part)
    {
        EndGizmo(false);
        if (GodotObject.IsInstanceValid(_selected)) _selected!.SetSelected(false);
        _selected = part;
        if (part is null) _linkSource = null;
        RefreshConnectionChoices();
        if (part == null) { _detail.Text = ""; return; }
        part.SetSelected(true);
        if (!_inRun) SetLayer(part.Position.Z);
        _detail.Text = part.Definition.Title + (part.Locked ? " · fixed" : "");
    }
    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey panKey)
        {
            var code = panKey.PhysicalKeycode != Key.None ? panKey.PhysicalKeycode : panKey.Keycode;
            if (code is Key.W or Key.A or Key.S or Key.D or Key.Q or Key.E)
            {
                if (panKey.Pressed && !panKey.CtrlPressed && !panKey.MetaPressed && !panKey.AltPressed &&
                    GetViewport().GuiGetFocusOwner() is not (LineEdit or TextEdit))
                    _cameraKeys.Add(code);
                else _cameraKeys.Remove(code);
                return;
            }
        }
        if (!AllowsBenchInput(@event)) return;
        if (@event is InputEventMouseButton mouse)
            HandleMouseButton(mouse);
        else if (@event is InputEventMouseMotion motion)
            HandleMouseMotion(motion);
        else if (@event is InputEventKey { Pressed: true, Echo: false } key)
            HandleShortcut(key);
    }
    private void HandleMouseButton(InputEventMouseButton mouse)
    {
        if (mouse.ButtonIndex == MouseButton.Right) { _orbiting = mouse.Pressed; if (_orbiting) { _buildView = false; RefreshLayerAppearance(); } }
        if (mouse.Pressed && mouse.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            if (mouse.Position.X < 260 || mouse.Position.X > 1000) return;
            _zoom = Mathf.Clamp(_zoom + (mouse.ButtonIndex == MouseButton.WheelUp ? -.6f : .6f), 8, 22);
            UpdateCamera();
        }
        if (mouse.ButtonIndex == MouseButton.Left)
        {
            if (!mouse.Pressed) _dragging = _lifting = false;
            else if (CanEdit) Click(mouse.Position);
            else if (Checks && (_tool is not null || Pick(mouse.Position) is not null)) TakesEdit();
            else if (_inRun) Select(Pick(mouse.Position));
        }
    }

    private void HandleMouseMotion(InputEventMouseMotion motion)
    {
        if (_lifting) return; // Lift motion is handled globally, including over UI.
        if (_orbiting)
        {
            _azimuth -= motion.Relative.X * .006f;
            _elevation = Mathf.Clamp(_elevation + motion.Relative.Y * .004f, .2f, 1.2f);
            UpdateCamera();
        }
        else if (_dragging && _selected is { Locked: false } && CanEdit)
        {
            var atPress = motion.Position.DistanceTo(_dragPressScreen) < PartDragThresholdPixels;
            if (atPress && !_dragMoved) return;
            _dragMoved = true;
            // Back where it was pressed, the part is back where it stood.
            if (atPress)
            {
                StopSearch();
                _selected.Transform = _pointerStart;
                RefreshLayerAppearance();
                return;
            }
            DragSelected(_selected, motion.Position);
            RefreshLayerAppearance();
        }
    }

    private static bool IsUndoShortcut(InputEventKey key) => key.Keycode == Key.Z && (key.CtrlPressed || key.MetaPressed);

    private bool AllowsBenchInput(InputEvent input) => _rotationGizmo is not { Dragging: true } ||
        input is InputEventKey key && (IsUndoShortcut(key) || key.Keycode is Key.Delete or Key.Backspace or Key.Pageup or Key.Pagedown);

    private void HandleShortcut(InputEventKey key)
    {
        if (key.Keycode == Key.Space) ToggleRun();
        else if (key.Keycode == Key.Escape) { _optionsPanel.Visible = false; CancelTool(); }
        else if (IsUndoShortcut(key)) Undo();
        else if (key.Keycode is Key.Delete or Key.Backspace) DeleteSelected();
        else if (key.Keycode is Key.Pageup or Key.Pagedown) ChangeDepth(key.Keycode == Key.Pageup ? .5f : -.5f);
    }

    /// <summary>The point under the pointer on the front view's upright plane at one depth.</summary>
    private Vector3? WorkPoint(Vector2 screen, float z) =>
        new Plane(Vector3.Back, z).IntersectsRay(_camera.ProjectRayOrigin(screen), _camera.ProjectRayNormal(screen));
    private MachinePart? Pick(Vector2 screen)
    {
        MachinePart? closest = null;
        var best = 65f;
        foreach (var part in World.Parts)
        {
            if (!part.Visible) continue;
            if (_buildView && Mathf.Abs(part.Position.Z - (float)_depth.Value) > .26f) continue;
            var distance = _camera.UnprojectPosition(part.Position).DistanceTo(screen);
            if (distance >= best) continue;
            best = distance;
            closest = part;
        }
        return closest;
    }
    private async void Click(Vector2 screen)
    {
        try { await ClickAsync(screen); }
        catch (Exception error) { HandlerFailed(nameof(Click), error); }
    }
    private async Task ClickAsync(Vector2 screen)
    {
        if (_linkSource is not null) { ChooseConnectionTarget(Pick(screen)); return; }
        if (_tool is null && _rotationGizmo.Begin(_camera, screen, _selected is { } held ? Lowest(held) : 0f))
        {
            _dragging = _lifting = _orbiting = false;
            _status.Text = _rotationGizmo.ResizeMode ? "Drag a square to stretch. Shift snaps; Escape cancels." : _rotationGizmo.MoveMode ? "Drag an arrow. Shift aligns to 0.1; Escape cancels." : "Drag to rotate. Shift snaps; Escape cancels.";
            return;
        }
        if (_tool is { } tool)
        {
            if (Remaining(tool).Exhausted) { Refuse("There are no more of these parts to place."); return; }
            var composed = await ClickedPlace(tool, screen);
            await PlaceAsync(tool, composed, _preview?.Dimensions);
        }
        else
        {
            Select(Pick(screen));
            if (_selected is { Locked: false })
            {
                _dragging = true;
                _dragMoved = false;
                _dragPressScreen = screen;
                StopSearch();
                GrabSelected(_selected, screen);
                _depth = new(_selected.Position.Z);
                ChangeDepth(0);
            }
        }
    }
    internal async Task PlaceAsync(PartId chosen, ComposedPlacement composed, Vector3? dimensions = null)
    {
        if (!CanEdit || Remaining(chosen).Exhausted) return;
        if (_nextId.Value == ulong.MaxValue) { _status.Text = "Part identity is exhausted."; return; }
        // Use the same composed pose and refusal as the preview.
        if (composed.Refusal != PlacementRefusal.None)
        {
            Refuse(WorkshopBenchPlacement.RefusalMessage(composed.Refusal));
            return;
        }
        var placedId = _nextId;
        var previous = World.Construction;
        WorkshopConstruction placement;
        try { placement = WorkshopBenchPlacement.Propose(World, chosen, placedId, composed.Position, composed.Rotation, dimensions); }
        catch (WorkshopEditRejectedException error)
        {
            Refuse($"Placement rejected: {WorkshopUiFailure.Report(error, Diagnostics)}");
            return;
        }
        if (!await SubmitUndoableConstruction(previous, placement)) return;
        // The worker admitted the part: its identity is consumed before any presentation step can fail.
        _nextId = new(placedId.Value + 1);
        try
        {
            var part = World.Parts.Single(p => p.AuthoredId == placedId);
            Select(part);
            _tool = null;
            ClearPreview();
            RefreshPalette();
            RefreshLayers();
            _dragging = false;
            _status.Text = "Drag to slide. Choose arrows to move or rings to rotate.";
        }
        catch (Exception error)
        {
            // Logged with its context, never rethrown: an exception escaping an async void handler terminates the browser
            // .NET runtime. The admitted part stays admitted and the Workshop leaves placement mode for the next placement.
            GD.PushError($"Bench placement of '{chosen}' as body {placedId.Value} was admitted, but presenting it failed: {error}");
            _tool = null;
            _dragging = false;
            try { ClearPreview(); RefreshPalette(); RefreshLayers(); }
            catch (Exception recovery) { GD.PushError($"Leaving placement mode after body {placedId.Value} failed to present also failed: {recovery}"); }
            _status.Text = "The part was placed, but it could not be shown. Choose a part to continue.";
        }
    }
    private void Rotate(Vector3 angles)
    {
        if (!TakesEdit()) return;
        if (_tool is not null)
        {
            if (_preview != null)
            {
                // Rotate the chosen orientation, never a snapped preview pose.
                _preview.Quaternion = PreviewRotation();
                ApplyRotation(_preview, angles);
                _previewOrientation = CaptureEditorRotation(_preview.Quaternion);
            }
            return;
        }
        if (_selected is not { Locked: false } part) { Refuse("Choose a part to place, or select a movable part first."); return; }
        CancelPosePreview();
        var start = part.Quaternion;
        ApplyRotation(part, angles);
        if (part.Quaternion != start) CommitSelected(() => part.Quaternion = start);

    }
    // Compose rotations around fixed workbench axes, not Euler components.
    // This keeps every axis usable even after a part has been tipped through 90°.
    private static void ApplyRotation(MachinePart part, Vector3 angles)
    {
        var rotation = new Quaternion(Vector3.Right, Mathf.DegToRad(angles.X)) *
                       new Quaternion(Vector3.Up, Mathf.DegToRad(angles.Y)) *
                       new Quaternion(Vector3.Back, Mathf.DegToRad(angles.Z));
        part.Quaternion = (rotation * part.Quaternion).Normalized();
    }

    private void ChangeDepth(float amount)
    {
        if (!TakesEdit()) return;
        if (amount != 0) CancelPosePreview();
        _depth = new(Mathf.Clamp(_depth.Value + amount, -4f, 4f));
        if (_selected is { Locked: false } part && amount != 0)
            CommitSelectedPosition(part, new(part.Position.X, part.Position.Y, (float)_depth.Value));
        SetLayer((float)_depth.Value);
    }
    private async void DeleteSelected()
    {
        try { await DeleteSelectedAsync(); }
        catch (Exception error) { HandlerFailed(nameof(DeleteSelected), error); }
    }
    private async Task DeleteSelectedAsync()
    {
        if (!TakesEdit() || _selected is not { Locked: false }) return;
        var id = _selected.AuthoredId;
        var previous = World.Construction;
        CancelPosePreview();
        Select(null);
        await SubmitUndoableConstruction(previous, previous.WithoutInstance(id));
    }

    private void PushUndo(WorkshopConstruction construction)
    {
        _undo.Add(construction);
        if (_undo.Count > 40) _undo.RemoveAt(0);
    }
    private async void Undo()
    {
        try { await UndoAsync(); }
        catch (Exception error) { HandlerFailed(nameof(Undo), error); }
    }
    internal async Task UndoAsync()
    {
        if (!TakesEdit()) return;
        CancelPosePreview();
        if (_undo.Count == 0) return;
        Select(null);
        var accepted = await SubmitConstruction(_undo[^1]);
        if (_workshopUiRemoved) return;
        if (accepted) _undo.RemoveAt(_undo.Count - 1);
        RefreshPalette();  RefreshLayers();
    }



    private async void ToggleRun()
    {
        try { await ToggleRunAsync(); }
        catch (Exception error) { HandlerFailed(nameof(ToggleRun), error); }
    }
    private async Task ToggleRunAsync()
    {
        if (IsMachineShown) { await ResetRunAsync(); return; }
        if (!TakesEdit()) return;
        CancelTool();
        await WishAsync(new(WorkshopCommandKind.Run));
    }
    private async Task SendRunAsync()
    {
        _gpuPending = _inRun = true; _state.Text = "STARTING"; RefreshPalette(); RefreshLayers();
        WorkshopIcons.Apply(_run, "■  Back to building");
        try
        {
            var result = await World.RunWorkshop();
            if (_workshopUiRemoved) return;
            if (result.Result.Outcome != WorkshopCommandOutcome.Applied) { _runWishes.Close(); _refusal = $"Run rejected: {result.Result.Reason}"; return; }
            if (!result.Applicable) return;
            _state.Text = "MACHINE RUNNING";
            _precision.Editable = false; _friction.Disabled = true;
            _status.Text = "Reset restores the starting arrangement.";
        }
        catch (Exception error) { var failure = WorkshopUiFailure.Report(error, Diagnostics); if (!_workshopUiRemoved) _status.Text = failure; }
        finally { if (!_workshopUiRemoved) { _gpuPending = false; ReconcileCommittedUi(); RefreshPalette(); RefreshLayers(); RefreshLayerAppearance(); } }
    }

    private bool _cancelPending;
    private WorkshopButton _reset = null!;

    private async void ResetRun()
    {
        try { await ResetRunAsync(); }
        catch (Exception error) { HandlerFailed(nameof(ResetRun), error); }
    }
    /// <summary>Asks for a Reset, and asks the worker to cancel the command before it when that is overdue. The worker cancels only an edit
    /// or a Reset that it still prepares; any other command, a Run too, is finished. The Reset follows either way.</summary>
    private async Task ResetRunAsync()
    {
        if (!CanResetAuthority) return;
        if (_finishing is not null) CancelTool();
        var overdue = (_gpuPending || _runWishes.Sending is not null) && World.TransportState == WorkshopTransportState.TimedOut;
        if (!overdue && !TakesReset && !TakesEdit()) return;
        var reset = WishAsync(new(WorkshopCommandKind.Reset));
        if (overdue) await CancelOverdueAsync();
        await reset;
    }
    private async Task CancelOverdueAsync()
    {
        if (_cancelPending) return;
        _cancelPending = true;
        try
        {
            var cancelled = await World.CancelPendingWorkshop();
            if (!_workshopUiRemoved && cancelled.Applicable) _status.Text = $"Cancel outcome: {cancelled.Result.Outcome}. The original request remains tracked.";
        }
        catch (Exception error) { var failure = WorkshopUiFailure.Report(error, Diagnostics); if (!_workshopUiRemoved) _status.Text = failure; }
        finally { _cancelPending = false; }
    }
    private async Task SendResetAsync()
    {
        _gpuPending = true; RefreshPalette(); RefreshLayers();
        try
        {
            var result = await World.ResetWorkshop();
            if (_workshopUiRemoved) return;
            if (result.Result.Outcome != WorkshopCommandOutcome.Applied) { _refusal = $"Reset rejected: {result.Result.Reason}"; return; }
            _runWishes.Close();
            if (!result.Applicable) return;
            ResetUiAnimations(); _inRun = false; SetBuildUi();
        }
        catch (Exception error) { var failure = WorkshopUiFailure.Report(error, Diagnostics); if (!_workshopUiRemoved) _status.Text = failure; }
        finally { if (!_workshopUiRemoved) { _gpuPending = false; ReconcileCommittedUi(); RefreshPalette(); RefreshLayers(); RefreshLayerAppearance();  } }
    }

    private static bool IsRuntimePhase(WorkshopSimulationPhase phase) =>
        phase is WorkshopSimulationPhase.Running or WorkshopSimulationPhase.Paused or WorkshopSimulationPhase.Completed or WorkshopSimulationPhase.Faulted;

    private void ReconcileCommittedUi()
    {
        var phase = World.WorkshopPhase;
        if (phase is not (WorkshopSimulationPhase.Building or WorkshopSimulationPhase.Running or WorkshopSimulationPhase.Paused or
            WorkshopSimulationPhase.Completed or WorkshopSimulationPhase.Faulted)) return;
        _displayedWorkshopPhase = phase;
        _inRun = IsRuntimePhase(phase);
        if (phase == WorkshopSimulationPhase.Building)
        {
            // Committed state owns goal visibility even when its Reset ACK is no longer applicable.
            // Do not reset autonomous hints during ordinary Building reconciliation.
            ClearGoalFeedback(); SetBuildUi(); return;
        }
        if (!_inRun) return;
        WorkshopIcons.Apply(_run, "■  Back to building");
        RefreshRecoveryControls();
        _precision.Editable = false; _friction.Disabled = true;
        _state.Text = phase switch
        {
            WorkshopSimulationPhase.Paused => "MACHINE PAUSED",
            WorkshopSimulationPhase.Completed => "TIME TO TINKER",
            WorkshopSimulationPhase.Faulted => "SIMULATION STOPPED",
            _ => "MACHINE RUNNING"
        };
        _status.Text = phase switch
        {
            WorkshopSimulationPhase.Paused => "Paused. Step advances one tick; Resume continues from here.",
            WorkshopSimulationPhase.Completed => $"{World.Construction.Settings.RunLength.Seconds:0.##} s elapsed. Reset to build again.",
            WorkshopSimulationPhase.Faulted => World.WorkshopFault ?? "The machine stopped because of a fault in the game. Reset to try again.",
            _ => "Reset restores the starting arrangement."
        };
    }

    private void SetBuildUi()
    {
        WorkshopIcons.Apply(_run, "▶  Run machine");
        RefreshRecoveryControls();
        _state.Text = _gpuPending ? "GPU PENDING" : "BUILD MODE";
        _precision.Editable = !_gpuPending;
        _friction.Disabled = true;
        _status.Text = "Choose a part. Arrows move; rings rotate.";
    }
    public override void _PhysicsProcess(double delta) => RefreshPhysicsObservation();

    private void RefreshPhysicsObservation()
    {
        ShowMachineControls();
        var transport = World.TransportState;
        var transportChanged = transport != _displayedTransportState;
        _displayedTransportState = transport;
        if (transport is WorkshopTransportState.Indeterminate or WorkshopTransportState.RecoveryBlocked)
        {
            _state.Text = transport == WorkshopTransportState.Indeterminate ? "OPERATION INDETERMINATE" : "RECOVERY BLOCKED";
            _status.Text = "Worker session retired. Reload the page; unacknowledged commands were not assumed rolled back.";
            return;
        }
        if (transport == WorkshopTransportState.TimedOut)
        {
            _state.Text = "STILL WAITING";
            _status.Text = "The machine has not answered yet. It goes on when it does. Reset asks it to stop.";
            return;
        }
        if (transport == WorkshopTransportState.Backpressure)
        {
            _state.Text = "WAITING";
            _status.Text = "Waiting for the machine to answer.";
            return;
        }
        // A physical read may supersede the original Run ACK before its await resumes.
        // Reconcile on the committed transition, preserving later visible action rejections.
        if (!_gpuPending && (World.WorkshopPhase != _displayedWorkshopPhase || transportChanged))
        {
            ReconcileCommittedUi(); RefreshPalette(); RefreshLayers(); RefreshLayerAppearance();
        }
        KeepRefusalReadable();
        if (_runWishes.IsEmpty) _refusal = null;
    }

    private void ShowHint()
    {
        _hint.Text = World.Construction.Puzzle.Id.IsAuthored
            ? PuzzleCatalogue.Presentation(World.Construction.Puzzle.Id).Hint
            : "Place a ball at two different heights and compare its fall.";
        if (_hint.Visible) HideHint();
        else { _hint.Visible = true; RevealHint(); }
        _objectivePanel.Size = new(266, 0);
    }
    private async void Save()
    {
        try { await SaveAsync(); }
        catch (Exception error) { HandlerFailed(nameof(Save), error); }
    }
    private void ShowBuildActionRefusal(string message)
    {
        if (World.WorkshopPhase != WorkshopSimulationPhase.Faulted) _status.Text = message;
    }

    private async Task SaveAsync()
    {
        if (!TakesEdit()) { if (!Checks) ShowBuildActionRefusal("Return to building before saving."); return; }
        if (World.WorkshopRead.Revision.Value == ulong.MaxValue)
        { _status.Text = "The session cannot acknowledge another save."; return; }
        var stored = false;
        _gpuPending = true; RefreshPalette(); RefreshLayers();
        try
        {
            var bytes = WorkshopSaveCodec.Encode(_core.Supply, _bundle, new(World.Construction, _nextId));
            await SaveStore.Save(bytes);
            stored = true;
            if (_workshopUiRemoved) return;
            var result = await World.AcknowledgeConstructionSave();
            if (_workshopUiRemoved) return;
            _status.Text = result.Applicable && result.Result.Outcome == WorkshopCommandOutcome.Applied
                ? "Construction saved in this browser."
                : "Construction stored. Session acknowledgement is incomplete; do not retry automatically.";
        }
        catch (Exception error)
        {
            var failure = WorkshopUiFailure.Report(error, Diagnostics);
            if (!_workshopUiRemoved) _status.Text = stored
                ? "Construction stored. Session acknowledgement is indeterminate: " + failure
                : "Save failed; the previous save is unchanged. " + failure;
        }
        finally { FinishFileEdit(); }
    }

    private void FinishFileEdit()
    {
        if (_workshopUiRemoved) return;
        _gpuPending = false;
        if (World.WorkshopPhase == WorkshopSimulationPhase.Faulted) ReconcileCommittedUi();
        RefreshRecoveryControls(); RefreshPalette(); RefreshLayers();
    }

    private async void LoadSave()
    {
        try { await LoadSaveAsync(); }
        catch (Exception error) { HandlerFailed(nameof(LoadSave), error); }
    }
    private async Task LoadSaveAsync()
    {
        if (!TakesEdit()) { if (!Checks) ShowBuildActionRefusal("Return to building before loading."); return; }
        CancelPosePreview();
        var applied = false;
        var submitted = false;
        _gpuPending = true; RefreshPalette(); RefreshLayers();
        try
        {
            var encoded = await SaveStore.Load(0);
            if (_workshopUiRemoved) return;
            if (encoded.Length == 0) { _status.Text = "No construction has been saved in this browser."; return; }
            // Browser storage is untrusted input: anything but an admissible save of the loaded bundle's elements is the save
            // codec's typed refusal.
            var saved = WorkshopSaveCodec.DecodeStored(_core.Codecs.Commands, _core.Supply, _bundle, World.Registry.Elements, encoded);
            if (!saved.Construction.Settings.SameCadence(World.Construction.Settings))
                throw new WorkshopEditRejectedException(WorkshopEditRejection.SaveSettingsMismatch, "This save uses different simulation settings.");
            // SubmitConstruction owns the existing GPU admission and installation barrier.
            var priorRevision = World.Construction.Revision;
            _gpuPending = false;
            submitted = true;
            var accepted = await SubmitConstruction(saved.Construction);
            // Authority may have committed even if subsequent scene restoration failed.
            applied = World.Construction.Revision.Value > priorRevision.Value &&
                World.Construction.Instances.Equals(saved.Construction.Instances) &&
                World.Construction.Puzzle == saved.Construction.Puzzle &&
                World.Construction.Connections.Equals(saved.Construction.Connections);
            if (applied) _nextId = new(Math.Max(_nextId.Value, saved.NextBodyId.Value));
            if (_workshopUiRemoved) return;
            if (!accepted)
            {
                if (applied) _status.Text = "Construction loaded; scene restoration is incomplete.";
                return;
            }
            Select(null); _tool = null; ClearPreview(); _dragging = false; _undo.Clear();
            ResetUiAnimations(); PresentMode();
            _status.Text = "Construction loaded. Ready to run.";
        }
        catch (Exception error)
        {
            var failure = WorkshopUiFailure.Report(error, Diagnostics);
            if (!_workshopUiRemoved) _status.Text = applied
                ? "Construction loaded; presentation could not finish. " + failure
                : submitted ? "Load acknowledgement is incomplete; recover the session. " + failure
                : "Load rejected; construction unchanged. " + failure;
        }
        finally { FinishFileEdit(); }
    }


}
