// The Operation tab (panel_build.cpp firingTab, with magazineTab/magazineEditor under Feeding, boltTab as its Bolt
// section, and energyTab for an energy weapon): how the gun fires, feeds, locks and is loaded. Numbers are in mm.
// Left out from the original for now: drawing a magazine's round path in the view, and the placing tools (breech face, muzzle, striker tip): those points are typed here instead.
using Sandbox;

namespace PolyGun;

public sealed class OperationPanel : PanelTab {
	public OperationPanel(Workshop w) : base(w) { }
	static string magPickId = "", boltPickId = "";   // the magazine and bolt last shown (several in one gun)
	static int extraRounds = 10;                       // an extended magazine's extra rounds
	internal static List<Cartridge> userCarts;         // the player's own cartridges (read again now and then)
	static int userCartsAge;
	AttachmentPanel attachment;                        // an attachment's tab (AttachmentPanel.cs)
	bool stop;                                         // the gun was changed through and through this frame: draw no more

	protected override void Body(Im im) {
		stop = false;
		if (D.attach.on) { (attachment ??= new AttachmentPanel(w)).Draw(im); if (D.attach.job == "magazine" && im.Section("Magazine")) magazineTab(im); return; }   // (AttachmentPanel.cs)
		if (D.energy.on) { energyTab(im); return; }
		firingTab(im);
	}

	// ---------------------------------------------------------------- helpers (app.cpp, common.cpp, editor.cpp)
	string bname(string id) {
		if (empty(id) || id == "world") return "Ground";
		int i = D.bodyIndex(id);
		return i >= 0 ? D.bodies[i].name : "?";
	}
	string nameOf(BodyDef b) => empty(b.name) ? b.id : b.name;
	int magwellIndex(string magId) {
		for (int i = 0; i < D.joints.Count; i++) if (D.joints[i].type == "magwell" && D.joints[i].a == magId) return i;
		return -1;
	}
	// a magazine well for a magazine (editor.cpp makeMagwell): in the frame part under its middle (else under its top, else
	// the first fixed part), sliding out straight down
	void makeMagwell(BodyDef b) {
		double y0 = 1e9, y1 = -1e9;
		foreach (var p in b.pts) { y0 = Math.Min(y0, p.y); y1 = Math.Max(y1, p.y); }
		V2 c = sim.polyCentroid(b.pts);
		var j = new JointDef();
		j.type = "magwell"; j.a = b.id; j.b = "world"; j.p = new V2(round(c.x * 2) / 2, round(c.y * 2) / 2);
		bool frame(int i) { foreach (int k in weldedWith(D, i)) if (D.bodies[k].@fixed) return true; return false; }
		for (int i = D.bodies.Count - 1; i >= 0; i--) {
			var d = D.bodies[i];
			if (d.id != b.id && !d.magazine && frame(i) && sim.inPoly(c.x, c.y, d.pts)) { j.b = d.id; break; }
		}
		if (j.b == "world") {
			V2 top = new V2(c.x, y0 + 2);
			for (int i = D.bodies.Count - 1; i >= 0; i--) {
				var d = D.bodies[i];
				if (d.id != b.id && !d.magazine && frame(i) && sim.inPoly(top.x, top.y, d.pts)) { j.b = d.id; break; }
			}
		}
		if (j.b == "world") foreach (var d in D.bodies) if (d.@fixed) { j.b = d.id; break; }
		j.path = new List<V2> { j.p, new V2(j.p.x, j.p.y + round(y1 - y0 + 4)) };
		D.joints.Add(j);
	}
	// (0.9.40) a removable magazine needs a well to sit in; (0.10.19) off the collision layers, held by its well
	void makeRemovableMag(BodyDef b) {
		b.magazine = true; b.magFixed = false; b.@fixed = false; b.ghost = true; b.layer = "none";
		if (magwellIndex(b.id) < 0) makeMagwell(b);
	}
	bool wellless(BodyDef b) => b.magazine && !b.magFixed && magwellIndex(b.id) < 0;
	// (0.10.20) a built-in box magazine takes stripper clips unless told otherwise (a tube or a belt doesn't)
	static void builtInBox(BodyDef b) {
		if (b.roundStyle != "line" && empty(b.feedPawl) && b.clip == "none") b.clip = "stripper";
	}
	// the magazine has no well: say so plainly and offer both ways out
	void welllessFix(Im im, BodyDef b) {
		if (!wellless(b)) return;
		im.Warn((empty(b.name) ? "This magazine" : b.name) + " has no magazine well, so the gun can't use it. " +
		        "Give it a well (it slides in from below, along the green line), or make it built in.");
		im.BeginRow("wellfix");
		if (im.Button("Give it a magazine well", null, true)) { makeRemovableMag(b); edited = true; }
		if (im.Button("Make it built in")) { b.magFixed = true; b.@fixed = true; b.layer = "none"; builtInBox(b); edited = true; }
		im.EndRow();
	}

	// the parts as a list to pick from (C++'s BeginCombo over the bodies)
	List<(string value, string text)> PartItems(Func<BodyDef, bool> ok = null) {
		var l = new List<(string value, string text)>();
		foreach (var b in D.bodies) if (ok == null || ok(b)) l.Add((b.id, nameOf(b)));
		return l;
	}
	// a part picked from `items`; the current one is listed first if it isn't among them (as `curText`)
	bool Pick(Im im, string label, ref string id, List<(string value, string text)> items, string curText, string tip = null) {
		bool found = false;
		foreach (var it in items) if (it.value == id) found = true;
		if (!found) items.Insert(0, (id, curText));
		string v = id;
		if (!im.Combo(label, ref v, items, tip) || v == id) return false;
		id = v; edited = true;
		return true;
	}
	// common.cpp pBody: any part (and the ground, withWorld)
	bool pBody(Im im, string label, ref string id, bool withWorld, string tip = null) {
		var items = PartItems();
		if (withWorld) items.Insert(0, ("world", "Ground (fixed)"));
		return Pick(im, label, ref id, items, bname(id), tip);
	}
	// a point typed in: along the gun and up (design y is down), mm
	bool PointRow(Im im, string label, string id, ref V2 p, string tip = null) {
		im.BeginRow("pt" + id);
		im.Muted(label);
		double x = p.x, up = -p.y;
		bool ch = false;
		if (im.Cell("along###" + id + "x", ref x, 0.5, "%.1f mm", tip)) { p.x = x; ch = true; }
		if (im.Cell("up###" + id + "y", ref up, 0.5, "%.1f mm", tip)) { p.y = -up; ch = true; }
		im.EndRow();
		if (ch) edited = true;
		return ch;
	}
	static string RgbaHex(uint c) => sprintf("#%02x%02x%02x", (int)(c >> 24), (int)((c >> 16) & 255), (int)((c >> 8) & 255));
	static uint HexRgba(string h) {
		var c = Models.Hex(h, Color.White);
		return ((uint)(c.r * 255 + 0.5f) << 24) | ((uint)(c.g * 255 + 0.5f) << 16) | ((uint)(c.b * 255 + 0.5f) << 8) | 255u;
	}
	// a colour that can be left as the usual one ("")
	void colourRow(Im im, string label, ref string hex, string usual, string id) {
		string shown = !empty(hex) ? hex : !empty(usual) ? usual : "#8a8d93";
		if (im.Color(label + "###" + id, ref shown)) { hex = shown; edited = true; }
		if (!empty(hex) && im.SmallButton("Usual colour###usual" + id, "Back to its usual colour.")) { hex = ""; edited = true; }
	}
	static List<Cartridge> UserCarts() {
		if (userCarts == null || ++userCartsAge > 300) {
			userCartsAge = 0;
			try { userCarts = files != null ? loadUserCartridges() : new List<Cartridge>(); }
			catch (Exception) { userCarts = new List<Cartridge>(); }
		}
		return userCarts;
	}

	// (0.10.14) a chamber's row: what closes its breech (bolts and breech parts first, each with the cartridges it closes)
	bool breechPick(Im im, string label, ref string part, string shownPart, string tip) {
		var texts = new List<string>();
		var ids = new List<string>();
		for (int pass = 0; pass < 2; pass++)
			foreach (var b in D.bodies) {
				if (b.magazine || b.barrel.on) continue;
				List<string> cs = cartsClosedBy(D, b.id);
				bool first = b.bolt || cs.Count > 0;
				if (first != (pass == 0)) continue;
				string more = "";
				foreach (var c in cs) if (find(b.name ?? "", c) < 0) more += (empty(more) ? "" : ", ") + c;
				texts.Add(empty(more) ? nameOf(b) : nameOf(b) + "  (" + more + ")");
				ids.Add(b.id);
			}
		int k = ids.IndexOf(shownPart);
		if (k < 0) { texts.Add(empty(shownPart) ? "Pick what closes it" : bname(shownPart)); ids.Add(null); k = texts.Count - 1; }
		int was = k;
		if (!im.Combo(label, ref k, texts, tip) || k == was || ids[k] == null) return false;
		part = ids[k]; edited = true;
		return true;
	}
	const string CART_TIP = "The cartridge this chamber is cut for. Each chamber can take its own (a rifle over a shotgun,\na pistol with a shotgun barrel under it); a magazine feeds the first chamber.";
	// a cartridge picked from the built-in ones and the player's own. With `first`: "the same as the first" can be picked,
	// and comes back as picked == null
	bool cartPick(Im im, string label, Cartridge cur, bool same, Cartridge first, out Cartridge picked, string tip = CART_TIP) {
		picked = null;
		var names = new List<string>();
		var carts = new List<Cartridge>();
		if (first != null) { names.Add("The same as the first (" + first.name + ")"); carts.Add(null); }
		foreach (var p in cartridgePresets()) { names.Add(p.name); carts.Add(p); }
		foreach (var p in UserCarts()) { names.Add(p.name); carts.Add(p); }
		int k = -1;
		if (first != null && same) k = 0;
		else for (int i = 0; i < carts.Count; i++) if (carts[i] != null && carts[i].name == cur.name) { k = i; break; }
		if (k < 0) { names.Add(cur.name); carts.Add(cur); k = names.Count - 1; }
		int was = k;
		if (!im.Combo(label, ref k, names, tip) || k == was) return false;
		picked = carts[k]?.Clone();
		return true;
	}
	// the first chamber's cartridge changed: barrels, the chambers that take the same, and fitted magazines follow
	void firstCartridge(Cartridge c) {
		var br = D.breech;
		br.cart = c.Clone(); br.cartImpulse = true; applyCartridge(br);
		foreach (var b in D.bodies) if (b.barrel.on) { var before = b.barrel.Clone(); if (!b.barrel.muzzle()) { b.barrel.cart = c.Clone(); refitBarrel(b, before); } break; }
		foreach (var m in br.more) if (!m.ownCart) m.cart = c.Clone();   // (the original copies it in every frame)
		for (int i = 0; i < D.bodies.Count; i++) if (D.bodies[i].magazine && D.bodies[i].gen.on) generateMagazine(D, i);
		edited = true;
	}
	// how much the game helps a round from the magazine into the chamber (BreechDef::feedHelp)
	void feedHelpRow(Im im) {
		var br = D.breech;
		if (!br.on) return;
		int mode = br.feedHelp >= 0.99 ? 0 : br.feedHelp <= 0.01 ? 2 : 1;
		if (im.Combo("Help into the chamber###feedhelp", ref mode, new[] { "Full", "Some", "None (only what's drawn)" },
		             "Full: each round is steered into the chamber as if the feed ramp and the chamber's mouth were\n" +
		             "always just right: its nose aimed at the mouth, its bouncing about damped. It still has to be\n" +
		             "stripped off the magazine and pushed home by the breech, and a part in its way still stops it.\n" +
		             "Some: half as much. None: only the parts you drew guide it (feed ramps, lips, the chamber's edge).")) {
			br.feedHelp = mode == 0 ? 1.0 : mode == 1 ? 0.5 : 0.0; edited = true;
		}
	}

