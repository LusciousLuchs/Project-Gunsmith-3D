// The people in your shop (shop3d.cpp people(), Walker, plan, stepWalkers): customers come in at the front door, walk
// to their place in the queue (a line straight back from the counter, 0.8 m apart, turning where it would run into a
// fixture or out of the shop), the ones past the room look at the displays, the rest wait outside the door; served or
// sent away, they walk back out. Your staff stand at the workstations that suit them. Walkers mind each other: the one
// further back gives way, slows behind someone going its way, keeps right of someone coming, and is the one pushed
// apart. They are s&box's citizens, dressed from s&box's clothing, walked by its animation helper; routes come from the
// scene's nav mesh when it has one (a NavMeshAgent that only plans), else straight.
// The spots are worked out on the floor in the original's own frame: x along s&box's x, z = -(s&box y), metres, so
// "keep right" and the queue's turns are the original's. The queue keeps inside the box round the shop's things, and out
// of the scene's real walls: `Blocked` asks whether one's in the way between two spots (CareerMode asks s&box's physics).
// Nobody is given a spot behind a wall, nobody is nudged into one, and with no nav mesh they find their way round them
// on a grid of their own (Route).
using Sandbox;
using Sandbox.Citizen;
using static PolyGun.career;
using static PolyGun.CareerFiles;

namespace PolyGun;

public sealed class ShopPeople {
	public const double IPM = 39.3700787;
	// a shop thing on the floor: its type, where (metres, the original's x and z) and the way its front faces
	public struct Thing { public string type; public double x, z, fx, fz; }
	public sealed class Spot { public double x, z, yaw; public int person; public string name = ""; public bool staff; }
	public sealed class Walker {
		public int person; public string name = "";
		public double x, z, yaw, phase, speed;
		public readonly List<(double x, double z)> path = new();
		public double gx, gz, goalYaw;
		public bool leaving, staff;
		public double idle;                  // seconds standing at their spot (they glance about)
		public float wallWait;               // seconds to the next look for a wall ahead
		public float navWait;                // (waiting for the nav mesh's route)
		public GameObject go; public SkinnedModelRenderer body; public CitizenAnimationHelper anim; public NavMeshAgent agent;
	}
	public readonly Dictionary<int, Walker> walkers = new();
	readonly GameObject parent;
	public Func<double, double, double, double, bool> Blocked;   // a wall between two spots on the floor? (x, z to x, z; null: no walls known)
	public ShopPeople(GameObject parent) { this.parent = parent; }

	static double atan2d(double y, double x) => Math.Atan2(y, x) * 180 / Math.PI;
	public static uint fnv(string s) { uint h = 2166136261u; foreach (char c in s ?? "") h = (h ^ (byte)c) * 16777619u; return h; }

	// the shop's things as the original's entities
	public static List<Thing> ThingsNow() {
		var o = new List<Thing>();
		foreach (var t in ShopThing.All) {
			var p = t.WorldPosition;
			var f = t.WorldRotation.Forward;
			double fx = f.x, fz = -f.y, fl = Math.Sqrt(fx * fx + fz * fz);
			if (fl < 1e-6) { fx = 1; fz = 0; } else { fx /= fl; fz /= fl; }
			o.Add(new Thing { type = t.Type, x = p.x / IPM, z = -p.y / IPM, fx = fx, fz = fz });
		}
		return o;
	}
	static Thing? find(List<Thing> things, string type) { foreach (var t in things) if (t.type == type) return t; return null; }
	// the floor the shop takes up (the original's build zone): the box round its things, a little out
	public static bool ZoneOf(List<Thing> things, out double x0, out double z0, out double x1, out double z1) {
		x0 = z0 = 1e9; x1 = z1 = -1e9;
		foreach (var t in things) { x0 = Math.Min(x0, t.x); x1 = Math.Max(x1, t.x); z0 = Math.Min(z0, t.z); z1 = Math.Max(z1, t.z); }
		if (things.Count < 2 || x1 - x0 < 1 || z1 - z0 < 1) return false;
		x0 -= 0.2; z0 -= 0.2; x1 += 0.2; z1 += 0.2;
		return true;
	}

