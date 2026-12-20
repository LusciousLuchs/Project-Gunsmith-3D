// Stubs for the functions solver.hpp declares (Solver.Types.cs has its types). Each is replaced by its translation from
// the .cpp file named in its section, which then removes the stub here. The signatures are the contract.
namespace PolyGun;

public static partial class sim {
	public partial record class Sim {
		// Body* find(const std::string& id);
		public Body find(string id) { throw new NotImplementedException("Sim.find"); }
	}

	// ---------------------------------------------------------------- cartridges.cpp
	// const char* malfName(Malf m);
	public static string malfName(Malf m) { throw new NotImplementedException("malfName"); }
	// const char* malfAdvice(Malf m);
	public static string malfAdvice(Malf m) { throw new NotImplementedException("malfAdvice"); }
	// bool magLoadPoint(const Sim& S, const Body& M, V2& w);     // where to hold a round to push it into this magazine (m)
	// (w is written only when it returns true)
	public static bool magLoadPoint(Sim S, Body M, ref V2 w) { throw new NotImplementedException("magLoadPoint"); }
	// loose rounds: physical cartridges. Hold one in the open action, in line with the bore and in front of the
	// breech face, and it drops into place; closing the breech (or pushing it by hand) seats it in the chamber.
	// Body* spawnRound(Sim& S, V2 headMM, double vx = 0, double vy = 0);  // head position in mm, velocity m/s
	public static Body spawnRound(Sim S, V2 headMM, double vx = 0, double vy = 0) { throw new NotImplementedException("spawnRound"); }
	// Body* dropIntoChamber(Sim& S, int k);                             // a round pushed home into chamber k of an open action
	public static Body dropIntoChamber(Sim S, int k) { throw new NotImplementedException("dropIntoChamber"); }
	// int looseRounds(const Sim& S);                                       // rounds lying about (not chambered)
	public static int looseRounds(Sim S) { throw new NotImplementedException("looseRounds"); }
	// int jamCount(const Sim& S);
	public static int jamCount(Sim S) { throw new NotImplementedException("jamCount"); }
	// BoreLine boreLine(const Sim& S);   // chamber mouth (m), bore direction, and where the breech face sits along it
	public static BoreLine boreLine(Sim S) { throw new NotImplementedException("boreLine"); }

	// ---------------------------------------------------------------- reliability.cpp
	// void bruteForceTick(Sim& S);         // (run() calls it)
	public static void bruteForceTick(Sim S) { throw new NotImplementedException("bruteForceTick"); }

	// ---------------------------------------------------------------- solver.cpp
	// void useChamber(Sim& S, int k);          // swap chamber k's state into the working fields (no-op with one chamber)
	public static void useChamber(Sim S, int k) { throw new NotImplementedException("useChamber"); }
	// bool hasCylinder(const Sim& S);
	public static bool hasCylinder(Sim S) { throw new NotImplementedException("hasCylinder"); }
	// void cylinderIndex(Sim& S);              // turn it one chamber (the next comes in line with the bore)
	public static void cylinderIndex(Sim S) { throw new NotImplementedException("cylinderIndex"); }
	// int cylinderLive(const Sim& S);          // live rounds in it, the one in line included
	public static int cylinderLive(Sim S) { throw new NotImplementedException("cylinderLive"); }
	// int cylinderReload(Sim& S);              // swing it out: empty every chamber, fill them all; rounds put in
	public static int cylinderReload(Sim S) { throw new NotImplementedException("cylinderReload"); }
	// double cylinderAngle(const Sim& S);      // degrees it has turned from where it was drawn (for the eye)
	public static double cylinderAngle(Sim S) { throw new NotImplementedException("cylinderAngle"); }
	// int chamberCount(const Sim& S);
	public static int chamberCount(Sim S) { throw new NotImplementedException("chamberCount"); }
	// bool anyChambered(Sim& S);               // a live round in any chamber
	public static bool anyChambered(Sim S) { throw new NotImplementedException("anyChambered"); }
	// int chamberedCount(Sim& S);
	public static int chamberedCount(Sim S) { throw new NotImplementedException("chamberedCount"); }

