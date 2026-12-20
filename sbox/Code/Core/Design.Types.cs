// Gunsmith3D - design data (what the user draws). Units: millimetres, side elevation, y points down.
// (design.hpp, part 1: cartridges, magazines, cuts, barrels, meshes, marks, mounts, materials and BodyDef. V2 is in G.cs;
// the rest of the header is in Design.Types2.cs, its functions in Stubs/Design.Stubs.cs until translated.)
namespace PolyGun;

// A cartridge, described by the dimensions needed to draw it, feed it and work out its recoil.
public partial record class Cartridge : ICloneable<Cartridge> {
	public string name = "9x19mm";
	public double caseLen = 19.15, rimDia = 9.96, rimThick = 1.27, baseDia = 9.93;
	public double shoulderDia = 9.65, shoulderAt = 19.15, neckDia = 9.65;   // shoulderAt = caseLen for straight cases
	public double bulletDia = 9.01, oal = 29.69, noseLen = 7.5;
	public double bulletMass = 7.45;   // g
	public double velocity = 360;      // m/s, nominal
	public bool rimmed = false;
	// the bullet's shape. "auto" is the original generic ogive, kept so older blueprints behave as they always did.
	public string nose = "auto";          // auto, spitzer, round, flat, hollow, wadcutter, semiwad, ball, custom
	public double meplat = 0;             // flat tip, as a fraction of the bullet's diameter (0 = sharp)
	public double tailLen = 0, tailDia = 0.8;  // boat tail: length (mm) and base diameter as a fraction of the bullet's
	public double seat = 0;               // how deep the bullet sits in the case (mm); 0 = a usual depth for the case
	public List<V2> custom = new();       // nose "custom": the outline drawn by hand, (mm from the bullet's base, radius mm)
	public bool massFromShape = false;    // work the weight out from the shape (jacketed lead) instead of typing it
	// What kind of round it is. Older blueprints are all "centerfire" with one bullet, as before.
	//   centerfire  primer in the middle of the head
	//   rimfire     the priming is in the rim: the firing pin has to hit the rim's edge, not the middle
	//   shotshell   a hull (plastic or paper) on a brass head, crimped shut, holding shot or a slug; no bullet shows
	//   caseless    the propellant is the round's body and burns away: nothing is left to extract
	//   paper       (0.10.2) powder and bullet wrapped in paper: burns away like caseless, and a percussion cap on a nipple
	//               fires it (put on as the breech closes, as a pellet primer would)
	//   muzzle      (0.10.2) a muzzle-loader's load (powder and ball down the bore): made by the barrel, never picked
	public string kind = "centerfire";
	public int projectiles = 1;           // bullets, balls or pellets fired at once
	public double shotDia = 0;            // shotshells: pellet size, mm. 0 = a slug (bulletMass)
	public double headLen = 8;            // shotshells: the height of the brass head, mm
	public uint hullColor = 0xB0302AFF;   // shotshells: the hull's colour (RGBA)
	// (0.10.17) Bigger weapons. Two more kinds:
	//   recoilless  a case with a blow-out back: with a vent (BreechDef::venturi) behind it the gas goes out the back and
	//               cancels the recoil; in a closed breech it's simply a big, hard-kicking round
	//   rocket      the projectile carries its own motor: thrown out of the tube by `velocity` (a kick charge, or the
	//               motor burning in the tube), then the motor pushes it on. Nothing is left behind to extract.
	// A projectile can carry explosive (`fill`), set off by a fuze; any kind can (a cannon shell is an ordinary cased
	// round with a fill). Defaults reproduce older cartridges: solid, no motor, no fins.
	public string fill = "";              // "" solid, "he" high explosive, "frag" fragmentation (smaller blast, wider), "heat"
	                                      // shaped charge (small blast, goes through armour)
	public double fillGrams = 0;          // explosive, g (TNT)
	public string fuze = "impact";        // impact, time (goes off after fuzeTime even in the air)
	public double fuzeTime = 0;           // s; with an impact fuze, > 0 = it destroys itself then if it hasn't hit anything
	public double armAt = 0;              // m: it doesn't go off closer than this (a dud that just thumps in)
	public double motorGrams = 0;         // rocket: propellant in the motor, g
	public double motorBurn = 0.5;        // rocket: s it burns
	public double motorDelay = 0;         // rocket: s after leaving the tube before it lights (0 = at once)
	public double motorIsp = 180;         // rocket: how hard its propellant pushes (seconds of specific impulse)
	public int fins = 0;                  // fins round the tail (3 or more keep it point first without spin)
	public double finSpan = 0, finChord = 0;   // fins: tip to tip across, mm (0: the body's width x 1.6), and their length along it
	public bool tracer = false;           // a burning base you can watch fly
	public uint bodyColor = 0;            // the projectile's paint (0: bare metal)
	// (0.10.31) What it's loaded with and made of (ammo.hpp). The defaults are older cartridges exactly: velocity as typed
	// whatever the barrel, brass, the usual charge and walls, nothing that fouls, splits or bursts.
	public string powder = "";            // "" standard (as before), black, fast, medium, slow, cordite
	public string caseMat = "";           // "" brass, steel, copper, aluminum
	public double load = 1;               // the charge against the usual one (0.3..2): velocity by its square root, pressure faster
	public double wall = 1;               // the case's walls against usual ones (0.5..2): thin ones split
	public bool rocket() => kind == "rocket";
	public bool explosive() => !empty(fill) && fillGrams > 0;
	public double finSpanMM() => finSpan > 0 ? finSpan : max(bulletDia, baseDia) * 1.6;
	public double motorImpulse() => rocket() ? motorGrams / 1000.0 * motorIsp * 9.81 : 0;   // N*s
	public bool shot() => kind == "shotshell" && shotDia > 0;
	public double pelletMass() { double r = shotDia / 20.0; return 4.18879 * r * r * r * 11.34; }   // g, a lead ball
	public double payloadMass() => (shot() ? pelletMass() : bulletMass) * (projectiles < 1 ? 1 : projectiles);   // g, all of it
	public double headDia() => rimDia > baseDia ? rimDia : baseDia;
	public bool burnsAway() => kind == "caseless" || kind == "paper" || kind == "muzzle" || kind == "rocket";   // nothing left to extract
	public bool capFired() => kind == "paper" || kind == "muzzle";                                               // a percussion cap fires it
	public double impulse() => payloadMass() / 1000.0 * velocity * 1.35;   // N*s, payload plus a share for the gas
	public double energy() => 0.5 * payloadMass() / 1000.0 * velocity * velocity;   // J

