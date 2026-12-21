// Typed numbers (app/units.cpp parseQ): a number, a fraction ("3/8"), a whole number and a fraction ("1 1/2"), sums
// and differences ("12 + 0.5"), each with an optional unit. Lengths come back in mm and masses in grams; a number with
// no unit is taken as shown. Lengths are shown in mm, cm, dm, m (or each by its size) or inches: the dock's mm | in
// switch (ui/common.cpp unitsSwitch), saved with the settings.
namespace PolyGun;

public static class Units {
	static double Scale(string u) {
		switch (u.ToLowerInvariant()) {
			case "": return 1;
			case "mm": return 1;
			case "cm": return 10;
			case "dm": return 100;
			case "m": return 1000;
			case "in": case "inch": case "inches": case "\"": return 25.4;
			case "ft": case "feet": case "foot": case "'": return 304.8;
			case "thou": case "mil": return 0.0254;
			case "g": return 1;
			case "kg": return 1000;
			case "gr": return 0.06479891;
			case "oz": return 28.349523;
			case "lb": case "lbs": return 453.59237;
			case "deg": case "\u00b0": case "%": case "s": case "ms": return 1;
			default: return 0;
		}
	}
	// ---------------------------------------------------------------- how lengths are shown (app/units.cpp)
	public static bool imperial;           // CFG.units: inches
	public static int metricLen = 0;       // CFG.metricLen: 0 mm, 1 cm, 2 dm, 3 m, 4 each by its size
	static readonly string[] LEN_NAME = { "mm", "cm", "dm", "m" };
	static readonly double[] LEN_MM = { 1, 10, 100, 1000 };
	static readonly int[] LEN_DEC = { 1, 2, 3, 4 };
	public static string MetricLenName(int i) => i >= 0 && i < 4 ? LEN_NAME[i] : "auto";
	static int LenUnit(double mm = 0) {
		if (metricLen < 4) return Math.Clamp(metricLen, 0, 3);
		double a = Math.Abs(mm);
		return a < 100 ? 0 : a < 1000 ? 1 : 3;
	}
	public static double ToDisp(double mm) => imperial ? mm / 25.4 : mm / LEN_MM[LenUnit()];
	public static double FromDisp(double v) => imperial ? v * 25.4 : v * LEN_MM[LenUnit()];
	public static string LenName => imperial ? "in" : LEN_NAME[LenUnit()];
	public static int LenDecimals => imperial ? 3 : LEN_DEC[LenUnit()];
	// a length as the panels show it ("12.5 mm", "0.492 in", "1.25 cm"; by size: each in its own unit)
	public static string Len(double mm, int dec = -1) {
		var ci = System.Globalization.CultureInfo.InvariantCulture;
		if (!imperial) {
			int u = LenUnit(mm);
			int d = dec >= 0 ? Math.Max(0, dec - (int)Math.Round(Math.Log10(LEN_MM[LenUnit()])) + (int)Math.Round(Math.Log10(LEN_MM[u]))) : LEN_DEC[u];
			return (mm / LEN_MM[u]).ToString("F" + d, ci) + " " + LEN_NAME[u];
		}
		return (mm / 25.4).ToString("F" + (dec >= 0 ? dec : 3), ci) + " in";
	}
	// the nearest 32nd of an inch ("3/8\"", "~1 1/16\"" when rounded)
	public static string FracInch(double mm) {
		double inch = Math.Abs(mm) / 25.4;
		long n = (long)Math.Round(inch * 32), whole = n / 32, r = n % 32;
		int den = 32;
		while (r != 0 && r % 2 == 0) { r /= 2; den /= 2; }
		string sg = (Math.Abs(inch * 32 - Math.Round(inch * 32)) > 0.01 ? "~" : "") + (mm < 0 && n != 0 ? "-" : "");
		if (r == 0) return sg + whole + "\"";
		if (whole == 0) return sg + r + "/" + den + "\"";
		return sg + whole + " " + r + "/" + den + "\"";
	}
	// a length as it's typed back into a box: an exact 32nd of an inch as a fraction (always when inches are shown; with
	// mm unless it's also a round number of mm), else the shown unit with its zeros trimmed
	public static string Typed(double mm, int dec = -1) {
		bool roundMM = Math.Abs(mm * 100 - Math.Round(mm * 100)) < 1e-6;
		if (mm > 0 && (imperial || !roundMM)) {
			double inch = mm / 25.4;
			foreach (int den in new[] { 1, 2, 4, 8, 16, 32 }) {
				double n = inch * den;
				if (Math.Abs(n - Math.Round(n)) >= 1e-6) continue;
				long w = (long)Math.Round(n);
				if (den > 1 && w % 2 == 0) continue;
				if (den == 1) return w + " in";
				if (w >= den) return (w / den) + " " + (w % den) + "/" + den + " in";
				return w + "/" + den + " in";
			}
		}
		double shown = ToDisp(mm);
		string un = LenName;
		int dd = dec >= 0 ? dec : LenDecimals + 2;
		if (!imperial && metricLen == 4) { int u = LenUnit(mm); shown = mm / LEN_MM[u]; un = LEN_NAME[u]; dd = LEN_DEC[u] + 2; }
		string s = shown.ToString("F" + dd, System.Globalization.CultureInfo.InvariantCulture);
		if (s.Contains('.')) s = s.TrimEnd('0').TrimEnd('.');
		return s + " " + un;
	}
	// a typed length: any units, a number alone in the shown unit
	public static bool TryParseLen(string text, out double mm) => TryParse(text, out mm, FromDisp(1));
	// Im.Num's lengths: a C format ending in " mm" ("%.1f mm") is shown in the chosen unit with as many decimals as
	// that unit wants (the original's numFieldU); typed numbers without a unit are in it too
	public static bool IsLenFmt(string fmt) => fmt != null && fmt.EndsWith(" mm", StringComparison.Ordinal) && fmt.StartsWith("%", StringComparison.Ordinal);
	public static string LenShown(string fmt, double mm) {
		if (!imperial && metricLen == 0) return null;   // (mm: the panel's own format)
		int dec = 1;
		int dot = fmt.IndexOf('.');
		if (dot >= 0 && dot + 1 < fmt.Length && char.IsDigit(fmt[dot + 1])) dec = fmt[dot + 1] - '0';
		if (imperial) return (mm / 25.4).ToString("F" + Math.Min(4, dec + 2), System.Globalization.CultureInfo.InvariantCulture) + " in";
		return Len(mm, dec);
	}

