// Gunsmith3D - engravings on parts (see MarkDef): following their part, and text spelt out in single strokes, the way
// an engraving pen writes.
// (marks.cpp)
using System.Globalization;
using System.Text;

namespace PolyGun;

public static partial class G {
	public static List<List<V2>> strokeText(string text, double height) => strokeText(text, height, out _);
	public static List<List<V2>> strokeText(string text, double height, out double width) {
		var @out = new List<List<V2>>();
		byte[] tx = Encoding.UTF8.GetBytes(text ?? "");   // (std::string: its bytes, as C++ counts and walks them)
		double s = height / 6, n = (double)tx.Length, w = n > 0 ? (n * L.ADVANCE - (L.ADVANCE - 4)) * s : 0;
		width = w;
		for (int i = 0; i < tx.Length; i++) {
			string g = L.glyphOf((char)tx[i]);
			if (g == null) continue;   // a space, or a sign the lettering doesn't have
			double ox = i * L.ADVANCE * s - w / 2, oy = -height / 2;
			var line = new List<V2>();
			int p = 0;
			while (p < g.Length) {
				if (g[p] == '|') { if (line.Count > 1) @out.Add(line); line = new List<V2>(); p++; continue; }
				if (g[p] == ' ') { p++; continue; }
				double x = L.strtod(g, p, out int e);
				if (e == p || e >= g.Length || g[e] != ',') break;
				double y = L.strtod(g, e + 1, out e);
				line.Add(new V2(ox + x * s, oy + y * s));
				p = e;
			}
			if (line.Count > 1) @out.Add(line);
		}
		return @out;
	}

	public static P3d textRightFor(P3d n, double turnDeg) {
		P3d nm = L.unit(L.M(n)), up = new P3d(0, 1, 0);
		if (Math.Abs(L.dot(nm, up)) > 0.9) up = new P3d(0, 0, -1);   // a top or bottom face: read it along the gun
		P3d r = L.unit(L.cross(up, nm));
		double a = turnDeg * 3.14159265358979323846 / 180;   // turned about the surface's direction
		r = L.add(L.add(L.mul(r, Math.Cos(a)), L.mul(L.cross(nm, r), Math.Sin(a))), L.mul(nm, L.dot(nm, r) * (1 - Math.Cos(a))));
		return L.M(r);
	}

	public static List<List<MarkPt>> markLines(MarkDef m) {
		var @out = new List<List<MarkPt>>();
		if (m.pts.Count == 0) return @out;
		if (empty(m.text)) {
			var line = new List<MarkPt>();
			for (int k = 0; k < m.pts.Count; k++) line.Add(new MarkPt(m.pts[k], k < m.n.Count ? m.n[k] : new P3d(0, 0, 1)));
			@out.Add(line);
			return @out;
		}
		P3d n = m.n.Count == 0 ? new P3d(0, 0, 1) : m.n[0];
		P3d nm = L.unit(L.M(n)), r = L.unit(L.M(m.right));
		r = L.unit(L.add(r, L.mul(nm, -L.dot(r, nm))));   // (kept flat on the surface)
		P3d up = L.cross(nm, r), o = L.M(m.pts[0]);
		foreach (var l in strokeText(m.text, m.size)) {
			var line = new List<MarkPt>();
			foreach (var q in l) line.Add(new MarkPt(L.M(L.add(o, L.add(L.mul(r, q.x), L.mul(up, q.y)))), n));
			@out.Add(line);
		}
		return @out;
	}

