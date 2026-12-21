// More of the stand-in (see Shim.cs): what the career's people, papers, displays, minigames and US map use
// (Code/Game/ShopPeople.cs, CounterPapers.cs, Displays.cs, Minigames.cs, UsMap.cs). Every member was copied from the
// engine's own source: the file each comes from is named beside it. Bodies do nothing.
#pragma warning disable CS0067, CS0649, CS0414, CS8618
using System;
using System.Collections.Generic;

namespace Sandbox {
	// Sandbox.Engine/Scene/Components/Render/SkinnedModelRenderer.cs
	public sealed class SkinnedModelRenderer : ModelRenderer {
		public bool CreateBoneObjects { get; set; }
		public bool UseAnimGraph { get; set; } = true;
	}
	// Sandbox.Engine/Scene/Components/Navigation/NavMeshAgent.cs
	public sealed class NavMeshAgent : Component {
		public float Height { get; set; } = 64;
		public float Radius { get; set; } = 16;
		public float MaxSpeed { get; set; } = 120f;
		public bool UpdatePosition { get; set; } = true;
		public bool UpdateRotation { get; set; } = false;
		public Vector3 AgentPosition => WorldPosition;
		public bool IsNavigating => false;
		public void SetAgentPosition(Vector3 position) { }
		public void MoveTo(Vector3 targetPosition) { }
		public void Stop() { }
		public Navigation.NavMeshPath GetPath() => new() { Status = Navigation.NavMeshPathStatus.PathNotFound };
	}
	// Sandbox.Graphics/Resources/Resource.cs, Sandbox.Engine/Resources/GameResource.cs
	public abstract partial class Resource { }
	public abstract partial class GameResource : Resource { }
	// Sandbox.Engine/Game/Avatar/Clothing.cs
	public sealed partial class Clothing : GameResource {
		public string Title { get; set; }
		public ClothingCategory Category { get; set; }
		public enum ClothingCategory : int {
			None, Hat, HatCap = Hat, Hair, Skin, Footwear, Bottoms, Tops, Gloves, Facial, Eyewear, NecklaceChain, EarringStud, TShirt,
			Sweatshirt, Hoodie, Shirt, Vest, Knitwear, Jacket, Cardigan, Coat, Gilet, Shorts, Trousers, Jeans, Skirt, Socks, Heels,
			Sandals, Shoes, Trainers, Boots, Slippers, Underwear, Wristwear, Ring, Piercing, Headwear, Fullbody, Dress, Suit, Costume,
			Uniform, Bra, Underpants, HairShort, HairMedium, HairLong, HairUpdo, HairSpecial,
		}
	}
	// Sandbox.Engine/Game/Avatar/ClothingContainer.cs
	public partial class ClothingContainer {
		public class ClothingEntry {
			public ClothingEntry() { }
			public ClothingEntry(Clothing clothing) { Clothing = clothing; }
			public Clothing Clothing { get; set; }
			public float? Tint { get; set; }
		}
		public float Age { get; set; } = 0.5f;
		public float Tint { get; set; } = 0.5f;
		public List<ClothingEntry> Clothing = new();
		public ClothingEntry Add(Clothing clothing) { var e = new ClothingEntry(clothing); Clothing.Add(e); return e; }
	}
	// Sandbox.Engine/Scene/Components/Game/Dresser.cs
	public sealed partial class Dresser : Component {
		public enum ClothingSource { Manual, LocalUser, OwnerConnection }
		public ClothingSource Source { get; set; }
		public SkinnedModelRenderer BodyTarget { get; set; }
		public float ManualTint { get; set; } = 0.5f;
		public float ManualAge { get; set; } = 0.5f;
		public void Apply(ClothingContainer clothing) { }
	}
	// Sandbox.Engine/Systems/Input/Input.Actions.cs
	public static partial class Input {
		public static bool Down(string action, bool complainOnMissing = true) => false;
	}
	// Sandbox.Engine/Scene/Components/Game/PlayerController/PlayerController.Camera.cs, PlayerController.Input.cs
	public sealed partial class PlayerController {
		public bool UseCameraControls { get; set; } = true;
		public bool UseLookControls { get; set; } = true;
	}
	// Sandbox.Engine/Resources/ResourceLibrary.cs
	public static class ResourceLibrary {
		public static IEnumerable<T> GetAll<T>() => Array.Empty<T>();
	}
}

namespace Sandbox.Navigation {
	// Sandbox.Engine/Game/Navigation/NavMesh.Queries.cs
	public struct NavMeshPath {
		public NavMeshPathStatus Status { get; internal set; }
		public readonly bool IsValid => Status == NavMeshPathStatus.Partial || Status == NavMeshPathStatus.Complete;
		public IReadOnlyList<NavMeshPathPoint> Points { readonly get => points ?? Array.Empty<NavMeshPathPoint>(); internal set => points = value; }
		IReadOnlyList<NavMeshPathPoint> points;
	}
	public enum NavMeshPathStatus { StartNotFound, TargetNotFound, PathNotFound, Partial, Complete }
	public struct NavMeshPathPoint { public Vector3 Position; }
}

namespace Sandbox.Citizen {
	// Sandbox.Engine/Scene/Components/Animation/CitizenAnimationHelper.cs (base content)
	public sealed class CitizenAnimationHelper : Component {
		public SkinnedModelRenderer Target { get; set; }
		public void WithLook(Vector3 lookDirection, float eyesWeight = 1.0f, float headWeight = 1.0f, float bodyWeight = 1.0f) { }
		public void WithVelocity(Vector3 Velocity) { }
		public void WithWishVelocity(Vector3 Velocity) { }
		public bool IsGrounded { get; set; }
	}
}

namespace Sandbox.UI {
	// Sandbox.System/Math/Length.cs
	public struct Length {
		public float Value;
		public static implicit operator Length(float value) => new Length { Value = value };
		public static Length? Pixels(float pixels) => new Length { Value = pixels };
		public static Length? Percent(float percent) => new Length { Value = percent };
	}
	// Sandbox.System/UI/Styles/StyleEnums.cs
	public enum PositionMode { Static = 0, Relative, Absolute }
	// Sandbox.UI/Styles/BaseStyles.Generated.cs
	public abstract partial class BaseStyles {
		public Length? Width { get; set; }
		public Length? Height { get; set; }
		public Length? Left { get; set; }
		public Length? Top { get; set; }
		public Length? FontSize { get; set; }
		public Color? FontColor { get; set; }
		public PositionMode? Position { get; set; }
	}
}
