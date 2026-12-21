// Gunsmith3D - places in the US for career mode (places.hpp, places.cpp): real cities (their state and a real ZIP code),
// each state's taxes, a rough outline of the lower 48 for a map to pick a spot on, and made-up street addresses and ID
// numbers (never in a real Social Security or licence format). No graphics.
//
// (C#: the C++ hands several draws to one snprintf; GCC evaluates a call's arguments from the last to the first, so
// the draws are taken here in that order, into locals, to give the same text.)
namespace PolyGun;

public static partial class places {

	public partial struct City {
		public string name; public string state; public string zip; public double lat, lon;
		public City(string name, string state, string zip, double lat, double lon) { this.name = name; this.state = state; this.zip = zip; this.lat = lat; this.lon = lon; }
	}
	public partial struct StateTax {   // percent: sales tax, tax on business profit
		public string state; public double sales, business;
		public StateTax(string state, double sales, double business) { this.state = state; this.sales = sales; this.business = business; }
	}
	public const double FEDERAL_TAX = 21;   // percent of profit

	public static List<City> cities() {
		// real cities and one of each's real ZIP codes; latitude and longitude for the map
		return L.cities ??= new List<City> {
			new City("Austin", "TX", "78705", 30.27, -97.74), new City("Houston", "TX", "77002", 29.76, -95.37), new City("Dallas", "TX", "75201", 32.78, -96.80),
			new City("San Antonio", "TX", "78205", 29.42, -98.49), new City("El Paso", "TX", "79901", 31.76, -106.49), new City("Amarillo", "TX", "79101", 35.22, -101.83),
			new City("Phoenix", "AZ", "85004", 33.45, -112.07), new City("Tucson", "AZ", "85701", 32.22, -110.97), new City("Flagstaff", "AZ", "86001", 35.20, -111.65),
			new City("Albuquerque", "NM", "87102", 35.08, -106.65), new City("Las Vegas", "NV", "89101", 36.17, -115.14), new City("Reno", "NV", "89501", 39.53, -119.81),
			new City("Los Angeles", "CA", "90012", 34.05, -118.24), new City("San Diego", "CA", "92101", 32.72, -117.16), new City("Sacramento", "CA", "95814", 38.58, -121.49),
			new City("Fresno", "CA", "93721", 36.74, -119.79), new City("Portland", "OR", "97204", 45.52, -122.68), new City("Bend", "OR", "97701", 44.06, -121.31),
			new City("Seattle", "WA", "98101", 47.61, -122.33), new City("Spokane", "WA", "99201", 47.66, -117.43), new City("Boise", "ID", "83702", 43.62, -116.20),
			new City("Salt Lake City", "UT", "84101", 40.76, -111.89), new City("Denver", "CO", "80202", 39.74, -104.99), new City("Colorado Springs", "CO", "80903", 38.83, -104.82),
			new City("Cheyenne", "WY", "82001", 41.14, -104.82), new City("Casper", "WY", "82601", 42.85, -106.31), new City("Billings", "MT", "59101", 45.78, -108.50),
			new City("Missoula", "MT", "59802", 46.87, -113.99), new City("Fargo", "ND", "58102", 46.88, -96.79), new City("Sioux Falls", "SD", "57104", 43.54, -96.73),
			new City("Omaha", "NE", "68102", 41.26, -95.93), new City("Wichita", "KS", "67202", 37.69, -97.34), new City("Oklahoma City", "OK", "73102", 35.47, -97.52),
			new City("Tulsa", "OK", "74103", 36.15, -95.99), new City("Minneapolis", "MN", "55401", 44.98, -93.27), new City("Duluth", "MN", "55802", 46.79, -92.10),
			new City("Des Moines", "IA", "50309", 41.59, -93.62), new City("Kansas City", "MO", "64106", 39.10, -94.58), new City("St. Louis", "MO", "63101", 38.63, -90.20),
			new City("Little Rock", "AR", "72201", 34.75, -92.29), new City("Shreveport", "LA", "71101", 32.53, -93.75), new City("New Orleans", "LA", "70112", 29.95, -90.07),
			new City("Jackson", "MS", "39201", 32.30, -90.18), new City("Birmingham", "AL", "35203", 33.52, -86.80), new City("Mobile", "AL", "36602", 30.69, -88.04),
			new City("Nashville", "TN", "37201", 36.16, -86.78), new City("Knoxville", "TN", "37902", 35.96, -83.92), new City("Memphis", "TN", "38103", 35.15, -90.05),
			new City("Louisville", "KY", "40202", 38.25, -85.76), new City("Paducah", "KY", "42001", 37.08, -88.60), new City("Chicago", "IL", "60602", 41.88, -87.63),
			new City("Peoria", "IL", "61602", 40.69, -89.59), new City("Milwaukee", "WI", "53202", 43.04, -87.91), new City("Green Bay", "WI", "54301", 44.51, -88.01),
			new City("Detroit", "MI", "48226", 42.33, -83.05), new City("Grand Rapids", "MI", "49503", 42.96, -85.67), new City("Indianapolis", "IN", "46204", 39.77, -86.16),
			new City("Columbus", "OH", "43215", 39.96, -83.00), new City("Cleveland", "OH", "44113", 41.50, -81.69), new City("Pittsburgh", "PA", "15222", 40.44, -80.00),
			new City("Erie", "PA", "16501", 42.13, -80.09), new City("Philadelphia", "PA", "19107", 39.95, -75.16), new City("Buffalo", "NY", "14202", 42.89, -78.88),
			new City("Albany", "NY", "12207", 42.65, -73.76), new City("Burlington", "VT", "05401", 44.48, -73.21), new City("Bangor", "ME", "04401", 44.80, -68.77),
			new City("Portland", "ME", "04101", 43.66, -70.26), new City("Concord", "NH", "03301", 43.21, -71.54), new City("Hartford", "CT", "06103", 41.76, -72.67),
			new City("Richmond", "VA", "23219", 37.54, -77.44), new City("Roanoke", "VA", "24011", 37.27, -79.94), new City("Charleston", "WV", "25301", 38.35, -81.63),
			new City("Raleigh", "NC", "27601", 35.78, -78.64), new City("Charlotte", "NC", "28202", 35.23, -80.84), new City("Asheville", "NC", "28801", 35.60, -82.55),
			new City("Columbia", "SC", "29201", 34.00, -81.03), new City("Atlanta", "GA", "30303", 33.75, -84.39), new City("Savannah", "GA", "31401", 32.08, -81.09),
			new City("Jacksonville", "FL", "32202", 30.33, -81.66), new City("Tampa", "FL", "33602", 27.95, -82.46), new City("Miami", "FL", "33130", 25.77, -80.20),
			new City("Tallahassee", "FL", "32301", 30.44, -84.28), new City("Pensacola", "FL", "32502", 30.42, -87.22), new City("Baltimore", "MD", "21202", 39.29, -76.61),
		};
	}
	public static int nearestCity(double lat, double lon) {
		int best = 0; double bd = 1e18;
		var c = cities();
		for (int i = 0; i < c.Count; i++) {
			double dx = (c[i].lon - lon) * Math.Cos(lat * 3.14159265358979 / 180), dy = c[i].lat - lat, d = dx * dx + dy * dy;
			if (d < bd) { bd = d; best = i; }
		}
		return best;
	}
	public static int cityByName(string name, string state) {   // -1 if not listed
		var c = cities();
		for (int i = 0; i < c.Count; i++) if (name == c[i].name && state == c[i].state) return i;
		return -1;
	}

