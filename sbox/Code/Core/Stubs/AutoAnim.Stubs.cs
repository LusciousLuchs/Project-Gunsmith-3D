// Stubs for the functions autoanim.hpp declares (AutoAnim.Types.cs has its types). Each is replaced by its translation
// from autoanim.cpp, which then removes the stub here. The signatures are the contract.
namespace PolyGun;

public static partial class G {
	// ---------------------------------------------------------------- autoanim.cpp
	// const AnimBody& animBody();   (the one in use: change it with setAnimBody)
	public static AnimBody animBody() { throw new NotImplementedException("animBody"); }
	// void setAnimBody(const AnimBody& b);   (keeps a copy)
	public static void setAnimBody(AnimBody b) { throw new NotImplementedException("setAnimBody"); }
	// (0.10.0, the owner's: "stripper clips need a reload animation of their own; the bullets just teleport into the gun")
	// a quick stripper-clip reload for a gun that has none of its own: the action worked open the plain way (as it is in this
	// sim now), the support hand brings a clip from the belt, strips it in and throws it away, and the action is closed.
	// Not dressed or checked (it's made the moment R is pressed); empty when the gun can't be loaded so.
	// Animation quickClipReload(const Design& d, sim::Sim& S);
	public static Animation quickClipReload(Design d, sim.Sim S) { throw new NotImplementedException("quickClipReload"); }
	// bool canAutoAnimate(const std::string& slot);   // work_action, reload, reload_empty, inspect, clear_jam
	public static bool canAutoAnimate(string slot) { throw new NotImplementedException("canAutoAnimate"); }
	// Animation autoAnimate(const Design& d, const std::string& slot, AutoAnimReport* rep = nullptr);
	// (rep: the report, written at the end; the form without it is in AutoAnim.Types.cs)
	public static Animation autoAnimate(Design d, string slot, out AutoAnimReport rep) { throw new NotImplementedException("autoAnimate"); }
	// Bits of this hand inside the gun as it's held (finger and palm bones sampled along their length); 0 = clear.
	// int handClips(const Design& d, const HandHold& h, int side);
	public static int handClips(Design d, HandHold h, int side) { throw new NotImplementedException("handClips"); }
	// The same over a whole animation, sampled every `dt` seconds (both hands, while they're on the gun).
	// int animClips(const Design& d, const Animation& a, double dt = 0.02);
	public static int animClips(Design d, Animation a, double dt = 0.02) { throw new NotImplementedException("animClips"); }
}
