// Gunsmith3D - the Pose sums (app/pose.cpp without its drawing): the body's frame from the aiming eye, the arms reaching
// for the hands, each hand's frame on the gun or off it, the gun as the hold (and an animation) moves it, the drags,
// and the mannequin as a list of pieces (a mesh, a colour, a place) for the host to draw.
//
// The body is a generic posable mannequin (the owner's choice for s&box): the original's plain mannequin (a shirted
// torso, a head with ear defenders, tapered arms, the hands' skin). The original bends a character's skeleton to take
// up the gun (core stance.cpp, which needs the character maker's bodies, not ported); here the mannequin's upper body
// (torso and shoulders) moves against the head instead, so the shoulder pocket meets the butt as far as a body would
// (`lean`: up to 160 mm back, 60 up or down, 50 across), the head staying on the sights.
//
// Frames as pose.cpp: the drawing frame (partmesh: 0.1 units a mm, y up); the body frame in mm: forward, up, right of
// the aiming (right) eye. Everything here is in the drawing frame; the host turns it into its world (Space.FromDraw).
namespace PolyGun;

public static partial class partmesh {
	public const float RAD2DEG = 180.0f / PI;

	// ---------------------------------------------------------------- more of raymath (the functions pose.cpp uses)
	public static float Vector3Length(Vector3 v) => MathF.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z);
	public static float Vector3Distance(Vector3 a, Vector3 b) => Vector3Length(Vector3Subtract(a, b));
	public static Vector3 Vector3Lerp(Vector3 a, Vector3 b, float t) => new Vector3(a.x + t * (b.x - a.x), a.y + t * (b.y - a.y), a.z + t * (b.z - a.z));
	public static Vector3 Vector3RotateByAxisAngle(Vector3 v, Vector3 axis, float angle) {   // (Euler-Rodrigues, as raymath)
		Vector3 result = v;
		float length = MathF.Sqrt(axis.x * axis.x + axis.y * axis.y + axis.z * axis.z);
		if (length == 0.0f) length = 1.0f;
		float ilength = 1.0f / length;
		axis.x *= ilength; axis.y *= ilength; axis.z *= ilength;
		angle /= 2.0f;
		float a = MathF.Sin(angle);
		float b = axis.x * a, c = axis.y * a, d = axis.z * a;
		a = MathF.Cos(angle);
		Vector3 w = new Vector3(b, c, d);
		Vector3 wv = new Vector3(w.y * v.z - w.z * v.y, w.z * v.x - w.x * v.z, w.x * v.y - w.y * v.x);
		Vector3 wwv = new Vector3(w.y * wv.z - w.z * wv.y, w.z * wv.x - w.x * wv.z, w.x * wv.y - w.y * wv.x);
		a *= 2;
		wv.x *= a; wv.y *= a; wv.z *= a;
		wwv.x *= 2; wwv.y *= 2; wwv.z *= 2;
		result.x += wv.x; result.y += wv.y; result.z += wv.z;
		result.x += wwv.x; result.y += wwv.y; result.z += wwv.z;
		return result;
	}
	public static Matrix MatrixRotateY(float angle) {
		Matrix result = MatrixIdentity();
		float cosres = MathF.Cos(angle), sinres = MathF.Sin(angle);
		result.m0 = cosres; result.m2 = -sinres; result.m8 = sinres; result.m10 = cosres;
		return result;
	}
	public static Matrix MatrixInvert(Matrix mat) {
		Matrix result = new Matrix();
		float a00 = mat.m0, a01 = mat.m1, a02 = mat.m2, a03 = mat.m3;
		float a10 = mat.m4, a11 = mat.m5, a12 = mat.m6, a13 = mat.m7;
		float a20 = mat.m8, a21 = mat.m9, a22 = mat.m10, a23 = mat.m11;
		float a30 = mat.m12, a31 = mat.m13, a32 = mat.m14, a33 = mat.m15;
		float b00 = a00 * a11 - a01 * a10, b01 = a00 * a12 - a02 * a10, b02 = a00 * a13 - a03 * a10;
		float b03 = a01 * a12 - a02 * a11, b04 = a01 * a13 - a03 * a11, b05 = a02 * a13 - a03 * a12;
		float b06 = a20 * a31 - a21 * a30, b07 = a20 * a32 - a22 * a30, b08 = a20 * a33 - a23 * a30;
		float b09 = a21 * a32 - a22 * a31, b10 = a21 * a33 - a23 * a31, b11 = a22 * a33 - a23 * a32;
		float invDet = 1.0f / (b00 * b11 - b01 * b10 + b02 * b09 + b03 * b08 - b04 * b07 + b05 * b06);
		result.m0 = (a11 * b11 - a12 * b10 + a13 * b09) * invDet;
		result.m1 = (-a01 * b11 + a02 * b10 - a03 * b09) * invDet;
		result.m2 = (a31 * b05 - a32 * b04 + a33 * b03) * invDet;
		result.m3 = (-a21 * b05 + a22 * b04 - a23 * b03) * invDet;
		result.m4 = (-a10 * b11 + a12 * b08 - a13 * b07) * invDet;
		result.m5 = (a00 * b11 - a02 * b08 + a03 * b07) * invDet;
		result.m6 = (-a30 * b05 + a32 * b02 - a33 * b01) * invDet;
		result.m7 = (a20 * b05 - a22 * b02 + a23 * b01) * invDet;
		result.m8 = (a10 * b10 - a11 * b08 + a13 * b06) * invDet;
		result.m9 = (-a00 * b10 + a01 * b08 - a03 * b06) * invDet;
		result.m10 = (a30 * b04 - a31 * b02 + a33 * b00) * invDet;
		result.m11 = (-a20 * b04 + a21 * b02 - a23 * b00) * invDet;
		result.m12 = (-a10 * b09 + a11 * b07 - a12 * b06) * invDet;
		result.m13 = (a00 * b09 - a01 * b07 + a02 * b06) * invDet;
		result.m14 = (-a30 * b03 + a31 * b01 - a32 * b00) * invDet;
		result.m15 = (a20 * b03 - a21 * b01 + a22 * b00) * invDet;
		return result;
	}
	// a matrix from its columns (x, y, z) and origin, as raylib's Matrix{...} initialiser writes them row by row
	public static Matrix FrameMatrix(Vector3 o, Vector3 X, Vector3 Y, Vector3 Z) {
		return new Matrix { m0 = X.x, m4 = Y.x, m8 = Z.x, m12 = o.x, m1 = X.y, m5 = Y.y, m9 = Z.y, m13 = o.y, m2 = X.z, m6 = Y.z, m10 = Z.z, m14 = o.z, m15 = 1 };
	}

	// ---------------------------------------------------------------- what the host draws
	// A piece of the mannequin: a mesh (made once per key; drawing units, in its own frame), its colour (0xRRGGBBAA), and
	// where it goes (M: a rigid move in the drawing frame; `stretch` scales the mesh along its own y first: a limb whose
	// length isn't the one it was made at)
	public sealed class PosePiece { public string key = ""; public Func<MeshData> make; public uint rgba; public Matrix M; public float stretch = 1; }
	// A dot to grab: what it moves (id as pose.cpp's), where (drawing frame), its colour, a label always shown and one
	// shown when the mouse is on it or it's picked
	public sealed class PoseHandle { public int id; public Vector3 at; public uint rgba; public string label = "", hotLabel = ""; public bool finger, small; }
	public sealed class PoseLine { public Vector3 a, b; public uint rgba; }
	public sealed class PoseReport { public double rightShort, leftShort; public bool buttIn; public double buttOff; }

	static uint Rgba(int r, int g, int b, int a = 255) => ((uint)r << 24) | ((uint)g << 16) | ((uint)b << 8) | (uint)a;

	public sealed class PoseRig {
		// ---- the editor's state (pose.cpp's A.*): set by the host
		public Design design;                 // the design being posed (edited in place; the host commits)
		public sim.Sim S;                     // the bench's simulation (an animation playing on the gun), or null
		public int poseHold = HOLD_AIM;
		public int poseStance = STANCE_STAND;
		public bool poseRested = false;
		public bool animEdit = false, animPreview = false;
		public string animSlot = "reload";
		public double animT = 0;
		public int poseHand = 0, poseDigit = DIGIT_INDEX;   // whose fingers show (0 firing, 1 support, -1 none), the digit picked
		public int posePicked = -1, poseDrag = -1;          // (the host's: for the handles' colours and labels)
		public bool poseFingers = false;

		public PoseRig(Design d) { design = d; }

		// ---------------------------------------------------------------- the mannequin
		public const double UPPER_ARM = 320, FOREARM = 290;
		public static readonly double[][] SHOULDER = { new double[] { -140, -215, 153 }, new double[] { -140, -215, -217 } };
		public static readonly double[] POCKET = { -90, -120, 25 };   // where a butt beds in, standing (body frame from the eye)
		public double[] upperArm = { UPPER_ARM, UPPER_ARM }, forearm = { FOREARM, FOREARM };
		static readonly uint SKIN = Rgba(212, 168, 138), SHIRT = Rgba(72, 86, 78), MUFF = Rgba(44, 48, 52), MUFF2 = Rgba(196, 120, 46), STRAIN = Rgba(224, 92, 78);

		public struct Frame { public Vector3 o, f, u, r; }
		public struct Arm { public Vector3 s, e, w; public double shortBy; }
		public struct WF { public Vector3 o, x, y, z; }
		public sealed class HandGeo { public bool on; public Vector3 c, wrist; public WF f; public List<HandBone> bones = new(); public DigitPose[] dg = arrayOf(DIGIT_COUNT, () => new DigitPose()); }
		public sealed class Limb { public Arm arm; public HandGeo g = new HandGeo(); }
		// the hands as shown, and (an animation taking one onto or off the gun) the two places it's moving between
		public sealed class ViewHands { public Pose P; public HandHold[] from = { new HandHold(), new HandHold() }, to = { new HandHold(), new HandHold() }; public double[] u = { -1, -1 }; }

		static Vector3 V(double x, double y, double z) => new Vector3((float)x, (float)y, (float)z);

		bool playing => S != null && sim.animPlaying(S);
		Animation anim(string slot) {
			if (!design.anims.TryGetValue(slot, out var a)) { a = new Animation(); design.anims[slot] = a; }
			return a;
		}
		public bool restedProne() => poseStance == STANCE_PRONE && poseRested && design.pose.butt.on;

		// The pose as shown: the hold's hands, or an animation's where it has got to (playing on the gun, or on the
		// timeline being edited). The butt and the body always stay as posed.
		public ViewHands viewHands() {
			var V_ = new ViewHands { P = L.cl(design.pose) };
			AnimHands h = null;
			if (playing) h = sim.animHandsNow(S);
			else if (animEdit && design.anims.TryGetValue(animSlot, out var a)) h = animPreview ? animAt(design, a, animT) : animEditAt(design, a, animT);
			if (h != null) {
				V_.P.firing = L.cl(h.firing); V_.P.support = L.cl(h.support);
				V_.from[0] = L.cl(h.fromF); V_.to[0] = L.cl(h.toF); V_.u[0] = h.uF;
				V_.from[1] = L.cl(h.fromS); V_.to[1] = L.cl(h.toS); V_.u[1] = h.uS;
			} else if (restedProne()) {   // (0.10.30) the gun rested: the support hand back under the stock by the butt
				var Sh = new HandHold();
				if (supportUnderButt(design, Sh)) { Sh.elbow = V_.P.support.elbow; V_.P.support = Sh; }
			}
			return V_;
		}
		public Pose viewPose() => viewHands().P;
		// the gun as an animation moves it from the hold (playing on the gun, or on the timeline being edited); false: not moved
		public bool viewGun(double[] g) {
			for (int q = 0; q < 6; q++) g[q] = 0;
			AnimHands h;
			if (playing) h = sim.animHandsNow(S);
			else if (animEdit) {
				if (!design.anims.TryGetValue(animSlot, out var a)) return false;
				h = animPreview ? animAt(design, a, animT) : animEditAt(design, a, animT);
			} else return false;
			for (int q = 0; q < 6; q++) g[q] = h.gun[q];
			return gunMoved(g);
		}
		// the move as a matrix in the gun's drawing frame: turned about `pivot` (drawing units), then shifted
		public static Matrix gunMoveMatrix(double[] g, Vector3 pivot) {
			Matrix R = MatrixMultiply(MatrixMultiply(MatrixRotateX((float)(g[5] * DEG2RAD)), MatrixRotateZ((float)(g[3] * DEG2RAD))), MatrixRotateY((float)(-g[4] * DEG2RAD)));
			return MatrixMultiply(MatrixMultiply(MatrixMultiply(MatrixTranslate(-pivot.x, -pivot.y, -pivot.z), R), MatrixTranslate(pivot.x, pivot.y, pivot.z)),
			                      MatrixTranslate((float)g[0] * U, (float)g[1] * U, (float)g[2] * U));
		}
		public static int animKeyAt(Animation a, double t) {   // the key at this moment on the timeline, or -1
			for (int i = 0; i < a.keys.Count; i++) if (Math.Abs(a.keys[i].t - t) < 0.03) return i;
			return -1;
		}
		// The hand that dragging edits: the hold's, or (editing an animation) the key's at the timeline's moment, made there
		// from where the hands are then if there's no key yet. 0 firing, 1 support, 2 butt.
		public AnimKey editKey() {
			if (!animEdit) return null;
			Animation a = anim(animSlot);
			int k = animKeyAt(a, animT);
			if (k < 0) { editHand(0); k = animKeyAt(a, animT); }
			return k >= 0 ? a.keys[k] : null;
		}
		public HandHold editHand(int which) {
			var P = design.pose;
			if (which == 2 || !animEdit) return which == 0 ? P.firing : which == 1 ? P.support : P.butt;
			Animation a = anim(animSlot);
			int k = animKeyAt(a, animT);
			if (k < 0) {
				AnimHands h = animEditAt(design, a, animT);   // (past the last key: where that key left them)
				var nk = new AnimKey { t = animT, firing = L.cl(h.firing), support = L.cl(h.support), gripF = h.gripF, gripS = h.gripS, turn = h.turn };
				for (int q = 0; q < 6; q++) nk.gun[q] = h.gun[q];
				int pos = 0;
				while (pos < a.keys.Count && !(nk.t < a.keys[pos].t)) pos++;   // (std::upper_bound by time)
				a.keys.Insert(pos, nk);
				k = pos;
			}
			return which == 0 ? a.keys[k].firing : a.keys[k].support;
		}

		// ---------------------------------------------------------------- the body
		public BodyHold cur() => holdOf(design, poseHold);
		public BodyHold editable() {
			BodyHold h = design.pose.hold[poseHold];
			if (!h.set) { h = L.cl(holdOf(design, poseHold)); h.set = true; design.pose.hold[poseHold] = h; }
			return h;
		}
		public static Vector3 eyeWorld(BodyHold h) => W3(h.eye, (float)h.eyeZ * U);
		public Frame bodyFrame() {
			BodyHold h = cur();
			double y = h.yaw * DEG2RAD;
			return new Frame { o = eyeWorld(h), f = V(Math.Cos(y), 0, Math.Sin(y)), u = V(0, 1, 0), r = V(-Math.Sin(y), 0, Math.Cos(y)) };
		}
		public static Vector3 bp(Frame F, double f, double u, double r) {
			return Vector3Add(F.o, Vector3Scale(Vector3Add(Vector3Add(Vector3Scale(F.f, (float)f), Vector3Scale(F.u, (float)u)), Vector3Scale(F.r, (float)r)), U));
		}
		public Vector3 gunPt(V2 mm, double zmm) => Vector3Transform(W3(mm, (float)zmm * U), poseGunMatrix());
		public double partZ(string id) { int i = design.bodyIndex(id); return i >= 0 ? design.bodies[i].z : 0; }

		// ---- (the mannequin's version of the original's stance) the upper body taking up the gun: the torso and the
		// shoulders moved against the head (body frame mm) so the shoulder pocket meets the butt plate, as far as a body
		// leans and a neck bends; the head stays where the hold puts the eye. Worked out for the hold as posed: an
		// animation moving the gun doesn't bend the body.
		public struct Lean { public double f, u, r, miss; public bool on; }
		public const double LEAN_BACK = 160, LEAN_FWD = 40, LEAN_UPDOWN = 60, LEAN_ACROSS = 50;
		// a point on the gun (mm, its drawing z) in the hold's body frame: mm forward, up and right of the eye
		double[] toHold(V2 mm, float z) {
			Frame F = bodyFrame();
			Vector3 w = Vector3Subtract(Vector3Transform(W3(mm, z), holdGunMatrix()), F.o);
			return new double[] { Vector3DotProduct(w, F.f) / U, Vector3DotProduct(w, F.u) / U, Vector3DotProduct(w, F.r) / U };
		}
		// the butt plate's line (through the butt's spot, along its line, in from the stock's ends), body frame mm
		public bool buttPlate(out double[] A_, out double[] B_) {
			A_ = B_ = null;
			var P = design.pose;
			if (!P.butt.on) return false;
			double ang = P.butt.angle * DEG2RAD, dx = Math.Cos(ang), dy = Math.Sin(ang);
			double t0 = -25, t1 = 25;
			int k = design.bodyIndex(P.butt.part);
			if (k >= 0) {
				double lo = 1e9, hi = -1e9;
				foreach (V2 q in outlineOf(design.bodies[k])) {
					double rx = q.x - P.butt.at.x, ry = q.y - P.butt.at.y;
					if (Math.Abs(-rx * dy + ry * dx) < 12) { double al = rx * dx + ry * dy; lo = Math.Min(lo, al); hi = Math.Max(hi, al); }
				}
				if (hi - lo > 30) { t0 = Math.Min(0.0, lo + 12); t1 = Math.Max(0.0, hi - 12); }
			}
			float z = (float)partZ(P.butt.part) * U;
			A_ = toHold(new V2(P.butt.at.x + dx * t0, P.butt.at.y + dy * t0), z);
			B_ = toHold(new V2(P.butt.at.x + dx * t1, P.butt.at.y + dy * t1), z);
			return true;
		}
		static double[] nearestOnSeg(double[] p, double[] a, double[] b) {
			double[] d = { b[0] - a[0], b[1] - a[1], b[2] - a[2] };
			double dd = d[0] * d[0] + d[1] * d[1] + d[2] * d[2];
			double t = dd > 1e-9 ? ((p[0] - a[0]) * d[0] + (p[1] - a[1]) * d[1] + (p[2] - a[2]) * d[2]) / dd : 0;
			t = Math.Clamp(t, 0, 1);
			return new double[] { a[0] + d[0] * t, a[1] + d[1] * t, a[2] + d[2] * t };
		}
		public Lean lean() {
			var ln = new Lean();
			if (poseHold == HOLD_HIGH || !buttPlate(out var a, out var b)) return ln;   // (at high ready the gun is off the shoulder)
			ln.on = true;
			for (int pass = 0; pass < 3; pass++) {   // toward the plate's nearest point, within what a body does
				double[] p = { POCKET[0] + ln.f, POCKET[1] + ln.u, POCKET[2] + ln.r };
				double[] q = nearestOnSeg(p, a, b);
				ln.f = Math.Clamp(ln.f + q[0] - p[0], -LEAN_BACK, LEAN_FWD);
				ln.u = Math.Clamp(ln.u + q[1] - p[1], -LEAN_UPDOWN, LEAN_UPDOWN);
				ln.r = Math.Clamp(ln.r + q[2] - p[2], -LEAN_ACROSS, LEAN_ACROSS);
			}
			double[] p2 = { POCKET[0] + ln.f, POCKET[1] + ln.u, POCKET[2] + ln.r }, q2 = nearestOnSeg(p2, a, b);
			ln.miss = Math.Sqrt((p2[0] - q2[0]) * (p2[0] - q2[0]) + (p2[1] - q2[1]) * (p2[1] - q2[1]) + (p2[2] - q2[2]) * (p2[2] - q2[2]));
			return ln;
		}
		public double[] shoulderMM(int k) { Lean ln = lean(); return new double[] { SHOULDER[k][0] + ln.f, SHOULDER[k][1] + ln.u, SHOULDER[k][2] + ln.r }; }
		public Vector3 pocketPt(Frame F) { Lean ln = lean(); return bp(F, POCKET[0] + ln.f, POCKET[1] + ln.u, POCKET[2] + ln.r); }

		// Two bones from the shoulder to the wrist. The elbow points along `pole`, swung round the shoulder-wrist line by
		// `elbowDeg` (+ up). An arm that's short first pushes its shoulder forward toward the hand (up to 70 mm), as people do.
		public Arm reach(Vector3 s, Vector3 target, Vector3 pole, double elbowDeg, Vector3 up, int armIdx) {
			Arm A_ = new Arm { s = s, e = s, w = target, shortBy = 0 };
			float L1 = (float)upperArm[armIdx] * U, L2 = (float)forearm[armIdx] * U;
			Vector3 d = Vector3Subtract(target, s);
			float dist = Vector3Length(d);
			if (dist < 1e-4f) return A_;
			if (dist > L1 + L2 - 1e-3f) {   // the shoulder comes forward
				float push = Math.Min(dist - (L1 + L2) + 1e-3f, 70f * U);
				s = Vector3Add(s, Vector3Scale(d, push / dist));
				A_.s = s;
				d = Vector3Subtract(target, s);
				dist = Vector3Length(d);
			}
			Vector3 dir = Vector3Scale(d, 1 / dist);
			if (dist > L1 + L2 - 1e-3f) { A_.shortBy = (dist - (L1 + L2)) / U; dist = L1 + L2 - 1e-3f; A_.w = Vector3Add(s, Vector3Scale(dir, dist)); }
			float a = (L1 * L1 - L2 * L2 + dist * dist) / (2 * dist), h = MathF.Sqrt(Math.Max(0f, L1 * L1 - a * a));
			Vector3 p = Vector3Subtract(pole, Vector3Scale(dir, Vector3DotProduct(pole, dir)));
			if (Vector3Length(p) < 1e-5f) p = new Vector3(0, -1, 0);
			p = Vector3Normalize(p);
			if (elbowDeg != 0) {   // swung round the shoulder-wrist line, + toward up
				float sg = Vector3DotProduct(Vector3CrossProduct(dir, p), up) >= 0 ? 1f : -1f;
				p = Vector3RotateByAxisAngle(p, dir, sg * (float)(elbowDeg * DEG2RAD));
			}
			A_.e = Vector3Add(Vector3Add(s, Vector3Scale(dir, a)), Vector3Scale(p, h));
			return A_;
		}
		HandFrame handFrameOf(HandHold h, int side) => handFrame(design, h, side);
		public static Vector3 handPt(WF f, HV p) {
			return Vector3Add(f.o, Vector3Add(Vector3Scale(f.x, (float)p.x), Vector3Add(Vector3Scale(f.y, (float)p.y), Vector3Scale(f.z, (float)p.z))));
		}
		public WF worldFrame(HandFrame f) {
			Matrix M = poseGunMatrix();
			Vector3 G_(HV p) => Vector3Transform(W3(new V2(p.x, p.y), (float)p.z * U), M);
			Vector3 o = G_(f.o);
			return new WF { o = o, x = Vector3Subtract(G_(new HV(f.o.x + f.X.x, f.o.y + f.X.y, f.o.z + f.X.z)), o), y = Vector3Subtract(G_(new HV(f.o.x + f.Y.x, f.o.y + f.Y.y, f.o.z + f.Y.z)), o),
			                z = Vector3Subtract(G_(new HV(f.o.x + f.Z.x, f.o.y + f.Z.y, f.o.z + f.Z.z)), o) };
		}
		// The finger handles: 20 + digit is a fingertip; 40 + digit x 2 + joint a knuckle (0 the one past the base, 1 the next)
		public static bool fingerId(int id, out int digit, out int seg) {
			digit = seg = 0;
			if (id >= 20 && id < 20 + DIGIT_COUNT) { digit = id - 20; seg = 2; return true; }
			if (id >= 40 && id < 40 + DIGIT_COUNT * 2) { digit = (id - 40) / 2; seg = (id - 40) % 2; return true; }
			return false;
		}
		public static bool isFinger(int id) => fingerId(id, out _, out _);
		bool triggerFingerOn() => poseHold == HOLD_AIM;
		void finishGeo(HandGeo g, HandHold h, int side) {
			digitsOf(h, side > 0 ? "firing" : "support", g.dg, design, triggerFingerOn());
			g.bones = handBones(g.dg);
			g.c = handPt(g.f, new HV(0, 0, 0));
			g.wrist = handPt(g.f, handWrist());
		}
		HandGeo handGeo(HandHold h, int side) {   // a hand on the gun
			var g = new HandGeo();
			if (!h.on) return g;
			g.f = worldFrame(handFrameOf(h, side));
			g.on = true;
			finishGeo(g, h, side);
			return g;
		}
		// the forearm's way from the wrist, in hand space
		public static HV armDirOf(WF f, Vector3 elbow) {
			Matrix M = FrameMatrix(f.o, f.x, f.y, f.z);
			Vector3 l = Vector3Transform(elbow, MatrixInvert(M));
			HV w = handWrist(), d = new HV(l.x - w.x, l.y - w.y, l.z - w.z);
			double len = Math.Sqrt(d.x * d.x + d.y * d.y + d.z * d.z);
			return len > 1 ? new HV(d.x / len, d.y / len, d.z / len) : new HV(-1, 0, 0);
		}

		// the gun as the hold has it, before any animation moves it: the muzzle dropped about the butt (in the shoulder), or
		// the firing hand, or the eye
		Vector3 holdPivot() {
			BodyHold h = cur();
			var P = design.pose;
			return P.butt.on ? W3(P.butt.at, (float)partZ(P.butt.part) * U) : P.firing.on ? W3(P.firing.at, (float)partZ(P.firing.part) * U) : eyeWorld(h);
		}
		public Matrix holdGunMatrix() {
			BodyHold h = cur();
			Vector3 e = holdPivot();
			return MatrixMultiply(MatrixMultiply(MatrixTranslate(-e.x, -e.y, -e.z), MatrixRotateZ((float)(-h.tilt * DEG2RAD))), MatrixTranslate(e.x, e.y, e.z));
		}
		public Matrix poseGunMatrix() {   // gun (bench) -> pose: the hold's tilt, then an animation's move about the firing hand
			var P = design.pose;
			Matrix M = holdGunMatrix();
			double[] g = new double[6];
			if (viewGun(g)) {
				Vector3 e = holdPivot();
				Vector3 pv = P.firing.on ? W3(P.firing.at, (float)partZ(P.firing.part) * U) : e;
				M = MatrixMultiply(M, gunMoveMatrix(g, Vector3Transform(pv, M)));
			}
			return M;
		}

		public void poseDefaultHands() {
			var P = design.pose;
			if (P.firing.on) return;
			if (autoHolds(design)) return;   // (0.10.29: held the usual way for its shape)
			var br = design.breech;
			V2 c = new V2(0, 0);
			if (br.on && br.hasFace) c = new V2(br.face.x - 40, br.face.y + 45);
			else if (design.bodies.Count > 0) c = centroidOf(design.bodies[0]);
			P.firing.on = true; P.firing.at = c; P.firing.angle = defaultHandAngle("firing");
			for (int i = design.bodies.Count - 1; i >= 0; i--)
				if (sim.inPoly(c.x, c.y, design.bodies[i].pts)) { P.firing.part = design.bodies[i].id; break; }
			if (P.firing.part == "" && design.bodies.Count > 0) P.firing.part = design.bodies[0].id;
		}
		// where the camera looks from on entering Pose (pose.cpp's poseView: the original's orbit, yaw/pitch in radians,
		// distance in drawing units)
		public void poseView(out Vector3 target, out float yaw, out float pitch, out float dist) {
			Frame F = bodyFrame();
			Vector3 chest = bp(F, -60, -220, -32);
			target = Vector3Lerp(chest, W3(new V2(design.pose.firing.at.x, design.pose.firing.at.y), 0), 0.35f);
			dist = 1900 * U; yaw = 0.95f; pitch = 0.22f;
		}
		public bool poseFocusHand(int hand, out Vector3 target, out float yaw, out float pitch, out float dist) {
			HandGeo g = sideLimb(bodyFrame(), viewHands(), hand == 0 ? 0 : 1).g;
			target = default; yaw = pitch = dist = 0;
			if (!g.on) return false;
			poseHand = hand;
			target = g.c; dist = 420 * U;
			yaw = hand == 0 ? 0.6f : -2.4f;  // from the side the hand is on
			pitch = 0.25f;
			return true;
		}

		// ---- arms
		Vector3 shoulderPt(Frame F, bool right) { double[] s = shoulderMM(right ? 0 : 1); return bp(F, s[0], s[1], s[2]); }
		Vector3 elbowPoleOf(Frame F, bool right, HandHold h) {
			double[] p = new double[3];
			elbowPole(h, right ? 1 : -1, p, design.pose.butt.on, poseHold == HOLD_AIM ? poseStance : STANCE_STAND);
			return Vector3Add(Vector3Scale(F.f, (float)p[0]), Vector3Add(Vector3Scale(F.u, (float)p[1]), Vector3Scale(F.r, (float)p[2])));
		}
		// where a hand off the gun goes: placed, or hanging at the side
		Vector3 offGunWrist(Frame F, HandHold h, bool right) {
			if (h.free) return bp(F, h.pos[0], h.pos[1], h.pos[2]);
			double[] s = shoulderMM(right ? 0 : 1);
			return bp(F, s[0] + 30, s[1] - 555, s[2] + (right ? 22 : -22));
		}
		// which way round a hand is built (its frame's handedness), so a hand off the gun matches the same hand on it
		float handedness(int side) {
			HandHold h = side > 0 ? design.pose.firing : design.pose.support;
			if (h.on) { WF f = worldFrame(handFrameOf(h, side)); return Vector3DotProduct(f.x, Vector3CrossProduct(f.y, f.z)) >= 0 ? 1f : -1f; }
			return -side;
		}
		// a hand off the gun: its fingers carry on from the forearm, the palm turned toward the body, rolled by its twist
		HandGeo freeGeo(Frame F, HandHold h, int side, Arm a) {
			var g = new HandGeo { on = true };
			Vector3 X = Vector3Normalize(Vector3Subtract(a.w, a.e));
			Vector3 Y0 = side > 0 ? Vector3Negate(F.r) : F.r;
			Vector3 Y = Vector3Subtract(Y0, Vector3Scale(X, Vector3DotProduct(X, Y0)));
			if (Vector3Length(Y) < 1e-4f) Y = F.f;
			Y = Vector3Normalize(Y);
			if (h.twist != 0) Y = Vector3RotateByAxisAngle(Y, X, (float)(h.twist * DEG2RAD));
			Vector3 Z = Vector3CrossProduct(X, Y);
			if (handedness(side) < 0) Z = Vector3Negate(Z);
			g.f = new WF { x = Vector3Scale(X, U), y = Vector3Scale(Y, U), z = Vector3Scale(Z, U) };
			HV hw = handWrist();
			g.f.o = Vector3Subtract(a.w, Vector3Add(Vector3Scale(g.f.x, (float)hw.x), Vector3Add(Vector3Scale(g.f.y, (float)hw.y), Vector3Scale(g.f.z, (float)hw.z))));
			finishGeo(g, h, side);
			return g;
		}
		public Limb limbFor(Frame F, HandHold h, int side) {
			bool right = side > 0;
			var Lb = new Limb();
			if (h.on) {
				Lb.g = handGeo(h, side);
				Lb.arm = reach(shoulderPt(F, right), Lb.g.wrist, elbowPoleOf(F, right, h), h.elbow, F.u, right ? 0 : 1);
			} else {
				Lb.arm = reach(shoulderPt(F, right), offGunWrist(F, h, right), elbowPoleOf(F, right, h), h.elbow, F.u, right ? 0 : 1);
				Lb.g = freeGeo(F, h, side, Lb.arm);
			}
			return Lb;
		}
		// a side's arm as shown: where its hand is, or (an animation taking it onto or off the gun) on its way between two
		public Limb sideLimb(Frame F, ViewHands Vh, int k) {
			int side = k == 0 ? 1 : -1;
			HandHold h = k == 0 ? Vh.P.firing : Vh.P.support;
			if (Vh.u[k] < 0) return limbFor(F, h, side);
			Limb a = limbFor(F, Vh.from[k], side), b = limbFor(F, Vh.to[k], side);
			float u = (float)Vh.u[k];
			Limb Lb = u < 0.5f ? a : b;   // (the fingers: the nearer key's)
			Vector3 lerp3(Vector3 p, Vector3 q) => Vector3Lerp(p, q, u);
			Vector3 wrist = lerp3(a.g.wrist, b.g.wrist);
			Vector3 X = Vector3Normalize(lerp3(a.g.f.x, b.g.f.x)), Y = lerp3(a.g.f.y, b.g.f.y);
			Y = Vector3Normalize(Vector3Subtract(Y, Vector3Scale(X, Vector3DotProduct(X, Y))));
			Vector3 Z = Vector3CrossProduct(X, Y);
			if (Vector3DotProduct(Z, lerp3(a.g.f.z, b.g.f.z)) < 0) Z = Vector3Negate(Z);
			var g = new HandGeo { on = Lb.g.on, bones = Lb.g.bones, dg = Lb.g.dg };
			g.f = new WF { x = Vector3Scale(X, U), y = Vector3Scale(Y, U), z = Vector3Scale(Z, U) };
			HV hw = handWrist();
			g.f.o = Vector3Subtract(wrist, Vector3Add(Vector3Scale(g.f.x, (float)hw.x), Vector3Add(Vector3Scale(g.f.y, (float)hw.y), Vector3Scale(g.f.z, (float)hw.z))));
			g.c = handPt(g.f, new HV(0, 0, 0)); g.wrist = wrist;
			double elbow = Vh.from[k].elbow + (Vh.to[k].elbow - Vh.from[k].elbow) * u;
			HandHold mid = u < 0.5f ? Vh.from[k] : Vh.to[k];   // (the elbow's way: the nearer key's hold)
			return new Limb { g = g, arm = reach(shoulderPt(F, side > 0), wrist, elbowPoleOf(F, side > 0, mid), elbow, F.u, side > 0 ? 0 : 1) };
		}

		public PoseReport poseReport() {
			var R = new PoseReport();
			Frame F = bodyFrame();
			ViewHands Vh = viewHands();
			R.rightShort = sideLimb(F, Vh, 0).arm.shortBy;
			R.leftShort = sideLimb(F, Vh, 1).arm.shortBy;
			if (Vh.P.butt.on) {   // (how far the body's own pocket is left from the butt plate: the lean comes as close as a body can)
				Lean ln = lean();
				if (ln.on) R.buttOff = ln.miss;
				else { buttPlate(out var a, out var b); var q = nearestOnSeg(POCKET, a, b); R.buttOff = Math.Sqrt((q[0] - POCKET[0]) * (q[0] - POCKET[0]) + (q[1] - POCKET[1]) * (q[1] - POCKET[1]) + (q[2] - POCKET[2]) * (q[2] - POCKET[2])); }
				R.buttIn = R.buttOff < 25;
			}
			return R;
		}
		// (0.10.0) the animation maker checks its animations against the body: these shoulders and arms
		public void poseAnimBody() {
			var b = new AnimBody();
			for (int k = 0; k < 2; k++) { double[] s = shoulderMM(k); for (int q = 0; q < 3; q++) b.shoulder[k][q] = s[q]; b.upper[k] = upperArm[k]; b.fore[k] = forearm[k]; }
			setAnimBody(b);
		}

		// ---------------------------------------------------------------- the mannequin as pieces
		Matrix bodyM(Frame F) => FrameMatrix(F.o, F.f, F.u, F.r);   // body-frame drawing units -> the drawing frame
		// a limb's place from a to b: its mesh's y along the line (pose.cpp's limb: its rings round, any turn about it will do)
		static bool limbM(Vector3 a, Vector3 b, float bakedLen, out Matrix M, out float stretch) {
			Vector3 d = Vector3Subtract(b, a);
			float len = Vector3Length(d);
			M = MatrixIdentity(); stretch = 1;
			if (len < 1e-6f) return false;
			Vector3 y = Vector3Scale(d, 1 / len), rf = Math.Abs(y.y) < 0.9f ? new Vector3(0, 1, 0) : new Vector3(1, 0, 0);
			Vector3 x = Vector3Normalize(Vector3CrossProduct(rf, y)), z = Vector3CrossProduct(x, y);
			M = FrameMatrix(a, x, y, z);
			stretch = len / bakedLen;
			return true;
		}
		static readonly Vector3 NECK_A = V(-86, -45, -32), NECK_B = V(-112, -165, -32);

		public List<PosePiece> pieces() {
			var o = new List<PosePiece>();
			Frame F = bodyFrame();
			Lean ln = lean();
			Matrix BM = bodyM(F);
			// the torso in a shirt (moved with the lean), the head (fixed on the eye), the neck between
			o.Add(new PosePiece { key = "pose:torso", make = () => mannequinMesh(0), rgba = SHIRT, M = MatrixMultiply(MatrixTranslate((float)ln.f * U, (float)ln.u * U, (float)(ln.r - 32) * U), BM) });
			o.Add(new PosePiece { key = "pose:head", make = () => mannequinMesh(1), rgba = SKIN, M = BM });
			o.Add(new PosePiece { key = "pose:eye", make = () => mannequinMesh(2), rgba = Rgba(60, 50, 46), M = BM });
			o.Add(new PosePiece { key = "pose:muff", make = () => mannequinMesh(3), rgba = MUFF, M = BM });
			o.Add(new PosePiece { key = "pose:muff2", make = () => mannequinMesh(4), rgba = MUFF2, M = BM });
			{
				Vector3 na = bp(F, NECK_A.x, NECK_A.y, NECK_A.z), nb = bp(F, NECK_B.x + ln.f, NECK_B.y + ln.u, NECK_B.z + ln.r);
				if (limbM(na, nb, Vector3Length(Vector3Subtract(NECK_B, NECK_A)) * U, out var M, out float st))
					o.Add(new PosePiece { key = "pose:neck", make = () => limbMesh(3), rgba = SKIN, M = M, stretch = st });
			}
			// the shoulder pocket, where a butt beds in
			if (design.pose.butt.on && poseHold != HOLD_HIGH) {
				PoseReport R = poseReport();
				Vector3 pp = pocketPt(F);
				o.Add(new PosePiece { key = "pose:pocket", make = () => sphereMesh(30 * U, 0, 0, 0), rgba = R.buttIn ? Rgba(110, 230, 140, 128) : Rgba(232, 161, 58, 128), M = MatrixTranslate(pp.x, pp.y, pp.z) });
			}
			// the aiming eye
			{ Vector3 e = eyeWorld(cur()); o.Add(new PosePiece { key = "pose:aimeye", make = () => sphereMesh(4 * U, 0, 0, 0), rgba = Rgba(255, 80, 70), M = MatrixTranslate(e.x, e.y, e.z) }); }
			// arms and hands
			ViewHands VH = viewHands();
			for (int side = 0; side < 2; side++) {
				Limb LB = sideLimb(F, VH, side);
				Arm a = LB.arm;
				bool strain = a.shortBy > 0.5;
				uint skin = strain ? STRAIN : SKIN, shirt = strain ? STRAIN : SHIRT;
				string sd = side == 0 ? "R" : "L";
				o.Add(new PosePiece { key = "pose:shoulder", make = () => sphereMesh(54 * U, 0, 0, 0), rgba = shirt, M = MatrixTranslate(a.s.x, a.s.y, a.s.z) });
				if (limbM(a.s, a.e, (float)upperArm[side] * U, out var Mu, out float su)) {
					int side_ = side;
					o.Add(new PosePiece { key = "pose:upper" + sd, make = () => limbMesh(0, (float)upperArm[side_]), rgba = skin, M = Mu, stretch = su });
					o.Add(new PosePiece { key = "pose:sleeve" + sd, make = () => limbMesh(1, (float)upperArm[side_]), rgba = shirt, M = Mu, stretch = su });
				}
				if (limbM(a.e, a.w, (float)forearm[side] * U, out var Mf, out float sf)) {
					int side_ = side;
					o.Add(new PosePiece { key = "pose:fore" + sd, make = () => limbMesh(2, (float)forearm[side_]), rgba = skin, M = Mf, stretch = sf });
				}
				HandGeo g = LB.g;
				if (!g.on) { o.Add(new PosePiece { key = "pose:fist", make = () => sphereMesh(45 * U, 0, 0, 0), rgba = SKIN, M = MatrixTranslate(a.w.x, a.w.y, a.w.z) }); continue; }
				o.Add(handPiece(g, a.e, SKIN));
			}
			return o;
		}
		// a hand's skin: its pose's surface (cached by the host under its key), placed by the hand's frame; a mirrored frame
		// (built the other way round) gets the surface mirrored across the knuckles and placed by the frame turned right way
		public static PosePiece handPiece(HandGeo g, Vector3 elbow, uint rgba) {
			HV ad = armDirOf(g.f, elbow);
			Vector3 X = Vector3Normalize(g.f.x), Y = Vector3Normalize(g.f.y), Z = Vector3Normalize(g.f.z);
			bool mirrored = Vector3DotProduct(X, Vector3CrossProduct(Y, Z)) < 0;
			var dg = new DigitPose[DIGIT_COUNT];
			var sb = new System.Text.StringBuilder("pose:hand:");
			sb.Append(mirrored ? 'm' : 'n');
			for (int d = 0; d < DIGIT_COUNT; d++) {   // (to 1.5 degrees; the forearm's way to ~5 degrees)
				dg[d] = L.cl(g.dg[d]);
				foreach (double b in g.dg[d].bend) sb.Append(':').Append((int)Math.Round(b / 1.5));
				sb.Append(':').Append((int)Math.Round(g.dg[d].spread / 1.5)).Append(':').Append((int)Math.Round(g.dg[d].oppose / 1.5));
			}
			HV adq = new HV(Math.Round(ad.x * 12) / 12, Math.Round(ad.y * 12) / 12, Math.Round(ad.z * 12) / 12);
			sb.Append(sprintf(":%.3f:%.3f:%.3f", adq.x, adq.y, adq.z));
			return new PosePiece { key = sb.ToString(), make = () => handSkinMesh(dg, adq, mirrored), rgba = rgba, M = FrameMatrix(g.f.o, X, Y, mirrored ? Vector3Negate(Z) : Z) };
		}

		// the line of sight: from the aiming eye, straight along the bore, far out past the muzzle
		public PoseLine lineOfSight() {
			BodyHold h = cur();
			var br = design.breech;
			V2 dir = new V2(1, 0);
			if (br.on && br.hasFace && br.hasMuzzle) {
				double dx = br.muzzle.x - br.face.x, dy = br.muzzle.y - br.face.y, l = Math.Sqrt(dx * dx + dy * dy);
				if (l > 1) dir = new V2(dx / l, dy / l);
			}
			Vector3 e = eyeWorld(h);
			Matrix M = poseGunMatrix();   // the eye looks along the gun as the hold (and an animation) turns it
			Vector3 d = Vector3Normalize(Vector3Subtract(Vector3Transform(W3(new V2(h.eye.x + dir.x * 100, h.eye.y + dir.y * 100), (float)h.eyeZ * U), M), Vector3Transform(e, M)));
			return new PoseLine { a = Vector3Add(e, Vector3Scale(d, 8 * U)), b = Vector3Add(e, Vector3Scale(d, 6000 * U)), rgba = Rgba(255, 80, 70) };
		}

		// ---------------------------------------------------------------- handles
		// the gun's own handles in an animation: its middle (move it) and its muzzle (aim it)
		public Vector3 gunMidWorld() {
			double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
			foreach (var b in design.bodies) if (!b.magazine) foreach (var q in b.pts) { x0 = Math.Min(x0, q.x); x1 = Math.Max(x1, q.x); y0 = Math.Min(y0, q.y); y1 = Math.Max(y1, q.y); }
			if (x0 > x1) return gunPt(new V2(0, 0), 0);
			return gunPt(new V2((x0 + x1) / 2, (y0 + y1) / 2 - 40), 0);
		}
		public Vector3 muzzleWorld() {
			var br = design.breech;
			if (br.on && br.hasMuzzle) return gunPt(br.muzzle, 0);
			double x1 = -1e9, y = 0;
			foreach (var b in design.bodies) foreach (var q in b.pts) if (q.x > x1) { x1 = q.x; y = q.y; }
			return gunPt(new V2(x1, y), 0);
		}
		public List<PoseHandle> handles(List<PoseLine> lines) {
			var o = new List<PoseHandle>();
			if (playing) return o;   // playing on the gun: nothing to grab
			Pose P = viewPose();
			void dot(Vector3 at, int id, uint c, string label, string hot = null) {
				if (poseFingers) return;   // (fingers mode: only the fingertips)
				o.Add(new PoseHandle { id = id, at = at, rgba = c, label = label ?? "", hotLabel = hot ?? label ?? "" });
			}
			HandHold[] hs = { P.firing, P.support, P.butt };
			string[] names = { "Firing hand", "Support hand", "Butt" };
			uint GREEN = Rgba(110, 230, 140);
			for (int k = 0; k < 3; k++) {
				HandHold h = hs[k];
				if (!h.on) continue;
				double z = partZ(h.part), an = h.angle * DEG2RAD, half = k == 2 ? 60 : 42;
				Vector3 a = gunPt(new V2(h.at.x - Math.Cos(an) * half, h.at.y - Math.Sin(an) * half), z);
				Vector3 b = gunPt(new V2(h.at.x + Math.Cos(an) * half, h.at.y + Math.Sin(an) * half), z);
				lines?.Add(new PoseLine { a = a, b = b, rgba = Rgba(110, 230, 140, 160) });
				dot(gunPt(h.at, z), k * 2, GREEN, names[k], names[k] + ": drag it onto a part");
				dot(b, k * 2 + 1, GREEN, null, "Drag to turn it");
			}
			// the picked hand's fingertips and knuckles
			if (poseHand >= 0) {
				HandGeo g = sideLimb(bodyFrame(), viewHands(), poseHand == 0 ? 0 : 1).g;
				if (g.on)
					foreach (var b in g.bones) {
						if (b.digit >= 0 && b.seg < 2)
							o.Add(new PoseHandle { id = 40 + b.digit * 2 + b.seg, at = handPt(g.f, b.b), rgba = Rgba(150, 210, 255), finger = true, small = true,
							                       hotLabel = sprintf("%s, %s joint: drag to bend up to here (wheel bends it, Shift+wheel spreads)", digitName(b.digit), b.seg == 0 ? "middle" : "end") });
						if (b.digit >= 0 && b.seg == 2)
							o.Add(new PoseHandle { id = 20 + b.digit, at = handPt(g.f, b.b), rgba = b.digit == poseDigit ? Rgba(255, 205, 60) : Rgba(240, 196, 150), finger = true,
							                       hotLabel = sprintf(poseFingers || posePicked == 20 + b.digit ? "%s: drag it anywhere (Shift: curl; wheel: bend the tip)" : "%s: click to pick it, then drag", digitName(b.digit)) });
					}
			}
			Frame F = bodyFrame();
			{   // the elbows (drag one to swing it round), and hands off the gun (drag one to place it anywhere)
				ViewHands VH = viewHands();
				uint EL = Rgba(120, 190, 255);
				for (int k = 0; k < 2; k++) {
					HandHold h = k == 0 ? VH.P.firing : VH.P.support;
					Limb Lb = sideLimb(F, VH, k);
					dot(Lb.arm.e, 8 + k, EL, null, "Elbow: drag to swing it round");
					if (!h.on) dot(Lb.g.wrist, 10 + k, EL, k == 0 ? "Firing hand (off the gun)" : "Support hand (off the gun)", "Drag to place the hand anywhere");
				}
			}
			if (animEdit) {   // the gun itself at this moment of the animation: move it, aim it
				uint GC = Rgba(255, 140, 210);
				dot(gunMidWorld(), 12, GC, "Gun", "Gun: drag to move it");
				dot(muzzleWorld(), 13, GC, "Aim", "Aim: drag to point the gun (Shift: roll it)");
			}
			dot(bp(F, -90, 140, -32), 6, Rgba(232, 161, 58), "Drag to move the body");
			return o;
		}

		// ---------------------------------------------------------------- drags (rays in the drawing frame)
		BodyHold eyeStart = new BodyHold();
		Vector3 dragN, dragP0;
		readonly double[] dragStart = new double[6];
		// the body's drag: the eye follows the cursor in the plane facing the camera (set at the press), so seen from the
		// front or above it moves across the gun as well, putting the gun off to the shooter's side
		void bodyDragTo(Vector3 ro, Vector3 rd) {
			BodyHold h = editable();
			float den = Vector3DotProduct(rd, dragN);
			if (Math.Abs(den) < 1e-6f) return;
			float t = Vector3DotProduct(Vector3Subtract(dragP0, ro), dragN) / den;
			if (t < 0) return;
			Vector3 p = Vector3Add(ro, Vector3Scale(rd, t)), d = Vector3Subtract(p, dragP0);
			Vector3 g = Vector3Transform(d, MatrixRotateZ((float)(eyeStart.tilt * DEG2RAD)));  // back into the gun's frame
			h.eye.x = Math.Round(eyeStart.eye.x + g.x / U); h.eye.y = Math.Round(eyeStart.eye.y - g.y / U);
			h.eyeZ = Math.Round(eyeStart.eyeZ + g.z / U);
		}
		// a drag starts on handle `id` (the ray: where the mouse is, in the drawing frame)
		public void beginDrag(int id, Vector3 ro, Vector3 rd) {
			dragN = Vector3Negate(rd);
			if (id == 10 || id == 11) dragP0 = sideLimb(bodyFrame(), viewHands(), id - 10).g.wrist;
			if (id == 12) dragP0 = gunMidWorld();
			// the body: any way the view allows, across the gun too. (The original took the eye as the drag's start, so the
			// eye jumped to the mouse, 170 mm from its dot, on the first move; here it moves as far as the mouse does.)
			if (id == 6) { eyeStart = L.cl(editable()); dragP0 = bp(bodyFrame(), -90, 140, -32); }
			if (id == 12 || id == 13) { double[] g = new double[6]; viewGun(g); for (int q = 0; q < 6; q++) dragStart[q] = g[q]; }
		}
		// the wheel over a finger's dot bends that joint (Shift: spreads it)
		public bool wheelFinger(int id, float wheel, bool shift) {
			if (!fingerId(id, out int fd, out int fs) || playing) return false;
			HandHold h = editHand(poseHand == 0 ? 0 : 1);
			if (!h.digitsSet) { digitsOf(h, poseHand == 0 ? "firing" : "support", h.digits, design); h.digitsSet = true; }
			DigitPose d = h.digits[fd];
			float w = wheel * 5f;
			if (shift) d.spread += w; else d.bend[fs] += w;
			clampDigit(fd, d);
			poseDigit = fd;
			return true;
		}
		// Drag handle `id` to the mouse: the ray in the drawing frame, the mouse's move since the press (pixels) and this
		// frame (for Shift-curling a finger)
		public void dragTo(int id, Vector3 ro, Vector3 rd, float pressDx, float pressDy, float frameDy, bool shift) {
			if (playing) return;
			if (fingerId(id, out int fd, out int fs)) {
				int side = poseHand == 0 ? 1 : -1, digit = fd;
				HandHold h = editHand(poseHand == 0 ? 0 : 1);
				if (!h.digitsSet) { digitsOf(h, poseHand == 0 ? "firing" : "support", h.digits, design); h.digitsSet = true; }
				DigitPose d = h.digits[digit];
				if (shift) {   // Shift: just curl it, up opens, down closes
					double[] share = { 0.35, 0.4, 0.25 };
					if (fs < 2) d.bend[fs] += frameDy * 0.8;   // (a knuckle: only that joint)
					else for (int s = 0; s < 3; s++) d.bend[s] += frameDy * share[s] * 1.2;
					clampDigit(digit, d);
					return;
				}
				// the tip follows the mouse: along the mouse's line of sight, at the tip's present depth if it can reach that,
				// or else the nearest depth it can reach (so dragging over the palm brings the thumb onto the palm)
				HandGeo g = limbFor(bodyFrame(), h, side).g;
				if (!g.on) return;
				Vector3 o = handPt(g.f, new HV(0, 0, 0));
				Vector3 cx = Vector3Subtract(handPt(g.f, new HV(1, 0, 0)), o), cy = Vector3Subtract(handPt(g.f, new HV(0, 1, 0)), o), cz = Vector3Subtract(handPt(g.f, new HV(0, 0, 1)), o);
				Matrix Mi = MatrixInvert(FrameMatrix(o, cx, cy, cz));
				Vector3 rro = Vector3Transform(ro, Mi), rrd = Vector3Normalize(Vector3Subtract(Vector3Transform(Vector3Add(ro, rd), Mi), rro));
				HV tip = digitJoint(h.digits, digit, fs), root = new HV(0, 0, 0);
				double reachL = 0;
				foreach (var b in g.bones) if (b.digit == digit && b.seg <= fs) { if (b.seg == 0) root = b.a; reachL += Math.Sqrt((b.b.x - b.a.x) * (b.b.x - b.a.x) + (b.b.y - b.a.y) * (b.b.y - b.a.y) + (b.b.z - b.a.z) * (b.b.z - b.a.z)); }
				reachL *= 0.95;
				double along(HV p) => (p.x - rro.x) * rrd.x + (p.y - rro.y) * rrd.y + (p.z - rro.z) * rrd.z;
				double t = along(tip), tr = along(root);
				Vector3 c = Vector3Add(rro, Vector3Scale(rrd, (float)tr));
				double off2 = (c.x - root.x) * (c.x - root.x) + (c.y - root.y) * (c.y - root.y) + (c.z - root.z) * (c.z - root.z);
				if (off2 < reachL * reachL) { double hw = Math.Sqrt(reachL * reachL - off2); t = Math.Clamp(t, tr - hw, tr + hw); }
				else t = tr;
				if (t <= 0) return;
				Vector3 hp = Vector3Add(rro, Vector3Scale(rrd, (float)t));
				reachJoint(h.digits, digit, fs, new HV(hp.x, hp.y, hp.z));
				return;
			}
			if (id >= 8 && id <= 13) {
				bool onDragPlane(out Vector3 q) {
					q = default;
					float den = Vector3DotProduct(rd, dragN);
					if (Math.Abs(den) < 1e-6f) return false;
					float tt = Vector3DotProduct(Vector3Subtract(dragP0, ro), dragN) / den;
					if (tt < 0) return false;
					q = Vector3Add(ro, Vector3Scale(rd, tt));
					return true;
				}
				Frame F = bodyFrame();
				if (id == 8 || id == 9) {   // swing the elbow round the shoulder-wrist line
					int k = id - 8, side = k == 0 ? 1 : -1;
					HandHold h = editHand(k);
					Limb Lb = limbFor(F, h, side);
					Vector3 s = Lb.arm.s, w = Lb.arm.w, dir = Vector3Normalize(Vector3Subtract(w, s));
					Vector3 pole = elbowPoleOf(F, side > 0, h);
					Vector3 p0 = Vector3Normalize(Vector3Subtract(pole, Vector3Scale(dir, Vector3DotProduct(pole, dir))));
					Vector3 c = Vector3Lerp(s, w, 0.5f);
					float den = Vector3DotProduct(rd, dir);
					Vector3 q;
					if (Math.Abs(den) > 1e-4f) q = Vector3Add(ro, Vector3Scale(rd, Vector3DotProduct(Vector3Subtract(c, ro), dir) / den));
					else q = Vector3Add(ro, Vector3Scale(rd, Vector3Distance(ro, c)));
					Vector3 v = Vector3Subtract(q, c);
					v = Vector3Subtract(v, Vector3Scale(dir, Vector3DotProduct(v, dir)));
					if (Vector3Length(v) < 1e-5f) return;
					v = Vector3Normalize(v);
					double th = Math.Atan2(Vector3DotProduct(Vector3CrossProduct(p0, v), dir), Vector3DotProduct(p0, v)) * RAD2DEG;
					float sg = Vector3DotProduct(Vector3CrossProduct(dir, p0), F.u) >= 0 ? 1f : -1f;
					h.elbow = Math.Round(Math.IEEERemainder(th * sg, 360.0));
					return;
				}
				if (id == 10 || id == 11) {   // place the hand: off the gun, anywhere
					HandHold h = editHand(id - 10);
					if (!onDragPlane(out Vector3 q)) return;
					Vector3 d = Vector3Scale(Vector3Subtract(q, F.o), 1 / U);
					h.on = false; h.free = true;
					h.pos[0] = Math.Round(Vector3DotProduct(d, F.f)); h.pos[1] = Math.Round(Vector3DotProduct(d, F.u)); h.pos[2] = Math.Round(Vector3DotProduct(d, F.r));
					return;
				}
				AnimKey k2 = editKey();
				if (k2 == null) return;
				if (id == 12) {   // move the gun (its hands go with it)
					if (!onDragPlane(out Vector3 q)) return;
					Vector3 d = Vector3Scale(Vector3Subtract(q, dragP0), 1 / U);
					k2.gun[0] = Math.Round(dragStart[0] + d.x); k2.gun[1] = Math.Round(dragStart[1] + d.y); k2.gun[2] = Math.Round(dragStart[2] + d.z);
					return;
				}
				// aim it: across turns, up and down raises; Shift rolls
				if (shift) k2.gun[5] = Math.Round(dragStart[5] + pressDx * 0.4);
				else { k2.gun[4] = Math.Round(dragStart[4] + pressDx * 0.35); k2.gun[3] = Math.Round(dragStart[3] - pressDy * 0.35); }
				return;
			}
			if (id == 6) { bodyDragTo(ro, rd); return; }
			if (id < 0 || id > 5) return;
			// a hand or the butt: onto the plane at its part's depth, then into the gun's frame
			HandHold hh = editHand(id < 2 ? 0 : id < 4 ? 1 : 2);
			if (Math.Abs(rd.z) < 1e-6f) return;
			float zp = (float)partZ(hh.part) * U, t2 = (zp - ro.z) / rd.z;
			if (t2 < 0) return;
			Vector3 pp = Vector3Add(ro, Vector3Scale(rd, t2));
			Vector3 qq = Vector3Transform(pp, MatrixInvert(poseGunMatrix()));
			V2 mm = new V2(qq.x / U, -qq.y / U);
			if (id % 2 == 0) {  // move it, onto whichever part is there
				hh.at = mm;
				for (int i = design.bodies.Count - 1; i >= 0; i--)
					if (sim.inPoly(mm.x, mm.y, design.bodies[i].pts)) { hh.part = design.bodies[i].id; break; }
			} else {             // turn it
				double a = Math.Atan2(mm.y - hh.at.y, mm.x - hh.at.x) * RAD2DEG;
				hh.angle = Math.Round(a < 0 ? a + 360 : a);
			}
		}
	}

	// ---------------------------------------------------------------- the mannequin's meshes (drawing units)
	// Smooth tubes through rings (each a rounded-square section: a half-width across, a half-depth front to back), in
	// millimetres; `ylen` stretches the rings' heights (limbs give theirs as 0..1 of the length).
	public struct Ring { public float y, cx, a, b; public Ring(float y, float cx, float a, float b) { this.y = y; this.cx = cx; this.a = a; this.b = b; } }
	static void addTri(MeshData m, Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc) {
		m.v.Add(a.x); m.v.Add(a.y); m.v.Add(a.z); m.v.Add(b.x); m.v.Add(b.y); m.v.Add(b.z); m.v.Add(c.x); m.v.Add(c.y); m.v.Add(c.z);
		m.n.Add(na.x); m.n.Add(na.y); m.n.Add(na.z); m.n.Add(nb.x); m.n.Add(nb.y); m.n.Add(nb.z); m.n.Add(nc.x); m.n.Add(nc.y); m.n.Add(nc.z);
		for (int k = 0; k < 6; k++) m.uv.Add(0);
	}
	// one triangle wound so its face looks the way its normals do (place: mm -> drawing units)
	static void addTriOut(MeshData m, Matrix place, Vector3 a, Vector3 b, Vector3 c, Vector3 na, Vector3 nb, Vector3 nc) {
		Vector3 f = Vector3CrossProduct(Vector3Subtract(b, a), Vector3Subtract(c, a));
		if (Vector3DotProduct(f, Vector3Add(Vector3Add(na, nb), nc)) < 0) { (b, c) = (c, b); (nb, nc) = (nc, nb); }
		Vector3 N(Vector3 n) => Vector3Normalize(new Vector3(place.m0 * n.x + place.m4 * n.y + place.m8 * n.z, place.m1 * n.x + place.m5 * n.y + place.m9 * n.z, place.m2 * n.x + place.m6 * n.y + place.m10 * n.z));
		addTri(m, Vector3Transform(a, place), Vector3Transform(b, place), Vector3Transform(c, place), N(na), N(nb), N(nc));
	}
	public static void loftInto(MeshData m, Ring[] R, float p, int seg, bool caps, float ylen, Matrix place) {
		int n = R.Length;
		var P = new Vector3[n * seg];
		for (int i = 0; i < n; i++)
			for (int j = 0; j < seg; j++) {
				float th = 2 * PI * j / seg, c = MathF.Cos(th), s = MathF.Sin(th);
				float x = R[i].b * (c < 0 ? -1 : 1) * MathF.Pow(MathF.Abs(c), 2 / p), z = R[i].a * (s < 0 ? -1 : 1) * MathF.Pow(MathF.Abs(s), 2 / p);
				P[i * seg + j] = new Vector3(R[i].cx + x, R[i].y * ylen, z);
			}
		Vector3 at(int i, int j) => P[Math.Clamp(i, 0, n - 1) * seg + ((j % seg) + seg) % seg];
		Vector3 nrm(int i, int j) {
			Vector3 t1 = Vector3Subtract(at(i, j + 1), at(i, j - 1)), t2 = Vector3Subtract(at(i + 1, j), at(i - 1, j));
			Vector3 nn = Vector3Normalize(Vector3CrossProduct(t1, t2));
			Vector3 outv = Vector3Subtract(at(i, j), new Vector3(R[Math.Clamp(i, 0, n - 1)].cx, R[Math.Clamp(i, 0, n - 1)].y * ylen, 0));
			return Vector3DotProduct(nn, outv) < 0 ? Vector3Negate(nn) : nn;
		}
		for (int i = 0; i + 1 < n; i++)
			for (int j = 0; j < seg; j++) {
				Vector3 a = at(i, j), b = at(i, j + 1), c = at(i + 1, j + 1), d = at(i + 1, j);
				Vector3 na = nrm(i, j), nb = nrm(i, j + 1), nc = nrm(i + 1, j + 1), nd = nrm(i + 1, j);
				addTriOut(m, place, a, b, c, na, nb, nc); addTriOut(m, place, a, c, d, na, nc, nd);
			}
		for (int e = 0; e < (caps ? 2 : 0); e++) {   // flat caps at both ends
			int i = e != 0 ? n - 1 : 0;
			Vector3 cn = new Vector3(0, e != 0 ? 1f : -1f, 0), mid = new Vector3(R[i].cx, R[i].y * ylen, 0);
			for (int j = 0; j < seg; j++) addTriOut(m, place, mid, at(i, j), at(i, j + 1), cn, cn, cn);
		}
	}
	// an ellipsoid (radii in mm about c, mm) through `place`
	public static void ellipsoidInto(MeshData m, Vector3 c, float rx, float ry, float rz, Matrix place, int rings = 14, int seg = 24) {
		Vector3 P(int i, int j) {
			float th = PI * i / rings, ph = 2 * PI * j / seg;
			return new Vector3(c.x + rx * MathF.Sin(th) * MathF.Cos(ph), c.y + ry * MathF.Cos(th), c.z + rz * MathF.Sin(th) * MathF.Sin(ph));
		}
		Vector3 N(int i, int j) { Vector3 p = Vector3Subtract(P(i, j), c); return Vector3Normalize(new Vector3(p.x / (rx * rx), p.y / (ry * ry), p.z / (rz * rz))); }
		for (int i = 0; i < rings; i++)
			for (int j = 0; j < seg; j++) {
				if (i > 0) addTriOut(m, place, P(i, j), P(i + 1, j), P(i, j + 1), N(i, j), N(i + 1, j), N(i, j + 1));
				if (i + 1 < rings) addTriOut(m, place, P(i, j + 1), P(i + 1, j), P(i + 1, j + 1), N(i, j + 1), N(i + 1, j), N(i + 1, j + 1));
			}
	}
	// a cylinder (with flat ends) from a to b, radius r (mm), through `place`
	public static void cylinderInto(MeshData m, Vector3 a, Vector3 b, float r, Matrix place, int seg = 20) {
		Vector3 d = Vector3Subtract(b, a);
		float len = Vector3Length(d);
		if (len < 1e-5f) return;
		Vector3 y = Vector3Scale(d, 1 / len), rf = Math.Abs(y.y) < 0.9f ? new Vector3(0, 1, 0) : new Vector3(1, 0, 0);
		Vector3 x = Vector3Normalize(Vector3CrossProduct(rf, y)), z = Vector3CrossProduct(x, y);
		Vector3 rim(int j) { float t = 2 * PI * j / seg; return Vector3Add(Vector3Scale(x, MathF.Cos(t)), Vector3Scale(z, MathF.Sin(t))); }
		for (int j = 0; j < seg; j++) {
			Vector3 n0 = rim(j), n1 = rim(j + 1);
			Vector3 a0 = Vector3Add(a, Vector3Scale(n0, r)), a1 = Vector3Add(a, Vector3Scale(n1, r)), b0 = Vector3Add(b, Vector3Scale(n0, r)), b1 = Vector3Add(b, Vector3Scale(n1, r));
			addTriOut(m, place, a0, a1, b1, n0, n1, n1); addTriOut(m, place, a0, b1, b0, n0, n1, n0);
			Vector3 ny = Vector3Negate(y);
			addTriOut(m, place, a, a1, a0, ny, ny, ny); addTriOut(m, place, b, b0, b1, y, y, y);
		}
	}
	public static void capsuleInto(MeshData m, Vector3 a, Vector3 b, float r, Matrix place) {
		cylinderInto(m, a, b, r, place);
		ellipsoidInto(m, a, r, r, r, place, 8, 16);
		ellipsoidInto(m, b, r, r, r, place, 8, 16);
	}
	public static MeshData sphereMesh(float r, float cx, float cy, float cz) {
		var m = new MeshData();
		ellipsoidInto(m, new Vector3(cx, cy, cz), r, r, r, MatrixIdentity());
		return m;
	}
	// The mannequin's body, in its body frame (forward, up, right of the aiming eye) in drawing units: 0 the torso (made
	// about its own middle: the host places it 32 mm left of the eye), 1 the head's skin (head, nose), 2 the other eye,
	// 3 the ear defenders' cups and band, 4 their rings
	public static MeshData mannequinMesh(int which) {
		var m = new MeshData();
		Matrix S = new Matrix { m0 = U, m5 = U, m10 = U, m15 = 1 };   // mm -> drawing units
		switch (which) {
			case 0:   // the torso, from the base of the neck down to the hips (body frame: x forward, y up)
				loftInto(m, new[] { new Ring(-150, -105, 58, 52), new Ring(-182, -118, 118, 74), new Ring(-212, -128, 165, 98), new Ring(-250, -132, 178, 116), new Ring(-330, -128, 168, 121),
				                    new Ring(-420, -134, 150, 108), new Ring(-500, -141, 137, 98), new Ring(-575, -147, 148, 103), new Ring(-645, -150, 152, 100), new Ring(-672, -150, 140, 88) }, 2.6f, 36, true, 1, S);
				break;
			case 1:
				ellipsoidInto(m, new Vector3(-90, 4, -32), 88, 110, 76, S, 20, 32);
				capsuleInto(m, new Vector3(-9, -24, -32), new Vector3(9, -44, -32), 10, S);   // the nose
				break;
			case 2: ellipsoidInto(m, new Vector3(-5, 0, -64), 6, 6, 6, S, 8, 12); break;   // the other eye
			case 3:
			case 4:
				for (int s = 0; s < 2; s++) {
					float r = s != 0 ? 46f : -110f, outv = s != 0 ? 22f : -22f;
					if (which == 3) cylinderInto(m, new Vector3(-98, -8, r), new Vector3(-98, -8, r + outv), 44, S, 28);
					else cylinderInto(m, new Vector3(-98, -8, r + outv * 0.4f), new Vector3(-98, -8, r + outv * 1.05f), 38, S, 28);
				}
				if (which == 3)
					for (int k = 0; k < 8; k++) {   // the headband, over the top of the head
						float a0 = PI * k / 8, a1 = PI * (k + 1) / 8;
						capsuleInto(m, new Vector3(-98, 6 + 120 * MathF.Sin(a0), -32 + 98 * MathF.Cos(a0)), new Vector3(-98, 6 + 120 * MathF.Sin(a1), -32 + 98 * MathF.Cos(a1)), 8, S);
					}
				break;
		}
		return m;
	}
	// a limb's shape along +y from 0 to its length (mm; drawing units out): 0 the upper arm, 1 its sleeve, 2 the forearm,
	// 3 the neck (made at its own length)
	public static MeshData limbMesh(int which, float lenMM = 0) {
		var m = new MeshData();
		Matrix S = new Matrix { m0 = U, m5 = U, m10 = U, m15 = 1 };
		switch (which) {
			case 0: loftInto(m, new[] { new Ring(0, 0, 50, 50), new Ring(0.15f, 0, 52, 52), new Ring(0.4f, 0, 46, 46), new Ring(0.7f, 0, 40, 40), new Ring(1, 0, 35, 35), new Ring(1.07f, 0, 30, 30), new Ring(1.11f, 0, 18, 18) }, 2, 28, true, lenMM, S); break;
			case 1: loftInto(m, new[] { new Ring(-0.02f, 0, 58, 58), new Ring(0.3f, 0, 55, 55), new Ring(0.55f, 0, 51, 51) }, 2, 28, true, lenMM, S); break;
			case 2: loftInto(m, new[] { new Ring(-0.11f, 0, 18, 18), new Ring(-0.07f, 0, 30, 30), new Ring(0, 0, 35, 35), new Ring(0.2f, 0, 40, 40), new Ring(0.5f, 0, 35, 35), new Ring(0.85f, 0, 28, 28), new Ring(1, 0, 25, 25) }, 2, 28, true, lenMM, S); break;
			case 3: {
				float len = MathF.Sqrt(26 * 26 + 120 * 120);   // (from the head to the chest as it stands)
				loftInto(m, new[] { new Ring(0, 0, 50, 46), new Ring(0.6f, 0, 52, 48), new Ring(1, 0, 60, 54) }, 2, 28, true, len, S);
				break;
			}
		}
		return m;
	}
	// The hand's skin (core hand.cpp's surface) as triangles in hand space, drawing units; mirrored: across the knuckles
	// (z), wound back the right way
	public static MeshData handSkinMesh(DigitPose[] dg, HV armDir, bool mirrored) {
		HandSurface s = handSurface(dg, 2.5, armDir);
		var m = new MeshData();
		float zs = mirrored ? -1 : 1;
		Vector3 P(uint i) => new Vector3(s.v[(int)i * 3] * U, s.v[(int)i * 3 + 1] * U, s.v[(int)i * 3 + 2] * U * zs);
		Vector3 N(uint i) => new Vector3(s.n[(int)i * 3], s.n[(int)i * 3 + 1], s.n[(int)i * 3 + 2] * zs);
		for (int t = 0; t + 2 < s.idx.Count; t += 3) {
			uint a = s.idx[t], b = s.idx[t + 1], c = s.idx[t + 2];
			if (mirrored) (b, c) = (c, b);
			addTri(m, P(a), P(b), P(c), N(a), N(b), N(c));
		}
		return m;
	}
}

file static class L {
	public static T cl<T>(T x) where T : class, ICloneable<T> => x?.Clone();
}
