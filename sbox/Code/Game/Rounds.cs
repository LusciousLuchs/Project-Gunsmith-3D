// Rounds and cases, turned on a lathe from the cartridge's profile as the original game drew them (render.cpp:
// caseProfile, bulletProfile, hullProfile, lathe). Each cartridge gets its own set of models; a round is drawn as a few
// tinted pieces along +x from its head.
using Sandbox;

namespace PolyGun;

public sealed class RoundModels {
	public PartModel @case, bullet, hull, hullFired;
}

public static class Rounds {
	static readonly Dictionary<string, RoundModels> cache = new();

	public static List<V2> HullProfile(Cartridge c, bool fired) {   // a shotshell's hull, from inside its brass head to the crimp
		if (c.kind != "shotshell") return new List<V2>();
		double @base = c.baseDia / 2, cr = Math.Min(3.0, c.caseLen * 0.08), x0 = Math.Min(c.rimThick, c.caseLen - cr - 0.5);
		if (fired) return new List<V2> { new(x0, 0), new(x0, @base), new(c.caseLen, @base), new(c.caseLen, @base * 0.88) };
		return new List<V2> { new(x0, 0), new(x0, @base), new(c.caseLen - cr, @base), new(c.caseLen, @base * 0.62), new(c.caseLen - 0.8, @base * 0.2), new(c.caseLen - 0.8, 0) };
	}
	public static List<V2> CaseProfile(Cartridge c) {   // (x along the axis, radius), mm
		double rim = c.rimDia / 2, @base = c.baseDia / 2, sh = c.shoulderDia / 2, neck = c.neckDia / 2;
		if (c.kind == "shotshell") {   // the brass head, a touch proud of the hull it holds
			double hl = Math.Clamp(c.headLen, c.rimThick + 0.5, Math.Max(c.rimThick + 0.5, c.caseLen - 1));
			return new List<V2> { new(0, 0), new(0, rim), new(c.rimThick, rim), new(c.rimThick, @base + 0.08), new(hl, @base + 0.08), new(hl, @base * 0.9) };
		}
		if (c.rocket()) {   // the motor: a tube with its nozzle flaring out at the back
			double Ln = Math.Max(2.0, c.caseLen), nz = Math.Min(Ln * 0.25, @base * 1.1);
			return new List<V2> { new(nz * 0.15, 0), new(0, @base * 0.62), new(nz * 0.55, @base * 0.42), new(nz, @base * 0.92), new(nz + 0.4, @base), new(Ln, @base), new(Ln, Math.Min(@base, c.bulletDia / 2)) };
		}
		if (c.burnsAway()) return new List<V2> { new(0, 0), new(0, @base), new(c.caseLen, @base), new(c.caseLen, Math.Min(@base, c.bulletDia / 2)) };
		var p = new List<V2> { new(0, 0), new(0, rim), new(c.rimThick, rim) };
		if (!c.rimmed) { double g = @base * 0.84; p.Add(new(c.rimThick, g)); p.Add(new(c.rimThick + 0.9, g)); p.Add(new(c.rimThick + 1.6, @base)); }
		else p.Add(new(c.rimThick, @base));
		double shAt = Math.Min(c.shoulderAt, c.caseLen);
		p.Add(new(shAt, sh));
		if (shAt < c.caseLen - 0.3) {
			double shLen = Math.Min(Math.Max(0.5, (sh - neck) * 1.6), (c.caseLen - shAt) * 0.6);
			p.Add(new(shAt + shLen, neck));
		}
		p.Add(new(c.caseLen, neck));
		p.Add(new(c.caseLen, Math.Min(neck, c.bulletDia / 2)));
		return p;
	}
	public static List<V2> BulletProfile(Cartridge c) {
		if (c.kind == "shotshell") return new List<V2>();   // the shot or slug is inside the hull
		var shape = bulletShape(c);
		if (shape.Count > 0) {   // the designed shape, closed on the axis at its base
			var q = new List<V2> { new(shape[0].x, 0) };
			q.AddRange(shape);
			if (q[^1].y > 0.001) q.Add(new(q[^1].x, 0));
			return q;
		}
		double r = c.bulletDia / 2, start = Math.Max(0.0, c.caseLen - 2), ogStart = Math.Max(start + 0.5, c.oal - c.noseLen);
		var p = new List<V2> { new(start, 0), new(start, r), new(ogStart, r) };
		for (int k = 1; k <= 8; k++) { double t = k / 8.0; p.Add(new(ogStart + (c.oal - ogStart) * t, Math.Max(r * 0.12, r * Math.Sqrt(Math.Max(0.0, 1 - Math.Pow(t, 1.7)))))); }
		p.Add(new(c.oal, 0));
		return p;
	}

