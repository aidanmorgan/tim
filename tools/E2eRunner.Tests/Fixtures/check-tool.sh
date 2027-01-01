#!/bin/sh
# Stands in for every tool that the code check (tools/lint/check-tools.ts) and the Git hooks start; the name it is started by says which.
# STAND_IN is a folder. The script adds a line to "started" there: its folder, its CSHARP_STATIC_GATE_BINLOGS and
# CSHARP_STATIC_GATE_REPOSITORY, and its command.
# A shell file there with the tool's name gives the answer, and can use $clean, what the tool writes when it finds nothing.
# Without such a file the tool finds nothing.
name=$(basename "$0")
echo "$(basename "$(pwd -P)")|${CSHARP_STATIC_GATE_BINLOGS:-}${CSHARP_STATIC_GATE_REPOSITORY:+ $CSHARP_STATIC_GATE_REPOSITORY}|$name $*" >> "$STAND_IN/started"
clean=
tool=$name
case "$name $*" in
"ast-grep test "*) tool=ast-grep-tests ;;
"ast-grep "*) clean='[]' ;;
"tsc -p tsconfig.shipped.json "*) tool=shipped-types ;;
"tsc -p tools/e2e "*) tool=browser-types ;;
"oxlint --type-aware "*) tool=typed-lint clean='{"diagnostics":[],"number_of_files":1}' ;;
"oxlint "*) clean='{"diagnostics":[],"number_of_files":1}' ;;
"node tools/lint/strict-types.ts") tool=strict-types clean='Strict types: 3 projects, 0 findings.' ;;
"node tools/lint/maintainability.ts") tool=maintainability clean='Maintainability of 9 TypeScript files: 0 under the limit of 25.' ;;
"node tools/lint/unused-code.ts "*) tool=unused-code clean='{"issues":[]}' ;;
"depcruise "*) clean='{"summary":{"violations":[],"totalCruised":1}}' ;;
"dotnet run "*) tool=staged-tests ;;
"dotnet "*"/CodeGate.Tests.dll "*) tool=gate-tests clean='xUnit.net v3 In-Process Runner
{"$type":"test-class-starting","TestClassName":"CuriousContraptions.Tests.CSharpStaticGateTests"}
{"$type":"test-starting","TestUniqueID":"1","TestDisplayName":"Gate.First"}
{"$type":"test-passed","TestUniqueID":"1"}
{"$type":"test-class-starting","TestClassName":"CuriousContraptions.Tests.WorkshopUiFailureTests"}
{"$type":"test-starting","TestUniqueID":"2","TestDisplayName":"Gate.Second"}
{"$type":"test-passed","TestUniqueID":"2"}
{"$type":"test-assembly-finished","TestsFailed":0,"TestsNotRun":0,"TestsSkipped":0,"TestsTotal":2}' ;;
esac
if [ -f "$STAND_IN/$tool" ]; then . "$STAND_IN/$tool"; else echo "$clean"; fi
