// Gunsmith3D - design data (design.hpp, part 2): joints, the firing system, holds and animations, attachments, energy
// weapons, NPC guns, sights, reference pictures, layers and the Design itself. Part 1 is Design.Types.cs.
namespace PolyGun;

public partial record class JointDef : ICloneable<JointDef> {
	public string type = "";               // pin weld track spring cam lug latch magwell
	public string a = "", b = "world";
	public V2 p, pa, pb;
	public List<V2> path = new();          // track / magwell path (on body b); magwell: path[0] = seated, last = exit
	public List<double> pathAng = new();   // magwell: the magazine's tilt at each path point (degrees): rock-in magazines
	public bool lockRot = false;
	public double pinDia = 3.2;            // pin: how thick it is drawn (mm). The pivot itself is a point; the pin is not solid
	// pin looks (0.9.34): 0 plain rod, 1 flat heads, 2 round heads, 3 roll pin (split tube), 4 hidden; its length
	// (0 = through both parts exactly, else mm, centred on them); its colour ("" = steel)
	public int pinHead = 0;
	public double pinLen = 0;
	public string pinColor = "";
	// pin (0.9.37): further parts on the same pin, beyond a and b, as many as wanted. Each turns on the same point
	// (JSON "more" only when any)
	public List<string> more = new();
	public double k = 1, rest = 0, damp = 0;   // spring: N/mm, mm, N*s/m
	public string kind = "coil";           // spring: coil or leaf
	public string guide = "";              // coil: guide rod part ("" = none, it can buckle)
	public double coilDia = 8, wire = 1, turns = 12;   // coil: outer diameter, wire, active turns (sets solid height)
	// coil: its own guide rod (0.9.34), fixed to end 1 (rodAt 0) or end 2 (1) and pointing along the spring. dia 0 =
	// fits inside the coil, len 0 = 90% of the free length. A rod that covers the spring stops it bowing out; a short one
	// only steadies the part it covers (the rest is a shorter free column). colour "" = steel; springColor "" = steel
	public bool rod = false;
	public int rodAt = 0;
	public double rodDia = 0, rodLen = 0;
	public string rodColor = "", springColor = "";
	public double preload = 1;             // leaf: mm of deflection at rest
	public bool flip = false;              // leaf: push to the other side
	public List<V2> table = new();         // cam: x = travel mm, y = rotation deg
	public double unlock = 45;             // lug: degrees
	public bool blockOpen = false;
	public double catchAt = -30;           // latch: mm
	public string rel = "";                // latch: release part; magwell: catch button part
	public double releaseAt = -2;          // latch: mm; magwell: button travel that releases the catch (mm)
	public bool holdShut = false;          // latch: an action lock. Holds the part from going back past "catchAt" until the
	                                       // release part has moved back "releaseAt" mm; it catches again when the part comes home

	JointDef ICloneable<JointDef>.Clone() {
		var c = this with { };
		c.path = copyList(path);
		c.pathAng = copyList(pathAng);
		c.more = new List<string>(more);
		c.table = copyList(table);
		return c;
	}
}

// A further chamber, with its own bore, breech face and muzzle (doubles, volley guns, a cylinder's chambers). The gun's
// first chamber is the BreechDef itself; these all take the same cartridge.
public partial record class ChamberDef : ICloneable<ChamberDef> {
	public string breech = "", chamber = "world";   // the part whose face closes it, and the part it's cut in
	public V2 face, muzzle;
	public bool hasMuzzle = false;
	public bool loaded = true;
	public bool ownCart = false;                    // cut for its own cartridge (a barrel's); otherwise the breech's
	public Cartridge cart = new Cartridge();

