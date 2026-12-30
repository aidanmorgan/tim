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

cd "$(git rev-parse --show-toplevel)"
if [ -n "$(git status --porcelain)" ]; then
    echo "full-round: uncommitted changes in $PWD; commit the candidate first" >&2
    exit 2
fi

commit=$(git rev-parse HEAD)
records=$(cd "$(git rev-parse --git-common-dir)" && pwd -P)/tim-rounds
passed=$records/$commit.passed
if [ -f "$passed" ] && [ -z "$reason" ]; then
    echo "full-round: $commit already passed; not repeated"
    cat "$passed"
    exit 0
fi

toolchain=$HOME/.local/share/tim-toolchain
if [ -d "$toolchain/dotnet-10.0.403" ]; then
    export DOTNET_ROOT="$toolchain/dotnet-10.0.403"
    export PATH="$DOTNET_ROOT:$toolchain/node-v26.12.1-darwin-arm64/bin:$PATH"
fi
if [ "$(node --version)" != v26.12.1 ] || [ "$(dotnet --version)" != 10.0.403 ]; then
    echo "full-round: Node v26.12.1 and .NET SDK 10.0.403 are required; found $(node --version) and $(dotnet --version)" >&2
    exit 2
fi

# A repeat replaces the earlier result, so a failed repeat must not leave the old pass behind.
rm -f "$passed"
if command -v caffeinate >/dev/null 2>&1; then caffeinate -i -w $$ & fi

logs=$(cd "$(mktemp -d "${TMPDIR:-/tmp}/tim-round.XXXXXX")" && pwd -P)
export CSHARP_STATIC_GATE_BINLOGS="$logs"
echo "full-round: $commit in $PWD"
echo "logs: $logs"
[ -z "$reason" ] || echo "repeated because: $reason"
start=$(date +%s)

build() {
    npm ci --ignore-scripts --no-audit --no-fund --loglevel=error &&
    npm run lint:check &&
    dotnet workload list &&
    dotnet restore CuriousContraptions.slnx --nologo --disable-parallel -noAutoResponse &&
    dotnet build CuriousContraptions.slnx -c Debug --nologo --no-restore --no-incremental -p:PlaytestDiagnostics=true -noAutoResponse "-bl:$logs/playtest.binlog" &&
    dotnet build CuriousContraptions.slnx -c Debug --nologo --no-restore --no-incremental -noAutoResponse "-bl:$logs/solution.binlog" &&
    dotnet restore CuriousContraptions.web/CuriousContraptions.web.csproj --nologo --disable-parallel -noAutoResponse &&
    dotnet build CuriousContraptions.web/CuriousContraptions.web.csproj -c Debug --nologo --no-restore --no-incremental -p:WasmBuildOnlyAfterPublish=true -p:TwoDogAutoImport=false -noAutoResponse "-bl:$logs/web.binlog" &&
    dotnet build tools/anvil/CheckStagedTests.cs --nologo --no-incremental "-bl:$logs/check-staged-tests.binlog" &&
    dotnet build tools/anvil/VerifyPolicy.cs --nologo --no-incremental "-bl:$logs/verify-policy.binlog"
}
if ! build > "$logs/build.log" 2>&1; then
    echo "FAILED: lint or build"
    grep -E 'error|Error' "$logs/build.log" | head -20
    exit 1
fi

filter=$(dotnet run --project tools/E2eRunner --no-build -c Debug -- deferred-filter)
status=0
dotnet test CuriousContraptions.slnx -c Debug -f net10.0 --no-build --no-restore --nologo -noAutoResponse \
    --filter "$filter" -- RunConfiguration.TreatNoTestsAsError=true > "$logs/test.log" 2>&1 || status=$?

summary=$(grep -E '(Passed|Failed)! +- Failed: ' "$logs/test.log" || true)
minutes=$((($(date +%s) - start) / 60))
projects=$(printf '%s\n' "$summary" | grep -c 'Failed: ' || true)
skipped=$(printf '%s\n' "$summary" | grep -Ec 'Skipped: +[1-9]' || true)

echo "$summary"
echo "duration: $minutes min"
if [ "$status" -ne 0 ] || [ "$projects" -ne 5 ] || [ "$skipped" -ne 0 ]; then
    echo "FAILED: test exit $status, $projects of 5 projects reported, $skipped with skipped tests"
    grep -E '^ +Failed ' "$logs/test.log" | head -30 || true
    exit 1
fi
if [ "$(git rev-parse HEAD)" != "$commit" ] || [ -n "$(git status --porcelain)" ]; then
    echo "FAILED: the worktree changed during the round, so the result belongs to no commit"
    exit 1
fi

mkdir -p "$records"
{ echo "commit: $commit"; echo "$summary"; echo "duration: $minutes min"; echo "logs: $logs"; } > "$passed"
echo "PASSED: $commit"
