using Godot;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Bundle;
using CuriousContraptions.Gpu;
using System.Threading.Tasks;
using System;
using System.Collections.Generic;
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
    private StatusLine _status = null!;
    private Label _title = null!, _task = null!, _state = null!, _precisionText = null!, _depthText = null!, _time = null!, _paused = null!, _hint = null!, _slowRun = null!;
    private readonly WorkshopSpeedWatch _speed = new();
    /// <summary>The wall time of a display frame.</summary>
    internal Func<MonotonicNanoseconds> FrameClock { get; set; } = () => new(checked((long)Time.GetTicksUsec() * 1000));
    private WorkshopButton _run = null!, _undoButton = null!, _removeButton = null!;
    private Button _cancelButton = null!;
    private Control _optionsPanel = null!, _objectivePanel = null!;
    private Button _hintButton = null!;
    private Vector3 _cameraPan;
    private readonly HashSet<Key> _cameraKeys = new(4);
    private VBoxContainer _optionsContents = null!, _partDockContents = null!;
    private Button _menuButton = null!, _goalButton = null!;
    private HBoxContainer _mainActions = null!;
    private OptionButton _picker = null!;
    private HSlider _precision = null!;
    private MachinePart? _selected;
    private PartId? _tool;
    private bool _dragging, _dragMoved, _orbiting, _inRun;
    private WorkshopSimulationPhase _displayedWorkshopPhase;
    /// <summary>The state of the transport for which the line last said that something takes long.</summary>
    private WorkshopTransportState? _waiting;
    private Vector2 _dragPressScreen;
    private const float PartDragThresholdPixels = 6;
    private Metres _depth;
    private float _azimuth, _elevation, _zoom = 13.8f;
    private GpuBodyId _nextId = new(1);
    private IReadOnlyDictionary<PartId, PartAllowance> _inventory = new Dictionary<PartId, PartAllowance>(16);
    private readonly List<WorkshopConstruction> _undo = new(16);
    /// <summary>The number of the last request, so that a late answer to a Cancel knows whether its request still waits.</summary>
    private int _request;
    private bool GpuPending
    {
        get;
        set
        {
            if (value) _request++;
            field = value;
        }
    } = true;
    private bool _workshopUiRemoved;
    /// <summary>Whether the player is building, also while the last change is on its way. What the page offers follows this and not
    /// <see cref="CanEdit"/>: what is asked for in the meantime waits its turn (<see cref="Ask"/>).</summary>
    private bool Builds => !_inRun &&
        World.WorkshopPhase is WorkshopSimulationPhase.Building or WorkshopSimulationPhase.Admitting or WorkshopSimulationPhase.Resetting;
    private bool CanEdit => Builds && World.WorkshopPhase == WorkshopSimulationPhase.Building && !GpuPending && _finishing is null;
    /// <summary>Whether the last change is on its way: from the search for the place of a click or a release until the machine's answer.</summary>
    private bool Checks => Builds && !CanEdit;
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
    /// <summary>The start of the page. It ends when the start is over. A failed start is logged and shown and does not fail this task; only a failure
    /// of the logging itself would.</summary>
    internal Task Startup { get; private set; } = Task.CompletedTask;
    internal IWorkshopSaveStore SaveStore { get; set; } = new BrowserWorkshopSaveStore();

    public override void _Ready() => Startup = StartAsync();

    private async Task StartAsync()
    {
        try { await ReadyAsync(); }
        catch (Exception error) { HandlerFailed(nameof(StartAsync), error); }
    }
    protected void RefuseStartup(EngineProviderException error)
    {
        ProcessMode = ProcessModeEnum.Disabled;
        EngineLog.Error(error.ToString());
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
            if (Diagnostics is null) EngineLog.Error(error.ToString());
            await ShowStartupFailure(error.Message);
        }
    }

    /// <summary>Writes a defect of the page or of a worker, with its whole text, to the engine's error log, which a browser shows in its
    /// console. The journal alone is seen by nobody outside the page.</summary>
    private static void LogDefect(WorkshopDiagnostic record)
    {
        if (record is WorkshopFaultDiagnostic { Kind: WorkshopFaultKind.Fault } fault) EngineLog.Error($"Workshop fault at {fault.Site}: {fault.Detail}");
        else if (record is WorkshopTickFailureDiagnostic tick) EngineLog.Error($"Workshop tick failed: {tick.Fault}, answered {tick.Result}");
    }

    private async Task StartWorkshop()
    {
        var core = CoreProvider();
        var bundle = RuntimeProviders.Bundle();
        var diagnostics = core.CreateDiagnostics(LogDefect);
        _core = core; _bundle = bundle; Diagnostics = diagnostics; _keeper = Keeper();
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
            FillLevels();
            PresentMode();
            unavailable = "GPU UNAVAILABLE";
            await World.InitializeWorkshop(ClientFactory);
            if (_workshopUiRemoved) return;
            GpuPending = false;
            unavailable = "INTERFACE UNAVAILABLE";
            ReconcileCommittedUi(); RefreshPalette(); RefreshLayers();
            await AskToBuild(OpenLastAsync);
            if (_workshopUiRemoved) return;
            Ticking = UnwaitedAsync(FetchTicksAsync);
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
            _status?.Text = error.Message;
            _state?.Text = unavailable;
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
        Workbench.Draw(stage);
        // Inside the bench, where nobody sees them.
        foreach (var (cull, glows) in PaleMaterials.Kinds)
            WorkshopArtwork.Box(stage, Vector3.One * .1f, Colors.White, Workbench.Inside).MaterialOverride = PaleMaterials.OfKind(cull, glows);
        _camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Near = .1f, Far = 100 };
        AddChild(_camera);
        UpdateCamera();
    }
    internal static StyleBoxFlat Style(Color color, Color border = default)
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
    private static WorkshopButton Button(string text, Action? action, bool accent = false, Texture2D? icon = null) =>
        Dressed(new WorkshopButton(), text, action, accent, icon);
    internal static T Dressed<T>(T button, string text, Action? action, bool accent = false, Texture2D? icon = null) where T : WorkshopButton
    {
        (button.Text, button.CustomMinimumSize, button.MouseDefaultCursorShape) = (text, new(40, 40), Control.CursorShape.PointingHand);
        button.AddThemeFontSizeOverride("font_size", 15);
        foreach (var words in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" })
            button.AddThemeColorOverride(words, Navy);
        button.AddThemeStyleboxOverride("normal", Style(accent ? new("#f7cb52") : new("#ffffff00")));
        button.AddThemeStyleboxOverride("hover", Style(accent ? new("#ffe38a") : new("#fff4d8")));
        button.AddThemeStyleboxOverride("pressed", Style(accent ? new("#dbae38") : new("#cbbd9b")));
        foreach (var state in new[] { "normal", "hover", "pressed" })
        {
            var style = (StyleBoxFlat)button.GetThemeStylebox(state);
            style.ContentMarginLeft = style.ContentMarginRight = 10;
            style.SetBorderWidthAll(0);
        }
        SwitchedOff.Dress(button);
        if (icon == null) WorkshopIcons.Apply(button, text);
        else
        {
            button.SetMeta("action_label", text);
            button.Text = "";
            button.Icon = icon;
            button.ExpandIcon = false;
            button.AddThemeConstantOverride("icon_max_width", 20);
        }
        if (action is not null) button.Pressed += action;
        return button;
    }
    private PanelContainer Panel(string name, params ReadOnlySpan<Control> lists)
    {
        // The wheel over a panel scrolls its list, and never goes on to zoom the bench.
        var panel = new PanelContainer { Name = name, MouseForcePassScrollEvents = false };
        panel.AddThemeStyleboxOverride("panel", Style(new("#fff8e9eb"), new("#c5bca8")));
        _canvas.AddChild(panel);
        var contents = new VBoxContainer();
        contents.AddThemeConstantOverride("separation", 10);
        panel.AddChild(contents);
        foreach (var list in lists) contents.AddChild(list);
        return panel;
    }
    private static Label Paragraph(string text, int size, Color color, Vector2 minimum)
    {
        var label = Text(text, size, color);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = minimum;
        return label;
    }
    /// <summary>A list in a panel: it takes the panel's width and scrolls when the page has no room for its height.</summary>
    private static SwipeList Scrolling(string name, VBoxContainer contents)
    {
        contents.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var list = new SwipeList { Name = name };
        list.AddChild(contents);
        return list;
    }
    /// <summary>A button of the page itself, with its word beside its picture.</summary>
    private static WorkshopButton WordButton(string action, Action pressed, bool accent = false)
    {
        var button = Button(action, pressed, accent);
        button.AddThemeFontSizeOverride("font_size", 16);
        WorkshopIcons.ApplyWithWord(button, action);
        return button;
    }
    private void MakeInterface()
    {
        _canvas = new CanvasLayer();
        AddChild(_canvas);
        _heading = Text("CURIOUS CONTRAPTIONS", 18);
        _heading.AddThemeFontOverride("font", new FontVariation { BaseFont = _heading.GetThemeFont("font"), SpacingGlyph = -1 }); // It fits its place.
        _heading.VerticalAlignment = VerticalAlignment.Center;
        _canvas.AddChild(_heading);
        // Pointer-only: a picker that keeps the keyboard after a click opens its list again at the next Enter, without an outline to warn of it.
        _picker = new OptionButton { Name = WorkshopUiControlBoundary.NodeName(WorkshopUiControl.LevelPicker),
            FocusMode = Control.FocusModeEnum.None, FitToLongestItem = false, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
        _picker.AddThemeFontSizeOverride("font_size", 16);
        ListLook.Dress(_picker);
        _picker.ItemSelected += index => ChooseLevel(_puzzleChoices[_picker.GetItemId((int)index)]);
        _canvas.AddChild(_picker);
        _state = Text("BUILD MODE", 13, Mint);
        _state.Name = "WorkshopState";
        _state.Visible = false;
        _canvas.AddChild(_state);
        MakeTools();
        _menuButton = WordButton("Menu", () =>
        {
            _optionsPanel.Visible = !_optionsPanel.Visible;
            _objectivePanel.Visible = false;
            CloseSaves();
        });
        _menuButton.Name = WorkshopUiControlBoundary.NodeName(WorkshopUiControl.Menu);
        _canvas.AddChild(_menuButton);
        _palette = new VBoxContainer();
        _palette.AddThemeConstantOverride("separation", 0);
        _partDockContents = new VBoxContainer();
        _partDockContents.AddThemeConstantOverride("separation", 10);
        (_paletteScroll, _detailScroll) = (Scrolling("PartsScroll", _palette), Scrolling("PartSettings", _partDockContents));
        _partsPanel = Panel("PartsPanel", _paletteScroll, _detailScroll);
        MakePartWords();
        _settingsList = new VBoxContainer { Name = "SettingsList" }; _partDockContents.AddChild(_settingsList);
        _cancelButton = WordButton("Cancel / deselect", HearEscape);
        _cancelButton.Visible = false;
        _partDockContents.AddChild(_cancelButton);
        var objective = new VBoxContainer();
        objective.AddThemeConstantOverride("separation", 10);
        _goalScroll = Scrolling("GoalScroll", objective);
        _objectivePanel = Panel("PuzzleInfo", _goalScroll);
        _title = Paragraph("", 16, Navy, Vector2.Zero);
        objective.AddChild(_title);
        _goalButton = WordButton("Goal", () =>
        {
            _objectivePanel.Visible = !_objectivePanel.Visible;
            _task.Visible = _hintButton.Visible = _objectivePanel.Visible;
            _optionsPanel.Visible = false;
            CloseSaves();
            if (!_objectivePanel.Visible) HideHint();
        });
        _goalButton.Name = WorkshopUiControlBoundary.NodeName(WorkshopUiControl.Goal);
        _canvas.AddChild(_goalButton);
        _task = Paragraph("", 14, Muted, Vector2.Zero);
        _task.Name = "PuzzleIntroduction";
        objective.AddChild(_task);
        _hintButton = WordButton("Show hint", ShowHint);
        _hintButton.Name = WorkshopUiControlBoundary.NodeName(WorkshopUiControl.ShowHint);
        objective.AddChild(_hintButton);
        _hint = Paragraph("", 14, Mint, Vector2.Zero);
        _hint.Name = WorkshopUiControlBoundary.NodeName(WorkshopUiControl.Hint);
        _hint.Visible = false;
        objective.AddChild(_hint);
        _objectivePanel.Visible = false;

        _mainActions = new HBoxContainer();
        _mainActions.AddThemeConstantOverride("separation", 8);
        _canvas.AddChild(_mainActions);
        KeepSpaceForRun();
        _run = WordButton("▶  Run machine", ToggleRun, true);
        _run.Name = WorkshopUiControlBoundary.NodeName(WorkshopUiControl.Run);
        _run.CustomMinimumSize = new(56, 48);
        // The second half of a double-click belongs to the first press.
        _run.GuiInput += input => { if (input is InputEventMouseButton { DoubleClick: true }) _run.AcceptEvent(); };
        _mainActions.AddChild(_run);
        _undoButton = WordButton("↺ Undo", Undo);
        _undoButton.AddThemeStyleboxOverride("normal", Style(new("#fff8e9eb"), new("#c5bca8")));
        _mainActions.AddChild(SwitchedOff.Dress(_undoButton));
        _mainActions.AddChild(_time = BesideRun("00.00 s"));
        _mainActions.AddChild(_paused = BesideRun("Paused"));
        _statusBox = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _statusBox.AddThemeStyleboxOverride("panel", HintGround());
        (_status, _buttonWords) = (HintLine<StatusLine>("WorkshopStatus"), HintLine<Label>("ButtonWords"));
        _buttonWords.Visible = false;
        _canvas.AddChild(_statusBox);
        _slowRun = Paragraph("Running slowly: this device needs more time for this machine.", 13, Muted, Vector2.Zero);
        _slowRun.Name = "WorkshopSlowRun";
        _slowRun.AddThemeStyleboxOverride("normal", HintGround());
        _slowRun.HorizontalAlignment = HorizontalAlignment.Center;
        _slowRun.MouseFilter = Control.MouseFilterEnum.Ignore;
        _slowRun.Visible = false;
        _canvas.AddChild(_slowRun);
        MakeSolved();
        // Secondary actions live in one scrollable menu, closed by default.
        _optionsContents = new VBoxContainer();
        _optionsContents.AddThemeConstantOverride("separation", 10);
        _menuScroll = Scrolling("MenuScroll", _optionsContents);
        _optionsPanel = Panel("WorkshopMenu", _menuScroll);
        _optionsContents.AddChild(Text("WORKSHOP", 16));
        var files = new HBoxContainer();
        files.AddChild(WordButton("Save", Save));
        files.AddChild(WordButton("Load", LoadSave));
        files.AddChild(_reset = WordButton("↶ Reset", ResetRun));
        _optionsContents.AddChild(files);
        _optionsContents.AddChild(_startAgain = WordButton("Start again", StartAgain));
        AddPlaybackControls(_optionsContents);
        AddAtmosphereControl(_optionsContents);
        _optionsContents.AddChild(Text("Difficulty", 14));
        _precisionText = Text(Word(LessonDifficulty.Balanced));
        _optionsContents.AddChild(_precisionText);
        _precision = new HSlider { MinValue = 0, MaxValue = 100, Value = 45 };
        HearPrecision();
        _optionsContents.AddChild(_precision);
        _optionsContents.AddChild(DifficultyEnds());
        _depthText = Text("", 13, Muted);
        _depthText.Visible = false;
        _optionsContents.AddChild(_depthText);
        _optionsPanel.Visible = false;
        MakeSavesPanel();
        GetViewport().SizeChanged += ResizeInterface;
        ResizeInterface();
    }
    private void ChooseTool(PartId id)
    {
        if (!CanEdit) return;
        _tools.PutAway();
        CancelPosePreview();
        ClearPreview();
        _previewOrientation = CanonicalRotation.Identity;
        _placementRise = default;
        _previewScreen = null;
        _tool = id;
        _openingWords = null;
        Select(null);
        CreatePreview(id);
        SayWhatCanBeDone();
    }
    private void Select(MachinePart? part)
    {
        EndGizmo(false);
        if (part?.AuthoredId != _selected?.AuthoredId) _rotationGizmo.Show(PartHandles.None); // The handles belong to the part they were chosen for.
        (_selected, _strand, _lastClick) = (part, null, null);
        ShowRing();
        RefreshSettingsList();
        SayChosen();
        if (part == null) return;
        _openingWords = null;
        if (!_inRun) SetLayer(part.Position.Z);
    }
    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey panKey)
        {
            var code = panKey.PhysicalKeycode != Key.None ? panKey.PhysicalKeycode : panKey.Keycode;
            if (code is Key.W or Key.A or Key.S or Key.D or Key.Q or Key.E)
            {
                if (panKey.Pressed && !panKey.CtrlPressed && !panKey.MetaPressed && !panKey.AltPressed && !TypesInAField)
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
            _zoom = Mathf.Clamp(_zoom + (mouse.ButtonIndex == MouseButton.WheelUp ? -.6f : .6f), 8, 22);
            UpdateCamera();
        }
        if (mouse.ButtonIndex == MouseButton.Left)
        {
            if (!mouse.Pressed) { _dragging = _lifting = false; ReleaseWithTool(mouse.Position); }
            else if (ToolInUse is { } domain) PressWithTool(mouse.Position, domain);
            else if (_inRun) ClickInARun(mouse.Position);
            else Click(mouse.Position);
        }
    }

    /// <summary>Chooses what is there, behind the number that this press ends. After a refused number the choice stays, and the line says why.</summary>
    private void ClickInARun(Vector2 screen)
    {
        EndNumbers();
        if (!_numberRefused) ChooseAt(AimAt(screen));
    }

    private void HandleMouseMotion(InputEventMouseMotion motion)
    {
        SayOfALateDrag();
        if (_lifting) return; // Lift motion is handled globally, including over UI.
        if (_orbiting)
        {
            _azimuth -= motion.Relative.X * .006f;
            _elevation = Mathf.Clamp(_elevation + motion.Relative.Y * .004f, CameraAngle.Lowest, CameraAngle.Highest);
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

    private bool AllowsBenchInput(InputEvent input) => _rotationGizmo is not { Dragging: true } ||
        input is InputEventKey key && (IsUndoShortcut(key) || EditOf(key) is not null);

    /// <summary>Space runs the machine and ends the run. Godot lets it also press the button that has the keyboard, which would choose a part or
    /// press Run a second time. Enter presses that button.</summary>
    private static void KeepSpaceForRun()
    {
        const string PressesButton = "ui_accept";
        foreach (var press in InputMap.ActionGetEvents(PressesButton).OfType<InputEventKey>().Where(key => key.Keycode == Key.Space))
            InputMap.ActionEraseEvent(PressesButton, press);
    }

    /// <summary>The point under the pointer on the front view's upright plane at one depth.</summary>
    private Vector3? WorkPoint(Vector2 screen, float z) =>
        new Plane(Vector3.Back, z).IntersectsRay(_camera.ProjectRayOrigin(screen), _camera.ProjectRayNormal(screen));
    private void Click(Vector2 screen)
    {
        var (aim, lifts, builds) = (AimAt(screen), _lifts, _tool is not null);
        Ask(waited => ClickAsync(aim, lifts, builds, !waited)); // A drag that began before the answer moves no part.
    }
    private async Task<bool> ClickAsync(BenchAim aim, int lifts, bool builds, bool atOnce)
    {
        var screen = aim.At;
        if (!CanEdit)
        {
            // It waited behind a Run, and was to place something.
            if (!atOnce && (builds || !_inRun)) ShowBuildActionRefusal(ReturnToBuilding);
            else if (_inRun) ChooseAt(aim);
            return true;
        }
        if (_tool is null && atOnce && TakesHandle(screen)) return true;
        if (_tool is { } tool)
        {
            if (Remaining(tool).Exhausted) { Refuse(WorkshopRejectionWords.NoMoreOfThese); return true; }
            return await ClickedPlace(tool, aim) is not { } composed || await PlaceAsync(tool, composed, _preview?.Dimensions);
        }
        if (!atOnce || !OpensPress(aim)) ChooseAndTakeHold(aim, lifts, atOnce);
        return true;
    }
    /// <summary>Chooses what is there. A part that can be moved goes along with the pointer, when the press did not have to wait.</summary>
    private void ChooseAndTakeHold(BenchAim aim, int lifts, bool atOnce)
    {
        var hadChosen = _selected is not null || _strand is not null;
        ChooseAt(aim);
        if (hadChosen || _selected is not null) SayWhatCanBeDone(); // A press on the empty bench with nothing chosen says nothing new.
        if (_selected is not { Locked: false }) return;
        if (atOnce) TakeHold(_selected, aim.At);
        else
        {
            _latePress = (aim.At, lifts);
            SayOfALateDrag();
        }
    }
    /// <summary>A press that chose its part only after a wait, and the lifts before it.</summary>
    private (Vector2 At, int Lifts)? _latePress;
    /// <summary>Such a press holds no part. That is said only when the player drags with it: a click has done all it was for.</summary>
    private void SayOfALateDrag()
    {
        if (_latePress is not { } late) return;
        if (late.Lifts != _lifts) _latePress = null;
        else if (_pointer.DistanceTo(late.At) >= PartDragThresholdPixels)
        {
            _latePress = null;
            SayNotDone(WorkshopRejectionWords.StillWorking);
        }
    }
    /// <summary>Whether a handle of the chosen part is there; it then goes along with the pointer.</summary>
    private bool TakesHandle(Vector2 screen)
    {
        if (!_rotationGizmo.Begin(_camera, screen, _selected is { } held ? Lowest(held) : 0f)) return false;
        _dragging = _lifting = _orbiting = false;
        _status.Text = _rotationGizmo.Shown switch
        {
            PartHandles.Resize => "Drag a square to stretch. Shift snaps; Escape cancels.",
            PartHandles.Move => "Drag an arrow. Shift aligns to 0.1; Escape cancels.",
            PartHandles.Turn => "Drag to turn. Shift snaps; Escape cancels.",
            PartHandles.None or _ => throw new System.Diagnostics.UnreachableException($"Handles of the kind {_rotationGizmo.Shown} cannot be dragged.")
        };
        return true;
    }
    /// <summary>The part, chosen by a press at this place, now goes along with the pointer.</summary>
    private void TakeHold(MachinePart part, Vector2 screen)
    {
        (_dragging, _dragMoved, _dragPressScreen) = (true, false, screen);
        StopSearch();
        GrabSelected(part, screen);
    }
    /// <summary>False when the part could not be placed.</summary>
    internal async Task<bool> PlaceAsync(PartId chosen, ComposedPlacement composed, Vector3? dimensions = null)
    {
        if (!CanEdit || Remaining(chosen).Exhausted) return true;
        if (_nextId.Value == ulong.MaxValue) { SayNotDone(WorkshopRejectionWords.MachineFull); return false; }
        // Use the same composed pose and refusal as the preview.
        if (composed.Refusal != PlacementRefusal.None)
        {
            Refuse(WorkshopBenchPlacement.RefusalMessage(composed.Refusal));
            return false;
        }
        var placedId = _nextId;
        var previous = World.Construction;
        WorkshopConstruction placement;
        try { placement = WorkshopBenchPlacement.Propose(World, chosen, placedId, composed.Position, composed.Rotation, dimensions); }
        catch (WorkshopEditRejectedException error)
        {
            Refuse(WorkshopUiFailure.Report(error, Diagnostics));
            return false;
        }
        if (!await SubmitUndoableConstruction(previous, placement)) return false;
        // The worker admitted the part: its identity is consumed before any presentation step can fail.
        _nextId = new(placedId.Value + 1);
        TakeKeyboardFromList();
        try
        {
            var part = World.Parts.Single(p => p.AuthoredId == placedId);
            Select(part);
            _tool = null;
            ClearPreview();
            RefreshPalette();
            RefreshLayers();
            _dragging = false;
            SayWhatCanBeDone();
        }
        catch (Exception error)
        {
            // Logged with its context, never rethrown: a failure here concerns only the picture.
            // The admitted part stays admitted and the Workshop leaves placement mode for the next placement.
            EngineLog.Error($"Bench placement of '{chosen}' as body {placedId.Value} was admitted, but presenting it failed: {error}");
            _tool = null;
            _dragging = false;
            try { ClearPreview(); RefreshPalette(); RefreshLayers(); }
            catch (Exception recovery) { EngineLog.Error($"Leaving placement mode after body {placedId.Value} failed to present also failed: {recovery}"); }
            _status.Text = "The part was placed, but it could not be shown. Choose a part to continue.";
        }
        return true;
    }
    private Task<bool> Rotate(Vector3 angles)
    {
        if (!CanEdit) return Task.FromResult(true);
        if (_tool is not null)
        {
            if (_preview != null)
            {
                // Rotate the chosen orientation, never a snapped preview pose.
                _preview.Quaternion = PreviewRotation();
                ApplyRotation(_preview, angles);
                _previewOrientation = CaptureEditorRotation(_preview.Quaternion);
            }
            return Task.FromResult(true);
        }
        if (_selected is not { Locked: false } part) { Refuse(WorkshopRejectionWords.ChooseMovable); return Task.FromResult(true); }
        CancelPosePreview();
        var start = part.Quaternion;
        ApplyRotation(part, angles);
        return part.Quaternion == start ? Task.FromResult(true) : CommitSelectedAsync(() => part.Quaternion = start);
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

    private async Task<bool> ChangeDepth(float amount)
    {
        if (!CanEdit) return true;
        if (amount != 0) CancelPosePreview();
        var depth = Mathf.Clamp((float)_depth.Value + amount, -4f, 4f);
        // The depth in use goes with the part once the machine has taken the move.
        if (_selected is { Locked: false } part && amount != 0 && part.Position.Z != depth)
            return await CommitSelectedPosition(part, part.Position with { Z = depth });
        SetLayer(depth);
        return true;
    }

    /// <summary>Whether the player is building and has not asked for a Run either.</summary>
    private bool BuildsUnasked => Builds && !IsMachineShown;
    /// <summary>Whether Undo has something to take back, or may have it once what is under way is done.</summary>
    private bool TakesUndo => BuildsUnasked && (_undo.Count > 0 || !_line.IsEmpty);
    private void Undo() => UndoAsync();
    internal Task<bool> UndoAsync()
    {
        _tools.LetGo();
        return AskToBuild(UndoLastAsync);
    }
    private async Task<bool> UndoLastAsync()
    {
        CancelPosePreview();
        if (_undo.Count == 0) { _status.Text = NothingToUndo; return true; }
        Select(null);
        var (undone, step) = (World.Construction, _undo[^1]);
        var exchange = _exchanges.TryGetValue(step.Revision, out var exchanged) ? exchanged : (Exchange?)null;
        var accepted = (await PutOnBench(step, RefusedRequest.Edit, exchange?.Bench ?? _keeper.Bench)).Applied;
        if (_workshopUiRemoved) return false;
        if (accepted)
        {
            _undo.RemoveAt(_undo.Count - 1);
            if (undone.Puzzle.Id == step.Puzzle.Id) FollowDepth(undone, undo: true);
            else PresentWithUndo();
        }
        RefreshPalette(); RefreshLayers(); ShowPrecision();
        if (!accepted) return false;
        if (!HasWordsSinceRun) _status.Text = exchange is { } over ? $"Undone: {over.By}." : UndoWords.Of(undone, World.Construction, TitleOf, Sockets, link => StrandOf(link).Whole);
        return true;
    }
    private async Task<bool> SendRunAsync()
    {
        GpuPending = _inRun = true; _state.Text = "STARTING"; RefreshPalette(); RefreshLayers();
        string? refusal = null;
        try
        {
            var result = await World.RunWorkshop();
            if (_workshopUiRemoved) return false;
            if (result.Result.Outcome != WorkshopCommandOutcome.Applied) { refusal = WorkshopRejectionWords.Of(result.Result); _runWishes.Close(); return false; }
            if (!result.Applicable) return true;
            _state.Text = "MACHINE RUNNING";
            _precision.Editable = false;
            SayDone(RunningWords);
            return true;
        }
        catch (Exception error)
        {
            refusal = WorkshopUiFailure.Report(error, Diagnostics);
            if (World.WorkshopPhase == WorkshopSimulationPhase.Building) _runWishes.Close();
            return false;
        }
        finally { if (!_workshopUiRemoved) { GpuPending = false; ShowCommittedUi(refusal); } }
    }

    /// <summary>The page after an answered Run or Reset. The words of a refusal come last, so that the committed state does not
    /// write over them; a stopped machine has words of its own.</summary>
    private void ShowCommittedUi(string? refusal)
    {
        ReconcileCommittedUi(); RefreshPalette(); RefreshLayers(); RefreshLayerAppearance();
        if (refusal is not null) ShowBuildActionRefusal(refusal);
    }

    private bool _cancelPending;
    private WorkshopButton _reset = null!;

    /// <summary>The words of a Cancel stand only while nothing newer is said: once the request itself is answered its answer stays, and on the
    /// way back to building the page has said so already.</summary>
    private async Task CancelOverdueAsync()
    {
        if (_cancelPending) return;
        _cancelPending = true;
        var overdue = _request;
        bool StillWaits() => !_workshopUiRemoved && GpuPending && _request == overdue && !_runWishes.Has(WorkshopCommandKind.Reset);
        try
        {
            var cancelled = await World.CancelPendingWorkshop();
            if (StillWaits() && cancelled.Applicable) _status.Text = WorkshopRejectionWords.OfCancel(cancelled.Result);
        }
        catch (Exception error) { var failure = WorkshopUiFailure.Report(error, Diagnostics); if (StillWaits()) SayNotDone(failure); }
        finally { _cancelPending = false; }
    }
    private async Task<bool> SendResetAsync(string? afterwards)
    {
        GpuPending = true; RefreshPalette(); RefreshLayers();
        var words = afterwards;
        try
        {
            var result = await World.ResetWorkshop();
            if (_workshopUiRemoved) return false;
            if (result.Result.Outcome != WorkshopCommandOutcome.Applied) { words = WorkshopRejectionWords.OfReset(result.Result, LostByReload); return false; }
            _runWishes.Close();
            if (!result.Applicable) return true;
            ResetUiAnimations(); _inRun = false; SetBuildUi();
            return true;
        }
        catch (Exception error) { words = WorkshopUiFailure.Report(error, Diagnostics); return false; }
        finally { if (!_workshopUiRemoved) { GpuPending = false; ShowCommittedUi(words); } }
    }

    private static bool IsRuntimePhase(WorkshopSimulationPhase phase) =>
        phase is WorkshopSimulationPhase.Running or WorkshopSimulationPhase.Paused or WorkshopSimulationPhase.Completed or WorkshopSimulationPhase.Faulted;

    /// <summary>A phase that stays until something happens, not one on the way to another, such as Starting.</summary>
    private static bool IsCommittedPhase(WorkshopSimulationPhase phase) => phase == WorkshopSimulationPhase.Building || IsRuntimePhase(phase);

    private void ReconcileCommittedUi()
    {
        var phase = World.WorkshopPhase;
        if (!IsCommittedPhase(phase)) return;
        _displayedWorkshopPhase = phase;
        _inRun = IsRuntimePhase(phase);
        if (phase == WorkshopSimulationPhase.Building)
        {
            // Committed state owns goal visibility even when its Reset ACK is no longer applicable.
            // Do not reset autonomous hints during ordinary Building reconciliation.
            ClearGoalFeedback(); SetBuildUi(); return;
        }
        if (!_inRun) return;
        ShowRunButton();
        RefreshRecoveryControls();
        _precision.Editable = false;
        _state.Text = phase switch
        {
            WorkshopSimulationPhase.Paused => "MACHINE PAUSED",
            WorkshopSimulationPhase.Completed => "TIME TO TINKER",
            WorkshopSimulationPhase.Faulted => "THE MACHINE STOPPED",
            WorkshopSimulationPhase.Running => "MACHINE RUNNING",
            WorkshopSimulationPhase.Uninitialized or WorkshopSimulationPhase.Initializing or WorkshopSimulationPhase.Building or
                WorkshopSimulationPhase.Admitting or WorkshopSimulationPhase.Starting or WorkshopSimulationPhase.Resetting or
                WorkshopSimulationPhase.Disposed or _ => throw new ArgumentOutOfRangeException(nameof(phase), phase, NoMachineRuns)
        };
        // It runs or stands because the player asked for that. The end of a Run and a stopped machine are news.
        if (phase is WorkshopSimulationPhase.Running or WorkshopSimulationPhase.Paused) SayDone(RunWords(phase));
        else _status.Text = RunWords(phase);
    }

    private const string NoMachineRuns = "No machine runs in this phase.";

    /// <summary>What the line says of a Run in this phase. The player uses a Run from the press on, so a machine that is still on its way into
    /// or out of it has the words of one that runs.</summary>
    private string RunWords(WorkshopSimulationPhase phase) => phase switch
    {
        WorkshopSimulationPhase.Paused => "Paused. Resume goes on. Step goes on by a moment.",
        WorkshopSimulationPhase.Completed => $"The Run is over after {World.Construction.Settings.RunLength.Seconds:0.##} s. Press Back to building to change the machine.",
        WorkshopSimulationPhase.Faulted => WorkshopRejectionWords.Stopped(World.AuthorityFault),
        WorkshopSimulationPhase.Running or WorkshopSimulationPhase.Uninitialized or WorkshopSimulationPhase.Initializing or
            WorkshopSimulationPhase.Building or WorkshopSimulationPhase.Admitting or WorkshopSimulationPhase.Starting or
            WorkshopSimulationPhase.Resetting or WorkshopSimulationPhase.Disposed => RunningWords,
        _ => throw new ArgumentOutOfRangeException(nameof(phase), phase, null)
    };

    private void SetBuildUi()
    {
        ShowRunButton();
        RefreshRecoveryControls();
        _state.Text = GpuPending ? OneMoment : "BUILD MODE";
        _precision.Editable = true;
        SayWhatCanBeDone();
    }
    /// <summary>A change that takes longer than this is spoken of by itself.</summary>
    private static readonly TimeSpan SlowCheck = TimeSpan.FromSeconds(1);
    private long? _checksSince;

    /// <summary>Shows what the machine's worker reported since the last drawn frame.</summary>
    private void RefreshPhysicsObservation()
    {
        ShowMachineControls();
        var transport = World.TransportState;
        if (transport is WorkshopTransportState.Indeterminate or WorkshopTransportState.RecoveryBlocked)
        {
            _state.Text = "DISCONNECTED";
            _status.Text = WorkshopRejectionWords.Disconnected(LostByReload);
            return;
        }
        if (transport == WorkshopTransportState.TimedOut)
        {
            ShowWaiting(transport, "THIS TAKES LONGER", _runWishes.Has(WorkshopCommandKind.Reset) ? "Going back to building takes longer than usual."
                : World.HasPendingCommand
                ? $"This takes longer than usual. {WayOut} in the Menu asks to cancel it, but it may still be carried out."
                : $"The machine is still being prepared. Press {WayOut} in the Menu, or reload the page if that does not help.");
            return;
        }
        if (!Checks || _line.UnderWay is null) _checksSince = null;
        else if (_search.Clock.GetElapsedTime(_checksSince ??= _search.Clock.GetTimestamp()) >= SlowCheck)
        {
            ShowWaiting(transport, OneMoment, "The last change is still being checked.");
            return;
        }
        // A physical read may supersede the original Run ACK before its await resumes.
        // Reconcile on the committed transition. Words written since the page began to wait are an answer, and stay.
        var phase = World.WorkshopPhase;
        var settled = IsCommittedPhase(phase) && (phase != _displayedWorkshopPhase || _inRun != IsRuntimePhase(phase));
        if (!GpuPending && (settled || _waiting is not null))
        {
            LineSentence? stands = settled || _status.Kind == LineKind.Waiting ? null : _status.Sentence;
            _waiting = null;
            ShowCommittedUi(null);
            if (stands is { } said && phase != WorkshopSimulationPhase.Faulted) _status.PutBack(said);
        }
        // A phase on the way, such as Starting, is shown once and not in every frame until it ends.
        else if (!GpuPending && phase != _listedPhase) { RefreshPalette(); RefreshLayers(); RefreshLayerAppearance(); }
        KeepRefusalReadable();
        if (!_runWishes.IsEmpty) return;
        _refusal = null;
        // The answer to a press writes its own words, and a refusal is read first: the news of the page come after both.
        TellNews();
    }

    private void Save() => Ask(press =>
    {
        _tools.LetGo();
        if (!CanEdit) ShowBuildActionRefusal("Press Back to building before saving.");
        else if (World.Construction.Instances.Count == 0) SayNotDone("The bench is empty, so nothing was saved.");
        else if (World.WorkshopRead.Revision.Value == ulong.MaxValue) SayNotDone("This machine cannot be saved any more.");
        else
        {
            var machine = new WorkshopSavedConstruction(World.Construction, _nextId);
            var before = _storing;
            _storing = UnwaitedAsync(() => StoreAsync(machine, before));
            return NoteSaveAsync();
        }
        return Task.FromResult(true);
    });

    /// <summary>The last Save until its answer is given.</summary>
    private Task _storing = Task.CompletedTask;

    /// <summary>Gives the browser the machine as it was at the press. Building goes on until it answers.</summary>
    /// <param name="before">The Save before this one, whose answer comes first.</param>
    private async Task StoreAsync(WorkshopSavedConstruction machine, Task before)
    {
        var storing = _keeper.SaveAsync(machine);
        if (!storing.IsCompleted) _status.Text = "Saving your machine. One moment.";
        _askedBrowser = _status.Said;
        _untoldSaves.Enqueue(machine.Construction);
        var answer = await storing;
        await before;
        _lateAnswers.Enqueue((() => WordsOfNextSave(answer), IsDone: answer == SaveAnswer.Stored));
    }

    /// <summary>The machine takes note that it is put away. Whatever it answers, the browser has been given the save.</summary>
    private async Task<bool> NoteSaveAsync()
    {
        GpuPending = true; RefreshPalette(); RefreshLayers();
        try
        {
            var result = await World.AcknowledgeConstructionSave();
            if (!result.Applicable || result.Result.Outcome != WorkshopCommandOutcome.Applied)
                EngineLog.Error($"The machine did not take note of a save: {result.Result.Outcome}, {result.Result.Reason}.");
        }
        catch (Exception error) { WorkshopUiFailure.Report(error, Diagnostics); }
        finally { FinishFileEdit(); }
        return true;
    }

    private void FinishFileEdit()
    {
        if (_workshopUiRemoved) return;
        GpuPending = false;
        if (World.WorkshopPhase == WorkshopSimulationPhase.Faulted) ReconcileCommittedUi();
        RefreshRecoveryControls(); RefreshPalette(); RefreshLayers();
    }

    private void LoadSave() => Ask(press =>
    {
        _tools.LetGo();
        if (!CanEdit) { ShowBuildActionRefusal(LoadsInBuilding); return Task.FromResult(true); }
        CancelPosePreview();
        _ = UnwaitedAsync(ShowSavesAsync);
        return Task.FromResult(true);
    });
}
