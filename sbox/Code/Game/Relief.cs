// Finish relief and shine, made the way s&box's standard shader reads them (the original's bump path: gfx.cpp setBump,
// usertex.cpp heightTexture). The shader takes one "Normal" texture per material: a hemi-octahedral tangent-space normal
// in red and green, and a roughness in blue that it raises to the material's RoughnessScaleFactor. So each finish's bumps
// (from its height picture, textures/finishes/<id>_h.png, or the picture's brightness for the owner's three and the
// player's own pictures, as the original) and its rougher hollows are packed here into that texture at run time, and the
// material's exponent takes the packed BASE to the part's own roughness. A part with no picture gets a flat 1x1 one, so
// its roughness comes out right too. Anything that can't be read leaves the finish flat, never broken.
using Sandbox;

namespace PolyGun;

public static class Relief {
	public const float BASE = 0.2f;        // the packed roughness where a finish is level: BASE^Exponent(r) = r
	public const float MIN_ROUGH = 0.04f;  // (the shader's exponent runs 0..2, and 0.2^2 = 0.04: the shiniest a part can be)
	public const int MAX_SIZE = 512;

	// the material's RoughnessScaleFactor for a part this rough
	public static float Exponent(float rough) => MathF.Log(Math.Clamp(rough, MIN_ROUGH, 1f)) / MathF.Log(BASE);

	// (tools/embed_textures.py RELIEF) how deep each finish is, as a share of one picture's width, at the Relief slider's
	// middle (0.5); a player's picture 0.0015 (usertex.cpp heightTexture)
	static readonly Dictionary<string, float> RELIEF = new() {
		{"stained_wood", 0.0008f}, {"black_polymer", 0.004f}, {"blued_steel", 0.0004f},
		{"grain_straight", 0.001f}, {"grain_wavy", 0.001f}, {"grain_cathedral", 0.001f}, {"grain_burl", 0.0012f},
		{"grain_quartersawn", 0.001f}, {"grain_curly", 0.001f}, {"grain_flame", 0.001f}, {"grain_knotty", 0.0012f}, {"grain_fine", 0.0008f},
		{"brushed_metal", 0.0004f}, {"stippled_polymer", 0.005f}, {"pebbled_grain", 0.005f},
		{"metal_polished", 0.0001f}, {"metal_bead_blasted", 0.0008f}, {"metal_parkerized", 0.001f}, {"metal_cerakote", 0.0004f},
		{"metal_turned", 0.0004f}, {"metal_flycut", 0.0002f}, {"metal_jeweled", 0.0003f}, {"metal_knurled", 0.016f},
		{"metal_damascus", 0.0004f}, {"metal_case_hardened", 0.0001f}, {"metal_hammered", 0.007f}, {"metal_cast", 0.0035f},
		{"metal_diamond_plate", 0.015f},
		{"poly_matte", 0.0003f}, {"poly_sand", 0.002f}, {"poly_grip_tape", 0.006f}, {"poly_checkered", 0.0125f}, {"poly_hex", 0.01f},
		{"poly_carbon", 0.001f}, {"poly_serrated", 0.0125f}, {"poly_dimpled", 0.01f},
		{"rubber_matte", 0.001f}, {"rubber_ribbed", 0.025f}, {"rubber_waffle", 0.024f}, {"rubber_cobble", 0.016f},
		{"rubber_diamond", 0.016f}, {"rubber_honeycomb", 0.016f}, {"rubber_dots", 0.012f},
	};
	const float PLAYER_RELIEF = 0.0015f;
	public static float DepthOf(string file) {
		if (file != null && file.StartsWith("builtin:", StringComparison.Ordinal) && RELIEF.TryGetValue(file.Substring(8), out var r)) return r;
		return PLAYER_RELIEF;
	}