	ChamberDef ICloneable<ChamberDef>.Clone() {
		var c = this with { };
		c.cart = L.cl(cart);
		return c;
	}
}
// A gas port: a hole drilled into a bore. Once the bullet has passed it, gas from behind the bullet fills a cylinder and
// pushes a piston, a part the player drew (a short-stroke tappet, a long-stroke rod welded to the carrier, or the carrier
// itself, fed by a tube: direct impingement), until the piston has moved its stroke and the gas escapes.
public partial struct GasPortDef {
	public int chamber = 0;              // which bore (0 the first, then BreechDef::more)
	public double at = 100;              // mm from the breech face, along the bore
	public double portDia = 2.5;         // mm: a bigger hole fills the cylinder faster (more push)
	public string piston = "";           // the part the gas pushes ("" = nothing yet)
	public double pistonDia = 12;        // mm: the piston's face, its area times the gas pressure is the push
	public double stroke = 8;            // mm the piston moves before the gas gets past it and vents
	public double dir = 0;               // degrees the push is turned from straight back along the bore
	public GasPortDef() { }
}
// A revolving cylinder (the breech's chamber part is the cylinder): it holds `chambers` rounds round its long axis (the
// middle line of its outline, the same as a turned part's), and turns one chamber at a time to bring the next in line
// with the bore. Only the chamber in line fires; the others sit out of the side view (a simplified treatment: they
// don't collide). It turns when the `indexBy` part (a hammer, a trigger) has moved `stroke` (degrees if it pivots on a
// pin, else mm; 0 = 20 degrees or 5 mm) and comes back; with none, every trigger pull turns it before it fires (double
// action). Loading swings it out: all chambers are emptied and filled at once (a reload), or one at a time by hand.
public partial struct CylinderDef {
	public bool on = false;
	public int chambers = 6;
	public string indexBy = "";
	public double stroke = 0;
	public CylinderDef() { }
}
public partial record class BreechDef : ICloneable<BreechDef> {
	public bool on = false;
	public string breech = "", chamber = "world";
	public bool hasFace = false, hasMuzzle = false;
	public V2 face, muzzle;
	public double impulse = 3, dur = 1, feed = 20;
	public int rounds = 10;
	public bool autoFire = false, loaded = true;
	public double roundLen = 20, roundDia = 9;
	public Cartridge cart = new Cartridge();
	public bool cartImpulse = true;             // take the recoil impulse from the cartridge
	public string feedMode = "magazine";        // magazine, internal, single
	public bool physicalFeed = false;           // rounds and cases are physical through the whole cycle (older blueprints: simplified)
	public string ignition = "button";          // button (fires on the FIRE key) or striker (fires when a part hits the primer)
	public string extractor = "auto";           // which edge of the rim the extractor claw grips: "top", "bottom", or "auto" (the side
	                                            // away from the magazine: the top, unless the magazine is on top). The ejector has to
	                                            // hit the case on the other side to flick it off the claw
	public string striker = "";                 // part that hits the primer
	public V2 strikerTip;
	public double igniteSpeed = 1.5;            // m/s needed at impact
	// The built-in hammer or striker (ignition "button"): nothing to draw, but it still has to be cocked by the action.
	// Feeding, the bolt and extraction are always real parts; the fire control can be these settings or drawn parts.
	public string hammer = "striker";           // what to call it: "hammer" or "striker" (wording only)
	public double cockAt = 8;                   // mm the breech must open to cock it again; 0 = always cocked (older blueprints load as 0)
	public string fireMode = "semi";            // safe, semi, auto, burst. Drawn parts (ignition "striker") decide this for themselves.
	public List<string> selector = new();       // the selector's positions in order (safe/semi/burst/auto); empty: no selector
	public int burst = 3;                       // shots per pull in burst
	public bool doubleAction = false;           // pulling the trigger cocks and drops it, so it fires even when not cocked
	public double lockTime = 0;                 // ms from the trigger breaking to the shot
	public List<ChamberDef> more = new();       // further chambers (none in older blueprints)
	public string fireOrder = "turn";           // with several chambers: "turn" fires the next loaded one per pull, "together" all at once
	// Open bolt (built-in fire control): a sear holds the breech part back, open, once it has come back cockAt mm. The
	// trigger lets it go; it runs forward, strips and chambers a round, and fires it as it closes (a fixed firing pin).
	// In semi it's caught again on the way back; in auto it runs as long as the trigger is held.
	public bool openBolt = false;
	// Bolt hold-open (built in): once the magazine is empty (its follower up), the breech part is caught open as it
	// comes back past holdAt mm (0: far enough to pick up a round). Let go by the slide release (a key), by a loaded
	// magazine going in when holdReleaseMag is on, or by pulling it back a little further and letting go. A drawn catch
	// can do the same job: a control part "Lifted when the magazine is empty" (key "empty").
	public bool holdOpen = false;
	public double holdAt = 0;
	public bool holdReleaseMag = false;
	// Feeding help (0.9.12): how firmly a round on its way from the magazine is guided into the chamber mouth, as if the
	// feed ramp and the chamber's mouth were always just right (its nose aimed at the mouth, its bouncing about damped).
	// 0 = only the parts as drawn guide it (as before 0.9.12), 1 = full help (the default).
	public double feedHelp = 1.0;
	public List<GasPortDef> gas = new();        // gas ports (none in older blueprints)
	public CylinderDef cylinder = new CylinderDef();   // a revolving cylinder (off in older blueprints)
	// (0.10.2) percussion caps (muzzle loaders and paper cartridges): the nipple's size ("" = by the bore: #10, #11, #12,
	// or the musket cap) and where it sits (design mm; not set: over the breech face)
	public string nipple = "";
	public V2 nippleAt;
	public bool nippleSet = false;
	// (0.10.17) A vent behind the chamber (a recoilless gun's venturi, or a rocket tube left open at the back): mm across
	// its narrowest point; 0 = a closed breech, as before. Only rounds whose gas can get out backwards use it
	// (recoilless, rocket, caseless, paper); a brass case seals the breech whatever is behind it. JSON only when set.
	public double venturi = 0;
	public bool fullAuto() => fireMode == "auto" || (autoFire && fireMode != "burst");

