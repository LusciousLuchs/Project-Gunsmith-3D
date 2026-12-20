// The same outputs as the C++ reference tool (polyref), so the two can be compared line for line:
//   dotnet run -c Release --no-build -- ref json <preset or blueprint file>
//   ... ref rel <preset> [rounds] [seed]      ... ref trace <preset>
using System.IO;
using PolyGun;
using static PolyGun.sim;

static partial class Checks {
	static Design refLoad(string k) {
		if (File.Exists(k)) {
			Design d = new Design(); string err = "";
			if (!designFromJson(File.ReadAllText(k), ref d, ref err)) Console.Error.WriteLine("load failed: " + err);
			return d;
		}
		return loadPreset(k);
	}
	static int RefMain(string[] args) {
		if (args.Length < 3) return 1;
		string cmd = args[1], key = args[2];
		Design d = refLoad(key);
		var o = new StringWriter();
		if (cmd == "json") { o.Write(designToJson(d, true) + "\n"); }
		else if (cmd == "rel") {
			var opt = new ReliabilityOptions();
			opt.rounds = args.Length > 3 ? int.Parse(args[3]) : 20; opt.seed = args.Length > 4 ? uint.Parse(args[4]) : 1;
			var r = runReliability(d, opt);
			o.Write(sprintf("fired %d attempts %d jams %d reloads %d gaveUp %d manual %d single %d\n", r.fired, r.attempts, r.jams, r.reloads, r.gaveUp ? 1 : 0, r.manual ? 1 : 0, r.singleLoad ? 1 : 0));
			foreach (var e in r.events) o.Write(sprintf("event shot %d malf %d power %.9g limp %.9g\n", e.shot, (int)e.malf, e.power, e.limp));
			o.Write("note " + r.note + "\n");
		} else if (cmd == "trace") {
			var S = build(d);
			run(S, 0.003);
			S.pressed = true; S.trigger = true; setKey(S, "fire", true);
			for (int i = 0; i < 600; i++) {
				run(S, 0.0001);
				if (i == 150) { setKey(S, "fire", false); S.trigger = false; }
				if (i % 25 == 24) {
					o.Write(sprintf("t %d shots %d chambered %d\n", i, S.shots, S.chambered ? 1 : 0));
					foreach (var b in S.bodies) if (b.d != null) o.Write(sprintf("  %s %.9g %.9g %.9g\n", b.d.id, b.x, b.y, b.a));
				}
			}
		} else return 1;
		Console.Write(o.ToString());
		return 0;
	}
}
