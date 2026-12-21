// Gunsmith3D - stance.cpp, the part ported so far: the stances' names. (Bending a character into a stance needs the
// character maker's bodies, npc.cpp, which isn't ported: Pose's mannequin leans by its own simpler rule, PoseRig.cs.)
namespace PolyGun;

public static partial class G {
	// const char* stanceName(int kind);   // "Standing", "Kneeling", "Sitting", "Prone"
	public static string stanceName(int kind) {
		string[] N = { "Standing", "Kneeling", "Sitting", "Prone" };
		return N[Math.Clamp(kind, 0, STANCE_COUNT - 1)];
	}
}
