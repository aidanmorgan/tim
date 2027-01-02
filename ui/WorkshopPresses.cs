using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;

namespace CuriousContraptions;

/// <summary>The one line in which everything that builds waits for its turn: presses, numbers, choices, finished drags and Run. What is asked
/// of the machine has a line of its own (<see cref="RunWishes"/>).</summary>
public partial class Workshop
{
    /// <summary>A number or a choice that the player sets: of an open panel, or the difficulty, which has none.</summary>
    private readonly record struct SetNumber(SettingsPanel? Panel, ParameterId Key);

    /// <summary>One thing the player asked for.</summary>
    /// <param name="Handler">The name under which a defect is logged.</param>
    /// <param name="Work">Hears whether it had to wait. It ends when all of it is done, with its words and its step of Undo. False when it was
    /// refused.</param>
    /// <param name="PutBack">Shows again what the machine has, when this was refused or dropped.</param>
    /// <param name="OfThisMachine">Names something of the machine on the bench. It is forgotten when another machine comes there.</param>
    /// <param name="OfRun">The press on Run.</param>
    /// <param name="OnlyWords">Says something again. Nothing is left undone when it is dropped.</param>
    /// <param name="Click">The click with a tool. What it was on is marked until it is done.</param>
    /// <param name="StepsBack">A press on Escape.</param>
    private sealed record Press(string Handler, Func<bool, Task<bool>> Work, Action? PutBack = null, SetNumber? Number = null, bool OfThisMachine = false,
        bool OfRun = false, bool OnlyWords = false, ToolClick? Click = null, bool StepsBack = false)
    {
        public TaskCompletionSource<bool> Answer { get; } = new();
        public bool Waited { get; init; }
        /// <summary>Where the player asked for it. A refusal after a wait stands there too.</summary>
        public (AskedFrom From, Godot.Vector2 At) Asked { get; init; }
    }

    private readonly WaitingLine<Press> _line = new();
    private const string ReturnToBuilding = "Press Back to building first.";
    private const string WaitingDropped = "What was still waiting is not done.";

    /// <summary>Puts what the player asked for at the end of the line, behind the numbers that this press ends. After a refused number it is
    /// not asked for, because the machine is another one than the player has just seen.</summary>
    internal Task<bool> Ask(Func<bool, Task<bool>> work, Action? putBack = null, [CallerMemberName] string handler = "") => Ask(new Press(handler, work, putBack));

    private Task<bool> Ask(Press press)
    {
        EndNumbers();
        if (_workshopUiRemoved) return Task.FromResult(false);
        if (_numberRefused) { press.PutBack?.Invoke(); return Task.FromResult(false); }
        Join(press);
        return press.Answer.Task;
    }

    /// <summary>Asks for something that changes the machine or prepares it. One that has waited behind a Run says why it is not done.</summary>
    private void AskToBuild(Press press) => Keep(Ask(ToBuild(press)));

    private Press ToBuild(Press press) => press with
    {
        Work = waited =>
        {
            if (CanEdit) return press.Work(waited);
            if (waited) ShowBuildActionRefusal(ReturnToBuilding);
            press.PutBack?.Invoke();
            return Task.FromResult(true);
        }
    };

    /// <summary>Asks for a command, for which the strand in hand is put down first. The two stand in the line one behind the other, so the putting
    /// down finds the hand as the clicks before it have left it. If the strand is refused the command is not done. In a Run nothing is in
    /// hand.</summary>
    private Task<bool> AskAfterStrandAsync(Press command)
    {
        var down = Ask(new Press(nameof(PutDownAsync), _ => CanEdit ? PutDownAsync() : Task.FromResult(true)));
        return Ask(command with { Work = async waited => await down && await command.Work(waited) });
    }

    private void AskAfterStrand(Press command) => Keep(AskAfterStrandAsync(command));

    private void AskAfterStrand(Action work, [CallerMemberName] string handler = "") =>
        AskAfterStrand(ToBuild(new(handler, _ => { work(); return Task.FromResult(true); })));

    private Task<bool> AskToBuildAsync(Func<Task<bool>> work, Action? putBack = null, bool ofThisMachine = false, [CallerMemberName] string handler = "") =>
        Ask(ToBuild(new(handler, _ => work(), putBack, OfThisMachine: ofThisMachine)));

    private void AskToBuild(Func<Task<bool>> work, Action? putBack = null, bool ofThisMachine = false, [CallerMemberName] string handler = "") =>
        Keep(AskToBuildAsync(work, putBack, ofThisMachine, handler));

