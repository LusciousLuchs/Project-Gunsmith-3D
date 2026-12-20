// Stubs for the functions muzzle.hpp declares (Muzzle.Types.cs has its types). Each is replaced by its translation from
// muzzle.cpp, which then removes the stub here. The signatures are the contract.
namespace PolyGun;

public static partial class muzzle {
	// ---------------------------------------------------------------- muzzle.cpp
	// const std::vector<CapSize>& capSizes();                    // #10, #11, #12, musket (top hat)
	public static List<CapSize> capSizes() { throw new NotImplementedException("muzzle.capSizes"); }
	// const CapSize& capOf(const std::string& id, double boreMM); // the one named, else the usual for that bore
	public static CapSize capOf(string id, double boreMM) { throw new NotImplementedException("muzzle.capOf"); }
	// const CapSize& capFor(const Design& d);                     // the gun's nipple
	public static CapSize capFor(Design d) { throw new NotImplementedException("muzzle.capFor"); }
	// const std::vector<Caliber>& calibers();                     // common bores, .31 to .75
	public static List<Caliber> calibers() { throw new NotImplementedException("muzzle.calibers"); }
	// std::string caliberName(double mm);                         // ".54" (hundredths of an inch)
	public static string caliberName(double mm) { throw new NotImplementedException("muzzle.caliberName"); }

	// double plugLength(const BarrelDef& b);                      // mm of breech plug at the back of the bore
	public static double plugLength(BarrelDef b) { throw new NotImplementedException("muzzle.plugLength"); }
	// bool boreEnds(const BodyDef& b, V2& face, V2& muzzle);      // the plug's face and the muzzle (design mm)
	// (written only when it returns true)
	public static bool boreEnds(BodyDef b, ref V2 face, ref V2 muz) { throw new NotImplementedException("muzzle.boreEnds"); }
	// double boreLength(const BodyDef& b);                        // plug face to muzzle, mm
	public static double boreLength(BodyDef b) { throw new NotImplementedException("muzzle.boreLength"); }
	// double usualGrains(const BarrelDef& b, double boreLen);
	public static double usualGrains(BarrelDef b, double boreLen) { throw new NotImplementedException("muzzle.usualGrains"); }
	// double grains(const BarrelDef& b, double boreLen);          // as set, else the usual
	public static double grains(BarrelDef b, double boreLen) { throw new NotImplementedException("muzzle.grains"); }
	// double ballDia(const BarrelDef& b);                         // as set, else the usual fit
	public static double ballDia(BarrelDef b) { throw new NotImplementedException("muzzle.ballDia"); }
	// double ballMass(const BarrelDef& b);                        // g, one projectile
	public static double ballMass(BarrelDef b) { throw new NotImplementedException("muzzle.ballMass"); }
	// const char* shotName(const std::string& shot);
	public static string shotName(string shot) { throw new NotImplementedException("muzzle.shotName"); }
	// Fit fitOf(const BarrelDef& b);
	public static Fit fitOf(BarrelDef b) { throw new NotImplementedException("muzzle.fitOf"); }
	// double velocity(const BarrelDef& b, double grains, double massG, double boreLen);   // m/s for that much powder behind that weight
	public static double velocity(BarrelDef b, double grains, double massG, double boreLen) { throw new NotImplementedException("muzzle.velocity"); }
	// Cartridge loadOf(const BodyDef& barrel);                    // the usual load as a cartridge (kind "muzzle")
	public static Cartridge loadOf(BodyDef barrel) { throw new NotImplementedException("muzzle.loadOf"); }
	// V2 nippleAt(const Design& d, int chamber = 0);              // where the cap sits (design mm)
	public static V2 nippleAt(Design d, int chamber = 0) { throw new NotImplementedException("muzzle.nippleAt"); }

