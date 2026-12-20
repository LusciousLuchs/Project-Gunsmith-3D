// Placeholders for the functions design.hpp declares (their bodies are in src/core/design.cpp, cartridges.cpp, anim.cpp,
// marks.cpp, depth.cpp, meshpart.cpp, outline.cpp, mirror.cpp, liveproblems.cpp...). Each is replaced by its translation;
// the signatures are the contract. C++ out-pointers with a nullptr default (`std::string* why = nullptr`) are an
// overload without them and one with them: `ref` when the C++ writes them only sometimes (the caller's value stays
// otherwise), `out` when it always writes them.
namespace PolyGun;

public static partial class G {
	// ---------------------------------------------------------------- cartridges
	public static List<Cartridge> cartridgePresets() => throw new NotImplementedException("cartridgePresets");
	public static List<V2> cartridgeOutline(Cartridge c, bool caseOnly = false) => throw new NotImplementedException("cartridgeOutline");   // side view, head at x = 0, axis along +x at y = 0 (mm)
	// The bullet's half outline, (mm from the cartridge head, radius mm), from its base to its tip; it may turn back in
	// at the tip (a hollow point). Empty for "auto", which keeps the original shape.
	public static List<V2> bulletShape(Cartridge c) => throw new NotImplementedException("bulletShape");
	public static double bulletBase(Cartridge c) => throw new NotImplementedException("bulletBase");             // where the bullet's base sits, mm from the head
	public static double bulletShapeMass(Cartridge c) => throw new NotImplementedException("bulletShapeMass");   // grams of jacketed lead in that shape
	public static double bulletLength(Cartridge c) => throw new NotImplementedException("bulletLength");         // mm, base to tip
	// How well a barrel's rifling spins this bullet to keep it point first (the Miller rule): about 1.4 and up is stable,
	// 1 to 1.4 marginal, under 1 it tumbles. A smoothbore gives 0 (a bullet isn't spun at all).
	public static double spinStability(Cartridge c, double twistMM, bool rifled) => throw new NotImplementedException("spinStability");
	public static double ballisticCoefficient(Cartridge c) => throw new NotImplementedException("ballisticCoefficient");   // G1, estimated from the shape and weight
	public static string noseStyles() => throw new NotImplementedException("noseStyles");                       // "\0"-separated names for the shapes, in nose-id order
	public static string noseId(int i) => throw new NotImplementedException("noseId");
	public static int noseIndex(string id) => throw new NotImplementedException("noseIndex");
	public static double cartridgeMass(Cartridge c) => throw new NotImplementedException("cartridgeMass");       // loaded round, grams (bullet + brass estimate)
	public static double spentCaseMass(Cartridge c) => throw new NotImplementedException("spentCaseMass");       // what's left after the shot, grams (0 for caseless)
	public static string cartKinds() => throw new NotImplementedException("cartKinds");                         // "\0"-separated names, in kind-id order
	public static string cartKindId(int i) => throw new NotImplementedException("cartKindId");
	public static int cartKindIndex(string id) => throw new NotImplementedException("cartKindIndex");
	public static List<Cartridge> loadUserCartridges() => throw new NotImplementedException("loadUserCartridges");   // your cartridges: one .json each in their folder (setUserCartridgesDir),
	                                                                                                                 // or cartridges.json next to the program before it is set
	public static void setUserCartridgesDir(string dir) => throw new NotImplementedException("setUserCartridgesDir");   // (the old cartridges.json list is moved in, one file each)
	public static bool saveUserCartridges(List<Cartridge> list) => throw new NotImplementedException("saveUserCartridges");
	// Sharing one cartridge: as a file (JSON with a "gunsmithCartridge" marker) or as a share code, one line of text to
	// paste anywhere ("GS3D-CART1:" then the same JSON, compact, in base64). Reading takes either, or plain cartridge JSON.
	public static string cartridgeFileText(Cartridge c) => throw new NotImplementedException("cartridgeFileText");
	public static string cartridgeShareCode(Cartridge c) => throw new NotImplementedException("cartridgeShareCode");
	// (out is set only when it reads)
	public static bool cartridgeFromText(string text, ref Cartridge @out) => throw new NotImplementedException("cartridgeFromText");

