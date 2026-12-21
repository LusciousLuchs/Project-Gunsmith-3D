// More of the stand-in (see Shim.cs): what career mode (Code/Game/Career*.cs, ShopThing.cs) uses. Every member was
// copied from the engine's own source: the file each comes from is named beside it. Bodies do nothing, except GameTask,
// which runs the work at once so the checks see its result.
#pragma warning disable CS0067, CS0649, CS0414, CS8618
using System;
using System.Threading.Tasks;

namespace Sandbox {
	// Sandbox.System/Attributes/Property.cs
	[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Event | AttributeTargets.Method)]
	public class PropertyAttribute : Attribute {
		public string Name { get; set; }
		public string Title { get; set; }
		public PropertyAttribute() : base() { }
	}
	// Sandbox.Engine/Game/Game/Game.Scene.cs
	public static partial class Game {
		public static bool ChangeScene(string target) => true;
	}
	// Sandbox.System/Tasks/TaskSource.cs (GameTask)
	public static partial class GameTask {
		public static Task<T> RunInThreadAsync<T>(Func<T> func) => Task.FromResult(func());
	}
	// Sandbox.Engine/Systems/Input/Input.Actions.cs
	public static partial class Input {
		public static bool EscapePressed { get; set; }
		public static bool Pressed(string action) => false;
	}
	// Sandbox.Engine/Scene/Components/Game/PlayerController/PlayerController.Input.cs, PlayerController.cs
	public sealed partial class PlayerController : Component {
		public bool UseInputControls { get; set; } = true;
		public Vector3 WishVelocity { get; set; }
	}
}
