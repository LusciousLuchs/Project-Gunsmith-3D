// Gunsmith3D - Career mode (types from career.hpp; the functions are in Career.cs): a small gun business in a post-NFA
// America (every gun is legal to own). You design guns as always; here they're rated from the bench, built copy by copy
// (that takes hours), sold through an online store where buyers leave reviews, and built to order for customers'
// contracts. Days pass when you end them.
// No graphics here: the app's career screen (app/career, ui/panel_career) shows it and runs the slow bench tests.
namespace PolyGun;

public static partial class career {

	// Manufacturing (0.9.19, the owner's plan: do the steps yourself at the machines, or wait for the hours; machines that
	// automate them later). A copy is made in steps, worked out from the gun's parts; each kind of step is one job per copy.
	//   mill  solid metal or wood parts, cut on the milling machine      turn  round parts and barrels, on the lathe
	//   print polymer parts (milled by hand, or a 3D printer)            weld  welded pieces, at the welding table
	//   fold  thin flat metal parts, bent on the brake press              heat  hardening springs and the bolt, the furnace
	public partial record class StepNeed : ICloneable<StepNeed> {
		public string kind = "";            // mill, turn, print, weld, fold, heat
		public int parts = 0;               // how many parts (or welded pieces) it covers
		public double hours = 0;            // its share of the copy's build hours
		public string part = "";            // the biggest of them (named in the minigame)
		public List<V2> shape = new();      // that part's outline (mill/print/fold/weld) or turned profile (turn), mm, about its middle
		StepNeed ICloneable<StepNeed>.Clone() {
			var c = this with { };
			c.shape = copyList(shape);
			return c;
		}
	}
	// The machines that do a step on their own, overnight (bought on the store, placed in a workshop like any station)
	public partial struct MachineKind {
		public string id; public string name; public string blurb; public string step; public double price, upkeep; public int perNight;
		public MachineKind(string id, string name, string blurb, string step, double price, double upkeep, int perNight) {
			this.id = id; this.name = name; this.blurb = blurb; this.step = step; this.price = price; this.upkeep = upkeep; this.perNight = perNight;
		}
	}

	// A gun's rating sheet, worked out from the gun and a bench test
	public partial record class GunSheet : ICloneable<GunSheet> {
		public string name = "";            // the blueprint's name (its file in Blueprints)
		public bool rated = false;          // the bench test has been run
		public double jamRate = 0;          // % of rounds that jammed in the test
		public int fired = 0;               // rounds fired in it
		public bool manual = false;         // worked by hand (bolt, pump, single shot)
		public string cheats = "";          // the bench test ran with cheats on ("auto feed"...): "" for none
		public string caliber = "";         // the cartridge's name
		public double energy = 0, velocity = 0;   // J, m/s (muzzle)
		public double massKg = 0;           // empty
		public double recoil = 0;           // how hard it kicks: the gun's backward speed per shot, m/s
		public double barrelMm = 0;
		public double moa = 0;              // estimated group size, minutes of angle (smaller is better)
		public int capacity = 0;            // rounds in a magazine (0: loaded one at a time)
		public bool twoHands = false;
		public bool posed = true;           // its hold is set in Pose (else nobody knows how it's held: one or two hands)
		public int parts = 0;               // parts to make (not counting magazines' rounds)
		public double buildHours = 0;       // to make one copy
		public double materialCost = 0;     // $ of material in one copy
		public List<StepNeed> steps = new(); // how a copy is made (stepsOf)
		// double value() const;        what a buyer thinks it's worth, $          (Career.cs)
		// double quality() const;      0 .. 1: reliability, accuracy, handling together
		GunSheet ICloneable<GunSheet>.Clone() {
			var c = this with { };
			c.steps = cloneList(steps);
			return c;
		}
	}

	public partial struct Review {
		public int day = 0; public string gun = "", who = "", text = ""; public int stars = 3;
		public Review() { }
		public Review(int day, string gun, string who, string text, int stars) { this.day = day; this.gun = gun; this.who = who; this.text = text; this.stars = stars; }
	}
	public partial struct Listing {
		public string gun = ""; public double price = 0; public bool active = true; public int sold = 0;
		public Listing() { }
		public Listing(string gun, double price, bool active, int sold) { this.gun = gun; this.price = price; this.active = active; this.sold = sold; }
	}
	public partial record class Build : ICloneable<Build> {   // copies being made, in order
		public string gun = ""; public int qty = 0; public double hoursDone = 0;
		// the copy on the bench now: steps you've done by hand, and the chance it comes out flawed from how you did them
		public List<string> doneSteps = new();
		public double risk = 0;
		// machines' work ahead: for each step kind, how many copies (from this one on; the next one if you did this one by
		// hand) it's already done for
		public SortedDictionary<string, int> ahead = newMap<int>();
		public Build() { }
		public Build(string gun, int qty, double hoursDone) { this.gun = gun; this.qty = qty; this.hoursDone = hoursDone; }   // {gun, qty, hoursDone}
		Build ICloneable<Build>.Clone() {
			var c = this with { };
			c.doneSteps = new List<string>(doneSteps);
			c.ahead = copyMap(ahead);
			return c;
		}
	}