	Cartridge ICloneable<Cartridge>.Clone() {
		var c = this with { };
		c.custom = copyList(custom);
		return c;
	}
}

// Procedural magazine settings (the magazine maker).
public partial record class MagGen : ICloneable<MagGen> {
	public bool on = false;
	public int stack = 2;              // 1 single stack, 2 double stack
	public double curve = 0;           // degrees the magazine bends forward over its length (banana mags)
	public double wall = 1.2;          // mm
	public double angle = 0;           // degrees from straight down (follows the well); 180 = on top
	public int side = 0;               // 0 in the side view (below, above, slanted: see angle); +1 sticks out the right side, -1 the
	                                   // left: the rounds stack across the gun and come in sideways (the side view sees only the mouth)
	public V2 top;                     // top centre (feed lips), design coords
	public double H = 0, W = 0;        // generated height and width
	public double extraH = 0, extraW = 0;   // mm longer / wider than the cartridge and capacity need (0: just fitted)
	public bool byHand = false;        // reshaped by hand (corners, faces, scaled): its outline is kept as drawn, not refitted
	public List<V2> pts0 = new();      // (not saved) the outline as last fitted: an outline that no longer matches was reshaped by hand

	MagGen ICloneable<MagGen>.Clone() {
		var c = this with { };
		c.pts0 = copyList(pts0);
		return c;
	}
}

