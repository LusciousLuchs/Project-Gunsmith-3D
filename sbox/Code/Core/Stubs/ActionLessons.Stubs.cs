// Stubs for the functions actionlessons.hpp declares (ActionLessons.Types.cs has its types). Each is replaced by its
// translation from actionlessons.cpp, which then removes the stub here. The signatures are the contract.
namespace PolyGun;

public static partial class actlessons {
	// ---------------------------------------------------------------- actionlessons.cpp
	// const std::vector<ActionLesson>& actionLessons();
	public static List<ActionLesson> actionLessons() { throw new NotImplementedException("actionLessons"); }
	// (0.10.19, the owner's: "a lot of people are having trouble just getting started; the tutorial needs to guide the player
	// step by step through making some basic firearms") whole guns for beginners: a magazine-fed pistol and a bolt-action
	// rifle, each built from the Barrel tool's barrel, plain blocks, a fitted magazine and the usual joints. Real feeding.
	// const std::vector<ActionLesson>& gunLessons();
	public static List<ActionLesson> gunLessons() { throw new NotImplementedException("gunLessons"); }
	// bool isGunLesson(const std::string& key);
	public static bool isGunLesson(string key) { throw new NotImplementedException("isGunLesson"); }
	// adds one stage of that action to the design (a stage already there is left alone); "" or what went wrong
	// std::string build(Design& d, const std::string& action, const std::string& stage);   (d changed in place)
	public static string build(Design d, string action, string stage) { throw new NotImplementedException("build"); }
	// whether the design already has that stage (made by the player's own tools or by build)
	// bool done(const Design& d, const std::string& action, const std::string& stage);
	public static bool done(Design d, string action, string stage) { throw new NotImplementedException("done"); }
	// every stage in turn, from the blank frame
	// Design buildAll(const std::string& action);
	public static Design buildAll(string action) { throw new NotImplementedException("buildAll"); }
	// the parts a stage works on, found by name, else by role (so the player's own parts are used where they drew them)
	// int barrelOf(const Design& d);
	public static int barrelOf(Design d) { throw new NotImplementedException("barrelOf"); }
	// int boltOf(const Design& d);
	public static int boltOf(Design d) { throw new NotImplementedException("boltOf"); }
}
