// Gunsmith3D - mechanism solver (types from solver.hpp; the functions are in Solver.cs and Stubs/Solver.Stubs.cs).
// Planar rigid bodies (x, y, in-plane angle) plus an optional roll angle about each body's bore axis,
// solved with XPBD at 8 kHz. Units inside: metres, kg, seconds. Design data stays in mm.
//
// Bodies, joints and the Sim are things the C++ points at (Body*, Joint*, Sim&): here they compare and hash by identity
// (ReferenceEquals), as pointers do, not by value as records otherwise would. Body links to other bodies (root, pieces,
// mag, top...) form cycles: value equality would never finish.
namespace PolyGun;

public static partial class sim {

	public const double H = 1.0 / 8000.0;   // substep, seconds
	public const double D2R = 3.14159265358979323846 / 180.0;

	// Where a physical cartridge is: on the bench or in a hand, guided in by hand, under the magazine lips,
	// loose in the action, or held on the breech face by the extractor.
	public enum RS { None, Loose, Staged, Presented, Free, Clawed, Tube }  // Tube: being pushed out of a tube magazine

	public partial record class Body : ICloneable<Body> {
		public double tilt = 0;                     // presented round tipped nose-up by a feed ramp (rad, <= 0)
		public BodyDef d = null;                    // (const BodyDef* in C++: points into the Sim's own design, or extraDefs)
		public string id = "";
		public bool @fixed = true;
		public double x = 0, y = 0, a = 0, x0 = 0, y0 = 0;
		public double vx = 0, vy = 0, w = 0, roll = 0, wr = 0;
		public double m = 0, I = 0, invM = 0, invI = 0, Ir = 0, invIr = 0, rmin = 0, rmax = 0;
		public double damp = 0;
		public List<V2> lp = new(), samples = new();   // local polygon and boundary samples (m)
		// parts with many corners: which edges can be near a point (a grid over the part) and which edges cross each
		// horizontal band (for inside tests), so a contact looks at a few edges instead of all of them. Built by resample.
		public partial record class Accel : ICloneable<Accel> {
			public int n = 0;                       // lp.size() it was built for (0 = none)
			public double x0 = 0, y0 = 0, cell = 1, band = 1, y0band = 0;
			public double[] lb = new double[4];     // the outline's own box (local)
			public int gw = 0, gh = 0, nb = 0;
			public List<List<int>> near = new();    // per grid cell: edges within the contact reach of some point in it
			public List<List<int>> close = new();   // per grid cell: edges within `tight` of some point in it (shallow contacts)
			public double tight = 0;
			public List<List<int>> bands = new();
			Accel ICloneable<Accel>.Clone() {
				var c = this with { };
				c.lb = lb.ToArray();
				c.near = copyLists(near);
				c.close = copyLists(close);
				c.bands = copyLists(bands);
				return c;
			}
		}
		public Accel acc = new();
		public List<List<V2>> cav = new();          // carved parts: cuts through this slice (local, m, convex). Empty for most parts
		public List<double[]> cavBox = new();       // each cut's box (x0, y0, x1, y1), to skip the ones nowhere near (setCavs)
		public double trigA = 1e300, trigC = 1, trigS = 0;   // cos/sin of `a`, kept while it doesn't change (wpt, lpt) (mutable in C++)
		public bool slice = false;                  // one of the extra depth slices of a carved part (the part itself is the main slice)
		public double fx = 0, fy = 0, tq = 0, tr = 0, px = 0, py = 0, pa = 0, pr = 0;
		public double[] bb = new double[4];
		public double z = 0, zh = 0;                // depth: centre and half thickness (m)
		public double rfx = 0, rfy = 0;             // fixed parts: constraint impulse taken this substep (N s), for felt recoil
		// welded parts form one rigid assembly: a piece rides on its root, and pushes on it
		public Body root = null;                    // set on pieces: the part this one is welded to
		public V2 off;                              // piece centre in the root's frame (m)
		public double aOff = 0;
		public List<Body> pieces = new();           // set on roots
		// parts welded to a rotating bolt turn with it: their outline and depth follow the bolt's roll
		public Body rollParent = null;
		public List<V2> lp0 = new();                // outline at roll 0 (local, m)
		public double z0 = 0, zh0 = 0, axisDy = 0, axisDz = 0;  // depth at roll 0; this part's centre relative to the bolt's axis (m)
		public double rollShaped = 0;               // roll the current outline was built for
		public bool isMag = false;                  // removable magazine
		public bool builtInMag = false;             // a built-in magazine (internal box, tube): feeds the gun, loaded in place
		public bool loose = false;                  // free body under gravity (dropped magazine)
		public bool grounded = false;
		public int rounds = 0;                      // magazines: rounds inside
		public string tmpl = "";                    // spawned copies: id of the design part they copy
		// loose cartridges
		public bool isRound = false;                // a physical round you can pick up and load
		public bool staged = false;                 // sitting in the open action on the bore line, ready to be pushed home
		public bool gone = false;                   // went into the chamber (the body is parked; skip it)
		public double headLx = 0;                   // local x of the cartridge head (m); the round points along local +x
		public double stageS = 0;                   // staged: how far the head sits behind the chamber (m)
		public RS rs = RS.None;
		public bool isCase = false;                 // an empty case (fired)
		public bool inChamber = false;              // its nose went into the chamber mouth straight: the chamber now guides it
		public int slot = 0;                        // which chamber it belongs to (several chambers: see Sim::chambers)
		public bool wasOut = false;                 // has been clear of the chamber (so going back in means seating it)
		public bool thrown = false;                 // knocked off the extractor (a case, or a live round racked out): it falls through
		                                            // the action and lands on what's below rather than pushing it
		public double vz = 0;                       // sideways speed (m/s): cases leaving through the ejection port, parts sliding across
		public bool zFree = false;                  // a root that slides across the gun (BodyDef::acrossMin/Max), with its pieces
		public double zBuilt = 0;                   // depth as built (m): where it's drawn
		// (0.10.17) a root whose welded piece swings out across the gun about a hinge in the side view (BodyDef::swing)
		public BodyDef swDef = null;                // the piece's part that has the hinge (null: it doesn't swing)
		public double sw = 0, swv = 0, swI = 0;     // its swing (rad, + toward you), speed (rad/s), inertia about the hinge (kg m^2)
		public double swX = 0, swY = 0, swA = 0;    // where it is held in the side view while swung out
		public bool swOut = false;                  // swung out past 1 degree: held in the side view, not colliding there
		public Body mag = null;                     // presented: the magazine holding it
		public V2 lipsL, feedL;                     // presented: where its head starts and the feed direction, in the magazine's frame
		                                            // (leaving a tube: the tube's mouth and the way out)
		public V2 liftL = new V2(0, -1);            // presented: the way the follower pushes it (toward the lips), in the magazine's frame
		public int sideFeed = 0;                    // presented by a side magazine: which side (+1 right, -1 left). It sits in the bolt's
		                                            // path; whatever rides over it pushes it back into the magazine sideways
		public bool pushedIn = false;               // ...and it's pushed in just now
		public V2 clawB, clawR;                     // clawed: the extractor's grip, on the breech and on the cartridge (local, m)
		public Body top = null;                     // magazines: the round held up under the lips (physical feeding)
		public Body pawl = null;                    // belts: the part whose stroke moves the belt on
		public bool pawlArmed = false, indexReady = true;  // belts: the pawl has caught the next link; a round is ready to come into the tray
		public double zFeed = 0;                    // presented by a double-position magazine: how far off the centre line it started (m);
		                                            // it comes into the chamber at an angle sideways
		public double zVis = 0;                     // ...and where it's drawn, easing to the centre. It collides as if centred: the example
		                                            // actions are built only as wide as a single stack (a wider action would make this real)
		public double idle = 0;                     // seconds (real time) lying untouched: spent cases and dropped magazines are tidied away
		public int born = 0;                        // spawned copies: the order they came in (the oldest goes first when there are too many)