	// ---------------------------------------------------------------- the firing system
	void firingTab(Im im) {
		var br = D.breech;
		{   // (0.9.28) a gun too heavy or long for the shoulder: it has to be fired from a tripod
			if (!D.energy.on && needsTripod(D, out double kg, out double mm))
				im.Warn(sprintf("Needs a tripod: %.1f kg, %.0f mm (over %.0f kg or %.0f mm can't be fired from the shoulder).", kg, mm, TRIPOD_KG, TRIPOD_MM));
		}
		if (br.on && !D.attach.on) {   // (0.9.24) a blaster on a real gun: a copy as an energy weapon, the gun left as it is
			if (im.Button("Make an energy weapon from this gun", "A copy of this gun as an energy weapon (a blaster built on a real gun): it keeps every part as its looks,\n" +
			                                                      "shoots laser bolts along its bore, and its magazine becomes the battery. Your gun stays as it is.", false, true)) {
				w.doc.design = energyFromGun(D);
				w.doc.fileName = "";
				w.sel = -1; w.selJoint = -1;
				Commit();   // (one step: undo goes back to the gun)
				w.Loaded();
				w.Toast("Made into an energy weapon: the same parts, shots along its bore, its magazine the battery. Your gun is unchanged; this is a new blueprint (Energy weapons folder).");
				stop = true;
				return;
			}
		}
		if (!br.on) {
			im.Muted("No firing system yet. Add one, then click where the cartridge head sits against the breech.");
			if (im.Button("Add a firing system", null, true, true)) {
				var nb = new BreechDef(); nb.on = true;
				foreach (var b in D.bodies) { if (!b.@fixed && empty(nb.breech)) nb.breech = b.id; if (b.@fixed && nb.chamber == "world") nb.chamber = b.id; }
				D.breech = nb;
				Commit();
				w.PlaceTool(Tool.Face);
				w.Toast("Now click where the cartridge head sits against the breech.");
				stop = true;
			}
			return;
		}
		bool barrels = barrelCount(D) > 0;
		if (barrels && im.Section("Barrels")) {   // drawn with the Barrel tool: chambers and muzzles come from them
			im.Muted("Each barrel has its chamber and muzzle built in, and can take its own cartridge. Pick what closes each one's breech.");
			int k = 0;
			for (int bi = 0; bi < D.bodies.Count; bi++) {
				BodyDef b = D.bodies[bi];
				if (!b.barrel.on) continue;
				im.BeginRow("barrel" + k);
				im.Accent(b.name);
				im.Muted(barrelKindName(barrelKindOf(b.barrel)));
				if (w.sel != bi && im.SmallButton("Select it###bsel" + k)) w.sel = bi;
				im.EndRow();
				bool ml = b.barrel.muzzle();
				if (k == 0 || k - 1 < br.more.Count) {
					if (ml) im.Muted("Closed by its own breech plug (loaded from the muzzle).");
					else {
						if (k == 0) breechPick(im, "Closed by###brk" + k, ref br.breech, br.breech, "What closes this barrel's breech.");
						else { var mc = br.more[k - 1]; breechPick(im, "Closed by###brk" + k, ref mc.breech, mc.breech, "What closes this barrel's breech."); }
						if (cartPick(im, "Cartridge###bcart" + k, b.barrel.cart, false, null, out var pc) && pc != null) {
							var before = b.barrel.Clone();
							b.barrel.cart = pc;
							refitBarrel(b, before);
							if (k == 0) firstCartridge(b.barrel.cart);
							edited = true;
						}
						if (empty(k == 0 ? br.breech : br.more[k - 1].breech)) im.Warn("Pick the part that closes this breech.");
					}
					if (k > 0) { var mc = br.more[k - 1]; if (im.Check("Loaded at the start###bload" + k, ref mc.loaded)) edited = true; }
				}
				k++;
			}
			if (br.more.Count > 0) {
				int fo = br.fireOrder == "together" ? 1 : 0;
				if (im.Combo("Fires###fireorder", ref fo, new[] { "One per pull, in turn", "All at once" },
				             "In turn: each pull fires the next loaded barrel.\nAll at once: every loaded barrel goes off together (a volley). The recoil adds up.")) {
					br.fireOrder = fo == 1 ? "together" : "turn"; edited = true;
				}
			}
		}
		if (!barrels && !br.hasFace) im.Warn("Type where the cartridge head sits against the breech (Breech face, under Breech and barrel) to finish setting it up.");
		if (!barrels && im.Section("Breech and barrel")) {
			im.Muted("Tip: the Barrel tool (on the left) draws a barrel with its chamber, bore and muzzle built in.");
			breechPick(im, "Closed by (the breech)###brk0", ref br.breech, br.breech, "The bolt or slide: the part whose face holds the cartridge.");
			if (cartPick(im, "Cartridge###cart0", br.cart, false, null, out var pc) && pc != null) firstCartridge(pc);
			pBody(im, "Chamber###chamber", ref br.chamber, true, "The barrel, or whatever holds the chamber.");
			if (PointRow(im, "Breech face", "face", ref br.face, "Where the cartridge head sits against the breech: along the gun, and up (mm).")) br.hasFace = true;
			if (PointRow(im, "Muzzle", "muzzle", ref br.muzzle, "The end of the bore: along the gun, and up (mm).")) br.hasMuzzle = true;
			ToolPanels.PlaceButtons(im, w, -1);   // (or click them in the view)
		}
		if (!barrels && im.Section("Chambers", br.more.Count > 0)) {
			im.Muted(br.more.Count == 0 ? "One chamber. Add more for a double, a volley gun, a pepperbox: each gets its own breech face and muzzle."
			                            : "Each chamber can take its own cartridge. The magazine, if any, feeds the first.");
			int drop = -1;
			for (int k = 0; k < br.more.Count; k++) {
				var c = br.more[k];
				im.Accent(sprintf("Chamber %d", k + 2));
				string shown = empty(c.breech) ? br.breech : c.breech;   // (empty: the first chamber's)
				string part = shown;
				if (breechPick(im, "Closed by###brkm" + k, ref part, shown, "The part whose face closes this chamber (it can be the same as the first chamber's).")) c.breech = part;
				if (cartPick(im, "Cartridge###cartm" + k, c.ownCart ? c.cart : br.cart, !c.ownCart, br.cart, out var pc)) {
					if (pc == null) { c.ownCart = false; c.cart = br.cart.Clone(); }
					else { c.cart = pc; c.ownCart = true; }
					edited = true;
				}
				pBody(im, "Chamber###chm" + k, ref c.chamber, true);
				PointRow(im, "Breech face", "mface" + k, ref c.face, "Where this chamber's cartridge head sits against its breech: along the gun, and up (mm).");
				if (PointRow(im, "Muzzle", "mmuz" + k, ref c.muzzle, "The end of this chamber's bore: along the gun, and up (mm).")) c.hasMuzzle = true;
				ToolPanels.PlaceButtons(im, w, k);
				if (im.Check("Loaded at the start###mload" + k, ref c.loaded)) edited = true;
				if (im.Button("Remove this chamber###mrem" + k, null, false, true)) drop = k;
			}
			if (drop >= 0) { br.more.RemoveAt(drop); edited = true; }
			if (im.Button("Add a chamber", null, false, true)) {
				var c = new ChamberDef();
				c.breech = br.breech; c.chamber = br.chamber; c.loaded = br.loaded;
				V2 off = new V2(0, br.cart.headDia() + 2);   // just below the last one, to start with: put it where you want it
				V2 f0 = br.more.Count == 0 ? br.face : back(br.more).face, m0 = br.more.Count == 0 ? br.muzzle : back(br.more).muzzle;
				c.face = new V2(f0.x + off.x, f0.y + off.y);
				c.hasMuzzle = br.hasMuzzle; c.muzzle = new V2(m0.x + off.x, m0.y + off.y);
				br.more.Add(c);
				edited = true;
				w.PlaceTool(Tool.Face, br.more.Count - 1);
				w.Toast("Click where the new chamber's cartridge head sits against its breech.");
			}
			if (br.more.Count > 0) {
				int fo = br.fireOrder == "together" ? 1 : 0;
				if (im.Combo("Fires###fireorder2", ref fo, new[] { "One per pull, in turn", "All at once" },
				             "In turn: each pull fires the next loaded chamber.\nAll at once: every loaded chamber goes off together (a volley). The recoil adds up.")) {
					br.fireOrder = fo == 1 ? "together" : "turn"; edited = true;
				}
			}
		}
		if (im.Section("Cartridge")) {
			if (barrels) im.Muted("The first barrel's. Each barrel's own is under Barrels; a magazine feeds this one.");
			if (cartPick(im, "Cartridge###cartmain", br.cart, false, null, out var pc, "The round it fires: the built-in ones, then your own (the Rounds folder).") && pc != null) firstCartridge(pc);
			CartDesign.OperationButtons(im, w);
			im.Muted(sprintf("%.2f g at %.0f m/s, %.0f J", br.cart.payloadMass(), br.cart.velocity, br.cart.energy()));
			{   // (0.10.17) a vent behind the chamber: a recoilless gun, a rocket tube open at the back
				Cartridge c = br.cart;
				bool vents = c.kind == "recoilless" || c.rocket() || c.kind == "caseless" || c.kind == "paper";
				if (vents || br.venturi > 0) {
					double bore = c.rocket() ? c.baseDia : c.bulletDia;
					bool open = br.venturi > 0;
					if (im.Check((c.rocket() ? "Open at the back" : "Vent behind the chamber") + "###vent", ref open,
					             "A hole behind the round for the gas to escape: a recoilless gun's venturi, or a rocket tube left open.\n" +
					             "As wide as the bore cancels the recoil. Narrower, it kicks; wider, the shot is slower and the gun is pushed forward.\n" +
					             "Whatever's behind it gets the blast, and a wall close behind you throws it back at you.\n" +
					             "A brass case seals the breech: the vent does nothing for ordinary rounds.")) {
						br.venturi = open ? Math.Max(1.0, bore) : 0;
						if (br.cartImpulse) applyCartridge(br);
						edited = true;
					}
					if (br.venturi > 0) {
						double v = br.venturi;
						if (im.Num("Vent across", ref v, 0.5, "%.1f mm", "Its narrowest point.", 0.5)) {
							br.venturi = Math.Max(0.5, v);
							if (br.cartImpulse) applyCartridge(br);
							edited = true;
						}
						VentShot vs = ventShot(c, br.venturi);
						double full = ventShot(c, 0).push;
						im.Muted(sprintf("Recoil %.2f N\u00b7s of %.2f N\u00b7s shut; speed %.0f%%; back-blast %.0f J", vs.push, full, vs.velK * 100, vs.blastJ));
					}
				}
			}
			if (im.Check("Recoil from it", ref br.cartImpulse, "Works the recoil impulse out from the bullet and powder gas.")) {
				if (br.cartImpulse) applyCartridge(br);
				edited = true;
			}
			if (!br.cartImpulse && im.Num("Recoil impulse", ref br.impulse, 0.1, "%.2f N\u00b7s", null, 0)) edited = true;
			if (im.Num("Pressure time", ref br.dur, 0.1, "%.2f ms", "How long the chamber pressure pushes on the breech.", 0.05)) edited = true;
		}
		if (im.Section("Sights", false)) sightsSection(im);
		if (im.Section("Feeding")) {
			string[] modes = { "magazine", "internal", "single" };
			int fm = 0;
			for (int i = 0; i < 3; i++) if (br.feedMode == modes[i]) fm = i;
			if (im.Combo("Feeds from###feed", ref fm, new[] { "Magazine", "Built-in counter (simple)", "Loaded by hand" })) { br.feedMode = modes[fm]; edited = true; }
			if (fm == 0) {   // (0.10.9) the magazine itself, here
				im.Heading("Magazine");
				magazineTab(im);
				if (stop) return;
			}
			if (fm == 1 && im.NumInt("Rounds###rounds", ref br.rounds, 0, 1000)) edited = true;
			if (fm == 2) im.Muted("Loaded by hand: R puts a round straight into the open chamber, and the test works the action for each shot.");
		}
		if (im.Section("Rounds and cases")) {
			{   // (0.10.15) a just-feed mode for guns whose magazines aren't modelled in detail
				int fe = br.physicalFeed ? 0 : 1;
				if (im.Combo("Feeding###feedkind", ref fe, new[] { "Realistic (real rounds)", "Simple (rounds go straight in)" },
				             "Realistic: every round and case is a real part: the magazine lips, feed ramp, chamber,\n" +
				             "extractor, ejector and port you draw decide whether it feeds and ejects.\n" +
				             "Simple: once the action opens far enough, the next round goes straight into the chamber\n" +
				             "and the empty case is thrown out. For guns whose magazine or feed path isn't modelled in detail.")) {
					br.physicalFeed = fe == 0; edited = true;
				}
			}
			if (!br.physicalFeed && im.Num("Feeds when open", ref br.feed, 1, "%.1f mm", null, 0)) edited = true;
			if (br.physicalFeed) {
				int ex = br.extractor == "top" ? 1 : br.extractor == "bottom" ? 2 : 0;
				if (im.Combo("Extractor###extr", ref ex, new[] { "Automatic", "Top", "Bottom" },
				             "Which edge of the case rim the extractor claw grips as the breech draws it out.\n" +
				             "The ejector has to hit the case on the other edge to flick it off the claw.\n" +
				             "Automatic: the edge away from the magazine (the top, unless the magazine is on top).")) {
					br.extractor = ex == 1 ? "top" : ex == 2 ? "bottom" : "auto"; edited = true;
				}
			}
			feedHelpRow(im);
			if (im.Check("Starts loaded", ref br.loaded, "Begin each test with a round in the chamber.")) edited = true;
		}
		{   // (0.10.15) the bolt, here rather than a tab of its own
			bool anyBolt = false;
			foreach (var b in D.bodies) if (!b.@fixed && !b.magazine && (b.rollOn || b.bolt || (br.on && br.breech == b.id))) anyBolt = true;
			if (im.Section("Bolt", anyBolt)) {
				boltTab(im);
				if (stop) return;
			}
		}
		if (im.Section("Bolt catch", br.holdOpen)) {
			if (im.Check("Holds open when empty", ref br.holdOpen, "A built-in bolt catch: once the magazine is empty, the bolt or slide is caught open on its way back.\n" +
			                                                      "Let it go by pulling it back a little and letting go, or (if ticked below) by a loaded magazine going in.\n" +
			                                                      "Or draw your own catch: a part pressed by \"The empty magazine's follower\" (Controls).")) edited = true;
			if (br.holdOpen) {
				if (im.Num("Catches at", ref br.holdAt, 0.5, "%.1f mm", "How far open it's held. 0: just far enough back to load the next round.", 0)) edited = true;
				{   // can the bolt get that far? its track's length (a slide's travel isn't known: say nothing)
					double travel = -1;
					foreach (var j in D.joints)
						if (j.type == "track" && j.a == br.breech && j.path.Count >= 2) {
							double lo = 1e9, hi = -1e9;
							foreach (var q in j.path) { lo = Math.Min(lo, q.x); hi = Math.Max(hi, q.x); }
							travel = hi - lo;
						}
					if (travel > 0 && sim.holdPoint(br) > travel + 0.1)
						im.Warn(sprintf("That's past the end of its track (%.1f mm): it never comes back that far, so it's never caught.", travel));
				}
				if (im.Check("A loaded magazine lets it go", ref br.holdReleaseMag, "Seating a magazine with rounds in it sends the bolt home (an auto-forward catch).")) edited = true;
				im.Muted("On the bench, pull it back a little and let go to release it (the slide release key isn't in this version yet).");
			}
		}
		if (im.Section("Revolving cylinder", br.cylinder.on)) {
			if (im.Check("Revolving cylinder", ref br.cylinder.on, "The chamber part is a cylinder holding several rounds round its long middle line (draw it as a Round part).\n" +
			                                                         "It turns one chamber at a time, bringing the next round in line with the barrel.\n" +
			                                                         "Only the chamber in line fires; the others wait out of the side view (they don't collide).\n" +
			                                                         "Reloading (R) swings it out: the fired cases are dumped and every chamber filled.")) edited = true;
			if (br.cylinder.on) {
				if (im.NumInt("Chambers###cylN", ref br.cylinder.chambers, 2, 12)) edited = true;
				var items = PartItems(o => !o.@fixed && !o.magazine);
				items.Insert(0, ("", "Every trigger pull"));
				Pick(im, "Turned by###cylBy", ref br.cylinder.indexBy, items, bname(br.cylinder.indexBy),
				     "What turns it one chamber.\nEvery trigger pull: double action, the pull turns it and then fires.\n" +
				     "A part: a hammer or trigger you drew turns it each time it has moved far enough, and is ready again once it comes back.");
				if (!empty(br.cylinder.indexBy)) {
					if (im.Num("Its stroke", ref br.cylinder.stroke, 0.5, "%.1f", "How far it moves to turn the cylinder one chamber: degrees if it swings on a pin, mm if it slides.\n0: 20 degrees, or 5 mm.", 0)) edited = true;
				} else if (br.ignition == "button" && !br.doubleAction) im.Warn("Turned by the trigger pull: tick Double action (Fire control) so the pull fires it too.");
				int ci = D.bodyIndex(br.chamber);
				if (ci < 0) im.Warn("The chamber part is the cylinder: choose it as the chamber's part.");
				else {
					carve.RoundAxis ax = carve.roundAxis(D.bodies[ci]);
					double t = (br.face.x - ax.o.x) * ax.dir.x + (br.face.y - ax.o.y) * ax.dir.y;
					double r = hypot(br.face.x - ax.o.x - ax.dir.x * t, br.face.y - ax.o.y - ax.dir.y * t);
					if (r < 1) im.Warn("The breech face sits on the cylinder's middle line: the chambers go round it, so put the face where the top chamber is.");
					else im.Muted(sprintf("Chambers %.1f mm from its middle line.", r));
				}
			}
		}
		if (im.Section("Fire control")) {
			// feeding, the bolt and extraction are always real parts; the hammer or striker can be built in or drawn
			int ig = br.ignition == "striker" ? 1 : 0;
			if (im.Combo("Hammer / striker###ign", ref ig, new[] { "Built in", "Drawn parts (advanced)" },
			             "Built in: no parts to draw. It still has to be cocked by the action, so the bolt or slide\n" +
			             "must open far enough between shots.\nDrawn parts: you design the hammer or striker, sear and disconnector\n" +
			             "yourself, and it fires when your part hits the primer hard enough.")) {
				br.ignition = ig == 1 ? "striker" : "button";
				if (ig == 0 && br.cockAt <= 0) br.cockAt = Math.Min(10.0, Math.Max(2.0, br.feed * 0.5));
				edited = true;
			}
			if (ig == 0) {
				int hk = br.hammer == "hammer" ? 1 : 0;
				if (im.Combo("Type###hk", ref hk, new[] { "Striker", "Hammer" }, "Only changes the wording on the bench.")) { br.hammer = hk == 1 ? "hammer" : "striker"; edited = true; }
				if (im.Check("Open bolt", ref br.openBolt, "Fires from an open bolt: the sear holds the bolt (or slide) back, open. The trigger lets it go;\n" +
				                                           "it runs forward, strips a round, chambers it and fires it as it closes (a firing pin fixed in its face).\n" +
				                                           "In semi it's caught again on the way back; in full-auto it keeps running while you hold the trigger.\n" +
				                                           "It has to come back past the sear after each shot, or it stays closed (rack it).")) edited = true;
				if (br.openBolt) {
					if (im.Num("Sear catches at###cock", ref br.cockAt, 0.5, "%.1f mm",
					           "How far open the sear holds the bolt. 0: just far enough back to pick up the next round.\n" +
					           "The bolt must come back at least this far after a shot to be caught.", 0)) edited = true;
				} else if (im.Num("Cocks after###cock", ref br.cockAt, 0.5, "%.1f mm",
				                  "How far the bolt or slide must open to cock it again. The shot is only ready once the action\n" +
				                  "has cycled at least this far. 0 means it is always cocked.", 0)) edited = true;
				string[] modes = { "semi", "auto", "burst" };
				int fm = br.fireMode == "auto" ? 1 : br.fireMode == "burst" ? 2 : 0;
				if (im.Combo("Fire mode###fm", ref fm, new[] { "Semi-automatic", "Full-auto", "Burst" })) { br.fireMode = modes[fm]; br.autoFire = fm == 1; edited = true; }
				if (fm == 2 && im.NumInt("Shots per burst###burst", ref br.burst, 2, 10)) edited = true;
				if (!br.openBolt) {
					if (im.Check("Double action", ref br.doubleAction, "Pulling the trigger cocks and drops it, so it also fires when it wasn't cocked\n(revolvers, double-action pistols).")) edited = true;
					if (im.Num("Lock time", ref br.lockTime, 0.1, "%.1f ms", "Time from the trigger breaking to the shot, while the hammer or striker falls.", 0)) edited = true;
				}
			} else {
				Pick(im, "Hits the primer###str", ref br.striker, PartItems(), empty(br.striker) ? "Choose..." : bname(br.striker));
				if (empty(br.striker)) im.Warn("Choose the striker or firing pin part.");
				if (im.Num("Needs speed", ref br.igniteSpeed, 0.1, "%.1f m/s", "The tip must reach the primer at least this fast.", 0)) edited = true;
				PointRow(im, "The tip", "tip", ref br.strikerTip, "Where the striker's tip is: along the gun, and up (mm).");
				if (im.Button("Place the tip", "Click the tip of the striker or firing pin in the view.", w.tool == Tool.StrikerTip, true)) w.PlaceTool(Tool.StrikerTip);
				im.Muted("Semi or full-auto is up to your parts: the sear, disconnector and trigger you draw. For an open bolt, draw a sear that holds the bolt back and a firing pin welded into the bolt face: it fires as the bolt slams home.");
			}
		}
		if (im.Section("Gas", br.gas.Count > 0)) gasSection(im);
		if (im.Section("Made for NPCs", D.npcGun.on)) {
			ref var g = ref D.npcGun;
			if (im.Check("NPC gun", ref g.on, "For NPCs to carry, like the simple guns enemies carry in some games.\n" +
			                                  "It never needs reloading and never runs out, isn't worked part by part, and isn't animated:\n" +
			                                  "it just fires its cartridge's bullet this fast and this wide. Players can't take one.")) edited = true;
			if (g.on) {
				if (im.Num("Rate of fire", ref g.rpm, 10, "%.0f a minute", "How fast it fires while the NPC holds the trigger.", 1, 3000)) edited = true;
				if (im.NumInt("Shots per pull###npcburst", ref g.burst, 1, 50, "%d", "1: single shots. More: bursts.")) edited = true;
				if (im.Num("Spread###npcspread", ref g.spread, 0.1, "%.1f\u00b0", "How wide its shots go. NPC guns are meant to be a bit bad: about 2 for a rifle, 5 for a cheap SMG.", 0, 45)) edited = true;
				if (im.Num("Damage to you", ref g.damage, 1, g.damage > 0 ? "%.0f a hit" : "from its bullet", "How much of your 100 health a hit takes.\n" +
				           "0: worked out from its cartridge's bullet (about 8 for a 9 mm, 30 for an intermediate rifle round, 55 for a full-power one).", 0, 1000)) edited = true;
				im.Muted("Give it to an NPC in the NPC editor (In a fight > With a gun). The parts you drew are just its look.");
			} else im.Muted("Off: a normal gun, for players.");
		}
		if (im.Button("Remove firing system", "Takes the firing system off: the parts stay, nothing fires.", false, true)) {
			br.on = false;
			Commit();
			stop = true;
		}
	}