	public static void followMarks(BodyDef b) {
		if (b.marks.Count == 0) { b.markRef = copyList(b.pts); b.markRefZ = b.z; b.markRefThick = b.thick; return; }
		var A = b.markRef;
		var B = b.pts;
		bool movedFlat = A.Count != B.Count;
		if (!movedFlat) for (int i = 0; i < A.Count && !movedFlat; i++) movedFlat = A[i].x != B[i].x || A[i].y != B[i].y;
		if (movedFlat && A.Count == B.Count && A.Count >= 2) {
			// moved, turned, flipped or mirrored as a whole? The best fitting turn (with or without a flip) and shift
			V2 ca = new V2(0, 0), cb = new V2(0, 0);
			for (int i = 0; i < A.Count; i++) { ca.x += A[i].x; ca.y += A[i].y; cb.x += B[i].x; cb.y += B[i].y; }
			ca.x /= A.Count; ca.y /= A.Count; cb.x /= B.Count; cb.y /= B.Count;
			double best = 1e30, bc = 1, bs = 0; int bflip = 1;
			foreach (int flip in new[] { 1, -1 }) {   // flip: mirror x before turning
				double sxx = 0, sxy = 0;
				for (int i = 0; i < A.Count; i++) {
					double ax = (A[i].x - ca.x) * flip, ay = A[i].y - ca.y, bx = B[i].x - cb.x, by = B[i].y - cb.y;
					sxx += ax * bx + ay * by; sxy += ax * by - ay * bx;
				}
				double th = Math.Atan2(sxy, sxx), c = Math.Cos(th), s = Math.Sin(th), worst = 0;
				for (int i = 0; i < A.Count; i++) {
					double ax = (A[i].x - ca.x) * flip, ay = A[i].y - ca.y;
					worst = L.fmax(worst, hypot(c * ax - s * ay + cb.x - B[i].x, s * ax + c * ay + cb.y - B[i].y));
				}
				if (worst < best) { best = worst; bc = c; bs = s; bflip = flip; }
			}
			if (best < 0.01) {   // a whole-part move: the marks go with it (reshaping leaves them where they are)
				void pt(ref P3d p) { double ax = (p.x - ca.x) * bflip, ay = p.y - ca.y; p.x = bc * ax - bs * ay + cb.x; p.y = bs * ax + bc * ay + cb.y; }
				void dir(ref P3d v) { double ax = v.x * bflip, ay = v.y; v.x = bc * ax - bs * ay; v.y = bs * ax + bc * ay; }
				foreach (var m in b.marks) {
					for (int k = 0; k < m.pts.Count; k++) { var p = m.pts[k]; pt(ref p); m.pts[k] = p; }
					for (int k = 0; k < m.n.Count; k++) { var n = m.n[k]; dir(ref n); m.n[k] = n; }
					dir(ref m.right);
				}
			}
		}
		if (b.z != b.markRefZ || b.thick != b.markRefThick) {   // moved in depth, or made thicker: marks on a face stay on it
			double nearOld = b.markRefZ + b.markRefThick / 2, farOld = b.markRefZ - b.markRefThick / 2;
			double nearNew = b.z + b.thick / 2, farNew = b.z - b.thick / 2;
			foreach (var m in b.marks)
				for (int k = 0; k < m.pts.Count; k++) {
					var p = m.pts[k];
					if (Math.Abs(p.z - nearOld) < 0.05) p.z += nearNew - nearOld;
					else if (Math.Abs(p.z - farOld) < 0.05) p.z += farNew - farOld;
					else p.z += b.z - b.markRefZ;
					m.pts[k] = p;
				}
		}
		b.markRef = copyList(b.pts); b.markRefZ = b.z; b.markRefThick = b.thick;
	}

	public static bool trackDirection(Design d, string partId, ref double deg) {
		foreach (var j in d.joints) {
			if (j.type != "track" || j.a != partId || j.path.Count < 2) continue;
			// the end of the slot farther from where the part's point sits is the way it can go
			V2 a = j.path[0]; V2 b = back(j.path);
			double da = hypot(a.x - j.p.x, a.y - j.p.y), db = hypot(b.x - j.p.x, b.y - j.p.y);
			V2 to = db >= da ? b : a;
			double dx = to.x - j.p.x, dy = to.y - j.p.y;
			if (hypot(dx, dy) < 1e-6) { dx = b.x - a.x; dy = b.y - a.y; }
			if (hypot(dx, dy) < 1e-6) continue;
			deg = Math.Atan2(dy, dx) * 180 / 3.14159265358979323846;
			if (deg < 0) deg += 360;
			deg = round(deg);
			return true;
		}
		return false;
	}
}