	// ---------------------------------------------------------------- where the people stand
	public static List<Spot> People(List<Thing> things, Career C, Func<double, double, double, double, bool> blocked = null) {
		bool wall(double ax, double az, double bx, double bz) => blocked != null && blocked(ax, az, bx, bz);
		var o = new List<Spot>();
		var waitOut = new List<Spot>();   // (those waiting outside the door, left where they are)
		var counter = find(things, "shop_counter");
		var door = find(things, "shop_door");
		bool zone = ZoneOf(things, out double zx0, out double zz0, out double zx1, out double zz1);
		if (counter is Thing cn) {   // customers queue on the counter's far side (the door's side), facing it
			double fx = cn.fx, fz = cn.fz, sx = -fx, sz = -fz;
			if (door is Thing dd) {
				double tx = dd.x - cn.x, tz = dd.z - cn.z;
				if (tx * fx + tz * fz > 0) { sx = fx; sz = fz; }
			}
			if (wall(cn.x, cn.z, cn.x + sx * 0.75, cn.z + sz * 0.75) && !wall(cn.x, cn.z, cn.x - sx * 0.75, cn.z - sz * 0.75)) { sx = -sx; sz = -sz; }   // (a wall on that side: the other)
			double yaw = atan2d(-sz, -sx);
			// the queue: a line straight back from the counter, 0.8 m apart, each facing the one ahead; where it would
			// run into a fixture or out of the shop it turns along it. Anyone past the room in the line looks at the
			// displays while they wait.
			bool freeAt(double px, double pz) {
				if (zone && !(px >= zx0 && px <= zx1 && pz >= zz0 && pz <= zz1)) return false;
				if (door is Thing d && Math.Sqrt((px - d.x) * (px - d.x) + (pz - d.z) * (pz - d.z)) < 1.1) return false;   // (keep the way in clear)
				foreach (var e in things) {   // workstations, the counter and displays: keep off them
					bool big = e.type == "shop_counter" || e.type.StartsWith("station_", StringComparison.Ordinal) || isDisplay(e.type);
					if (!big && e.type != "shop_computer") continue;
					double dx = px - e.x, dz = pz - e.z;
					double across = Math.Abs(dx * e.fx + dz * e.fz), along = Math.Abs(-dx * e.fz + dz * e.fx);
					if (across < 0.65 && along < (e.type == "shop_counter" ? 1.3 : 0.9)) return false;
				}
				return true;
			}
			var line = new List<(double x, double z)>();
			{
				double dx = sx, dz = sz, ax = cn.x + sx * 0.75, az = cn.z + sz * 0.75;
				for (int k = 0; k < 10; k++) {
					if (k > 0) {
						double nx = ax + dx * 0.8, nz = az + dz * 0.8;
						if (!freeAt(nx, nz) || wall(ax, az, nx, nz)) {   // turn: whichever way along the obstacle has room
							double lx = -dz, lz = dx, rx = dz, rz = -dx;
							int room(double ux, double uz) { int n = 0; while (n < 6 && freeAt(ax + ux * (0.8 * (n + 1)), az + uz * (0.8 * (n + 1))) && !wall(ax + ux * 0.8 * n, az + uz * 0.8 * n, ax + ux * 0.8 * (n + 1), az + uz * 0.8 * (n + 1))) n++; return n; }
							int nl = room(lx, lz), nr = room(rx, rz);
							if (nl == 0 && nr == 0) break;
							// toward the way in if there's room (so nobody has to squeeze past the ones already waiting),
							// else the side with the longer run
							double inx = door is Thing d2 ? d2.x - ax : 0, inz = door is Thing d3 ? d3.z - az : 0;
							double tl = inx * lx + inz * lz;
							if (door != null && nl > 0 && tl > 0.1) { dx = lx; dz = lz; }
							else if (door != null && nr > 0 && tl < -0.1) { dx = rx; dz = rz; }
							else if (nl >= nr) { dx = lx; dz = lz; } else { dx = rx; dz = rz; }
							nx = ax + dx * 0.8; nz = az + dz * 0.8;
						}
						ax = nx; az = nz;
					}
					line.Add((ax, az));
				}
			}
			var shows = new List<Thing>();
			foreach (var e in things) if (isDisplay(e.type) && !wall(e.x, e.z, e.x + e.fx * 0.75, e.z + e.fz * 0.75)) shows.Add(e);   // (one facing a wall can't be looked at)
			int q = 0, browsing = 0, outside = 0;
			double lastX = 0, lastZ = 0, wx = 0, wz = 0;   // (the last one waiting outside, and the way that line runs)
			foreach (var w in C.walkins) {
				if (w.state != 0 || (C.props.Count > 0 && w.prop != C.here)) continue;
				if (q < line.Count) {
					var ahead = q == 0 ? (cn.x, cn.z) : line[q - 1];
					var p = line[q];
					double fy = atan2d(ahead.Item2 - p.z, ahead.Item1 - p.x);
					o.Add(new Spot { x = p.x, z = p.z, yaw = q == 0 ? yaw : fy, person = w.id, name = w.name });
					q++;
				} else if (browsing < shows.Count) {
					var d = shows[browsing++];
					o.Add(new Spot { x = d.x + d.fx * 0.75, z = d.z + d.fz * 0.75, yaw = atan2d(d.fz, d.fx) + 180, person = w.id, name = w.name });
				} else if (door is Thing dr) {   // no room left inside: they wait outside the door, one behind the other
					double ox = dr.x - (zone ? (zx0 + zx1) / 2 : cn.x), oz = dr.z - (zone ? (zz0 + zz1) / 2 : cn.z);
					double ol = Math.Sqrt(ox * ox + oz * oz);
					if (ol > 1e-6) { ox /= ol; oz /= ol; } else { ox = 1; oz = 0; }
					if (Math.Abs(ox) > Math.Abs(oz)) { ox = ox > 0 ? 1 : -1; oz = 0; } else { ox = 0; oz = oz > 0 ? 1 : -1; }   // (square to the wall)
					double r = 1.3 + 0.8 * outside++;
					double px = dr.x + ox * r, pz = dr.z + oz * r;
					if (blocked != null) {   // a wall or a fence across the way: the line turns along it
						if (outside == 1) { lastX = dr.x; lastZ = dr.z; wx = ox; wz = oz; }
						double far = outside == 1 ? 1.3 : 0.8;
						foreach (var (ux, uz) in new[] { (wx, wz), (-wz, wx), (wz, -wx) })
							if (!wall(lastX, lastZ, lastX + ux * far, lastZ + uz * far)) { wx = ux; wz = uz; lastX += ux * far; lastZ += uz * far; break; }
						px = lastX; pz = lastZ;
					}
					waitOut.Add(new Spot { x = px, z = pz, yaw = atan2d(-oz, -ox), person = w.id, name = w.name });
				}
			}
		}
		// staff: each at a workstation that suits them (you keep the first bench)
		var free = new List<Thing>();
		bool mine = false;
		foreach (var e in things)
			if (e.type.StartsWith("station_", StringComparison.Ordinal)) {
				if (e.type == "station_bench" && !mine) { mine = true; continue; }
				free.Add(e);
			}
		foreach (var emp in C.staff) {
			string[] want = emp.specialty == "machinist" ? new[] { "station_lathe", "station_mill", "station_bench" }
			              : emp.specialty == "finisher" ? new[] { "station_qc", "station_bench" } : new[] { "station_bench", "station_qc" };
			Thing? got = null;
			foreach (var w in want) {
				int i = free.FindIndex(t => t.type == w);
				if (i >= 0) { got = free[i]; free.RemoveAt(i); break; }
			}
			if (got == null && free.Count > 0) { got = free[0]; free.RemoveAt(0); }
			if (got is not Thing g) break;
			double ux0 = g.fx, uz0 = g.fz;   // (in front of it, or on whichever side has no wall)
			foreach (var (ux, uz) in new[] { (g.fx, g.fz), (-g.fx, -g.fz), (-g.fz, g.fx), (g.fz, -g.fx) })
				if (!wall(g.x, g.z, g.x + ux * 0.7, g.z + uz * 0.7)) { ux0 = ux; uz0 = uz; break; }
			o.Add(new Spot { x = g.x + ux0 * 0.7, z = g.z + uz0 * 0.7, yaw = atan2d(-uz0, -ux0), person = (int)(fnv(emp.name) & 0x7fffffff), name = emp.name, staff = true });
		}
		void inside(Spot p) {
			if (!zone) return;
			double x = clamp(p.x, zx0 + 0.35, zx1 - 0.35), z = clamp(p.z, zz0 + 0.35, zz1 - 0.35);
			if (!wall(p.x, p.z, x, z)) { p.x = x; p.z = z; }
		}
		foreach (var p in o) inside(p);   // (everyone inside the shop, but for those waiting outside)
		o.AddRange(waitOut);
		// nobody stands in anybody else: a spot squeezed onto another (a queue running into a wall) steps aside
		for (int i = 0; i < o.Count; i++) {
			double bx = o[i].x, bz = o[i].z;
			for (int tries = 0; tries < 12; tries++) {
				bool clash = false;
				for (int j = 0; j < i && !clash; j++) clash = Math.Sqrt((o[i].x - o[j].x) * (o[i].x - o[j].x) + (o[i].z - o[j].z) * (o[i].z - o[j].z)) < 0.55;
				if (!clash && !(tries > 0 && wall(bx, bz, o[i].x, o[i].z))) break;
				double a = tries * 2.39996;   // (round and out, a golden-angle spiral)
				double r = 0.6 * (1 + tries / 3);
				o[i].x = bx + Math.Cos(a) * r; o[i].z = bz + Math.Sin(a) * r;
				inside(o[i]);
			}
		}
		return o;
	}

