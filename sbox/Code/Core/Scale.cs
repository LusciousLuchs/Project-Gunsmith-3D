// Gunsmith3D - scaling parts (see scale.hpp).
// (scale.cpp)
namespace PolyGun;

public static partial class G {
	public static void scaleParts(Design D, List<int> parts, V2 c, double sx, double sy, double sz, List<int> corners = null) {
		void sc(ref V2 p) { p = new V2(c.x + (p.x - c.x) * sx, c.y + (p.y - c.y) * sy); }
		if (corners != null && corners.Count > 0 && parts.Count == 1) {   // just these corners of one part
			BodyDef d = D.bodies[parts[0]];
			fixShape(d);
			freezeMagazine(d, D.breech.cart);   // (a fitted magazine keeps the shape you give it)
			foreach (int v in corners) if (v >= 0 && v < d.pts.Count) { var p = d.pts[v]; sc(ref p); d.pts[v] = p; }
			for (int i = 0; i < d.pts.Count; i++) { var p = d.pts[i]; p.x = round(p.x * 100) / 100; p.y = round(p.y * 100) / 100; d.pts[i] = p; }
			return;
		}
		double area = Math.Abs(sx * sy), lin = Math.Sqrt(area);
		double z0 = 1e9, z1 = -1e9;   // the piece's middle in depth: parts beside each other spread apart with the thickness
		foreach (int i in parts) { z0 = min(z0, D.bodies[i].z - D.bodies[i].thick / 2); z1 = max(z1, D.bodies[i].z + D.bodies[i].thick / 2); }
		double zc = (z0 + z1) / 2;
		foreach (int i in parts) {
			BodyDef d = D.bodies[i];
			fixShape(d);
			freezeMagazine(d, D.breech.cart);   // a fitted magazine keeps the shape you give it, and its rounds scale with it
			double zWas = d.z;
			d.z = zc + (d.z - zc) * sz;
			int n = d.pts.Count;
			// each edge's bow scales with how far the shape stretches across that edge
			for (int k = 0; k < n; k++) {
				V2 a = d.pts[k], b = d.pts[(k + 1) % n];
				double ex = b.x - a.x, ey = b.y - a.y, l = hypot(ex, ey);
				if (l > 1e-9) d.bulge[k] *= hypot(-ey / l * sx, ex / l * sy);
			}
			if (d.hollow.on && n >= 3) {   // (0.10.17) the walls scale with it: each edge's by how much the part stretches across it
				var H = d.hollow;
				double ax = Math.Abs(sx), ay = Math.Abs(sy);
				bool even = Math.Abs(ax - ay) < 1e-9;
				var e = listOf(n, -1.0);
				for (int k = 0; k < n; k++) {
					double wk = k < H.edges.Count ? H.edges[k] : -1;
					if (wk == 0) { e[k] = 0; continue; }   // (open stays open)
					V2 a = d.pts[k], b = d.pts[(k + 1) % n];
					double ex = b.x - a.x, ey = b.y - a.y, l = hypot(ex, ey);
					double f = l > 1e-9 && ax > 1e-9 && ay > 1e-9 ? 1 / hypot(-ey / l / ax, ex / l / ay) : Math.Sqrt(ax * ay);
					e[k] = even && wk < 0 ? -1 : (wk < 0 ? H.wall : wk) * f;
				}
				H.wall *= even ? ax : Math.Sqrt(ax * ay);
				if (!even || e.Any(v => v >= 0)) H.edges = e;
				if (H.sides > 0) H.sides *= Math.Abs(sz);
			}
			for (int k = 0; k < d.pts.Count; k++) { var p = d.pts[k]; sc(ref p); p.x = round(p.x * 100) / 100; p.y = round(p.y * 100) / 100; d.pts[k] = p; }
			for (int k = 0; k < d.rad.Count; k++) d.rad[k] *= min(Math.Abs(sx), Math.Abs(sy));
			for (int k = 0; k < d.depthOff.Count; k++) d.depthOff[k] = new V2(d.depthOff[k].x * sx, d.depthOff[k].y * sy);
			for (int k = 0; k < d.depthZn.Count; k++) d.depthZn[k] *= sz;
			for (int k = 0; k < d.depthZf.Count; k++) d.depthZf[k] *= sz;
			if (d.depthRef.Count > 0) d.depthRef = copyList(d.pts);
			for (int k = 0; k < d.roundPath.Count; k++) { var p = d.roundPath[k]; sc(ref p); d.roundPath[k] = p; }
			if (!d.round) d.thick = max(0.2, d.thick * sz);
			if (meshShaped(d)) {   // a free 3D mesh: every corner scaled the same way
				for (int k = 0; k < d.mesh.v.Count; k++) {
					var v = d.mesh.v[k];
					V2 q = new V2(v.x, v.y); sc(ref q); v.x = q.x; v.y = q.y; v.z = zc + (v.z - zc) * sz;
					d.mesh.v[k] = v;
				}
				if (sx * sy * sz < 0) foreach (var f in d.mesh.f) f.Reverse();
				d.meshRef = copyList(d.pts); d.meshRefZ = d.z; d.meshRefThick = d.thick;
			}
			for (int k = 0; k < d.mounts.Count; k++) { var mt = d.mounts[k]; sc(ref mt.at); mt.atZ *= sz; d.mounts[k] = mt; }
			if (d.rail.on) { sc(ref d.rail.a); sc(ref d.rail.b); }
			for (int k = 0; k < d.carves.Count; k++) {
				var cv = d.carves[k];
				sc(ref cv.at);
				cv.atZ *= sz;
				double L = Math.Sqrt(cv.dx * cv.dx + cv.dy * cv.dy + cv.dz * cv.dz);
				if (L < 1e-9) { d.carves[k] = cv; continue; }
				double ux = cv.dx / L, uy = cv.dy / L, uz = cv.dz / L;
				double along = Math.Sqrt(ux * ux * sx * sx + uy * uy * sy * sy + uz * uz * sz * sz);   // how much the cut's direction stretches
				if (cv.depth > 0) cv.depth *= along;
				if (Math.Abs(uz) > 0.7) { cv.w *= Math.Abs(sx); cv.h *= Math.Abs(sy); }          // cut from the side: its shape lies in the side view
				else { double across = Math.Abs(ux) > Math.Abs(uy) ? sy : sx; cv.w *= Math.Sqrt(Math.Abs(across * sz)); cv.h *= Math.Sqrt(Math.Abs(across * sz)); }
				d.carves[k] = cv;
			}
			foreach (var m in d.marks) {   // engravings stay on the surface
				for (int k = 0; k < m.pts.Count; k++) {
					var p = m.pts[k];
					V2 q = new V2(p.x, p.y); sc(ref q); p.x = q.x; p.y = q.y; p.z = d.z + (p.z - zWas) * sz;
					m.pts[k] = p;
				}
				for (int k = 0; k < m.n.Count; k++) {
					var nn = m.n[k];
					double x = nn.x / sx, y = nn.y / sy, z = nn.z / sz, l = Math.Sqrt(x * x + y * y + z * z);
					if (l > 1e-12) m.n[k] = new P3d(x / l, y / l, z / l);
				}
				m.size *= lin;
			}
			if (d.marks.Count > 0) { d.markRef = copyList(d.pts); d.markRefZ = d.z; d.markRefThick = d.thick; }
			if (d.ctrl != "none") sc(ref d.ctrlPt);
			if (d.round && d.roundAxis == 3) {   // a turned axis stretched with the part
				double t = d.roundAxisDeg * 3.14159265358979 / 180;
				d.roundAxisDeg = Math.Atan2(Math.Sin(t) * sy, Math.Cos(t) * sx) * 180 / 3.14159265358979;
			}
			if (d.mass > 0) d.mass *= area * (d.round ? lin : sz);   // a weight you set grows with the part
			// what's attached at points on it
			string id = d.id;
			foreach (var j in D.joints) {
				if ((j.type == "pin" || j.type == "weld") && j.a == id) sc(ref j.p);
				if (j.type == "track") { if (j.a == id) sc(ref j.p); if (j.b == id) for (int k = 0; k < j.path.Count; k++) { var q = j.path[k]; sc(ref q); j.path[k] = q; } }
				if (j.type == "magwell" && j.a == id) { sc(ref j.p); for (int k = 0; k < j.path.Count; k++) { var q = j.path[k]; sc(ref q); j.path[k] = q; } }
				if (j.type == "spring") { if (j.a == id) sc(ref j.pa); if (j.b == id) sc(ref j.pb); }
			}
			var br = D.breech;
			if (br.on) {
				if (br.breech == id && br.hasFace) sc(ref br.face);
				if (br.chamber == id && br.hasMuzzle) sc(ref br.muzzle);
				foreach (var cm in br.more) { if ((empty(cm.breech) ? br.breech : cm.breech) == id) sc(ref cm.face); if (cm.chamber == id && cm.hasMuzzle) sc(ref cm.muzzle); }
				if (br.striker == id && br.ignition == "striker") sc(ref br.strikerTip);
			}
			foreach (HandHold h in new[] { D.pose.firing, D.pose.support, D.pose.butt }) if (h.on && h.part == id) sc(ref h.at);
		}
		// pins and welds shared by two scaled parts move only once (above, with their first part): nothing more to do
	}
}