	// (0.9.41) a sight line with an offset, so guns can have offset sights
	void sightsSection(Im im) {
		ref var sg = ref D.sights;
		bool on = sg.on;
		if (im.Check("Aim along a sight line", ref on, "The line you aim along, from the rear sight to the front sight's tip. Aiming puts your eye on it,\n" +
		                                               "and the gun is sighted in so the bullets meet it.\nOff: you look just over the top of the gun.")) {
			if (on) autoSights(D); else sg.on = false;
			edited = true;
		}
		if (!sg.on) return;
		im.Muted("Type where the sights are (y is down: smaller is higher).");
		if (im.Num("Rear sight along", ref sg.rear.x, 0.5, "%.1f mm", "How far along the gun the rear sight is.", -1e9)) edited = true;
		if (im.Num("Rear sight height", ref sg.rear.y, 0.25, "%.1f mm", "The rear sight's notch or aperture (y is down: smaller is higher).", -1e9)) edited = true;
		if (im.Num("Front sight along", ref sg.front.x, 0.5, "%.1f mm", "How far along the gun the front sight is.", -1e9)) edited = true;
		if (im.Num("Front sight height", ref sg.front.y, 0.25, "%.1f mm", "The front post's tip (y is down: smaller is higher).", -1e9)) edited = true;
		if (im.Num("Off to the side", ref sg.z, 0.5, "%.1f mm", "Sights set off the gun's middle, across it: minus is the left side, plus the right.\n" +
		                                                        "A Bren's or a Chauchat's sights sit off to the left of the magazine on top.", -1e9)) edited = true;
		double half = 0;   // (half the gun's width at the rear sight, to put them just off its side)
		foreach (var b in D.bodies) {
			if (b.magazine) continue;
			double x0 = 1e9, x1 = -1e9;
			foreach (var p in b.pts) { x0 = Math.Min(x0, p.x); x1 = Math.Max(x1, p.x); }
			if (sg.rear.x >= x0 && sg.rear.x <= x1) half = Math.Max(half, Math.Abs(b.z) + b.thick / 2);
		}
		im.BeginRow("sightside");
		if (im.Button("Left side###sleft", "Off to the left, clear of the gun's side (as a Bren's).")) { sg.z = -round(half + 12); edited = true; }
		if (im.Button("Middle###smid")) { sg.z = 0; edited = true; }
		if (im.Button("Right side###sright")) { sg.z = round(half + 12); edited = true; }
		im.EndRow();
		if (im.Num("Sighted in at", ref sg.zeroM, 1, sg.zeroM > 0 ? "%.0f m" : "Usual", "The distance the bullets cross the sight line (and for offset sights, come in to it).\n0: 25 m for a gun held in one hand, 100 m in two.", 0, 1500)) edited = true;
		if (im.Check("Your eye on the line when aiming", ref sg.eyeOn, "Aiming (in Pose and on the range) puts your eye on this line; only how far back it is stays\n" +
		                                                              "as you posed it. Off: the eye stays where you posed it.")) edited = true;
		if (im.Button("Lay it along the top of the gun", null, false, true)) { double keepZ = sg.z; autoSights(D); D.sights.z = keepZ; edited = true; }
		if (Math.Abs(D.sights.front.x - D.sights.rear.x) < 5) im.Warn("The front sight should be in front of the rear sight.");
	}

