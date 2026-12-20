// Gunsmith3D - how a person's body takes up a gun (types from stance.hpp; the functions are in Stance.cs and
// Stubs/Stance.Stubs.cs) (0.10.28, the owner's: "why does she put it to her face like that?").
// A body standing bolt upright with its eye on the sights holds the stock in front of its jaw, nowhere near the
// shoulder. A shooter brings the head down to the stock instead: the chest leans in a little, the neck and head bend
// forward and tip toward the firing shoulder (the cheek on the comb), the face turns back to look down the bore when
// the body stands bladed, and the firing shoulder comes up into the butt. solveStance finds that bend for a character
// and a gun; npcStanced is the character bent so. No graphics.
namespace PolyGun;

public static partial class G {
	// (0.10.30, the owner's references: standing, kneeling on one knee, sitting cross-legged, lying prone) how the body is
	// set down under the gun: the legs and, lying down, the whole body tipped forward onto the ground
	public const int STANCE_STAND = 0, STANCE_KNEEL = 1, STANCE_SIT = 2, STANCE_PRONE = 3, STANCE_COUNT = 4;
}

public partial record class Stance : ICloneable<Stance> {
	public int kind = STANCE_STAND;
	public double lean = 0;    // the chest tipped forward from the hips (degrees)
	public double neck = 0;    // the neck bent forward (degrees)
	public double head = 0;    // the head bent forward on the neck (degrees)
	public double roll = 0;    // the head tipped toward the firing shoulder, neck and head together (degrees)
	public double turn = 0;    // the face turned toward the firing side (+) or away from it, neck and head together (degrees)
	public double shrug = 0;   // the firing shoulder raised (mm)
	public double twist = 0;   // the chest turned further than the hips, the firing shoulder back (degrees; the face stays)
	public double fwdR = 0, fwdL = 0;   // the firing (right) and support (left) shoulders brought forward round the chest, as an
	                                    // arm reaching out does (mm)
	public double pocketIn = -1, pocketUp = -25;   // where on the shoulder the butt sits: mm in from the joint (-1: a third of
	                                               // the way to the middle) and up from it (a high stock rides on top of it)
	public double miss = 0;    // (solved) how far the shoulder pocket is left from the butt plate (mm)
	public double[] shortBy = { 0, 0 };   // (solved) how far each hand ([0] firing, [1] support) is past its straight arm (mm; < 0: in reach)
	public double kneeFix = 0, toeFix = 0;   // (solved, kneeling) the firing thigh and foot turned further so the knee and the
	                                         // tucked toes come down on the ground the support foot stands on (degrees)
	Stance ICloneable<Stance>.Clone() {
		var c = this with { };
		c.shortBy = shortBy.ToArray();
		return c;
	}
}

// What the gun asks of the body. Points are in the body's frame: mm from the aiming eye, forward, up and right.
public partial record class StanceAim : ICloneable<StanceAim> {
	public bool butt = false;                                     // a stock to bed into the shoulder
	public double[] buttA = { 0, 0, 0 }, buttB = { 0, 0, 0 };    // the butt plate: the pocket may sit anywhere on this line
	public double yaw = 0;                                        // the body turned against the gun (the hold's, degrees)
	public int kind = STANCE_STAND;                               // standing, kneeling, sitting or prone
	public bool cheek = true;                                     // aiming: the cheek comes down to the stock (false: head up)
	// the hands on the gun: each wrist, and the arm's length shoulder to wrist (0: the character's own)
	public bool[] hand = { false, false };                        // [0] firing (right), [1] support (left)
	public double[][] wrist = { new double[] { 0, 0, 0 }, new double[] { 0, 0, 0 } };
	public double[] arm = { 0, 0 };
	StanceAim ICloneable<StanceAim>.Clone() {
		var c = this with { };
		c.buttA = buttA.ToArray();
		c.buttB = buttB.ToArray();
		c.hand = hand.ToArray();
		c.wrist = new double[][] { wrist[0].ToArray(), wrist[1].ToArray() };
		c.arm = arm.ToArray();
		return c;
	}
}