	// ---------------------------------------------------------------- materials
	public static List<MaterialInfo> materials() => throw new NotImplementedException("materials");
	public static MaterialInfo materialOf(string id) => throw new NotImplementedException("materialOf");   // unknown or "": steel
	public static double densityOf(BodyDef b) => throw new NotImplementedException("densityOf");          // kg per mm^3
	public static double boreVolume(BodyDef b) => throw new NotImplementedException("boreVolume");        // (0.10.17) mm^3 of bore and chamber a weighed barrel loses (else 0)
	public static double roughMassKg(BodyDef b) => throw new NotImplementedException("roughMassKg");      // its weight from the drawing (typed mass, else outline x thickness, round ones as turned, less the bore)
	public static int wearKind(string material) => throw new NotImplementedException("wearKind");   // how it wears: 0 rusts (steel, iron), 1 turns green (copper, brass, bronze), 2 dulls white
	                                                                                               // (aluminum, titanium...), 3 wood, 4 plastics and the rest, 5 glass
	public static double wearFriction(BodyDef b) => throw new NotImplementedException("wearFriction");    // how much more it grips for its rust and grime (1 = clean)

	// ---------------------------------------------------------------- the firing system
	public static void applyCartridge(BreechDef b) => throw new NotImplementedException("applyCartridge");   // copy round size and impulse from the cartridge
	// (0.10.17) A shot with a vent behind it: what reaches the gun and the projectile.
	public static VentShot ventShot(Cartridge c, double venturiMM) => throw new NotImplementedException("ventShot");
	public static double propellantJ(Cartridge c) => throw new NotImplementedException("propellantJ");   // the propellant's energy, J (from the payload's energy and the kind of round)
	// (0.10.17) An explosion's reach: lethal radius (m) and damage at its centre, from the fill
	public static Blast blastOf(Cartridge c) => throw new NotImplementedException("blastOf");
	public static string fillNames() => throw new NotImplementedException("fillNames");   // "\0"-separated: Solid, High explosive, Fragmentation, Shaped charge
	public static string fillId(int i) => throw new NotImplementedException("fillId");
	public static int fillIndex(string id) => throw new NotImplementedException("fillIndex");
	// the selector's next position (wraps round); "" if it has none
	public static string nextSelector(BreechDef b) => throw new NotImplementedException("nextSelector");

	// ---------------------------------------------------------------- holds and animations
	public static bool gunMoved(double[] g) => throw new NotImplementedException("gunMoved");   // g: 6 numbers (AnimKey::gun)
	public static string holdName(int h) => throw new NotImplementedException("holdName");
	public static string holdKey(int h) => throw new NotImplementedException("holdKey");
	public static double defaultHandAngle(string which, string style = "") => throw new NotImplementedException("defaultHandAngle");   // firing, support, butt
	public static string heldWith(Design d) => throw new NotImplementedException("heldWith");   // "one hand", "two hands", or "" with no firing hand placed
	public static BodyHold holdOf(Design d, int h) => throw new NotImplementedException("holdOf");   // the hold as posed, or one worked out from the gun
	// animations: the slots a gun has (the fixed ones, then one per control other than the trigger), their names, how
	// long one runs (its last key, then back to the hold), and where the hands are at a moment of it
	public static List<string> animSlots(Design d) => throw new NotImplementedException("animSlots");
	public static string animSlotName(Design d, string slot) => throw new NotImplementedException("animSlotName");
	// Several versions of one animation (a few reloads, for variety): "reload", "reload~2", "reload~3"... The game picks
	// one of those that have keys at random each time (sim::playAnim). animBase drops the "~n"; animVersions lists the
	// slot's versions that exist (the plain one always first); newAnimVersion is the next free name.
	public static string animBase(string slot) => throw new NotImplementedException("animBase");
	public static List<string> animVersions(Design d, string slot) => throw new NotImplementedException("animVersions");
	public static string newAnimVersion(Design d, string slot) => throw new NotImplementedException("newAnimVersion");
	public static double animLength(Animation a) => throw new NotImplementedException("animLength");
	// a stripper clip in the support hand at time t: rounds still on it (-1: none in the hand), as the simulation would
	// have it with the magazine empty (for drawing it while the animation is edited)
	public static int clipAt(Design d, Animation a, double t) => throw new NotImplementedException("clipAt");
	public static int clipSizeOf(Design d) => throw new NotImplementedException("clipSizeOf");   // rounds a stripper clip holds for this gun (its magazine's setting, else 5)
	public static AnimHands animAt(Design d, Animation a, double t) => throw new NotImplementedException("animAt");
	public static AnimHands animEditAt(Design d, Animation a, double t) => throw new NotImplementedException("animEditAt");   // editing: past the last key the hands stay put
	public static Animation defaultInspect(Design d) => throw new NotImplementedException("defaultInspect");   // a plain look over the gun (it's brought up and turned), for a gun with no "inspect"