	public static StateTax stateTax(string s) {
		// sales tax (state and a typical local share) and tax on a business's profit, percent: close to the real ones
		var t = L.taxes ??= new List<StateTax> {
			new StateTax("TX", 8.2, 0), new StateTax("AZ", 8.4, 4.9), new StateTax("NM", 7.6, 5.9), new StateTax("NV", 8.2, 0), new StateTax("CA", 8.8, 8.8), new StateTax("OR", 0, 7.6), new StateTax("WA", 9.4, 0),
			new StateTax("ID", 6.0, 5.8), new StateTax("UT", 7.2, 4.65), new StateTax("CO", 7.8, 4.4), new StateTax("WY", 5.4, 0), new StateTax("MT", 0, 6.75), new StateTax("ND", 7.0, 4.3), new StateTax("SD", 6.1, 0),
			new StateTax("NE", 6.9, 5.8), new StateTax("KS", 8.7, 7.0), new StateTax("OK", 9.0, 4.0), new StateTax("MN", 8.0, 9.8), new StateTax("IA", 6.9, 5.5), new StateTax("MO", 8.4, 4.0), new StateTax("AR", 9.5, 4.3),
			new StateTax("LA", 9.6, 7.5), new StateTax("MS", 7.1, 5.0), new StateTax("AL", 9.3, 6.5), new StateTax("TN", 9.6, 6.5), new StateTax("KY", 6.0, 5.0), new StateTax("IL", 8.9, 9.5), new StateTax("WI", 5.7, 7.9),
			new StateTax("MI", 6.0, 6.0), new StateTax("IN", 7.0, 4.9), new StateTax("OH", 7.2, 0), new StateTax("PA", 6.3, 8.99), new StateTax("NY", 8.5, 7.25), new StateTax("VT", 6.4, 8.5), new StateTax("ME", 5.5, 8.9),
			new StateTax("NH", 0, 7.5), new StateTax("CT", 6.35, 7.5), new StateTax("VA", 5.8, 6.0), new StateTax("WV", 6.6, 6.5), new StateTax("NC", 7.0, 2.5), new StateTax("SC", 7.5, 5.0), new StateTax("GA", 7.4, 5.75),
			new StateTax("FL", 7.0, 5.5), new StateTax("MD", 6.0, 8.25)};
		foreach (var x in t) if (s == x.state) return x;
		return new StateTax("", 7.0, 5.0);
	}

