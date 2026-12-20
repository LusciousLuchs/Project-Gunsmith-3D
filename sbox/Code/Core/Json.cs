// JSON as the C++ game uses it (nlohmann::json): objects keep their keys sorted, numbers remember whether they were
// integers (signed or unsigned) or floats, reading a missing key through the indexer adds it (as nlohmann's non-const
// operator[] does), and get<T>() converts between number kinds the same way. Blueprints written by either game read in
// the other.
using System.Globalization;
using System.Text;

namespace PolyGun;

public sealed class JsonError : Exception { public JsonError(string m) : base(m) { } }

public sealed class Json : IEnumerable<Json> {
	public enum T { Null, Bool, Int, UInt, Float, String, Array, Object, Discarded }
	public T type { get; private set; }
	bool b; long i; ulong u; double f; string s;
	List<Json> arr;
	SortedDictionary<string, Json> obj;

	public Json() { type = T.Null; }
	public Json(bool v) { type = T.Bool; b = v; }
	public Json(int v) { type = T.Int; i = v; }
	public Json(long v) { type = T.Int; i = v; }
	public Json(uint v) { type = T.UInt; u = v; }
	public Json(ulong v) { type = T.UInt; u = v; }
	public Json(double v) { type = T.Float; f = v; }
	public Json(float v) { type = T.Float; f = v; }
	public Json(string v) { if (v == null) type = T.Null; else { type = T.String; s = v; } }
	public static implicit operator Json(bool v) => new Json(v);
	public static implicit operator Json(int v) => new Json(v);
	public static implicit operator Json(long v) => new Json(v);
	public static implicit operator Json(uint v) => new Json(v);
	public static implicit operator Json(ulong v) => new Json(v);
	public static implicit operator Json(double v) => new Json(v);
	public static implicit operator Json(float v) => new Json(v);
	public static implicit operator Json(string v) => new Json(v);

	public static Json array() => new Json { type = T.Array, arr = new List<Json>() };   // json::array()
	public static Json array(params Json[] items) { var j = array(); foreach (var x in items) j.arr.Add(x ?? new Json()); return j; }
	public static Json @object() => new Json { type = T.Object, obj = new SortedDictionary<string, Json>(StringComparer.Ordinal) };   // json::object()
	public static Json discarded() => new Json { type = T.Discarded };

	public bool is_null() => type == T.Null;
	public bool is_boolean() => type == T.Bool;
	public bool is_number() => type == T.Int || type == T.UInt || type == T.Float;
	public bool is_number_integer() => type == T.Int || type == T.UInt;
	public bool is_number_unsigned() => type == T.UInt;
	public bool is_number_float() => type == T.Float;
	public bool is_string() => type == T.String;
	public bool is_array() => type == T.Array;
	public bool is_object() => type == T.Object;
	public bool is_primitive() => type != T.Array && type != T.Object;
	public bool is_structured() => type == T.Array || type == T.Object;
	public bool is_discarded() => type == T.Discarded;

	public int size() => type == T.Array ? arr.Count : type == T.Object ? obj.Count : type == T.Null ? 0 : 1;
	public bool empty() => size() == 0;
	public bool contains(string key) => type == T.Object && obj.ContainsKey(key);
	public Json find(string key) => type == T.Object && obj.TryGetValue(key, out var v) ? v : null;   // null = end()
	public IEnumerable<string> keys() => type == T.Object ? obj.Keys : Enumerable.Empty<string>();
	public IEnumerable<KeyValuePair<string, Json>> items() => type == T.Object ? obj : Enumerable.Empty<KeyValuePair<string, Json>>();
	public void erase(string key) { if (type == T.Object) obj.Remove(key); }
	public void clear() { if (type == T.Array) arr.Clear(); else if (type == T.Object) obj.Clear(); }

	public IEnumerator<Json> GetEnumerator() {   // range-for: an array's items, an object's values
		if (type == T.Array) return arr.GetEnumerator();
		if (type == T.Object) return obj.Values.GetEnumerator();
		return Enumerable.Empty<Json>().GetEnumerator();
	}
	System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