	// A customer's order to a brief. Paid on delivery, once the delivered gun passes the bench test.
	public partial struct Contract {
		public int id = 0;
		public string client = "", title = "", brief = "";
		// what it must be (0 / empty: anything)
		public double minEnergy = 0, maxEnergy = 0;   // J at the muzzle: the class of round
		public double maxJam = 0;                     // % jams in the test, at most
		public double maxKg = 0;
		public int minCapacity = 0;
		public int hands = 0;                         // 1 one-handed, 2 two-handed, 0 either
		public double maxMoa = 0;
		public int qty = 1;
		public double pay = 0;                        // $ for all of them
		public int dueDay = 0;
		public int state = 0;                         // 0 offered, 1 accepted, 2 delivered, 3 lapsed (missed or turned down),
		                                              // 4 passed the bench test, waiting for its range demonstration
		public bool demo = false;                     // a big order: after the bench test, you show it on the range
		public string delivered = "", verdict = "";
		public Contract() { }
	}

	// Stage 2: the people who build your guns, and the workstations they work at (placed in your workshop map)
	public partial struct Employee {
		public string name = "", specialty = "";      // machinist (turned and cut parts), assembler (many parts), finisher (checks copies)
		public double skill = 0.5;                    // 0 .. 1: how fast, and how rarely a copy comes out flawed; grows with the days
		public double wage = 150;                     // $ a day
		public int days = 0;
		public Employee() { }
	}
	// Stage 3: someone at your counter
	public partial record class Walkin : ICloneable<Walkin> {
		public int id = 0;
		public string name = "", idName = "", request = "";   // the name on the form, the name on their ID, what they're after
		public int hands = 0;                         // 1 a handgun, 2 a long gun, 0 anything
		public double minEnergy = 0, maxEnergy = 0, budget = 0;
		public string dob = "", idDob = "", idExpires = "";   // date of birth on the form and on the ID, and when the ID runs out
		public string trouble = "";                   // "" a clean sale; else why they can't buy (the check denies them, or their
		                                              // ID doesn't match the form, or it's expired): refuse, and call the police
		public bool @checked = false;
		public string result = "";                    // the background check's answer: PROCEED or DENIED
		public int state = 0;                         // 0 waiting, 1 sold, 2 sent away, 3 reported to the police
		public int prop = 1;                          // the property they came into
		public string interest = "";                  // a gun they saw on display there and want to see ("" none)
		// the paperwork (0.8.2): the transfer form they fill in, their ID, and the check you run
		public string address = "", idAddress = "";   // what they wrote; what's on their ID
		public string idNumber = "", idState = "";    // their licence (a made-up format)
		public string sex = "", height = "", weight = "", birthPlace = "";
		public string answers = "";                   // the form's questions (FORM_QUESTIONS), one letter each: Y, N, or ' ' left blank
		public bool signedForm = true;
		public List<string> flaws = new();            // mistakes on the form they'd fix if handed it back: blank, unsigned, address, dob
		public bool scanned = false;
		public string scan = "";                      // the ID scanner's answer: VALID, EXPIRED, NOT VALID
		public string txn = "";                       // the check's transaction number
		public bool badPaper = false;                 // sold to with mistakes still on the form
		// (0.8.47) not everyone wants a gun: "gun", "ammo" (boxes of ammunition), "accessory" (a holster, a sling, a spare
		// magazine...) or "cleaning" (their own gun cleaned: a job for your bench). Only a gun needs the paperwork.
		public string want = "gun";
		public int qty = 1;                           // boxes they're after (ammo, accessories)
		public string theirGun = "";                  // cleaning: the gun they brought in
		public double jobHours = 0, jobPay = 0;       // cleaning: how long it takes, what they'll pay
		// what you'd got to at the counter, kept when you walk away from it: the check system's fields and the step open
		public string[] typed = { "", "", "", "" };
		public int step = 0;
		Walkin ICloneable<Walkin>.Clone() {
			var c = this with { };
			c.flaws = new List<string>(flaws);
			c.typed = typed.ToArray();
			return c;
		}
	}
	// A job taken in at the counter (a gun to clean): done at your bench before the day's builds, paid when it's done
	public partial struct Job {
		public int id = 0; public string who = "", what = ""; public double hours = 0, done = 0, pay = 0;
		public Job() { }
	}