		// A copy as C++ copies a Body (`Body x = b`): its own lists, the same links (d, root, pieces' bodies, mag, top...)
		// as the original. Sim's Clone re-points the links at its own bodies.
		Body ICloneable<Body>.Clone() {
			var c = this with { };
			c.lp = copyList(lp); c.samples = copyList(samples);
			c.acc = acc?.Clone();
			c.cav = copyLists(cav);
			c.cavBox = new List<double[]>(cavBox.Count);
			foreach (var bx in cavBox) c.cavBox.Add(bx == null ? null : bx.ToArray());
			c.bb = bb.ToArray();
			c.pieces = new List<Body>(pieces);
			c.lp0 = copyList(lp0);
			return c;
		}
		// `*slot = b` in C++: this body becomes a copy of o, staying the same object, so whatever points at it (S.pairs,
		// joints, hands) still does, as the C++ pointers into S.bodies do. Every field: keep in step with the list above.
		public void assign(Body o) {
			if (ReferenceEquals(this, o)) return;
			tilt = o.tilt; d = o.d; id = o.id; @fixed = o.@fixed;
			x = o.x; y = o.y; a = o.a; x0 = o.x0; y0 = o.y0;
			vx = o.vx; vy = o.vy; w = o.w; roll = o.roll; wr = o.wr;
			m = o.m; I = o.I; invM = o.invM; invI = o.invI; Ir = o.Ir; invIr = o.invIr; rmin = o.rmin; rmax = o.rmax;
			damp = o.damp;
			lp = copyList(o.lp); samples = copyList(o.samples);
			acc = o.acc?.Clone();
			cav = copyLists(o.cav);
			cavBox = new List<double[]>(o.cavBox.Count);
			foreach (var bx in o.cavBox) cavBox.Add(bx == null ? null : bx.ToArray());
			trigA = o.trigA; trigC = o.trigC; trigS = o.trigS;
			slice = o.slice;
			fx = o.fx; fy = o.fy; tq = o.tq; tr = o.tr; px = o.px; py = o.py; pa = o.pa; pr = o.pr;
			bb = o.bb.ToArray();
			z = o.z; zh = o.zh;
			rfx = o.rfx; rfy = o.rfy;
			root = o.root; off = o.off; aOff = o.aOff;
			pieces = new List<Body>(o.pieces);
			rollParent = o.rollParent;
			lp0 = copyList(o.lp0);
			z0 = o.z0; zh0 = o.zh0; axisDy = o.axisDy; axisDz = o.axisDz;
			rollShaped = o.rollShaped;
			isMag = o.isMag; builtInMag = o.builtInMag; loose = o.loose; grounded = o.grounded;
			rounds = o.rounds; tmpl = o.tmpl;
			isRound = o.isRound; staged = o.staged; gone = o.gone;
			headLx = o.headLx; stageS = o.stageS; rs = o.rs;
			isCase = o.isCase; inChamber = o.inChamber; slot = o.slot; wasOut = o.wasOut; thrown = o.thrown;
			vz = o.vz; zFree = o.zFree; zBuilt = o.zBuilt;
			swDef = o.swDef; sw = o.sw; swv = o.swv; swI = o.swI; swX = o.swX; swY = o.swY; swA = o.swA; swOut = o.swOut;
			mag = o.mag; lipsL = o.lipsL; feedL = o.feedL; liftL = o.liftL;
			sideFeed = o.sideFeed; pushedIn = o.pushedIn;
			clawB = o.clawB; clawR = o.clawR;
			top = o.top; pawl = o.pawl; pawlArmed = o.pawlArmed; indexReady = o.indexReady;
			zFeed = o.zFeed; zVis = o.zVis; idle = o.idle; born = o.born;
		}
		public virtual bool Equals(Body other) => ReferenceEquals(this, other);   // pointers: the same body
		public override int GetHashCode() => base.GetHashCode();
		public override string ToString() => "Body " + id;
	}

