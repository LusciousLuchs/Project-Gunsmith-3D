// A thing in your shop, placed by the map's maker in the s&box editor: the office computer, a workstation, the counter,
// the front door, a gun display, a machine. In the original these were the workshop map's entities (station_bench,
// shop_counter...) placed with the level editor's Workstation tool; here any GameObject with this component is one.
// CareerMode counts the workstations and the store's rating from them, and walking up to one and pressing E (or F)
// opens its screen.
using Sandbox;

namespace PolyGun;

public enum ShopKind {
	Computer, Bench, Lathe, Mill, Qc, Counter, Door,
	DisplayCase, DisplayRack, DisplayPedestal, DisplayTallRack, DisplayShortRack, DisplayCabinet, DisplayStand,
	Weld, Press, Furnace, Cnc, Autolathe, Printer, Robotweld,
	Decor, Light,
}

[Title("PolyGun shop thing")]
public sealed class ShopThing : Component {
	// what it is
	[Property] public ShopKind Kind { get; set; } = ShopKind.Computer;
	// a display: the guns on it, by their blueprint names, '|' between places (a tall rack has 6, a short rack 4, a
	// cabinet 3, the others 1)
	[Property] public string Guns { get; set; } = "";
	// decoration: what it is (plant, poster, rug, sign, seat...): different kinds count as variety in the store's rating
	[Property] public string Decor { get; set; } = "";
	// the showpiece stand: its gun turns slowly
	[Property] public bool Turns { get; set; } = true;
	// in the storefront, where customers see it (only those count for the store's rating)
	[Property] public bool InStorefront { get; set; } = true;

	public static readonly List<ShopThing> All = new();   // the ones in the scene now
	protected override void OnStart() { if (!All.Contains(this)) All.Add(this); }
	protected override void OnDestroy() { All.Remove(this); }

	// the original's entity type for it
	public string Type => TypeOf(Kind, Decor);
	public static string TypeOf(ShopKind k, string decor = "") => k switch {
		ShopKind.Computer => "shop_computer",
		ShopKind.Counter => "shop_counter",
		ShopKind.Door => "shop_door",
		ShopKind.Bench => "station_bench",
		ShopKind.Lathe => "station_lathe",
		ShopKind.Mill => "station_mill",
		ShopKind.Qc => "station_qc",
		ShopKind.Weld => "station_weld",
		ShopKind.Press => "station_press",
		ShopKind.Furnace => "station_furnace",
		ShopKind.Cnc => "station_cnc",
		ShopKind.Autolathe => "station_autolathe",
		ShopKind.Printer => "station_printer",
		ShopKind.Robotweld => "station_robotweld",
		ShopKind.DisplayCase => "display_case",
		ShopKind.DisplayRack => "display_rack",
		ShopKind.DisplayPedestal => "display_pedestal",
		ShopKind.DisplayTallRack => "display_tallrack",
		ShopKind.DisplayShortRack => "display_shortrack",
		ShopKind.DisplayCabinet => "display_cabinet",
		ShopKind.DisplayStand => "display_stand",
		ShopKind.Decor => "decor_" + (string.IsNullOrWhiteSpace(decor) ? "thing" : decor.Trim().ToLowerInvariant()),
		ShopKind.Light => "light",
		_ => "",
	};
	// which screen it opens (shop3d.cpp thingOf): 0 the computer, 1 a workstation, 2 the counter, 3 the front door; -1 none
	public static int thingOf(string type) {
		if (type == "shop_computer") return 0;
		if (type.StartsWith("station_", StringComparison.Ordinal)) return 1;
		if (type == "shop_counter") return 2;
		if (type == "shop_door") return 3;
		return -1;
	}
}
