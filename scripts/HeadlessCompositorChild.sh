#!/bin/sh
# The child HiddenDesktop.ps1 runs inside a headless gamescope off Windows. gamescope exits 0
# whatever its child did, so the child's exit code is left in $CSVM_EXIT_FILE for the runner.
"$@"
code=$?
[ -n "$CSVM_EXIT_FILE" ] && echo "$code" > "$CSVM_EXIT_FILE"
exit "$code"
