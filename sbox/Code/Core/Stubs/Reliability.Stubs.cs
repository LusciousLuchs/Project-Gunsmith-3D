// Stubs for the functions reliability.hpp declares (Reliability.Types.cs has its types). Each is replaced by its
// translation from reliability.cpp, which then removes the stub here. The signatures are the contract.
namespace PolyGun;

public static partial class sim {
	// ---------------------------------------------------------------- reliability.cpp
	// The plain way to work this gun's action (bolt, slide, lever, break-open...) as hand keys, worked out from its parts
	// the way the reliability test works it: for a slot with nothing recorded. Empty when there's nothing to work.
	// Animation autoWorkAction(Sim& S);
	public static Animation autoWorkAction(Sim S) { throw new NotImplementedException("autoWorkAction"); }

	// Runs headless; can take a while for many rounds, so `done` reports progress (rounds fired) and `cancel` stops it.
	// ReliabilityReport runReliability(const Design& d, const ReliabilityOptions& o, std::atomic<int>* done = nullptr,
	//                                  const std::atomic<bool>* cancel = nullptr);
	// (no threads in the core: `done` is told the rounds fired so far (C++ done->store(n)), `cancel` is asked whether to
	// stop (C++ cancel->load()); either may be null)
	public static ReliabilityReport runReliability(Design d, ReliabilityOptions o, Action<int> done = null, Func<bool> cancel = null) { throw new NotImplementedException("runReliability"); }
}