	BreechDef ICloneable<BreechDef>.Clone() {
		var c = this with { };
		c.cart = L.cl(cart);
		c.selector = new List<string>(selector);
		c.more = cloneList(more);
		c.gas = copyList(gas);
		return c;
	}
}
// (0.10.17) A shot with a vent behind it: what reaches the gun and the projectile.
public partial struct VentShot {
	public double push = 0;      // N*s the gun takes back (< 0: an over-sized vent pushes it forward)
	public double velK = 1;      // the projectile's speed against the round's own
	public double vented = 0;    // share of the propellant's gas that went out the back (0..1)
	public double blastJ = 0;    // the energy that went out the back with it (the back-blast)
	public VentShot() { }
}
// (0.10.17) An explosion's reach: lethal radius (m) and damage at its centre, from the fill
public partial struct Blast {
	public double radius = 0, damage = 0, pierce = 0;   // pierce: share of armour it ignores
	public Blast() { }
}

public static partial class G {
	// the back is open wide enough for the round to go in that way (a rocket tube, a recoilless gun): loaded from behind any time
	public static bool openBack(BreechDef b) => b.venturi > 0 && b.venturi + 0.5 >= b.cart.headDia();

	// How the shooter holds the gun (see HandHold, below): the digits of a hand, and the holds
	public const int DIGIT_THUMB = 0, DIGIT_INDEX = 1, DIGIT_MIDDLE = 2, DIGIT_RING = 3, DIGIT_PINKY = 4, DIGIT_COUNT = 5;
	public const int HOLD_AIM = 0, HOLD_HIGH = 1, HOLD_LOW = 2, HOLD_COUNT = 3;   // aiming, high ready (muzzle up), low ready (muzzle down)

	// too heavy or too long to fire from the shoulder: it needs a tripod set down (the gun alone, not what's fitted to it)
	public const double TRIPOD_KG = 15, TRIPOD_MM = 1500;

	public const int MAX_CORNERS = 1024;   // corners a part can be given (older blueprints may have more)

