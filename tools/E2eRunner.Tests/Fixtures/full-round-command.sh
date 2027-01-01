#!/bin/sh
# Stands in for git, dotnet, node and npm when a test runs full-round.sh; the name it is started by says which.
# STAND_IN is the folder for its records, FAILING_GIT_CALL the number of the git call that fails (0 for none), and ALREADY_PASSED the
# exit code of the test tool when it is asked whether the commit already passed (0 for yes, 3 for no).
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
    dotnet)
        # A build of a round that shares its processes with other builds fails here.
        if [ "$UseSharedCompilation $MSBUILDDISABLENODEREUSE" != "false 1" ]; then exit 1; fi
        case "$*" in
            --version) echo 10.0.403 ;;
            *--passed*) echo "asked $*" >> "$STAND_IN/steps"; exit "$ALREADY_PASSED" ;;
            build*) echo built >> "$STAND_IN/steps" ;;
            run*) echo "ran $*" >> "$STAND_IN/steps" ;;
        esac
        ;;
    node) echo v26.12.1 ;;
    npm) if [ "$*" = "run lint:check" ] && [ -f "$STAND_IN/finding" ]; then cat "$STAND_IN/finding"; exit 1; fi ;;
esac
