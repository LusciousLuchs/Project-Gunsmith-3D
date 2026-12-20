#!/bin/bash
# Runs the C# core on every reference case in Tests/ref and compares it with the C++ output saved there.
# Usage: tools/compare_ref.sh [json|rel|trace] (default: all three). Prints SAME or DIFF per case.
cd "$(dirname "$0")/../Tests" || exit 1
dotnet build -c Release -v q 2>&1 | grep -E " error " | sort -u | head -20
kinds=${1:-"json rel trace"}
same=0; diff=0
for kind in $kinds; do
  for f in ref/*.$kind; do
    [ -e "$f" ] || continue
    key=$(basename "$f" .$kind); key=${key/_/:}
    out=$(timeout 600 dotnet run -c Release --no-build -- ref $kind "$key" 2>&1)
    if [ "$out" == "$(cat "$f")" ]; then same=$((same+1)); echo "SAME $kind $key"
    else diff=$((diff+1)); echo "DIFF $kind $key: $(diff <(echo "$out") "$f" | head -3 | tr '\n' ' ')"; fi
  done
done
echo "$same same, $diff different"