	public Json this[string key] {
		get {
			if (type == T.Null) { type = T.Object; obj = new SortedDictionary<string, Json>(StringComparer.Ordinal); }
			if (type != T.Object) throw new JsonError("cannot use operator[] with a string argument with " + typeName());
			if (!obj.TryGetValue(key, out var v)) { v = new Json(); obj[key] = v; }
			return v;
		}
		set {
			if (type == T.Null) { type = T.Object; obj = new SortedDictionary<string, Json>(StringComparer.Ordinal); }
			if (type != T.Object) throw new JsonError("cannot use operator[] with a string argument with " + typeName());
			obj[key] = value ?? new Json();
		}
	}
	public Json this[int idx] {
		get {
			if (type == T.Null) { type = T.Array; arr = new List<Json>(); }
			if (type != T.Array) throw new JsonError("cannot use operator[] with a numeric argument with " + typeName());
			while (arr.Count <= idx) arr.Add(new Json());
			return arr[idx];
		}
		set {
			if (type == T.Null) { type = T.Array; arr = new List<Json>(); }
			if (type != T.Array) throw new JsonError("cannot use operator[] with a numeric argument with " + typeName());
			while (arr.Count <= idx) arr.Add(new Json());
			arr[idx] = value ?? new Json();
		}
	}
	public Json at(string key) { var v = find(key); if (v == null) throw new JsonError("key '" + key + "' not found"); return v; }
	public Json at(int idx) { if (type != T.Array || idx < 0 || idx >= arr.Count) throw new JsonError("array index out of range"); return arr[idx]; }
	public void push_back(Json v) {
		if (type == T.Null) { type = T.Array; arr = new List<Json>(); }
		if (type != T.Array) throw new JsonError("cannot use push_back() with " + typeName());
		arr.Add(v ?? new Json());
	}
	public Json back() => arr[arr.Count - 1];

	public string typeName() => type switch {
		T.Null => "null", T.Bool => "boolean", T.Int or T.UInt or T.Float => "number", T.String => "string",
		T.Array => "array", T.Object => "object", _ => "discarded"
	};

	// ---------------------------------------------------------------- get<T>()
	public double getDouble() => type switch {
		T.Int => i, T.UInt => u, T.Float => f,
		_ => throw new JsonError("type must be number, but is " + typeName())
	};
	public long getLong() => type switch {
		T.Int => i, T.UInt => (long)u, T.Float => (long)f,
		_ => throw new JsonError("type must be number, but is " + typeName())
	};
	// (int, unsigned and float also take true/false as 1/0, as nlohmann's do; double, int64 and uint64 don't)
	public int getInt() => type switch {
		T.Int => (int)i, T.UInt => (int)u, T.Float => (int)f, T.Bool => b ? 1 : 0,
		_ => throw new JsonError("type must be number, but is " + typeName())
	};
	public uint getUInt() => type switch {
		T.Int => (uint)i, T.UInt => (uint)u, T.Float => (uint)(long)f, T.Bool => b ? 1u : 0u,
		_ => throw new JsonError("type must be number, but is " + typeName())
	};
	public ulong getULong() => type switch {
		T.Int => (ulong)i, T.UInt => u, T.Float => (ulong)(long)f,
		_ => throw new JsonError("type must be number, but is " + typeName())
	};
	public float getFloat() => type switch {
		T.Int => i, T.UInt => u, T.Float => (float)f, T.Bool => b ? 1f : 0f,
		_ => throw new JsonError("type must be number, but is " + typeName())
	};
	public bool getBool() => type == T.Bool ? b : throw new JsonError("type must be boolean, but is " + typeName());
	public string getString() => type == T.String ? s : throw new JsonError("type must be string, but is " + typeName());
	public X get<X>() {
		object o;
		if (typeof(X) == typeof(double)) o = getDouble();
		else if (typeof(X) == typeof(int)) o = getInt();
		else if (typeof(X) == typeof(bool)) o = getBool();
		else if (typeof(X) == typeof(string)) o = getString();
		else if (typeof(X) == typeof(uint)) o = getUInt();
		else if (typeof(X) == typeof(float)) o = getFloat();
		else if (typeof(X) == typeof(long)) o = getLong();
		else if (typeof(X) == typeof(ulong)) o = getULong();
		else if (typeof(X) == typeof(Json)) o = this;
		else throw new JsonError("get<" + typeof(X).Name + "> isn't supported");
		return (X)o;
	}
	// j.value(key, def): the value if it's there (throws on a wrong type, null included, as nlohmann's does)
	public X value<X>(string key, X def) {
		var v = find(key);
		if (v == null) return def;
		return v.get<X>();
	}

	// ---------------------------------------------------------------- copying
	public Json Clone() {
		var j = new Json { type = type, b = b, i = i, u = u, f = f, s = s };
		if (type == T.Array) { j.arr = new List<Json>(arr.Count); foreach (var x in arr) j.arr.Add(x.Clone()); }
		if (type == T.Object) { j.obj = new SortedDictionary<string, Json>(StringComparer.Ordinal); foreach (var kv in obj) j.obj[kv.Key] = kv.Value.Clone(); }
		return j;
	}
	public bool equals(Json o) {   // ==, by value (a float 1.0 equals an integer 1, as nlohmann's does)
		if (o == null) return false;
		if (is_number() && o.is_number()) {
			if (type == T.Float || o.type == T.Float) return getDouble() == o.getDouble();
			if (type == T.UInt || o.type == T.UInt) return getULong() == o.getULong() && (type != T.Int || i >= 0) && (o.type != T.Int || o.i >= 0);
			return i == o.i;
		}
		if (type != o.type) return false;
		switch (type) {
			case T.Null: case T.Discarded: return true;
			case T.Bool: return b == o.b;
			case T.String: return s == o.s;
			case T.Array:
				if (arr.Count != o.arr.Count) return false;
				for (int k = 0; k < arr.Count; k++) if (!arr[k].equals(o.arr[k])) return false;
				return true;
			case T.Object:
				if (obj.Count != o.obj.Count) return false;
				foreach (var kv in obj) if (!o.obj.TryGetValue(kv.Key, out var w) || !kv.Value.equals(w)) return false;
				return true;
		}
		return false;
	}

