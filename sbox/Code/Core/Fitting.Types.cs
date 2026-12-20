// Gunsmith3D - Fitting attachments to a gun (types from fitting.hpp; the functions are in Fitting.cs and
// Stubs/Fitting.Stubs.cs): where each one can go (the gun's rails and attachment points, and those
// on rail adapters already fitted), how it sits there, and whether it may: the right kind of mount, on the rail, not
// in another attachment or a solid part, and not in the way of a moving part's travel. No graphics here.
namespace PolyGun;

public static partial class fit {
	public partial struct P3 {
		public double x = 0, y = 0, z = 0;
		public P3() { }
		public P3(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }
	}

	// An attachment's place on the gun: a point p of the attachment (its design mm) is at O + R (p - spot) on the gun
	// (design mm: x forward, y down, z toward the right side), where spot is where the attachment meets its mount.
	// (apply, unapply and dir are in Stubs/Fitting.Stubs.cs, then Fitting.cs)
	public partial record class Xf : ICloneable<Xf> {
		public P3 O = new P3();
		public double[][] R = { new double[] { 1, 0, 0 }, new double[] { 0, 1, 0 }, new double[] { 0, 0, 1 } };
		Xf ICloneable<Xf>.Clone() {
			var c = this with { };
			c.R = new double[][] { R[0].ToArray(), R[1].ToArray(), R[2].ToArray() };
			return c;
		}
	}

	public partial record class Site : ICloneable<Site> {   // somewhere an attachment can go
		public bool rail = false;           // a Picatinny rail, or an attachment point
		public string type = "";            // "Picatinny", or the point's kind
		public string part = "";            // the part carrying it (on the gun, or on an adapter)
		public int owner = -1;              // -1: the gun; k: fitted item k (a rail adapter)
		public int index = -1;              // a point: which of the part's points
		public P3 at = new P3(), along = new P3(), @out = new P3();   // rail: the start of its mounting face, its direction, out of the face; point: where, -, out
		public double length = 0;           // a rail's length
		public List<double> slots = new();  // a rail's slot middles, from its start (mm)
		public bool mag = false;            // (0.10.6) the gun's magazine: an extended magazine (job "magazine") goes in its place
		// std::string key() const;     // names it in a loadout: "g:rail:<part>", "a2:pt:<part>:0"   (in Stubs/Fitting.Stubs.cs)
		Site ICloneable<Site>.Clone() {
			var c = this with { };
			c.slots = copyList(slots);
			return c;
		}
	}

	public partial record class Item : ICloneable<Item> {   // an attachment fitted to the gun
		public string file = "";            // its name in the Attachments folder
		public Design att = new Design();
		public string site = "";            // Site::key()
		public double along = 0;            // on a rail: where its clamp's middle sits, mm from the rail's start (a slot's middle)
		public Xf xf = new Xf();
		public bool on = true;              // switched on (a light, a laser), legs down (a bipod), lit (an optic's reticle)
		public P3 spot() => new P3(att.attach.at.x, att.attach.at.y, att.attach.atZ);
		Item ICloneable<Item>.Clone() {
			var c = this with { };
			c.att = att.Clone();
			c.xf = xf.Clone();
			return c;
		}
	}

	// Loadouts: which attachments go where on which gun, saved apart from the gun (its blueprint is never changed)
	public partial struct LoadoutEntry {
		public string file = "", site = "";
		public double along = 0;
		public bool on = true;
		public LoadoutEntry() { }
		public LoadoutEntry(string file, string site, double along, bool on) { this.file = file; this.site = site; this.along = along; this.on = on; }
	}

	// Design makeExtendedMagazine(const Design& gun, int extra, std::string* err = nullptr);   (without the error; the full
	// form is in Stubs/Fitting.Stubs.cs, then Fitting.cs)
	public static Design makeExtendedMagazine(Design gun, int extra) { string err = ""; return makeExtendedMagazine(gun, extra, ref err); }
}