	public enum JT { Pin, Weld, Track, Spring, Cam, Lug, Latch, Magwell, AutoLug }   // (AutoLug: a turning bolt's own lock, see finishBuild)
	public enum LatchState { Armed, Hold, Released }

	public partial record class Joint : ICloneable<Joint> {
		public List<double> pathAng = new();         // magwell: the magazine's tilt at each path point (rad)
		public JointDef j = null;                    // (const JointDef* in C++: the Sim's own design, or Sim::autoJoints)
		public int defIndex = -1;
		public JT type = JT.Pin;
		public Body A = null;
		public Body B = null;
		public Body R = null;
		public V2 la, lb, rel0, relR0, relRA0;       // (relRA0: an action lock's release part, measured from the held part)
		public List<V2> path = new();
		public LatchState state = LatchState.Armed;
		public bool engaged = false;
		public double force = 0;
		public bool attached = false, latched = false;  // magwell
		public bool merged = false;                     // weld inside a rigid assembly: nothing left to solve
		public V2 nrm;                                  // leaf spring: push direction in A's frame
		public double un = 0;                           // AutoLug: radians the bolt turns from shut before it's free to move
		public double strength = 0;                     // AutoLug: its designed lugs against the shot (< 1: they shear on it; 0: not designed)
		public bool broken = false;                     // AutoLug: the lugs have sheared off: nothing holds the bolt any more
		public bool raceway = false;                    // AutoLug: away from home it's held fully turned (a straight pull's head: its lugs in their raceways)
		public double zOut = 0;                         // magwell of a side magazine: how far it has slid out sideways (m)
		public bool buckled = false;                    // coil spring with no guide rod, bent sideways
		public double bow = 0;                          // ...by this much at its middle (m)

