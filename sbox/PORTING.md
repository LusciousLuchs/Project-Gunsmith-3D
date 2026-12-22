# PolyGun on s&box: porting rules

The C++ game (`src/`) is translated to C# here. **`Code/Core`** is the game itself in plain C#: designs, cartridges,
part geometry, the physics, animations. It never uses `Sandbox` types, so it also builds outside s&box: `Tests/` compiles
it with the .NET SDK and runs the checks (`cd sbox/Tests && dotnet run -c Release`). **`Code/Game`** is the s&box side:
components, input, UI and meshes, with `using Sandbox;` at the top of each file. s&box draws, lights and networks; maps
come from Hammer and people from s&box's own player models.

What's ported (the owner's): the whole designer (every tool and panel, the test bench) and career mode (its core as it
is; the shop on foot built on s&box maps, with our stations, counter, door and computer as components). Pose and the
animations use a generic posable mannequin of our own, not s&box's player model. Not ported: the character maker, our
level editor and maps, the renderer, multiplayer. The Neon city career is gone from the game (energy weapons are for
the sandbox only), so it isn't ported.

The translation is close to line for line, so a change in one game can be carried to the other, and the C# can be
checked against the C++ (the same blueprints, the same shots).

## Names and layout

- One C# file per C++ file (or a few for a big one), under `Code/Core`, named after it in PascalCase:
  `design.cpp` becomes `Design.cs`, plus `Design.Json.cs` and so on.
- Everything is in `namespace PolyGun;` (file-scoped).
- **Names stay exactly as in C++**: fields, functions, parameters, enum values (`b.thick`, `syncBarrels(d)`,
  `sim::run` becomes `sim.run`). Don't rename to C# style. C# keywords get an `@` (`@fixed`, `@base`, `@params`, `@object`,
  `@ref`, `@out`, `@in`, `@lock`, `@checked`, `@event`, `@operator`, `@string`, `@default`, `@const`).
- **Free functions** go in `public static partial class G` (global, imported everywhere by `global using static PolyGun.G;`).
- A **C++ namespace** becomes `public static partial class <namespace>` with the same lowercase name (`sim`, `carve`,
  `ammo`, `muzzle`, `heat`, `csg`, `fit`, `mounts`, `actlessons`, `esound`). Its types are nested inside it (`sim.Sim`,
  `sim.Malf`, `carve.Slice`). Files inside it start with `using static PolyGun.sim;` (or whichever it is) so its members are
  in scope unqualified, as they are inside the C++ namespace. Callers outside write `sim.run(S, dt)`.
- **File-local C++** (`static` functions and variables, anonymous namespaces, function-level `static` locals) goes in a
  `file static class L { ... }` at the bottom of the same C# file and is called as `L.name(...)`. `file` types can share the
  name `L` across files. Function-level static locals (caches) become static fields of `L`.
- Keep the C++ comments (they are the documentation). Short ones can stay as they are; long ones may be trimmed, but
  keep the "(0.x.y, the owner's...)" history and any measured numbers.

## Types

- **`V2`** is in `G.cs`. Build one with `new V2(x, y)`. `{a, b}` in C++ means `new V2(a, b)`.
- A C++ struct with **no containers** (no `std::vector`, `std::map`, `std::set`, arrays, or members that have them)
  becomes a **C# `struct`**. Give it `public X() { }` when it has field initializers, so `new X()` sets the defaults.
  `default(X)`, `new X[n]` and `resize(list, n)` do **not** run initializers: use `new X()`, `arrayOf(n, () => new X())`
  or `resize(list, n, () => new X())`. Elements of a `List<struct>` can't be changed in place (`list[i].w = 1` won't
  compile): copy, change and put it back (`var c = list[i]; c.w = 1; list[i] = c;`), or keep it in an array.
- A C++ struct **with containers or fixed arrays** becomes a **`public record class X : ICloneable<X>`** with
  an explicit `X ICloneable<X>.Clone()` (C# forbids a record member named `Clone`, error CS8859; `G.Clone` is an
  extension, so `x.Clone()` still reads as in C++ and returns null for null): `var c = this with { };` (copies every field, shallowly) then deep-copies each container and each
  record-class member (`c.pts = copyList(pts); c.carves = copyList(carves); c.barrel = barrel.Clone();` and so on). Every new
  field holding a container must be added to `Clone()`. (s&box forbids `MemberwiseClone`; records copy themselves without it.)