	// (0.10.14, the owner's: "smoothbore musket, rifled musket, smoothbore bored through and rifled bored through") the Barrel
	// tool's kinds (enum BarrelKind). Bored through: open at the back and chambered for a cartridge, loaded from the breech.
	// Musket: closed by a breech plug, loaded from the muzzle (core/muzzle.cpp).
	public const int BK_RIFLED = 0, BK_SMOOTH = 1, BK_MUSKET = 2, BK_RIFLED_MUSKET = 3;
}

// How the shooter holds the gun, posed on the bench (Test bench > Pose). The hands and the stock's butt are points on
// parts (they move with them); each hold (aim, hip, lowered) places the body against the gun. Older blueprints with grip
// markers load them as the hands and butt.
public partial record class DigitPose : ICloneable<DigitPose> {
	public double[] bend = { 0, 0, 0 };   // degrees at each joint from the base: + curls toward the palm
	public double spread = 0;             // degrees sideways at the base (+ toward the little finger; the thumb: away from the palm)
	public double oppose = 0;             // the thumb only: degrees it swings round in front of the palm to meet the fingers

	DigitPose ICloneable<DigitPose>.Clone() {
		var c = this with { };
		c.bend = bend.ToArray();
		return c;
	}
}
public partial record class HandHold : ICloneable<HandHold> {
	public bool digitsSet = false;        // false: a preset that suits the hand (core/hand.cpp)
	public DigitPose[] digits = arrayOf(DIGIT_COUNT, () => new DigitPose());
	public bool on = false;
	public string part = "";
	public V2 at;                 // the middle of the hand, or of the butt (design mm)
	public double angle = 105;    // the line the fingers wrap round (or the butt pad's line), degrees: 0 toward the muzzle, 90 down
	// more freedom (all 0 / off: as before)
	public double elbow = 0;      // degrees: the elbow swung round the line from shoulder to wrist (+ up and out)
	public double twist = 0;      // degrees: the hand rolled about the grip line (on the gun) or about the forearm (off it)
	public double dz = 0;         // mm: on the gun, lifted off its side (away from the gun)
	public bool under = false;    // a support hand along a fore-end: slid down the side so its knuckles are at the part's top
	                              // edge (the fingers wrap over it, clear of the sights); off: centred on its point
	public bool cradle = false;   // (0.10.27) the part rests in the palm: the hand under it, palm up, the fingers across its bottom
	                              // and up the far side, the thumb along the near side (how a rifle's fore-end is held)
	public bool free = false;     // off the gun (on = false) and placed somewhere: the wrist at `pos` (else it hangs at the side)
	public double[] pos = { 0, -500, 0 };   // free: the wrist, body frame mm (forward, up, right of the aiming eye)

	HandHold ICloneable<HandHold>.Clone() {
		var c = this with { };
		c.digits = new DigitPose[digits.Length];
		for (int i = 0; i < digits.Length; i++) c.digits[i] = L.cl(digits[i]);
		c.pos = pos.ToArray();
		return c;
	}
}
public partial record class BodyHold : ICloneable<BodyHold> {
	public bool set = false;      // false: worked out from the gun (holdOf)
	public V2 eye;                // the aiming eye, in the gun's coordinates (mm)
	public double eyeZ = 0;       // across the gun, mm: + is the gun's right side
	public double yaw = 0;        // the body turned against the gun, degrees (+ = to its right)
	public double tilt = 0;       // the muzzle lowered against the body, degrees
	// the shoulder pocket, where a stock's butt beds in: forward, up and right of the aiming eye, mm (body frame)
	public double[] pocket = { -90, -120, 25 };

	BodyHold ICloneable<BodyHold>.Clone() {
		var c = this with { };
		c.pocket = pocket.ToArray();
		return c;
	}
}
public partial record class Pose : ICloneable<Pose> {
	public HandHold firing = new HandHold(), support = new HandHold(), butt = new HandHold();
	public BodyHold[] hold = arrayOf(HOLD_COUNT, () => new BodyHold());

