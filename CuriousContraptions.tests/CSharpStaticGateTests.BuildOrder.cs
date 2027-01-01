using System.Collections;
using Microsoft.Build.Framework;

namespace CuriousContraptions.Tests;

/// <summary>
/// The build-order guard. One build may ask for a project many times, from many projects, in parallel. The gate builds pass or
/// fail by luck when two of those requests can touch the same output folder in either order, so this reads who asked for what
/// from the binary logs and refuses the possibility, even in a log whose own order happened to work.
/// </summary>
public sealed partial class CSharpStaticGateTests
{
    [Flags]
    private enum FolderWork { None = 0, Restore = 1, Clean = 2, Build = 4 }

    /// <summary>One MSBuild task call: the project run that made it, and the task within that run. A run executes its tasks one
    /// after another, while the projects of one task call may run in parallel.</summary>
    private readonly record struct BuildCall(int Run, int Task);

    /// <summary>One request for work in an output folder: the project instance asked, the instance that asked, and the calls
    /// that lead from the start of the build to the request.</summary>
    private sealed record FolderRequest(string Folder, int Instance, string Requester, int RequesterInstance, FolderWork Work, BuildCall[] Calls)
    {
        /// <summary>Whether MSBuild may run both requests at once or in either order: they part within one parallel call, not
        /// between two steps of one project run.</summary>
        public bool IsUnorderedWith(FolderRequest other)
        {
            var (first, second) = Calls.Zip(other.Calls).FirstOrDefault(pair => pair.First != pair.Second);
            return first == second || first.Run != second.Run;
        }
    }