- **Copies.** C++ copies these by value; C# shares them. Whenever the C++ makes a copy of a record class (a local
  declared without `&` from an existing value, a by-value parameter that is changed, a member assigned from another
  object, a vector of them copied), call `.Clone()` (or `cloneList(list)` for `std::vector<Record>`, `copyList(list)` for
  `std::vector<struct or primitive>`). `const X&` and `X&` are plain references: no clone. A function returning a new value
  needs no clone. When unsure, clone: it is only slower.
- Records compare by value with `==`. To ask "the same object", as C++ does with pointers, use `ReferenceEquals(a, b)`.
- `std::vector<T>` -> `List<T>`. `std::map<std::string, T>` -> `SortedDictionary<string, T>` made with `newMap<T>()`
  (ordinal order, as C++). `std::map<int, T>` -> `SortedDictionary<int, T>`. `std::set<std::string>` -> `newSet()`.
  `std::unordered_map` -> `Dictionary`. `std::pair` -> a value tuple `(A a, B b)`. Fixed arrays `double g[6]` ->
  `double[] g = new double[6]`. `std::array<T, N>` likewise.
- Enums: `enum class X` -> `public enum X`. Arithmetic on them needs casts as in C++.
- Pointers: a `T*` that may be null -> a reference that may be null (record classes), or an index (into a vector), or
  `ref`. `T&` out-parameters -> `ref` (or `out` when only written). `std::function` -> `Func<>`/`Action<>`.
