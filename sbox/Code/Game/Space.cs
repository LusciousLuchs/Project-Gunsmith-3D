// Where things are. Three frames meet here:
//   design:  millimetres, x toward the muzzle, y DOWN, z toward the near (right) side, as blueprints store them;
//   drawing: the original game's 3D frame (partmesh): 0.1 units a millimetre, x toward the muzzle, y UP, z = design z;
//   world:   s&box, inches, x forward, y LEFT, z UP.
// drawing -> world is a turn (x, y, z) -> (x, -z, y) and a scale, so triangles keep their winding (s&box, like the
// original game, takes counter-clockwise as the front). The gun's right side (design +z) faces world -y, so the
// original side view is a camera at -y looking along +y.
using Sandbox;

namespace PolyGun;

public static class Space {
	public const float MM = 1f / 25.4f;                 // inches a millimetre
	public const float K = 10f / 25.4f;                 // inches a drawing unit (partmesh.U = 0.1 a millimetre)

	public static Vector3 FromDraw(float x, float y, float z) => new Vector3(x, -z, y) * K;
	public static Vector3 DirFromDraw(float x, float y, float z) => new Vector3(x, -z, y);
	public static Vector3 FromDesign(double x, double y, double z) => new Vector3((float)x, (float)-z, (float)-y) * MM;

	// back again: a world point as drawing units, and as design millimetres (x, y) with its depth z
	public static (float x, float y, float z) ToDraw(Vector3 w) => (w.x / K, w.z / K, -w.y / K);
	public static (double x, double y, double z) ToDesign(Vector3 w) => (w.x / MM, -w.z / MM, -w.y / MM);

	// A partmesh matrix (a rigid move in the drawing frame) as a local position and rotation in the world frame
	public static void Place(GameObject go, partmesh.Matrix M) {
		go.LocalPosition = FromDraw(M.m12, M.m13, M.m14);
		var fwd = DirFromDraw(M.m0, M.m1, M.m2);
		var up = DirFromDraw(M.m4, M.m5, M.m6);
		go.LocalRotation = Rotation.LookAt(fwd, up);
	}
}