	void gasSection(Im im) {
		var br = D.breech;
		im.Muted("A port drilled into the bore lets gas out behind the bullet to push a part you drew: a short-stroke tappet, " +
		         "a long-stroke piston welded to the carrier, or the carrier itself (direct impingement). It pushes until the " +
		         "piston has moved its stroke and the gas escapes. Give the piston a spring to bring it back.");
		int remove = -1;
		for (int gi = 0; gi < br.gas.Count; gi++) {
			GasPortDef g = br.gas[gi];
			bool ch = false;
			im.Accent(br.gas.Count > 1 ? "Gas port " + (gi + 1) : "Gas port");
			if (br.more.Count > 0) {
				var bores = new List<string>();
				for (int k = 0; k <= br.more.Count; k++) bores.Add(k == 0 ? "1 (the first)" : (k + 1).ToString());
				int cur = clamp(g.chamber, 0, br.more.Count);
				if (im.Combo("Bore###gb" + gi, ref cur, bores)) { g.chamber = cur; ch = true; }
			}
			int kk = clamp(g.chamber, 0, br.more.Count);
			V2 f = kk == 0 ? br.face : br.more[kk - 1].face, mz = kk == 0 ? br.muzzle : br.more[kk - 1].muzzle;
			double L = hypot(mz.x - f.x, mz.y - f.y);
			if (im.Num("Port at###gat" + gi, ref g.at, 1, "%.0f mm", "How far along the bore from the breech face. Nearer the chamber the gas is hotter and\n" +
			                                                         "stronger (and comes sooner); nearer the muzzle, weaker. Past the muzzle: nothing.", 0)) ch = true;
			if (L > 1) im.Muted(sprintf("The bore is %.0f mm long.", L));
			if (L > 1 && g.at > L) im.Warn("The port is past the muzzle: no gas reaches it.");
			if (im.Num("Port size###gport" + gi, ref g.portDia, 0.1, "%.1f mm", "The hole's diameter. Bigger lets the gas fill the cylinder faster: a harder push.", 0.3, 10)) ch = true;
			string piston = g.piston;
			if (Pick(im, "Pushes###gp" + gi, ref piston, PartItems(o => !o.@fixed && !o.magazine), empty(piston) ? "Choose..." : bname(piston), "The part the gas drives: the piston, or the carrier itself.")) { g.piston = piston; ch = true; }
			if (empty(g.piston)) im.Warn("Choose the part the gas pushes.");
			if (im.Num("Piston size###gpd" + gi, ref g.pistonDia, 0.1, "%.1f mm", "The piston's diameter: the gas pressure on its face is the push. Bigger pushes harder.", 2, 60)) ch = true;
			if (im.Num("Gas stroke###gst" + gi, ref g.stroke, 0.5, "%.1f mm", "How far the piston moves before the gas gets past it and escapes. Longer: a longer push.", 0.5, 300)) ch = true;
			if (im.Num("Push angle###gdir" + gi, ref g.dir, 1, "%.0f\u00b0", "Which way the gas pushes, turned from straight back along the bore. 0: straight back.")) ch = true;
			if (ch) { br.gas[gi] = g; edited = true; }
			if (im.Button("Remove this port###grem" + gi, null, false, true)) remove = gi;
		}
		if (remove >= 0) { br.gas.RemoveAt(remove); edited = true; }
		if (im.Button("Add a gas port", null, false, true)) {
			var g = new GasPortDef();
			double L = br.hasMuzzle ? hypot(br.muzzle.x - br.face.x, br.muzzle.y - br.face.y) : 200;
			g.at = round(L * 0.6);
			br.gas.Add(g);
			edited = true;
		}
	}

