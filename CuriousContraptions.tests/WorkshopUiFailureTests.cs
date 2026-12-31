using System.ComponentModel;
using CuriousContraptions.Abstractions;
using CuriousContraptions.Gpu;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CuriousContraptions.Tests;

// Story 9R.0 F7: a UI handler's declared refusal is a typed rejection with the words for its reason; anything else is a defect,
// a whole-exception typed fault, and the status line says what to do without the exception. Diagnostic controls run serialized
// (xunit.runner.json: parallelizeTestCollections=false).
public sealed class WorkshopUiFailureTests
{
    private static (string Status, WorkshopFaultDiagnostic Diagnostic) Report(Exception error)
    {
        var diagnostics = new WorkshopDiagnostics();
        var status = WorkshopUiFailure.Report(error, diagnostics);
        return (status, Assert.IsType<WorkshopFaultDiagnostic>(Assert.Single(diagnostics.Snapshot())));
    }

    private const string Developers = "Compiled identity storage is exhausted.";

    public static TheoryData<Exception, string> Refusals() => new()
    {
        { new WorkshopEditRejectedException(WorkshopEditRejection.FixedPart, Developers), "This part belongs to the puzzle and stays as it is." },
        { new WorkshopEditRejectedException(WorkshopEditRejection.IdentityExhausted, Developers), "This machine cannot take any more parts." },
        { new WorkshopEditRejectedException(WorkshopEditRejection.SaveSettingsMismatch, Developers),
            "This save comes from another version of the game and cannot be opened." },
        { new WorkshopSaveRejectedException(WorkshopSaveRejection.UnknownElement, Developers), "This save uses a part that this game does not have." },
        { new WorkshopTransportException(new(new(1), new(1), default, default, default), WorkshopTransportState.TimedOut, new TimeoutException("late")),
            "It is not clear whether this was done. If the machine no longer answers, reload the page." },
    };

    // failure: the page shows the message of the exception, which is written for the log.
    [Theory]
    [MemberData(nameof(Refusals))]
    public void ADeclaredRefusalIsATypedRejectionInWordsForThePlayer(Exception refusal, string words)
    {
        var (status, diagnostic) = Report(refusal);
        Assert.Equal(words, status);
        Assert.Equal(WorkshopFaultKind.Rejection, diagnostic.Kind);
        Assert.Equal(refusal.GetType().FullName, diagnostic.ExceptionType);
    }

    // failure: a refusal without words of its own shows the message of its exception, such as "Absent rope endpoint.".
    [Fact]
    public void EveryReasonOfARefusedEditHasItsOwnWords()
    {
        var reasons = Enum.GetValues<WorkshopEditRejection>().Where(reason => reason != WorkshopEditRejection.None).ToArray();
        var words = reasons.Select(reason => Report(new WorkshopEditRejectedException(reason, Developers)).Status).ToArray();
        Assert.All(words, text => Assert.DoesNotContain(Developers, text, StringComparison.Ordinal));
        PlainWords.AssertPlain(words, "a refused edit");
        Assert.Equal(words.Length, words.Distinct().Count());
    }

    /// <summary>Everything that can refuse a Load: each rule of an edit, each check of a save, and the settings of a part.</summary>
    public static IEnumerable<Exception> RefusedLoads() =>
    [
        .. Enum.GetValues<WorkshopEditRejection>().Where(reason => reason != WorkshopEditRejection.None)
            .Select(reason => new WorkshopEditRejectedException(reason, Developers)),
        .. Enum.GetValues<WorkshopSaveRejection>().Where(reason => reason != WorkshopSaveRejection.None)
            .Select(reason => new WorkshopSaveRejectedException(reason, Developers)),
        Setting(null), Setting(new("reach"))
    ];

    private static WorkshopSaveRejectedException Setting(ParameterId? parameter) =>
        new(WorkshopSaveRejection.OutOfRange, Developers) { Setting = new(new("fan"), parameter) };

    // failure: a player who presses Load reads "There are no more of these parts to place.", or the message that is written for the log.
    [Fact]
    public void ARefusedLoadSpeaksOfTheSave()
    {
        var words = RefusedLoads().Select(refusal => WorkshopUiFailure.Report(refusal, new WorkshopDiagnostics(), RefusedRequest.Load)).ToArray();
        Assert.All(words, text => Assert.Contains("this save", text, StringComparison.OrdinalIgnoreCase));
        Assert.All(words, text => Assert.DoesNotContain(Developers, text, StringComparison.Ordinal));
        PlainWords.AssertPlain(words, "a refused Load");
    }