	// ---- in the simulation (the Sim's own fields: muzzleCh, charge, fired, capped, loading)
	// void setup(sim::Sim& S);                    // at build: which chambers are loaded from the muzzle, start loaded and capped
	public static void setup(sim.Sim S) { throw new NotImplementedException("muzzle.setup"); }
	// bool isMuzzle(const sim::Sim& S, int k);
	public static bool isMuzzle(sim.Sim S, int k) { throw new NotImplementedException("muzzle.isMuzzle"); }
	// bool anyMuzzle(const sim::Sim& S);
	public static bool anyMuzzle(sim.Sim S) { throw new NotImplementedException("muzzle.anyMuzzle"); }
	// bool needsCap(const sim::Sim& S, int k);    // fired by a percussion cap
	public static bool needsCap(sim.Sim S, int k) { throw new NotImplementedException("muzzle.needsCap"); }
	// bool anyCaps(const sim::Sim& S);
	public static bool anyCaps(sim.Sim S) { throw new NotImplementedException("muzzle.anyCaps"); }
	// int capIndex(const sim::Sim& S, int k);     // its place in Sim::capped (a cylinder: the chamber in line)
	public static int capIndex(sim.Sim S, int k) { throw new NotImplementedException("muzzle.capIndex"); }
	// bool capFails(sim::Sim& S);                 // the cap goes off but doesn't light the charge (a roll against its size's rate)
	public static bool capFails(sim.Sim S) { throw new NotImplementedException("muzzle.capFails"); }
	// void shot(sim::Sim& S);                     // the swapped-in muzzle chamber fires: what it throws, burst/bulged barrels
	public static void shot(sim.Sim S) { throw new NotImplementedException("muzzle.shot"); }
	// const char* stepName(int step);
	public static string stepName(int step) { throw new NotImplementedException("muzzle.stepName"); }
	// double stepTime(const sim::Sim& S, int step, int chamber);
	public static double stepTime(sim.Sim S, int step, int chamber) { throw new NotImplementedException("muzzle.stepTime"); }
	// void queue(sim::Sim& S, int step, int chamber, double grains = 0);   // one step, after whatever is being done
	public static void queue(sim.Sim S, int step, int chamber, double grains = 0) { throw new NotImplementedException("muzzle.queue"); }
	// int reload(sim::Sim& S);                    // queue everything to make it ready (loads for empty bores, caps, cock); loads queued, -1 if nothing to do
	public static int reload(sim.Sim S) { throw new NotImplementedException("muzzle.reload"); }
	// bool busy(const sim::Sim& S);
	public static bool busy(sim.Sim S) { throw new NotImplementedException("muzzle.busy"); }
	// std::string doing(const sim::Sim& S);       // "Ramming it home  1.2 s" ("" when idle)
	public static string doing(sim.Sim S) { throw new NotImplementedException("muzzle.doing"); }
	// void tick(sim::Sim& S, double dt);          // (sim::run calls it)
	public static void tick(sim.Sim S, double dt) { throw new NotImplementedException("muzzle.tick"); }
	// double ramrod(const sim::Sim& S, int& chamber);   // the ramrod's tip down the bore, 0 muzzle .. 1 home (< 0: not in use)
	// (chamber is written only while a step is under way)
	public static double ramrod(sim.Sim S, ref int chamber) { throw new NotImplementedException("muzzle.ramrod"); }
	// void loadNow(sim::Sim& S);                  // everything loaded, rammed, capped and cocked at once (the reliability test)
	public static void loadNow(sim.Sim S) { throw new NotImplementedException("muzzle.loadNow"); }
	// bool cock(sim::Sim& S);                     // the built-in hammer drawn back by the thumb; false if it isn't cocked that way
	public static bool cock(sim.Sim S) { throw new NotImplementedException("muzzle.cock"); }
	// std::string state(const sim::Sim& S, int k);   // what's down this bore, in words
	public static string state(sim.Sim S, int k) { throw new NotImplementedException("muzzle.state"); }
	// bool lastShot(const sim::Sim& S, int k, double& v, double& massG, int& balls);   // the last muzzle shot from chamber k
	// (written only when it returns true)
	public static bool lastShot(sim.Sim S, int k, ref double v, ref double massG, ref int balls) { throw new NotImplementedException("muzzle.lastShot"); }
}