	// std::unique_ptr<Sim> build(const Design& d);   (null: it couldn't be built)
	public static Sim build(Design d) { throw new NotImplementedException("build"); }
	// void substep(Sim& S);
	public static void substep(Sim S) { throw new NotImplementedException("substep"); }
	// int run(Sim& S, double dt, int maxSteps = 0, double budgetMs = 0);   // budgetMs > 0: stop early past that much real time
	//                                                                     // (the game slows instead of freezing) and run the failsafe
	public static int run(Sim S, double dt, int maxSteps = 0, double budgetMs = 0) { throw new NotImplementedException("run"); }
	// Cheats& cheats();   (a reference to the one set of cheats: sim.cheats().autoFeed = ... sets it)
	public static ref Cheats cheats() { throw new NotImplementedException("cheats"); }
	// std::string cheatsOn(const Sim& S);   // "" or "auto feed, brute force" (what this gun was built with)
	public static string cheatsOn(Sim S) { throw new NotImplementedException("cheatsOn"); }
	// bool inBattery(const Sim& S);
	public static bool inBattery(Sim S) { throw new NotImplementedException("inBattery"); }
	// double breechGap(const Sim& S);                // mm
	public static double breechGap(Sim S) { throw new NotImplementedException("breechGap"); }
	// V2 wpt(const Body& b, V2 l);                   // local (m) -> world (m)
	public static V2 wpt(Body b, V2 l) { throw new NotImplementedException("wpt"); }
	// V2 lpt(const Body& b, V2 w);                   // world (m) -> local (m)
	public static V2 lpt(Body b, V2 w) { throw new NotImplementedException("lpt"); }
	// double axial(const Body& A, const Body& B, V2 rel0);
	public static double axial(Body A, Body B, V2 rel0) { throw new NotImplementedException("axial"); }
	// V2 designToWorld(const Sim& S, const std::string& bodyId, V2 pmm);  // design point (mm) carried by body -> current (mm)
	public static V2 designToWorld(Sim S, string bodyId, V2 pmm) { throw new NotImplementedException("designToWorld"); }

