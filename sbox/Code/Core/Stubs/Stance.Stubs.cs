// Stubs for the functions stance.hpp declares (Stance.Types.cs has its types). Each is replaced by its translation
// from stance.cpp, which then removes the stub here. The signatures are the contract.
//
// NpcDef and NpcBoneAt come from npc.hpp, which isn't ported yet: the stubs that use them stay behind POLYGUN_NPC until
// it is (then delete the #if and #endif lines).
namespace PolyGun;

public static partial class G {
	// ---------------------------------------------------------------- stance.cpp
	// const char* stanceName(int kind);   // "Standing", "Kneeling", "Sitting", "Prone"
	public static string stanceName(int kind) { throw new NotImplementedException("stanceName"); }
#if POLYGUN_NPC
	// The character's aiming (right) eye and its firing shoulder's pocket (where a butt beds in: inside the shoulder
	// joint, just under the collarbone, on the front of the chest), in its own frame, P from npcPose
	// void stanceEye(const NpcDef& n, const std::vector<NpcBoneAt>& P, double out[3]);
	public static void stanceEye(NpcDef n, List<NpcBoneAt> P, double[] @out) { throw new NotImplementedException("stanceEye"); }
	// void stancePocket(const NpcDef& n, const std::vector<NpcBoneAt>& P, double out[3], double in = -1, double up = -25);
	public static void stancePocket(NpcDef n, List<NpcBoneAt> P, double[] @out, double @in = -1, double up = -25) { throw new NotImplementedException("stancePocket"); }
	// +1 when the character's right is its frame's +x
	// double stanceSide(const NpcDef& n);
	public static double stanceSide(NpcDef n) { throw new NotImplementedException("stanceSide"); }
	// the character bent into the stance (a copy; only bends, turns, twists and the firing shoulder's place change)
	// NpcDef npcStanced(const NpcDef& n, const Stance& s);
	public static NpcDef npcStanced(NpcDef n, Stance s) { throw new NotImplementedException("npcStanced"); }
	// the legs (and, prone, the pelvis tipped down to lie on the ground) set for a stance; only bends, turns and twists
	// void stanceLegs(NpcDef& m, int kind, double kneeFix = 0, double toeFix = 0);   (m changed in place)
	public static void stanceLegs(NpcDef m, int kind, double kneeFix = 0, double toeFix = 0) { throw new NotImplementedException("stanceLegs"); }
	// kneeling: how much further the firing thigh and foot turn for the knee and the toes to touch down level with the
	// support foot (each body's legs differ); 0 for the other stances
	// void stanceFitLegs(const NpcDef& n, int kind, double& kneeFix, double& toeFix);   (both always written)
	public static void stanceFitLegs(NpcDef n, int kind, out double kneeFix, out double toeFix) { throw new NotImplementedException("stanceFitLegs"); }
	// the ground under a body posed so (P from npcPose): its lowest point, legs, hips and chest (not the arms), mm in its frame
	// double stanceGround(const NpcDef& n, const std::vector<NpcBoneAt>& P);
	public static double stanceGround(NpcDef n, List<NpcBoneAt> P) { throw new NotImplementedException("stanceGround"); }
	// the stance for this gun: with a butt and the cheek down, solved so the pocket meets the butt plate as nearly as a
	// body can (limits on every bend); otherwise standing easy, leaning in a little, the face turned down the bore. Either
	// way a hand on the gun that's out of easy reach brings its shoulder forward (and with a stock, turns the chest).
	// Stance solveStance(const NpcDef& n, const StanceAim& aim);
	public static Stance solveStance(NpcDef n, StanceAim aim) { throw new NotImplementedException("solveStance"); }
	// the pocket relative to the eye in the body's frame (forward, up, right mm) for this stance
	// void stancePocketFromEye(const NpcDef& n, const Stance& s, double out[3]);
	public static void stancePocketFromEye(NpcDef n, Stance s, double[] @out) { throw new NotImplementedException("stancePocketFromEye"); }
	// the shoulder joints ([0] right, [1] left) relative to the eye in the body's frame for this stance
	// void stanceShouldersFromEye(const NpcDef& n, const Stance& s, double out[2][3]);
	public static void stanceShouldersFromEye(NpcDef n, Stance s, double[][] @out) { throw new NotImplementedException("stanceShouldersFromEye"); }
#endif
}