	// ---------------------------------------------------------------- attachments
	// a light's or laser's colour, its own or its kind's
	public static uint beamColorOf(AttachDef a) => throw new NotImplementedException("beamColorOf");
	public static List<ReticleMark> defaultReticle(string opticKind) => throw new NotImplementedException("defaultReticle");   // a dot and ring (reflex), a duplex cross (scope)
	public static void autoAttach(Design d) => throw new NotImplementedException("autoAttach");   // fills in what isn't set by hand: the mount spot, the lenses
	public static List<string> attachJobs() => throw new NotImplementedException("attachJobs");
	public static string attachJobName(string job) => throw new NotImplementedException("attachJobName");

	// ---------------------------------------------------------------- energy weapons
	public static List<string> energyKinds() => throw new NotImplementedException("energyKinds");
	public static string energyKindName(string kind) => throw new NotImplementedException("energyKindName");
	public static string energyKindBlurb(string kind) => throw new NotImplementedException("energyKindBlurb");
	public static void energyKindDefaults(ref EnergyDef e, string kind) => throw new NotImplementedException("energyKindDefaults");   // the kind's usual speed, rate, damage, colour
	public static Design newEnergyWeapon() => throw new NotImplementedException("newEnergyWeapon");   // a starting energy weapon: a receiver, an emitter, a grip, a battery and an ammo counter
	public static Design newRailgun() => throw new NotImplementedException("newRailgun");   // a starting railgun: tungsten rails, six superconducting magnet coils, graphene fins
	// too heavy or too long to fire from the shoulder: it needs a tripod set down (the gun alone, not what's fitted to it).
	// kg, mm: its weight and length, always written
	public static bool needsTripod(Design d) => throw new NotImplementedException("needsTripod");
	public static bool needsTripod(Design d, out double kg, out double mm) => throw new NotImplementedException("needsTripod");
	// (0.10.5) tripods stand on the ground where the player sets them down (not fitted to the gun): a tripod is an attachment
	// design with job "tripod"; its head is its mount spot (attach.at), its feet its lowest point
	public static Design builtinTripod() => throw new NotImplementedException("builtinTripod");   // the ready-made one: a cradle on a pintle, three legs, its head 850 mm up
	public static double tripodFootY(Design t) => throw new NotImplementedException("tripodFootY");   // design mm (y down): its lowest point
	public static V2 tripodHead(Design t) => throw new NotImplementedException("tripodHead");          // where a gun sits on it (design mm)
	// where a gun sits on a tripod: a mount point named "Tripod" on any part, else under its balance point (design mm, z across;
	// z always written)
	public static V2 gunTripodPoint(Design g) => throw new NotImplementedException("gunTripodPoint");
	public static V2 gunTripodPoint(Design g, out double z) => throw new NotImplementedException("gunTripodPoint");
	// a gun turned into an energy weapon (0.9.24, for blasters made from real guns): the same parts as its looks, the shots
	// leaving along its bore, its first magazine the battery (else its own power), named "... (energy)"
	public static Design energyFromGun(Design g) => throw new NotImplementedException("energyFromGun");

	// ---------------------------------------------------------------- layers, sights
	public static void magazineLayer(Design d) => throw new NotImplementedException("magazineLayer");   // a gun with a magazine keeps it in a layer of its own, "Magazine" (made when needed; parts in Main are moved there)
	// The point on the sight line (extended either way) at this x
	public static V2 sightPointAtX(SightDef s, double x) => throw new NotImplementedException("sightPointAtX");
	public static void autoSights(Design d) => throw new NotImplementedException("autoSights");   // a sight line laid along the top of the gun, from over the breech to the muzzle
	// Can it fire at all: drawn fire control (a striker part), or a part marked as the fire control group, or an older
	// design that doesn't need one. `why` says what's missing (written only when it can't).
	public static bool hasFireControl(Design d) => throw new NotImplementedException("hasFireControl");
	public static bool hasFireControl(Design d, ref string why) => throw new NotImplementedException("hasFireControl");
	// editor layers: the one with this id (Main if there's none), whether a part is shown / can be picked
	public static EdLayer layerOf(Design d, int id) => throw new NotImplementedException("layerOf");
	public static bool partShown(Design d, BodyDef b) => throw new NotImplementedException("partShown");
	public static bool partLocked(Design d, BodyDef b) => throw new NotImplementedException("partLocked");
	public static bool partFaint(Design d, BodyDef b) => throw new NotImplementedException("partFaint");        // its layer is shown faint (see-through, not pickable)
	public static bool partPickable(Design d, BodyDef b) => throw new NotImplementedException("partPickable");  // shown, not locked, not faint: the editor's tools can pick it