	// magazines
	// Joint* magwell(Sim& S);   (null: none)
	public static Joint magwell(Sim S) { throw new NotImplementedException("magwell"); }
	// double holdPoint(const BreechDef& br);                    // mm open where a bolt hold-open catches
	public static double holdPoint(BreechDef br) { throw new NotImplementedException("holdPoint"); }
	// double searPoint(const BreechDef& br);                    // mm open where an open bolt's sear holds it
	public static double searPoint(BreechDef br) { throw new NotImplementedException("searPoint"); }
	// Body* seatedMag(Sim& S);                                   // attached and latched, or null
	public static Body seatedMag(Sim S) { throw new NotImplementedException("seatedMag"); }
	// Body* spawnMagazine(Sim& S, V2 centreMM, bool seat);      // full magazine; seat=true puts it straight in the well
	public static Body spawnMagazine(Sim S, V2 centreMM, bool seat) { throw new NotImplementedException("spawnMagazine"); }
	// void dropMagazine(Sim& S);                                 // unlatch and pull the seated magazine out
	public static void dropMagazine(Sim S) { throw new NotImplementedException("dropMagazine"); }
	// void quickReload(Sim& S);                                  // drop the old magazine, seat a full one
	public static void quickReload(Sim S) { throw new NotImplementedException("quickReload"); }
	// Recorded animations: start one (false if that slot has no keys: do the plain action instead), and whether one is
	// playing. While it plays, its hands grip and move parts every substep.
	// bool playAnim(Sim& S, const std::string& slot, bool exact = false);   // a slot with versions ("reload~2"...) plays one of them at random (exact: just that one)
	public static bool playAnim(Sim S, string slot, bool exact = false) { throw new NotImplementedException("playAnim"); }
	// bool animPlaying(const Sim& S);
	public static bool animPlaying(Sim S) { throw new NotImplementedException("animPlaying"); }
	// int clipInHand(const Sim& S);                              // rounds on a stripper clip the animation holds (-1: none)
	public static int clipInHand(Sim S) { throw new NotImplementedException("clipInHand"); }
	// int clipSeatedLeft(const Sim& S);                          // (0.10.20) rounds on a clip seated over the magazine (0: empty, still there; -1: none)
	public static int clipSeatedLeft(Sim S) { throw new NotImplementedException("clipSeatedLeft"); }
	// Body* clipTarget(Sim& S);                                  // the magazine a clip strips into (seated, else built in)
	public static Body clipTarget(Sim S) { throw new NotImplementedException("clipTarget"); }
	// int benchStrip(Sim& S, int most = 1 << 30);   // seat a clip and strip it over half a second or so (no animation): rounds it will load, 0 if it can't
	public static int benchStrip(Sim S, int most = 1 << 30) { throw new NotImplementedException("benchStrip"); }
	// double clipSlide(const Sim& S);   // (0.10.0) while a clip is stripped: how far the next round has gone off it into the magazine (0..1), else -1
	public static double clipSlide(Sim S) { throw new NotImplementedException("clipSlide"); }
	// AnimHands animHandsNow(const Sim& S);                      // where the hands are now (the pose's hold when none plays)
	public static AnimHands animHandsNow(Sim S) { throw new NotImplementedException("animHandsNow"); }
	// int fillMagazines(Sim& S);                                 // top up every magazine (seated and on the bench); rounds added
	public static int fillMagazines(Sim S) { throw new NotImplementedException("fillMagazines"); }
	// Body* clipMagazine(Sim& S);                                // the magazine stripper clips load (seated, else built in), when the gun takes them and it has room
	public static Body clipMagazine(Sim S) { throw new NotImplementedException("clipMagazine"); }
	// bool clipOpen(Sim& S);                                     // the action open far enough for a clip to be stripped in over the magazine
	public static bool clipOpen(Sim S) { throw new NotImplementedException("clipOpen"); }
	// int stripClip(Sim& S, int most = 1 << 30);                 // one clip's worth into it if the action's open (at most `most`); rounds added
	public static int stripClip(Sim S, int most = 1 << 30) { throw new NotImplementedException("stripClip"); }
	// Remove spent cases that have lain on the bench `caseLife` seconds, and magazines out of the gun (full or empty) nobody
	// has touched for `magLife` seconds; and keep at most `maxLoose` magazines lying out, clearing the oldest first (never one
	// in the gun or in the hand). Real time, so slow motion doesn't keep them about. Returns how many were removed.
	// int tidy(Sim& S, double dt, double caseLife = 10, double magLife = 20, int maxLoose = 6);
	public static int tidy(Sim S, double dt, double caseLife = 10, double magLife = 20, int maxLoose = 6) { throw new NotImplementedException("tidy"); }
	// int looseMagazines(Sim& S);                                // magazines lying out of the gun (not held)
	public static int looseMagazines(Sim S) { throw new NotImplementedException("looseMagazines"); }
	// void retireBody(Sim& S, Body& b);                          // take a spawned or loose body away (its room is reused)
	// (also declared in solver_internal.hpp: "take a body out of the test (it can be reused later)")
	public static void retireBody(Sim S, Body b) { throw new NotImplementedException("retireBody"); }
	// bool handLoad(Sim& S);                                     // drop a round straight into an open chamber (shortcut)
	public static bool handLoad(Sim S) { throw new NotImplementedException("handLoad"); }
	// void setKey(Sim& S, const std::string& key, bool down);    // press or release the controls bound to a key
	public static void setKey(Sim S, string key, bool down) { throw new NotImplementedException("setKey"); }
	// bool hasControl(const Sim& S, const std::string& key);
	public static bool hasControl(Sim S, string key) { throw new NotImplementedException("hasControl"); }

	// geometry helpers shared with the app
	// double polyArea(const std::vector<V2>& p);
	public static double polyArea(List<V2> p) { throw new NotImplementedException("polyArea"); }
	// V2 polyCentroid(const std::vector<V2>& p);
	public static V2 polyCentroid(List<V2> p) { throw new NotImplementedException("polyCentroid"); }
	// bool inPoly(double x, double y, const std::vector<V2>& p);
	public static bool inPoly(double x, double y, List<V2> p) { throw new NotImplementedException("inPoly"); }
	// V2 closestOnSeg(V2 p, V2 a, V2 b, double* d2);   (every caller passes d2: the squared distance)
	public static V2 closestOnSeg(V2 p, V2 a, V2 b, out double d2) { throw new NotImplementedException("closestOnSeg"); }
	// bool solidPoint(const Body& A, V2 l, V2& bq, double& d);   // is local point l inside A's material (d: how deep, m)
	// (also in solver_internal.hpp: "Is local point l (m) inside A's solid: its outline less its cuts (cavities)? If so, the
	// nearest surface point there (an outline edge outside the cuts, or a cut's wall) and how far it is." bq and d are
	// written only when it returns true)
	public static bool solidPoint(Body A, V2 l, ref V2 bq, ref double d) { throw new NotImplementedException("solidPoint"); }
	// std::string partName(const Body& b);
	public static string partName(Body b) { throw new NotImplementedException("partName"); }
	// void interpTable(const std::vector<V2>& tab, double u, double& val, double& slope);
	public static void interpTable(List<V2> tab, double u, out double val, out double slope) { throw new NotImplementedException("interpTable"); }
}