    // failure: a lesson that has changed since the save was made is spoken of like a press on a part.
    [Theory]
    [InlineData(WorkshopEditRejection.PuzzleSettings)]
    [InlineData(WorkshopEditRejection.InventoryExceeded)]
    [InlineData(WorkshopEditRejection.InventoryUnsupported)]
    public void ASaveOfALessonThatHasChangedSaysSo(WorkshopEditRejection reason) => Assert.Equal("This save does not fit this lesson any more.",
        WorkshopUiFailure.Report(new WorkshopEditRejectedException(reason, Developers), new WorkshopDiagnostics(), RefusedRequest.Load));

    // failure: the player cannot tell which setting of the save it is, or what it may be.
    [Theory]
    [InlineData("reach", "This save cannot be loaded: \"Reach\" of the part \"Fan\" must be from 0.1 to 12 m.")]
    [InlineData(null, "This save cannot be loaded: the settings of the part \"Fan\" are not those that it has in this game.")]
    public void ASettingThatDoesNotFitIsNamedAsOnThePage(string? parameter, string words) =>
        Assert.Equal(words, Report(Setting(parameter is null ? null : new(parameter))).Status);

    // A real rule's refusal reaches the handler typed, with its reason and message.
    [Fact]
    public void AConnectionRuleRefusalIsATypedRejection()
    {
        // A missing source identity is invalid before port lookup; same-owner signal links are supported.
        var link = new WorkshopConnection(default, new PortId("ActivationOut"), new(1), new PortId("ActivationIn"),
            WorkshopConnectionDomain.Activation);
        var error = Record.Exception(() => new WorkshopConnections(link).Validate(RuntimeTestServices.Core.Supply, WorkshopInstances.Empty));
        var rejection = Assert.IsType<WorkshopEditRejectedException>(error);
        Assert.Equal(WorkshopEditRejection.MalformedConnection, rejection.Reason);
        var (status, diagnostic) = Report(rejection);
        Assert.Equal("That cannot be connected.", status);
        Assert.Equal(WorkshopFaultKind.Rejection, diagnostic.Kind);
        Assert.Equal(typeof(WorkshopEditRejectedException).FullName, diagnostic.ExceptionType);
    }

