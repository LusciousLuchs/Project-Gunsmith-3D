// Stubs for the functions fitting.hpp declares (Fitting.Types.cs has its types). Each is replaced by its translation
// from fitting.cpp, which then removes the stub here. The signatures are the contract.
namespace PolyGun;

public static partial class fit {
	public partial record class Xf {
		// P3 apply(P3 p, P3 spot) const;
		public P3 apply(P3 p, P3 spot) { throw new NotImplementedException("Xf.apply"); }
		// P3 unapply(P3 g, P3 spot) const;   // back into the attachment's own mm
		public P3 unapply(P3 g, P3 spot) { throw new NotImplementedException("Xf.unapply"); }
		// P3 dir(P3 v) const;                // a direction
		public P3 dir(P3 v) { throw new NotImplementedException("Xf.dir"); }
	}

	public partial record class Site {
		// std::string key() const;     // names it in a loadout: "g:rail:<part>", "a2:pt:<part>:0"
		public string key() { throw new NotImplementedException("Site.key"); }
	}

	// ---------------------------------------------------------------- fitting.cpp
	// Every place to mount things: the gun's, then each fitted adapter's
	// std::vector<Site> sites(const Design& gun, const std::vector<Item>& items);
	public static List<Site> sites(Design gun, List<Item> items) { throw new NotImplementedException("sites"); }
	// How the attachment sits on the site (rails: with its clamp's middle `along` the rail)
	// Xf place(const Design& att, const Site& s, double along);
	public static Xf place(Design att, Site s, double along) { throw new NotImplementedException("place"); }
	// "" if the attachment may go there; else why not, in game words. `skipItem`: an item being moved (left out of the checks)
	// std::string check(const Design& gun, const std::vector<Item>& items, const Design& att, const Site& s, double along, int skipItem = -1);
	public static string check(Design gun, List<Item> items, Design att, Site s, double along, int skipItem = -1) { throw new NotImplementedException("check"); }
	// the nearest slot middle on a rail to `along`
	// double snapAlong(const Site& s, double along);
	public static double snapAlong(Site s, double along) { throw new NotImplementedException("snapAlong"); }
	// Picatinny matches Picatinny; point kinds match ignoring case and spaces at the ends
	// bool kindsMatch(const std::string& a, const std::string& b);
	public static bool kindsMatch(string a, string b) { throw new NotImplementedException("kindsMatch"); }

	// Extended magazines (0.10.6, the owner's: "an alternate magazine, longer, more rounds, fitted as an upgrade like the
	// other attachments"): an attachment with job "magazine" holds a magazine part; fitted at a gun's magazine site, it
	// takes the place of the gun's own magazine (its top round where the old one's was), for the physics, spares and all.
	// int gunMagazine(const Design& gun);   // the gun's removable magazine (one held by a magazine well), else -1
	public static int gunMagazine(Design gun) { throw new NotImplementedException("gunMagazine"); }
	// the gun's magazine as an attachment, holding `extra` more rounds (longer: refitted, or stretched if drawn by hand)
	// Design makeExtendedMagazine(const Design& gun, int extra, std::string* err = nullptr);
	// (err written only when it fails; the form without it is in Fitting.Types.cs)
	public static Design makeExtendedMagazine(Design gun, int extra, ref string err) { throw new NotImplementedException("makeExtendedMagazine"); }
	// the gun with the attachment's magazine in place of its own (part `part`); "" or why not
	// std::string swapMagazine(Design& gun, const Design& att, const std::string& part);   (gun changed in place)
	public static string swapMagazine(Design gun, Design att, string part) { throw new NotImplementedException("swapMagazine"); }
	// every fitted extended magazine swapped in (for the simulation's copy of the gun)
	// void applyMagazines(Design& gun, const std::vector<Item>& items);   (gun changed in place)
	public static void applyMagazines(Design gun, List<Item> items) { throw new NotImplementedException("applyMagazines"); }

	// Loadouts: which attachments go where on which gun, saved apart from the gun (its blueprint is never changed)
	// std::string loadoutToJson(const std::string& gun, const std::vector<Item>& items);
	public static string loadoutToJson(string gun, List<Item> items) { throw new NotImplementedException("loadoutToJson"); }
	// bool loadoutFromJson(const std::string& text, std::string& gun, std::vector<LoadoutEntry>& out);
	// (gun written only when it reads; out cleared and filled)
	public static bool loadoutFromJson(string text, ref string gun, List<LoadoutEntry> @out) { throw new NotImplementedException("loadoutFromJson"); }
}