	Pose ICloneable<Pose>.Clone() {
		var c = this with { };
		c.firing = L.cl(firing);
		c.support = L.cl(support);
		c.butt = L.cl(butt);
		c.hold = new BodyHold[hold.Length];
		for (int i = 0; i < hold.Length; i++) c.hold[i] = L.cl(hold[i]);
		return c;
	}
}
// A recorded hand animation (inspecting, reloading, working a control): keys on a timeline, each where both hands
// are then. The hands start and end in the aiming hold and move smoothly through the keys. From a key that grips,
// that hand holds the part it's on and pulls it along (through the physics) until a later key lets go. A key can
// also drop the magazine or put a fresh one in. A slot with no keys isn't animated: the plain action happens instead.
public partial record class AnimKey : ICloneable<AnimKey> {
	public double t = 0;                        // seconds from the start
	public HandHold firing = new HandHold(), support = new HandHold();
	public bool gripF = false, gripS = false;   // from here, the hand holds its part and moves it
	public string @event = "";                  // "" | "dropmag" (the magazine is let go) | "freshmag" (a new one goes in) |
	                                            // "clipin" (a stripper clip of rounds in the support hand) | "strip" (its rounds
	                                            // pushed into the magazine one by one until the next key) | "clipout" (the clip goes) |
	                                            // "loadround" (a round pushed in by hand: a built-in magazine with room, else the
	                                            // open chamber) | "loadfill" (the built-in magazine topped up)
	public double turn = -1;                    // a gripped part that turns (a bolt): how far it's turned from closed, degrees
	                                            // (-1: the hand doesn't turn it)
	// the gun moved from the hold (brought up to look at it, tipped to see the port): forward, up, toward the gun's
	// right (mm), then raised muzzle, turned right, rolled right (degrees), about the firing hand. All 0: where the hold has it.
	public double[] gun = { 0, 0, 0, 0, 0, 0 };

	AnimKey ICloneable<AnimKey>.Clone() {
		var c = this with { };
		c.firing = L.cl(firing);
		c.support = L.cl(support);
		c.gun = gun.ToArray();
		return c;
	}
}
public partial record class Animation : ICloneable<Animation> {   // kept in time order
	public List<AnimKey> keys = new();

	Animation ICloneable<Animation>.Clone() {
		var c = this with { };
		c.keys = cloneList(keys);
		return c;
	}
}
public partial record class AnimHands : ICloneable<AnimHands> {
	public HandHold firing = new HandHold(), support = new HandHold(); public bool gripF = false, gripS = false; public double turn = -1; public double[] gun = { 0, 0, 0, 0, 0, 0 };
	// a hand going onto or off the gun (or between two places off it): the hand above is the nearer key's (what the
	// physics uses); for drawing, it moves from `from` toward `to` by `u` (-1: not moving between the two)
	public HandHold fromF = new HandHold(), toF = new HandHold(), fromS = new HandHold(), toS = new HandHold(); public double uF = -1, uS = -1;

