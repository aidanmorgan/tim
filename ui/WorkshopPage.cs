using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>What a sentence on the status line is. It decides what may replace the sentence.</summary>
internal enum LineKind
{
    /// <summary>What can be done, what is on its way, an answer or news.</summary>
    Told,
    /// <summary>Where the strand of the taken tool can start. It follows what is found out about the points.</summary>
    StrandStart,
    /// <summary>That something takes long.</summary>
    Waiting,
    /// <summary>What the chosen strand is and what can be done with it.</summary>
    ChosenStrand,
    /// <summary>Why something is not done.</summary>
    NotDone
}

/// <param name="Said">Which sentence it is: a later one has a higher number. The same words said again are another sentence, because they
/// answer something new.</param>
internal readonly record struct LineSentence(string Text, LineKind Kind, int Said);

/// <summary>The status line. It knows of each sentence what it is and which one it is, so that the page never has to read the words. What a
/// change or the machine has done is told, and the line itself leaves a newer sentence then. What answers the press of this moment is
/// said.</summary>
public partial class StatusLine : Label
{
    private int _count;
    /// <summary>The sentence under the words about a long wait. It is forgotten as soon as anything else stands here.</summary>
    private LineSentence? _covered;

    internal LineSentence Sentence { get; private set; } = new("", LineKind.Told, 0);
    internal int Said => Sentence.Said;
    internal LineKind Kind => Sentence.Kind;

    /// <summary>Whether a sentence answers something that the player has done since he last asked the machine for something.</summary>
    internal Func<LineSentence, bool> IsNewer { get; set; } = static _ => false;
    internal bool HasNewerWords => IsNewer(Sentence);

    /// <summary>Tells these words, as <see cref="Tell"/> does.</summary>
    public new string Text
    {
        get => base.Text;
        set => Tell(value);
    }

    /// <summary>Tells what a change or the machine does or has done. That can come late, so it leaves a newer sentence, and brings back one that
    /// the words about a long wait cover. True when it is told.</summary>
    internal bool Tell(string words, LineKind kind = LineKind.Told)
    {
        if (HasNewerWords) return false;
        if (_covered is { } covered && IsNewer(covered))
        {
            PutBack(covered);
            return false;
        }
        Say(words, kind);
        return true;
    }

    /// <summary>Says what answers the press of this moment, or news that must stand, whatever stands here.</summary>
    internal void Say(string words, LineKind kind = LineKind.Told)
    {
        var covered = kind != LineKind.Waiting ? null : Kind == LineKind.Waiting ? _covered : Sentence;
        PutBack(new(words, kind, ++_count));
        _covered = covered;
    }

    /// <summary>Shows a sentence that stood here before. It is still the same one.</summary>
    internal void PutBack(LineSentence sentence)
    {
        _covered = null;
        base.Text = sentence.Text;
        Sentence = sentence;
    }

    /// <summary>This sentence holds no more, so it does not come back from under the words about a long wait.</summary>
    internal void Forget(LineSentence? sentence)
    {
        if (_covered == sentence) _covered = null;
    }
}

/// <summary>Puts the controls where <see cref="PageLayout"/> says, and the bench in the part of the page that they leave free.</summary>
public partial class Workshop
{
    private const float GoalWidth = 300, MenuWidth = 396, ListAtLeast = 136, DetailsRoom = 480, StatusSides = 14;
    private PanelContainer _partsPanel = null!, _statusBox = null!;
    private ScrollContainer _detailScroll = null!, _goalScroll = null!, _menuScroll = null!;
    private Label _heading = null!;
    private Vector3 _cameraFocus;

    /// <summary>The number of pixels of the screen in one CSS pixel.</summary>
    internal Func<float> ScreenScale { get; set; } = static () => DisplayServer.ScreenGetScale();

    private PageLayout Layout => new(GetViewport().GetVisibleRect().Size);

