#!/usr/bin/env bash
# What the game has gained since the s&box port last caught up (sbox/PORTED.md). Prints UP TO DATE, or the commits and
# the changed files the port cares about. Run it anywhere inside the repository.
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
field() { sed -n "s/^$1: *//p" sbox/PORTED.md | head -1; }
branch=$(field "Game branch"); from=$(field "Ported up to")
deep=(); [ "$(git rev-parse --is-shallow-repository)" = true ] && deep=(--unshallow)
git fetch -q "${deep[@]}" origin "+refs/heads/$branch:refs/remotes/origin/$branch"
to=$(git rev-parse "origin/$branch")
git merge-base --is-ancestor "$from" "$to" || { echo "ERROR: $from is not in $branch's history"; exit 1; }
# not ported: the character maker, level editor, maps' drawing, renderer, updater
skip=(':!src/gfx2' ':!src/app/npcedit.*' ':!src/ui/panel_npc.cpp' ':!src/app/mapedit.*' ':!src/ui/panel_map.cpp' ':!src/app/mapgfx.*' ':!src/app/updater.*')
files=$(git diff --stat=110 "$from" "$to" -- src "${skip[@]}")
if [ -z "$files" ]; then echo "UP TO DATE ($to)"; exit 0; fi
echo "NEW since $from (game now at $to):"
git log --reverse --format='  %h %s' "$from..$to" -- src
echo; echo "$files"