file static class L {
	public static P3d M(P3d v) => new P3d(v.x, -v.y, v.z);   // design axes (y down) <-> a right-handed frame (y up): the same flip both ways
	public static P3d add(P3d a, P3d b) => new P3d(a.x + b.x, a.y + b.y, a.z + b.z);
	public static P3d mul(P3d a, double s) => new P3d(a.x * s, a.y * s, a.z * s);
	public static double dot(P3d a, P3d b) => a.x * b.x + a.y * b.y + a.z * b.z;
	public static P3d cross(P3d a, P3d b) => new P3d(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
	public static P3d unit(P3d a) { double l = Math.Sqrt(dot(a, a)); return l > 1e-12 ? mul(a, 1 / l) : new P3d(1, 0, 0); }
	// std::fmax (a NaN loses)
	public static double fmax(double a, double b) => double.IsNaN(a) ? b : double.IsNaN(b) ? a : a < b ? b : a;

	// The lettering: each character on a grid 4 wide and 6 tall (baseline 0), as strokes "x,y x,y ...|x,y ...".
	public static readonly (char c, string s)[] GLYPHS = {
		('A', "0,0 2,6 4,0|0.8,2.4 3.2,2.4"),
		('B', "0,0 0,6 3,6 4,5 4,4 3,3 0,3|3,3 4,2 4,1 3,0 0,0"),
		('C', "4,5 3,6 1,6 0,5 0,1 1,0 3,0 4,1"),
		('D', "0,0 0,6 2.5,6 4,4.5 4,1.5 2.5,0 0,0"),
		('E', "4,6 0,6 0,0 4,0|0,3 3,3"),
		('F', "4,6 0,6 0,0|0,3 3,3"),
		('G', "4,5 3,6 1,6 0,5 0,1 1,0 3,0 4,1 4,3 2,3"),
		('H', "0,0 0,6|4,0 4,6|0,3 4,3"),
		('I', "1,6 3,6|2,6 2,0|1,0 3,0"),
		('J', "4,6 4,1 3,0 1,0 0,1"),
		('K', "0,0 0,6|4,6 0,2|1.3,3.3 4,0"),
		('L', "0,6 0,0 4,0"),
		('M', "0,0 0,6 2,3 4,6 4,0"),
		('N', "0,0 0,6 4,0 4,6"),
		('O', "1,0 0,1 0,5 1,6 3,6 4,5 4,1 3,0 1,0"),
		('P', "0,0 0,6 3,6 4,5 4,4 3,3 0,3"),
		('Q', "1,0 0,1 0,5 1,6 3,6 4,5 4,1 3,0 1,0|2.5,1.5 4,0"),
		('R', "0,0 0,6 3,6 4,5 4,4 3,3 0,3|2,3 4,0"),
		('S', "4,5 3,6 1,6 0,5 0,4 1,3 3,3 4,2 4,1 3,0 1,0 0,1"),
		('T', "0,6 4,6|2,6 2,0"),
		('U', "0,6 0,1 1,0 3,0 4,1 4,6"),
		('V', "0,6 2,0 4,6"),
		('W', "0,6 1,0 2,4 3,0 4,6"),
		('X', "0,0 4,6|0,6 4,0"),
		('Y', "0,6 2,3 4,6|2,3 2,0"),
		('Z', "0,6 4,6 0,0 4,0"),
		('0', "1,0 0,1 0,5 1,6 3,6 4,5 4,1 3,0 1,0"),
		('1', "1,5 2,6 2,0|1,0 3,0"),
		('2', "0,5 1,6 3,6 4,5 4,4 0,0 4,0"),
		('3', "0,5 1,6 3,6 4,5 4,4 3,3 1.5,3|3,3 4,2 4,1 3,0 1,0 0,1"),
		('4', "3,0 3,6 0,2 4,2"),
		('5', "4,6 0,6 0,3.5 3,3.5 4,2.5 4,1 3,0 1,0 0,1"),
		('6', "4,5 3,6 1,6 0,5 0,1 1,0 3,0 4,1 4,2 3,3 0,3"),
		('7', "0,6 4,6 1.5,0"),
		('8', "1,3 0,4 0,5 1,6 3,6 4,5 4,4 3,3 1,3 0,2 0,1 1,0 3,0 4,1 4,2 3,3"),
		('9', "0,1 1,0 3,0 4,1 4,5 3,6 1,6 0,5 0,4 1,3 4,3"),
		('.', "2,0 2,0.35"),
		(',', "2,0.4 2,0 1.4,-1"),
		('-', "1,3 3,3"),
		('/', "0,0 4,6"),
		(':', "2,1 2,1.35|2,4 2,4.35"),
		('(', "3,6 2,5 1.5,3 2,1 3,0"),
		(')', "1,6 2,5 2.5,3 2,1 1,0"),
		('#', "1,0 1.6,6|2.4,0 3,6|0,2 4,2|0,4 4,4"),
		('\'', "2,6 2,4.5"),
		('"', "1.3,6 1.3,4.5|2.7,6 2.7,4.5"),
		('!', "2,6 2,1.6|2,0 2,0.35"),
		('?', "0,5 1,6 3,6 4,5 4,4 2,2.6 2,1.6|2,0 2,0.35"),
		('&', "4,0 1,4.5 1,5.5 1.6,6 2.6,6 3,5.4 2.6,4.4 0,2 0,1 1,0 2.5,0 4,2"),
		('+', "2,1 2,5|0,3 4,3"),
		('=', "0,2 4,2|0,4 4,4"),
		('%', "0,0 4,6|0.5,5.5 1,5.5 1,5 0.5,5 0.5,5.5|3,1 3.5,1 3.5,0.5 3,0.5 3,1"),
		('*', "2,1.5 2,4.5|0.7,2.2 3.3,3.8|0.7,3.8 3.3,2.2"),
		('_', "0,-0.6 4,-0.6"),
		('<', "4,5 0,3 4,1"),
		('>', "0,5 4,3 0,1"),
		('@', "3,2 2,1.5 1.5,2.5 2,3.5 3,3.5 3,2 3.8,2 4,3 3.6,5 2.4,5.8 1,5.4 0,4 0,2 1,0.4 2.6,0 3.6,0.4"),
	};
	public const double ADVANCE = 5.5;   // each character's room (grid units): monospaced, like stamped serial numbers

	public static string glyphOf(char c) {
		if (c >= 'a' && c <= 'z') c = (char)(c - 'a' + 'A');   // small letters are written as capitals
		foreach (var g in GLYPHS) if (g.c == c) return g.s;
		return null;
	}

	// std::strtod on s from pos (end: just past the number, or pos when there's none). Decimal numbers only: all the
	// lettering uses.
	public static double strtod(string s, int pos, out int end) {
		int i = pos;
		while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r' || s[i] == '\f' || s[i] == '\v')) i++;
		int st = i;
		if (i < s.Length && (s[i] == '+' || s[i] == '-')) i++;
		int digits = 0;
		while (i < s.Length && s[i] >= '0' && s[i] <= '9') { i++; digits++; }
		if (i < s.Length && s[i] == '.') { i++; while (i < s.Length && s[i] >= '0' && s[i] <= '9') { i++; digits++; } }
		if (digits == 0) { end = pos; return 0; }
		if (i < s.Length && (s[i] == 'e' || s[i] == 'E')) {
			int j = i + 1;
			if (j < s.Length && (s[j] == '+' || s[j] == '-')) j++;
			if (j < s.Length && s[j] >= '0' && s[j] <= '9') { while (j < s.Length && s[j] >= '0' && s[j] <= '9') j++; i = j; }
		}
		end = i;
		return double.Parse(s.Substring(st, i - st), NumberStyles.Float, CultureInfo.InvariantCulture);
	}
}
