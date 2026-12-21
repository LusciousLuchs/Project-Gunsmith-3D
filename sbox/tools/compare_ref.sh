#!/bin/bash
# Runs the C# core on every reference case in Tests/ref and compares it with the C++ output saved there.
# Usage: tools/compare_ref.sh [json|rel|trace|career] (default: all four). Prints SAME or DIFF per case.
cd "$(dirname "$0")/../Tests" || exit 1
dotnet build -c Release -v q 2>&1 | grep -E " error " | sort -u | head -20
kinds=${1:-"json rel trace career"}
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
# blueprints saved by the game (older formats too): loaded and saved again must give what the C++ gives
if [[ "$kinds" == *json* ]]; then
  for f in ref/blueprints/*.in.json; do
    [ -e "$f" ] || continue
    out=$(timeout 600 dotnet run -c Release --no-build -- ref json "$f" 2>&1)
    exp="${f%.in.json}.out.json"
    if [ "$out" == "$(cat "$exp")" ]; then same=$((same+1)); echo "SAME blueprint $(basename "$f")"
    else diff=$((diff+1)); echo "DIFF blueprint $(basename "$f"): $(diff <(echo "$out") "$exp" | head -3 | tr '\n' ' ')"; fi
  done
fi
# career mode: 60 days played by a fixed script from a seed (ref/career_<seed>.txt)
if [[ "$kinds" == *career* ]]; then
  for f in ref/career_*.txt; do
    [ -e "$f" ] || continue
    seed=$(basename "$f" .txt); seed=${seed#career_}
    out=$(timeout 600 dotnet run -c Release --no-build -- ref career "$seed" 2>&1)
    if [ "$out" == "$(cat "$f")" ]; then same=$((same+1)); echo "SAME career $seed"
    else diff=$((diff+1)); echo "DIFF career $seed: $(diff <(echo "$out") "$f" | head -3 | tr '\n' ' ')"; fi
  done
fi
echo "$same same, $diff different"