	// ---------------------------------------------------------------- the magazine (under Feeding)
	void magazineTab(Im im) {
		var mags = new List<int>();
		for (int i = 0; i < D.bodies.Count; i++) if (D.bodies[i].magazine) mags.Add(i);
		int pick = -1;
		if (Picked && D.bodies[w.sel].magazine) pick = w.sel;
		if (pick < 0) foreach (int i in mags) if (D.bodies[i].id == magPickId) pick = i;
		if (pick < 0 && mags.Count > 0) pick = mags[0];
		if (mags.Count == 0) {
			im.Accent("No magazine");
			im.Muted("This gun is loaded by hand: R puts rounds straight into an open chamber, and the test works the action for each shot.");
			if (Picked) {
				BodyDef b = D.bodies[w.sel];
				if (im.Button(sprintf("Make %s a magazine###makemag", empty(b.name) ? "the selected part" : b.name), null, false, true)) { makeRemovableMag(b); edited = true; }
			} else im.Muted("To add one: draw its outline (or a part to hold the rounds), select it, and make it a magazine here.");
			return;
		}
		if (mags.Count > 1) {
			im.BeginRow("mags");
			foreach (int i in mags) {
				var m = D.bodies[i];
				if (im.Button(nameOf(m) + "###mag" + m.id, null, i == pick)) { magPickId = m.id; w.sel = i; }
			}
			im.EndRow();
		}
		BodyDef mb = D.bodies[pick];
		magPickId = mb.id;
		im.BeginRow("magname");
		im.Accent(nameOf(mb));
		if (w.sel != pick && im.SmallButton("Select it###magsel")) w.sel = pick;
		im.EndRow();
		magazineEditor(im, mb, pick);
		if (fit.gunMagazine(D) >= 0) {   // (0.10.6) a longer one, fitted as an attachment from the bench or a crate
			im.Heading("Extended magazine");
			im.NumInt("More rounds###xmag", ref extraRounds, 1, 100);
			if (im.Button("Make an extended magazine", null, false, true)) {
				string err = "";
				Design x = fit.makeExtendedMagazine(D, extraRounds, ref err);
				if (!empty(err)) w.Toast(err + ".");
				else {
					string name = Doc.SafeFileName(x.name);
					bool ok = false;
					if (files != null) { files.makeDirs(Doc.ATTACHMENTS); ok = files.write(Doc.ATTACHMENTS + "/" + name + ".json", designToJson(x, true)); }
					w.Toast(ok ? "Saved " + name + " to your Attachments: fit it on the test bench (Attachments) or take it from a crate on the range." : "Couldn't save " + name + ".");
				}
			}
			im.Muted("A copy of this magazine that holds more: longer, fitted in its place like any attachment. Open it from your Attachments to reshape it.");
		}
	}
	// keeps a magazine well's tilts one to a point (the original does it every frame)
	static void fitAng(JointDef j) { while (j.pathAng.Count < j.path.Count) j.pathAng.Add(0); while (j.pathAng.Count > j.path.Count) j.pathAng.RemoveAt(j.pathAng.Count - 1); }
	void magazineEditor(Im im, BodyDef b, int bi) {
		int kind = !b.magazine ? 0 : b.magFixed ? 2 : 1, wasKind = kind;
		im.Combo("Magazine###magkind", ref kind, new[] { "Not a magazine", "Removable", "Built in" },
		         "Removable: you swap it. It slides in and out along its insertion path (the green line).\n" +
		         "Built in: part of the gun, like an internal box or a tube. You load it in place,\n" +
		         "a round at a time or topped up on the bench.");
		if (kind != wasKind) {
			string id = b.id;
			void dropWell() { D.joints.RemoveAll(j => j.type == "magwell" && j.a == id); }
			if (kind == 0) { b.magazine = false; b.magFixed = false; b.ghost = false; if (b.layer == "none") b.layer = "ABC"; dropWell(); }
			else if (kind == 1) makeRemovableMag(b);
			else { b.magazine = true; b.magFixed = true; b.@fixed = true; b.layer = "none"; dropWell(); builtInBox(b); }
			edited = true;
		}
		if (!b.magazine) return;
		welllessFix(im, b);
		if (im.NumInt("Capacity###cap", ref b.magCap, 1, 200, "%d rounds")) {
			if (b.gen.on && !b.gen.byHand) generateMagazine(D, bi);   // (a fitted one is fitted to its new capacity)
			edited = true;
		}
		if (!(b.gen.on && !b.gen.byHand) && b.roundStyle != "line") {   // any box magazine can stick out to the side (a fitted one: Position below)
			int sw = b.sideways > 0 ? 2 : b.sideways < 0 ? 1 : 0;
			if (im.Combo("Sticks out###sideways", ref sw, new[] { "Where it's drawn", "Left side", "Right side" },
			             "Draw it below the gun like any magazine, with its top round under the bolt.\n" +
			             "Left or right side: on the bench it swings out across the gun about that top round,\n" +
			             "like a Sten's or a Sterling's. The bolt strips the round lying at its mouth and pushes it back in\n" +
			             "as it rides over it; released, it slides out sideways. In the designer it stays where you drew it.\n" +
			             "Cut an opening in the receiver's wall for it (Holes), or it goes through the wall.")) {
				b.sideways = sw == 2 ? 1 : sw == 1 ? -1 : 0; edited = true;
			}
		}
		{   // how the rounds sit inside: side by side or nose to tail
			int st = b.roundStyle == "line" ? 1 : 0;
			if (im.Combo("Rounds sit###rstyle", ref st, new[] { "Side by side", "Nose to tail" },
			             "Side by side: stacked across the path, like a box magazine.\nNose to tail: one behind another along the path, like a tube under a barrel.")) {
				b.roundStyle = st == 1 ? "line" : "side"; edited = true;
				if (st == 1) b.tubeFeed = "physical";   // (a tube made now feeds the real way)
			}
			if (st == 1 && D.breech.physicalFeed) {
				int tf = b.tubeFeed == "physical" ? 0 : 1;
				if (im.Combo("Rounds leave###tubefeed", ref tf, new[] { "Pushed out of the mouth", "When the action opens (simple)" },
				             "Pushed out: the tube's spring pushes each round out of its mouth, head first, as a real round.\n" +
				             "Something you draw has to take it from there, like a lifter that raises it to the bore,\n" +
				             "and anything in the way (a lifter that's up) holds the next one back.\n" +
				             "When the action opens: the round simply reaches the chamber once the action has opened far enough.")) {
					b.tubeFeed = tf == 0 ? "physical" : "simple"; edited = true;
				}
			}
			if (b.roundPath.Count >= 2) im.Muted(sprintf("Round path: %d points. The first is where rounds are fed from.", b.roundPath.Count));
			else im.Muted(st == 1 ? "Laid out along the magazine automatically, from its mouth." : "Laid out automatically.");
			ToolPanels.RoundPathButton(im, w, b);
			if (b.roundPath.Count > 0 && im.Button("Automatic###autopath", "Forget the round path: the rounds are laid out automatically.")) { b.roundPath.Clear(); edited = true; }
			if (st == 0) {   // a belt instead of a spring
				int by = empty(b.feedPawl) ? 0 : 1;
				if (im.Combo("Moved by###movedby", ref by, new[] { "Its spring", "A pawl (a belt)" },
				             "Its spring: a follower pushes each round up to the lips (a box).\n" +
				             "A pawl: a belt. A part you choose moves it on one round each time it travels the stroke\n" +
				             "away from where it rests and comes back. The next round lies in the tray at the first point\n" +
				             "of the round path; the rest of the belt hangs out of the side. A round still in the tray stops the belt.")) {
					if (by == 0) b.feedPawl = "";
					else { b.feedPawl = D.breech.on ? D.breech.breech : ""; if (empty(b.feedPawl)) foreach (var o in D.bodies) if (!o.@fixed && !o.magazine) { b.feedPawl = o.id; break; } }
					edited = true;
				}
				if (by == 1) {
					pBody(im, "Pawl###pawl", ref b.feedPawl, false, "The part whose stroke moves the belt: the bolt itself, or an arm you draw and link to it.");
					if (im.Num("Pawl stroke", ref b.pawlStroke, 0.5, "%.1f mm", "How far the pawl must travel from where it rests to catch the next link.\nLonger than the part can actually travel, and the belt never moves.", 0.5, 500)) edited = true;
					if (b.roundPath.Count < 2) im.Warn("Draw the round path: its first point is where the round lies in the tray.");
				}
			}
			{
				int ck = b.clip == "stripper" ? 1 : b.clip == "enbloc" ? 2 : 0;
				if (im.Combo("Loaded with###clip", ref ck, new[] { "Loose rounds", "Stripper clips", "En-bloc clip" },
				             "Loose rounds: reloading fills it.\n" +
				             "Stripper clips: R opens the action (if it's shut), strips one clip's worth in over the magazine and closes it\n" +
				             "on the top round.\n" +
				             "En-bloc clip: the clip goes in with the rounds. Only a full clip fits, so it can't be topped up,\n" +
				             "and the empty clip is thrown out after the last round.")) {
					b.clip = ck == 1 ? "stripper" : ck == 2 ? "enbloc" : "none"; edited = true;
				}
				if (ck == 1) {
					int top = Math.Max(2, b.magCap);
					if (im.NumInt("Rounds per clip###clipsize", ref b.clipSize, 1, top, "%d rounds", "How many rounds one clip holds. R tops up one clip's worth.")) edited = true;
				}
			}
		}
		int mi = magwellIndex(b.id);
		if (mi >= 0 && magSideOf(b) != 0) im.Muted(sprintf("It sticks out of the %s side: it slides in and out sideways, across the gun.", magSideOf(b) > 0 ? "right" : "left"));
		else if (mi >= 0 && D.joints[mi].path.Count >= 2) {
			var j = D.joints[mi];
			double dx = back(j.path).x - j.path[0].x, dy = back(j.path).y - j.path[0].y;
			double travel = hypot(dx, dy), ang = Math.Atan2(dx, dy) / (PI / 180), t0 = travel, a0 = ang;
			if (j.path.Count == 2) {   // a straight path: its length and angle
				bool ch = im.Num("Drop-out travel", ref travel, 1, "%.1f mm", "How far it slides to come out of its well.");
				ch |= im.Num("Well angle", ref ang, 1, "%.1f\u00b0", "0 is straight down.");
				if (ch && (travel != t0 || ang != a0)) {
					travel = Math.Max(5.0, travel);
					V2 f = j.path[0];
					j.path = new List<V2> { f, new V2(f.x + travel * Math.Sin(ang * PI / 180), f.y + travel * Math.Cos(ang * PI / 180)) };
					fitAng(j);
					if (b.gen.on && ang != a0) { b.gen.angle = ang; generateMagazine(D, bi); }   // (this is what turns it, even right over)
					edited = true;
				}
			}
			// the insertion path: bends, and how far the magazine has rocked at each point (rock-in magazines)
			for (int k = 1; k < j.path.Count; k++) {
				double t = k < j.pathAng.Count ? j.pathAng[k] : 0;
				if (im.Num((k + 1 == j.path.Count ? "Tilt at the mouth" : sprintf("Tilt at bend %d", k)) + "###tilt" + k, ref t, 0.5, "%.1f\u00b0",
				           "How far the magazine has rocked by the time it reaches this point.\nRock-in magazines go in at an angle and rock back as they seat.")) {
					fitAng(j); j.pathAng[k] = t; edited = true;
				}
			}
			im.BeginRow("bends");
			if (im.Button("Add a bend", "Adds a point to the insertion path, halfway along its last stretch.")) {
				fitAng(j);
				int n = j.path.Count;
				V2 a = j.path[n - 2], c = j.path[n - 1];
				j.path.Insert(n - 1, new V2((a.x + c.x) / 2, (a.y + c.y) / 2));
				j.pathAng.Insert(n - 1, (j.pathAng[n - 2] + j.pathAng[n - 1]) / 2);
				edited = true;
			}
			im.BeginDisabled(j.path.Count <= 2);
			if (im.Button("Straighten")) {
				fitAng(j);
				j.path = new List<V2> { j.path[0], back(j.path) };
				j.pathAng = new List<double> { j.pathAng[0], back(j.pathAng) };
				edited = true;
			}
			im.EndDisabled();
			im.EndRow();
			pBody(im, "Well is in###wellb", ref j.b, true);
			var rel = PartItems(o => o.id != b.id);
			rel.Insert(0, ("", "The key only"));
			Pick(im, "Released by###rel", ref j.rel, rel, bname(j.rel));
			if (!empty(j.rel) && im.Num("when it moves###relat", ref j.releaseAt, 0.5, "%.1f mm")) edited = true;
		}
		bool gen = b.gen.on;
		if (im.Check("Fit to cartridge", ref gen, "Shapes the magazine around the cartridge: the body, lips and follower.")) {
			b.gen.on = false;
			if (gen) generateMagazine(D, bi);
			edited = true;
		}
		if (b.gen.on && b.gen.byHand) {
			im.Muted("Reshaped by hand: it keeps the shape you gave it.");
			if (im.Button("Fit it to the cartridge again", "Back to the fitted shape, sized by the cartridge and capacity, its rounds laid out automatically.", false, true)) {
				b.gen.byHand = false; b.gen.extraH = b.gen.extraW = 0; b.roundPath.Clear();
				generateMagazine(D, bi); edited = true;
			}
		}
		if (b.gen.on && !b.gen.byHand) {
			bool regen = false;
			{   // where it sits: under the gun, on top, or sticking out of either side
				int pos = magSideOf(b) > 0 ? 3 : magSideOf(b) < 0 ? 2 : Math.Abs(Math.IEEERemainder(b.gen.angle, 360.0)) > 90 ? 1 : 0;
				if (im.Combo("Position###magpos", ref pos, new[] { "Below", "On top", "Left side", "Right side" },
				             "Below or on top: it sits in the side view, and drops out of its well.\n" +
				             "Left or right side: it's shaped below the gun (curve, length, stack all work), and on the bench it\n" +
				             "swings out across the gun about its top round, like a Sten's or a Sterling's.\n" +
				             "Cut an opening in the receiver wall for it (Holes), or it goes through the wall.")) {
					bool wasSide = b.gen.side != 0;
					b.gen.side = 0;
					b.sideways = pos == 3 ? 1 : pos == 2 ? -1 : 0;
					b.gen.angle = pos == 1 ? 180 : 0;
					if (wasSide) b.z = 0;
					int wi = magwellIndex(b.id);   // a fresh straight well, the new way out
					if (wi >= 0) {
						var j = D.joints[wi];
						while (j.path.Count > 2) j.path.RemoveAt(j.path.Count - 1);
						if (j.path.Count == 2) j.path[1] = new V2(j.path[0].x + Math.Sin(b.gen.angle * PI / 180), j.path[0].y + Math.Cos(b.gen.angle * PI / 180));
						if (j.pathAng.Count > j.path.Count) fitAng(j);
					}
					regen = true;
				}
			}
			if (im.Num("Curve", ref b.gen.curve, 1, "%.0f\u00b0", "How far it bends forward over its length (a banana magazine).", -15, 80)) regen = true;
			if (im.Num("Wall", ref b.gen.wall, 0.1, "%.1f mm", null, 0.6, 4)) regen = true;
			if (b.gen.side == 0) {   // its size: as fitted, or longer / wider than it needs to be
				double Lh = b.gen.H, Wd = b.gen.W;
				if (im.Num("Length###maglen", ref Lh, 0.5, "%.1f mm", "From the lips to the floorplate. Fitted: just long enough for its capacity.\nLonger leaves room below the follower; shorter than its rounds need, and they won't all fit.")) {
					b.gen.extraH += Lh - b.gen.H; regen = true;
				}
				if (im.Num("Width###magwid", ref Wd, 0.5, "%.1f mm", "Front to back. Fitted: the round's length plus the walls.")) { b.gen.extraW += Wd - b.gen.W; regen = true; }
				if ((b.gen.extraH != 0 || b.gen.extraW != 0) && im.Button("Back to the fitted size", null, false, true)) { b.gen.extraH = b.gen.extraW = 0; regen = true; }
			}
			if (regen) { generateMagazine(D, bi); edited = true; }
			im.Muted(sprintf("%s, %d rounds: %.0f mm long.", D.breech.cart.name, b.magCap, b.gen.H));
		}
		{   // how the rounds sit and come out: any box magazine, fitted or drawn by hand
			double rd = 0, fd = 90;
			if (magFeedAngles(D, b, ref rd, ref fd)) {
				im.Heading("Rounds inside");
				int st = magStackOf(b) - 1;
				if (im.Combo("Stack###stack", ref st, new[] { "Single", "Double" },
				             "Single: one column of rounds. Double: two staggered columns, about half as long for the same rounds.\n" +
				             "Works on any magazine: fitted, reshaped or drawn by hand. A fitted one is refitted; your shape is kept.")) {
					b.magStack = st + 1;
					if (b.gen.on) { b.gen.stack = st + 1; if (!b.gen.byHand) generateMagazine(D, bi); }
					edited = true;
				}
				if (magStackOf(b) == 2) {
					int fp = b.doubleFeed ? 1 : 0;
					if (im.Combo("Feeds from###feedpos", ref fp, new[] { "Single position (centre)", "Double position (alternating)" },
					             "Single position: the two columns taper into one, and every round feeds from the centre.\n" +
					             "Straight in, so short pistol rounds like it; the taper's friction costs some spring (about a fifth).\n" +
					             "Double position: rounds feed alternately from the left and right lips.\n" +
					             "Easy on the spring, but each round comes in at an angle sideways: fine for long rifle rounds,\n" +
					             "marginal for 9 mm, and fat short rounds like .45 ACP may not make it into the chamber.")) {
						b.doubleFeed = fp == 1; edited = true;
					}
				}
				angleRow(im, "Round angle", "rndset", ref b.roundSet, ref b.roundAngle, rd, -60, 60,
				         "The angle the top round lies at, from the bore: 0 is parallel to it, + nose up.\n" +
				         "It slides off the lips along this line when the bolt pushes it. Nose up meets the feed ramp\n" +
				         "and chamber sooner; nose down can stub on the ramp or the barrel's face (failure to feed).");
				angleRow(im, "Feed direction", "fdset", ref b.feedSet, ref b.feedAngle, fd, -180, 180,
				         "The way the follower pushes the rounds out, from the bore: 90 is straight up toward it,\n" +
				         "less leans forward, more leans back. A raked or curved magazine feeds at its own angle;\n" +
				         "set this to match where the lips actually present the round. Kept at least 25\u00b0 off the round's line.");
			}
		}
		// feed lips and spring: fitted to the cartridge to start with; these nudge them (physical feeding only)
		im.Heading("Feed lips and spring");
		if (!D.breech.physicalFeed) im.Muted("These only matter with Feeding set to Realistic (Rounds and cases).");
		if (im.Num("Lip height", ref b.lipHeight, 0.1, "%.1f mm", "Raises (+) or lowers (-) the top round from where the lips normally hold it.\n" +
		                                                         "Too low and the breech face rides over its rim instead of pushing it (failure to feed).", -5, 5)) edited = true;
		{   // (0.10.19) how far the bolt pushes the round before the lips let it go
			double lr = b.lipRelease * 100;
			if (im.Num("Lips let go at", ref lr, 1, "%.0f%%", "How far the bolt pushes the top round forward before the lips let go of it,\n" +
			           "as a share of the round's length. Late (45%, the usual) suits pistol rounds. A long rifle round\n" +
			           "held that long is still down at the magazine when its nose reaches the chamber, and jams:\n" +
			           "let it go early (about 15%) so it can climb the feed ramp.", 10, 95)) { b.lipRelease = lr / 100; edited = true; }
		}
		{
			double sp = b.magSpring * 100;
			if (im.Num("Spring strength", ref sp, 1, "%.0f%%", "The follower spring, against a standard one (100%).\n" +
			           "A weak spring brings the next round up slowly: a fast action or a long magazine outruns it\n" +
			           "and the breech closes on nothing (failure to feed). Pistols that cycle fast feel it first; a bolt action you work by hand barely does.", 10, 300)) { b.magSpring = sp / 100; edited = true; }
		}
		if ((b.lipHeight != 0 || b.magSpring != 1 || b.lipRelease != 0.45) && im.Button("Reset lips and spring", null, false, true)) {
			b.lipHeight = 0; b.lipRelease = 0.45; b.magSpring = 1; edited = true;
		}
	}
	// an angle worked out from the magazine's shape, or set by hand
	void angleRow(Im im, string label, string id, ref bool set, ref double val, double autoVal, double lo, double hi, string tip) {
		im.BeginRow("ang" + id);
		double v = set ? val : autoVal;
		im.BeginDisabled(!set);
		if (im.Num(label + "###" + id + "v", ref v, 0.5, set ? "%.1f\u00b0" : "%.1f\u00b0 (automatic)", tip, lo, hi)) { val = v; edited = true; }
		im.EndDisabled();
		bool on = set;
		if (im.Check("Set by hand###" + id, ref on, "Ticked: set by hand. Unticked: worked out from the magazine's shape.")) { set = on; if (on) val = round(autoVal); edited = true; }
		im.EndRow();
	}

