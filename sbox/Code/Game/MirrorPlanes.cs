// Mirror planes (0.10.9, panel_build.cpp planesEditor and the plane helpers): planes saved with the gun, at an X, a Y or
// a Z, that parts are mirrored over from their Part tab (the Mirror block). The Parts tab lists them: each shown or
// hidden, moved by typing where it is (the parts mirrored over it come along), removed; new ones on any axis. The view
// draws them (Workshop.PanelDraw.cs), and the one just picked in the panel brightly for a moment.
using Sandbox;

namespace PolyGun;

public static class MirrorPlanes {
	public static readonly string[] AXIS_NAME = { "X", "Y", "Z" };
	public static double Shown(int axis, double at) => axis == 1 ? -at : at;   // (Y: + is up in the panel)
	public static string Label(int axis, double at) => AXIS_NAME[axis] + " " + sprintf("%.1f mm", Shown(axis, at));
	public static string PlaneText(BodyDef b) {
		if (b.mirrorKind != "line") return b.mirrorZ == 0 ? " (the other side)" : " over " + Label(2, b.mirrorZ);
		if (Math.Abs(b.mirrorA.x - b.mirrorB.x) < 1e-6) return " over " + Label(0, b.mirrorA.x);
		if (Math.Abs(b.mirrorA.y - b.mirrorB.y) < 1e-6) return " over " + Label(1, b.mirrorA.y);
		return " (over a line)";
	}

	// the plane the panel points at (overlay.cpp gPlaneHotAxis/At): the original lights the one under the mouse; here the
	// one last picked or typed, for a moment
	public static int hotAxis = -1;
	public static double hotAt;
	static float hotUntil;
	public static void Hot(int axis, double at) { hotAxis = axis; hotAt = at; hotUntil = Time.Now + 1.5f; }
	public static bool HotNow => hotAxis >= 0 && Time.Now < hotUntil;

	static readonly string[] ADD = { "+ X plane", "+ Y plane", "+ Z plane" };
	static readonly string[] ADD_TIPS = {
		"A plane across the gun's length at an X: mirror parts front to back (a stock's two ends, a symmetric lever).",
		"A level plane at a Y: mirror parts top to bottom (rails above and below, a symmetric receiver).",
		"A plane along the gun at a Z: mirror parts side to side (grip panels, side plates), off the middle if you like." };

	// the planes saved with the gun: each with its coordinate, shown or hidden, removed; new ones on any axis. True when changed.
	public static bool Editor(Im im, Workshop w) {
		var D = w.doc.design;
		bool edited = false;
		if (D.mirrorPlanes.Count == 0) im.Muted("No planes yet. Add one, then set where it is: parts are mirrored over it from their Part tab.");
		for (int k = 0; k < D.mirrorPlanes.Count; k++) {
			var p = D.mirrorPlanes[k];
			im.BeginRow("plane" + k);
			im.Accent(AXIS_NAME[Math.Clamp(p.axis, 0, 2)]);
			if (im.SmallButton((p.shown ? "\u25C9" : "\u25CB") + "###planeeye", p.shown ? "Shown in the view: click to hide it" : "Hidden: click to show it in the view")) {
				p.shown = !p.shown; D.mirrorPlanes[k] = p; edited = true;
			}
			double v = Shown(p.axis, p.at), was = p.at;
			if (im.Num("##pat", ref v, 0.5, "%.1f mm")) {
				p.at = p.axis == 1 ? -v : v;
				D.mirrorPlanes[k] = p;
				int n = movePlaneMirrors(D, p.axis, was, p.at);
				if (n > 0) w.doc.nextLabel = "Moved a mirror plane (its mirrored parts with it)";
				Hot(p.axis, p.at);
				edited = true;
			}
			if (im.SmallButton("\u00D7###planex", "Remove the plane (parts mirrored over it stay mirrored where they are)")) {
				D.mirrorPlanes.RemoveAt(k); edited = true;
				im.EndRow();
				break;
			}
			im.EndRow();
		}
		im.BeginRow("planeadd");
		for (int a = 0; a < 3; a++) {
			if (im.Button(ADD[a], ADD_TIPS[a] + "\nIt starts through the selected part's middle (or 0); type where it goes.")) {
				var p = new MirrorPlane { axis = a, at = 0 };
				if (w.sel >= 0 && w.sel < D.bodies.Count) {   // (through the selected part's middle)
					V2 c = centroidOf(D.bodies[w.sel]);
					p.at = a == 0 ? round(c.x) : a == 1 ? round(c.y) : round(D.bodies[w.sel].z);
				}
				D.mirrorPlanes.Add(p);
				Hot(p.axis, p.at);
				edited = true;
			}
		}
		im.EndRow();
		return edited;
	}
}
