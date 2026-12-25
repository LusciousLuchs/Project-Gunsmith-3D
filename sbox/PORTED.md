# What the s&box port has caught up with

The nightly task ("Port new PolyGun features to s&box") reads and updates this file. `tools/port_status.sh` lists what
the game has gained since the commit below. How to port is in `PORTING.md`.

Game branch: claude/gunsmith-3d-artifact-nvt3e6
Ported up to: a417549d2d62e388a149065f957345d1eb061b61

## Rules for a run

- Port oldest release first. Move `Ported up to` only past commits whose in-scope changes are all ported and checked.
- In scope: the whole designer, the test bench, Pose and animations (on our own mannequin), career mode and its range.
- Out of scope (the owner's): the character maker, the level editor and our maps, the renderer, multiplayer, the
  installer and updater. List what was skipped for that reason under the release in the log below.
- Changes that need the owner's choice go under Questions, not into the code.

## Gaps left from earlier (one a run, only when the game has nothing new)

- [ ] Range demonstration: explosive rounds go off, and bullets go through thin wood.
- [ ] Range demonstration: a gun too heavy for the shoulder is set on a tripod (now: an unseen rest).
- [ ] Range demonstration: hands and arms on the gun (the pose mannequin's).
- [ ] Tutorials: the Wiggle steps and the range lessons left out so far.

## Questions for the owner

None.

## Log

- Before 0.10.31-alpha's last commit: ported by hand, with career mode on foot, the range demonstration and ID photos. Most of
  0.10.31 (powders, cases, bursts) is already in; its final commit still has to be compared.