	// ---------------------------------------------------------------- the bolt (0.9.7): how it opens, how far it turns, its lugs, its handle
	void boltTab(Im im) {
		var bolts = new List<int>();
		for (int i = 0; i < D.bodies.Count; i++) {
			var bb = D.bodies[i];
			if (bb.@fixed || bb.magazine) continue;
			if (bb.rollOn || bb.bolt || (D.breech.on && D.breech.breech == bb.id)) bolts.Add(i);
		}
		int pick = -1;
		if (Picked) foreach (int i in bolts) if (i == w.sel) pick = i;
		if (pick < 0) foreach (int i in bolts) if (D.bodies[i].id == boltPickId) pick = i;
		if (pick < 0) foreach (int i in bolts) if (D.breech.on && D.bodies[i].id == D.breech.breech) pick = i;
		if (pick < 0 && bolts.Count > 0) pick = bolts[0];
		if (pick < 0) {
			im.Accent("No bolt");
			im.Muted("The bolt is the part that closes the breech behind the round. Draw it, select it, and make it the bolt here.");
			if (Picked && !D.bodies[w.sel].@fixed) {
				BodyDef sb = D.bodies[w.sel];
				if (im.Button(sprintf("Make %s the bolt###makebolt", empty(sb.name) ? "the selected part" : sb.name), null, false, true)) { sb.bolt = true; D.breech.breech = sb.id; edited = true; }
			}
			return;
		}
		if (bolts.Count > 1) {
			im.BeginRow("bolts");
			foreach (int i in bolts) {
				var m = D.bodies[i];
				if (im.Button(nameOf(m) + "###bolt" + m.id, null, i == pick)) { boltPickId = m.id; w.sel = i; }
			}
			im.EndRow();
		}
		BodyDef b = D.bodies[pick];
		boltPickId = b.id;
		im.BeginRow("boltname");
		im.Accent(nameOf(b));
		if (w.sel != pick && im.SmallButton("Select it###boltsel")) w.sel = pick;
		im.EndRow();
		string kind = boltActionKind(D, pick);
		// ---- how it opens
		if (im.Section("How it opens")) {
			var ways = new[] {
				("turn", "Turning bolt", "Lift the handle to turn the bolt and free its lugs, then draw it back (a Mauser, a Lee-Enfield)."),
				("straight", "Straight pull, turning head", "Pull the handle straight back: it's on a bolt body whose cam turns the bolt's head to unlock it\n(a Steyr-Mannlicher 1895, a Schmidt-Rubin). Adds the bolt body."),
				("tilt", "Straight pull, tilting bolt", "Pull the handle straight back: an operating handle lifts the bolt's back out of a notch in the receiver,\nthen draws it back (a Lee Navy). Adds the operating handle. Anything you drew right above the bolt's back can stop it lifting."),
				("slide", "Slides, no lock", "It just slides (a blowback bolt, a pump's bolt): nothing locks it but what you draw."),
			};
			foreach (var (key, label, tip) in ways) {
				bool on = kind == key || (kind == "fixed" && key == "slide");
				if (im.Button(label + "###way" + key, tip, on, true) && !on) {
					string err = "";
					string id = b.id;
					if (key == "turn") err = makeTurnBolt(D, pick);
					else if (key == "straight") err = makeStraightPull(D, pick);
					else if (key == "tilt") err = makeTiltingBolt(D, pick);
					else { makeTurnBolt(D, pick); int k = D.bodyIndex(id); if (k >= 0) D.bodies[k].rollOn = false; }
					if (!empty(err)) w.Toast(err);
					if (w.sel == pick) w.sel = D.bodyIndex(id);
					Commit();
					stop = true;
					return;
				}
			}
		}
		if (!b.rollOn && kind != "tilt") im.Muted("It doesn't turn: give it a way to lock above, or draw what holds it.");
		// ---- the turn
		if (b.rollOn && im.Section("How far it turns")) {
			double deg = b.rollMax - b.rollMin;
			if (im.Num("Turn", ref deg, 5, "%.0f\u00b0", "How far it turns from locked to open (a Mauser 90, a Lee-Enfield 60).", 5, 180)) { b.rollMax = b.rollMin + deg; edited = true; }
			im.BeginRow("turnq");
			foreach (int q in new[] { 45, 60, 70, 90 })
				if (im.Button(sprintf("%d\u00b0###tq%d", q, q), null, Math.Abs(deg - q) < 0.5)) { b.rollMax = b.rollMin + q; edited = true; }
			im.EndRow();
			double un = boltUnlockDeg(b);
			if (un > Math.Abs(b.rollMax - b.rollMin) + 1e-6) im.Bad(sprintf("Its lugs need %.0f\u00b0 to clear their seats, more than it turns: it will never open.", un));
			else im.Muted(sprintf("It's free to draw back once it has turned %.0f\u00b0.", un));
		}
		// ---- lugs
		if (b.rollOn && im.Section("Locking lugs")) {
			if (im.Check("Design its lugs", ref b.lugs.on, "Lugs on the bolt that lock behind shoulders in the receiver. Their size decides how far it must turn to\n" +
			                                               "free them and whether they hold the shot. Off: it locks as if it had them (lugs drawn as parts still lock it by their shape).")) edited = true;
			if (b.lugs.on) {
				ref var lg = ref b.lugs;
				if (im.NumInt("How many###lugn", ref lg.count, 1, 12, "%d", "Spaced evenly round the bolt (two on a Mauser; seven on an AR-15's bolt).")) edited = true;
				if (im.Num("Length###luglen", ref lg.length, 0.5, "%.1f mm", "Along the bolt.", 0.5)) edited = true;
				if (im.Num("Height###lugh", ref lg.height, 0.25, "%.1f mm", "How far each stands out from the bolt.", 0.2)) edited = true;
				if (im.Num("Width###lugw", ref lg.width, 1, "%.0f\u00b0", "How much of the way round the bolt each covers. A lug turns through its own width to leave its seat.", 2, 300)) edited = true;
				int where = lg.rear ? 1 : 0;
				if (im.Combo("Where###lugwhere", ref where, new[] { "At the head", "At the back" }, "At the bolt's head (a Mauser), or at its back (a Lee-Enfield).")) { lg.rear = where == 1; edited = true; }
				if (im.Num((lg.rear ? "From the back" : "From the front") + "###lugat", ref lg.at, 0.5, "%.1f mm", "How far in from that end.", -50)) edited = true;
				if (im.Num("Turned round###lugang", ref lg.angle, 5, "%.0f\u00b0", "Where the first sits round the bolt when locked (0: toward you).")) edited = true;
				colourRow(im, "Colour", ref lg.color, b.color, "lugcol");
				string why = "";
				double k = lugStrength(D, b, ref why);
				if (k >= 2) im.Accent(sprintf("Holds %.1fx the shot's push.", k));
				else if (k >= 1) im.Warn(sprintf("Holds %.1fx the shot's push: little to spare.", k));
				else im.Bad(sprintf("Holds only %.2fx the shot's push: they'll shear on the first shot.", k));
				if (!empty(why)) im.Muted(why);
				im.Muted(sprintf("Made of %s (the bolt's material).", materialOf(b.material).name));
			}
		}
		// ---- the handle (a straight pull's is on its bolt body or operating handle)
		int hi = pick;
		if (kind == "straight" || kind == "tilt")
			for (int i = 0; i < D.bodies.Count; i++) if (D.bodies[i].ctrl == "handle" && (D.bodies[i].name == "Bolt body" || D.bodies[i].name == "Operating handle")) hi = i;
		BodyDef h = D.bodies[hi];
		if ((h.rollOn || h.ctrl == "handle") && im.Section("Handle")) {
			if (hi != pick) im.Muted(sprintf("On the %s.", h.name));
			if (im.Num("Length###hlen", ref h.handle, 1, "%.1f mm", "How far it reaches out from the bolt. 0: no handle.", 0)) edited = true;
			if (h.handle > 0) {
				im.Muted("Shape");
				im.BeginGrid2("hshape");
				foreach (var (key, label) in new[] { ("straight", "Straight"), ("bent", "Bent down"), ("swept", "Swept back"), ("flat", "Butter knife") })
					if (im.Button(label + "###hs" + key, null, h.handleShape == key, true)) { h.handleShape = key; edited = true; }
				im.EndGrid();
				if (h.handleShape != "flat") {
					im.BeginRow("knob");
					im.Muted("Knob");
					foreach (var (key, label) in new[] { ("ball", "Ball"), ("pear", "Pear"), ("flat", "Flat"), ("none", "None") })
						if (im.Button(label + "###hk" + key, null, h.handleKnob == key)) { h.handleKnob = key; edited = true; }
					im.EndRow();
				}
				if (im.Num("Knob size", ref h.knobSize, 0.5, "%.1f mm", "Across. 0: sized to the handle.", 0)) edited = true;
				double along = h.handleAt * 100;
				if (im.Num("Along the bolt", ref along, 1, "%.0f%%", "Where it sits: 0 at the back, 100 at the front.", 0, 100)) { h.handleAt = along / 100; edited = true; }
				if (im.Num("Hangs down", ref h.handleRest, 1, "%.0f\u00b0", "Below level with the bolt locked.", -90, 90)) edited = true;
				colourRow(im, "Colour", ref h.handleColor, "#e2c47c", "hcol");
			}
		}
	}