	// ---------------------------------------------------------------- shape helpers: the outline actually used for physics and drawing
	public static void fixShape(BodyDef b) => throw new NotImplementedException("fixShape");   // keep rad/bulge sized to pts
	public static List<V2> outlineOf(BodyDef b) => throw new NotImplementedException("outlineOf");
	public static V2 centroidOf(BodyDef b) => throw new NotImplementedException("centroidOf");
	public static int magStackOf(BodyDef b) => throw new NotImplementedException("magStackOf");   // 1 or 2: a magazine's stack, set by hand or fitted
	// The top round's angle and the follower's push, degrees from the bore (see BodyDef::roundAngle), as they work out:
	// set by hand, else from the magazine's shape. False if it isn't a box magazine (a tube, a belt...). (Written only when true.)
	public static bool magFeedAngles(Design D, BodyDef b, ref double roundDeg, ref double feedDeg) => throw new NotImplementedException("magFeedAngles");
	// Where a magazine's top round lies, as drawn: its middle and the way it points (toward the muzzle), design mm.
	// (Written only when true.)
	public static bool magMouth(Design D, BodyDef b, ref V2 mid, ref V2 fwd) => throw new NotImplementedException("magMouth");
	// The side the magazine sticks out (+1 right, -1 left, 0 none): a swung-out one (sideways) or an older fitted one
	public static int magSideOf(BodyDef b) => throw new NotImplementedException("magSideOf");
	// For the physics: every swung-out magazine (BodyDef::sideways) becomes a side magazine fed across the gun (only its
	// mouth in the side view, as long as it sticks out, its well holding it at the mouth). Applied to the simulation's
	// own copy of the design; the drawn magazine keeps its shape for the eye.
	public static void sideMagsForSim(Design D) => throw new NotImplementedException("sideMagsForSim");
	// bulge: filled with each edge's bow when not null
	public static List<V2> circlePts(V2 c, double r, List<double> bulge) => throw new NotImplementedException("circlePts");

	// ---------------------------------------------------------------- editing operations (Sprocket-style shaping)
	public static List<BodyDef> splitBody(BodyDef b, V2 a, V2 c) => throw new NotImplementedException("splitBody");   // knife cut along segment a-c; returns the pieces (1 if no cut)
	public static void mirrorBody(BodyDef b, V2 a, V2 c) => throw new NotImplementedException("mirrorBody");          // reflect across the line through a and c
	public static BodyDef mirrorImage(BodyDef src) => throw new NotImplementedException("mirrorImage");                // src reflected by its mirror link (shape and look)
	public static void setMirrorPlane(BodyDef b, int axis, double at) => throw new NotImplementedException("setMirrorPlane");   // b's mirror link reflects over that plane (0.10.9)
	public static bool mirroredOver(BodyDef b, int axis, double at) => throw new NotImplementedException("mirroredOver");       // b's mirror link is that plane
	public static BodyDef reflectedOver(BodyDef b, int axis, double at) => throw new NotImplementedException("reflectedOver");  // b's shape and look reflected over that plane (its own mirror link kept)
	public static int movePlaneMirrors(Design d, int axis, double from, double to) => throw new NotImplementedException("movePlaneMirrors");   // live mirrors over a plane follow it when it moves; how many pairs
	public static bool mirrorMatches(BodyDef src, BodyDef other) => throw new NotImplementedException("mirrorMatches");        // other already is src's mirror image
	public static int mirrorPartner(Design d, int bodyIndex) => throw new NotImplementedException("mirrorPartner");            // the other part of its live mirror, or -1
	// Keeps live mirrors in step. With `prev`: the part of each pair that changed since then is copied to the other (if
	// both changed, `prefer` when it's in the pair). Without: `prefer` is copied to its partner. Returns parts updated.
	public static int syncMirrors(Design d, Design prev = null, int prefer = -1) => throw new NotImplementedException("syncMirrors");
	public static void flipBody(BodyDef b, bool horizontal) => throw new NotImplementedException("flipBody");   // flip about its own centre
	// a round part's turning axis, as an angle (degrees, the side view): what roundAxis gives now
	public static double roundAxisAngle(BodyDef b) => throw new NotImplementedException("roundAxisAngle");
	// a round part turned by deg (call before its outline turns): its axis goes with it
	public static void turnRoundAxis(BodyDef b, double deg) => throw new NotImplementedException("turnRoundAxis");
	public static int subdivideBody(BodyDef b) => throw new NotImplementedException("subdivideBody");   // add a vertex in the middle of every edge, longest first, up to
	                                                                                                    // MAX_CORNERS; returns how many were added
	public static void simplifyBody(BodyDef b, int maxCorners = MAX_CORNERS) => throw new NotImplementedException("simplifyBody");   // drop the corners that change the shape least
	// How far (mm) a coil spring with nothing inside it can be squeezed before it buckles sideways: the spring
	// standard's formula (EN 13906-1) for ends seated flat, from its free length and mean coil diameter. A spring
	// short for its width never buckles (returns a huge number).
	public static double bucklingSqueeze(double freeLen, double coilDia, double wire) => throw new NotImplementedException("bucklingSqueeze");
	// How far this coil spring can be squeezed before it bows out sideways (mm; 1e9 = never): a guide rod part, or its own
	// rod over 90% of the free length, stops it; a shorter rod leaves the uncovered length free to buckle.
	public static double springBuckleAt(JointDef j, double lenMM = -1) => throw new NotImplementedException("springBuckleAt");   // squeeze (mm) where it bows out; lenMM = its length now (a rod covers more of a squeezed spring)
	public static double springRodDia(JointDef j) => throw new NotImplementedException("springRodDia");   // its rod's diameter as drawn (mm)
	public static double springRodLen(JointDef j) => throw new NotImplementedException("springRodLen");   // its rod's length (mm)

