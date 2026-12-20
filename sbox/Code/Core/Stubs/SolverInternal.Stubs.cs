// Stubs for the functions solver_internal.hpp declares: the solver's internals shared between the core's source files
// (not part of the public API). solidPoint and retireBody, declared in solver.hpp too, are in Solver.Stubs.cs. Each is
// replaced by its translation from the .cpp file named in its section, which then removes the stub here.
namespace PolyGun;

public static partial class sim {
	// ---------------------------------------------------------------- solver.cpp
	// XPBD position constraint: move pA (on A) toward pB (on B) along n by c. Welded pieces push their assembly.
	// void solve(Body& A, Body& B, V2 pA, V2 pB, double nx, double ny, double c);
	public static void solve(Body A, Body B, V2 pA, V2 pB, double nx, double ny, double c) { throw new NotImplementedException("solve"); }
	// void placePieces(Body& r);
	public static void placePieces(Body r) { throw new NotImplementedException("placePieces"); }
	// void bbox(Body& b);
	public static void bbox(Body b) { throw new NotImplementedException("bbox"); }
	// void contacts(Body& A, Body& B, double mu);   // push B's boundary samples out of A, with friction
	public static void contacts(Body A, Body B, double mu) { throw new NotImplementedException("contacts"); }
	// bool makeBody(const BodyDef& d, Body& b);   (fills b in place: `Body b; makeBody(d, b)` -> `var b = new Body(); makeBody(d, b)`)
	public static bool makeBody(BodyDef d, Body b) { throw new NotImplementedException("makeBody"); }
	// Room for a spawned body (magazine, round or case): a removed one is reused before the reserve is used up.
	// `def` is where its BodyDef goes; returns false if there's no room. Put the body in with placeSpawned.
	// bool spawnSlot(Sim& S, Body** slot, BodyDef** def);   (slot null: a new body goes on the end of S.bodies; def is a
	// retired body's own BodyDef to fill, or a new one added to S.extraDefs)
	public static bool spawnSlot(Sim S, out Body slot, out BodyDef def) { throw new NotImplementedException("spawnSlot"); }
	// Body* placeSpawned(Sim& S, Body* slot, const Body& b);   (C++ `*slot = b` overwrites the retired body in place:
	// slot.assign(b), so what points at that body still does; slot null: a copy of b added at the end. Returns it.)
	public static Body placeSpawned(Sim S, Body slot, Body b) { throw new NotImplementedException("placeSpawned"); }
	// void resample(Body& b);  // contact points along the outline
	public static void resample(Body b) { throw new NotImplementedException("resample"); }

	// ---------------------------------------------------------------- cartridges.cpp
	// void cartridgeSetup(Sim& S);                 // after build
	public static void cartridgeSetup(Sim S) { throw new NotImplementedException("cartridgeSetup"); }
	// void cartridgeForces(Sim& S);                // before integration: magazine followers
	public static void cartridgeForces(Sim S) { throw new NotImplementedException("cartridgeForces"); }
	// void cartridgeStep(Sim& S);                  // after the main constraints: feeding, chambering, extraction, jams
	public static void cartridgeStep(Sim S) { throw new NotImplementedException("cartridgeStep"); }
	// void legacyRoundsStep(Sim& S);               // loose and hand-loaded rounds only (simplified feeding)
	public static void legacyRoundsStep(Sim S) { throw new NotImplementedException("legacyRoundsStep"); }
}
