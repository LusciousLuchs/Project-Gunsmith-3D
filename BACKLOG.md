# Backlog

Bugs and ideas from playtesters, kept here so nothing gets lost. Newest at the top of each list.

## The owner's roadmap (set after 0.10.0)

- **Alpha 10 (0.10.x): finalize the gun editor.** Only refining: make it less clunky, no new systems.
- **Alpha 11: the NPC editor, the character editor and the level editor.**
- **Alpha 12: polishing career mode.**
- ~~Alpha 13: polishing Neon.~~ The Neon career and energy weapons were removed (the owner's, December 2026).
- **Alpha 14: new modes**, such as wave defense, and custom maps, so people can actually fight things.
- **Alpha 15: multiplayer.**

## The owner's to-do list (0.10.24)

- **Fix the animation editor (Pose), starting with how rifles are held.** The hands on a rifle sit in places nobody would hold one (seen on one of the example rifles). A rifle should be held like a rifle: the firing hand wrapped round the grip or the stock's wrist, the trigger finger on the trigger, the support hand under the fore-end with the palm up and the fingers along its side, and the butt in the shoulder. Two parts to it:
  1. The holds the game makes for you (a new gun, and the made-for-you animations) should start from a believable grip for the kind of gun, two-handed or one-handed.
  2. The editor should make it quick to put hands right by hand: placing a hand on a part, turning it about the grip, and wrapping the fingers round the part without fiddling joint by joint.
  - The owner's reference pictures (a scoped bolt-action rifle, three positions; described here, the picture isn't kept in the repository):
    - **Standing:** body turned side-on with the support shoulder toward the target, feet about shoulder width apart. The support hand is well forward under the fore-end, palm up, with the rifle lying in it and the fingers curled up its side; its elbow sits down under the rifle, not out to the side. The firing hand is round the stock's wrist with its elbow raised out to the side, about level with the shoulder. The butt is in the shoulder pocket, the cheek is down on the stock and the eye is behind the scope.
    - **Prone:** lying flat, a little angled to the line of fire, the firing-side leg bent up. The fore-end rests on a pack, so the support hand isn't under it: it's back by the shoulder under the butt. Both elbows are on the ground, the firing hand is on the wrist and the cheek is on the stock.
    - **Sitting:** cross-legged, with both elbows resting on or just inside the knees. The support hand is under the fore-end and the firing hand on the wrist, the same as standing, with the cheek on the stock.
  - So the range's stances (standing, crouched, prone) need their own body and arm positions, not only the standing hold lowered, and prone with something under the gun (a bipod, a bag, a ledge) should move the support hand back.
  - The owner's pistol reference (a chart of two-handed semi-auto grips, one right and four wrong):
    - **Right: thumbs forward.** The firing hand is high on the grip, its web up under the back of the frame, with the trigger finger straight along the frame, off the trigger, until firing. The support hand fills the open side of the grip: the heel of its palm presses into the bare panel of the grip, its fingers wrap over the firing hand's fingers under the trigger guard, and both thumbs lie forward along the frame on the support side, below the slide.
    - **Wrong (the made-for-you holds must never end up like these):** the support index finger *riding the trigger guard* (curled round its front); the *support hand pointing* (its index finger straight along the frame); *crossed thumbs* (the support thumb wrapped behind the slide, where the slide would hit it); and the *tea cup* (the support hand cupped under the magazine's base instead of round the grip).
  - Done (0.10.27): the support hand under a fore-end (palm up, the part lying in it, the fingers up its far side, the thumb along the near side, the elbow down under the gun) is the default for new support hands, the examples and older blueprints' untouched holds; the support hand was built as a mirror image (a right hand with its thumb toward the muzzle), fixed for every grip. The owner's later photo (a rifle's support hand over the top of the handguard on a light, elbow winged out) is the hold to avoid. Done (0.10.28): standing aim takes the gun up: the cheek down on the stock, the butt in the shoulder, a shoulder brought forward for a hand out of easy reach. Done (0.10.29): the firing hand worked out from the gun's shape (high on the grip, along the back strap, index on the trigger while aiming and along the frame at the ready), the pistol's two-handed hold (thumbs forward), quicker hand placing (Hold it the usual way, Fit it to the grip, Wrap the fingers), the character maker's arms lengthened (upper arm man 308 mm, woman 283). Done (0.10.30): kneeling, sitting cross-legged and prone (propped on the elbows; rested: the support hand back under the stock), in Pose and the range's first-person arms.

## The owner's to-do list (0.9.33)

- ~~Neon City map needs refinement~~ (the Neon career was removed).
- [x] **Test fire: bullets and magazines can't be moved side to side.** Done in 0.9.35 (Shift-drag or the wheel on the bench).
- [x] **Side-to-side motion of bolt pieces or actions isn't possible** (sliding across done in 0.9.35; turning across still to do), because pins can only point sideways (across the gun). Ties in with the physics' side-view limit: needs a simplified treatment, like side magazines.
- [x] **Pins can't be configured visually** (0.9.34) and show as unsightly bits: give them a look (diameter, length, head, colour, hidden) and handles in the view.
- [x] **Shaping should be easier** in general (0.10.6: corners snap to other parts with their edge lengths and angles shown, Level / Upright / Even for picked corners; more to come).
- [x] **Springs: their own configurable guide rods** (0.9.34), and easier to set up when they're inside a gun (hard to reach and pick there now).
- [x] **Recoilless launchers.** (0.10.17)
- [x] **Rocket-propelled weapons.** (0.10.17)
- [x] **Cannons.** (0.10.17: cannon shells and field gun rounds)
- [x] **Muzzle loaders** (0.10.2: powder, ball, patch, ramming, percussion caps, paper cartridges; 0.10.34: flint, wheel and match locks, cap-and-ball revolvers) (see also *Muzzle loaders with lead balls* below): powder, wad and ball loaded from the muzzle, rammed down with a ramrod (a drawn part or a hand animation); ignition by flintlock, percussion cap or matchlock (pan, frizzen, nipple); loose powder charge as a setting with real effect; slow reloading on the range.
- [x] **Tutorials for working weapon systems** (0.10.6: six lessons under *Working actions*, each step with Do it for me): blowback, short recoil, long recoil, bolt action, gas operated, gas operated with a rotating bolt.
- [x] **A more advanced 3D cartridge designer** (0.10.17) (not replacing the 2D one) for making new round types. Also in the ammunition list below.
- [x] **Pins that hold any number of parts** (0.9.37).
- **A better way to make moving parts in the editor** (the owner's, after a toggle-lock lever action was unstable; the owner wants all five):
  1. [x] Joints as real handles in the view: drag a pin's pivot, a slot's ends; hover shows what it holds. (hover labels 0.9.38; 0.10.6: points snap to corners and other joints, a picked slot moves or turns as a whole)
  2. [x] (0.10.0: *Wiggle* on the top bar, the bench's physics in the designer's room) Try it while building: a wiggle mode in the designer, drag any moving part and it moves as its joints allow, no bench.
  3. [x] (0.9.38: *Pin it to...*) A *How it moves* picker per part, including "turns on a pin on another moving part" (linkages), that sets up the joints.
  4. [x] (0.10.0: Parts > Ready-made mechanisms) Mechanism helpers: ready-made toggles (two links, three pins), levers, cams to drop in and reshape.
  5. [x] (0.9.38, from the drawing; not yet from the running physics) Tell the player why a mechanism is unstable: parts fighting (a pin and a track disagree), a link pinned twice, nothing stopping a part, parts rubbing that should be clear.

## The Neon career: removed

The owner's decision (December 2026): the Neon city career is gone, and then energy weapons too (0.10.34: "I simply have no desire to keep it in"). Old Neon saves and energy weapon files are left on disk and not offered. The glowing "neon" map material and ammo counter parts stay.

## New ammunition and failures (the owner's list, 0.9.24)

- **Muzzle loaders with lead balls**: powder and ball loaded down the barrel (a ramrod as a real part, or a setting), a patched round ball as the projectile.
- [x] **Cap and ball guns** (0.10.34): a percussion cap on a nipple at each chamber (revolvers too: loose powder and a ball per chamber, a cap each), the hammer strikes the cap.
- [x] **Propellant types** (0.10.31) (the owner's): black powder (lots of smoke, fouling that builds up shot by shot and makes actions stick, slower and weaker, sparks), smokeless powders of different burn rates (fast pistol powders to slow rifle powders: a different pressure curve along the bore, so a different push on gas ports and actions, muzzle flash and velocity from the same barrel), cordite (stick propellant, hot, wears the bore), and more. Chosen per cartridge in the cartridge designer, with real effects in the physics.
- [x] **Paper cartridges** (0.10.2): powder and ball wrapped in paper, torn or cut open on loading (needle guns, capping breechloaders); leaves no case to extract.
- **A 3D ammunition designer** (NOT a replacement for the existing 2D cartridge designer, which stays): a fuller editor working like the 3D gun editor but for special rounds (case, bullet, sabots, multi-part projectiles, cuts, materials).
- [x] **Case materials** (0.10.31; aluminium too): brass, copper and steel cases with their own friction and spring-back, so extraction behaves differently (steel sticks more, copper swells).
- [x] **Badly designed cartridges are unreliable** (0.10.31; not yet: bad shoulders): weak or overpressure loads, thin case walls, bad shoulders: misfires, split cases, pierced primers, and an overloaded round can burst.
- [x] **Badly designed guns fail** (0.10.31: chamber bursts by material, case ruptures in breeches that open under pressure, breeches cracked by slamming into their stops; not yet: a slide cracking from fatigue over many shots): a gun should break or blow up when its design can't take the round (a .50 BMG in a straight blowback should not survive): case ruptures, cracked slides and bolts, blown-out chambers, from the pressure and the parts' strength (the bolt's lug strength check, 0.9.8, is the start of this).

## Bugs (from playtesting, 0.2.1-alpha)

- [~] **Crash: dragging a polygon corner too far.** Dragging a corner far enough to make the part very large crashes the game. (a player's report) Couldn't reproduce (dragged far in side and 3D views, loaded parts kilometres wide, on the designer and the bench). Made safer: a drag can't throw a corner more than 5 m out or to nowhere when the view looks along the drawing plane. Windows crashes now leave a report in user/crashes to send in.
- [x] **Magazines fall out of the gun after a while** on the test bench. (a player's report) Found: after about 200 reloads the bench was full of dropped magazines and no new one could appear. Now the oldest clutter (cases, dropped magazines, loose rounds) is cleared to make room.
- [x] **Changing a magazine's capacity flips it round** so it feeds from the wrong end (top feeds). (a player's report) Found: the magazine re-read its direction from its well, and a well whose drop-out end pointed up (a negative drop-out travel in older builds, or its end dragged up) turned it over. Now only the Well angle turns it (180 for a top magazine, on purpose).

## Editor ideas (Maulwurf)

What's there already is noted; the rest is new work.

- [x] **Extrude**: Shift-drag an edge's diamond; the Faces tool and E extrude any face, Sprocket-style (0.2.3).
- [x] **Bevel**: corners can be rounded (Round corners) or cut flat (Chamfer, 0.2.2); front and back edges softened (Smoothness). Still new: a flat bevel on the front and back edges.
- [x] **Boolean**: Merge, Keep overlap and Cut away between two parts (0.2.2). Carve still makes cuts partway in and holes.
- [x] **Mirror and asymmetry**: the Mirror tool and *Copy to the other side* make live mirrors, with Unlink for asymmetry (0.2.3).
- [x] **Coordinates**: X, Y, Z for corners, cuts, and now a whole part's position (0.2.2). Could add them for joints.
- [x] **Merge**: Weld makes parts move as one; Merge makes two parts one outline (0.2.2).
- [x] **Measurements**: the workbench ruler, and the Measure tool (0.2.2).
- [x] **Thickness**: per part, and by dragging the front or back face with the Faces tool (0.2.3).
- [x] **Copy**: Duplicate (Ctrl+D), and Ctrl+C / Ctrl+V between designs (0.2.2).
- [x] **Merge different parts**: see Merge.
- [x] **Save parts across guns** (like Sprocket's structures): *Save to my parts* and **Parts** in the top bar (0.2.2).

## Workbench idea (a player's)

- [x] The designer's bench, dressed up: ammo boxes, a few loose shell casings, a gun mount, gun oil cans, a magazine rack (0.2.2).

## Noticed while testing

- **A mirror image of a gun doesn't behave exactly like the original.** The blowback pistol turned upside down, with gravity turned over too, jams about 9 times in 100 against 2 for the original. Found: where a contact point sits exactly as close to two edges of a part, the physics picks the first edge in the part's list, and mirroring a part reverses its list. Worth making that choice independent of the order some day; it doesn't affect any example.
- **The 50-round test is touchy on a knife-edge design.** The tilting pistol's sear, unchanged but with its corners listed from a different starting corner, can give 2 jams in 50 instead of 0. The run is the same every time for the same design, but tiny differences can tip it. A spec sheet should run a few seeds and give a range.

## Shelved

- **The SOG P300 example gun** (the owner's own design: 9 mm, striker fired, tilting barrel, 17-round double stack; a P365 Fuse crossed with a Glock 43): shelved for now, the owner says the design needs some work first.

- **Character models** (0.8.42): the built-in people were rebuilt (sculpted heads, smooth bodies), and modelled characters load from the Models folder (.glb/.gltf with an armature; Models/Shop people for the career's customers and staff). Still to do when the modeller's files arrive: try them (bone names, scale, facing), GPU skinning if crowds get heavy, the models' own animations (walking cycles), hit areas following the model.

- **Signing the Windows build** (so it runs without the blue SmartScreen prompt): not for now. Options when wanted: Microsoft Trusted Signing (about $10 a month, identity checks, US/Canada so far) or a code-signing certificate ($100-400 a year).

## Map editing tools: levels and NPCs (the owner's plan, 0.3.9)

The goal: guns, the places to use them, and things to fight, all made by players. Think a flatscreen H3VR: build any
level and any enemy, from realistic soldiers to things from somewhere else. Under **Map editing tools** on the main
menu: the **Level editor** (the map editor) and the **NPC editor**. The tools are generic; what players build with them
is up to them, and the game's own examples stay original.

- [x] **Menu:** Map editing tools, with Level editor and NPC editor (0.3.9).
- [x] **NPC bodies:** any number of bones, each hanging off another anywhere along it; length, thickness at each end,
  shape (rounded, box, ball), colour; posed by bend, turn and twist or by dragging a bone's end; mirror a limb to the
  other side; weak spots and armour per bone. Starter bodies: human, hound, six-legged crawler, blank. Saved in user/npcs (0.3.9).
- [x] **Fight settings saved with it:** health, speed, attack (up close, with a gun, explodes), damage, reach, sight,
  behaviour (stand, wander, chase, guard), team (0.3.9). Not used yet.
- [x] **NPCs on maps:** the NPC tool in the level editor (which NPC, how many); a map file carries copies of the NPCs it
  uses, installed into user/npcs when it's opened or played; on the range they stand where placed and bullets report
  which bone they hit (0.4.0). Spawners (0.10.34): all at once, waves that grow, a constant number kept up, or at random times. Set going by triggers (0.10.35).
- [x] **NPC guns:** Firing > Made for NPCs (rate of fire, shots per pull, spread; no reloading, never runs out, not
  simulated); kept out of the player's gun lists; chosen in the NPC editor (0.4.0); NPCs fire them (0.4.1).
- [x] **Inventory and gun spawners:** carry 4 guns (wheel, G drops, F uses), guns dropped on the ground keep their state;
  the gun spawner stand on any map (0.4.0). Still to do: the dropped gun drawn as itself, not a case; ammo pickups.
- [x] **Groups:** save selected brushes and an object as a group in user/groups; place it again in any map (0.4.0).
  Still to do: spawning groups during play (from a spawner).
- [x] **NPCs alive on the range:** walk (the player's movement, sized to them), go round what's in their way, see the
  player (sight distance, facing, line of sight), hear gunshots (50 m) and alert each other, act on their behaviour,
  attack (melee, explode, or shoot their NPC gun through the same ballistics as the player's) (0.4.1). Path-finding
  over the whole map, upper floors, stairs and drops, a grid per NPC size (0.4.2). Still to do: jumping up onto
  things, doors, NPCs keeping out of each other's way (they can bunch up in one spot), taking cover, attack animations.
- [x] **Getting hit:** bullets hit bones (each bone a capsule), damage by the bullet's energy (weak spots x3, armour),
  death: the NPC falls over stiffly (0.4.1). Still to do: a ragdoll (the bones going limp), bodies cleared after a while.
- [x] **The player can be hurt:** 100 health, a red flash, death and restart; NPC guns' *Damage to you* (0.4.1).
  Health packs (0.10.35).
- [ ] **Movement from the pose tools:** walk, run and attack cycles as keyframes on the bones (the animation timeline
  from the hand animations), with automatic leg stepping for any number of legs as a default.
- [ ] **Hands and held guns for NPCs:** a hand on any bone, holding a blueprint the way the player's pose holds it.
- [x] **Level logic** (0.10.35): waves (0.10.34), triggers (walk into an area: set spawners going, open or shut doors,
  a message, the way out), doors, pickups (ammo boxes, weapon crates, armour, health packs), goals (clear every enemy,
  stay alive, a time limit, get to the way out), a score with best scores. Still to do: ammo dropped by enemies, keys
  and locked doors, a trigger that needs something done first (several goals in order), sounds on triggers.
- [ ] **Level editor additions:** props and lights, more brush shapes, sounds, sharing maps and NPCs as files.
- [ ] **NPC editor additions:** textures on bones (the same pictures as parts), bones shaped like parts (draw an outline,
  like the gun designer), eyes and glows, sounds.

## Alpha 0.4.20: a better player character (the owner's notes, after attachments stage 4) — done in 0.4.20

- **Fingers**: the character's hands get fingers, three cylinders each, coming from the hand, moved by the poser's finger
  skeleton (the animations already pose them; nothing draws them on the character yet).
- **A simpler character editor**: remove setting a weak spot and an armour level per piece (armour is the armour bar now);
  fewer, plainer controls.
- **Male or female**; a female body has a protruding chest.
- **Hair styles**, **eyes** on the head, a **nose** (a trapezoid will do). Less low-poly overall.
- **Clothing**: long-sleeve shirt, short-sleeve shirt, tank top; long or short pants.
- **Extras**: belt, hat, headphones, glasses.
- The owner may have proper player models made later: keep the character's parts easy to swap for a model.

## Career mode (the owner's plan; stage 1 done in 0.5.0, stages 2-4 in 0.6.0)

- **Stage 2: employees.** Editing is never locked; making guns is what grows. Hire gunsmiths (wage, skill, specialty: machinist, assembler, finisher/QC); each adds working hours, gets better with experience, and sometimes makes a flawed copy (a higher jam rate, so worse reviews). QC test-fires copies and catches flaws. Each needs a workstation (bench, lathe, mill) placed in your workshop, a walkable map built with the level editor's tools; floor space limits how many, then a bigger shop.
- **Stage 3: the storefront.** Walk-in customers at your counter; a background check on each: 99% clean, 1% something wrong: refuse and call the police. Selling anyway: a fine and some reputation (the owner: no harsher consequence, it's a cozy game).
- **Stage 4: bigger business.** Reputation tiers; police and military volume contracts; range demonstrations for big contracts (a course of fire for the customer) on top of the bench test.

## Graphics, engine and time of day (the owner's answers, 0.8.28)

- [ ] **Better graphics.** The look to aim for: Stormworks' vibe (clean low-poly shapes, strong sun and shadows, a lit sky, fog, night lights that matter). Missing today: shadows (lights shine through walls), soft ambient shading in corners, a sky that changes with the time.
- [ ] **Port to the Foundry Engine** (the owner chose: later; graphics improve in the current game for now) (the owner's engine: LusciousLuchs/Foundry-Engine, C++20, Vulkan first, OpenGL fallback, Windows, Linux through Wine). Goal: better graphics and Vulkan. Its plan already includes a raylib-style compat layer so the game ports in steps. As of its first commit it has: a Win32 window and input with raylib's key codes, a Vulkan 1.3 device and swapchain drawing a triangle, and raylib's maths. Still to build before the game can run on it: meshes, textures and shaders through the RHI, the raylib drawing calls the game uses (DrawMesh, lines, spheres, 2D shapes, text), the lighting and shadows, and a Dear ImGui backend. The game's core (physics, designs, career, maps) moves across unchanged.
- [x] **Day and night on maps** (0.8.31). Each map chooses: a fixed time of day (for its mood) or a real cycle. Career: the clock runs through the business day and stops at 12 when the day is over.

## Radio and browser (the owner's request, 0.8.36)

- [x] ~~Radios on maps~~ (0.8.36): removed in 0.10.34 (the owner's: "the in game radio as it is needs deleted"). Old maps' radios load and are ignored.
- [x] **In-game browser** (0.10.34, F9): Microsoft Edge's engine (WebView2) on Windows, WebKitGTK on Linux, as a window over the game, playing any site's sound. Still to do: sound from a spot in the world (needs the window's sound captured), its own volume slider (the page's own controls only), the window in exclusive fullscreen. Spotify's copy protection may refuse it.

## From the owner (0.8.47)

- [x] **The test for single-shot guns needs fixing** (done 0.8.56: hand loading always pushes the round home): the reliability test handles guns loaded one round at a time badly. Look at how the Runner loads, fires and counts them before changing it.
- [x] **Extended magazines as attachments** (0.10.6): take an existing gun and give it an alternate magazine (longer, more rounds) you fit as an upgrade, like the other attachments, from the fitting bench and crates.
- [x] Career: money before your first gun (ammunition, accessories, cleaning jobs), paperwork help for players who struggle with reading and typing, the counter keeping your progress, cleaner shop screens (0.8.47).
- [x] Level editor: glass for windows, rotation rings on blocks (0.8.47).

## From the owner (0.8.56)

- [x] **Ugly lines on barrels** (0.8.60): a barrel seen from the muzzle shows streaky lines across its turned outside face and diagonal lines inside the bore (the rifling's helical lines and the turned mesh's facets catching the light). Make the bore and a turned part's faces draw clean.
- [x] **Low frame rate on a detailed pistol**: physics about twice as fast in 0.8.57 (straight-sided 3D parts in fewer slices, faster cut checks).

## Next

- **Moves (0.10.36):** the Pose preview shows only the hands; show the action parts following them (a kinematic preview), and a magazine or clip in the hand while it travels. Moves for revolver cylinders (open, eject, load) and muzzle loaders (powder, ball, ramrod, cap).
- **Live fire without the physics** (the owner's idea, asked with the moves): on the range, roll each shot against the gun's measured jam rate instead of simulating its parts, to save computing.

- **Firing range**: first person, walking the range with your gun, using its poses; weighty handling (inertia, sway, time to aim), holstering, recoil from the bench, live-fire jams from the measured jam rate.
