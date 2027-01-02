#!/bin/sh
# Full local round, as docs/delivery-workflow.md#reproducible-local-verification defines it.
# Usage: full-round.sh [--again "<reason>"]
set -eu

reason=
if [ "${1:-}" = "--again" ]; then
    reason=${2:?"--again needs a reason"}
elif [ $# -gt 0 ]; then
    echo "usage: full-round.sh [--again \"<reason>\"]" >&2
    exit 2
fi

# No answer from git is not an empty answer. Call this only as `name=$(ask_git ...)` on a line of its own: there set -e ends the script.
ask_git() {
    git "$@" || { echo "FAILED: git $* gave no answer" >&2; exit 1; }
}

top=$(ask_git rev-parse --show-toplevel)
cd "$top"
changes=$(ask_git status --porcelain)
if [ -n "$changes" ]; then
    echo "full-round: uncommitted changes in $PWD; commit the candidate first" >&2
    exit 2
fi

commit=$(ask_git rev-parse HEAD)
shared=$(ask_git rev-parse --git-common-dir)
records=$(cd "$shared" && pwd -P)/tim-rounds

toolchain=$HOME/.local/share/tim-toolchain
if [ -d "$toolchain/dotnet-10.0.403" ]; then
    export DOTNET_ROOT="$toolchain/dotnet-10.0.403"
    export PATH="$DOTNET_ROOT:$toolchain/node-v26.12.1-darwin-arm64/bin:$PATH"
fi
# The builds of a round share no compiler server and no MSBuild process with other builds, and leave none behind.
export UseSharedCompilation=false MSBUILDDISABLENODEREUSE=1
if [ "$(node --version)" != v26.12.1 ] || [ "$(dotnet --version)" != 10.0.403 ]; then
    echo "full-round: Node v26.12.1 and .NET SDK 10.0.403 are required; found $(node --version) and $(dotnet --version)" >&2
    exit 2
fi

# Every test project of the solution; TestRoundTests compares this list with the solution.
set -- \
    CuriousContraptions.tests \
    tools/BundleElements.Tests \
    tools/CodeGate.Tests \
    tools/Coverage.Tests \
    tools/E2eRunner.Tests \
    tools/WorkerAotGuard.Tests

[ -z "$reason" ] || set -- --again "$reason" "$@"

# Asked before the builds, so a second call on a commit that passed costs seconds. With --again the tool notes the repeat here and says no:
# whatever ends this round, no earlier pass counts after it. Only its no (3) starts the builds; without an answer an earlier pass may still count.
answer=0
dotnet run --project tools/TestRound -c Debug -- --passed --full-round "$commit" "$@" || answer=$?
if [ "$answer" -eq 0 ]; then
    echo "PASSED: $commit, by the earlier run above; not repeated"
    exit 0
elif [ "$answer" -ne 3 ]; then
    echo "FAILED: the test tool did not say whether $commit already passed; it ended with $answer"
    exit 1
fi

if command -v caffeinate >/dev/null 2>&1; then caffeinate -i -w $$ & fi

logs=$(cd "$(mktemp -d "${TMPDIR:-/tmp}/tim-round.XXXXXX")" && pwd -P)
export CSHARP_STATIC_GATE_BINLOGS="$logs"
echo "full-round: $commit in $PWD"
echo "logs: $logs"
start=$(date +%s)

# The solution build also lets Godot import the game's files: every class of CuriousContraptions.tests first starts the Workshop, which loads
# imported icons.
build() {
    npm ci --ignore-scripts --no-audit --no-fund --loglevel=error &&
    npm run lint:check &&
    dotnet workload list &&
    dotnet restore CuriousContraptions.slnx --nologo --disable-parallel -noAutoResponse &&
    dotnet build CuriousContraptions.slnx -c Debug --nologo --no-restore --no-incremental -noAutoResponse "-bl:$logs/solution.binlog" &&
    dotnet build CuriousContraptions.Playtest.slnf --no-dependencies -c Debug --nologo --no-restore --no-incremental -p:PlaytestDiagnostics=true -noAutoResponse "-bl:$logs/playtest.binlog" &&
    dotnet restore CuriousContraptions.web/CuriousContraptions.web.csproj --nologo --disable-parallel -noAutoResponse &&
    dotnet build CuriousContraptions.web/CuriousContraptions.web.csproj -c Debug --nologo --no-restore --no-incremental -p:WasmBuildOnlyAfterPublish=true -p:TwoDogAutoImport=false -p:TwoDogExportPack=false -noAutoResponse "-bl:$logs/web.binlog" &&
    dotnet build tools/anvil/CheckStagedTests.cs --nologo --no-incremental "-bl:$logs/check-staged-tests.binlog" &&
    dotnet build tools/anvil/VerifyPolicy.cs --nologo --no-incremental "-bl:$logs/verify-policy.binlog"
}
if ! build > "$logs/build.log" 2>&1; then
    echo "FAILED: lint or build"
    # The code check says its findings in one line of JSON.
    grep -E '"ok":false|error|Error' "$logs/build.log" | head -20
    exit 1
fi

status=0
dotnet run --project tools/TestRound -c Debug -- --processes 4 --logs "$logs/tests" --times "$records/test-times.json" \
    --full-round "$commit" "$@" > "$logs/test.log" 2>&1 || status=$?

minutes=$((($(date +%s) - start) / 60))
cat "$logs/test.log"
echo "duration: $minutes min"
if [ "$status" -ne 0 ]; then
    echo "FAILED: the test round ended with $status"
    exit 1
fi
commit_now=$(ask_git rev-parse HEAD)
changes=$(ask_git status --porcelain)
if [ "$commit_now" != "$commit" ] || [ -n "$changes" ]; then
    echo "FAILED: the worktree changed during the round, so the result belongs to no commit"
    exit 1
fi
echo "PASSED: $commit"