	AnimHands ICloneable<AnimHands>.Clone() {
		var c = this with { };
		c.firing = L.cl(firing);
		c.support = L.cl(support);
		c.gun = gun.ToArray();
		c.fromF = L.cl(fromF);
		c.toF = L.cl(toF);
		c.fromS = L.cl(fromS);
		c.toS = L.cl(toS);
		return c;
	}
}
// A gun made for NPCs to carry (like the simple guns enemies carry in some games): never reloaded, never runs out, not
// animated or simulated part by part; it just fires this fast, this wide, with its cartridge's bullet. Players can't
// take one. (NpcGunDef, below.)
// An attachment (the attachment designer): drawn with the same tools as a gun, saved apart (Attachments folder), and
// fitted to a gun's mounts later. Its job says what it does on a gun; its mount says how it goes on.
public partial struct ReticleMark {          // one stroke of a reticle, in milliradians from the centre (x right, y up)
	public int kind = 0;             // 0 a line (x0, y0 to x1, y1), 1 a dot at (x0, y0), 2 a ring about (x0, y0), radius x1
	public double x0 = 0, y0 = 0, x1 = 0, y1 = 0;
	public double size = 0.3;        // line width, dot size, ring thickness (mrad)
	public ReticleMark() { }
	// C++'s aggregate initialisation {kind, x0, y0, x1, y1, size}
	public ReticleMark(int kind, double x0, double y0, double x1, double y1, double size = 0.3) {
		this.kind = kind; this.x0 = x0; this.y0 = y0; this.x1 = x1; this.y1 = y1; this.size = size;
	}
}
public partial record class OpticDef : ICloneable<OpticDef> {
	public string kind = "reflex";   // reflex (a lit dot on a window, no magnification), scope (magnified, in a tube)
	public double mag = 1, magMax = 0;    // magnification; magMax above mag: variable, from mag to magMax
	public bool lensSet = false;     // false: the lenses are worked out from its shape (the ends, at mid height)
	public V2 rear, front;           // lens centres, side view (design mm; across, at the attachment's middle)
	public double eyeRelief = 80;    // scope: how far behind the rear lens your eye sits (mm)
	public double objective = 40;    // scope: the front lens's diameter (mm)
	public bool ffp = false;         // the reticle grows with the magnification (first focal plane)
	public List<ReticleMark> reticle = new();
	public uint color = 0xE8302AFF;  // RGBA
	public bool lit = true;          // glows (reflex dots always do)

	OpticDef ICloneable<OpticDef>.Clone() {
		var c = this with { };
		c.reticle = copyList(reticle);
		return c;
	}
}
public partial record class AttachDef : ICloneable<AttachDef> {
	public bool on = false;
	public string job = "other";     // optic grip bipod tripod bayonet light laser muzzle adapter stock magazine other
	public string mount = "Picatinny";   // "Picatinny": clamps on a rail; anything else: fits attachment points of that kind
	public bool atSet = false;       // false: where it mounts is worked out (the middle of its underside)
	public V2 at; public double atZ = 0;   // where it meets the rail's top, or the point (design mm)
	public double clamp = 20;        // Picatinny: how much rail it takes (mm)
	public string face = "under";    // which side meets the mount: under (sits on a rail, as drawn), top (hangs under one: a
	                                 // grip), rear (its back end: onto a muzzle), front
	public string muzzleKind = "brake";   // a muzzle device: brake (less kick), compensator (less climb), suppressor
	                                      // (quiet, no flash, heard only close by), flashhider (a small flash)
	public OpticDef optic = new OpticDef();   // (a light or laser shines along this sight line, out of its front end)
	public double beamDeg = 12;      // light: how wide its beam opens (degrees, edge to edge)
	public double lumens = 600;      // light: how bright
	public uint beamColor = 0;       // RGBA; 0: its kind's own (a light: warm white; a laser: red)
	public double stab = 0;          // bayonet: damage a stab does (0: from how long the blade sticks out past the muzzle)

	AttachDef ICloneable<AttachDef>.Clone() {
		var c = this with { };
		c.optic = L.cl(optic);
		return c;
	}
}