		// `Joint K = J` in C++: its own path lists, the same bodies and JointDef
		Joint ICloneable<Joint>.Clone() {
			var c = this with { };
			c.pathAng = copyList(pathAng);
			c.path = copyList(path);
			return c;
		}
		public virtual bool Equals(Joint other) => ReferenceEquals(this, other);   // pointers: the same joint
		public override int GetHashCode() => base.GetHashCode();
		public override string ToString() => "Joint " + type;
	}

	// A control (trigger, button, lever) pushed by a key in Test mode.
	public partial struct Pusher {
		public Body b = null;
		public V2 l;                     // local point (m)
		public double dx = -1, dy = 0;   // world push direction
		public double force = 25;        // N
		public string key = "";          // fire, magrelease, k1..k4
		public bool on = false;
		// the finger: it presses toward a point that moves at finger speed, with at most `force` newtons
		public bool wasOn = false;
		public V2 anchor;                // where the control point was when the press began (world, m)
		public double ext = 0;           // how far the finger has pressed along the push direction (m)
		public double heldT = 0, moved = 0;   // this press: how long (s), and the furthest it has gone along the push (m)
		public bool stuckTold = false;        // (the app has said this press isn't moving it)
		public Pusher() { }
	}

	// Broke (0.10.31): the gun burst or cracked   // Cap: a percussion cap went off and nothing else did   // Index: a cylinder
	// turned one chamber  // MagLoaded: a round pushed into a magazine  // EjectLive: an unfired round thrown out
	public enum Ev { Bang, Eject, EjectLive, Click, Chambered, Malfunction, MagLoaded, ClipOut, Index, Cap, Broke }

	// What can go wrong when a gun cycles. Physical feeding lets these happen for real.
	public enum Malf { None, FailureToFeed, DoubleFeed, Stovepipe, FailureToEject, FailureToReturn, LightStrike, FailureToCock, LugsSheared, Overheated,
	                   SplitCase, CaseRupture, PiercedPrimer, Squib, Burst, Cracked, Count }   // (0.10.31: the round or the gun gave way, ammo.hpp)
	public partial struct Event {
		public Ev kind; public double t;
		public Event(Ev kind, double t) { this.kind = kind; this.t = t; }   // {Ev::Click, S.t}
	}

