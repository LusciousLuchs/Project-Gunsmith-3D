// Gunsmith3D - reliability test (types from reliability.hpp; the functions are in Reliability.cs and
// Stubs/Reliability.Stubs.cs): shoot a design many times with the small differences real shooting has (ammunition that
// is a little hot or weak, a dirty or clean action, a firm or loose hold), clear each jam the way a shooter would, and
// count what went wrong.
namespace PolyGun;

public static partial class sim {

	public partial struct ReliabilityOptions {
		public int rounds = 50;              // rounds to fire
		public uint seed = 1;                // the same seed gives the same run
		public double powerSpread = 0.05;    // ammunition power, +- this fraction (1 standard deviation)
		public double frictionSpread = 0.3;  // action friction from clean to dirty: up to this fraction more
		public double limpMax = 0.25;        // the loosest hold, 0 firm .. 1 a gun held by nothing
		public double stallSeconds = 0;      // give up when this long (real time) goes by without a shot; 0: never
		public ReliabilityOptions() { }
	}

	public partial struct ReliabilityEvent {
		public int shot;                     // after this many rounds fired
		public Malf malf;
		public double power, limp;           // the round and the hold when it happened
		public ReliabilityEvent(int shot, Malf malf, double power, double limp) { this.shot = shot; this.malf = malf; this.power = power; this.limp = limp; }
	}

	public partial record class ReliabilityReport : ICloneable<ReliabilityReport> {
		public bool manual = false;          // the action is worked by hand (bolt, single shot)
		public bool singleLoad = false;      // rounds go in one at a time by hand
		public int fired = 0;                // rounds that went off
		public int attempts = 0;             // trigger pulls
		public int jams = 0;                 // malfunctions in all
		public int[] byType = new int[(int)Malf.Count];
		public int reloads = 0;
		public List<ReliabilityEvent> events = new();
		public bool gaveUp = false;          // a jam that could not be cleared: the test stopped
		public string note = "";             // why it stopped, or anything else worth saying
		public string cheats = "";           // cheats it ran with ("auto feed, brute force"), "" for none: not the gun's own result
		public double jamRate() { return fired + jams > 0 ? 100.0 * jams / (fired + jams) : 0; }  // % of rounds that jammed
		public double mrbf() { return jams > 0 ? (double)fired / jams : fired; }                  // mean rounds between failures
		ReliabilityReport ICloneable<ReliabilityReport>.Clone() {
			var c = this with { };
			c.byType = byType.ToArray();
			c.events = copyList(events);
			return c;
		}
	}
}