// An energy weapon (0.9.21, the owner's: "sci-fi magic weapons for people who just want to have fun"): none of a real
// gun's requirements (no cartridge, breech, feeding or fire control); the parts are its looks. It shoots out of the
// muzzle point along the line from the breech face point, from a battery that plugs into its socket (swapped with R) or
// a power source inside it that recharges by itself. Kept in its own folder; fired on the range and the bench.
public partial struct EnergyDef {
	public bool on = false;
	public string kind = "bolt";     // plasma (slow glowing balls), bolt (fast laser bolts), beam (a held laser), scatter (a
	                                 // spread of bolts)
	public int shots = 30;           // shots a battery holds (a beam: seconds of firing x 10)
	public double rate = 6;          // shots a second
	public bool autoFire = true;     // held trigger keeps firing (else one per pull)
	public double damage = 25;       // per shot (a beam: per second)
	public double speed = 120;       // m/s
	public double spread = 0.4;      // degrees
	public int pellets = 6;          // scatter: bolts a shot
	public uint color = 0x30C0FFFF;  // RGBA of the shot
	public string power = "battery"; // battery: one plugs into the socket; internal: recharges by itself
	public string battery = "";      // the part that's the battery (slides out of its socket on a swap)
	public double socketDeg = 270;   // which way the battery comes out (degrees in the side view: 270 down, 180 back)
	public double swapTime = 1.2;    // seconds to change the battery
	public double recharge = 4;      // internal: shots a second back once it rests (0.6 s after the last shot)
	public bool cutout = true;       // heat (0.9.24): a safety cut-out stops it at 100% heat until it has cooled to 40%;
	                                 // off, it keeps firing, misfires more and more, and melts past its limit
	// a railgun (kind "rail"): a slug thrown by magnets. Its speed comes from the energy, the rails' length (breech face
	// to muzzle) and the magnet coils (parts marked magnet); shots = slugs a magazine holds
	public double slugGrams = 10;
	public double shotKJ = 40;       // energy drawn from the battery per shot
	public double batteryKJ = 600;   // a battery's store (shots a battery = batteryKJ / shotKJ, at most the slugs)
	public EnergyDef() { }
}

public partial struct NpcGunDef {
	public bool on = false;
	public double rpm = 300;      // shots a minute while the NPC holds the trigger
	public int burst = 1;         // shots per pull (1: single shots)
	public double spread = 2;     // degrees: how wide its shots go (NPC guns are meant to be a bit bad)
	public double damage = 0;     // to the player per hit (0: from its bullet's energy, 1 point per 60 J)
	public NpcGunDef() { }
}
// The sights (0.9.41, the owner's: "a sight line setting with an offset, so guns can have offset sights, like the Bren
// or the Chauchat"): the line you aim along, from the rear sight to the front sight's tip, drawn in the side view and
// set across the gun by `z` (a Bren's sights sit off to the left of its top magazine). Aiming puts the eye on this line
// (the pose's aim hold and the range), and the range sights the gun in so the bullets meet the line at `zeroM`.
// Off: as before (the eye just over the top of the gun, or where the pose put it).
public partial struct SightDef {
	public bool on = false;
	public V2 rear, front;          // design mm: the rear notch or aperture, and the tip of the front post
	public double z = 0;            // across the gun, mm (+ the gun's right side, - its left)
	public double zeroM = 0;        // sighted in at this distance, m (0: 25 m one hand, 100 m two hands)
	public bool eyeOn = true;       // the aiming eye kept on the line (only its distance back is posed)
	public SightDef() { }
}
// A reference picture (0.8.62, the owner's: modelling real guns): a photo or drawing of the real gun laid behind the
// designer's side view (or under its top view), scaled to the gun's real size, to trace over. Looks only, for editing.
public partial struct RefPicture {
	public bool on = false;
	public string file = "";        // in the user folder's References
	public double x = 0, y = 0;     // the picture's top-left corner: side view design mm (x, y); top view (x, z)
	public double mm = 0.2;         // millimetres per pixel
	public double angle = 0;        // degrees it's turned (+ clockwise on screen in the side view)
	public double opacity = 0.55;
	public bool front = false;      // drawn over the parts (faint) instead of behind them
	public bool flip = false;       // mirrored left to right (a photo of the other side)
	public bool shown = true;
	public RefPicture() { }
}
// A mirror plane (0.10.9, the owner's friend: "a set of axes you can assign by coordinate and then mirror over"): parts
// are mirrored over it. axis 0: x = at (front to back), 1: y = at (design y, + down: top to bottom), 2: z = at (side to
// side). JSON `mirrorPlanes` only when any.
public partial struct MirrorPlane {
	public int axis = 2; public double at = 0; public bool shown = true;
	public MirrorPlane() { }
}
// An editor layer: parts grouped so you can hide or lock some while you work on others (the internals while you shape
// the receiver round them). Layers are only for editing: the bench, the physics and the range always use every part.
public partial struct EdLayer {
	public int id = 0; public string name = "Main"; public bool visible = true, locked = false, faint = false;   // (faint: shown see-through, can't be picked)
	public EdLayer() { }
	// C++'s aggregate initialisation EdLayer{id, name, visible, locked[, faint]}
	public EdLayer(int id, string name, bool visible = true, bool locked = false, bool faint = false) {
		this.id = id; this.name = name; this.visible = visible; this.locked = locked; this.faint = faint;
	}
}
public partial record class Design : ICloneable<Design> {
	public string name = "Untitled action";
	public double speed = 0.02;                 // slow-motion speed for shots
	public double friction = 0.12;              // contact friction coefficient
	public List<BodyDef> bodies = new();
	public List<JointDef> joints = new();
	public BreechDef breech = new BreechDef();
	public Pose pose = new Pose();              // how it's held (nothing placed in older blueprints)
	public NpcGunDef npcGun = new NpcGunDef();  // made for NPCs only (off in older blueprints)
	public List<EdLayer> layers = new();        // editor layers (none in older blueprints: everything in Main)
	public List<MirrorPlane> mirrorPlanes = new();   // planes to mirror parts over (0.10.9)
	public RefPicture refSide = new RefPicture(), refTop = new RefPicture();   // reference pictures to trace (off in older blueprints)
	public SightDef sights = new SightDef();    // the sight line (off in older blueprints)
	public bool fcgRequired = false;            // built-in fire control needs a part marked as the fire control group (new guns
	                                            // since 0.8.39; older blueprints fire as they always did)
	public AttachDef attach = new AttachDef();  // this is an attachment, not a gun (the attachment designer)
	public EnergyDef energy = new EnergyDef();  // an energy weapon (off in older blueprints)
	public List<(string first, double second)> addMass = new();   // (not saved) attachments fitted on: grams on the part they ride on
	public SortedDictionary<string, Animation> anims = newMap<Animation>();   // by slot: "work_action", "inspect", "reload", "reload_empty", "clear_jam", "control:<part id>"
	// where the blueprint came from (filled in when loading; saving always writes the current version)
	public int format = 1;                      // blueprint format number (GUNSMITH_BLUEPRINT_FORMAT when saved)
	public string savedWith = "";               // app version that saved it, "" for blueprints older than versioning