	// ---------------------------------------------------------------- engravings
	// Engravings (see MarkDef): keep them on their part when it's moved, turned, flipped or mirrored as a whole, or made
	// thicker or moved in depth (call after edits; cheap when there are none). Reshaping the outline leaves them where they are.
	public static void followMarks(BodyDef b) => throw new NotImplementedException("followMarks");
	// The way a part's track lets it slide from where it sits (degrees, as BodyDef::ctrlDir: 0 forward, 90 down), if it has
	// one: a button's natural push direction. (deg written only when true.)
	public static bool trackDirection(Design d, string partId, ref double deg) => throw new NotImplementedException("trackDirection");
	// A mark as lines to draw (design mm), each point with its surface direction: text is spelt out in a single-stroke
	// lettering (capitals, figures and common signs; small letters are written as capitals).
	public static List<List<MarkPt>> markLines(MarkDef m) => throw new NotImplementedException("markLines");
	// flat, x right, y up, centred (width: always written)
	public static List<List<V2>> strokeText(string text, double height) => throw new NotImplementedException("strokeText");
	public static List<List<V2>> strokeText(string text, double height, out double width) => throw new NotImplementedException("strokeText");
	public static P3d textRightFor(P3d n, double turnDeg) => throw new NotImplementedException("textRightFor");   // the way text reads on a surface facing n (design axes), turned by turnDeg

	// ---------------------------------------------------------------- shaped in depth
	// Shaped in depth (see BodyDef::depthOff): whether a part is, keeping it in step after its outline changed (call after
	// edits), its corners on the near and far faces (x, y, z in mm), how deep it reaches, and its outline where the plane
	// at depth z cuts it (one or more pieces)
	public static bool depthShaped(BodyDef b) => throw new NotImplementedException("depthShaped");
	public static void normalizeDepth(BodyDef b) => throw new NotImplementedException("normalizeDepth");
	public static void depthRings(BodyDef b, List<P3d> nearR, List<P3d> farR) => throw new NotImplementedException("depthRings");   // (the lists are cleared and filled)
	public static void depthSpan(BodyDef b, out double z0, out double z1) => throw new NotImplementedException("depthSpan");
	public static List<List<V2>> depthSection(BodyDef b, double z) => throw new NotImplementedException("depthSection");
	public static List<int> triangulateOutline(List<V2> p) => throw new NotImplementedException("triangulateOutline");   // ear clipping, any winding: index triples
	// the solid as triangles (outward, x y z mm): near face, far face, then two per side wall (tag: -1 near, -2 far, else the edge)
	// (v, tri and tag are filled in place; tag may be null)
	public static void depthTriangles(BodyDef b, List<P3d> v, List<int> tri, List<int> tag = null) => throw new NotImplementedException("depthTriangles");

