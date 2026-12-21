// A map of the US to pick a city on (usmap.cpp): the lower 48's outline (places' usOutline) and a dot per city; the
// city under the mouse names itself ("Austin, TX 78705"), a click picks it, the picked one is bigger, orange and named.
// Used for a new career's home garage and for placing or buying a property. The map is a picture made once on the CPU
// (sea, the land filled a row at a time, its outline); the dots are small panels on it.
using Sandbox;
using Sandbox.UI;

namespace PolyGun;

public sealed class UsMapPanel : Panel {
	const double LON0 = -125.5, LON1 = -66.0, LAT0 = 24.0, LAT1 = 50.0;
	static readonly double K = Math.Cos(38.0 * Math.PI / 180);
	static Texture picture;
	public static readonly Dictionary<string, UsMapPanel> Made = new();   // (each map by its id: the checks click them)
	public readonly float width, height;
	public int city = -1;
	bool changed;
	readonly List<Panel> dots = new();
	readonly Label name;
	const string CSS = @"
UsMapPanel { position: relative; flex-shrink: 0; border-radius: 6px; background-color: #1a222c; background-size: cover; }
UsMapPanel .ushit { position: absolute; width: 18px; height: 18px; margin-left: -9px; margin-top: -9px; justify-content: center; align-items: center; pointer-events: all; }
UsMapPanel .usdot { width: 6px; height: 6px; border-radius: 3px; background-color: #d2dce6c8; }
UsMapPanel .ushit:hover .usdot { width: 9px; height: 9px; border-radius: 5px; background-color: #fff0c8; }
UsMapPanel .ushit.on .usdot { width: 11px; height: 11px; border-radius: 6px; background-color: #ffc446; }
UsMapPanel .hidden { display: none; }
UsMapPanel .usname { position: absolute; color: #ffdc8c; font-size: 13px; white-space: nowrap; pointer-events: none; }
";
	public UsMapPanel(string id, float width = 620) {
		StyleSheet.Parse(CSS);
		this.width = width;
		height = (float)(width * (LAT1 - LAT0) / ((LON1 - LON0) * K));
		if (Style != null) { Style.Width = Length.Pixels(width); Style.Height = Length.Pixels(height); Style.BackgroundImage = picture ??= Make(); }
		var cs = places.cities();
		for (int i = 0; i < cs.Count; i++) {
			int k = i;
			var hit = AddChild(new TilePanel(() => Pick(k)));
			hit.AddClass("ushit");
			hit.AddChild(new Panel(hit, "usdot"));
			hit.Tooltip = sprintf("%s, %s %s", cs[i].name, cs[i].state, cs[i].zip);
			var p = At(cs[i].lon, cs[i].lat);
			if (hit.Style != null) { hit.Style.Left = Length.Pixels(p.x); hit.Style.Top = Length.Pixels(p.y); }
			dots.Add(hit);
		}
		name = AddChild(new Label("", "usname"));
		Show();
		Made[id] = this;
	}
	Vector2 At(double lon, double lat) => new((float)((lon - LON0) / (LON1 - LON0)) * width, (float)((LAT1 - lat) / (LAT1 - LAT0)) * height);

	// a click on a city (the checks call it as the mouse would)
	public void Pick(int i) {
		if (i < 0 || i >= places.cities().Count) return;
		city = i; changed = true;
		Show();
	}
	// each frame: the caller's city shown, and true (with it set) when one was clicked since
	public bool Take(ref int c) {
		if (changed) { changed = false; c = city; Show(); return true; }
		if (c != city) { city = c; Show(); }
		return false;
	}
	void Show() {
		var cs = places.cities();
		for (int i = 0; i < dots.Count; i++) dots[i].SetClass("on", i == city);
		bool on = city >= 0 && city < cs.Count;
		name.SetClass("hidden", !on);
		if (!on) return;
		string t = cs[city].name + ", " + cs[city].state;
		if (name.Text != t) name.Text = t;
		var p = At(cs[city].lon, cs[city].lat);
		if (name.Style != null) { name.Style.Left = Length.Pixels(p.x + 8); name.Style.Top = Length.Pixels(p.y - 8); }
	}
	public string PickedName => city >= 0 && city < places.cities().Count ? places.cities()[city].name + ", " + places.cities()[city].state : "";

	// ---------------------------------------------------------------- the picture: sea, land, its outline (twice the panel's size)
	const int S = 2, W0 = 620;
	static Texture Make() {
		int w = W0 * S, h = (int)(W0 * (LAT1 - LAT0) / ((LON1 - LON0) * K)) * S;
		var px = new byte[w * h * 4];
		void Put(int x, int y, int r, int g, int b, float a = 1) {
			if (x < 0 || y < 0 || x >= w || y >= h) return;
			int i = (y * w + x) * 4;
			px[i] = (byte)(px[i] + (r - px[i]) * a); px[i + 1] = (byte)(px[i + 1] + (g - px[i + 1]) * a); px[i + 2] = (byte)(px[i + 2] + (b - px[i + 2]) * a); px[i + 3] = 255;
		}
		for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) Put(x, y, 26, 34, 44);
		var pts = new List<(float x, float y)>();
		foreach (var (lon, lat) in places.usOutline()) pts.Add(((float)((lon - LON0) / (LON1 - LON0)) * w, (float)((LAT1 - lat) / (LAT1 - LAT0)) * h));
		// (the outline isn't convex: filled a row of pixels at a time, between where the row crosses it)
		var xs = new List<float>();
		for (int y = 0; y < h; y++) {
			float yy = y + 0.5f;
			xs.Clear();
			for (int i = 0; i + 1 < pts.Count; i++) {
				var (ax, ay) = pts[i]; var (bx, by) = pts[i + 1];
				if ((ay <= yy) != (by <= yy)) xs.Add(ax + (yy - ay) / (by - ay) * (bx - ax));
			}
			xs.Sort();
			for (int i = 0; i + 1 < xs.Count; i += 2)
				for (int x = (int)MathF.Round(xs[i]); x < (int)MathF.Round(xs[i + 1]); x++) Put(x, y, 62, 78, 64);
		}
		// the outline, 1.5 px wide (closed)
		float rad = 0.75f * S;
		for (int i = 0; i < pts.Count; i++) {
			var (ax, ay) = pts[i]; var (bx, by) = pts[(i + 1) % pts.Count];
			float len = MathF.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
			int n = Math.Max(1, (int)(len * 2));
			for (int s = 0; s <= n; s++) {
				float cx = ax + (bx - ax) * s / n, cy = ay + (by - ay) * s / n;
				for (int y = (int)(cy - rad - 1); y <= (int)(cy + rad + 1); y++)
					for (int x = (int)(cx - rad - 1); x <= (int)(cx + rad + 1); x++) {
						float d = MathF.Sqrt((x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy));
						float a = clamp(rad + 0.5f - d, 0.0f, 1.0f);
						if (a > 0) Put(x, y, 150, 175, 150, a);
					}
			}
		}
		try { return Texture.Create(w, h).WithName("usmap").WithData(px).Finish(); }
		catch (Exception) { return null; }
	}
}