    private static FolderWork WorkOf(string targetNames)
    {
        if (targetNames.Length == 0) return FolderWork.Build; // a project reference asks for the default target
        var work = FolderWork.None;
        foreach (var target in targetNames.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            work |= target switch
            {
                "Restore" => FolderWork.Restore,
                "Clean" => FolderWork.Clean,
                "Build" => FolderWork.Build,
                "Rebuild" => FolderWork.Clean | FolderWork.Build,
                _ => FolderWork.None,
            };
        return work;
    }

    /// <summary>The two ways one build can write a folder in an order nothing fixes, for requests listed in log order.</summary>
    private static IEnumerable<string> BuildOrderViolations(IReadOnlyList<FolderRequest> requests)
    {
        foreach (var folder in requests.GroupBy(request => request.Folder, StringComparer.Ordinal))
        {
            // MSBuild builds an instance once, so a build that comes before the instance's clean is deleted and not repeated.
            // Whoever asks for the build must therefore have asked for the clean first, as an SDK project reference does.
            foreach (var instance in folder.GroupBy(request => request.Instance).Where(group => group.Any(request => request.Work.HasFlag(FolderWork.Clean))))
            {
                var cleaners = new HashSet<int>();
                foreach (var request in instance)
                {
                    if (request.Work.HasFlag(FolderWork.Clean)) cleaners.Add(request.RequesterInstance);
                    else if (request.Work.HasFlag(FolderWork.Build) && !cleaners.Contains(request.RequesterInstance))
                        yield return $"{folder.Key}: {request.Requester} asks for its build without its clean, so another project's clean can delete that build";
                }
            }
            // Two instances share nothing in MSBuild, and a restore rewrites what a build reads, so neither may overlap.
            var separate = folder.SelectMany(first => folder.Where(second => second.Instance != first.Instance ||
                (first.Work.HasFlag(FolderWork.Restore) && !second.Work.HasFlag(FolderWork.Restore))), (first, second) => (first, second));
            foreach (var (first, second) in separate.Where(pair => pair.first.IsUnorderedWith(pair.second)))
                yield return $"{folder.Key}: the {first.Work} asked for by {first.Requester} can overlap the {second.Work} asked for by {second.Requester}";
        }
    }

    private static List<FolderRequest> ReplayFolderRequests(string binlog)
    {
        var folders = new Dictionary<int, string>();
        var runs = new Dictionary<int, (int Instance, string Project, BuildCall[] Calls)>();
        var requests = new List<FolderRequest>();
        ReplayBuildLog(binlog, raised =>
        {
            if (raised is ProjectEvaluationFinishedEventArgs { Properties: { } properties, BuildEventContext: { } evaluation } evaluated)
            {
                var output = properties.Cast<DictionaryEntry>()
                    .FirstOrDefault(property => string.Equals((string)property.Key, "IntermediateOutputPath", StringComparison.OrdinalIgnoreCase)).Value as string;
                if (!string.IsNullOrEmpty(output)) // the SDK's value mixes both separators
                    folders[evaluation.EvaluationId] = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(evaluated.ProjectFile) ?? "", output.Replace('\\', '/')));
            }
            if (raised is not ProjectStartedEventArgs { BuildEventContext: { } context } started) return;
            var project = started.ProjectFile ?? "";
            if (started.ParentProjectBuildEventContext is not { } call || !runs.TryGetValue(call.ProjectContextId, out var parent))
            {
                runs[context.ProjectContextId] = (context.ProjectInstanceId, project, []);
                return; // the command line's own requests, which come one after another
            }
            BuildCall[] calls = [.. parent.Calls, new(call.ProjectContextId, call.TaskId)];
            runs[context.ProjectContextId] = (context.ProjectInstanceId, project, calls);
            var work = WorkOf(started.TargetNames ?? "");
            if (work == FolderWork.None || parent.Project == project) return; // a project's calls to itself are its own steps
            if (!folders.TryGetValue(context.EvaluationId, out var folder))
                throw new InvalidDataException($"{binlog}: no output folder was logged for {project}, which {parent.Project} asks to {work}.");
            requests.Add(new(folder, context.ProjectInstanceId, Path.GetFileName(parent.Project), parent.Instance, work, calls));
        });
        return requests;
    }

    [Fact]
    public void EveryOutputFolderIsWrittenInAnOrderTheBuildFixes()
    {
        var violations = new List<string>();
        // A project that each build must hold proves that the replay read this build's requests. The PLAYTEST build leaves the references out.
        foreach (var (name, project) in new[]
        {
            ("solution.binlog", "CuriousContraptions.Abstractions"), ("playtest.binlog", "CuriousContraptions.Animation.Worker"),
            ("web.binlog", "CuriousContraptions.Abstractions"),
        })
        {
            var requests = ReplayFolderRequests(Path.Combine(BinlogDirectory, name));
            if (!requests.Any(request => request.Work.HasFlag(FolderWork.Build) && request.Folder.Contains($"/{project}/obj/", StringComparison.Ordinal)))
                violations.Add($"{name}: no build request for {project} was read");
            violations.AddRange(BuildOrderViolations(requests).Distinct(StringComparer.Ordinal).Select(violation => $"{name}: {violation}"));
        }
        AssertNone(violations);
    }

    public enum BuildOrderCase
    {
        ReferenceCleansThenBuilds, NestedBuildWithoutClean, NestedBuildInAnotherInstance, NestedRestore,
        SeparateFolders, LaterStepOfOneProject,
    }

    // A solution (run 1) asks for the user and the tool in one parallel call; the user (run 2) then asks for the tool itself.
    [Theory]
    [InlineData(BuildOrderCase.ReferenceCleansThenBuilds, false)]
    [InlineData(BuildOrderCase.NestedBuildWithoutClean, true)]
    [InlineData(BuildOrderCase.NestedBuildInAnotherInstance, true)]
    [InlineData(BuildOrderCase.NestedRestore, true)]
    [InlineData(BuildOrderCase.SeparateFolders, false)]
    [InlineData(BuildOrderCase.LaterStepOfOneProject, false)]
    public void TheBuildOrderRuleFindsEachUnorderedWrite(BuildOrderCase which, bool refused)
    {
        const string tool = "/tool/obj/Debug/";
        BuildCall solution = new(1, 1), firstStep = new(2, 1), secondStep = new(2, 2);
        FolderRequest FromSolution() => new(tool, 20, "All.slnx", 1, FolderWork.Clean | FolderWork.Build, [solution]);
        FolderRequest FromUser(FolderWork work, BuildCall step, int instance = 20, string folder = tool) =>
            new(folder, instance, "User.csproj", 10, work, [solution, step]);
        FolderRequest[] requests = which switch
        {
            BuildOrderCase.ReferenceCleansThenBuilds => [FromUser(FolderWork.Clean, firstStep), FromUser(FolderWork.Build, secondStep), FromSolution()],
            BuildOrderCase.NestedBuildWithoutClean => [FromSolution(), FromUser(FolderWork.Build, firstStep)],
            BuildOrderCase.NestedBuildInAnotherInstance => [FromSolution(), FromUser(FolderWork.Build, firstStep, instance: 21)],
            BuildOrderCase.NestedRestore => [FromSolution(), FromUser(FolderWork.Restore, firstStep)],
            BuildOrderCase.SeparateFolders => [FromSolution(), FromUser(FolderWork.Build, firstStep, instance: 21, folder: "/tool/obj/Release/")],
            BuildOrderCase.LaterStepOfOneProject =>
                [FromUser(FolderWork.Build, firstStep), FromUser(FolderWork.Restore | FolderWork.Build, secondStep, instance: 21)],
            _ => throw new ArgumentOutOfRangeException(nameof(which), which, "Unknown build-order case."),
        };

        Assert.Equal(refused, BuildOrderViolations(requests).Any());
    }
}