	// ---------------------------------------------------------------- free 3D meshes
	// Free 3D meshes (BodyDef::mesh): whether a part is one; turning a part into one (its solid as it is now, shaped in
	// depth or not); its triangles (with which face each came from); its span in depth; its outline(s) where the plane at
	// depth z cuts it; and keeping the outline in step with it (call after edits: whole-part moves of the outline, depth
	// or thickness carry the mesh along, then the outline is set from the mesh).
	public static bool meshShaped(BodyDef b) => throw new NotImplementedException("meshShaped");
	public static void meshFromPart(BodyDef b) => throw new NotImplementedException("meshFromPart");
	public static void meshTriangles(MeshDef m, List<int> tri, List<int> faceOf = null) => throw new NotImplementedException("meshTriangles");   // (filled in place; faceOf may be null)
	public static void meshSpan(MeshDef m, out double z0, out double z1) => throw new NotImplementedException("meshSpan");
	public static List<List<V2>> meshSection(MeshDef m, double z) => throw new NotImplementedException("meshSection");
	public static void meshSync(BodyDef b) => throw new NotImplementedException("meshSync");
	public static P3d meshFaceNormal(MeshDef m, int f) => throw new NotImplementedException("meshFaceNormal");   // outward, unit
	public static P3d meshFaceCentre(MeshDef m, int f) => throw new NotImplementedException("meshFaceCentre");
	public static void meshOrient(MeshDef m) => throw new NotImplementedException("meshOrient");                 // turn every face to wind outward
	// Editing: cut every face the plane (axis 0 x, 1 y, 2 z = at) crosses, adding corners where it crosses edges (a ring
	// of new corners round the part: drag them to cave it in or bulge it out); returns the new corners. Extrude a face
	// `dist` mm along its outward direction (new side faces); returns the moved face's corners. Split a face across from
	// one corner to another. Remove corners (their faces close up; refused if it would leave fewer than 4).
	public static List<int> meshCut(MeshDef m, int axis, double at) => throw new NotImplementedException("meshCut");
	public static List<int> meshExtrude(MeshDef m, int face, double dist) => throw new NotImplementedException("meshExtrude");
	// Several faces pushed out together (each corner along the average outward direction of its picked faces), as one
	// block: faces that share an edge stay joined, side walls only round the outside edge. Returns the moved corners.
	public static List<int> meshExtrudeFaces(MeshDef m, List<int> faces, double dist) => throw new NotImplementedException("meshExtrudeFaces");
	// The corners joined into one at `at` (faces closing up round it; faces left with under 3 corners go). Returns the
	// joined corner's index, or -1 if it would leave too little of the part.
	public static int meshMergeVerts(MeshDef m, List<int> verts, P3d at) => throw new NotImplementedException("meshMergeVerts");
	// A new edge between corners a and b across a face they share (it's split in two). False if no face has both, or
	// they're already neighbours.
	public static bool meshConnect(MeshDef m, int a, int b) => throw new NotImplementedException("meshConnect");
	// A new corner part way (t) along the edge a-b, put into every face that has that edge. Returns it, or -1.
	public static int meshSplitEdge(MeshDef m, int a, int b, double t = 0.5) => throw new NotImplementedException("meshSplitEdge");
	// The side edge (across the thickness) at outline corner v of a flat part split in two: the part made a 3D mesh
	// first. Returns the new mesh corner, or -1 (turned/leaned parts, or no such edge).
	public static int splitSideEdge(BodyDef b, int v, double t = 0.5) => throw new NotImplementedException("splitSideEdge");
	// Every side edge split at the middle of the thickness (a ring of corners round the part). Returns the new corners.
	public static List<int> splitAllSideEdges(BodyDef b) => throw new NotImplementedException("splitAllSideEdges");
	// (verts is taken by value in C++: copy it before changing it)
	public static bool meshRemoveVerts(MeshDef m, List<int> verts) => throw new NotImplementedException("meshRemoveVerts");
	// Two parts' side outlines combined: op 0 merge (union), 1 keep the overlap (intersect), 2 cut b away from a. False (with
	// why) when there's nothing to combine. The result fits the corner limit, within a grid step or so of the true shape.
	// out: filled in place; why: written only on failure; rad: given (not null): rounded corners that survive keep their rounding
	public static bool combineOutlines(BodyDef a, BodyDef b, int op, List<V2> @out) => throw new NotImplementedException("combineOutlines");
	public static bool combineOutlines(BodyDef a, BodyDef b, int op, List<V2> @out, ref string why, List<double> rad = null) => throw new NotImplementedException("combineOutlines");
	// Cuts corners off flat (a chamfer, or bevel in side view), each `size` mm back along both edges; `which` empty (or
	// null) = all corners. Stops at the corner limit. Returns how many were cut.
	public static int chamferCorners(BodyDef b, double size, List<int> which = null) => throw new NotImplementedException("chamferCorners");
	public static int splitEdge(BodyDef b, int edge) => throw new NotImplementedException("splitEdge");   // add a vertex in the middle of one edge (on its curve); returns its index,
	                                                                                                      // or -1 when the part already has MAX_CORNERS

