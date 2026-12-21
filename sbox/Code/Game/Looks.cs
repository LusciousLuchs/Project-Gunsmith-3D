// How a part looks: what it's made of (how metallic and how rough: gfx.cpp setSurfaceFor), the finish picture laid on
// it (the original's built-in finishes, copied into textures/finishes, or the player's own from Textures in the data
// folder), see-through parts and glowing ones. One material per look, copied at run time from three plain ones
// (materials/polygun/part, part_clear, part_glow); the part's colour is the renderer's tint, as before. The finish's
// relief and the part's roughness go in through its Normal texture (Relief.cs): s&box raises the texture's blue to the
// material's RoughnessScaleFactor, so that's an exponent here, not a scale.
// Not yet: the rust and grime pictures (wornTexture): a worn part only goes rough and dull here.
using Sandbox;

namespace PolyGun;

public static class Looks {
	// the built-in finishes: id (saved as "builtin:<id>"), name, a natural size for one repeat (mm), group
	public static readonly (string id, string name, double scale, string group)[] FINISHES = {
		("stained_wood", "Stained wood", 160, "Wood"),
		("black_polymer", "Black polymer (stippled)", 40, "Polymer"),
		("blued_steel", "Blued steel", 120, "Metal"),
		("grain_straight", "Wood: straight grain", 120, "Wood"),
		("grain_wavy", "Wood: wavy grain", 120, "Wood"),
		("grain_cathedral", "Wood: cathedral grain", 140, "Wood"),
		("grain_burl", "Wood: burl", 100, "Wood"),
		("grain_quartersawn", "Wood: quartersawn", 120, "Wood"),
		("grain_curly", "Wood: curly (tiger stripe)", 110, "Wood"),
		("grain_flame", "Wood: flame", 110, "Wood"),
		("grain_knotty", "Wood: knotty", 160, "Wood"),
		("grain_fine", "Wood: fine grain", 100, "Wood"),
		("brushed_metal", "Brushed metal", 80, "Metal"),
		("stippled_polymer", "Stippled (any colour)", 30, "Polymer"),
		("pebbled_grain", "Pebbled / leather grain", 40, "Rubber"),
		("metal_polished", "Polished", 120, "Metal"),
		("metal_bead_blasted", "Bead blasted", 40, "Metal"),
		("metal_parkerized", "Parkerized (phosphate)", 40, "Metal"),
		("metal_cerakote", "Cerakote (sprayed)", 60, "Metal"),
		("metal_turned", "Lathe turned", 60, "Metal"),
		("metal_flycut", "Machined (fly-cut)", 80, "Metal"),
		("metal_jeweled", "Jeweled (engine turned)", 50, "Metal"),
		("metal_knurled", "Knurled", 25, "Metal"),
		("metal_damascus", "Damascus", 90, "Metal"),
		("metal_case_hardened", "Case hardened", 90, "Metal"),
		("metal_hammered", "Hammered", 70, "Metal"),
		("metal_cast", "Sand cast", 60, "Metal"),
		("metal_diamond_plate", "Diamond plate", 80, "Metal"),
		("poly_matte", "Matte", 50, "Polymer"),
		("poly_sand", "Sand texture", 40, "Polymer"),
		("poly_grip_tape", "Grip tape", 40, "Polymer"),
		("poly_checkered", "Checkered", 40, "Polymer"),
		("poly_hex", "Hex pattern", 50, "Polymer"),
		("poly_carbon", "Carbon fibre", 50, "Polymer"),
		("poly_serrated", "Serrated", 40, "Polymer"),
		("poly_dimpled", "Dimpled", 40, "Polymer"),
		("rubber_matte", "Soft rubber", 50, "Rubber"),
		("rubber_ribbed", "Ribbed (recoil pad)", 60, "Rubber"),
		("rubber_waffle", "Waffle", 50, "Rubber"),
		("rubber_cobble", "Cobblestone", 50, "Rubber"),
		("rubber_diamond", "Diamond grip", 50, "Rubber"),
		("rubber_honeycomb", "Honeycomb", 50, "Rubber"),
		("rubber_dots", "Raised dots", 50, "Rubber"),
	};
	public const string TEXTURES = "Textures";   // the player's own pictures, in the data folder
	public static string FinishName(string file) {
		if (string.IsNullOrEmpty(file)) return "None";
		foreach (var f in FINISHES) if ("builtin:" + f.id == file) return f.name;
		return file;
	}
	public static double FinishScale(string file) {
		foreach (var f in FINISHES) if ("builtin:" + f.id == file) return f.scale;
		return 40;
	}