// A carve: a cutter of some shape pushed into a part from any direction, to some depth. Subtractive only.
public partial struct CarveDef {
	public string shape = "circle";       // circle, half (half circle), rect, tri, cove (a square corner less the circle through it: rounds an edge over)
	public V2 at;                         // where the cutter enters, side view (design mm)
	public double atZ = 0;                // ...and at what depth, relative to the part's centre (mm, + = near side)
	public double dx = 0, dy = 0, dz = -1;   // the way the cutter goes in (x forward, y down, z toward the near side)
	public double spin = 0;               // degrees: turns the shape about that direction
	public double w = 6, h = 6;           // mm across; circles and half circles stretch to w x h
	public double depth = 4;              // mm deep; 0 = right through
	public string name = "";              // the player's name for it ("" = described by its size)
	public CarveDef() { }
}

// A barrel (the Barrel tool): a round part with a chamber cut at its breech end for one cartridge, and a bore through
// to the muzzle. Its ends come from its own shape; the firing system takes its chamber and muzzle from it.
public partial record class BarrelDef : ICloneable<BarrelDef> {
	public bool on = false;
	public Cartridge cart = new Cartridge();   // what its chamber is cut for
	public bool rifled = true;           // false: smoothbore
	public double twist = 254;           // rifling: mm of barrel per turn (254 = 1 in 10")
	public int grooves = 6;
	public int muzzleEnd = 1;            // which end is the muzzle, along the part's axis: +1 or -1
	// (0.10.2) Loaded from the muzzle: a breech plug closes its back end and no chamber is cut. Powder, then a ball (or
	// a paper cartridge holding both) go down the bore and are rammed home; a percussion cap on the nipple fires it.
	// The bore is any size: the load is worked out from it (core/muzzle.cpp), not picked from a list of cartridges.
	// "" = an ordinary barrel, chambered for `cart` (older blueprints).
	public string kind = "";
	public double bore = 13.72;          // muzzle: across the lands, mm (.54)
	public double powder = 0;            // muzzle: grains of black powder a load (0 = the usual for this bore and length)
	public double ball = 0;              // muzzle: the ball's diameter, mm (0 = the usual fit for the projectile and patch)
	public string shot = "ball";         // muzzle: ball (round), minie (hollow base, expands), conical (solid)
	public bool patch = true;            // muzzle: a greased cloth patch round a round ball
	public bool paper = false;           // muzzle: loaded from paper cartridges (powder and ball wrapped together: quicker)
	// (0.10.17) its bore and chamber are taken out of its weight (a tube weighs what its walls do). New barrels; older
	// blueprints kept their solid weight, so they behave as before. JSON `weighed` only when true.
	public bool weighed = false;
	public bool muzzle() => on && kind == "muzzle";

	BarrelDef ICloneable<BarrelDef>.Clone() {
		var c = this with { };
		c.cart = L.cl(cart);
		return c;
	}
}

// A point in 3D (design mm: x forward, y down, z depth). C++ builds one as P3d{x, y, z}: here new P3d(x, y, z).
public partial struct P3d {
	public double x, y, z;
	public P3d(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }
}
// A part made as a free 3D mesh (the 3D vertices tool): its corners anywhere in 3D (design mm: x forward, y down, z depth
// as BodyDef::z) and its faces as loops of corner numbers, each turning counter-clockwise seen from outside. When set,
// it is the part's shape: the display draws it, the physics cuts it into slabs through its depth, and the outline
// (pts, z, thick) is kept up to date from it (meshSync).
public partial record class MeshDef : ICloneable<MeshDef> {
	public List<P3d> v = new();
	public List<List<int>> f = new();

