#!/bin/sh
# Stands in for every tool that the code check (tools/lint/check-tools.ts) and the Git hooks start; the name it is started by says which.
# STAND_IN is a folder. The script adds a line to "started" there: its folder, its CSHARP_STATIC_GATE_BINLOGS and
# CSHARP_STATIC_GATE_REPOSITORY, and its command.
# A shell file there with the tool's name gives the answer. Without one the tool finds nothing.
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
"dotnet test "*) tool=gate-tests ;;
esac
if [ -f "$STAND_IN/$tool" ]; then . "$STAND_IN/$tool"; else echo "$clean"; fi
