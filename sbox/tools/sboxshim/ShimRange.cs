// More of the stand-in (see Shim.cs): what the range (Code/Game/DemoRange.cs), the shop's walls (CareerMode.cs) and the
// ID photos (IdPhotos.cs) use. Every member was copied from the engine's own source: the file is named beside it.
#pragma warning disable CS0067, CS0649, CS0414, CS8618
using System;

namespace Sandbox {
	// Sandbox.Engine/Scene/Scene/Scene.Trace.cs
	public partial class Scene { public SceneTrace Trace => new SceneTrace(); }
	public partial struct SceneTrace {
		public SceneTrace Ray(in Vector3 from, in Vector3 to) => this;
		public readonly SceneTrace Radius(float radius) => this;
		public readonly SceneTrace IgnoreGameObjectHierarchy(GameObject obj) => this;
		public readonly SceneTrace IgnoreDynamic() => this;
		public readonly SceneTraceResult Run() => new SceneTraceResult { Fraction = 1 };
	}
	public struct SceneTraceResult { public bool Hit; public bool StartedSolid; public Vector3 Normal; public float Fraction; }
	// Sandbox.Engine/Scene/Components/Camera/CameraView.cs
	public struct CameraView { public Vector3 Position; public Rotation Rotation; public float FieldOfView; public float ZNear; public float ZFar; }
	public interface ICameraModifier {
		public int CameraOrder => 0;
		public void ModifyCamera(CameraComponent camera, ref CameraView view) { }
		public void PostCameraSetup(CameraComponent camera, in CameraView view) { }
	}
	// Sandbox.Engine/Systems/Render/CommandList/ViewSetup.cs
	public struct ViewSetup { }
	// Sandbox.Engine/Scene/Components/Camera/CameraComponent.cs
	public partial class CameraComponent {
		public bool IsMainCamera { get; set; } = true;
		public Color BackgroundColor { get; set; }
		public bool RenderToTexture(Texture target, in ViewSetup config = default) => true;
	}
	// Sandbox.Graphics/Textures/Builder/Texture.Create.cs
	public partial class Texture { public static Texture CreateRenderTarget(string name, ImageFormat format, Vector2 size) => new Texture(); }
	// Sandbox.Engine/Scene/Components/Game/PlayerController/PlayerController.Input.cs, PlayerController.DefaultControls.cs
	public sealed partial class PlayerController {
		public float LookSensitivity { get; set; } = 1;
		public bool IsDucking { get; set; }
	}
	// Sandbox.Engine/Scene/Components/Collider/Collider.cs, BoxCollider.cs
	public abstract partial class Collider : Component { public bool Static { get; set; } }
	public sealed partial class BoxCollider : Collider { public Vector3 Scale { get; set; } }
}
