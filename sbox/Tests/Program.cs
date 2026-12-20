// Checks for the core game code built outside s&box. Run: dotnet run -c Release [group]
using System.IO;
using PolyGun;

sealed class DiskFiles : IFiles {   // the checks read and write real files
	public string read(string p) => File.Exists(p) ? File.ReadAllText(p) : null;
	public bool write(string p, string t) { try { var d = Path.GetDirectoryName(p); if (!string.IsNullOrEmpty(d)) Directory.CreateDirectory(d); File.WriteAllText(p, t); return true; } catch (Exception) { return false; } }
	public byte[] readBytes(string p) => File.Exists(p) ? File.ReadAllBytes(p) : null;
	public bool writeBytes(string p, byte[] b) { try { File.WriteAllBytes(p, b); return true; } catch (Exception) { return false; } }
	public bool exists(string p) => File.Exists(p) || Directory.Exists(p);
	public bool isDir(string p) => Directory.Exists(p);
	public bool makeDirs(string p) { try { Directory.CreateDirectory(p); return true; } catch (Exception) { return false; } }
	public bool remove(string p) { try { if (File.Exists(p)) File.Delete(p); else if (Directory.Exists(p)) Directory.Delete(p); return true; } catch (Exception) { return false; } }
	public bool rename(string a, string b) { try { File.Move(a, b, true); return true; } catch (Exception) { return false; } }
	public List<string> list(string d, string ext) => Directory.Exists(d) ? Directory.GetFiles(d).Select(Path.GetFileName).Where(n => ext == "" || n.EndsWith(ext, StringComparison.Ordinal)).OrderBy(n => n, StringComparer.Ordinal).ToList() : new List<string>();
	public List<string> dirs(string d) => Directory.Exists(d) ? Directory.GetDirectories(d).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToList() : new List<string>();
}

static partial class Checks {
	public static int failures;
	public static void CHECK(bool ok, string what) {
		if (!ok) { failures++; Console.WriteLine("FAIL: " + what); }
		else Console.WriteLine("ok:   " + what);
	}
	static int Main(string[] args) {
		G.files = new DiskFiles();
		if (args.Length > 0 && args[0] == "ref") return RefMain(args);
		string only = args.Length > 0 ? args[0] : "";
		if (only == "" || only == "base") BaseChecks();
		Console.WriteLine(failures > 0 ? $"\n{failures} check(s) failed" : "\nAll checks passed");
		return failures > 0 ? 1 : 0;
	}
	static void BaseChecks() {
		CHECK(sprintf("%.1f mm", 2.25) == "2.3" + " mm" || sprintf("%.1f mm", 2.25) == "2.2 mm", "printf %.1f");
		CHECK(sprintf("%5.2f|%-4d|%04d|%s|%x|%g|%g|%g", 3.14159, 7, 42, "ab", 255, 0.0001, 123456789.0, 2.5) == " 3.14|7   |0042|ab|ff|0.0001|1.23457e+08|2.5", "printf mix: " + sprintf("%5.2f|%-4d|%04d|%s|%x|%g|%g|%g", 3.14159, 7, 42, "ab", 255, 0.0001, 123456789.0, 2.5));
		CHECK(sprintf("%e", 12345.678) == "1.234568e+04", "printf %e: " + sprintf("%e", 12345.678));
		CHECK(round(2.5) == 3 && round(-2.5) == -3 && clamp(5.0, 6.0, 1.0) == 6.0, "round and clamp as C++");
		var m = new Mt19937(42);
		uint first = m.next();
		CHECK(first == 1608637542u, "mt19937(42) first number " + first);
		var j = Json.parse("{\"b\":[1,2.5,-3],\"a\":{\"x\":true,\"s\":\"q\\n\"},\"u\":2955947775}");
		CHECK(j.dump() == "{\"a\":{\"s\":\"q\\n\",\"x\":true},\"b\":[1,2.5,-3],\"u\":2955947775}", "json round trip: " + j.dump());
		CHECK(opt<uint>(j, "u", 0u) == 2955947775u && opt<int>(j["b"][1].is_number() ? j : j, "zz", 7) == 7 && j["b"][1].getInt() == 2, "json numbers");
		CHECK(Json.parse("{bad", false).is_discarded(), "json bad text discarded");
		var p = Json.@object(); p["k"] = 1.0; p["l"] = Json.array(1, 2);
		CHECK(p.dump(2) == "{\n  \"k\": 1.0,\n  \"l\": [\n    1,\n    2\n  ]\n}", "json pretty: " + p.dump(2));
	}
}