	// ---------------------------------------------------------------- welding and mechanisms
	// Welding: parts that share a weld tag move as one piece. weldParts joins two parts (and whatever each was already
	// welded to); unweld takes one part out of its piece. weldJointsToTags turns the weld joints older blueprints used
	// into tags (a part welded to the ground becomes fixed).
	public static void weldParts(Design d, string a, string b) => throw new NotImplementedException("weldParts");
	// (0.10.0, the owner's backlog: "mechanism helpers: ready-made toggles, levers, cams to drop in and reshape") a working
	// mechanism of plain parts and ordinary joints put in at `at` (design mm), held by the frame part there (else the
	// first fixed part, else the ground): "toggle" (two links on three pins and a bolt that slides back, a spring pushing it
	// home: the knee folds up as the bolt goes back), "lever" (a bar on a pin with a return spring), "cam" (a slide whose
	// slanted slot lifts a follower as it goes back). The new parts pass through others (Solid: none) until given layers.
	// Returns the new parts' ids.
	public static List<string> addMechanism(Design d, string kind, V2 at) => throw new NotImplementedException("addMechanism");
	// (0.9.38, the owner's: "tell me why a mechanism is unstable") a check of how the parts are joined, done on the drawing
	// alone: loose moving parts, parts held twice (pinned at two spots, pinned and sliding in the same part), pins outside
	// their parts, track riders off their slot, a frame part riding a moving part's track, moving parts drawn into each
	// other. Plain words; part/joint name what to select (-1: none)
	public static List<MechProblem> mechanismProblems(Design d) => throw new NotImplementedException("mechanismProblems");
	// (0.10.17) the same from the running physics: the gun run untouched for a moment (liveproblems.cpp)
	public static List<MechProblem> liveProblems(Design d, double seconds = 0.6) => throw new NotImplementedException("liveProblems");
	// Every part a joint holds (a pin: a, b and its further parts; "world" left out)
	public static List<string> jointParts(JointDef j) => throw new NotImplementedException("jointParts");
	// A part is gone: joints on it go, except a pin that still holds two or more parts, which just lets it go
	public static void dropPartJoints(Design d, string id) => throw new NotImplementedException("dropPartJoints");
	public static void unweld(Design d, string id) => throw new NotImplementedException("unweld");
	public static List<int> weldedWith(Design d, int i) => throw new NotImplementedException("weldedWith");   // the parts in i's piece (including i)
	public static void weldJointsToTags(Design d) => throw new NotImplementedException("weldJointsToTags");

	// ---------------------------------------------------------------- magazine maker
	// A fitted magazine reshaped by hand keeps its shape from then on; its rounds keep their place (they're laid along a
	// round path made from where they were).
	public static void freezeMagazine(BodyDef b, Cartridge c) => throw new NotImplementedException("freezeMagazine");
	public static List<V2> autoRoundPath(BodyDef b, Cartridge c) => throw new NotImplementedException("autoRoundPath");   // where the rounds sit when nothing is drawn: feed spot first
	public static void generateMagazine(Design d, int bodyIndex) => throw new NotImplementedException("generateMagazine");   // rebuild the magazine shape and its well
	// point on the magazine centreline, s mm below the lips (phiDeg: its angle there, always written; C++ passes nullptr
	// when it isn't wanted: the overload without it)
	public static V2 magCentre(MagGen g, double s) => throw new NotImplementedException("magCentre");
	public static V2 magCentre(MagGen g, double s, out double phiDeg) => throw new NotImplementedException("magCentre");

	// ---------------------------------------------------------------- blueprints
	// JSON in the same format as the browser prototype (extra fields are ignored there).
	public static string designToJson(Design d, bool pretty = false) => throw new NotImplementedException("designToJson");   // stamps the current version and format
	// A note for the user if the blueprint came from a newer Gunsmith3D, "" otherwise.
	public static string blueprintVersionNote(Design d) => throw new NotImplementedException("blueprintVersionNote");
	// out: set only when it reads (a failed read leaves it as it was); err: written only on failure
	public static bool designFromJson(string text, ref Design @out) => throw new NotImplementedException("designFromJson");
	public static bool designFromJson(string text, ref Design @out, ref string err) => throw new NotImplementedException("designFromJson");

	// Height of the baseplate (mm, y down): below every part, with room for magazines to drop clear.
	public static double groundLevelMM(Design d) => throw new NotImplementedException("groundLevelMM");

