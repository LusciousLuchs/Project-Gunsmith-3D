// A paper target on your own range, placed in the s&box editor: put this on a GameObject where the middle of the paper
// should be, facing the shooter (its forward, the red arrow). With any of these in the scene DemoRange uses them and
// your own walls instead of the range it builds itself.
using Sandbox;

namespace PolyGun;

[Title("PolyGun paper target")]
public sealed class RangeTarget : Component {
	[Property] public float SizeMetres { get; set; } = 0.6f;
	// a target that slides side to side: how far in all (metres; 0: it stands still) and how fast at its quickest
	[Property] public float MovesMetres { get; set; } = 0;
	[Property] public float MetresPerSecond { get; set; } = 1.2f;

	public static readonly List<RangeTarget> All = new();
	protected override void OnAwake() { if (!All.Contains(this)) All.Add(this); }
	protected override void OnDestroy() { All.Remove(this); }

	public RangeShoot.Paper Make() {
		D3 f = D3.Dir(WorldRotation.Forward);
		f.z = 0;
		D3 p = D3.From(WorldPosition);
		return new RangeShoot.Paper { at = p, home = p, n = f.Len < 1e-6 ? new D3(-1, 0, 0) : f.Unit, size = Math.Clamp(SizeMetres, 0.1f, 5f), travel = Math.Max(0, MovesMetres), speed = Math.Max(0, MetresPerSecond) };
	}
}