    private void ResizeInterface()
    {
        if (GetViewport() is Window window)
        {
            var unit = PageLayout.UnitPixels(window.Size, ScreenScale());
            if (!Mathf.IsEqualApprox(window.ContentScaleFactor, unit)) window.ContentScaleFactor = unit;
        }
        var layout = Layout;
        _heading.Visible = layout.ShowsTitle;
        Stand(_heading, PageLayout.Title);
        Stand(_picker, layout.Picker);
        _toolBar.Position = layout.Tools;
        Stand(_goalButton, layout.Goal);
        Stand(_menuButton, layout.Menu);
        FitPanels();
        UpdateCamera();
    }

    private static void Stand(Control control, Rect2 place) => (control.Position, control.Size) = (place.Position, place.Size);

    /// <summary>Containers grow by themselves but do not shrink, so every panel gets its size here.</summary>
    private void FitPanels()
    {
        var layout = Layout;
        FitParts(layout.Parts);
        FitSide(_objectivePanel, _goalScroll, layout.SidePanel(GoalWidth));
        FitSide(_optionsPanel, _menuScroll, layout.SidePanel(MenuWidth));
        FitSide(_savesPanel, _savesScroll, layout.SidePanel(MenuWidth));
        FitStatus(layout);
        Stand(_solvedRow, layout.Solved);
    }

    /// <summary>The list and the settings of the part share the height. Each scrolls when it does not fit.</summary>
    private void FitParts(Rect2 room)
    {
        var details = _partDockContents.GetCombinedMinimumSize().Y;
        _detailScroll.Visible = details > 0;
        var gap = _detailScroll.Visible ? _detailScroll.GetParent<VBoxContainer>().GetThemeConstant("separation") : 0;
        var free = room.Size.Y - _partsPanel.GetThemeStylebox("panel").GetMinimumSize().Y - gap;
        // While a part is chosen the list keeps one height, whatever its settings need, so that the buttons above them stay where they are.
        var list = Mathf.Min(_palette.GetCombinedMinimumSize().Y, details > 0 ? Mathf.Max(ListAtLeast, free - DetailsRoom) : free);
        details = Mathf.Min(details, free - list);
        (_paletteScroll.CustomMinimumSize, _detailScroll.CustomMinimumSize) = (new(0, list), new(0, details));
        Stand(_partsPanel, room with { Size = new(room.Size.X, room.Size.Y - free + list + details) });
    }

    private static void FitSide(Control panel, ScrollContainer scroll, Rect2 room)
    {
        if (!panel.Visible) return;
        var chrome = panel.GetThemeStylebox("panel").GetMinimumSize().Y;
        var height = Mathf.Min(scroll.GetChild<Control>(0).GetCombinedMinimumSize().Y, room.Size.Y - chrome);
        scroll.CustomMinimumSize = new(0, height);
        Stand(panel, room with { Size = new(room.Size.X, height + chrome) });
    }

    /// <summary>The quiet ground of words that stand over the bench, so that they can be read on any part.</summary>
    private static StyleBoxFlat HintGround()
    {
        var ground = Style(new("#fff8e9eb"), new("#c5bca8"));
        (ground.ContentMarginLeft, ground.ContentMarginRight, ground.ContentMarginTop, ground.ContentMarginBottom) = (StatusSides, StatusSides, 5, 5);
        return ground;
    }

    /// <summary>A word in the row of Run.</summary>
    private static Label BesideRun(string words)
    {
        var label = Text(words, 14, Navy);
        using var ground = HintGround();
        ground.ContentMarginLeft = ground.ContentMarginRight = 8; // The whole row has room on a narrow page.
        label.AddThemeStyleboxOverride("normal", ground);
        label.SizeFlagsVertical =Control.SizeFlags.ShrinkCenter; // Its ground is no taller than its words.
        return label;
    }

    /// <summary>A line of words in the box of the status line.</summary>
    private T HintLine<T>(string name) where T : Label, new()
    {
        var line = new T { Name = name, HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore,
            AutowrapMode = TextServer.AutowrapMode.WordSmart };
        line.AddThemeFontSizeOverride("font_size", 14);
        line.AddThemeColorOverride("font_color", Navy);
        _statusBox.AddChild(line);
        return line;
    }