    private void AskToBuild(Action work, bool ofThisMachine = false) =>
        AskToBuild(() => { work(); return Task.FromResult(true); }, ofThisMachine: ofThisMachine);

    /// <summary>Puts a number in the line. It replaces the same number only when nothing was asked in between.</summary>
    private void AskNumber(SetNumber number, Func<Task<bool>> work, Action putBack)
    {
        if (_workshopUiRemoved) return;
        if (_line.Last is { Number: { } last } older && last == number)
            foreach (var replaced in _line.Drop(press => ReferenceEquals(press, older))) replaced.Answer.SetResult(false);
        Join(new(nameof(AskNumber), _ => work(), putBack, number, OfThisMachine: true));
    }

    private bool IsSetAgain(SetNumber number) => _line.Waits(press => press.Number == number);

    /// <summary>What a press began and nothing else waits for: the line, the wishes, and what the browser is asked while the page goes on. Each
    /// tells its own failure: through <see cref="HandlerFailed"/>, except <see cref="CancelOverdueAsync"/>, which logs it and shows it only as
    /// long as the player still waits for the overdue change.</summary>
    private readonly List<Task> _unfinished = [];

    /// <summary>Ends when all of that has. One that failed stays in it, so its failure reaches whoever awaits this.</summary>
    internal Task Unfinished => Task.WhenAll(_unfinished);

    private void Keep(Task begun)
    {
        _unfinished.RemoveAll(task => task.IsCompletedSuccessfully);
        if (!begun.IsCompletedSuccessfully) _unfinished.Add(begun);
    }

    private void Join(Press press)
    {
        _refusal = null;
        _line.Add(press with { Asked = (_askedFrom, _pointer), Waited = !_line.IsEmpty }); // The copy has the same answer.
        Keep(ServeLineAsync());
    }

    /// <summary>Does what waits, one after the other. The next one begins here and nowhere else, so the order never hangs on who hears an
    /// answer first. What fails outside a press itself is reported too, and the next one is still done.</summary>
    private async Task ServeLineAsync()
    {
        while (_line.TryTakeNext(out var press)) await UnwaitedAsync(() => ServeAsync(press));
    }

    /// <summary>Does one press. Whatever fails, its turn is over and it has an answer.</summary>
    private async Task ServeAsync(Press press)
    {
        var (done, dropped) = (false, false);
        try
        {
            try { done = await press.Work(press.Waited); }
            finally { dropped = !done && Refuse(press); }
        }
        catch (Exception error)
        {
            HandlerFailed(press.Handler, error);
            if (dropped && !_workshopUiRemoved) SayNotDone($"{_status.Text} {WaitingDropped}"); // The words of the failure have replaced it.
        }
        finally
        {
            try { if (_workshopUiRemoved) DropWaiting(_ => true); }
            finally
            {
                _line.Over();
                press.Answer.SetResult(done);
            }
        }
    }

    /// <summary>After a refusal nothing goes on that was asked for before the player could read it. Only a newer value of the refused number
    /// does: it takes the refused one's place, and what waits behind it hangs on its answer. True when something waited that is now not done.</summary>
    private bool Refuse(Press press)
    {
        if (press.Number is { } refused && _line.Next?.Number == refused) return false;
        _numberRefused |= press.Number is not null;
        if (!_workshopUiRemoved) press.PutBack?.Invoke();
        var dropped = DropWaiting(_ => true);
        if (dropped && !_workshopUiRemoved) SayWaitingDropped();
        return dropped;
    }

    /// <summary>True when something waited that is now not done.</summary>
    private bool DropWaiting(Predicate<Press> which)
    {
        var all = _line.Drop(which);
        foreach (var dropped in all)
        {
            if (!_workshopUiRemoved) dropped.PutBack?.Invoke();
            dropped.Answer.SetResult(false);
        }
        return Array.Exists(all, press => !press.OnlyWords);
    }

    /// <summary>Another machine is on the bench. What was asked of the old one's parts by name is forgotten.</summary>
    private void PresentOtherMachine()
    {
        DropWaiting(press => press.OfThisMachine);
        _tool = null; Select(null); ClearPreview(); _dragging = false; ForgetUndo();
        ResetUiAnimations(); PresentMode();
    }

    private void ShowBuildActionRefusal(string message)
    {
        if (World.WorkshopPhase != WorkshopSimulationPhase.Faulted) SayNotDone(message);
    }

    /// <summary>Says why something is not done. The words stand on the status line until something newer is said or a change is
    /// accepted.</summary>
    private void SayNotDone(string why) => _status.Say(why, LineKind.NotDone);
}