	// Properties (0.8, the owner's plan): you start selling out of your home garage and move up to a shack, a strip-mall
	// unit and a warehouse, and can own several at once. Each is a fixed building (its walls and storefront come with it)
	// that you fill as you like, up to its size; each is set to sell (a store: walk-ins, displays), make (a workshop: its
	// workstations and staff count) or both.
	public partial struct PropertyKind {
		public string id; public string name; public string blurb; public double price, upkeep; public int stations, staff;
		public PropertyKind(string id, string name, string blurb, double price, double upkeep, int stations, int staff) {
			this.id = id; this.name = name; this.blurb = blurb; this.price = price; this.upkeep = upkeep; this.stations = stations; this.staff = staff;
		}
	}
	public partial record class Property : ICloneable<Property> {
		public int id = 1;
		public string kind = "garage";
		public string role = "both";                  // store, workshop, both
		public string name = "";                      // "" = the kind's name
		public SortedDictionary<string, int> stations = newMap<int>();   // what's placed in it (from its map): bench, lathe, mill, qc, counter
		public double rating = 0;                     // the store's rating, 0..5 stars (from its map: displays, decoration, light)
		public List<string> shown = new();            // the guns on its displays
		public int city = -1;                         // where it is (places::cities()), -1 not chosen yet
		public string address = "";                   // its made-up street address there
		public bool sells() => role != "workshop";
		public bool makes() => role != "store";
		Property ICloneable<Property>.Clone() {
			var c = this with { };
			c.stations = copyMap(stations);
			c.shown = new List<string>(shown);
			return c;
		}
	}

	public partial record class Career : ICloneable<Career> {
		public bool on = false;
		public double money = 6000;
		public int day = 1;
		public double reputation = 0;                 // 0 unknown .. 100 famous: more buyers, better contracts
		public double hoursPerDay = 8;                // your own working day (employees add to this, later)
		public SortedDictionary<string, GunSheet> sheets = newMap<GunSheet>();
		public SortedDictionary<string, int> stock = newMap<int>();      // copies made and not yet sold
		public List<Listing> listings = new();
		public List<Build> builds = new();
		public List<Review> reviews = new();
		public List<Contract> contracts = new();
		public List<string> news = new();             // what happened at the end of the last day
		public uint rng = 12345;
		public int nextId = 1;
		public double hoursToday = 0;                 // (hours already worked today by hand: none yet)
		// stage 2
		public List<Employee> staff = new(), candidates = new();
		public int candidatesDay = 0;
		public int shopTier = 0;                      // your building: how many workstations fit (shopStations)
		public SortedDictionary<string, int> stations = newMap<int>();   // workstations placed in your workshop: bench, lathe, mill, qc (and counter)
		public SortedDictionary<string, int> flawed = newMap<int>();     // of the stock, copies with a flaw nobody caught (they jam more)
		// stage 3
		public List<Walkin> walkins = new();
		public int badForms = 0;                      // sales made on forms with mistakes, since the last inspection
		// properties (0.8)
		public List<Property> props = new();
		public int here = 1;                          // the property you're in
		// taxes: profit since the last tax day, paid each week (federal and your main property's state)
		public double taxable = 0, taxesPaid = 0;
		public int taxDay = 1;
		// accessories: plain boxes (magazines, ammunition, holsters, slings, cleaning kits...) sold in your stores
		public int accessories = 0;                   // boxes in stock
		public double accPrice = 45;                  // what you sell one for
		// (0.8.47) early income: boxes of ammunition sold at the counter, and cleaning jobs
		public int ammo = 0;                          // boxes in stock
		public double ammoPrice = 24;                 // what you sell a box for
		public List<Job> jobs = new();
		// (0.9.19) automation bought on the store: how many of each machine you own (they work once placed in a workshop)
		public SortedDictionary<string, int> machines = newMap<int>();
		Career ICloneable<Career>.Clone() {
			var c = this with { };
			c.sheets = cloneMap(sheets);
			c.stock = copyMap(stock);
			c.listings = copyList(listings);
			c.builds = cloneList(builds);
			c.reviews = copyList(reviews);
			c.contracts = copyList(contracts);
			c.news = new List<string>(news);
			c.staff = copyList(staff); c.candidates = copyList(candidates);
			c.stations = copyMap(stations);
			c.flawed = copyMap(flawed);
			c.walkins = cloneList(walkins);
			c.props = cloneList(props);
			c.jobs = copyList(jobs);
			c.machines = copyMap(machines);
			return c;
		}
	}

	// A step done by hand at its machine, scored 0 (botched) .. 1 (perfect). Under 0.15 the work is scrapped (its share of
	// the material lost, the step still to do); otherwise it's done, its hours count, and a rough job raises the copy's
	// chance of coming out flawed. The copy is finished as soon as every step is done. Reported in `msg`.
	public partial struct StepResult {
		public bool done = false, scrapped = false, copyFinished = false, flawed = false; public double lost = 0; public string msg = "";
		public StepResult() { }
	}

	public const double ACC_COST = 18;             // a box of accessories, wholesale
	public const double AMMO_COST = 12;            // a box of ammunition, wholesale
	public const int DEMO_SHOTS = 20, DEMO_HITS = 12;
}