	// ---------------------------------------------------------------- packing (no s&box needed: checked in GameRun)
	const float OCT = 1.00392163f;   // (the shader's HemiOctahedron: d = (r + g - OCT, r - g))
	static byte Byte(float v) => (byte)Math.Clamp((int)MathF.Round(v * 255f), 0, 255);
	// a tangent-space normal (z out of the surface) as the shader's red and green
	public static (byte r, byte g) Encode(float x, float y, float z) {
		float s = MathF.Abs(x) + MathF.Abs(y) + MathF.Max(z, 0);
		if (s < 1e-9f) return (128, 128);
		float px = x / s, py = y / s;
		return (Byte((px + py + OCT) * 0.5f), Byte((px - py + OCT) * 0.5f));
	}
	// what the shader makes of them (standard.shader HemiOctahedron)
	public static (float x, float y, float z) Decode(byte r, byte g) {
		float fr = r / 255f, fg = g / 255f, dx = fr + fg - OCT, dy = fr - fg, dz = 1 - MathF.Abs(dx) - MathF.Abs(dy);
		float l = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
		return l > 1e-9f ? (dx / l, dy / l, dz / l) : (0, 0, 1);
	}
	// the packed blue for a texel this rough on a part of roughness `rough` (the shader raises it to Exponent(rough))
	public static byte PackRough(float texelRough, float rough) {
		float e = Exponent(rough);
		if (e < 1e-4f) return Byte(BASE);
		return Byte(MathF.Pow(Math.Clamp(texelRough, MIN_ROUGH, 1f), 1f / e));
	}
	// The texture's bytes, every mip level (RGBA, rows from v 0). h: n x n heights 0..1 (n a power of two, wrapping),
	// depth: the height as a share of the picture's width, rough: the part's roughness, roughVar: how much rougher the
	// hollows are than the tops (the original's hR = (0.5 - h) roughVar). x along increasing u, y along increasing v
	// (down the picture: the shader's "positive Y down", with the tangents Models.FromMesh gives), so the bumps come out
	// raised.
	public static byte[] Pack(float[] h, int n, float depth, float rough, float roughVar) {
		int levels = 1, total = 0;
		for (int s = n; s > 1; s >>= 1) levels++;
		for (int l = 0, s = n; l < levels; l++, s = Math.Max(1, s >> 1)) total += s * s * 4;
		var o = new byte[total];
		float k = depth * n * 0.5f;   // (central differences, in heights per picture width)
		for (int y = 0; y < n; y++) {
			int yu = (y + n - 1) % n, yd = (y + 1) % n;
			for (int x = 0; x < n; x++) {
				int xl = (x + n - 1) % n, xr = (x + 1) % n;
				float sx = -k * (h[y * n + xr] - h[y * n + xl]), sy = -k * (h[yd * n + x] - h[yu * n + x]);
				float l = MathF.Sqrt(sx * sx + sy * sy + 1);
				var (r, g) = Encode(sx / l, sy / l, 1 / l);
				int i = (y * n + x) * 4;
				o[i] = r; o[i + 1] = g;
				o[i + 2] = PackRough(rough + (0.5f - h[y * n + x]) * roughVar, rough);
				o[i + 3] = 255;
			}
		}
		// the smaller levels: each the average of four
		int at = 0;
		for (int s = n; s > 1; s >>= 1) {
			int t = s >> 1, next = at + s * s * 4;
			for (int y = 0; y < t; y++)
				for (int x = 0; x < t; x++)
					for (int c = 0; c < 4; c++) {
						int a = at + ((2 * y) * s + 2 * x) * 4 + c, b = a + s * 4;
						o[next + (y * t + x) * 4 + c] = (byte)((o[a] + o[a + 4] + o[b] + o[b + 4] + 2) >> 2);
					}
			at = next;
		}
		return o;
	}