    /// <summary>The line stands centred above Run, no wider than the bench. Where that is too narrow for one line it breaks into more and
    /// grows upwards.</summary>
    private void PlaceSlowRun()
    {
        if (!_slowRun.Visible) return;
        var layout = Layout;
        var width = Mathf.Min(OneLine(_slowRun) + 2 * StatusSides, layout.Bench.Size.X);
        _slowRun.Size = new(width, 0);
        // The label breaks its text for a new width only when it is asked, so its own size still has the height for the width before.
        _slowRun.Size = new(width, _slowRun.GetMinimumSize().Y);
        _slowRun.Position = new(layout.Bench.GetCenter().X - _slowRun.Size.X / 2, _mainActions.Position.Y - 8 - _slowRun.Size.Y);
    }

    /// <summary>The width of the label's words in one line.</summary>
    private static float OneLine(Label label) =>
        Mathf.Ceil(label.GetThemeFont("font").GetStringSize(label.Text, fontSize: label.GetThemeFontSize("font_size")).X) + 1;

    /// <summary>What the box of the status line was fitted to, and the place that it got. While both stay the same it is not fitted again:
    /// Godot takes that for a change of the picture.</summary>
    private readonly record struct StatusFit(Label Line, string Words, PageLayout Layout, Rect2 Place);
    private StatusFit? _statusFit;

    private void FitStatus(PageLayout layout)
    {
        var line = _buttonWords.Visible ? _buttonWords : _status;
        if (_statusFit == new StatusFit(line, line.Text, layout, _statusBox.GetRect())) return;
        line.CustomMinimumSize = new(Mathf.Min(OneLine(line), layout.Bench.Size.X - 2 * StatusSides), 0);
        // The words are broken anew for the width that the label has, only when it is asked for its height, and the box asks no more.
        line.Size = line.CustomMinimumSize;
        line.GetMinimumSize();
        line.UpdateMinimumSize();
        _statusBox.ResetSize();
        // Only a long sentence on a narrow page needs more room than stands under Run, and it pushes Run up for as long as it stands.
        var push = Mathf.Max(0, layout.StatusTop + _statusBox.Size.Y + 4 - layout.Page.Y);
        _mainActions.Position = layout.Run - new Vector2(0, push);
        _statusBox.Position = new(layout.Bench.GetCenter().X - _statusBox.Size.X / 2, layout.StatusTop - push);
        _statusFit = new(line, line.Text, layout, _statusBox.GetRect());
    }

    /// <summary>A lesson can name the angle from which all that it needs is seen.</summary>
    private CameraAngle AngledView => World.Construction.Puzzle.Id is { IsAuthored: true } lesson
        ? PuzzleCatalogue.Presentation(lesson).View : CameraAngle.Usual;

    /// <summary>Turns the camera to the front or to the angled view, near enough that every part stands in the free part of the page.</summary>
    private void OpenView(bool front)
    {
        (_azimuth, _elevation) = front ? default : AngledView;
        UpdateCamera();
        (_cameraFocus, _zoom) = OpeningView.Of(_camera.Basis, [.. Workbench.Corners, .. World.Parts.SelectMany(Corners)], Layout);
        UpdateCamera();
    }

    private static IEnumerable<Vector3> Corners(MachinePart part)
    {
        foreach (var mesh in part.AuthoredRenderMeshes.ToArray())
        {
            if (!mesh.IsVisibleInTree()) continue;
            var box = mesh.GetAabb();
            for (var corner = 0; corner < 8; corner++) yield return mesh.GlobalTransform * box.GetEndpoint(corner);
        }
    }

    /// <summary>The camera looks at its focus, which stands in the middle of the free part of the page.</summary>
    private void UpdateCamera()
    {
        var focus = _cameraFocus + _cameraPan;
        _camera.Position = focus + new Vector3(Mathf.Sin(_azimuth) * Mathf.Cos(_elevation), Mathf.Sin(_elevation), Mathf.Cos(_azimuth) * Mathf.Cos(_elevation)) * 26;
        _camera.LookAt(focus);
        _camera.Size = _zoom;
        var layout = Layout;
        var aside = (layout.Bench.GetCenter() - layout.Page / 2) * _zoom / layout.Page.Y;
        (_camera.HOffset, _camera.VOffset) = (-aside.X, aside.Y);
    }
}
