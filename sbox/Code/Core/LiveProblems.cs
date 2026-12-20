// "Why is it unstable?" from the running physics (0.10.17, Alpha 10): the gun is run untouched for a moment, as the
// test bench would run it (nothing fired, nobody holding it), and what the parts actually do is read back in plain
// words: parts that shake (pushed back and forth between two things), parts that drift or fall away on their own,
// pins and tracks pulled apart (joints fighting each other), parts stuck inside other parts, and anything the
// physics had to put back. mechanismProblems (design.cpp) reads the drawing; this reads the motion.
// (translated from liveproblems.cpp)
namespace PolyGun;

public static partial class G {
	public static List<MechProblem> liveProblems(Design d, double seconds = 0.6) {
		var @out = new List<MechProblem>();
		if (d.energy.on) return @out;   // (energy weapons hold every part fixed)
		var S = sim.build(d);
		if (S == null) return @out;
		sim.Sim s = S;
		const double frame = 1.0 / 240;
		int frames = max(8, (int)lround(seconds / frame));
		// (std::map<const sim::Body*, Track> in C++: kept in pointer order, which is the bodies' order in s.bodies; read
		// back below in that order)
		var tr = new Dictionary<sim.Body, L.Track>();
		L.Track trOf(sim.Body b) { if (!tr.TryGetValue(b, out var t)) { t = new L.Track(); tr[b] = t; } return t; }   // tr[b]
		var jointErr = listOf(s.joints.Count, 0.0);
		List<sim.Body> roots() {
			var r = new List<sim.Body>();
			foreach (var b in s.bodies) if (!b.@fixed && b.root == null && !b.gone && !b.isRound && !b.staged && !(b.isMag && b.loose) && b.d != null) r.Add(b);
			return r;
		}
		// overlaps as drawn, before anything moves (a part drawn deep inside another is thrown out on the first step)
		var drawnDeep = listOf(s.pairs.Count, 0.0);
		for (int k = 0; k < s.pairs.Count; k++) {
			sim.Body a = s.pairs[k].first; sim.Body b = s.pairs[k].second;
			if (a.isRound || b.isRound || a.isMag || b.isMag) continue;
			drawnDeep[k] = max(L.sunkIn(a, b), L.sunkIn(b, a));
		}
		foreach (var b in roots()) { var t = trOf(b); t.x0 = b.x; t.y0 = b.y; t.a0 = b.a; t.pvx = b.vx; t.pvy = b.vy; t.seen = true; }
		var notices = new List<string>();
		var pairDeep = new List<double>(); var pairHits = new List<int>(); int looks = 0;
		double[] px = new double[512];
		for (int f = 0; f < frames; f++) {
			int n = 0;
			var rs = roots();
			foreach (var b in rs) { if (n < 510) { px[n++] = b.x; px[n++] = b.y; } }
			sim.run(s, frame);
			n = 0;
			foreach (var b in rs) {
				var t = trOf(b);
				if (!t.seen) { t.x0 = b.x; t.y0 = b.y; t.a0 = b.a; t.seen = true; }
				double ox = n < 510 ? px[n] : b.x, oy = n < 510 ? px[n + 1] : b.y; n += 2;
				t.path += hypot(b.x - ox, b.y - oy);
				double v = hypot(b.vx, b.vy);
				t.vmax = max(t.vmax, v);
				t.vEnd = v;
				if (v > 0.02 && hypot(t.pvx, t.pvy) > 0.02 && b.vx * t.pvx + b.vy * t.pvy < 0) t.flips++;
				t.pvx = b.vx; t.pvy = b.vy;
			}
			if (f >= frames / 2)   // (the first half lets a part drawn a little off settle)
				for (int k = 0; k < s.joints.Count && k < jointErr.Count; k++) {   // (joints don't change while it runs)
					var J = s.joints[k];
					if (J.A == null || J.B == null || J.merged) continue;
					double e = 0;
					if (J.type == sim.JT.Pin) e = hypot(sim.wpt(J.A, J.la).x - sim.wpt(J.B, J.lb).x, sim.wpt(J.A, J.la).y - sim.wpt(J.B, J.lb).y);
					else if (J.type == sim.JT.Track && J.path.Count >= 2) {
						V2 pa = sim.wpt(J.A, J.la); double best = 1e18;
						for (int i = 0; i + 1 < J.path.Count; i++) { sim.closestOnSeg(pa, sim.wpt(J.B, J.path[i]), sim.wpt(J.B, J.path[i + 1]), out double d2); best = min(best, d2); }
						e = Math.Sqrt(best);
					} else continue;
					jointErr[k] = max(jointErr[k], e);
				}
			if (f % 4 == 0) {   // overlaps, watched through the run (a part shoved in and out isn't caught by a last look)
				if (pairDeep.Count != s.pairs.Count) { pairDeep = listOf(s.pairs.Count, 0.0); pairHits = listOf(s.pairs.Count, 0); }
				looks++;
				for (int k = 0; k < s.pairs.Count; k++) {
					sim.Body a = s.pairs[k].first; sim.Body b = s.pairs[k].second;
					if (a.gone || b.gone || a.isRound || b.isRound) continue;
					if (a.bb[0] > b.bb[2] || b.bb[0] > a.bb[2] || a.bb[1] > b.bb[3] || b.bb[1] > a.bb[3]) continue;
					double deep = max(L.sunkIn(a, b), L.sunkIn(b, a));
					pairDeep[k] = max(pairDeep[k], deep);
					if (deep > 0.5e-3) pairHits[k]++;
				}
			}
			foreach (var m in s.notices) if (!notices.Contains(m)) notices.Add(m);
			s.notices.Clear();
		}
		// what each moving piece did (in the C++ map's order: by pointer, which is the bodies' order)
		foreach (var bp in s.bodies) {
			if (!tr.TryGetValue(bp, out var t)) continue;
			sim.Body b = bp;
			if (b.gone) continue;
			int pi = L.defIndexOf(d, b);
			double moved = hypot(b.x - t.x0, b.y - t.y0), turned = Math.Abs(L.remainder(b.a - t.a0, 2 * 3.14159265358979)) * 180 / 3.14159265358979;
			if (t.flips >= 6 && t.vmax > 0.05) {
				// what it's pressed between: the parts it ends up overlapping
				var by = new List<string>();
				for (int k = 0; k < s.pairs.Count && k < pairDeep.Count; k++) {
					var P = s.pairs[k];
					sim.Body o = ReferenceEquals(P.first, bp) || ReferenceEquals(P.first.root, bp) ? P.second : ReferenceEquals(P.second, bp) || ReferenceEquals(P.second.root, bp) ? P.first : null;
					// (drawnDeep has the pairs there were when it was built: past those, as none)
					if (o == null || (pairDeep[k] < 0.05e-3 && (k < drawnDeep.Count ? drawnDeep[k] : 0) < 0.05e-3)) continue;
					string nm = L.nameOf(o);
					if (!by.Contains(nm)) by.Add(nm);
				}
				string with = by.Count == 0 ? " (nothing it touches stands out: check its springs and joints)" :
				              by.Count == 1 ? " against " + by[0] : " between " + by[0] + " and " + by[1];
				string v = sprintf("%.2f m/s", t.vmax);
				@out.Add(new MechProblem(L.nameOf(b) + " shakes on its own" + with + ": it turned round " + toStr(t.flips) + " times, up to " + v +
				                         ". Parts pushed together by springs or joints from both sides fight; give it room or a stop.", pi, -1, true));
			} else if (moved > 0.015 || turned > 20 || t.vEnd > 0.05) {
				string what = t.vEnd > 0.05 ? " and is still moving" : "";
				@out.Add(new MechProblem(L.nameOf(b) + " moves on its own: " + L.mm(moved) + (turned > 5 ? " and " + toStr((int)lround(turned)) + " degrees" : "") + what +
				                         ". Nothing holds it where it's drawn: a stop, a spring against a stop or a joint would.", pi, -1, t.vEnd > 0.05 || moved > 0.04));
			} else if (moved > 0.003) {
				@out.Add(new MechProblem(L.nameOf(b) + " settles " + L.mm(moved) + " from where it's drawn (a spring or its weight takes it to its stop). Fine if that's its rest.", pi, -1, false));
			}
		}
		// joints pulled apart: two joints (or a joint and a part) fighting over where a part should be
		for (int k = 0; k < s.joints.Count && k < jointErr.Count; k++) {
			if (jointErr[k] < 0.5e-3) continue;
			var J = s.joints[k];
			string kind = J.type == sim.JT.Pin ? "pin" : "track";
			@out.Add(new MechProblem("The " + kind + " between " + L.nameOf(J.A) + " and " + L.nameOf(J.B) + " is pulled " + L.mm(jointErr[k]) +
			                         " apart: something pulls against it (another joint, a part in the way, or a spring too strong for it).", -1, J.defIndex, jointErr[k] > 1e-3));
		}
		// parts drawn inside each other
		int stuck = 0;
		for (int k = 0; k < drawnDeep.Count; k++) {
			if (stuck >= 6 || drawnDeep[k] < 0.5e-3) continue;
			sim.Body a = s.pairs[k].first; sim.Body b = s.pairs[k].second;
			int pi = L.defIndexOf(d, a.@fixed ? b : a);
			@out.Add(new MechProblem(L.nameOf(a.@fixed ? b : a) + " is drawn " + L.mm(drawnDeep[k]) + " inside " + L.nameOf(a.@fixed ? a : b) +
			                         ". The physics shoves them apart at once, hard: move one, or put them on different layers if they shouldn't touch.", pi, -1, true));
			stuck++;
		}
		// parts stuck inside each other while it ran
		for (int k = 0; k < s.pairs.Count && k < pairDeep.Count; k++) {
			if (stuck >= 6) break;
			sim.Body a = s.pairs[k].first; sim.Body b = s.pairs[k].second;
			if (a.isRound || b.isRound) continue;
			double deep = pairDeep[k];
			if (deep < 0.5e-3 || pairHits[k] * 3 < looks || (k < drawnDeep.Count && drawnDeep[k] >= 0.5e-3)) continue;   // (deep in, a third of the time or more; not told twice)
			int pi = L.defIndexOf(d, a.@fixed ? b : a);
			@out.Add(new MechProblem(L.nameOf(a) + " is stuck " + L.mm(deep) + " inside " + L.nameOf(b) + ". The physics pushes them apart every step: move one, or put them on different layers.", pi, -1, true));
			stuck++;
		}
		foreach (var m in notices) @out.Add(new MechProblem(m, -1, -1, true));
		// std::stable_sort by serious first (OrderByDescending is stable)
		var sorted = @out.OrderByDescending(x => x.serious).ToList();
		@out.Clear(); @out.AddRange(sorted);
		return @out;
	}
}