	public partial record class Sim : ICloneable<Sim> {
		public Design design = new();                // private copy; bodies point into it
		// barrel heat (0.9.24, heat.hpp): degrees C; past heat::FAILS rounds misfire more and more (Malf::Overheated, a
		// click: pull again); past heat::RUINED the barrel is ruined (the range throws its shots wide and slow)
		public double barrelC = 20, barrelPer = 0, barrelCool = 0;
		public bool barrelRuined = false;
		public int heatMisfires = 0;
		public uint heatRng = 0x2545F491u;
		// (0.10.31) ammunition (ammo.hpp): fouling builds with every shot of a dirty powder (friction in the action), the bore
		// wears, a pierced primer marks the pin (light strikes), a squib leaves the bore blocked (the next shot bursts it), a
		// case that split or ruptured sticks in the chamber for a pull or two, and a gun that broke (`wrecked`, in words)
		// fires no more until it's mended (restarted)
		public double fouling = 0, boreWear = 0;
		public int pinDamage = 0;
		public bool boreBlocked = false, squibShot = false;   // (squibShot: the last shot stopped in the bore)
		public int caseStuck = 0, stuckWhy = 0;               // pulls the claw still tears off the rim, and why (a Malf)
		public string wrecked = "";
		public int wreckMalf = 0;
		public uint ammoRng = 0x6D2B79F5u;
		public List<double> pressJudged = new();              // per chamber: the shot whose pressure end has been judged
		public double breechPeak = 0;                         // the breech's fastest against the chamber since the shot (m/s)
		public bool crackArmed = false;
		public double ruptureI = 0;                           // the last shot's rupture index (ammo::ruptureIndex)
		public List<Body> bodies = new();
		public Body world = new();
		public List<Joint> joints = new();
		public List<JointDef> autoJoints = new();             // joints the simulation adds itself (a turning bolt's lock) (unique_ptr in C++)
		public List<(Body first, Body second)> pairs = new();
		// Physics failsafe (0.9.13): what each pair of parts costs (sampled every 32nd substep, seconds, fading), pairs the
		// failsafe stopped colliding, the round handling's cost, how long the physics has been over its budget, and what it
		// did, for the bench and range to show (taken and cleared by the caller)
		public List<float> pairCost = new(); public List<bool> pairOff = new();   // (pairOff: std::vector<char> flags in C++)
		public float roundCost = 0; public long costTick = 0; public double overT = 0;
		public List<string> notices = new();
		public double t = 0, fireT = -1e9;
		public bool trigger = false, pressed = false;
		public bool chambered = true, inTransit = false, spent = false;
		public int rounds = 0, shots = 0;
		public List<Event> events = new();
		public Body BR = null;
		public Body CH = null;
		public V2 faceB, faceC, muzC;
		public bool hasFace = false, hasMuzzle = false;
		public partial struct Hand {
			public bool on; public Body b; public V2 l, t;
			public bool zSet; public double tz;   // (zSet: the hand also moves it across the gun, to depth tz (m) at its grip)
		}
		public Hand hand;
		public Hand[] animHand = new Hand[2];     // an animation's firing and support hands, each holding a part (same grip as the mouse)
		// a recorded animation playing (Design::anims): which, how far in (s of simulated time; < 0 = none), and how many
		// of its keys have passed (their events done)
		public string animSlot = "";
		public double animT = -1;
		public int animKeysDone = 0;
		public double animWait = 0;               // how long it has waited for a gripped part to catch up (follows the gun)
		// a stripper clip in an animation (key events clipin / strip / clipout): rounds left on the clip in the hand (-1:
		// no clip), and while stripping, the rounds go into the magazine one by one between stripFrom and stripTo
		public int clipLeft = -1, stripTotal = 0, stripDone = 0;
		public double stripFrom = 0, stripTo = 0;
		// (0.10.20) the clip sits in its guides over the magazine once the stripping starts (until it's flicked out); a
		// strip with no animation (the bench's R, the range) runs on its own clock (< 0: none)
		public bool clipSeated = false;
		public double stripClock = -1;
		public bool animTurning = false;          // it's turning a part (the bolt-turning grip is the animation's)
		public partial struct RollHand {                  // (an unnamed struct in C++) arm: lever (m) limiting the torque; 0 = no limit
			public bool on; public Body b; public double t, arm;
			public RollHand(bool on, Body b, double t, double arm) { this.on = on; this.b = b; this.t = t; this.arm = arm; }   // {true, B, B->rmax, 0}
		}
		public RollHand rollHand;
		public double handStrength = 250;         // N, the most force your hand applies (a firm pull: a stiff action like the long-recoil gun needs it)
		public bool magRelease = false;           // magazine release button held
		public double groundY = 0.3;              // m, baseplate height for loose parts
		// The gun simulates in its own frame. frameAccel is gravity (and, in a game, the shooter's motion) as felt
		// in that frame; frameForce is what the frame feels back from the moving parts: the recoil in your hands.
		public V2 frameAccel = new V2(0, 9.81);   // m/s^2, gun frame (y down)
		public V2 frameForce;                     // N, on the fixed parts this substep
		public double recoilPeak = 0;             // N, largest rearward frame force since the last shot (1 ms average)
		public double[] recoilWin = new double[8];   // last 1 ms of rearward frame force
		public int recoilIdx = 0;
		public double recoilImpulse = 0;          // N s, rearward impulse into the frame since the last shot
		public int mwIdx = -1;                    // magwell joint index
		public BodyDef magTmpl = null;            // design magazine, copied for new magazines
		public List<BodyDef> extraDefs = new();   // definitions of spawned magazines (std::deque in C++)
		public int spawned = 0;
		public List<Pusher> pushers = new();
		public string feedMode = "magazine";      // magazine, internal, single
		public bool strikerIgnition = false;
		public Body STR = null;                   // striker / firing pin
		public V2 strTip;                         // its tip, local (m)
		public bool primed = true;                // striker must back off before it can fire again
		// the built-in hammer or striker (no drawn parts)
		public bool cocked = true;                // ready to fall
		public int burstLeft = 0;                 // shots left in this burst
		public double igniteAt = -1;              // when the falling hammer reaches the primer (s); -1 = not falling
		public bool deadPull = false;             // the last pull found it down (single action): the trigger did nothing
		// an open bolt (BreechDef::openBolt): the sear holds the breech part back; let go, it runs and fires as it closes
		// bolt hold-open (BreechDef::holdOpen): caught open on an empty magazine
		public bool held = false;                 // held open
		public bool hasEmptyKey = false;          // a control part lifted when the magazine is empty (worked out at build)
		public bool holdArmed = true;             // it can catch (not while a released slide runs home past it)
		public bool slideRelease = false;         // the slide release is pressed (a key)
		public double lockAsk = 0;                // (0.10.15) the catch pushed up by hand (K with the slide forward, or an animation's "lockback"):
		                                          // for this long (s) it catches the breech once it's back past the catch, whatever the magazine
		public double releaseAsk = 0;             // an animation's "release": the catch pressed down for this long (s)
		public bool lockedByHand = false;         // caught that way: a hand still on the action doesn't lift it off until it has let go
		public bool searHeld = false;             // the sear has the bolt
		public bool searUp = true;                // the sear will catch the bolt as it comes back past it
		public bool boltFree = false;             // let go by the trigger: it fires when it closes on a round
		public double homeT = -1;                 // when it got home with nothing to fire (a moment's grace for the round to seat)
		// gas ports (BreechDef::gas): the gas in each piston's cylinder since its bore last fired
		public partial struct GasRun {
			public Body P = null; public double pc = 0, vol = 0, shot = -1e9, impulse = 0; public V2 start; public bool vented = false;
			public GasRun() { }
		}
		public List<GasRun> gas = new();
		public bool gripped = false;              // the extractor has the chambered round (the breech closed on it)
		// physical feeding: rounds come up under the magazine lips, are stripped, ride the feed ramp, enter the chamber
		// only if they arrive straight, and are pulled out by the extractor and kicked clear by an ejector you draw
		public bool physicalFeed = false;
		// cheats (sim::cheats(), set when it's built): auto feed (rounds go from the magazine into the chamber the simple way,
		// whatever the magazine and feed path are like) and brute force (an action that didn't cycle, or jammed, is
		// worked by an unseen strong hand straight away)
		public bool cheatFeed = false, cheatForce = false;
		public bool fcgOk = true;                 // it has fire control (hasFireControl): without, the trigger does nothing
		public double cheatShot = -1e9, cheatOpen = 0, cheatT = -1e9;
		public bool cheatDone = true;
		public List<double> chamberR = new();     // chamber radius every 0.5 mm from the chamber face (m)
		public double[] gunBox = new double[4];   // x0, y0, x1, y1 (m) of the gun as drawn
		public double gunZmin = 0, gunZmax = 0;   // depth the gun's parts span (m): a case beyond it has left the gun
		public Malf malf = Malf.None;             // the jam the gun is in right now
		public int[] malfCount = new int[(int)Malf.Count];
		public int fed = 0;                       // rounds fed into the chamber by the action
		public double stuckT = 0;                 // how long the action has sat open and still
		public bool breechSprung = false;         // a spring closes the breech (self-loading): a stuck open action is a jam
		public bool cycledOpen = false;           // the breech opened far enough to pick up the next round
		// shot-to-shot variation (the reliability test sets these; 1 and 0 for a plain shot)
		public double powerScale = 1;             // this round's power against the cartridge's nominal impulse
		public double limp = 0;                   // how loosely the gun is held, 0 firm .. 1 free: the frame recoils with the slide
		// Several chambers. Each has its own breech face, bore and state. The chamber being worked on is in the fields
		// above (BR, CH, faceB ... gripped); useChamber() swaps another one in. Chamber 0 is the gun's first, and the one
		// the magazine feeds. With one chamber nothing is ever swapped and everything behaves as it always has.
		public partial record class Chamber : ICloneable<Chamber> {
			public Body BR = null; public Body CH = null;
			public V2 faceB, faceC, muzC;
			public bool hasFace = false, hasMuzzle = false;
			public bool chambered = false, inTransit = false, spent = false, gripped = false, cycledOpen = false;
			public double shotT = -1e9;               // when this chamber last fired (its pressure lasts the cartridge's burn time)
			public Cartridge cart = new();            // what it's cut for (moved in and out of design.breech.cart with the rest)
			public List<double> chamberR = new();
			public double impulse = 0;
			Chamber ICloneable<Chamber>.Clone() {
				var c = this with { };
				c.cart = cart?.Clone();
				c.chamberR = copyList(chamberR);
				return c;
			}
		}
		public List<Chamber> chambers = new();    // [cur] is stale while it's swapped in
		// a revolving cylinder (BreechDef::cylinder): what each of its chambers holds (0 empty, 1 a live round, 2 a fired
		// case), which one is in line with the bore (its state lives in chamber 0's fields above: cyl[cylAt] is stale), and
		// the part that turns it, with how far through its stroke it is
		public List<int> cyl = new();
		public int cylAt = 0;
		public Body cylBy = null;
		public bool cylPivot = false, cylArmed = true;
		public double cylFrac = 0;                // 0..1 of the way to the next chamber (for the eye)
		public int cur = 0;                       // which chamber is in the fields above
		public int nextChamber = 0;               // fired in turn: the one to try first on the next pull
		// Muzzle loading and percussion caps (0.10.2, core/muzzle.cpp). Per chamber: whether it's loaded from the muzzle,
		// what's down its bore (powder under the ball, powder poured on top of a ball that went down dry, balls, rammed),
		// and the last shot it fired. Caps: one per chamber that a cap fires (and per cylinder chamber, after the others).
		// A muzzle-loaded chamber's `chambered` is "there's powder in it to go off".
		public partial struct Charge { public double grains = 0, over = 0; public int balls = 0; public bool rammed = true; public Charge() { } }
		public partial struct Fired { public double v, mass; public int balls; }
		public List<bool> muzzleCh = new();       // (std::vector<char> flags in C++)
		public List<Charge> charge = new();
		public List<Fired> fired = new();
		public List<bool> capped = new();         // (std::vector<char> flags in C++)
		public bool handCocked = false;           // the built-in hammer is cocked by the thumb (B), not by the action (a muzzle loader)
		public double shotPower = 1;              // this shot's push against the cartridge's (a muzzle load's own charge)
		public partial struct LoadStep {
			public int kind, chamber; public double dur, grains;
			public LoadStep(int kind, int chamber, double dur, double grains) { this.kind = kind; this.chamber = chamber; this.dur = dur; this.grains = grains; }   // {s, k, stepTime(...), gr}
		}
		public List<LoadStep> loading = new();    // loading by hand, step by step: the first is being done (std::deque in C++)
		public double loadT = 0;                  // how far into it (s)
		public uint capRng = 0x9E3779B9u;

