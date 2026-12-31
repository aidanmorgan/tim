#!/bin/sh
# Stands in for git, dotnet, node and npm when a test runs full-round.sh; the name it is started by says which.
# STAND_IN is the folder for its records, and FAILING_GIT_CALL the number of the git call that fails (0 for none).
case "$(basename "$0")" in
    git)
        echo "$*" >> "$STAND_IN/git-calls"
        if [ "$(grep -c '' "$STAND_IN/git-calls")" -eq "$FAILING_GIT_CALL" ]; then exit 128; fi
        case "$*" in
            "rev-parse --show-toplevel") pwd ;;
            "rev-parse --git-common-dir") echo "$STAND_IN" ;;
            "rev-parse HEAD") echo candidate ;;
        esac
        ;;
    dotnet) if [ "$1" = --version ]; then echo 10.0.403; fi ;;
    node) echo v26.12.1 ;;
esac