	// ---------------------------------------------------------------- walking
	public static (double x, double z) DoorSpot(List<Thing> things, (double x, double z) fallback) {
		var d = find(things, "shop_door");
		return d is Thing t ? (t.x, t.z) : fallback;
	}
	public static Vector3 World(double x, double z, float floorZ) => new((float)(x * IPM), (float)(-z * IPM), floorZ);
	float floorZ;
	public float Floor => floorZ;
	void plan(Walker w, double tx, double tz) {
		w.gx = tx; w.gz = tz;
		w.path.Clear();
		if (Blocked == null || !Route(w.x, w.z, tx, tz, w.path)) w.path.Add((tx, tz));   // (straight there, or round the walls, until the nav mesh's route comes)
		if (w.agent != null) {
			w.agent.SetAgentPosition(World(w.x, w.z, floorZ));
			w.agent.MoveTo(World(tx, tz, floorZ));
			w.navWait = 1;
		}
	}
	// ---------------------------------------------------------------- round the walls
	// A route on a grid of 0.4 m squares, kept a while (walls don't move): from the one to the other round the walls and,
	// where there's room, round the fixtures; then pulled straight wherever nothing is in between. False: straight is
	// fine, or there is no way through at all (a room with no opening: they'd rather walk through than never arrive).
	const double CELL = 0.4;
	readonly Dictionary<(int, int, int), bool> open = new();   // (a square and which way: 0 along x, 1 along z)
	List<Thing> fixtures = new();
	double gridAge;
	bool stepOpen(int ax, int az, int bx, int bz) {
		var k = ax != bx ? (Math.Min(ax, bx), az, 0) : (ax, Math.Min(az, bz), 1);
		if (!open.TryGetValue(k, out bool o)) open[k] = o = !Blocked(k.Item1 * CELL, k.Item2 * CELL, (k.Item1 + (k.Item3 == 0 ? 1 : 0)) * CELL, (k.Item2 + (k.Item3 == 1 ? 1 : 0)) * CELL);
		return o;
	}
	bool onFixture(double x, double z) {
		foreach (var e in fixtures) {
			double dx = x - e.x, dz = z - e.z;
			if (Math.Abs(dx * e.fx + dz * e.fz) < 0.5 && Math.Abs(-dx * e.fz + dz * e.fx) < (e.type == "shop_counter" ? 1.2 : 0.7)) return true;
		}
		return false;
	}
	bool clearWay(double ax, double az, double bx, double bz) {
		if (Blocked(ax, az, bx, bz)) return false;
		double l = Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
		for (double s = 0.3; s < l - 0.3; s += 0.15) if (onFixture(ax + (bx - ax) * s / l, az + (bz - az) * s / l)) return false;
		return true;
	}
	public bool Route(double sx, double sz, double tx, double tz, List<(double x, double z)> path) {
		if (clearWay(sx, sz, tx, tz)) return false;
		(int, int) near(double x, double z) {   // the nearest square's corner you can step to from there
			int cx = (int)Math.Round(x / CELL), cz = (int)Math.Round(z / CELL);
			var best = (cx, cz); double bd = 1e9;
			for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) {
				double px = (cx + i) * CELL, pz = (cz + j) * CELL, d = (px - x) * (px - x) + (pz - z) * (pz - z);
				if (d < bd && !Blocked(x, z, px, pz)) { bd = d; best = (cx + i, cz + j); }
			}
			return best;
		}
		var from = near(sx, sz); var to = near(tx, tz);
		var cost = new Dictionary<(int, int), double> { [from] = 0 };
		var back = new Dictionary<(int, int), (int, int)>();
		var todo = new PriorityQueue<(int, int), double>();
		var done = new HashSet<(int, int)>();
		double guess((int, int) c) => Math.Sqrt((c.Item1 - to.Item1) * (double)(c.Item1 - to.Item1) + (c.Item2 - to.Item2) * (double)(c.Item2 - to.Item2));
		todo.Enqueue(from, guess(from));
		bool found = false;
		while (todo.Count > 0 && done.Count < 2500) {
			var c = todo.Dequeue();
			if (!done.Add(c)) continue;
			if (c == to) { found = true; break; }
			for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) {
				if (i == 0 && j == 0) continue;
				var n = (c.Item1 + i, c.Item2 + j);
				if (done.Contains(n)) continue;
				bool ok = i == 0 || j == 0 ? stepOpen(c.Item1, c.Item2, n.Item1, n.Item2)   // (a slanting step needs both ways round the corner)
					: stepOpen(c.Item1, c.Item2, n.Item1, c.Item2) && stepOpen(n.Item1, c.Item2, n.Item1, n.Item2) && stepOpen(c.Item1, c.Item2, c.Item1, n.Item2) && stepOpen(c.Item1, n.Item2, n.Item1, n.Item2);
				if (!ok) continue;
				double g = cost[c] + (i == 0 || j == 0 ? 1 : 1.41421356) + (onFixture(n.Item1 * CELL, n.Item2 * CELL) ? 12 : 0);   // (over a fixture only if there's no other way)
				if (cost.TryGetValue(n, out double old) && old <= g) continue;
				cost[n] = g; back[n] = c;
				todo.Enqueue(n, g + guess(n));
			}
		}
		if (!found) return false;
		var pts = new List<(double x, double z)> { (tx, tz) };
		for (var c = to; ; c = back[c]) { pts.Add((c.Item1 * CELL, c.Item2 * CELL)); if (c == from) break; }
		pts.Add((sx, sz));
		pts.Reverse();
		for (int i = 0; i < pts.Count - 1;) {   // the longest straight stretch each time
			int j = pts.Count - 1;
			while (j > i + 1 && !clearWay(pts[i].x, pts[i].z, pts[j].x, pts[j].z)) j--;
			path.Add(pts[j]);
			i = j;
		}
		return true;
	}
	// a nudge aside, unless there's a wall there
	void nudge(Walker w, double dx, double dz) {
		if (Blocked != null && Blocked(w.x, w.z, w.x + dx, w.z + dz)) return;
		w.x += dx; w.z += dz;
	}
	void takeRoute(Walker w, float dt) {
		if (w.navWait <= 0 || w.agent == null) return;
		w.navWait -= dt;
		var p = w.agent.GetPath();
		if (!p.IsValid || p.Points.Count == 0) return;
		w.navWait = 0;
		w.path.Clear();
		foreach (var pt in p.Points) {
			double x = pt.Position.x / IPM, z = -pt.Position.y / IPM;
			if (w.path.Count == 0 && Math.Sqrt((x - w.x) * (x - w.x) + (z - w.z) * (z - w.z)) < 0.05) continue;
			w.path.Add((x, z));
		}
		var last = w.path.Count > 0 ? w.path[^1] : (w.x, w.z);
		if (Math.Sqrt((last.Item1 - w.gx) * (last.Item1 - w.gx) + (last.Item2 - w.gz) * (last.Item2 - w.gz)) > 0.05) w.path.Add((w.gx, w.gz));
		if (w.agent != null) w.agent.Stop();
	}

	// a frame: the spots from the career and the shop's things, everyone a step nearer theirs (stepWalkers)
	public void Step(float dt, List<Thing> things, Career C, (double x, double z) fallbackDoor, float floor) {
		floorZ = floor;
		if ((gridAge += dt) > 20) { gridAge = 0; open.Clear(); }   // (things may have been moved about)
		fixtures = things.Where(e => e.type == "shop_counter" || e.type.StartsWith("station_", StringComparison.Ordinal) || isDisplay(e.type)).ToList();
		var spots = People(things, C, Blocked);
		var want = new Dictionary<int, Spot>();
		foreach (var sp in spots) want[sp.person] = sp;
		var rank = new Dictionary<int, int>();   // who gives way: the one further back in the queue gives way to the one ahead of them
		for (int i = 0; i < spots.Count; i++) rank[spots[i].person] = i + 1;
		var door = DoorSpot(things, fallbackDoor);
		foreach (var sp in spots) {
			if (!walkers.TryGetValue(sp.person, out var w)) {   // someone new: customers come in at the door, staff are already at work
				w = new Walker { person = sp.person, name = sp.name, staff = sp.staff };
				if (sp.staff) { w.x = sp.x; w.z = sp.z; } else { w.x = door.x; w.z = door.z; }
				w.yaw = sp.yaw; w.goalYaw = sp.yaw;
				walkers[sp.person] = w;
				Dress(w);
				if (sp.staff) { w.gx = sp.x; w.gz = sp.z; } else plan(w, sp.x, sp.z);
				continue;
			}
			w.goalYaw = sp.yaw; w.leaving = false;
			double dx = sp.x - w.gx, dz = sp.z - w.gz;
			if (dx * dx + dz * dz > 0.09) plan(w, sp.x, sp.z);   // (their spot moved: a new place in the queue)
		}
		bool yieldsTo(int me, Walker a, int other, Walker b) {
			int rk(int id, Walker x) => x.leaving ? 0 : rank.TryGetValue(id, out int r) ? r : 1000;
			int ra = rk(me, a), rb = rk(other, b);
			return ra != rb ? ra > rb : me > other;
		}
		static bool headOf(Walker o, out double x, out double z) {
			x = z = 0;
			if (o.path.Count == 0) return false;
			double dx = o.path[0].x - o.x, dz = o.path[0].z - o.z, l = Math.Sqrt(dx * dx + dz * dz);
			if (l < 1e-4) return false;
			x = dx / l; z = dz / l; return true;
		}
		var gone = new List<int>();
		foreach (var (id, w) in walkers.ToList()) {
			if (!want.ContainsKey(id) && !w.leaving) {   // served, sent away or gone home: out the door
				w.leaving = true;
				if (w.staff) { gone.Add(id); continue; }
				plan(w, door.x, door.z);
			}
			takeRoute(w, dt);
			// walk along the path, minding the others: behind someone going your way (or standing), slow down and wait;
			// meeting someone coming the other way, both keep to their right and pass
			if (w.path.Count == 0 && !w.leaving) {   // nudged off their spot: step back to it
				double gx = w.gx - w.x, gz = w.gz - w.z;
				if (gx * gx + gz * gz > 0.01 && (Blocked == null || !Route(w.x, w.z, w.gx, w.gz, w.path))) w.path.Add((w.gx, w.gz));
			}
			if (Blocked != null && w.path.Count > 0 && (w.wallWait -= dt) <= 0) {   // jostled off their way so that a wall's edge is ahead: a new way from here
				w.wallWait = 0.1f;
				double tx = w.path[0].x - w.x, tz = w.path[0].z - w.z, tl = Math.Sqrt(tx * tx + tz * tz), look = Math.Min(tl, 0.4);
				if (tl > 1e-4 && Blocked(w.x, w.z, w.x + tx / tl * look, w.z + tz / tl * look)) {
					w.path.Clear();
					if (!Route(w.x, w.z, w.gx, w.gz, w.path)) w.path.Add((w.gx, w.gz));
				}
			}
			double want2 = 1.15 * dt;
			if (headOf(w, out double hx, out double hz)) {
				foreach (var (oid, o) in walkers) {
					if (oid == id || gone.Contains(oid) || !yieldsTo(id, w, oid, o)) continue;
					double ox = o.x - w.x, oz = o.z - w.z, od = Math.Sqrt(ox * ox + oz * oz);
					if (od < 1e-4 || od > 1.0) continue;
					double ahead = (ox * hx + oz * hz) / od;
					bool moving = headOf(o, out double px, out double pz);
					bool oncoming = moving && px * hx + pz * hz < -0.3;
					double side = ox * -hz + oz * hx;   // + : they're on our left
					if (ahead > 0.5 && !oncoming && od < 0.8 && Math.Abs(side) < 0.4)
						want2 *= clamp((od - 0.5) / 0.3, 0.0, 1.0);   // (queue up behind them)
					if (ahead > 0.3 && (oncoming || !moving) && od < 1.0 && Math.Abs(side) < 0.45) {   // keep right of them
						double k = Math.Min(1.0, dt * 3.0) * (1.0 - od) * 0.6;
						nudge(w, hz * k, -hx * k);
					}
				}
			}
			foreach (var (oid, o) in walkers) {   // never inside each other (the one giving way is the one moved)
				if (oid == id || gone.Contains(oid) || !yieldsTo(id, w, oid, o)) continue;
				double ox = o.x - w.x, oz = o.z - w.z, od = Math.Sqrt(ox * ox + oz * oz);
				if (od < 1e-4 || od > 0.5) continue;
				double push = (0.5 - od) * 0.5 * Math.Min(1.0, dt * 8.0);
				nudge(w, -ox / od * push, -oz / od * push);
			}
			double moved = 0;
			while (w.path.Count > 0 && moved < want2) {
				var t = w.path[0];
				double dx = t.x - w.x, dz = t.z - w.z, d = Math.Sqrt(dx * dx + dz * dz);
				if (d < 1e-4) { w.path.RemoveAt(0); continue; }
				double stp = Math.Min(d, want2 - moved);
				w.x += dx / d * stp; w.z += dz / d * stp;
				moved += stp;
				double ty = atan2d(dz, dx), dy = Math.IEEERemainder(ty - w.yaw, 360.0);
				w.yaw += clamp(dy, -400.0 * dt, 400.0 * dt);
				if (stp >= d - 1e-6) w.path.RemoveAt(0);
			}
			w.speed = dt > 0 ? moved / dt : 0;
			w.phase += moved * 2 * Math.PI / 1.35;   // (a whole stride, both feet)
			if (w.path.Count == 0) {
				if (w.leaving) { gone.Add(id); continue; }
				double dy = Math.IEEERemainder(w.goalYaw - w.yaw, 360.0);
				w.yaw += clamp(dy, -200.0 * dt, 200.0 * dt);   // turn to face what they came to
				w.idle += dt;
			} else w.idle = 0;
		}
		foreach (int id in gone) {
			if (walkers.TryGetValue(id, out var w) && w.go != null) w.go.Enabled = false;   // (the scene's objects are kept for the next one)
			if (walkers.TryGetValue(id, out var w2) && w2.go != null) spare.Add(w2);
			walkers.Remove(id);
		}
	}

	// the customer standing at the counter (drawCounterPapers): not leaving, at their spot, within 1.1 m; the longest there
	public Walker AtCounter(List<Thing> things) {
		var c = find(things, "shop_counter");
		if (c is not Thing cn) return null;
		Walker at = null;
		foreach (var w in walkers.Values) {
			if (w.staff || w.leaving || w.path.Count > 0) continue;
			if (Math.Sqrt((w.x - cn.x) * (w.x - cn.x) + (w.z - cn.z) * (w.z - cn.z)) > 1.1) continue;
			if (at == null || w.idle > at.idle) at = w;
		}
		return at;
	}

	// ---------------------------------------------------------------- in the scene: citizens
	public Model Citizen;
	readonly List<Walker> spare = new();
	static List<Clothing> clothes;
	void Dress(Walker w) {
		if (Citizen == null) return;
		Walker from = spare.Count > 0 ? spare[^1] : null;
		if (from != null) {   // (a citizen that walked out: dressed again for this one)
			spare.RemoveAt(spare.Count - 1);
			w.go = from.go; w.body = from.body; w.anim = from.anim; w.agent = from.agent;
			w.go.Enabled = true;
		} else {
			w.go = new GameObject(parent, true, "Person");
			w.body = w.go.AddComponent<SkinnedModelRenderer>();
			w.body.Model = Citizen;
			w.body.UseAnimGraph = true;
			w.anim = w.go.AddComponent<CitizenAnimationHelper>();
			w.anim.Target = w.body;
			w.agent = w.go.AddComponent<NavMeshAgent>();
			w.agent.MaxSpeed = 0;            // (it only plans their route: they walk it themselves)
			w.agent.UpdatePosition = false;
			w.agent.UpdateRotation = false;
			w.agent.Radius = (float)(0.22 * IPM);
			w.agent.Height = (float)(1.7 * IPM);
		}
		Outfit(w.go, w.body, w.name, w.person, w.staff);
	}
	// a person's own height and clothes, the same every time for the same person (their ID photo too); returns the height's scale
	public static float Outfit(GameObject go, SkinnedModelRenderer body, string name, int person, bool staff) {
		uint h = fnv(name + "#" + person);
		float u(int k) { uint x = h * (2654435761u + (uint)k * 40503u); x ^= x >> 15; x *= 2246822519u; x ^= x >> 13; return (x & 0xffff) / 65535f; }
		float scale = 0.94f + 0.1f * u(9);
		go.LocalScale = new Vector3(1, 1, 1) * scale;
		try {
			var dr = go.GetComponent<Dresser>() ?? go.AddComponent<Dresser>();
			dr.Source = Dresser.ClothingSource.Manual;
			dr.BodyTarget = body;
			dr.ManualTint = u(1);
			dr.ManualAge = 0.15f + 0.7f * u(2);
			var outfit = new ClothingContainer { Tint = dr.ManualTint, Age = dr.ManualAge };
			clothes ??= ResourceLibrary.GetAll<Clothing>().OrderBy(c => c.Title, StringComparer.Ordinal).ToList();
			// one of each, by their number (as s&box's own random outfits are made): head, legs, top, feet; some a jacket or glasses
			var C = Clothing.ClothingCategory.None;
			var groups = new (float chance, Clothing.ClothingCategory[] cats)[] {
				(1.0f, new[] { Clothing.ClothingCategory.Hair, Clothing.ClothingCategory.HairShort, Clothing.ClothingCategory.HairMedium, Clothing.ClothingCategory.HairLong, Clothing.ClothingCategory.Hat }),
				(1.0f, new[] { Clothing.ClothingCategory.Trousers, Clothing.ClothingCategory.Jeans, Clothing.ClothingCategory.Shorts }),
				(1.0f, new[] { Clothing.ClothingCategory.Shirt, Clothing.ClothingCategory.TShirt, Clothing.ClothingCategory.Tops, Clothing.ClothingCategory.Hoodie }),
				(1.0f, new[] { Clothing.ClothingCategory.Shoes, Clothing.ClothingCategory.Boots, Clothing.ClothingCategory.Trainers }),
				(staff ? 0.2f : 0.5f, new[] { Clothing.ClothingCategory.Jacket, Clothing.ClothingCategory.Vest, Clothing.ClothingCategory.Coat, Clothing.ClothingCategory.Cardigan }),
				(0.4f, new[] { Clothing.ClothingCategory.Eyewear }),
			};
			for (int g = 0; g < groups.Length; g++) {
				if (u(20 + g) > groups[g].chance) continue;
				C = groups[g].cats[(int)(u(40 + g) * groups[g].cats.Length) % groups[g].cats.Length];
				var cat = C;
				var options = clothes.Where(c => c.Category == cat).ToList();
				if (options.Count == 0) continue;
				var e = outfit.Add(options[(int)(u(60 + g) * options.Count) % options.Count]);
				e.Tint = u(80 + g);
			}
			dr.Apply(outfit);
		} catch (Exception e) { Log.Warning($"A shop person couldn't be dressed: {e.Message}"); }
		return scale;
	}

	// each frame: the citizens where the walkers are, walking or standing and glancing about
	public void Show() {
		foreach (var (id, w) in walkers) {
			if (w.go == null) { if (Citizen != null) Dress(w); if (w.go == null) continue; }
			double look = w.path.Count == 0 && !w.staff ? 18 * Math.Sin(w.idle * 0.6 + id) : 0;   // (standing about: they look round)
			float yaw = -(float)(w.yaw + look * 0.25);   // (s&box turns the other way: its y is the original's -z)
			w.go.WorldPosition = World(w.x, w.z, floorZ);
			w.go.WorldRotation = Rotation.From(0, yaw, 0);
			if (w.anim == null) continue;
			float a = (float)(w.yaw * Math.PI / 180);
			var dir = new Vector3(MathF.Cos(a), -MathF.Sin(a), 0);
			var vel = dir * (float)(w.speed * IPM);
			w.anim.WithVelocity(vel);
			w.anim.WithWishVelocity(vel);
			w.anim.IsGrounded = true;
			float la = (float)((w.yaw + look) * Math.PI / 180);
			w.anim.WithLook(new Vector3(MathF.Cos(la), -MathF.Sin(la), 0), 1, 0.6f, 0.1f);
		}
	}
}