	// a profile turned about +x (drawing units), wound so the outside faces out
	public static partmesh.MeshData Lathe(List<V2> prof, int N = 18) {
		var m = new partmesh.MeshData();
		int segs = prof.Count - 1;
		const float U = partmesh.U;
		for (int s = 0; s < segs; s++) {
			V2 a = prof[s], b = prof[s + 1];
			double dx = b.x - a.x, dr = b.y - a.y, l = Math.Sqrt(dx * dx + dr * dr);
			double nx = l > 0 ? -dr / l : 0, nr = l > 0 ? dx / l : 1;
			for (int i = 0; i < N; i++) {
				double t0 = 2 * Math.PI * i / N, t1 = 2 * Math.PI * (i + 1) / N;
				(V2 p, double th)[] q = { (a, t0), (b, t1), (b, t0), (a, t0), (a, t1), (b, t1) };
				foreach (var (p, th) in q) {
					m.v.Add((float)(p.x * U)); m.v.Add((float)(p.y * Math.Cos(th) * U)); m.v.Add((float)(p.y * Math.Sin(th) * U));
					m.n.Add((float)nx); m.n.Add((float)(nr * Math.Cos(th))); m.n.Add((float)(nr * Math.Sin(th)));
					m.uv.Add(0); m.uv.Add(0);
				}
			}
		}
		return m;
	}

	static string Key(Cartridge c) {
		var k = $"{c.caseLen}/{c.rimDia}/{c.rimThick}/{c.baseDia}/{c.shoulderDia}/{c.shoulderAt}/{c.neckDia}/{c.bulletDia}/{c.oal}/{c.noseLen}/{c.bulletMass}/{(c.rimmed ? 1 : 0)}/{c.nose}/{c.meplat}/{c.tailLen}/{c.tailDia}/{c.seat}";
		foreach (var q in c.custom) k += $"/{q.x},{q.y}";
		return k + "/" + c.kind + "/" + c.headLen;
	}
	public static RoundModels Of(Cartridge c) {
		string key = Key(c);
		if (cache.TryGetValue(key, out var rm)) return rm;
		rm = new RoundModels { @case = Models.FromMesh(Lathe(CaseProfile(c))) };
		var bp = BulletProfile(c);
		if (bp.Count >= 2) rm.bullet = Models.FromMesh(Lathe(bp));
		if (c.kind == "shotshell") { rm.hull = Models.FromMesh(Lathe(HullProfile(c, false))); rm.hullFired = Models.FromMesh(Lathe(HullProfile(c, true))); }
		cache[key] = rm;
		return rm;
	}

	// the colours of a round's pieces (render.cpp drawCartridgeAt)
	public static Color CaseColor(Cartridge c) {
		if (!c.burnsAway()) return Color.FromBytes(214, 168, 78);
		return c.kind == "paper" ? Color.FromBytes(226, 214, 186) : c.kind == "muzzle" ? Color.FromBytes(46, 46, 50) : Color.FromBytes(122, 98, 70);
	}
	public static Color BulletColor(Cartridge c) {
		bool lead = c.kind == "paper" || c.kind == "muzzle";
		if (c.bodyColor != 0) return Models.Rgba(c.bodyColor);
		if (c.explosive()) return Color.FromBytes(88, 94, 62);
		return lead ? Color.FromBytes(128, 130, 136) : Color.FromBytes(184, 102, 62);
	}
	public static Color HullColor(Cartridge c) { var h = Models.Rgba(c.hullColor); return new Color(h.r, h.g, h.b, 1); }
	// how shiny each piece is (render.cpp drawCartridgeAt: brass 1 / 0.3): a metal case and jacket, a dull paper or
	// lead one, painted shells and plastic hulls not metal at all
	public static Material CaseLook(Cartridge c) => !c.burnsAway() ? Looks.Shine(1f, 0.3f) : Looks.Shine(0f, 0.8f);
	public static Material BulletLook(Cartridge c) {
		if (c.bodyColor != 0 || c.explosive()) return Looks.Shine(0.2f, 0.5f);
		bool lead = c.kind == "paper" || c.kind == "muzzle";
		return lead ? Looks.Shine(0.8f, 0.55f) : Looks.Shine(1f, 0.32f);
	}
	public static Material HullLook(Cartridge c) => Looks.Shine(0f, 0.45f);
}