	// the lower 48's outline (lon, lat pairs, clockwise from the north-west), rough: for drawing a map to click on
	public static List<(double, double)> usOutline() {
		return L.outline ??= new List<(double, double)> {
			(-124.7, 48.4), (-123.0, 49.0), (-95.2, 49.0), (-95.2, 49.4), (-94.8, 48.7), (-89.6, 48.0), (-84.6, 46.5), (-82.4, 45.2),
			(-82.4, 42.9), (-83.0, 42.0), (-79.0, 43.3), (-76.3, 44.2), (-74.9, 45.0), (-71.5, 45.0), (-70.0, 46.7), (-69.2, 47.4),
			(-67.8, 47.1), (-67.0, 44.8), (-70.0, 43.7), (-70.6, 42.6), (-70.0, 41.8), (-71.9, 41.3), (-74.0, 40.6), (-74.0, 39.0),
			(-75.5, 38.4), (-76.0, 37.0), (-75.5, 35.3), (-77.9, 33.9), (-79.2, 33.2), (-81.0, 32.0), (-81.4, 30.4), (-80.0, 26.8),
			(-80.4, 25.2), (-81.8, 25.9), (-82.8, 27.9), (-83.0, 29.1), (-84.3, 30.0), (-86.5, 30.4), (-89.0, 30.3), (-89.6, 29.2),
			(-91.5, 29.4), (-93.8, 29.7), (-95.0, 29.2), (-97.2, 27.6), (-97.4, 26.0), (-99.1, 26.4), (-101.4, 29.8), (-103.1, 29.0),
			(-104.6, 29.6), (-106.5, 31.8), (-108.2, 31.8), (-111.1, 31.3), (-114.8, 32.5), (-117.1, 32.5), (-118.5, 34.0), (-120.6, 34.6),
			(-121.9, 36.6), (-122.5, 37.8), (-123.8, 39.4), (-124.2, 41.0), (-124.5, 42.8), (-124.0, 46.2), (-124.7, 48.4)};
	}

