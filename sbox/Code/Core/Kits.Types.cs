// Gunsmith3D - action kits (types from kits.hpp; the functions are in Kits.cs and Stubs/Kits.Stubs.cs): a working
// mechanism (an example's action: its breech, barrel, feeding, extraction and fire
// control, with the frame they run in) dropped into your own gun. The kit's parts are added under new names, moved so
// its breech face lands where your gun's is, and your gun's breech settings become the kit's. Nothing here knows what
// kind of gun a kit is: it's the same parts, joints and settings the example is made of.
namespace PolyGun;

public partial struct KitInfo {
	public string key = "", preset = "", label = "", blurb = "";
	public KitInfo() { }
	public KitInfo(string key, string preset, string label, string blurb) { this.key = key; this.preset = preset; this.label = label; this.blurb = blurb; }
}