	// gfx.cpp setSurfaceFor: how metallic and how rough each material looks, and rust and grime taking the shine off
	static readonly (string id, float metal, float rough)[] SURF = {
		("", 0.7f, 0.4f), ("steel", 0.7f, 0.4f), ("iron", 0.85f, 0.55f), ("brass", 1f, 0.28f), ("aluminum", 0.95f, 0.42f),
		("alloy", 0.95f, 0.4f), ("wood", 0f, 0.62f), ("polymer", 0f, 0.5f), ("rubber", 0f, 0.9f), ("glass", 0f, 0.06f), ("clear", 0f, 0.1f),
		("copper", 1f, 0.3f), ("bronze", 1f, 0.36f), ("gunmetal", 0.9f, 0.42f) };
	static readonly float[] CUT = { 0.8f, 0.55f, 0.4f, 0f, 0f, 0f };
	public static (float metal, float rough) Surface(string material, double wear) {
		float metal = 0, rough = 0.55f;
		foreach (var t in SURF) if ((material ?? "") == t.id) { metal = t.metal; rough = t.rough; break; }
		if (wear > 0) {
			metal *= 1 - CUT[wearKind(material ?? "")] * (float)wear;
			rough += (0.9f - rough) * 0.7f * (float)wear;
		}
		return (metal, rough);
	}

	// ---------------------------------------------------------------- materials
	static Material baseSolid, baseClear, baseGlow;
	static readonly Dictionary<string, Material> made = new();
	static readonly Dictionary<string, Texture> pictures = new();

	static Material Base(int kind) {
		if (kind == 1) return baseClear ??= Material.Load("materials/polygun/part_clear.vmat");
		if (kind == 2) return baseGlow ??= Material.Load("materials/polygun/part_glow.vmat");
		return baseSolid ??= Material.Load("materials/polygun/part.vmat");
	}
	public static Material Clear => Base(1);   // (see-through things that aren't parts: the Pose mannequin's shoulder pocket)
	public static Texture Picture(string file) {
		if (string.IsNullOrEmpty(file)) return null;
		if (pictures.TryGetValue(file, out var t)) return t;
		try {
			if (file.StartsWith("builtin:", StringComparison.Ordinal)) t = Texture.Load("textures/finishes/" + file.Substring(8) + ".jpg", false);
			else t = Texture.LoadFromFileSystem(TEXTURES + "/" + file, FileSystem.Data, false);
		} catch (Exception) { t = null; }
		pictures[file] = t;
		return t;
	}

	// the material a part is drawn with (null: the model's own plain one)
	public static Material For(BodyDef b) {
		int kind = b.glows && !b.magazine ? 2 : b.opacity < 0.99 ? 1 : 0;
		var (metal, rough) = Surface(b.material, b.wear);
		string pic = b.texture ?? "";
		double bump = pic == "" ? 0 : Math.Round(b.bump, 2);
		string key = sprintf("%d|%.2f|%.2f|%s|%.2f", kind, metal, rough, pic, bump);
		if (made.TryGetValue(key, out var m)) return m;
		m = Make(kind, metal, rough, pic, bump);
		made[key] = m;
		return m;
	}
	// a plain shiny surface with no picture (the rounds' brass and lead, a shotshell's hull)
	public static Material Shine(float metal, float rough) {
		string key = sprintf("s|%.2f|%.2f", metal, rough);
		if (made.TryGetValue(key, out var m)) return m;
		m = Make(0, metal, rough, "", 0);
		made[key] = m;
		return m;
	}
	static Material Make(int kind, float metal, float rough, string pic, double bump) {
		var bm = Base(kind);
		if (bm == null) return null;
		try {
			var m = bm.CreateCopy();
			if (m == null) return bm;
			m.Set("g_flMetalness", metal);
			m.Set("g_flRoughnessScaleFactor", Relief.Exponent(rough));
			var t = Picture(pic);
			if (t != null) m.Set("Color", t);
			var n = Relief.For(t != null ? pic : "", bump, rough);
			if (n != null) m.Set("Normal", n);
			return m;
		} catch (Exception) { return bm; }
	}
	// the tint: the part's colour, its glow colour when it glows, and how solid it looks in the alpha
	public static Color Tint(BodyDef b) {
		if (b.glows && !b.magazine) return Models.Rgba(b.glowColor);
		Color c = Models.Hex(b.color, Color.FromBytes(142, 154, 180));
		return new Color(c.r, c.g, c.b, (float)Math.Clamp(b.opacity, 0.05, 1));
	}
}