	// a made-up street address in a city ("4127 Copperfield Ln, Austin, TX 78705"); `seed` picks it, the same each time.
	// suite: a unit number (a strip-mall store, an office)
	public static string streetLine(uint seed, bool suite = false) {   // just "4127 Copperfield Ln"
		// made-up street names: a first part, sometimes a second, and a kind of street; or a numbered street
		ulong s = (ulong)seed * 2654435761UL + 77;   // Draw r{...}
		int r(int n) { s = L.mix(s); return (int)(s % (ulong)n); }
		string b;
		int num = 100 + r(9800);
		if (r(9) == 0) {   // a numbered street
			int n = 2 + r(98);
			string sfx = (n % 100 >= 11 && n % 100 <= 13) ? "th" : n % 10 == 1 ? "st" : n % 10 == 2 ? "nd" : n % 10 == 3 ? "rd" : "th";
			string kind = r(2) != 0 ? "St" : "Ave";   // (GCC: the last argument first)
			string dir = L.D[r(8)];
			b = L.buf(sprintf("%d %s%d%s %s", num, dir, n, sfx, kind), 128);
		} else {
			string a = L.A[r(L.A.Length)];
			string bb = L.B[r(L.B.Length)];
			string k = L.K[r(L.K.Length)];
			b = L.buf(sprintf("%d %s%s%s %s", num, L.D[r(8)], a, bb, k), 128);
		}
		string st = b;
		if (suite) { st += L.buf(sprintf(", Ste %d", 100 + r(30) * 2 + (r(4) == 0 ? 100 : 0)), 24); }   // (GCC: left to right inside an expression)
		return st;
	}
	public static string cityLine(int city) {   // "Austin, TX 78705"
		var c = cities();
		if (city < 0 || city >= c.Count) city = 0;
		return c[city].name + ", " + c[city].state + " " + c[city].zip;
	}
	public static string address(uint seed, int city, bool suite = false) { return streetLine(seed, suite) + ", " + cityLine(city); }

	// a made-up driver's licence number in a format no real state uses: two letters, a dash, seven digits, a letter
	public static string licenceNumber(uint seed) {
		ulong s = (ulong)seed * 0x632BE59BD9B4E019UL + 5;
		int r(int n) { s = L.mix(s); return (int)(s % (ulong)n); }
		// (GCC: the arguments from the last to the first)
		int d = 'A' + r(26), c = r(10000000), b2 = 'A' + r(26), a = 'A' + r(26);
		return L.buf(sprintf("%c%c-%07d-%c", a, b2, c, d), 32);
	}
	// a made-up customer number for the background check's form (not a Social Security number): "C-" and three groups
	public static string transferNumber(uint seed) {
		ulong s = (ulong)seed * 0x8CB92BA72F3D8DD7UL + 11;
		int r(int n) { s = L.mix(s); return (int)(s % (ulong)n); }
		// (GCC: the arguments from the last to the first)
		int d = r(1000), c = 'A' + r(26), b2 = r(100), a = r(10000);
		return L.buf(sprintf("C-%04d-%02d%c-%03d", a, b2, c, d), 32);
	}
}

file static class L {
	public static List<places.City> cities;               // (cities()'s static list)
	public static List<places.StateTax> taxes;           // (stateTax()'s static list)
	public static List<(double, double)> outline;        // (usOutline()'s static list)
	public static ulong mix(ulong z) {
		z += 0x9E3779B97F4A7C15UL;
		z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL; z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
		return z ^ (z >> 31);
	}
	// snprintf into a char[n]: at most n - 1 characters
	public static string buf(string s, int n) => s.Length > n - 1 ? s.Substring(0, n - 1) : s;
	public static readonly string[] A = {"Willow", "Copper", "Harlan", "Birch", "Cedar", "Juniper", "Sable", "Orchard", "Mesa", "Prairie", "Granite",
	                                     "Larkspur", "Hawthorne", "Redstone", "Fox", "Mill", "Quarry", "Kestrel", "Ashby", "Calloway", "Pemberton",
	                                     "Delmar", "Bramble", "Saddle", "Wicker", "Tamarack", "Sorrel", "Briar", "Lantern", "Haverford", "Gilmore",
	                                     "Ridgeback", "Thistle", "Coldwater", "Sumner", "Carrow", "Ellery", "Winslow", "Bexley", "Marlow", "Dunmore",
	                                     "Fallow", "Greer", "Holloway", "Ivory", "Kettle", "Linden", "Mercer", "Nettle", "Oakhurst", "Penrose",
	                                     "Rowan", "Shale", "Tolliver", "Upton", "Vesper", "Wren", "Yarrow", "Alder", "Beacon", "Cutler", "Drover"};
	public static readonly string[] B = {"", "", "", "field", "wood", "creek", "view", "stone", "brook", "ridge", "haven", "gate", "crest", "ford", "dale", "wick"};
	public static readonly string[] K = {"St", "Ave", "Rd", "Ln", "Dr", "Blvd", "Way", "Ct", "Pkwy", "Trl", "Pl", "Cir", "Loop", "Pass", "Row"};
	public static readonly string[] D = {"", "", "", "", "N ", "S ", "E ", "W "};
}
