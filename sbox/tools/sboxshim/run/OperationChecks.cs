// The Operation tab: drawn for every example with every part picked and with nothing picked, its folded sections
// opened too, and drawing alone changes nothing; then worked the way a player would (Im.Press/Type stand in for the
// mouse), each change one undo step.
using System;
using System.Collections.Generic;
using PolyGun;
using static PolyGun.G;

static partial class Run {
	static partial void OperationChecks() {
		var w = new Workshop { doc = new Doc() };
		var op = new OperationPanel(w);
		var root = new Sandbox.UI.Panel();
		var im = new Im();
		void Frame() { im.Begin(root); op.Draw(im); im.End(); }
		Design D() => w.doc.design;
		void Load(string key) { w.doc.Replace(loadPreset(key), ""); w.sel = -1; w.selJoint = -1; im = new Im(); Frame(); }

		// every example, every part picked and nothing picked, drawn twice; then every section folded the other way
		string[] SECTIONS = { "#sec:Barrels", "#sec:Breech and barrel", "#sec:Chambers", "#sec:Cartridge", "#sec:Sights", "#sec:Feeding", "#sec:Rounds and cases",
		                      "#sec:Bolt", "#sec:Bolt catch", "#sec:Revolving cylinder", "#sec:Fire control", "#sec:Gas", "#sec:Made for NPCs",
		                      "#sec:How it opens", "#sec:How far it turns", "#sec:Locking lugs", "#sec:Handle" };
		int drawn = 0, crashed = 0, changed = 0, nGuns = 0;
		foreach (var key in new[] { "blowback", "tilting", "boltaction", "revolver", "pumpshotgun", "gaspistol", "belted", "derringer", "longrecoil", "straightpull", "rotbarrel", "energy", "energy:rail", "lesson:pistol", "lesson:rifle" }) {
			w.doc.Replace(loadPreset(key), "");
			im = new Im();
			nGuns++;
			string json = designToJson(w.doc.design);
			int ver = w.doc.version;
			for (int pass = 0; pass < 2; pass++) {
				if (pass == 1) foreach (var s in SECTIONS) im.Press(s);
				for (int i = -1; i < w.doc.design.bodies.Count; i++) {
					w.sel = i; w.selJoint = -1;
					try { Frame(); Frame(); drawn++; }
					catch (Exception e) { crashed++; Console.WriteLine($"   {key} pass {pass} part {i}: {e.GetType().Name} {e.Message}\n{e.StackTrace}"); }
				}
			}
			if (w.doc.version != ver || designToJson(w.doc.design) != json) { changed++; Console.WriteLine("   drawing the Operation tab changed " + key); }
		}
		w.sel = -1;
		CHECK(crashed == 0 && drawn > 400, $"the Operation tab drawn {drawn} times ({nGuns} guns, every part and nothing picked, sections open and folded): {crashed} crashed");
		CHECK(changed == 0, $"drawing it changes nothing in the gun ({changed} changed)");

		// a cartridge picked from the Cartridge list: the gun takes it, one undo step puts the old one back
		Load("blowback");
		string json0 = designToJson(D());
		string cart0 = D().breech.cart.name;
		var presets = cartridgePresets();
		int ci = presets.FindIndex(c => c.name != cart0 && c.kind == "centerfire");
		im.Press("#combo:cartmain"); Frame();
		bool listed = im.Press("#list:cartmain/#btn:" + presets[ci].name + "##opt" + ci);
		Frame();
		bool took = D().breech.cart.name == presets[ci].name && D().breech.cartImpulse;
		w.doc.Undo();
		CHECK(listed && took && designToJson(D()) == json0, $"a cartridge picked from the list: {(took ? D().breech.cart.name + " -> " + presets[ci].name : "not taken")}, and one undo puts {cart0} back");

		// a magazine's capacity typed: refitted to it
		Load("blowback");
		json0 = designToJson(D());
		int mi = -1;
		for (int i = 0; i < D().bodies.Count; i++) if (D().bodies[i].magazine) { mi = i; break; }
		w.sel = mi; Frame();
		int cap0 = D().bodies[mi].magCap;
		double h0 = D().bodies[mi].gen.H;
		bool fitted = D().bodies[mi].gen.on && !D().bodies[mi].gen.byHand;
		bool typed = im.Type("#num:cap", (cap0 + 5).ToString());
		Frame();
		var mag = D().bodies[mi];
		bool capOk = mag.magCap == cap0 + 5 && (!fitted || mag.gen.H > h0 + 1);
		w.doc.Undo();
		CHECK(mi >= 0 && typed && capOk && designToJson(D()) == json0, $"a magazine's capacity typed: {cap0} -> {mag.magCap} rounds{(fitted ? sprintf(", refitted %.1f -> %.1f mm long", h0, mag.gen.H) : "")}; one undo");

		// a tick box: Starts loaded
		Load("tilting");
		bool l0 = D().breech.loaded;
		int v0 = w.doc.version;
		im.Press("#chk:Starts loaded"); Frame();
		CHECK(D().breech.loaded != l0 && w.doc.version > v0 && w.doc.CanUndo, $"Starts loaded ticked: {l0} -> {D().breech.loaded}, committed");

		// a gas port moved along the bore by typing
		Load("gaspistol");
		json0 = designToJson(D());
		bool gasTyped = D().breech.gas.Count > 0 && im.Type("#num:gat0", "50");
		Frame();
		bool gasOk = D().breech.gas.Count > 0 && Near(D().breech.gas[0].at, 50, 1e-9);
		w.doc.Undo();
		CHECK(gasTyped && gasOk && designToJson(D()) == json0, "the gas port typed 50 mm along the bore, and one undo");

		// the bolt made a straight pull: its bolt body added; one undo
		Load("boltaction");
		json0 = designToJson(D());
		bool hadBody = D().bodies.Exists(b => b.name == "Bolt body");
		bool pressed = im.Press("#btn:waystraight");
		Frame();
		bool body = D().bodies.Exists(b => b.name == "Bolt body");
		w.doc.Undo();
		CHECK(pressed && !hadBody && body && designToJson(D()) == json0, "the bolt action's bolt made a straight pull (a bolt body added), and one undo puts it back");

		// an energy weapon's kind: its numbers, its battery's size kept
		Load("energy");
		int shots0 = D().energy.shots;
		im.Press("#btn:ekplasma"); Frame();
		CHECK(D().energy.kind == "plasma" && D().energy.shots == shots0, $"an energy weapon made to shoot plasma, its {shots0} shots kept ({D().energy.kind}, {D().energy.shots})");

		// a gun made into an energy weapon: a new design, undo goes back to the gun
		Load("blowback");
		json0 = designToJson(D());
		bool madeOk = false;
		try {
			im.Press("#btn:Make an energy weapon from this gun"); Frame();
			madeOk = D().energy.on && w.doc.CanUndo;
			w.doc.Undo();
		} catch (Exception e) { Console.WriteLine($"   making an energy weapon: {e.GetType().Name} {e.Message}\n{e.StackTrace}"); }
		CHECK(madeOk && designToJson(D()) == json0, "the blowback pistol made into an energy weapon, and one undo gives the gun back");

		// a firing system taken off and put back, a block made the magazine (with its well), the breech face typed
		Load("blank");
		if (D().breech.on) { im.Press("#btn:Remove firing system"); Frame(); }
		bool off = !D().breech.on;
		im.Press("#btn:Add a firing system"); Frame();
		bool on = D().breech.on;
		var blk = Building.Block(D(), new V2(10, 20), new V2(30, 70), 0);
		D().bodies.Add(blk); w.doc.Commit();
		w.sel = D().bodies.Count - 1; Frame();
		bool offered = im.Press("#btn:makemag");
		Frame();
		var nb = D().bodies[w.sel];
		bool well = false;
		foreach (var j in D().joints) if (j.type == "magwell" && j.a == nb.id) well = true;
		CHECK(off && on && offered && nb.magazine && !nb.magFixed && well, $"a firing system off and on again, and a block made a removable magazine with its well (magazine {nb.magazine}, well {well})");
		w.sel = -1; Frame();
		bool faceTyped = im.Type("#num:facex", "12");
		Frame();
		CHECK(faceTyped && Near(D().breech.face.x, 12, 1e-9) && D().breech.hasFace, $"the breech face typed 12 mm along ({D().breech.face.x}, set {D().breech.hasFace})");
	}
}
