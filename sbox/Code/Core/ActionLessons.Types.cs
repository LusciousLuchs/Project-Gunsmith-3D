// Gunsmith3D - working actions, built step by step on the blank frame (types from actionlessons.hpp; the functions are
// in ActionLessons.cs and Stubs/ActionLessons.Stubs.cs) (0.10.6, the owner's backlog: "tutorials for working weapon
// systems: blowback, short recoil, long recoil, bolt action, gas operated, gas operated with a rotating bolt").
// The lessons' "Do it for me" buttons call these, and the tests build every action from them and fire it, so a player
// who gets stuck always ends up with a gun that works. Nothing here is special-cased in the physics: each stage only
// adds ordinary parts, joints and settings, the same ones the tools make.
namespace PolyGun;

public static partial class actlessons {
	public partial record class ActionLesson : ICloneable<ActionLesson> {
		public string key = "";
		public string title = "";
		public List<string> stages = new();
		public ActionLesson() { }
		public ActionLesson(string key, string title, List<string> stages) { this.key = key; this.title = title; this.stages = stages; }
		ActionLesson ICloneable<ActionLesson>.Clone() {
			var c = this with { };
			c.stages = new List<string>(stages);   // strings are immutable: a plain copy
			return c;
		}
	}
}