	// a grey picture (rows of w x hh, 0..255 brightness) resampled to n x n (bilinear, wrapping)
	public static float[] Resample(float[] g, int w, int hh, int n) {
		var o = new float[n * n];
		for (int y = 0; y < n; y++) {
			float fy = (y + 0.5f) * hh / n - 0.5f;
			int y0 = (int)MathF.Floor(fy); float ty = fy - y0;
			int ya = ((y0 % hh) + hh) % hh, yb = (ya + 1) % hh;
			for (int x = 0; x < n; x++) {
				float fx = (x + 0.5f) * w / n - 0.5f;
				int x0 = (int)MathF.Floor(fx); float tx = fx - x0;
				int xa = ((x0 % w) + w) % w, xb = (xa + 1) % w;
				float top = g[ya * w + xa] * (1 - tx) + g[ya * w + xb] * tx, bot = g[yb * w + xa] * (1 - tx) + g[yb * w + xb] * tx;
				o[y * n + x] = top * (1 - ty) + bot * ty;
			}
		}
		return o;
	}
	// a height from a picture's brightness (usertex.cpp heightTexture): blurred 3x3, stretched 1st..99th hundredths to 0..1
	public static float[] FromBrightness(float[] g, int n) {
		var b = new float[n * n];
		for (int y = 0; y < n; y++)
			for (int x = 0; x < n; x++) {
				float s = 0;
				for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) s += g[((y + dy + n) % n) * n + (x + dx + n) % n];
				b[y * n + x] = s / 9f;
			}
		var sorted = new float[b.Length];
		Array.Copy(b, sorted, b.Length);
		Array.Sort(sorted);
		float lo = sorted[(int)(0.01f * (sorted.Length - 1))], hi = sorted[(int)(0.99f * (sorted.Length - 1))];
		float span = MathF.Max(hi - lo, 1e-3f);
		for (int i = 0; i < b.Length; i++) b[i] = Math.Clamp((b[i] - lo) / span, 0f, 1f);
		return b;
	}
	public static int SizeFor(int w, int h) {
		int n = 1;
		while (n * 2 <= Math.Min(Math.Min(w, h), MAX_SIZE)) n *= 2;
		return n;
	}

	// ---------------------------------------------------------------- s&box side
	static readonly Dictionary<string, (float[] h, int n)> heights = new();
	static readonly Dictionary<string, Texture> made = new();
	static Texture flat;
	// level, no relief: the roughness exactly the part's own
	public static Texture Flat => flat ??= Make(new byte[] { 128, 128, Byte(BASE), 255 }, 1, "polygun_relief_flat");

	static Texture Make(byte[] data, int n, string name) {
		try { return Texture.Create(n, n).WithName(name).WithMips().WithData(data).Finish(); }
		catch (Exception) { return null; }
	}
	// a picture file's pixels as brightness 0..255 (rows from the top), or null
	static float[] Grey(BaseFileSystem fs, string path, out int w, out int h) {
		w = h = 0;
		if (fs == null || !fs.FileExists(path)) return null;
		using var bm = Bitmap.CreateFromBytes(fs.ReadAllBytes(path).ToArray());
		if (bm == null || bm.Width < 2 || bm.Height < 2) return null;
		var px = bm.GetPixels32();
		w = bm.Width; h = bm.Height;
		if (px == null || px.Length < w * h) return null;
		var g = new float[w * h];
		for (int i = 0; i < g.Length; i++) g[i] = 0.299f * px[i].r + 0.587f * px[i].g + 0.114f * px[i].b;
		return g;
	}
	static (float[] h, int n) Heights(string file) {
		if (heights.TryGetValue(file, out var got)) return got;
		(float[] h, int n) r = (null, 0);
		try {
			bool builtin = file.StartsWith("builtin:", StringComparison.Ordinal);
			string id = builtin ? file.Substring(8) : null;
			int w = 0, hh = 0;
			var g = builtin ? Grey(FileSystem.Mounted, "textures/finishes/" + id + "_h.png", out w, out hh) : null;
			if (g != null) {   // a finish's own height picture (already 0..1 from its 1st to 99th hundredths)
				int n = SizeFor(w, hh);
				var s = Resample(g, w, hh, n);
				for (int i = 0; i < s.Length; i++) s[i] /= 255f;
				r = (s, n);
			} else {
				g = builtin ? Grey(FileSystem.Mounted, "textures/finishes/" + id + ".jpg", out w, out hh)
					: Grey(FileSystem.Data, Looks.TEXTURES + "/" + file, out w, out hh);
				if (g != null) { int n = SizeFor(w, hh); r = (FromBrightness(Resample(g, w, hh, n), n), n); }
			}
		} catch (Exception) { r = (null, 0); }
		heights[file] = r;
		return r;
	}

	// The Normal texture for a part with this picture, Relief slider (BodyDef::bump) and roughness. Flat without a
	// picture or relief; null only if s&box couldn't make a texture at all (the material keeps its own then).
	public static Texture For(string file, double bump, float rough) {
		if (string.IsNullOrEmpty(file) || bump < 0.005) return Flat;
		string key = sprintf("%s|%.2f|%.2f", file, bump, rough);
		if (made.TryGetValue(key, out var t)) return t;
		var (h, n) = Heights(file);
		if (h == null || n < 2) t = Flat;
		else {
			float depth = DepthOf(file) * (float)(bump / 0.5), roughVar = 0.3f * MathF.Min(1f, (float)bump * 2);
			t = Make(Pack(h, n, depth, rough, roughVar), n, "polygun_relief") ?? Flat;
		}
		if (made.Count > 64) made.Clear();
		made[key] = t;
		return t;
	}
}