	// ---------------------------------------------------------------- bolts
	// How far (degrees) a turning bolt turns from shut before its lugs are free and it can be drawn back
	public static double boltUnlockDeg(BodyDef d) => throw new NotImplementedException("boltUnlockDeg");
	public static double materialStrengthMPa(string material) => throw new NotImplementedException("materialStrengthMPa");   // what it takes before it gives (yield, roughly)
	// A turning bolt's lugs against a shot: how many times stronger they are than the push they hold (< 1: they shear).
	// 0 when it has no designed lugs. `why`: what decides it, in words (written when it has lugs).
	public static double lugStrength(Design d, BodyDef bolt) => throw new NotImplementedException("lugStrength");
	public static double lugStrength(Design d, BodyDef bolt, ref string why) => throw new NotImplementedException("lugStrength");
	// The ways a bolt can open (the Bolt tab's "How it locks"), made from the parts you have: a turning bolt (lift the
	// handle, then pull), a straight pull with a turning head (a bolt body with the handle drives the head round by a cam
	// as it's pulled: Steyr-Mannlicher, Schmidt-Rubin), a straight pull with a tilting bolt (the bolt's back drops behind
	// a shoulder; pulling lifts it out first: Lee Navy). Returns "" or what stopped it.
	public static string makeTurnBolt(Design d, int bolt) => throw new NotImplementedException("makeTurnBolt");
	public static string makeStraightPull(Design d, int bolt, double camLen = 16) => throw new NotImplementedException("makeStraightPull");
	public static string makeTiltingBolt(Design d, int bolt, double rise = 2.5) => throw new NotImplementedException("makeTiltingBolt");
	public static string boltActionKind(Design d, int bolt) => throw new NotImplementedException("boltActionKind");   // "turn", "straight", "tilt", "fixed", "slide"

	// ---------------------------------------------------------------- barrels
	// Barrels: where a barrel part's chamber mouth and muzzle are (design mm), and the firing system kept in step with the
	// barrels drawn: the first is the breech's chamber, the rest its further chambers, each with its own cartridge.
	// Does nothing in a design without barrel parts (older blueprints keep their placed breech face and muzzle).
	// (rear, muzzle written only when true)
	public static bool barrelEnds(BodyDef b, ref V2 rear, ref V2 muzzle) => throw new NotImplementedException("barrelEnds");
	public static void syncBarrels(Design d) => throw new NotImplementedException("syncBarrels");
	// (0.10.15) The owner's two coloured finish pictures (stained wood, blued steel) are grey now, tinted by the part's
	// colour like the others: the colour that gives their original look ("" for any other picture)
	public static string ownFinishColour(string texture) => throw new NotImplementedException("ownFinishColour");
	// the Barrel tool's kinds: BK_RIFLED, BK_SMOOTH, BK_MUSKET, BK_RIFLED_MUSKET (Design.Types2.cs)
	public static string barrelKindName(int k) => throw new NotImplementedException("barrelKindName");
	public static int barrelKindOf(BarrelDef b) => throw new NotImplementedException("barrelKindOf");
	public static BodyDef makeBarrelPart(V2 rear, V2 muzzle, Cartridge cart, int kind) => throw new NotImplementedException("makeBarrelPart");   // the Barrel tool's part (no id or name)
	public static void setBarrelKind(BodyDef b, int kind) => throw new NotImplementedException("setBarrelKind");        // made into another kind (bore and outline follow)
	public static Cartridge barrelProfileCart(BarrelDef b) => throw new NotImplementedException("barrelProfileCart");    // what its outline is sized round (a musket: its bore and plug)
	// after its cartridge or bore changed: the outline the tool drew for the old one is redrawn for the new one; a shape of
	// the player's own is only thickened where the chamber or bore would break through its wall (a 12 gauge chamber cut in
	// a 9 mm barrel used to take the whole barrel away)
	public static bool refitBarrel(BodyDef b, BarrelDef before) => throw new NotImplementedException("refitBarrel");
	// (0.10.14, the owner's: "dynamic naming of specific parts like the bolt or magazine") what a part is called from what
	// it does ("" = nothing special), and the renaming of parts whose names are automatic
	public static string roleName(Design d, BodyDef b) => throw new NotImplementedException("roleName");
	public static bool defaultPartName(string n) => throw new NotImplementedException("defaultPartName");   // "Part 7", "Part 7 copy"
	public static void autoNameParts(Design d) => throw new NotImplementedException("autoNameParts");
	public static List<string> cartsClosedBy(Design d, string part) => throw new NotImplementedException("cartsClosedBy");   // the cartridges of the chambers a part closes
	public static int barrelCount(Design d) => throw new NotImplementedException("barrelCount");

	// ---------------------------------------------------------------- example guns
	public static List<PresetInfo> presetList() => throw new NotImplementedException("presetList");
	public static Design loadPreset(string key) => throw new NotImplementedException("loadPreset");
}
