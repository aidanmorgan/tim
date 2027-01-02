using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>The list of lessons (player-experience.md, rule 15): their numbers, the ticks of those that the player has solved, the way from one
/// to the next, and how a level opens from a Run.</summary>
public partial class Workshop
{
    private const string SolvedWords = "Solved. Go on to the next lesson, or press Back to building; your machine is still there.",
        SolvedLast = "Solved. That was the last lesson. Press Back to building; your machine is still there.";

    private HBoxContainer _solvedRow = null!;
    private Label _success = null!;
    private WorkshopButton _nextLesson = null!;
    /// <summary>The lessons in their order, and the free workshop last.</summary>
    private PuzzleId[] _puzzleChoices = [];
    private readonly HashSet<PuzzleId> _solvedLessons = [];

    /// <summary>The level that the player last chose, until it is open or he was told why not.</summary>
    internal Task Choosing { get; private set; } = Task.CompletedTask;
    /// <summary>The last reading or writing of the ticks.</summary>
    internal Task Ticking { get; private set; } = Task.CompletedTask;

    /// <summary>The lesson after the one on the bench; null after the last one and in the free workshop.</summary>
    private PuzzleId? NextLesson =>
        Array.IndexOf(_puzzleChoices, World.Construction.Puzzle.Id) is >= 0 and var now && now + 1 < _puzzleChoices.Length && _puzzleChoices[now + 1].IsAuthored
            ? _puzzleChoices[now + 1] : null;

    private void FillLevels()
    {
        _puzzleChoices = [.. PuzzleCatalogue.Playable, default];
        for (var index = 0; index < _puzzleChoices.Length; index++)
        {
            var level = _puzzleChoices[index];
            if (!level.IsAuthored)
            {
                _picker.AddSeparator();
                _picker.SetItemId(_picker.ItemCount - 1, int.MaxValue); // No level has it.
            }
            _picker.AddItem(level.IsAuthored ? $"{index + 1}. {TitleOf(level)}" : TitleOf(level), index);
        }
    }

    /// <summary>Shows the level on the bench in the shut list.</summary>
    private void SelectLevel() => _picker.Select(_picker.GetItemIndex(Array.IndexOf(_puzzleChoices, World.Construction.Puzzle.Id)));

    private void ChooseLevel(PuzzleId level) => Choosing = AskAfterStrandAsync(new Press(nameof(ChooseLevel), async waited =>
    {
        // A Run that is still held was asked for after this level, so it is not the one to leave. The line says why a machine goes on.
        if (IsMachineShown && !_runWishes.IsHeld && !await LeaveRunAsync()) return false;
        if (CanEdit) return await SelectModeAsync(level);
        if (waited) ShowBuildActionRefusal(ReturnToBuilding);
        SelectLevel();
        return true;
    }, SelectLevel));

    /// <summary>Ends the Run, or waits for the way back that the player has asked for already.</summary>
    private Task<bool> LeaveRunAsync()
    {
        if (_runWishes.Back is { } asked) return asked.Answer.Task;
        var back = new RunWish(WorkshopCommandKind.Reset);
        return Wish(back) ? back.Answer.Task : Task.FromResult(false);
    }

    /// <summary>The sign of a solved lesson, with the way to the next one beside it.</summary>
    private void MakeSolved()
    {
        _solvedRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = Control.MouseFilterEnum.Ignore };
        _solvedRow.AddThemeConstantOverride("separation", 12);
        _success = Text("SOLVED!", 26, Mint);
        _success.Name = WorkshopUiControlBoundary.NodeName(WorkshopUiControl.Solved);
        _success.VerticalAlignment = VerticalAlignment.Center;
        _success.SizeFlagsVertical = Control.SizeFlags.Fill;
        _solvedRow.AddChild(_success);
        _nextLesson = WordButton("Next lesson", () => { if (NextLesson is { } next) ChooseLevel(next); }, true);
        (_nextLesson.Icon, _nextLesson.Visible) = (null, false); // Its words alone fit beside the sign on a narrow page.
        _solvedRow.AddChild(_nextLesson);
        _canvas.AddChild(_solvedRow);
    }

    /// <summary>Asked in every frame: the button stands beside the sign, and a lesson that is solved gets its tick.</summary>
    private void ShowSolved()
    {
        var solved = _inRun && World.GoalPhase == WorkshopGoalPhase.Solved;
        _nextLesson.Visible = solved && NextLesson is not null;
        if (!solved || !_solvedLessons.Add(World.Construction.Puzzle.Id)) return;
        ShowTicks();
        _keeper.Solved(World.Construction.Puzzle.Id);
        Ticking = UnwaitedAsync(_keeper.WriteAsync);
    }

    private async Task FetchTicksAsync()
    {
        _solvedLessons.UnionWith(await _keeper.SolvedAsync());
        if (!_workshopUiRemoved) ShowTicks();
    }

    private void ShowTicks()
    {
        foreach (var level in _solvedLessons)
            if (Array.IndexOf(_puzzleChoices, level) is >= 0 and var index) _picker.SetItemIcon(_picker.GetItemIndex(index), WorkshopIcons.Tick);
    }
}
