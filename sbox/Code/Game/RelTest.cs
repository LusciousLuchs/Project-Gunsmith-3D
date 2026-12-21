// PolyGun (s&box port) - the bench's reliability test (app/reltest.cpp): the design shot over and over on a worker
// (core runReliability, its own copy, so editing and the bench carry on meanwhile), and "Test it by hand": your own
// shots on the bench counted until the rounds chosen, then standing as the test's result.
using Sandbox;
using static PolyGun.sim;
namespace PolyGun;

public sealed class RelTest {
	public int rounds = 50;            // 25, 50, 100 or 200 (the panel's combo)
	public uint seed = 1;              // a new seed each run
	public bool running, have;         // a test running on the worker; a result to show
	public int done, target;           // rounds fired so far (written by the worker), of the target
	public bool cancel;                // asked to stop (read by the worker)
	public ReliabilityReport report = new();
	public string designName = "";
	System.Threading.Tasks.Task<ReliabilityReport> task;

	public void Start(Design design) {
		if (running) return;
		cancel = false; done = 0;
		target = rounds;
		running = true;
		designName = design.name;
		Design d = design.Clone();   // the worker gets its own copy: editing carries on meanwhile
		var o = new ReliabilityOptions { rounds = rounds, seed = seed++, stallSeconds = 10 };   // (a gun that can't fire and reload in 10 s is given up on, not tested forever)
		Func<ReliabilityReport> work = () => runReliability(d, o, n => done = n, () => cancel);
		try { task = GameTask.RunInThreadAsync(work); }
		catch (Exception) { running = false; task = null; }
	}
	public void Stop() { cancel = true; }

	// each frame: a finished run's report comes in
	public void Poll(Action<string> toast) {
		if (!running || task == null || !task.IsCompleted) return;
		var t = task; task = null;
		running = false;
		if (t.IsFaulted) { toast("The reliability test stopped: " + (t.Exception?.InnerException?.Message ?? "something went wrong") + "."); return; }
		report = t.Result;
		have = true;
		toast(report.jams > 0 ? "Reliability test done: " + report.jams + " jam(s)." : "Reliability test done: no jams.");
	}

	// ---------------------------------------------------------------- Test it by hand (HANDREC)
	public bool recording;
	public int recFired, recClicks, recJams, recTarget;
	public int[] recByType = new int[(int)Malf.Count];
	public readonly List<ReliabilityEvent> recEvents = new();

	public void RecordStart(Action<string> toast) {
		recording = true;
		recFired = recClicks = recJams = 0;
		recByType = new int[(int)Malf.Count];
		recEvents.Clear();
		recTarget = Math.Max(5, Math.Min(rounds, 100));
		toast("Recording: shoot, reload and clear jams yourself. Every shot and jam counts.");
	}
	public void RecordStop(bool keep, string gunName, Action<string> toast) {
		if (!recording) return;
		recording = false;
		if (!keep || recFired == 0) return;
		var r = new ReliabilityReport { manual = true, fired = recFired, jams = recJams, attempts = recFired + recClicks };
		for (int i = 0; i < (int)Malf.Count; i++) r.byType[i] = recByType[i];
		r.events = new List<ReliabilityEvent>(recEvents);
		r.note = recFired < recTarget ? "Recorded by hand: " + recFired + " of " + recTarget + " shots." : "Recorded by hand.";
		report = r; have = true; designName = gunName;
		toast("Your shots are the test's result now.");
	}
	// every bench event while recording
	public void HandEvent(Sim S, Ev kind, string gunName, Action<string> toast) {
		if (!recording) return;
		if (kind == Ev.Bang) {
			recFired++;
			if (recFired >= recTarget) RecordStop(true, gunName, toast);
		} else if (kind == Ev.Click) recClicks++;
		else if (kind == Ev.Malfunction && S.malf != Malf.None) {
			recJams++; recByType[(int)S.malf]++;
			recEvents.Add(new ReliabilityEvent(recFired, S.malf, 1.0, 0.0));
		}
	}
}
