// The panels' building blocks (ui/common.cpp's prop, pNum, pCheck, section, tileButton, colour rows...), in the
// immediate style the original's Dear ImGui panels are written in, over s&box's retained panels. Each frame the panel
// code calls the widgets in order; a widget seen before keeps its panel (found by its id under its container), one not
// called this frame is removed, and a click, a tick or a typed number comes back as that call's result on the next
// frame. So the original's panel code translates close to line for line.
using Sandbox;
using Sandbox.UI;

namespace PolyGun;

public sealed class Im {
	sealed class Node {
		public Panel p, inner;
		public Label label, mark;
		public Panel head;
		public TextEntry entry;
		public int seen;
		public bool clicked, open, hadFocus, scrubbing;
		public string typed, shown;
		public float scrubX;
		public double scrubV;
		public List<Panel> lastOrder = new();
	}
	sealed class Frame { public Panel p; public string path; public Node node; public List<Panel> order = new(); public Dictionary<string, int> ids = new(); }

	readonly Dictionary<string, Node> nodes = new();
	readonly List<Frame> stack = new();
	readonly Node rootNode = new();
	int frame, disabled;
	Node last;
	public bool dragging;      // a number is being dragged with the mouse: the caller shows it live and commits when it ends
	public bool typing;        // a text box has the keyboard (the view's keys stay off)