- `unsigned` -> `uint`, `unsigned long long` -> `ulong`; integer overflow wraps as in C++ (C# is unchecked by default).
  `size_t` loops -> `int`.
- `std::string` -> `string` (immutable: `s += x` is fine). `s.empty()` -> `empty(s)`, `s.size()` -> `s.Length`,
  `std::string::npos` -> `-1` with `find(s, x)`, `substr(s, pos, len)`.

## Behaviour that has to match

- Use the helpers in `G.cs`, never `Math.Clamp/Math.Max/Math.Min/Math.Round` directly: `clamp`, `max`, `min`, `round`,
  `lround`, `hypot`, `fmod` behave as C++'s (`std::max` picks by `<`, `std::round` rounds halves away from zero,
  `std::clamp` doesn't throw).
- `printf`/`snprintf`/`TextFormat` -> `sprintf("%.1f mm", v)`: keep the C format strings as they are. It always writes a
  dot for decimals. Don't use `$"..."` or `ToString()` for numbers the player reads or files store.
- `std::mt19937` + `std::uniform_real_distribution` -> `Mt19937` (`uniform(a, b)`, `uniformInt(a, b)`): the same numbers
  as C++. Hand-written xorshift generators stay as written with `uint` maths.
- JSON (nlohmann) -> `Json` (`Json.cs`): `j["k"] = v`, `j.contains("k")`, `j["k"].getDouble()`, `j.value("k", def)`,
  `opt<double>(j, "k", def)`, `Json.array()`, `Json.@object()`, `j.push_back(x)`, `foreach (var x in j)`, `j.items()`,
  `j.dump()` / `j.dump(2)`, `Json.parse(text)` (throws `JsonError`) or `Json.parse(text, false)` (`is_discarded()`).
  Objects keep sorted keys, as nlohmann's do.
- Files: never `System.IO.File` (s&box forbids it). Use `G.files` (`read`, `write`, `exists`, `list`...), which the host
  sets. `std::filesystem` path work -> string work with '/'.
- No threads, `unsafe`, pointers, reflection or `MemberwiseClone` in `Code/Core` (s&box's rules). Work the C++ did on a
  thread runs in line here; the s&box side may move it off the main thread.
- Exceptions: `try { } catch (...) { }` -> `catch (Exception)`.

## Checking

`sbox/Tests` builds `Code/Core` with the .NET 8 SDK. Every translated file must build with no errors. Tests compare against
the C++: the same blueprints load to the same values, the example guns fire and cycle with the same results.

## Checking against s&box's code rules

s&box refuses game code that uses parts of .NET outside its allow list. `tools/sboxcheck` reads that list from the
engine's own rule files and checks every framework type, method and field the compiled core uses:

    cd tools/sboxcheck/core && dotnet build -c Release && cd ..
    dotnet run -c Release -- <sbox engine>/Sandbox.Compiling/Compiler/Access/Rules core/bin/Release/net8.0/PolyGunCore.dll

It should print "Nothing s&box would refuse." (Array.Clone and MemberwiseClone are the usual offenders: copy with
`ToArray()` or a constructor.)

`$"..."` text is allowed: s&box checks the source, and C# only turns it into `DefaultInterpolatedStringHandler` calls
afterwards, so the checker skips those calls.

## The s&box side (Code/Game)

`scenes/designer.scene` holds a camera and one object with `PolyGun.Workshop` and a `ScreenPanel`. `Workshop` is the
designer and test bench in one: `Doc` (the design, blueprints, history; `Commit` is app.cpp's commit), `Bench` (bench.cpp,
input.cpp: R in the original order, B, loose rounds, the hand), `GunView` (each part's mesh from `partmesh.buildPartMesh`
as an s&box model, placed by `renderList`; rounds from the same lathe profiles as render.cpp), `Hud` (panels built in
code; the 3D view is a full-screen panel that takes the mouse, the bar and cards sit on top), `Space` (design mm and
drawing units to s&box inches: x forward, y left, z up). Files go through `DataFiles` (s&box's data folder): Blueprints,
Energy weapons, Attachments, Rounds, autosave.json.

Firing: the bench's events (bench.cpp stepSim) go to `Sounds` (audio.cpp: the owner's recordings, copied as they are
from `assets/sounds` into `Assets/sounds`, which s&box compiles itself; the made-up thump, echo and clicks built as PCM
sounds) and `BenchFx` (render.cpp's muzzle flash in `materials/polygun/flash.vmat`, unlit and added on; smoke in
`smoke.vmat`; cases thrown by guns that feed the simple way; a bench top at the height loose rounds lie on). The bench
also runs the original's `tidy` each frame (spent cases go after 10 s).

Building tools: `Building.cs` (class `Building`: `Build` is the career's) holds the work (faces.cpp push/pull: `FaceAt` classifies a picked surface by its normal,
`Push.Begin/Apply/Snap`; editor.cpp's new shapes `Block/Rod/Disc/Barrel` and joints `Pin/Track/Spring`; carvetool.cpp
`Hole/SizeHole`), with no s&box types, so the run checks it. `Workshop.Tools.cs` drives it from the mouse: `GunView.Pick`
gives the surface's direction, a push follows the mouse along the face's direction on screen (`PointToScreenPixels`),
up is out for a face looking at you; new shapes are drawn on the plane through the middle (design z 0), as in the
original. Drafts and lit faces are `DebugOverlay` lines. The rail and option strip are in `Hud`. Not yet: typed
numbers, turning a square hole before it's cut, the Outline, Knife, Mirror, Engrave, Rail and Mount tools, corners.

Joints in the view (`Workshop.Joints.cs`, render.cpp's joint drawing): pins (rings at their ends, heads), coil springs
(a helix, bowed on the bench when buckled; their own guide rods), leaf springs, tracks (faint unless theirs is picked,
with the rider's line) and magazine wells (dashed), as `DebugOverlay` lines; on the bench only pins and springs, riding
on their parts (`sim.designToWorld`). In Move a click within 9 px of a joint's dot or line picks it (`selJoint`, its
panel opens); its dots drag (a pin's pivot, a spring's ends, a track's points and rider spot, a well's ends) on the
0.5 mm grid unless Alt, one undo step on release.

The side panel: `Im` (Im.cs) gives the original's Dear ImGui panels an immediate style over s&box's retained panels:
each frame the panel code calls widgets in order, a widget is found again by its id (ImGui's "Text##id" and
"Text###id" rules), widgets not called are deleted, a click or typed value comes back from the call on the next frame.
Numbers drag by their name or take typed text (`Units.TryParse`: "3/8 in", "12 + 0.5"). `PanelTab` (LookPanel.cs) is
the base of each tab: set `edited`, and it commits (one undo step) unless a number is being dragged (then `Touch`).
`DesignPanel` holds the tabs: Part (`PartPanel` for a part, `JointPanel` for a joint), Look (`LookPanel`), Operation
(`OperationPanel`: firing, feeding, the magazine, the bolt; Energy for an energy weapon), Parts (`OutlinePanel`),
Layers (`LayersPanel`). Parts look like their material (`Looks.cs`: setSurfaceFor's metalness and roughness, the
built-in finishes copied from `assets/textures` into `Assets/textures/finishes`, the player's pictures from the
Textures folder) through three base materials in `materials/polygun` (plain, see-through, glowing) copied per look.
s&box's standard shader reads one Normal texture: a hemi-octahedral normal in rg, roughness in b raised to
`RoughnessScaleFactor` (an exponent, not a scale: the first port set it to the roughness over a packed 1, so every
part drew fully rough). `Relief.cs` makes that texture at run time per picture, Relief slider and roughness: the level
texel's blue is `Relief.BASE` 0.2 and the material's exponent `Relief.Exponent(r)` = ln r / ln 0.2 (0..2 for r >= 0.04),
so a part's roughness comes out exactly; the bumps from `textures/finishes/<id>_h.png` (copied from assets/textures;
the owner's three and player pictures from brightness, blurred, stretched, as usertex.cpp) at the RELIEF depths of
embed_textures.py x bump/0.5, hollows rougher by 0.3 min(1, 2 bump) (the original's hR); every mip level packed here.
`Models.UvTangent` gives each corner its tangent along u, w = -1 where cross(normal, tangent) runs along v: the shader
turns the map's y against the bitangent ("positive Y down"), so the map's y runs down the picture. GameRun's `looks`
group checks it the way the shader reads it (bumps raised with the picture either way round, roughness exact). The
height pictures and these materials are listed in the project's Resources (they're loaded by name). The workshop:
s&box's `skybox_workshop` sky (reflections and the backdrop), ACES tone mapping without auto exposure, and SSAO at a
1 inch reach (`Workshop.MakeSurroundings`). Rounds are metal (`Rounds.CaseLook` and friends). Not yet: rust and
scratch pictures (wornTexture), parallax (the standard shader has none).

Frame rate: GameRun's "1700 frames a second" check is the s&box editor's uncapped rate (`fps_max` 0 by default) with
the slow motion after each shot, so tiny frames still cycle the gun; the physics runs in whole fixed substeps, so the
rate doesn't change what a gun does. Players cap it with s&box's own setting (`fps_max`, vsync).

Holes (the first shake-down in s&box: 1.6 s freezes and a slow first load): part models are built on the main thread
(`GunView.Models_`, cached per part by `Models.PartKey`), and the BSP cut split every face of a part along every
plane of each hole: the revolver's cylinder 3.4 s, 39,700 triangles. `csg.subtract` now cuts only A's surface inside
B's box (each polygon clipped at the box's faces, 0.01 mm out; the rest comes through unchanged; nothing in the box:
one inside test by ray parity, a sealed hollow's walls turned in). Not in the C++. Using whole polygons that merely
reached the box was wrong: a polygon running out of the box past other surface misjudged B's faces (a slanted hole at
a block's corner, 0.04%). GameRun's `cuts` group compares it with the whole cut (`csg.nearOnly` false): volume, area
and area facing each way on every example part with cuts and 120 random parts (blocks, L shapes, rounded, wedged,
hollow sealed and open, rods; every hole shape, straight, from the sides, slanted, through or part way, on edges),
worst difference 1e-7; 900 more by `GAMERUN_CUTSEED`/`GAMERUN_CUTN`: none differ. Cylinder 3.4 s -> 0.08 s (12,472
triangles), example parts 3.8 s -> 0.08 s all told; 40 holes in a slide 61 ms (`GAMERUN_TIMES=1`). Not yet: building
models on a worker thread (the original's `cutJob`); with these times it hasn't been needed.

Move, Rotate and Scale (the original's bottom dock, `toolbar.cpp` `bottomDock`; the owner's: "where's the scale,
movement, and rotate tools?"): `Gizmo.cs` is gizmo.cpp (`Rings`, `Arrows`: fit to ~65-70 px, pick, the ring's screen
tangent at the press, drag, draw with `DebugOverlay` lines). `Workshop.Gizmos.cs` is editor.cpp's `partArrows`/
`partRingsInput` and scaletool.cpp: the part's red/green/blue arrows in Move (dock switch *Arrows*, the original's
`CFG.editArrows`) slide its welded piece along, up or across, the grid's 0.5 mm unless Alt, a typed number replaces the
mouse, Enter ends; Rotate's rings turn about the middle (Z, `rotateBody`) or lean (X/Y = tiltX/tiltY), Ctrl 15 degree
steps, typed angles; Scale's box (a click picks a corner or edge, a second press drags; Ctrl about the middle, Shift
free, *Thickness too*) runs `scaleParts` on a copy of the design taken at the press. One undo step each. The dock sits
bottom left in Build (Undo, Redo, Move, Rotate, Scale, Arrows), as in the original. Two differences: s&box allows no
delegate types of our own, so the gizmo's screen mapping is a `Func<Vector3, Vector2?>`; and where a ring is seen edge on
(a line through the middle whose ends lie on the others) the ring that shows round is the one taken (the original takes
whichever is listed first, so in the side view the blue ring couldn't be grabbed at its left and right). GameRun's
`gizmo` group drags them all through a pretend camera (`GizmoChecks.cs`): the arrows exactly 10, 5 and typed 12.25 mm,
the across arrow from a turned view, the blue ring anticlockwise and typed 30 degrees, the lean rings following the
mouse, the scale corner 1.2 times and an edge 1.5 times, each undone in one step.

Career mode's core (`Code/Core/Career*.cs`, `Places.cs`) is career.cpp and places.cpp as they are; `ref career <seed>`
plays 60 days by a fixed script and must print exactly what `polyref career <seed>` prints (`Tests/ref/career_*.txt`).
The s&box side: `CareerFiles` (careermode.cpp: careers under `Career/<name>/career.json`, the last played order in
`Career/order.txt` since the data folder has no file times; the bench test on `GameTask.RunInThreadAsync`, polled each
frame), `CareerScreens` (panel_career.cpp and the careers list: computer, workbench, counter, front door, machine; drawn
papers are text cards, the US map a city list), `CareerMode` (shop3d.cpp: on a ScreenPanel object in a scene with s&box's
PlayerController; the ShopThing faced within 2 m along the floor, E or F opens its screen; look and walking off while a
screen is open; stations and the store rating counted from the ShopThings standing in the scene), `ShopThing` (what a map
maker places: computer, bench, lathe, mill, QC, counter, door, displays, machines). `scenes/career.scene` is a test shop
of grey boxes. The designer opened from the career writes the gun as the designer's autosave and goes to
`scenes/designer.scene`; its bar's *Back to the shop* comes back. People, papers, displays, minigames and the range are below.

Picking and handles (the owner's: "I want a full editor and career mode port"; batch A): `Workshop.Select.cs` is
editor.cpp's buildInput, pointGet/pointSet, snapMove, snapCorners, snapJointPoint, deleteSel/duplicateSel, pieces.cpp's
copy and paste, and faces.cpp's several-face push; `Workshop.SelectDraw.cs` is overlay.cpp's handles and
sizelabels.cpp, drawn on the screen with `DebugOverlay` (a screen point is put on the camera ray just past the near
plane). The panel's strip above the tabs picks Part / Points / Edges / Faces (`selMode`); several parts (`selMore`) get
`DesignPanel`'s picked card; the dock adds History (`Doc` keeps a label per step: `nextLabel`, else `StepLabel` diffs
the two blueprints, as app.cpp's stepLabel) and Sizes. dragKind 9 a handle, 10 the picked corners' or point's arrows,
11 a box, 12 several faces. The order a press is taken in is the original's, except that a joint's own dots come before
the breech face, sights and the rest (the port keeps joints in `Workshop.Joints.cs`), and the picked track's square and
ring come before the track's line. A click just outside the selected part's edge in Points or Edges counts as on it (a
double-click on an edge drawn there used to deselect it on the first click). The system clipboard gets a copied piece
(`Sandbox.UI.Clipboard.SetText`), but s&box gives no way to read it back, so pasting uses the copy kept in the game.
GameRun's `select` group (`SelectChecks.cs`) works it all through a pretend camera, keyboard (`Input.Keyboard.HeldKeys`/
`PressedKeys` in the shim) and the gun as built (the shim's `ModelBuilder` now hands back a model to pick): 32 checks.
Not yet: splitting a side edge (comes with the 3D vertices tool), the gas port's dots.

Pose (`Code/Core/PoseRig.cs`, `Workshop.Pose.cs`, `PosePanel.cs`; the owner's: a generic posable mannequin, not the
character maker): pose.cpp's mannequin and handles. `PoseRig` is the core: the upper-body mannequin (torso, head with ear
defenders, two-bone IK arms that turn red when short, the skinned hand from `handSurface`), its dots (hands and their
angles, elbows, placed hands, the gun, the body, every finger joint) and their drags, as numbers only, so the run checks
them. In place of stance.cpp's whole-body solve the mannequin leans its chest, neck and head so the butt plate meets the
shoulder pocket (no legs: a stance only changes how the elbows hang). The body's dot drags from the dot, not the eye
(the original takes the eye as the drag's start, so the first move jumps the eye to the mouse: a bug there).
`Workshop.Pose` draws the pieces as s&box models (the hands' skins cached, 48 at most, two built a frame) and the dots as
`DebugOverlay` rings; `PosePanel` is posePanel/handControls/animSection with the original's wording. *Make it for me*
runs `autoAnimate` on `GameTask.RunInThreadAsync` (5 s on the blowback's work action against 3 s in the C++, the same
keys); the caches the C++ keeps `thread_local` (cradleCache, gripCache, playAnim's random versions) and the animation
maker's body are `[ThreadStatic]` here, so the worker is handed the body when it starts. `ref anim <key> [slot]` prints
the made animation key by key, as `polyref anim` does.

Blueprints from the original game open as they are: the Open screen lists every .json in those folders and shows where
the Blueprints folder is on disk; a blueprint's text can also be pasted in.

Tools: Outline, round path, one-click points (breech face and muzzle of any chamber, push point, striker tip), Measure
(snaps, can stay shown), Knife, live Mirror, Picatinny Rail (welded, slotted), Holes (five shapes, typed size, size then
turn in 15 degree steps, cut dots dragged, cuts picked in the view), Mount, 3D vertices (G, E, M, J, Delete, Ctrl+A,
arrows, rings), the engraving pen, typed Push/pull during and after (one undo step), E to pull a piece out, depth
corners, side-edge splits, gas port dots (Workshop.Draft/Carve/MeshTool/Engrave/PushExtras.cs, panels in ToolPanels.cs).
A leaned part's depth corners are dragged in the part's own drawing (`RayOnPart`); as in the original, a leaned part's
depth shaping shows but its collisions keep the plain thickness. Checks: groups `tools`, `range`.

Part card: PartPanel is partial; PartPanel.Sections.cs and PartPanel.Cuts.cs hold the rest of inspectPart (Hollow,
Shape, Motion, Barrel, Control, Advanced, Copy and keep (to Parts), Mirror, Combine, the counter's look, Is it stable?,
Where it's held) and the rail, attachment point and cut lists. MirrorPlanes.cs is the Parts tab's plane editor,
LayerStrip.cs the original's layerStrip. Workshop.PanelDraw.cs draws mirror planes and counters as overlay lines (live
rounds and heat on the bench, an energy weapon's charge and heat from `EnergyBench`); with no hover, the last plane picked lights up for 1.5 s. Renaming in the Parts
list is a second click (Im has no double-click). Checks: group `panel`.

Test bench and attachments: BenchPanel.cs is testPanel (status, heat, muzzle loading, details, speed, reliability on a
worker and by hand (RelTest.cs), the energy card (EnergyBench.cs)); Wiggle builds the gun empty; keys K, J, N, T and the
bolt handle (BoltHandle.cs) are in Workshop.Bench.cs. Attachments: New attachment, AttachmentPanel.cs (the Attachment
tab and the reticle editor), the view's handles (Workshop.Attach.cs) and the fitting bench (FitBench.cs: rails and
points, loadouts in Loadouts, the weight added on the bench). The reticle canvas and the travel graph are drawn in the
view, progress bars as text, and holding the magazine release is a 0.3 s press. Checks: group `bench`.

Rounds and files: CartDesigner.cs is the cartridge designer (the Operation tab or the top bar's Rounds), its side
drawing a picture painted in code. Workshop.Round3D.cs is the 3D round designer (the view's camera goes to the round,
which stands far below the gun, and comes back when it closes). FilesPanel.cs: Save as, the blueprint browser, New,
opening as one undo step. PartsLibrary.cs: the Parts list (saved parts and mechanisms). s&box keeps no file times
(blueprints listed A to Z) and can't open folders (it says where they are). Checks: group `files`.

View, snapping and units are on the dock as in the original's bottomDock: orthographic, X-ray, cutaway, number-pad
views, V, Fit, the magnet with a typed snap step, and mm | in with the metric length choice. Settings (Prefs.cs,
SettingsScreen.cs) are saved to settings.json, keeping keys the port doesn't use. Reference pictures (Workshop.Refs.cs)
load from the References folder and sit on a plane by the gun (no true "in front" drawing). Tutorials (Tutorials.cs) are
the original's lessons, controls highlighted by matching their labels; the range lessons and Wiggle steps are left out.
Checks: group `view`.

Career on foot: customers come in at the door, queue from the counter, browse displays or wait outside, and walk out
when served; staff stand at the stations that suit them (ShopPeople.cs: s&box citizens dressed from s&box's clothing, a
nav agent where the map has a nav mesh, else their own way round walls on a 0.4 m grid, `Route`). The scene's walls count:
`ShopPeople.Blocked` (CareerMode's `WallBetween`: a trace at knee and chest height past the shop's own things and you)
keeps the queue, browsers, staff and those outside from standing behind or in one. The counter shows Form 7140 and the ID card as papers and
lays them on the counter in 3D (CounterPapers.cs). Displays show guns lying, hanging, racked or turning (Displays.cs,
kept in the career's displays.txt). Machines play the mill, lathe, weld, fold and heat-treat minigames in 3D
(Minigames.cs). New careers and properties are placed on a US map (UsMap.cs). The ID
card's photo is that customer as a citizen in the same clothes, taken by a camera in a small studio under the shop
(IdPhotos.cs; a silhouette for the first half second and when there's no citizen model). Checks: groups `shop`, `range`.

The range demonstration (`scenes/range.scene`): a contract's button (`DemoCall.Ask`) goes to the range scene with their
gun; `RangeShoot.cs` is range.cpp's armGun, placeGun, fireBullets, stepBullets, the cases and the demonstration's count as
plain numbers (no scene types), `DemoRange.cs` the component (keys, camera, drawing, HUD) and `RangeTarget.cs` a paper
target to place on your own map; without any, the original's practice range is built in code, plainer. Leaving or
finishing writes the result into the contract and goes back to the shop. Not here: the reserve of ammunition (rounds are
free), first-person arms, wood penetration, explosions, tripods (a gun that needs one is shot off a rest), energy weapons
(the career never takes one). Checks: group `range` (needs guns that feed: the bolt-action example jams by chance).

### Checking the s&box side here

s&box itself doesn't run here, so `tools/sboxshim/Shim.cs` stands in for the parts of its interface Code/Game uses,
each member copied from the engine source (names, namespaces, parameters, defaults). Add a member only after finding
it there.

    dotnet build tools/sboxshim/GameCheck.csproj          # Code/Core + Code/Game against the stand-in
    cd tools/sboxshim/run && dotnet run -c Release        # the bench, opening, saving, moving and undo, played
    GAMERUN_ONLY=pose dotnet run -c Release               # one group: pose, career, joint, operation

The rules check runs on the result too (`tools/sboxshim/bin/Debug/net8.0/PolyGunGameCheck.dll`). The run opens every
blueprint in `Tests/ref` from a Blueprints folder, saves and reopens, moves a welded piece and undoes it, and plays the
bench's keys on the examples, comparing each frame with the same keys replayed in the C++ (`tools/benchref.cpp`, saved
in `Tests/ref/bench`). The panels are drawn for every part and joint of the examples (nothing may change), and worked as
a player would: `Im.Press(id)` and `Im.Type(id, text)` act on the widget whose id ends with that ("#btn:Delete joint",
"#num:Diameter", "#combo:Look", "#sec:Guide rod"), seen on the panel's next frame. What it can't check: how things
look, and the mouse in the 3D view; those need s&box.