	public static bool TryParse(string text, out double result) => TryParse(text, out result, 1);
	public static bool TryParse(string text, out double result, double bare) {
		result = 0;
		if (text == null) return false;
		string s = text.Trim();
		int p = 0;
		void Ws() { while (p < s.Length && (s[p] == ' ' || s[p] == '\t')) p++; }
		bool Number(out double v) {
			v = 0;
			int st = p;
			while (p < s.Length && (char.IsDigit(s[p]) || s[p] == '.')) p++;
			if (p == st) return false;
			if (!double.TryParse(s.Substring(st, p - st), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) return false;
			return true;
		}
		bool Term(out double v) {   // a number, a fraction, or a whole number and a fraction
			if (!Number(out v)) return false;
			if (p < s.Length && s[p] == '/') {
				p++;
				if (!Number(out double b) || b == 0) return false;
				v /= b; return true;
			}
			int save = p;
			Ws();
			if (p < s.Length && char.IsDigit(s[p])) {   // "1 1/2"
				int st = p;
				if (Number(out double n) && p < s.Length && s[p] == '/') {
					p++;
					if (Number(out double b) && b != 0) { v += n / b; return true; }
				}
				p = st;
			}
			p = save;
			return true;
		}
		double total = 0, sign = 1;
		int terms = 0;
		Ws();
		while (p < s.Length) {
			if (s[p] == '+') { p++; Ws(); sign = 1; continue; }
			if (s[p] == '-' && terms > 0) { p++; Ws(); sign = -1; continue; }
			bool neg = false;
			if (s[p] == '-') { neg = true; p++; }
			if (!Term(out double v)) return false;
			if (neg) v = -v;
			Ws();
			int us = p;
			while (p < s.Length && (char.IsLetter(s[p]) || s[p] == '"' || s[p] == '\'' || s[p] == '\u00b0' || s[p] == '%')) p++;
			string un = s.Substring(us, p - us);
			double k = un == "" ? bare : Scale(un);
			if (k == 0) return false;
			total += sign * v * k;
			sign = 1;
			terms++;
			Ws();
		}
		if (terms == 0) return false;
		result = total;
		return true;
	}
}