		// The C++ Sim can't be copied (it holds unique_ptrs, and its bodies point into it); nothing copies one. This is a
		// complete deep copy all the same: the design, every list, and every link between bodies, joints and their
		// definitions re-pointed at the copy's own.
		Sim ICloneable<Sim>.Clone() {
			var c = this with { };
			c.design = design?.Clone();
			c.pressJudged = copyList(pressJudged);
			c.extraDefs = cloneList(extraDefs);
			c.autoJoints = cloneList(autoJoints);
			// bodies: copied, then every link re-pointed
			var bm = new Dictionary<Body, Body>();   // (Body hashes by identity)
			c.bodies = new List<Body>(bodies.Count);
			foreach (var b in bodies) { var nb = b?.Clone(); c.bodies.Add(nb); if (b != null) bm[b] = nb; }
			c.world = world?.Clone();
			if (world != null) bm[world] = c.world;
			Body mb(Body b) => b != null && bm.TryGetValue(b, out var nb) ? nb : b;
			BodyDef md(BodyDef d) {
				if (d == null) return null;
				for (int i = 0; i < design.bodies.Count; i++) if (ReferenceEquals(design.bodies[i], d)) return c.design.bodies[i];
				for (int i = 0; i < extraDefs.Count; i++) if (ReferenceEquals(extraDefs[i], d)) return c.extraDefs[i];
				return d;
			}
			JointDef mj(JointDef j) {
				if (j == null) return null;
				for (int i = 0; i < design.joints.Count; i++) if (ReferenceEquals(design.joints[i], j)) return c.design.joints[i];
				for (int i = 0; i < autoJoints.Count; i++) if (ReferenceEquals(autoJoints[i], j)) return c.autoJoints[i];
				return j;
			}
			void fixBody(Body b) {
				if (b == null) return;
				b.d = md(b.d); b.swDef = md(b.swDef);
				b.root = mb(b.root); b.rollParent = mb(b.rollParent);
				b.mag = mb(b.mag); b.top = mb(b.top); b.pawl = mb(b.pawl);
				for (int i = 0; i < b.pieces.Count; i++) b.pieces[i] = mb(b.pieces[i]);
			}
			foreach (var b in c.bodies) fixBody(b);
			fixBody(c.world);
			c.joints = new List<Joint>(joints.Count);
			foreach (var J in joints) {
				var K = J?.Clone();
				if (K != null) { K.j = mj(K.j); K.A = mb(K.A); K.B = mb(K.B); K.R = mb(K.R); }
				c.joints.Add(K);
			}
			c.pairs = new List<(Body first, Body second)>(pairs.Count);
			foreach (var p in pairs) c.pairs.Add((mb(p.first), mb(p.second)));
			c.pairCost = copyList(pairCost); c.pairOff = copyList(pairOff);
			c.notices = new List<string>(notices);
			c.events = copyList(events);
			c.BR = mb(BR); c.CH = mb(CH);
			c.hand.b = mb(hand.b);
			c.animHand = animHand.ToArray();
			for (int i = 0; i < c.animHand.Length; i++) c.animHand[i].b = mb(c.animHand[i].b);
			c.rollHand.b = mb(rollHand.b);
			c.recoilWin = recoilWin.ToArray();
			c.magTmpl = md(magTmpl);
			c.pushers = copyList(pushers);
			for (int i = 0; i < c.pushers.Count; i++) { var p = c.pushers[i]; p.b = mb(p.b); c.pushers[i] = p; }
			c.STR = mb(STR);
			c.gas = copyList(gas);
			for (int i = 0; i < c.gas.Count; i++) { var g = c.gas[i]; g.P = mb(g.P); c.gas[i] = g; }
			c.chamberR = copyList(chamberR);
			c.gunBox = gunBox.ToArray();
			c.malfCount = malfCount.ToArray();
			c.chambers = cloneList(chambers);
			foreach (var ch in c.chambers) if (ch != null) { ch.BR = mb(ch.BR); ch.CH = mb(ch.CH); }
			c.cyl = copyList(cyl);
			c.cylBy = mb(cylBy);
			c.muzzleCh = copyList(muzzleCh);
			c.charge = copyList(charge);
			c.fired = copyList(fired);
			c.capped = copyList(capped);
			c.loading = copyList(loading);
			return c;
		}
		public virtual bool Equals(Sim other) => ReferenceEquals(this, other);   // the same simulation
		public override int GetHashCode() => base.GetHashCode();
		public override string ToString() => "Sim " + (design?.name ?? "");
	}

	public const double PHYSICS_BUDGET_MS = 14;   // the bench and range: physics past this much real time a frame slows down instead

	// Cheats, for fun: not realistic. Every gun built while one is on uses it (bench, range, reliability tests, career);
	// reports say so.
	public partial struct Cheats { public bool autoFeed, bruteForce; }

	public partial struct BoreLine {
		public bool ok = false; public V2 face, dir; public double faceS = 0, faceLat = 0;
		public BoreLine() { }
	}
}
