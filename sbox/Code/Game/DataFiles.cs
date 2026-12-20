// The core's files (blueprints, rounds, loadouts) in the game's own data folder: s&box lets a game read and write only
// there (FileSystem.Data, under s&box's data folder for this game). Paths are '/'-separated and relative to it.
using Sandbox;

namespace PolyGun;

public sealed class DataFiles : IFiles {
	static BaseFileSystem fs => FileSystem.Data;
	static string fix(string p) => (p ?? "").Replace('\\', '/');
	public string read(string p) { try { return fs.FileExists(fix(p)) ? fs.ReadAllText(fix(p)) : null; } catch (Exception) { return null; } }
	public bool write(string p, string t) {
		try {
			p = fix(p);
			int s = p.LastIndexOf('/');
			if (s > 0) fs.CreateDirectory(p.Substring(0, s));
			fs.WriteAllText(p, t);
			return true;
		} catch (Exception) { return false; }
	}
	public byte[] readBytes(string p) { try { return fs.FileExists(fix(p)) ? fs.ReadAllBytes(fix(p)).ToArray() : null; } catch (Exception) { return null; } }
	public bool writeBytes(string p, byte[] b) {
		try {
			p = fix(p);
			int s = p.LastIndexOf('/');
			if (s > 0) fs.CreateDirectory(p.Substring(0, s));
			fs.WriteAllBytes(p, b);
			return true;
		} catch (Exception) { return false; }
	}
	public bool exists(string p) => fs.FileExists(fix(p)) || fs.DirectoryExists(fix(p));
	public bool isDir(string p) => fs.DirectoryExists(fix(p));
	public bool makeDirs(string p) { try { fs.CreateDirectory(fix(p)); return true; } catch (Exception) { return false; } }
	public bool remove(string p) {
		try {
			p = fix(p);
			if (fs.FileExists(p)) fs.DeleteFile(p);
			else if (fs.DirectoryExists(p)) fs.DeleteDirectory(p);
			return true;
		} catch (Exception) { return false; }
	}
	public bool rename(string a, string b) {   // (no rename here: copy, then delete)
		var t = readBytes(a);
		if (t == null || !writeBytes(b, t)) return false;
		return remove(a);
	}
	public List<string> list(string d, string ext) {
		if (!fs.DirectoryExists(fix(d))) return new List<string>();
		var r = fs.FindFile(fix(d), "*").Where(n => ext == "" || n.EndsWith(ext, StringComparison.Ordinal)).ToList();
		r.Sort(StringComparer.Ordinal);
		return r;
	}
	public List<string> dirs(string d) {
		if (!fs.DirectoryExists(fix(d))) return new List<string>();
		var r = fs.FindDirectory(fix(d)).ToList();
		r.Sort(StringComparer.Ordinal);
		return r;
	}
	// Where a folder is on this computer (to tell the player where to copy their blueprints), or "" if not on disk.
	public static string whereOnDisk(string p) { try { return fs.GetFullPath(fix(p)) ?? ""; } catch (Exception) { return ""; } }
}