	// ---------------------------------------------------------------- writing (dump)
	public string dump(int indent = -1) {
		var sb = new StringBuilder();
		write(sb, indent, 0);
		return sb.ToString();
	}
	public override string ToString() => dump();
	void write(StringBuilder sb, int indent, int depth) {
		switch (type) {
			case T.Null: case T.Discarded: sb.Append("null"); return;
			case T.Bool: sb.Append(b ? "true" : "false"); return;
			case T.Int: sb.Append(i.ToString(CultureInfo.InvariantCulture)); return;
			case T.UInt: sb.Append(u.ToString(CultureInfo.InvariantCulture)); return;
			case T.Float: sb.Append(numText(f)); return;
			case T.String: escape(sb, s); return;
			case T.Array:
				if (arr.Count == 0) { sb.Append("[]"); return; }
				sb.Append('[');
				for (int k = 0; k < arr.Count; k++) {
					if (k > 0) sb.Append(',');
					if (indent >= 0) { sb.Append('\n'); sb.Append(' ', indent * (depth + 1)); }
					arr[k].write(sb, indent, depth + 1);
				}
				if (indent >= 0) { sb.Append('\n'); sb.Append(' ', indent * depth); }
				sb.Append(']');
				return;
			case T.Object:
				if (obj.Count == 0) { sb.Append("{}"); return; }
				sb.Append('{');
				bool first = true;
				foreach (var kv in obj) {
					if (!first) sb.Append(',');
					first = false;
					if (indent >= 0) { sb.Append('\n'); sb.Append(' ', indent * (depth + 1)); }
					escape(sb, kv.Key);
					sb.Append(indent >= 0 ? ": " : ":");
					kv.Value.write(sb, indent, depth + 1);
				}
				if (indent >= 0) { sb.Append('\n'); sb.Append(' ', indent * depth); }
				sb.Append('}');
				return;
		}
	}
	static string numText(double v) {   // as nlohmann writes a float: the shortest text that reads back the same, with a ".0"
		if (double.IsNaN(v) || double.IsInfinity(v)) return "null";
		string t = v.ToString("R", CultureInfo.InvariantCulture);
		if (t.IndexOf('E') >= 0) {   // 1E-05 -> 1e-05, 1.5E+20 -> 1.5e+20
			int e = t.IndexOf('E');
			string m = t.Substring(0, e), x = t.Substring(e + 1);
			int xv = int.Parse(x, CultureInfo.InvariantCulture);
			return m + "e" + (xv < 0 ? "-" : "+") + Math.Abs(xv).ToString("00", CultureInfo.InvariantCulture);
		}
		if (t.IndexOf('.') < 0) t += ".0";
		return t;
	}
	static void escape(StringBuilder sb, string s) {
		sb.Append('"');
		foreach (char c in s) {
			switch (c) {
				case '"': sb.Append("\\\""); break;
				case '\\': sb.Append("\\\\"); break;
				case '\b': sb.Append("\\b"); break;
				case '\f': sb.Append("\\f"); break;
				case '\n': sb.Append("\\n"); break;
				case '\r': sb.Append("\\r"); break;
				case '\t': sb.Append("\\t"); break;
				default:
					if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
					else sb.Append(c);
					break;
			}
		}
		sb.Append('"');
	}