	// ---------------------------------------------------------------- an energy weapon: what it shoots, its battery, its heat
	void energyTab(Im im) {
		ref var e = ref D.energy;
		im.Muted("Sci-fi: no cartridge, breech, feeding or fire control. Shape it however you like; this is how it shoots. " +
		         "Shots leave from the muzzle point, along the line from the breech face point behind it.");
		im.Heading("What it shoots");
		im.BeginGrid2("ekinds");
		foreach (var k in energyKinds())
			if (im.Button(energyKindName(k) + "###ek" + k, energyKindBlurb(k), e.kind == k, true)) {   // (the kind's usual numbers, keeping your battery's size)
				int keep = e.shots;
				energyKindDefaults(ref e, k);
				e.shots = keep;
				edited = true;
			}
		im.EndGrid();
		im.Muted(energyKindBlurb(e.kind));
		bool beam = e.kind == "beam", rail = e.kind == "rail";
		if (rail) {   // a railgun: a slug, the energy a shot draws, a battery's store; its speed from the rails and magnets
			heat.Rail rl = heat.rail(D);
			im.Heading("The railgun");
			if (im.Num("Slug", ref e.slugGrams, 1, "%.1f g", "The metal slug it throws. Heavier: slower, with the same energy.", 0.5, 5000)) edited = true;
			if (im.Num("Energy a shot", ref e.shotKJ, 1, "%.0f kJ", "What a shot draws from the battery. More: faster slugs, and a lot more heat.", 0.1, 100000)) edited = true;
			if (im.Num("Battery holds", ref e.batteryKJ, 10, "%.0f kJ", "The battery's store: shots per battery = this / the energy a shot.", 0.1, 1e7)) edited = true;
			if (im.NumInt("Slugs a magazine", ref e.shots, 1, 9999)) edited = true;
			if (im.Num("Shots a second###erate", ref e.rate, 0.1, "%.1f", null, 0.2, 60)) edited = true;
			if (im.Num("Spread###espread", ref e.spread, 0.01, "%.2f\u00b0", null, 0, 45)) edited = true;
			im.Muted(sprintf("Rails %.0f mm (breech face to muzzle), %d magnet coil%s%s: %.0f%% efficient.", rl.lengthMm, rl.coils, rl.coils == 1 ? "" : "s",
			                 rl.superFrac > 0 ? sprintf(" (%.0f%% superconducting)", rl.superFrac * 100) : "", rl.eff * 100));
			im.Text(sprintf("Slug speed %.0f m/s, %.1f kJ: %d shot%s a battery.", rl.velocity, rl.joules / 1000, rl.shots, rl.shots == 1 ? "" : "s"));
			if (rl.coils == 0) im.Muted("No magnet coils: mark parts along the rails as Magnet coil (below, or in the part's settings). Each one adds speed.");
			if (Picked) {
				BodyDef b = D.bodies[w.sel];
				if (im.Check((empty(b.name) ? "The selected part" : b.name) + " is a magnet coil###emag", ref b.magnet,
				             "A coil along the rails: each one makes the railgun more efficient (faster).\nSuperconducting coils waste almost nothing while the gun is under half heat.")) edited = true;
			}
		}
		if (!rail) {
			if (im.NumInt((beam ? "Charge" : "Shots per battery") + "###eshots", ref e.shots, 1, 9999, "%d",
			              beam ? "How much charge a battery holds: the beam drains its rate of it every second." : "How many shots a battery (or its own power) holds when full. Whatever you like.")) edited = true;
			if (im.Num((beam ? "Drain a second" : "Shots a second") + "###erate", ref e.rate, 0.2, "%.1f", beam ? "How much charge the beam uses each second it's on." : "How fast it fires.", 0.2, 60)) edited = true;
			if (!beam && im.Check("Full auto", ref e.autoFire, "Hold the trigger to keep firing. Off: one shot each pull.")) edited = true;
			if (im.Num((beam ? "Damage a second" : "Damage a shot") + "###edmg", ref e.damage, 1, "%.0f", "Against NPCs (a weak spot takes more).", 0, 10000)) edited = true;
			if (!beam && im.Num("Speed###espeed", ref e.speed, 5, "%.0f m/s", "How fast its shots fly. Plasma is slow enough to watch; bolts are fast.", 5, 3000)) edited = true;
			if (!beam && im.Num("Spread###espread", ref e.spread, 0.1, "%.1f\u00b0", "How wide its shots wander (degrees).", 0, 45)) edited = true;
			if (e.kind == "scatter" && im.NumInt("Bolts a shot", ref e.pellets, 1, 40)) edited = true;
		}
		{
			string hex = RgbaHex(e.color);
			if (im.Color("Colour###ecol", ref hex, "The colour of its shots and the light they give off.")) { e.color = HexRgba(hex); edited = true; }
		}
		if (im.Button("Use this kind's usual numbers", null, false, true)) { energyKindDefaults(ref e, e.kind); edited = true; }
		{   // heat (0.9.24): the fight with energy weapons
			heat.Energy he = heat.energy(D);
			im.Heading("Heat");
			im.Muted("Every shot heats it. Past 100% it stops (or with the cut-out off, misfires) until it cools; past its melting point it's broken. " +
			         "Heavier parts soak up more heat; parts that carry heat well (aluminum, graphene) shed it; Heat sink parts shed three times as much. " +
			         "The emitter (the breech's chamber part) sets the melting point: ceramic or tungsten runs hottest.");
			im.Text(sprintf(beam ? "A second of beam: +%.1f%% heat" : "A shot: +%.1f%% heat", he.perShot));
			im.Text(sprintf("Sheds %.0f%% of its heat a second: 100%% to 40%% in %.1f s", he.cool * 100, he.coolSeconds));
			if (he.shotsToCutout > 0) {
				if (beam) im.Warn(sprintf("Overheats after %.1f s of beam", he.shotsToCutout / 10.0));
				else if (he.shotsToCutout < Math.Max(2, e.shots)) im.Warn(sprintf("Overheats after %d shots flat out", he.shotsToCutout));
				else im.Text(sprintf("Overheats after %d shots flat out", he.shotsToCutout));
			} else im.Text(beam ? "Never overheats" : "Never overheats firing flat out");
			int ci = D.bodyIndex(D.breech.chamber);
			im.Text(sprintf("Melts at %.0f%% (%s emitter)", he.meltAt, ci >= 0 ? materialOf(D.bodies[ci].material).name : "no"));
			Pick(im, "The emitter###eemit", ref D.breech.chamber, PartItems(), ci >= 0 ? nameOf(D.bodies[ci]) : "None",
			     "The part the shots come out of: its material sets how hot the gun can run before it melts.");
			if (im.Check("Safety cut-out", ref e.cutout, "On: at 100% it stops firing until it's down to 40%.\nOff: it keeps going, misfires more and more as it gets hotter, and melts if you push it past its limit.")) edited = true;
			if (Picked) {
				BodyDef b = D.bodies[w.sel];
				if (im.Check((empty(b.name) ? "The selected part" : b.name) + " is a heat sink###ehs", ref b.heatSink,
				             "Cooling fins: its surface sheds three times as much heat. Best in a material that carries heat well.")) edited = true;
			} else im.Muted("(select a part to make it a heat sink)");
		}
		im.Heading("Power");
		im.BeginRow("power");
		if (im.Button("A battery###epbat", "A battery plugs into its socket. R changes it for a full one (you carry as many as you like).", e.power == "battery")) { e.power = "battery"; edited = true; }
		if (im.Button("Its own power###epown", "A power source inside it: no battery to change. It recharges by itself when you stop firing.", e.power == "internal")) { e.power = "internal"; edited = true; }
		im.EndRow();
		if (e.power == "battery") {
			int bi = D.bodyIndex(e.battery);
			var items = PartItems();
			items.Insert(0, ("", "None (no battery drawn)"));
			Pick(im, "The battery###ebat", ref e.battery, items, bi >= 0 ? nameOf(D.bodies[bi]) : "None (no battery drawn)",
			     "The part that's the battery: it slides out of its socket and a fresh one goes in when you change it.");
			if (Picked && D.bodies[w.sel].id != e.battery &&
			    im.Button(sprintf("Make %s the battery###mkbat", empty(D.bodies[w.sel].name) ? "the selected part" : D.bodies[w.sel].name), null, false, true)) { e.battery = D.bodies[w.sel].id; edited = true; }
			string[] ways = { "Down", "Back", "Up", "Forward" };
			double[] degs = { 270, 180, 90, 0 };
			int wy = 0; for (int i = 0; i < 4; i++) if (Math.Abs(e.socketDeg - degs[i]) < 1) wy = i;
			if (im.Combo("It comes out###eway", ref wy, ways, "Which way the battery slides out of its socket.")) { e.socketDeg = degs[wy]; edited = true; }
			if (im.Num("Time to change it", ref e.swapTime, 0.1, "%.1f s", null, 0.1, 10)) edited = true;
		} else if (im.Num((beam ? "Recharges a second" : "Shots back a second") + "###erech", ref e.recharge, 0.5, "%.1f", "How fast it refills once you stop firing (after a moment's rest).", 0, 500)) edited = true;
		im.Heading("Ammo counter");
		im.Muted("Any part can be a display showing the shots left: tick Ammo counter on a part (Part tab), or:");
		if (Picked) {
			BodyDef b = D.bodies[w.sel];
			if (im.Check((empty(b.name) ? "The selected part" : b.name) + " shows the shots left###ectr", ref b.counter)) edited = true;
		} else im.Muted("(select a part first)");
	}
}
