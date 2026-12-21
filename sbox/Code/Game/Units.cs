// Typed numbers (app/units.cpp parseQ): a number, a fraction ("3/8"), a whole number and a fraction ("1 1/2"), sums
// and differences ("12 + 0.5"), each with an optional unit. Lengths come back in mm and masses in grams; a number with
// no unit is taken as shown. (The original's inch/metric display switch isn't ported yet: the panels show mm.)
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
	public static bool TryParse(string text, out double result) {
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
			double k = Scale(s.Substring(us, p - us));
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