	public const string CSS = @"
.im { flex-direction: column; gap: 5px; }
.im-text { white-space: normal; color: #d6dae2; }
.im-muted { white-space: normal; color: #8a92a0; font-size: 13px; }
.im-warn { white-space: normal; color: #ff9a5a; font-size: 13px; }
.im-bad { white-space: normal; color: #ff6a55; font-size: 13px; }
.im-accent { white-space: normal; color: #ee9a50; }
.im-heading { color: #aab2c0; font-size: 12px; margin-top: 6px; border-bottom: 1px solid #3a414e; padding-bottom: 2px; }
.im-section { padding: 5px 8px; margin-top: 6px; background-color: #262b34; border-left: 3px solid #ee7a20; border-radius: 3px; font-weight: bold; cursor: pointer; pointer-events: all; }
.im-section:hover { background-color: #303642; }
.im-prop { flex-direction: row; align-items: center; gap: 6px; }
.im-plabel { width: 118px; flex-shrink: 0; color: #aab2c0; font-size: 13px; white-space: normal; }
.im-scrub { cursor: ew-resize; pointer-events: all; }
.im-scrub:hover { color: #ffd65a; }
.im-entry { flex-grow: 1; min-width: 40px; padding: 3px 6px; background-color: #0e1014; border-radius: 3px; color: #e8eaee; font-size: 13px; pointer-events: all; }
.im-entry:focus { border: 1px solid #ee7a20; }
.im-btn { padding: 4px 10px; background-color: #2c313b; border-radius: 4px; color: #e8eaee; pointer-events: all; cursor: pointer; flex-shrink: 0; font-size: 13px; justify-content: center; }
.im-btn:hover { background-color: #3a414e; }
.im-btn.on { background-color: #ee7a20; color: #ffffff; }
.im-btn.wide { flex-grow: 1; }
.im-small { padding: 1px 6px; font-size: 12px; }
.im-tile { flex-grow: 1; flex-basis: 40%; flex-direction: column; align-items: center; padding: 8px 4px; background-color: #2c313b; border-radius: 5px; pointer-events: all; cursor: pointer; font-size: 13px; }
.im-tile:hover { background-color: #3a414e; }
.im-tile.on { background-color: #ee7a20; color: #ffffff; }
.im-tile .icon { font-size: 18px; }
.im-check { flex-direction: row; align-items: center; gap: 6px; pointer-events: all; cursor: pointer; font-size: 13px; }
.im-check .box { width: 15px; height: 15px; border: 1px solid #5a6270; border-radius: 3px; background-color: #0e1014; justify-content: center; align-items: center; font-size: 11px; }
.im-check.on .box { background-color: #ee7a20; border: 1px solid #ee7a20; color: #ffffff; }
.im-check:hover .box { border: 1px solid #ee7a20; }
.im-row { flex-direction: row; gap: 5px; align-items: center; flex-wrap: wrap; }
.im-grid2 { flex-direction: row; flex-wrap: wrap; row-gap: 5px; }
.im-grid2 > * { width: 50%; }
.im-cell { flex-direction: row; align-items: center; gap: 3px; flex-grow: 1; flex-basis: 30%; }
.im-cell .im-plabel { width: auto; }
.im-list { flex-direction: column; margin-left: 124px; padding: 3px; background-color: #14171c; border-radius: 4px; gap: 1px; }
.im-list .im-btn { background-color: transparent; justify-content: flex-start; }
.im-list .im-btn:hover { background-color: #3a414e; }
.im-list .im-btn.on { background-color: #4a3a2a; }
.im-swatch { width: 22px; height: 18px; border-radius: 3px; border: 1px solid #5a6270; pointer-events: all; cursor: pointer; flex-shrink: 0; }
.im-swatch:hover { border: 1px solid #ffffff; }
.im-palette { flex-direction: row; flex-wrap: wrap; gap: 3px; margin-left: 124px; padding: 4px; background-color: #14171c; border-radius: 4px; }
.im-disabled { opacity: 0.4; pointer-events: none; }
.im-tabs { flex-direction: row; gap: 2px; border-bottom: 2px solid #ee7a20; margin-bottom: 4px; flex-wrap: wrap; }
.im-tabs .im-btn { border-radius: 4px 4px 0 0; padding: 5px 10px; }
.im-sel { justify-content: flex-start; background-color: transparent; padding: 3px 6px; }
.im-sel:hover { background-color: #303642; }
.im-sel.on { background-color: #4a3a2a; color: #ffd6a8; }
.im-sel.off { color: #6a7280; }
.im-pics { flex-direction: row; flex-wrap: wrap; gap: 6px; }
.im-pic { flex-direction: column; align-items: center; width: 74px; gap: 2px; pointer-events: all; cursor: pointer; font-size: 11px; color: #8a92a0; }
.im-pic .sw { width: 70px; height: 70px; border-radius: 4px; border: 2px solid #00000080; background-size: cover; }
.im-pic:hover .sw { border: 2px solid #ffffffc8; }
.im-pic:hover { color: #e8eaee; }
.im-pic.on .sw { border: 3px solid #ee7a20; }
.im-pic.on { color: #ee9a50; }
.im-indent { flex-direction: column; gap: 1px; margin-left: 22px; }
";

	// ---------------------------------------------------------------- a frame
	public void Begin(Panel root) {
		frame++;
		dragging = false; typing = false;
		stack.Clear();
		rootNode.p = rootNode.inner = root;
		stack.Add(new Frame { p = root, path = "", node = rootNode });
	}
	public void End() {
		while (stack.Count > 0) Pop();
		var gone = new List<string>();
		foreach (var kv in nodes) if (kv.Value.seen != frame) gone.Add(kv.Key);
		foreach (var k in gone) { nodes[k].p?.Delete(true); nodes.Remove(k); }
	}
	// nothing is drawn (the panel is hidden): every widget goes
	public void Clear() { Begin(rootNode.p); End(); }

	// ---------------------------------------------------------------- finding a widget's panel
	static (string id, string text) Split(string label) {
		int k3 = label.IndexOf("###", StringComparison.Ordinal);
		if (k3 >= 0) return (label.Substring(k3 + 3), label.Substring(0, k3));
		int k2 = label.IndexOf("##", StringComparison.Ordinal);
		return k2 >= 0 ? (label, label.Substring(0, k2)) : (label, label);
	}
	Node Get(string id, Func<Node, Panel> make) {
		var f = stack[^1];
		string key = f.path + "/" + id;
		if (f.ids.TryGetValue(key, out int dup)) { f.ids[key] = dup + 1; key += "#" + (dup + 1); }
		else f.ids[key] = 1;
		if (!nodes.TryGetValue(key, out var n)) {
			n = new Node();
			n.p = make(n);
			n.inner ??= n.p;
			f.p.AddChild(n.p);
			nodes[key] = n;
			n.label ??= null;
		}
		n.seen = frame;
		f.order.Add(n.p);
		n.p.SetClass("im-disabled", disabled > 0);
		last = n;
		lastKey = key;
		return n;
	}
	string lastKey;
	void Push(Node n) { stack.Add(new Frame { p = n.inner, path = lastKey, node = n }); }
	void Pop() {
		var f = stack[^1];
		stack.RemoveAt(stack.Count - 1);
		bool same = f.order.Count == f.node.lastOrder.Count;
		for (int i = 0; same && i < f.order.Count; i++) same = ReferenceEquals(f.order[i], f.node.lastOrder[i]);
		if (!same) {
			var at = new Dictionary<Panel, int>();
			for (int i = 0; i < f.order.Count; i++) at[f.order[i]] = i;
			f.p.SortChildren(p => at.TryGetValue(p, out int i) ? i : int.MaxValue);
			f.node.lastOrder = f.order;
		}
	}
	bool Take(Node n) {
		bool c = n.clicked && disabled == 0;
		n.clicked = false;
		return c;
	}
	static void Set(Label l, string s) { if (l != null && l.Text != s) l.Text = s; }

	// ---------------------------------------------------------------- for the checks outside s&box: what the mouse and keys would do
	// The widget whose id ends with `id` ("#btn:Delete joint", "#num:Diameter", "#combo:Look"): pressed, or a number or
	// text typed into it and Enter pressed. The panel sees it on its next frame, as it would a real click.
	Node Find(string id) {
		foreach (var kv in nodes) if (kv.Key.EndsWith(id, StringComparison.Ordinal)) return kv.Value;
		return null;
	}
	public bool Press(string id) { var n = Find(id); if (n == null) return false; n.clicked = true; return true; }
	public bool Type(string id, string text) { var n = Find(id); if (n == null) return false; n.typed = text; return true; }
	public bool Has(string id) => Find(id) != null;
	public void Tip(string t) { if (last != null && t != null && last.p.Tooltip != t) last.p.Tooltip = t; }
	public void BeginDisabled(bool on = true) { if (on) disabled++; else disabled += 0; dStack.Add(on); }
	public void EndDisabled() { if (dStack.Count == 0) return; if (dStack[^1]) disabled--; dStack.RemoveAt(dStack.Count - 1); }
	readonly List<bool> dStack = new();

	// ---------------------------------------------------------------- words
	void Words(string s, string cls) {
		var n = Get("#" + cls, n => n.label = new Label("", cls));
		Set(n.label, s);
	}
	public void Text(string s) => Words(s, "im-text");
	public void Muted(string s) => Words(s, "im-muted");
	public void Warn(string s) => Words(s, "im-warn");
	public void Bad(string s) => Words(s, "im-bad");
	public void Accent(string s) => Words(s, "im-accent");
	public void Heading(string s) => Words(s, "im-heading");

	// ---------------------------------------------------------------- containers
	public void BeginRow(string id = "row") { var n = Get("#row:" + id, n => new Panel(null, "im-row")); Push(n); }
	public void EndRow() => Pop();
	public void BeginGrid2(string id = "grid") { var n = Get("#grid:" + id, n => new Panel(null, "im-grid2")); Push(n); }
	public void EndGrid() => Pop();

	// a section's header: click to fold it (the open state is kept); true when open
	public bool Section(string title, bool defOpen = true) {
		var (id, text) = Split(title);
		var n = Get("#sec:" + id, n => { n.open = defOpen; var b = new Button("", () => n.clicked = true); b.AddClass("im-section"); n.label = null; return b; });
		if (Take(n)) n.open = !n.open;
		string t = (n.open ? "\u25BE  " : "\u25B8  ") + text;
		if (n.p is Button bb && bb.Text != t) bb.Text = t;
		return n.open;
	}

	// ---------------------------------------------------------------- buttons
	public bool Button(string label, string tip = null, bool on = false, bool wide = false) {
		var (id, text) = Split(label);
		var n = Get("#btn:" + id, n => { var b = new Button(text, () => n.clicked = true); b.AddClass("im-btn"); n.shown = text; return b; });
		if (n.shown != text && n.p is Button bb) { bb.Text = text; n.shown = text; }
		n.p.SetClass("on", on);
		n.p.SetClass("wide", wide);
		Tip(tip);
		return Take(n);
	}
	public bool SmallButton(string label, string tip = null) {
		bool r = Button(label, tip);
		last.p.SetClass("im-small", true);
		return r;
	}
	// a big tile with an icon (common.cpp tileButton): the How it moves choices, lit for what it does now
	public bool Tile(string icon, string label, bool on, string tip = null) {
		var (id, text) = Split(label);
		var n = Get("#tile:" + id, n => {
			var p = new TilePanel(() => n.clicked = true);
			p.AddClass("im-tile");
			p.AddChild(new Label(icon, "icon"));
			n.label = p.AddChild(new Label(text, ""));
			return p;
		});
		Set(n.label, text);
		n.p.SetClass("on", on);
		Tip(tip);
		return Take(n);
	}

	// ---------------------------------------------------------------- a tick box
	public bool Check(string label, ref bool v, string tip = null) {
		var (id, text) = Split(label);
		var n = Get("#chk:" + id, n => {
			var p = new TilePanel(() => n.clicked = true);
			p.AddClass("im-check");
			n.mark = p.AddChild(new Label("", "box"));
			n.label = p.AddChild(new Label(text, ""));
			return p;
		});
		Set(n.label, text);
		bool r = Take(n);
		if (r) v = !v;
		n.p.SetClass("on", v);
		Set(n.mark, v ? "\u2713" : "");
		Tip(tip);
		return r;
	}

	// ---------------------------------------------------------------- a property row: its name, then the control
	Node PropRow(string id, string text, string tip, bool scrub) {
		var n = Get(id, n => {
			var p = new Panel(null, "im-prop");
			n.label = scrub ? p.AddChild(new ScrubLabel(text, on => {
				n.scrubbing = on;
				if (on) n.scrubX = Mouse.Position.x;
			})) : p.AddChild(new Label(text, "im-plabel"));
			if (scrub) n.label.AddClass("im-plabel im-scrub");
			return p;
		});
		Set(n.label, text);
		Tip(tip);
		return n;
	}
	TextEntry Entry(Node n) {
		if (n.entry == null) {
			n.entry = n.p.AddChild(new TextEntry());
			n.entry.AddClass("im-entry");
			var e = n.entry;
			e.AddEventListener("onsubmit", () => n.typed = e.Text);
		}
		return n.entry;
	}

	// a number: drag its name left and right, or click the box and type (units and sums as in the original: "3/8 in",
	// "12 + 0.5"); fmt is a C format ("%.1f mm")
	public bool Num(string label, ref double v, double step, string fmt, string tip = null, double lo = -1e30, double hi = 1e30) {
		var (id, text) = Split(label);
		var n = PropRow("#num:" + id, text, tip, true);
		var e = Entry(n);
		bool changed = false, len = Units.IsLenFmt(fmt);   // (a length: shown in the dock's unit, a bare number typed in it)
		if (n.scrubbing && disabled == 0) {
			dragging = true;
			if (n.scrubX != 0 && n.shown != "scrub") { n.scrubV = v; n.shown = "scrub"; }
			double nv = clamp(n.scrubV + round((Mouse.Position.x - n.scrubX) / 6.0) * step, lo, hi);
			if (Math.Abs(nv - v) > 1e-12) { v = nv; changed = true; }
		} else if (n.shown == "scrub") n.shown = null;
		bool focus = e.HasFocus;
		if (focus) typing = true;
		if (n.hadFocus && !focus && n.typed == null) n.typed = e.Text;   // (clicked away: what was typed counts)
		n.hadFocus = focus;
		if (n.typed != null) {
			string t = n.typed; n.typed = null;
			if (Units.TryParse(t, out double nv, len ? Units.FromDisp(1) : 1) && disabled == 0) {
				nv = clamp(nv, lo, hi);
				if (Math.Abs(nv - v) > 1e-12) { v = nv; changed = true; }
			}
		}
		if (!focus) { string s = (len ? Units.LenShown(fmt, v) : null) ?? sprintf(fmt, v); if (e.Text != s) e.Text = s; }
		return changed;
	}
	public bool NumInt(string label, ref int v, int lo, int hi, string fmt = "%d", string tip = null) {
		double d = v;
		bool r = Num(label, ref d, 1, fmt, tip, lo, hi);
		if (r) v = (int)Math.Round(d);
		return r;
	}
	// a small number in a row of three (Size and place: X, Y, Z...)
	public bool Cell(string label, ref double v, double step, string fmt, string tip = null, double lo = -1e30, double hi = 1e30) {
		bool r = Num(label, ref v, step, fmt, tip, lo, hi);
		last.p.SetClass("im-cell", true);
		last.p.SetClass("im-prop", false);
		return r;
	}

	// a choice from a list: the current one on a button, the list opens under it
	public bool Combo(string label, ref int cur, IList<string> items, string tip = null) {
		var (id, text) = Split(label);
		var n = PropRow("#combo:" + id, text, tip, false);
		if (n.head == null) {
			var b = n.p.AddChild(new Button("", () => n.clicked = true));
			b.AddClass("im-btn wide");
			n.head = b;
		}
		if (Take(n)) n.open = !n.open;
		string now = cur >= 0 && cur < items.Count ? items[cur] : "";
		if (n.head is Button hb) { string t = now + "  \u25BE"; if (hb.Text != t) hb.Text = t; }
		bool changed = false;
		var ln = Get("#list:" + id, l => new Panel(null, "im-list"));
		ln.p.SetClass("hidden", !n.open);
		Push(ln);
		if (n.open)
			for (int i = 0; i < items.Count; i++) {
				if (Button(items[i] + "##opt" + i, null, i == cur)) { cur = i; changed = true; n.open = false; }
			}
		Pop();
		return changed;
	}
	// the same with values that are names ("" .. ): items as (value, text)
	public bool Combo(string label, ref string cur, IList<(string value, string text)> items, string tip = null) {
		int k = -1;
		for (int i = 0; i < items.Count; i++) if (items[i].value == cur) k = i;
		var texts = new List<string>();
		foreach (var it in items) texts.Add(it.text);
		if (k < 0) { texts.Add(cur); k = texts.Count - 1; }
		if (!Combo(label, ref k, texts, tip) || k >= items.Count) return false;
		cur = items[k].value;
		return true;
	}

	// a line of text
	public bool Input(string label, ref string s, string hint = null, string tip = null) {
		var (id, text) = Split(label);
		var n = PropRow("#in:" + id, text, tip, false);
		var e = Entry(n);
		if (hint != null) e.Placeholder = hint;
		bool focus = e.HasFocus;
		if (focus) typing = true;
		bool changed = false;
		if (focus) { if (e.Text != (s ?? "") && disabled == 0) { s = e.Text; changed = true; } }
		else if (e.Text != (s ?? "")) e.Text = s ?? "";
		return changed;
	}

	// a line of text that counts only once Enter is pressed or the box is left (a cam's profile: half-typed text isn't used)
	public bool InputDone(string label, ref string s, string hint = null, string tip = null) {
		var (id, text) = Split(label);
		var n = PropRow("#ind:" + id, text, tip, false);
		var e = Entry(n);
		if (hint != null) e.Placeholder = hint;
		bool focus = e.HasFocus;
		if (focus) typing = true;
		if (n.hadFocus && !focus && n.typed == null) n.typed = e.Text;   // (clicked away: what was typed counts)
		n.hadFocus = focus;
		bool changed = false;
		if (n.typed != null) {
			string t = n.typed; n.typed = null;
			if (t != (s ?? "") && disabled == 0) { s = t; changed = true; }
		}
		if (!focus && e.Text != (s ?? "")) e.Text = s ?? "";
		return changed;
	}

	// a colour as "#rrggbb": its swatch opens a palette and a box for the number
	static readonly string[] PALETTE = {
		"#2b2b2e", "#3d3f44", "#5c5f66", "#8a8d93", "#c4c6ca", "#e8e6e1",
		"#6b4a2e", "#8c5a2b", "#b07a45", "#c9a06a", "#4a5a3a", "#6b7a4a",
		"#7a2a22", "#b03a2e", "#c9a227", "#2e5a8c", "#3a7a6a", "#5a3a7a" };
	public bool Color(string label, ref string hex, string tip = null) {
		var (id, text) = Split(label);
		var n = PropRow("#col:" + id, text, tip, false);
		if (n.head == null) {
			var sw = n.p.AddChild(new TilePanel(() => n.clicked = true));
			sw.AddClass("im-swatch");
			n.head = sw;
		}
		if (Take(n)) n.open = !n.open;
		Paint(n.head, hex);
		bool changed = false;
		var pn = Get("#pal:" + id, l => new Panel(null, "im-palette"));
		pn.p.SetClass("hidden", !n.open);
		Push(pn);
		if (n.open) {
			foreach (var c in PALETTE) {
				var sn = Get("#sw:" + c, s => { var p = new TilePanel(() => s.clicked = true); p.AddClass("im-swatch"); return p; });
				Paint(sn.p, c);
				if (Take(sn)) { hex = c; changed = true; }
			}
			string h = hex;
			if (Input("##hex", ref h, "#rrggbb") && global::Color.Parse(h).HasValue) { hex = h; changed = true; }
		}
		Pop();
		return changed;
	}
	static void Paint(Panel p, string hex) {
		var c = global::Color.Parse(string.IsNullOrEmpty(hex) ? "#888888" : hex);
		if (c.HasValue && p.Style != null) p.Style.BackgroundColor = c.Value;
	}
	// ---------------------------------------------------------------- tabs, rows to pick, pictures
	// a row of tabs; true when another one was picked
	public bool Tabs(string id, IList<string> names, ref int cur) {
		bool ch = false;
		var n = Get("#tabs:" + id, n => new Panel(null, "im-tabs"));
		Push(n);
		for (int i = 0; i < names.Count; i++)
			if (Button(names[i] + "###tab" + i, null, i == cur)) { if (cur != i) ch = true; cur = i; }
		Pop();
		return ch;
	}
	// a line in a list that can be picked (the Parts and Layers tabs); off: greyed (it can't be picked now)
	public bool Selectable(string label, bool on, string tip = null, bool off = false) {
		bool r = Button(label, tip, on, true);
		last.p.SetClass("im-sel", true);
		last.p.SetClass("off", off);
		return r;
	}
	public void BeginIndent(string id) { var n = Get("#ind:" + id, n => new Panel(null, "im-indent")); Push(n); }
	public void EndIndent() => Pop();
	public void BeginPictures(string id) { var n = Get("#pics:" + id, n => new Panel(null, "im-pics")); Push(n); }
	public void EndPictures() => Pop();
	// a panel of the caller's own (the transfer form, the ID card, the US map): made the first time, kept while it's called
	public T Custom<T>(string id, Func<T> make) where T : Panel => (T)Get("#custom:" + id, _ => make()).p;
	// a picture tile with its name under it (the finishes); null picture: a plain swatch of the tint
	public bool PictureTile(string label, Texture tex, Color tint, bool on, string tip = null) {
		var (id, text) = Split(label);
		var n = Get("#pic:" + id, n => {
			var p = new TilePanel(() => n.clicked = true);
			p.AddClass("im-pic");
			n.head = p.AddChild(new Panel(null, "sw"));
			n.label = p.AddChild(new Label(text, ""));
			return p;
		});
		Set(n.label, text);
		if (n.head.Style != null) {
			if (tex != null) { if (n.head.Style.BackgroundImage != tex) n.head.Style.BackgroundImage = tex; n.head.Style.BackgroundTint = tint; n.head.Style.BackgroundColor = null; }
			else { n.head.Style.BackgroundImage = null; n.head.Style.BackgroundColor = tint; }
		}
		n.p.SetClass("on", on);
		Tip(tip);
		return Take(n);
	}
}

// a panel that reports a left click (tiles, tick boxes, swatches)
public sealed class TilePanel : Panel {
	readonly Action click;
	public TilePanel(Action click) { this.click = click; }
	protected override void OnMouseDown(MousePanelEvent e) { if (e.MouseButton == MouseButtons.Left) click(); e.StopPropagation(); }
}
// a number's name: pressed, it drags the number with the mouse until let go
public sealed class ScrubLabel : Label {
	readonly Action<bool> on;
	public ScrubLabel(string text, Action<bool> on) : base(text, "") { this.on = on; }
	protected override void OnMouseDown(MousePanelEvent e) { if (e.MouseButton == MouseButtons.Left) on(true); e.StopPropagation(); }
	protected override void OnMouseUp(MousePanelEvent e) { on(false); e.StopPropagation(); }
}