	MeshDef ICloneable<MeshDef>.Clone() {
		var c = this with { };
		c.v = copyList(v);
		c.f = copyLists(f);
		return c;
	}
}
// An engraving on a part's surface (the Engrave tool): a line drawn freehand, or a line of text. Looks only: it never
// changes how the part moves or collides. Points are in design mm like the outline (x, y down, z depth), lying on the
// surface; n is the surface's outward direction at each point. Text: pts[0] is its middle, `right` the way it reads.
public partial record class MarkDef : ICloneable<MarkDef> {
	public List<P3d> pts = new(), n = new();
	public string text = "";                   // "" = a drawn line
	public double size = 4;                    // text: capital height (mm)
	public P3d right = new P3d(1, 0, 0);       // text: the way it reads, along the surface
	public double width = 0.4;                 // the cut's width (mm)
	public string color = "#dcd8d0";           // the cut's colour (bright: bare metal showing through)

	MarkDef ICloneable<MarkDef>.Clone() {
		var c = this with { };
		c.pts = copyList(pts);
		c.n = copyList(n);
		return c;
	}
}
// Mounts for attachments. The gun has the mounts (rails and attachment points, made in the gun designer); attachments
// are designed and saved apart, and fitted to a gun's mounts outside the designer.
public partial struct RailDef {      // this part is a Picatinny rail (MIL-STD-1913): attachments clamp anywhere along it, slot to slot
	public bool on = false;
	public V2 a, b;          // end to end along its mounting face, side view (design mm)
	public int face = 0;     // which way the mounting face looks: 0 up, 1 down, 2 the gun's right side (+z), 3 its left (-z)
	public string @base = "";   // the part it sits on (welded to it)
	public RailDef() { }
}
public partial struct MountDef {     // an attachment point on a part's surface: it takes attachments with the same type
	public string type = "Custom";
	public V2 at; public double atZ = 0;   // where: design mm, z from the part's middle (+ toward the gun's right side)
	public double nx = 0, ny = -1, nz = 0;   // out of the surface (y points down)
	public double spin = 0;  // degrees: which way an attachment on it faces, about that
	public MountDef() { }
}
// What a part is made of: how heavy (density), how it slides on other parts (friction, against steel = 1), its usual
// colour, and (career mode) what it costs and how long it takes to shape against steel
public partial struct MaterialInfo {
	public string id = "", name = ""; public double density; public double friction; public string color = ""; public double costPerKg; public double hoursK; public string tip = "";
	public bool space = false;   // space: a space-age material, offered for energy weapons (heat.cpp has their heat numbers)
	public MaterialInfo() { }
	// C++'s aggregate initialisation {id, name, density, friction, color, costPerKg, hoursK, tip[, space]}
	public MaterialInfo(string id, string name, double density, double friction, string color, double costPerKg, double hoursK, string tip, bool space = false) {
		this.id = id; this.name = name; this.density = density; this.friction = friction; this.color = color;
		this.costPerKg = costPerKg; this.hoursK = hoursK; this.tip = tip; this.space = space;
	}
}

