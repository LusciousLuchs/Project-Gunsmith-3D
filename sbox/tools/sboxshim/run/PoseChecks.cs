// Pose on the mannequin, worked as a player would: every example held (the hands' skin made, the arms reaching, the
// butt bedded), the dots dragged (a hand along the gun, an elbow, the body, a finger, the wheel on a knuckle), each drag
// one undo step; the Pose panel's buttons (the holds, Hold it the usual way, a key added and moved to, an animation made
// for you and played on the gun); and in and out of Pose in the workshop.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using PolyGun;
using static PolyGun.G;
using V3 = PolyGun.partmesh.Vector3;

static partial class Run {
	static partial void PoseChecks() {
		var w = new Workshop { doc = new Doc(), bench = new Bench(_ => { }) };
		w.view = new GunView(new Sandbox.GameObject(null, true, "test"));
		var pp = new PosePanel(w);
		var im = new Im();
		var root = new Sandbox.UI.Panel();
		void Frame() { im.Begin(root); pp.Draw(im); im.End(); }
		Design D() => w.doc.design;
		static double Len(V3 a, V3 b) => partmesh.Vector3Distance(a, b);
		var U = partmesh.U;

		// ---- every example held by the mannequin
		double worstHandMs = 0, sumHandMs = 0;
		int hands = 0;
		var stocked = new List<string>();
		foreach (var key in new[] { "blowback", "tilting", "boltaction", "revolver", "pumpshotgun", "gaspistol", "belted", "derringer", "longrecoil", "straightpull", "rotbarrel", "lesson:pistol", "lesson:rifle" }) {
			w.doc.Replace(loadPreset(key), "");
			w.bench.Build(D());
			var r = w.Rig();
			r.poseHold = HOLD_AIM; r.animEdit = false;
			r.poseDefaultHands();
			var pieces = r.pieces();
			int empty = 0, limbs = 0, badLimb = 0;
			bool hasHand = false;
			foreach (var p in pieces) {
				var sw = Stopwatch.StartNew();
				var m = p.make();
				double ms = sw.Elapsed.TotalMilliseconds;
				if (m.vertexCount < 3) empty++;
				if (p.key.StartsWith("pose:hand:")) { hasHand = true; hands++; sumHandMs += ms; worstHandMs = Math.Max(worstHandMs, ms); }
				if (p.key.StartsWith("pose:upper") || p.key.StartsWith("pose:fore")) { limbs++; if (!(p.stretch > 0.2f && p.stretch < 1.6f)) badLimb++; }
			}
			var rep = r.poseReport();
			bool stock = D().pose.butt.on;
			if (stock) stocked.Add(sprintf("%s %.1f mm", key, rep.buttOff));
			CHECK(empty == 0 && hasHand && limbs == 4 && badLimb == 0 && rep.rightShort < 0.5,
			      $"{key}: the mannequin holds it ({pieces.Count} pieces, every one with a mesh, hands skinned, arms at their lengths; firing arm short by {rep.rightShort:0.#} mm, support {rep.leftShort:0.#}"
			      + (stock ? $", butt {rep.buttOff:0.#} mm from the shoulder)" : ")"));
			// each arm's three points: the wrist where the hand is, the elbow between at the arm's own lengths
			var F = r.bodyFrame();
			var VH = r.viewHands();
			bool armsOk = true;
			string armNote = "";
			for (int k = 0; k < 2; k++) {
				var Lb = r.sideLimb(F, VH, k);
				if (Lb.arm.shortBy > 0.5) continue;
				double up = Len(Lb.arm.s, Lb.arm.e) / U, fore = Len(Lb.arm.e, Lb.arm.w) / U, wr = Len(Lb.arm.w, Lb.g.wrist) / U;
				if (Math.Abs(up - r.upperArm[k]) > 1 || Math.Abs(fore - r.forearm[k]) > 1 || wr > 1) { armsOk = false; armNote = $"upper {up:0.#}, fore {fore:0.#}, wrist off {wr:0.#}"; }
			}
			CHECK(armsOk, $"{key}: both arms reach their hands at their own lengths {armNote}");
		}
		CHECK(hands > 0 && worstHandMs < 400, $"a hand's skin is made in {sumHandMs / Math.Max(1, hands):0} ms on average, {worstHandMs:0} at worst (two a frame at most while posing)");
		Console.WriteLine("      butts: " + string.Join(", ", stocked));

		// ---- the dots, dragged (the rifle lesson: a stock, a fore-end)
		w.doc.Replace(loadPreset("boltaction"), "");
		w.bench.Build(D());
		var R = w.Rig();
		R.poseHold = HOLD_AIM; R.animEdit = false;
		R.poseDefaultHands();
		w.doc.Commit(-1);
		{   // the firing hand slid 10 mm along the gun: a ray straight down onto its part's plane
			var h = D().pose.firing;
			V2 at0 = h.at;
			string part0 = h.part;
			double z = R.partZ(h.part);
			V3 target = R.gunPt(new V2(at0.x + 10, at0.y), z);
			V3 ro = new V3(target.x, target.y, target.z + 600 * U), rd = new V3(0, 0, -1);
			R.beginDrag(0, ro, rd);
			R.dragTo(0, ro, rd, 0, 0, 0, false);
			w.doc.Commit(-1);
			var h1 = D().pose.firing;
			CHECK(Near(h1.at.x, at0.x + 10, 0.05) && Near(h1.at.y, at0.y, 0.05) && h1.part != "", $"the firing hand's dot dragged 10 mm along the gun: {at0.x:0.0} -> {h1.at.x:0.0} mm, on {h1.part}");
			w.doc.Undo();
			CHECK(Near(D().pose.firing.at.x, at0.x, 1e-9) && D().pose.firing.part == part0, "one undo puts the hand back");
		}
		R = w.Rig();
		{   // its angle dot: turned to 45 degrees
			var h = D().pose.firing;
			double z = R.partZ(h.part);
			V3 target = R.gunPt(new V2(h.at.x + 30, h.at.y + 30), z);
			V3 ro = new V3(target.x, target.y, target.z + 600 * U), rd = new V3(0, 0, -1);
			R.beginDrag(1, ro, rd);
			R.dragTo(1, ro, rd, 0, 0, 0, false);
			CHECK(Near(D().pose.firing.angle, 45, 0.6), $"its angle dot dragged round: {D().pose.firing.angle:0} degrees (45 asked)");
			w.doc.Undo(); R = w.Rig();
		}
		{   // the body's dot: dragged 20 mm forward, seen from the side; the eye goes with it
			var e0 = R.cur().Clone();
			var F = R.bodyFrame();
			V3 at = partmesh.PoseRig.bp(F, -90, 140, -32);
			V3 ro = new V3(at.x, at.y, at.z + 900 * U), rd = new V3(0, 0, -1);
			R.beginDrag(6, ro, rd);
			V3 ro2 = new V3(ro.x + 20 * U, ro.y, ro.z);
			R.dragTo(6, ro2, rd, 0, 0, 0, false);
			var e1 = R.cur();
			CHECK(Near(e1.eye.x, e0.eye.x + 20, 0.6) && Near(e1.eye.y, e0.eye.y, 0.6) && D().pose.hold[HOLD_AIM].set, $"the body dragged 20 mm forward: the eye {e0.eye.x:0} -> {e1.eye.x:0} mm along the gun");
			w.doc.Commit(-1); w.doc.Undo(); R = w.Rig();
		}
		{   // an elbow: swung up and out
			var F = R.bodyFrame();
			var VH = R.viewHands();
			var Lb = R.sideLimb(F, VH, 0);
			double el0 = D().pose.firing.elbow;
			V3 e = Lb.arm.e, up = new V3(e.x, e.y + 60 * U, e.z);
			V3 ro = new V3(up.x + 900 * U, up.y, up.z), rd = new V3(-1, 0, 0);
			R.beginDrag(8, ro, rd);
			R.dragTo(8, ro, rd, 0, 0, 0, false);
			double el1 = D().pose.firing.elbow;
			var Lb2 = R.sideLimb(R.bodyFrame(), R.viewHands(), 0);
			CHECK(Math.Abs(el1 - el0) >= 3 && Lb2.arm.e.y > Lb.arm.e.y, $"the firing elbow dragged up: swung {el0:0} -> {el1:0} degrees, the elbow {(Lb2.arm.e.y - Lb.arm.e.y) / U:0} mm higher");
			w.doc.Commit(-1); w.doc.Undo(); R = w.Rig();
		}
		{   // a fingertip: the index's tip pulled 15 mm toward the palm, the drag seen across that way; and the wheel on its knuckle
			R.poseHand = 0;
			var F = R.bodyFrame();
			var g = R.limbFor(F, D().pose.firing, 1).g;
			HV tipHV = default;
			foreach (var b in g.bones) if (b.digit == DIGIT_INDEX && b.seg == 2) tipHV = b.b;
			V3 tip = partmesh.PoseRig.handPt(g.f, tipHV);
			V3 goal = partmesh.PoseRig.handPt(g.f, new HV(tipHV.x, tipHV.y + 15, tipHV.z));
			V3 dv = partmesh.Vector3Subtract(goal, tip);
			V3 rd = partmesh.Vector3Normalize(partmesh.Vector3CrossProduct(dv, Math.Abs(dv.y) < 0.9f * partmesh.Vector3Length(dv) ? new V3(0, 1, 0) : new V3(1, 0, 0)));
			V3 ro = partmesh.Vector3Subtract(goal, partmesh.Vector3Scale(rd, 300 * U));
			double ToLine(V3 p) { V3 q = partmesh.Vector3Subtract(p, ro); float t = partmesh.Vector3DotProduct(q, rd); return partmesh.Vector3Length(partmesh.Vector3Subtract(q, partmesh.Vector3Scale(rd, t))) / U; }
			double before = ToLine(tip);
			R.beginDrag(20 + DIGIT_INDEX, ro, rd);
			R.dragTo(20 + DIGIT_INDEX, ro, rd, 0, 0, 0, false);
			var g2 = R.limbFor(R.bodyFrame(), D().pose.firing, 1).g;
			V3 tip2 = tip;
			foreach (var b in g2.bones) if (b.digit == DIGIT_INDEX && b.seg == 2) tip2 = partmesh.PoseRig.handPt(g2.f, b.b);
			double after = ToLine(tip2);
			CHECK(D().pose.firing.digitsSet && after < before - 8, $"the index fingertip dragged toward a spot 15 mm toward the palm: {before:0.0} -> {after:0.0} mm from the mouse's line");
			double b1 = D().pose.firing.digits[DIGIT_INDEX].bend[1];
			bool wheeled = R.wheelFinger(40 + DIGIT_INDEX * 2 + 1, 1, false);
			CHECK(wheeled && Near(D().pose.firing.digits[DIGIT_INDEX].bend[1], Math.Min(b1 + 5, 200), 5.01), $"the wheel on its end knuckle bends that joint: {b1:0} -> {D().pose.firing.digits[DIGIT_INDEX].bend[1]:0} degrees");
			w.doc.Commit(-1); w.doc.Undo(); w.doc.Undo(); R = w.Rig();
		}

		// ---- the panel: holds, the usual hold, a key, an animation made for you and played on the gun
		w.doc.Replace(loadPreset("blowback"), "");
		w.bench.Build(D());
		w.bench.running = false;
		R = w.Rig();
		R.poseHold = HOLD_AIM; R.animEdit = false; R.animT = 0;
		Frame(); Frame();
		bool holds = im.Press("#btn:High ready##hold1"); Frame();
		CHECK(holds && R.poseHold == HOLD_HIGH, "the High ready button picks that hold");
		im.Press("#btn:Aim##hold0"); Frame();
		var f0 = D().pose.firing.Clone();
		D().pose.firing.at = new V2(f0.at.x + 40, f0.at.y + 40); w.doc.Commit(-1);
		bool hasUsual = im.Has("#btn:Hold it the usual way");
		bool pressedUsual = im.Press("#btn:Hold it the usual way"); Frame();
		CHECK(hasUsual && pressedUsual && Near(D().pose.firing.at.x, f0.at.x, 3) && Near(D().pose.firing.at.y, f0.at.y, 3),
		      $"Hold it the usual way puts a firing hand moved 40 mm off back on the grip: ({D().pose.firing.at.x:0.0}, {D().pose.firing.at.y:0.0}), the example's own ({f0.at.x:0.0}, {f0.at.y:0.0})");
		im.Press("#sec:Animations"); Frame();
		bool editOn = im.Press("#chk:Edit an animation"); Frame(); Frame();
		CHECK(editOn && R.animEdit && im.Has("#btn:Add a key here"), "Edit an animation shows the timeline and Add a key here");
		im.Press("#btn:Add a key here"); Frame();
		D().anims.TryGetValue(R.animSlot, out var an);
		CHECK(an != null && an.keys.Count == 1 && w.doc.CanUndo, $"Add a key here makes a key in {R.animSlot} ({an?.keys.Count ?? 0})");
		im.Press("#btn:Key >"); Frame();
		CHECK(Near(R.animT, 0.3, 1e-9), $"Key > past the last key goes 0.3 s on ({R.animT:0.00} s)");
		if (D().anims.ContainsKey(R.animSlot)) {   // a hand dragged there makes the next key, starting from where the last left it
			var h = R.editHand(0);
			h.elbow += 20;
			w.doc.Commit(-1);
			CHECK(D().anims[R.animSlot].keys.Count == 2 && Near(D().anims[R.animSlot].keys[1].firing.elbow, D().anims[R.animSlot].keys[0].firing.elbow + 20, 1e-9), "a hand moved there makes a second key, starting from the first's hands");
		}
		// made for you: working the action, then played on the gun
		var sw2 = Stopwatch.StartNew();
		bool asked = im.Press("#btn:\u2728##autowork_action"); Frame(); Frame();
		double autoMs = sw2.Elapsed.TotalMilliseconds;
		bool made = D().anims.TryGetValue("work_action", out var wa) && wa.keys.Count > 0;
		CHECK(asked && made, $"working the action made for you: {(made ? wa.keys.Count : 0)} keys in {autoMs / 1000:0.0} s");
		if (made) {   // (in s&box it runs on a worker thread: two at once on real threads, the bench running meanwhile, give the same keys)
			var body = animBody().Clone();
			var copy = D().Clone();
			string Keys(Animation an) => string.Join(";", System.Linq.Enumerable.Select(an.keys, k => sprintf("%.6f %.4f %.4f %.4f %.4f %s %s", k.t, k.firing.at.x, k.firing.at.y, k.support.at.x, k.support.at.y, k.gripF ? "1" : "0", k.@event)));
			string want = Keys(wa);
			Func<string> job = () => { setAnimBody(body); return Keys(autoAnimate(copy.Clone(), "work_action", out _)); };
			var t1 = System.Threading.Tasks.Task.Run(job); var t2 = System.Threading.Tasks.Task.Run(job);
			int steps = 0; bool wasRunning = w.bench.running; w.bench.running = true;
			var swT = Stopwatch.StartNew();
			while (!(t1.IsCompleted && t2.IsCompleted) && swT.Elapsed.TotalSeconds < 300) { w.bench.Step(1 / 60f); steps++; }
			w.bench.running = wasRunning;
			bool same = t1.Result == want && t2.Result == want;
			CHECK(same, $"made on two worker threads at once while the bench ran {steps} frames: the same {wa.keys.Count} keys as made in line");
		}
		R.animSlot = "work_action"; R.animT = 0;
		Frame();
		var S = w.bench.S;
		double slide0 = 0;
		foreach (var b in S.bodies) if (b.id == D().breech.breech) slide0 = b.x;
		bool played = im.Press("#btn:Play on the gun"); Frame();
		CHECK(played && sim.animPlaying(S) && w.bench.running, "Play on the gun plays it on the bench's gun");
		double most = 0;
		for (int i = 0; i < 240 && sim.animPlaying(S); i++) {
			w.bench.Step(1 / 60f);
			foreach (var b in S.bodies) if (b.id == D().breech.breech) most = Math.Max(most, Math.Abs(b.x - slide0) * 1000);
		}
		CHECK(most > 20, $"played on the gun, the hand pulls the slide back {most:0} mm and lets it go");

		// ---- in and out of Pose in the workshop
		w.doc.Replace(loadPreset("pumpshotgun"), "");
		w.mode = Mode.Build;
		w.SetMode(Mode.Pose);
		w.PoseUpdate();
		int dots = w.poseHandles.Count;
		bool inPose = w.mode == Mode.Pose && w.bench.S != null && !w.bench.running && dots > 0;
		w.SetMode(Mode.Test);
		CHECK(inPose && w.mode == Mode.Test && w.bench.running, $"into Pose from the designer (the gun still, {dots} dots to drag) and on to the test bench (running)");
		w.SetMode(Mode.Build);
	}
}