	// ---------------------------------------------------------------- reading (parse)
	// json::parse(text): throws JsonError on bad text; parse(text, false) gives a discarded value instead.
	public static Json parse(string text, bool allowExceptions = true) {
		try {
			var p = new Parser(text ?? "");
			p.ws();
			var v = p.value(0);
			p.ws();
			if (p.pos != p.t.Length) throw new JsonError("syntax error: unexpected text after the value at " + p.pos);
			return v;
		} catch (JsonError) {
			if (allowExceptions) throw;
			return discarded();
		}
	}
	sealed class Parser {
		public readonly string t; public int pos;
		public Parser(string s) { t = s; if (t.Length > 0 && t[0] == '\uFEFF') pos = 1; }
		public void ws() { while (pos < t.Length && (t[pos] == ' ' || t[pos] == '\t' || t[pos] == '\n' || t[pos] == '\r')) pos++; }
		JsonError err(string what) => new JsonError("syntax error at " + pos + ": " + what);
		public Json value(int depth) {
			if (depth > 512) throw err("nested too deeply");
			if (pos >= t.Length) throw err("unexpected end of input");
			char c = t[pos];
			if (c == '{') {
				pos++;
				var o = @object();
				ws();
				if (pos < t.Length && t[pos] == '}') { pos++; return o; }
				while (true) {
					ws();
					if (pos >= t.Length || t[pos] != '"') throw err("expected a key");
					string k = str();
					ws();
					if (pos >= t.Length || t[pos] != ':') throw err("expected ':'");
					pos++; ws();
					o.obj[k] = value(depth + 1);
					ws();
					if (pos < t.Length && t[pos] == ',') { pos++; continue; }
					if (pos < t.Length && t[pos] == '}') { pos++; return o; }
					throw err("expected ',' or '}'");
				}
			}
			if (c == '[') {
				pos++;
				var a = array();
				ws();
				if (pos < t.Length && t[pos] == ']') { pos++; return a; }
				while (true) {
					ws();
					a.arr.Add(value(depth + 1));
					ws();
					if (pos < t.Length && t[pos] == ',') { pos++; continue; }
					if (pos < t.Length && t[pos] == ']') { pos++; return a; }
					throw err("expected ',' or ']'");
				}
			}
			if (c == '"') return new Json(str());
			if (lit("true")) return new Json(true);
			if (lit("false")) return new Json(false);
			if (lit("null")) return new Json();
			if (c == '-' || c >= '0' && c <= '9') return num();
			throw err("unexpected character '" + c + "'");
		}
		bool lit(string w) {
			if (string.CompareOrdinal(t, pos, w, 0, w.Length) == 0) { pos += w.Length; return true; }
			return false;
		}
		Json num() {
			int st = pos;
			bool fl = false;
			if (t[pos] == '-') pos++;
			if (pos >= t.Length || !char.IsDigit(t[pos])) throw err("bad number");
			if (t[pos] == '0') pos++; else while (pos < t.Length && char.IsDigit(t[pos])) pos++;
			if (pos < t.Length && t[pos] == '.') { fl = true; pos++; if (pos >= t.Length || !char.IsDigit(t[pos])) throw err("bad number"); while (pos < t.Length && char.IsDigit(t[pos])) pos++; }
			if (pos < t.Length && (t[pos] == 'e' || t[pos] == 'E')) {
				fl = true; pos++;
				if (pos < t.Length && (t[pos] == '+' || t[pos] == '-')) pos++;
				if (pos >= t.Length || !char.IsDigit(t[pos])) throw err("bad number");
				while (pos < t.Length && char.IsDigit(t[pos])) pos++;
			}
			string s = t.Substring(st, pos - st);
			if (!fl) {
				if (s[0] == '-') { if (long.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long l)) return new Json(l); }
				else if (ulong.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out ulong uv)) return uv <= long.MaxValue ? new Json((long)uv) { type = T.UInt, u = uv } : new Json(uv);
			}
			return new Json(double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture));
		}
		string str() {
			pos++;   // "
			var sb = new StringBuilder();
			while (true) {
				if (pos >= t.Length) throw err("unterminated string");
				char c = t[pos++];
				if (c == '"') return sb.ToString();
				if (c == '\\') {
					if (pos >= t.Length) throw err("bad escape");
					char e = t[pos++];
					switch (e) {
						case '"': sb.Append('"'); break;
						case '\\': sb.Append('\\'); break;
						case '/': sb.Append('/'); break;
						case 'b': sb.Append('\b'); break;
						case 'f': sb.Append('\f'); break;
						case 'n': sb.Append('\n'); break;
						case 'r': sb.Append('\r'); break;
						case 't': sb.Append('\t'); break;
						case 'u':
							if (pos + 4 > t.Length) throw err("bad \\u escape");
							sb.Append((char)int.Parse(t.Substring(pos, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
							pos += 4;
							break;
						default: throw err("bad escape");
					}
				} else if (c < 0x20) throw err("control character in a string");
				else sb.Append(c);
			}
		}
	}
}

public static partial class G {
	// The C++ files' `opt<T>(j, "key", def)`: the value when it's there and of a type that converts, else def.
	public static X opt<X>(Json j, string k, X def) {
		var v = j?.find(k);
		if (v == null || v.is_null()) return def;
		try { return v.get<X>(); } catch (JsonError) { return def; }
	}
	public static Json v2j(V2 v) => Json.array(v.x, v.y);
	public static V2 j2v(Json j) {
		var v = new V2();
		if (j != null && j.is_array() && j.size() >= 2) { v.x = j[0].getDouble(); v.y = j[1].getDouble(); }
		return v;
	}
}