	public int bodyIndex(string id) {
		for (int i = 0; i < bodies.Count; i++) if (bodies[i].id == id) return i;
		return -1;
	}

	Design ICloneable<Design>.Clone() {
		var c = this with { };
		c.bodies = cloneList(bodies);
		c.joints = cloneList(joints);
		c.breech = L.cl(breech);
		c.pose = L.cl(pose);
		c.layers = copyList(layers);
		c.mirrorPlanes = copyList(mirrorPlanes);
		c.attach = L.cl(attach);
		c.addMass = copyList(addMass);
		c.anims = cloneMap(anims);
		return c;
	}
}

// A mark as lines to draw (design mm), each point with its surface direction (markLines).
public partial struct MarkPt {
	public P3d p, n;
	public MarkPt(P3d p, P3d n) { this.p = p; this.n = n; }
}
// (0.9.38, the owner's: "tell me why a mechanism is unstable") a problem found in how the parts are joined
// (mechanismProblems, liveProblems): plain words; part/joint name what to select (-1: none)
public partial struct MechProblem {
	public string text = ""; public int part = -1, joint = -1; public bool serious = false;
	public MechProblem() { }
	// C++'s aggregate initialisation {text, part, joint, serious}
	public MechProblem(string text, int part = -1, int joint = -1, bool serious = false) {
		this.text = text; this.part = part; this.joint = joint; this.serious = serious;
	}
}
public partial struct PresetInfo {
	public string key = "", label = "";
	public PresetInfo() { }
	public PresetInfo(string key, string label) { this.key = key; this.label = label; }
}

file static class L {
	// a record's deep copy (records can't have a member named Clone: theirs is the explicit ICloneable<T>.Clone)
	public static T cl<T>(T x) where T : class, ICloneable<T> => x?.Clone();
}