public partial record class BodyDef : ICloneable<BodyDef> {
	public string id = "", name = "";
	public bool @fixed = false;
	public string layer = "none";          // "none", "A", "B", "C"
	public double thick = 10;              // depth in mm (also drives mass)
	public double z = 0;                   // depth position of its centre, mm (+ = the near side in side view, 0 = the bore)
	public double mass = 0;                // grams; 0 = from its volume and material
	public string material = "";           // what it's made of (materials() ids); "" = steel (older blueprints)
	public double damp = 0;                // friction-like damping, 1/s
	public string color = "#8e9ab4";
	public string texture = "";            // a picture from user/textures on its surface ("" = plain colour); the colour tints it
	public double texScale = 40;           // mm before the picture repeats
	public double texAngle = 0;            // (0.10.15) the picture turned on the part, degrees (JSON texAngle only when set)
	public double bump = 0.5;              // (0.10.9) how deep the finish picture's relief looks, 0 flat..1 (looks only; JSON `bump` only when not 0.5)
	public double wear = 0;                // rust and grime 0 (clean) .. 1 (the worst): rust pits and scratches on metal, scratches,
	                                       // pits and cracks on wood and plastics; rusty metal also grips (friction). JSON "wear"
	public bool ghost = false;             // drawn see-through in X-ray mode
	public double opacity = 1;             // how solid it looks: 1 solid .. 0.05 nearly clear (glass, see-through magazines); looks only
	public double shade = 0;               // smooth shading: faces meeting at less than this many degrees are lit as one smooth
	                                       // surface, sharper corners stay crisp (0: flat faces, as before); looks only. JSON "shade"
	public BarrelDef barrel = new BarrelDef();
	public RailDef rail = new RailDef();   // a Picatinny rail (the Rail tool)
	public List<MountDef> mounts = new();  // attachment points on it (the Mount tool)
	public double tiltX = 0, tiltY = 0;    // degrees: leaned out of the side view about the part's middle (X: about the
	                                       // gun's length, + top toward you; Y: about the upright, + front toward you)
	public double rotZ = 0;                // (0.9.39) degrees it has been turned in the side view, so the panel can show an absolute
	                                       // X / Y / Z rotation; the outline itself carries the turn (JSON rotZ only when set)
	public double smooth = 0;              // 0..1: rounds the front and back edges (grips, dehorned slides). Looks only.
	// slides across the gun (0.9.35): the whole welded piece can move sideways between these, in mm from where it's
	// drawn (both 0: it can't), with a spring pushing it back to where it's drawn (N/mm, 0: none)
	public double acrossMin = 0, acrossMax = 0, acrossK = 0;
	// swings out across the gun (0.10.17, Alpha 10): the whole welded piece turns about a hinge line lying in the side
	// view (a swing-out crane, a side-folding stock, a flip-up cover), out of the side view toward you or away.
	// Simplified, as the physics works in the side view: at home it's an ordinary part; swung out (past 1 degree) it is
	// held where it was in the side view and stops colliding there, while its swing is stopped by any part its turned
	// shape would run into (JSON swing only when on)
	public partial struct Swing {
		public bool on = false;
		public V2 at = new V2(0, 0);    // a point on the hinge line (design mm)
		public double dir = 0;          // the hinge line's direction in the side view (degrees, 0 = along the gun)
		public double z = 0;            // the hinge's depth (mm across the gun)
		public double min = 0, max = 90;   // how far it turns (degrees; + = the part's far-from-hinge side comes toward you)
		public double k = 0;            // spring back toward as drawn (N mm per degree; 0 = none)
		public Swing() { }
	}
	public Swing swing = new Swing();
	public bool nameAuto = false;          // (0.10.14) its name was given by the game from what it does ("Bolt (9x19mm)"), so it
	                                       // follows along; typing a name clears it. "Part 7"-style names count as automatic too.
	public bool bolt = false;              // marked as a bolt (the panel's Bolt section): it closes the breech
	public int edLayer = -1;               // the editor layer it's in (Design::layers id; 0 = Main). -1: new, not placed yet
	                                       // (the designer puts it in the layer you're working on). Editing only: no physics
	public bool counter = false;           // an ammo counter display: the rounds (or charge) left shown on its faces (looks only)
	public uint counterColor = 0x40E0FFFF; // RGBA of its digits
	public partial struct CounterLook {            // (0.9.28, the owner's: "ammo counters need to be more configurable, a lot more")
		public string face = "sides";      // sides (both), near, far, top, bottom, back, front
		public string show = "rounds";     // rounds, both (12/30), percent, bar, heat
		public int digits = 0;             // at least this many (leading zeros)
		public double size = 0;            // digits' height, mm (0: as big as fits)
		public int turn = 0;               // degrees on the face: 0, 90, 180, 270
		public double dx = 0, dy = 0;      // nudged across the face, mm
		public double weight = 1;          // how thick the digits' lines are (x the usual)
		public string label = "";          // a line of text above ("AMMO")
		public int lowAt = 25;             // % of full at which it turns its low colour (0: never)
		public uint lowColor = 0xFF4632FF;
		public bool flash = false;         // flashes when low
		public bool panel = false;         // a backing screen behind the digits
		public uint panelColor = 0x0A1016FF;
		public int barCells = 10;          // a bar: how many cells
		public CounterLook() { }
		// C++'s operator==
		public bool equals(CounterLook o) {
			return face == o.face && show == o.show && digits == o.digits && size == o.size && turn == o.turn && dx == o.dx && dy == o.dy && weight == o.weight
				&& label == o.label && lowAt == o.lowAt && lowColor == o.lowColor && flash == o.flash && panel == o.panel && panelColor == o.panelColor && barCells == o.barCells;
		}
	}
	public CounterLook cnt = new CounterLook();
	public bool glows = false;             // (0.9.28) it glows by itself: tritium sights, glow paint (looks, and a little light)
	public uint glowColor = 0x46FF6EFF;    // RGBA (tritium green)
	public double glowLight = 0.3;         // 0..1: how much light it throws round it in the dark
	public bool heatSink = false;          // cooling fins: its surface sheds heat three times as well (heat.cpp)
	public bool magnet = false;            // a railgun's magnet coil: each one along the rails makes it more efficient
	public bool fcg = false;               // marked as the fire control group: the built-in trigger, sear and hammer/striker
	                                       // live here (with the selector's positions in the breech's settings)
	public bool rollOn = false;            // rotates about the bore (rotating bolt)
	public double rollMin = 0, rollMax = 90;   // degrees (the throw: rollMax - rollMin; 90 a Mauser, 60 a Lee-Enfield)
	public double handle = 0;              // bolt handle length, mm
	// (0.9.7) a turning bolt's locking lugs, designed: they're drawn on it and they lock it. A lug has to turn through its
	// own width to leave its seat, so wide lugs need a long turn (more than the throw: it never opens); their size against
	// the cartridge's push decides whether they hold (too small: they shear on the shot). JSON "lugs" only when on.
	public partial struct Lugs {
		public bool on = false;
		public int count = 2;                  // spaced evenly round the bolt
		public double length = 9, height = 3;  // mm along the bolt, mm standing out from it
		public double width = 45;              // degrees round the bolt each one covers
		public double at = 2;                  // mm back from the bolt's front (or its back, rear lugs)
		public bool rear = false;              // at the back of the bolt (a Lee-Enfield) instead of its head
		public double angle = 0;               // degrees round the bolt the first sits at when locked (0: toward you)
		public string color = "";              // "" = the bolt's own
		public Lugs() { }
	}
	public Lugs lugs = new Lugs();
	// its handle (the built-in one, `handle` mm long), drawn as chosen. JSON "handleLook" only when not the defaults
	public string handleShape = "straight"; // straight, bent (down at the end), swept (back toward the stock), flat (a butter knife)
	public string handleKnob = "ball";      // ball, pear, flat, none
	public double handleAt = 0.78;          // where along the bolt (0 its back, 1 its front)
	public double handleRest = 20;          // degrees below level, the bolt turned shut
	public double knobSize = 0;             // mm across (0: from the handle's length)
	public string handleColor = "";         // "" = the old brass look
	public bool magazine = false;          // a magazine: removable (rides in a magwell joint), or built in (magFixed)
	public bool magFixed = false;          // built in: part of the gun and loaded in place (internal box, tube, anything)
	public int sideways = 0;               // a side magazine: drawn (or fitted) in the side view like any other, then swung out
	                                       // across the gun about its top round, +1 to the right, -1 to the left (Sten, Sterling).
	                                       // The physics feeds it as a side magazine (sideMagsForSim); 0 = where it's drawn
	public List<V2> roundPath = new();     // how rounds sit inside (design coords, mm), from the feed end inward; empty = automatic
	public string roundStyle = "side";     // side: side by side across the path (a box); line: nose to tail along it (a tube)
	public string tubeFeed = "physical";   // a tube, with physical rounds: "physical" = the spring pushes each round out of the
	                                       // mouth, where parts you draw (a lifter) take it; "simple" = it reaches the chamber
	                                       // when the action opens (older blueprints)
	public int magCap = 10;                // rounds when full
	// feed lips and spring (physical feeding). The defaults are fitted to the cartridge; these nudge them.
	public double lipHeight = 0;           // mm the top round sits above (+) or below (-) where the lips would normally hold it
	public double lipRelease = 0.45;       // the lips let the round go once it has been pushed this far forward (fraction of its length;
	                                       // not in the panel yet: the round is also let go as soon as its nose enters the chamber)
	public double magSpring = 1;           // follower spring strength against a standard spring (1): how hard and fast rounds come up
	// any box magazine, fitted or drawn by hand (0 = as before: the fitted magazine's stack, else single)
	public int magStack = 0;               // 1 single stack, 2 double stack (staggered)
	// the top round: the angle it lies at (and slides off the lips along), and the way the follower pushes it out, both
	// degrees from the bore (round: 0 = parallel to the bore, + nose up; feed: 90 = straight up toward the bore, less
	// leans it forward). Off: worked out from the magazine's shape and round path, as before.
	public bool roundSet = false, feedSet = false;
	public double roundAngle = 0, feedAngle = 90;
	public bool doubleFeed = false;        // double stack: feed alternately from each side (double position) instead of
	                                       // tapering to one central round (single position)
	// a belt: no spring; a part you draw (the pawl) moves it on one round each time it travels pawlStroke from where it
	// rests. Rounds wait in the tray at the lips; the rest of the belt hangs out of the side of the gun.
	public string feedPawl = "";           // "" = a spring brings rounds up (a box, a tube)
	public double pawlStroke = 10;         // mm
	// clips: "stripper" (reloading adds one clip of clipSize rounds at a time), "enbloc" (the clip goes in with the rounds:
	// it can only be loaded empty, and the empty clip is thrown out after the last round)
	public string clip = "none";
	public int clipSize = 5;
	public MagGen gen = new MagGen();
	// controls: parts you work with a key in Test mode (trigger, buttons, levers)
	public string ctrl = "none";           // none, button, lever, trigger
	public string key = "none";            // none, fire, magrelease, k1..k4
	public V2 ctrlPt;                      // where the finger pushes (design coords)
	public double ctrlDir = 180;           // push direction, degrees: 0 = forward (+x), 90 = down, 180 = rearward
	public double ctrlForce = 25;          // N
	// shape: control polygon plus rounded corners and curved edges
	public List<V2> pts = new();
	public List<double> rad = new();       // corner radius at each vertex (mm)
	public List<double> bulge = new();     // edge i (pts[i] -> pts[i+1]) bows outward by this much (mm, negative = inward)
	public List<CarveDef> carves = new();  // cut out of the shape in 3D, in order
	// Hollow (0.8.27): the part is a shell. Its inside is its outline brought in by the wall at each edge (`edges[i]`:
	// the edge from corner i to i+1, < 0 = `wall`, 0 = no wall there: that side is open), and it runs through the
	// depth between the near and far walls (`sides` mm thick; < 0 = `wall`, 0 = open right through). The physics treats
	// the inside as empty space, like a cut; not for round or leaned parts. JSON `hollow` only when on.
	public partial record class Hollow : ICloneable<Hollow> {
		public bool on = false; public double wall = 2; public double sides = -1; public List<double> edges = new();
		Hollow ICloneable<Hollow>.Clone() {
			var c = this with { };
			c.edges = copyList(edges);
			return c;
		}
	}
	public Hollow hollow = new Hollow();
	// Shaped in depth (empty: straight through, as drawn). Each corner has a point on the near face and one on the far
	// face: the near one is pts[i] at depth z + thick/2 + depthZn[i]; the far one is pts[i] + depthOff[i] at depth
	// z - thick/2 + depthZf[i]. The faces between are flat pieces between those points. depthRef: the outline these
	// were set for (so they can follow when corners are added or removed). Corners shaped this way are sharp.
	public List<V2> depthOff = new();
	public List<double> depthZn = new(), depthZf = new();
	public List<V2> depthRef = new();
	public MeshDef mesh = new MeshDef();   // a free 3D mesh (empty: shaped from the outline as above)
	public List<V2> meshRef = new();       // (not saved) the outline, depth and thickness last set from the mesh: when they're
	public double meshRefZ = 0, meshRefThick = 0;   // changed as a whole (moved, turned, flipped, thicker), the mesh goes along
	public ulong meshSig = 0;              // (not saved) a fingerprint of the mesh when the outline was last set from it
	public List<MarkDef> marks = new();    // engravings (looks only)
	public List<V2> markRef = new();       // (not saved) the outline, depth and thickness the marks were last placed for:
	public double markRefZ = 0, markRefThick = 0;   // when the whole part moves, turns or flips, they go with it (followMarks)
	public string weld = "";               // welded: every part with the same tag is one solid piece ("" = on its own)
	// A live mirror: two parts with the same tag are kept as mirror images of each other; edit either and the other
	// follows (shape, cuts, depth, thickness, tilt, look). "depth": across the gun (the far side's matching part);
	// "line": across the side-view line a-b. "" = not mirrored.
	public string mirror = "";
	public string mirrorKind = "depth";
	public V2 mirrorA, mirrorB;
	public double mirrorZ = 0;             // (0.10.9) "depth": the plane across the gun it's mirrored over (mm; 0 = the gun's middle). JSON only when set
	public bool round = false;             // turned: the outline spun about its long middle line (barrels, rods, bolts);
	                                       // its thickness is then its width across
	public int roundSides = 0;             // 0 = a circle; 3+ = that many flats (4 = the square bar it was drawn as, 8 = octagon)
	public double roundTurn = 0;           // degrees the cross-section is turned about the axis (0 = a flat on top)
	public double roundSweep = 360;        // degrees it goes round: less makes a wedge (a lug), centred on the Turn direction
	public int roundAxis = 0;              // the line it turns about, through its middle: 0 level (front to back), 1 upright,
	                                       // 2 along its own length (for parts drawn at a slant), 3 at roundAxisDeg (turned
	                                       // with the part: rotating a round part sets this, so its shape turns as drawn)
	public double roundAxisDeg = 0;        // roundAxis 3: the axis's angle in the side view, degrees (0 level, 90 upright)

	BodyDef ICloneable<BodyDef>.Clone() {
		var c = this with { };
		c.barrel = L.cl(barrel);
		c.mounts = copyList(mounts);
		c.roundPath = copyList(roundPath);
		c.gen = L.cl(gen);
		c.pts = copyList(pts);
		c.rad = copyList(rad);
		c.bulge = copyList(bulge);
		c.carves = copyList(carves);
		c.hollow = L.cl(hollow);
		c.depthOff = copyList(depthOff);
		c.depthZn = copyList(depthZn);
		c.depthZf = copyList(depthZf);
		c.depthRef = copyList(depthRef);
		c.mesh = L.cl(mesh);
		c.meshRef = copyList(meshRef);
		c.marks = cloneList(marks);
		c.markRef = copyList(markRef);
		return c;
	}
}

file static class L {
	// a record's deep copy (records can't have a member named Clone: theirs is the explicit ICloneable<T>.Clone)
	public static T cl<T>(T x) where T : class, ICloneable<T> => x?.Clone();
}