file static class L {
	public class Track {
		public double x0 = 0, y0 = 0, a0 = 0;      // where it started
		public double path = 0, vmax = 0, vEnd = 0;
		public int flips = 0;                       // its way of moving turned round (shaking)
		public double pvx = 0, pvy = 0;
		public bool seen = false;
	}
	public static int defIndexOf(Design d, sim.Body b) {
		if (b.d == null) return -1;
		return d.bodyIndex(empty(b.tmpl) ? b.d.id : b.tmpl);
	}
	public static string nameOf(sim.Body b) => sim.partName(b);
	public static string mm(double m) => sprintf("%.1f mm", m * 1000);
	// std::remainder (IEEE: the nearest multiple, halves to even)
	public static double remainder(double x, double y) => Math.IEEERemainder(x, y);
	// how deep one body's outline samples sit inside another's solid (m), and only where they share depth and a layer
	public static double sunkIn(sim.Body q, sim.Body p) {
		if (Math.Abs(q.z - p.z) >= q.zh + p.zh - 1e-5) return 0;
		double deepest = 0;
		V2 bq = default; double d = 0;
		foreach (var s in q.samples) if (sim.solidPoint(p, sim.lpt(p, sim.wpt(q, s)), ref bq, ref d)) deepest = max(deepest, d);
		return deepest;
	}
}