    [Theory]
    [InlineData(WorkshopEditRejection.None)]
    [InlineData((WorkshopEditRejection)999)]
    public void ARejectionNeedsADeclaredReason(WorkshopEditRejection reason) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new WorkshopEditRejectedException(reason, "never shown"));

    // ArgumentException itself, its other subtypes and every state failure: none of them is a refused edit.
    [Theory]
    [InlineData(typeof(ArgumentException))]
    [InlineData(typeof(NullReferenceException))]
    [InlineData(typeof(IndexOutOfRangeException))]
    [InlineData(typeof(KeyNotFoundException))]
    [InlineData(typeof(FormatException))]
    [InlineData(typeof(ArgumentNullException))]
    [InlineData(typeof(ArgumentOutOfRangeException))]
    [InlineData(typeof(InvalidEnumArgumentException))]
    [InlineData(typeof(InvalidOperationException))]
    [InlineData(typeof(ObjectDisposedException))]
    public void AnyOtherExceptionTypeIsADefect(Type defect)
    {
        var error = defect == typeof(ObjectDisposedException)
            ? new ObjectDisposedException("Workshop")
            : (Exception)Activator.CreateInstance(defect)!;
        Assert.False(WorkshopUiFailure.IsRejection(error));
    }

    private static readonly Dictionary<string, Action> RuntimeDefects = new(StringComparer.Ordinal)
    {
        // A framework ArgumentException is a defect, not a refused edit.
        ["duplicate key"] = () => new Dictionary<int, int> { [1] = 1 }.Add(1, 2),
        ["empty sequence"] = () => _ = Array.Empty<int>().First(),
        ["collection modified"] = () => { var items = new List<int> { 1, 2 }; foreach (var item in items) items.Add(item); },
        ["missing key"] = () => _ = new Dictionary<int, int>()[1],
        ["index"] = () => _ = new List<int>()[0],
        ["null argument"] = () => ArgumentNullException.ThrowIfNull((object?)null, "part"),
    };

    public static TheoryData<string> RuntimeDefectNames() => new(RuntimeDefects.Keys);

    [Theory]
    [MemberData(nameof(RuntimeDefectNames))]
    public void ARuntimeFailureIsAWholeTypedFaultAndAFaultStatus(string name)
    {
        // Thrown by the runtime itself, so the exception carries a stack trace for the log line to include.
        var error = Record.Exception(RuntimeDefects[name]);
        Assert.NotNull(error);
        var (status, diagnostic) = Report(error);
        // The player reads what to do; the exception is in the diagnostics only.
        Assert.Equal("Something went wrong, and it was logged. Try again.", status);
        Assert.Equal(WorkshopFaultKind.Fault, diagnostic.Kind);
        Assert.Equal(FaultSite.UiHandler, diagnostic.Site);
        Assert.Equal(error.GetType().FullName, diagnostic.ExceptionType);
        Assert.Equal(error.ToString(), diagnostic.Detail);
    }

    // ----- the UI handlers route every caught exception through the classification -------------------------------

    private static string Root()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "CuriousContraptions.slnx"))) return directory.FullName;
        throw new InvalidOperationException("The repository root (CuriousContraptions.slnx) is not above the test output.");
    }

    private static bool Invokes(SyntaxNode node, string receiver, string method) =>
        node.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(invocation =>
            invocation.Expression is MemberAccessExpressionSyntax access &&
            access.Expression.ToString() == receiver && access.Name.Identifier.ValueText == method);

    [Fact]
    public void EveryUiCatchReportsThroughTheClassificationOrIsAFaultOrRethrows()
    {
        var violations = new List<string>();
        var ui = Path.Combine(Root(), "ui");
        foreach (var path in Directory.EnumerateFiles(ui, "*.cs").Where(path => Path.GetFileName(path) != "WorkshopUiFailure.cs").Order(StringComparer.Ordinal))
        {
            var cancellation = TestContext.Current.CancellationToken;
            var root = CSharpSyntaxTree.ParseText(File.ReadAllText(path), cancellationToken: cancellation).GetRoot(cancellation);
            if (Invokes(root, "diagnostics", "Rejection"))
                violations.Add($"{Path.GetFileName(path)}: logs a rejection without WorkshopUiFailure.Report");
            // Both read a stack frame that the published build does not have, so there they throw and hide what they report.
            if (Invokes(root, "GD", "PushError") || Invokes(root, "GD", "PushWarning"))
                violations.Add($"{Path.GetFileName(path)}: logs with GD instead of EngineLog.Error");
            foreach (var clause in root.DescendantNodes().OfType<CatchClauseSyntax>().Where(clause => !CatchReports(clause)))
                violations.Add($"{Path.GetFileName(path)}:{clause.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: {clause.CatchKeyword} neither reports nor rethrows");
        }
        // Every violation in full (an assertion on the collection truncates each entry).
        if (violations.Count > 0) Assert.Fail($"{violations.Count} UI catch violation(s):\n" + string.Join('\n', violations));
    }

    // A catch reports when it classifies (WorkshopUiFailure.Report), records a fault (Diagnostics.Fault) or rethrows.
    // Story 9R.0c's handler boundary also reports: it passes the caught exception to the same-type HandlerFailed, or logs
    // it whole with EngineLog.Error. Either one counts only when the caught exception itself is among its arguments.
    private static bool CatchReports(CatchClauseSyntax clause)
    {
        var caught = clause.Declaration?.Identifier.ValueText;
        bool PassesCaught(InvocationExpressionSyntax invocation) => !string.IsNullOrEmpty(caught) && invocation.ArgumentList.Arguments
            .Any(argument => argument.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(name => name.Identifier.ValueText == caught));
        var invocations = clause.Block.DescendantNodes().OfType<InvocationExpressionSyntax>().ToArray();
        return RefuseStartupReports(clause, caught) || Invokes(clause.Block, "WorkshopUiFailure", "Report") || Invokes(clause.Block, "Diagnostics", "Fault")
            || clause.Block.DescendantNodes().OfType<ThrowStatementSyntax>().Any(statement => statement.Expression is null)
            || invocations.Any(invocation => invocation.Expression is IdentifierNameSyntax { Identifier.ValueText: "HandlerFailed" } && PassesCaught(invocation))
            || invocations.Any(invocation => invocation.Expression is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "EngineLog" }, Name.Identifier.ValueText: "Error" }
                && PassesCaught(invocation));
    }

    // This one additional reporter is checked at its declaration, not accepted merely by its name.
    private static bool RefuseStartupReports(CatchClauseSyntax clause, string? caught)
    {
        if (string.IsNullOrEmpty(caught)) return false;
        var calls = clause.Block.Statements.OfType<ExpressionStatementSyntax>();
        if (!calls.Any(statement => statement.Expression is InvocationExpressionSyntax
            { Expression: IdentifierNameSyntax { Identifier.ValueText: "RefuseStartup" } } call
            && call.ArgumentList.Arguments.Count == 1
            && call.ArgumentList.Arguments[0].Expression is IdentifierNameSyntax argument
            && argument.Identifier.ValueText == caught)) return false;
        var owner = clause.Ancestors().OfType<ClassDeclarationSyntax>().FirstOrDefault();
        var reporters = owner?.Members.OfType<MethodDeclarationSyntax>()
            .Where(method => method.Identifier.ValueText == "RefuseStartup").ToArray();
        if (reporters is not [var reporter] || reporter.Modifiers.Count != 1
            || !reporter.Modifiers[0].IsKind(SyntaxKind.ProtectedKeyword)
            || reporter.ReturnType is not PredefinedTypeSyntax result || !result.Keyword.IsKind(SyntaxKind.VoidKeyword)
            || reporter.ParameterList.Parameters is not [var parameter]
            || parameter.Type is not IdentifierNameSyntax { Identifier.ValueText: "EngineProviderException" }) return false;
        return reporter.Body?.Statements.OfType<ExpressionStatementSyntax>()
            .Any(statement => PushesWholeParameter(statement.Expression, parameter.Identifier.ValueText)) == true;
    }

    private static bool PushesWholeParameter(ExpressionSyntax expression, string parameter) =>
        expression is InvocationExpressionSyntax
        { Expression: MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "EngineLog" },
            Name.Identifier.ValueText: "Error" } } call
        && call.ArgumentList.Arguments.Count == 1
        && IsWholeParameter(call.ArgumentList.Arguments[0].Expression, parameter);

    private static bool IsWholeParameter(ExpressionSyntax expression, string parameter) =>
        expression is InvocationExpressionSyntax
        { Expression: MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax receiver,
            Name.Identifier.ValueText: "ToString" } } whole
        && receiver.Identifier.ValueText == parameter && whole.ArgumentList.Arguments.Count == 0;

    [Theory]
    [InlineData("protected", "EngineLog.Error(failure.ToString());", "RefuseStartup(error);", true)]
    [InlineData("protected", "EngineLog.Error(failure.ToString());", "RefuseStartup(other);", false)]
    [InlineData("protected", "EngineLog.Error(failure.ToString());", "Other.RefuseStartup(error);", false)]
    [InlineData("protected", "", "RefuseStartup(error);", false)]
    [InlineData("protected", "EngineLog.Error(failure.Message);", "RefuseStartup(error);", false)]
    [InlineData("protected", "EngineLog.Error(other.ToString());", "RefuseStartup(error);", false)]
    [InlineData("private", "EngineLog.Error(failure.ToString());", "RefuseStartup(error);", false)]
    public void RefusalReporterRequiresTheExactProtectedBoundaryAndWholeCaughtException(
        string visibility, string report, string call, bool reports)
    {
        var source = $"class Workshop {{ {visibility} void RefuseStartup(EngineProviderException failure) {{ {report} }} " +
            $"void M() {{ try {{ }} catch (EngineProviderException error) {{ {call} }} }} }}";
        var cancellation = TestContext.Current.CancellationToken;
        var root = CSharpSyntaxTree.ParseText(source, cancellationToken: cancellation).GetRoot(cancellation);
        Assert.Equal(reports, CatchReports(Assert.Single(root.DescendantNodes().OfType<CatchClauseSyntax>())));
    }

    [Theory]
    [InlineData("try { } catch (Exception error) { HandlerFailed(nameof(M), error); }", true)]
    [InlineData("try { } catch (Exception error) { EngineLog.Error($\"failed: {error}\"); }", true)]
    [InlineData("try { } catch (Exception error) { Diagnostics.Fault(FaultSite.UiHandler, error); }", true)]
    [InlineData("try { } catch (Exception error) { _status.Text = WorkshopUiFailure.Report(error); }", true)]
    [InlineData("try { } catch (Exception) { throw; }", true)]
    [InlineData("try { } catch (Exception error) { HandlerFailed(nameof(M), other); }", false)]
    [InlineData("try { } catch (Exception error) { EngineLog.Error(\"failed\"); }", false)]
    [InlineData("try { } catch (Exception) { EngineLog.Error(\"failed\"); }", false)]
    [InlineData("try { } catch (Exception error) { GD.PushError($\"{error}\"); }", false)]
    [InlineData("try { } catch (Exception error) { Other.HandlerFailed(nameof(M), error); }", false)]
    [InlineData("try { } catch (Exception error) { _status.Text = error.Message; }", false)]
    public void TheCatchRuleAcceptsOnlyAReportOrTheHandlerBoundaryPassingTheCaughtException(string body, bool reports)
    {
        var cancellation = TestContext.Current.CancellationToken;
        var root = CSharpSyntaxTree.ParseText($"class Workshop {{ void M() {{ {body} }} }}", cancellationToken: cancellation).GetRoot(cancellation);
        Assert.Equal(reports, CatchReports(Assert.Single(root.DescendantNodes().OfType<CatchClauseSyntax>())));
    }
}
