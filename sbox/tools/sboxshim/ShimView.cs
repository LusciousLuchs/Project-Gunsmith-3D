// The s&box pieces the view's controls, reference pictures and settings use (Scene/Components/Camera/CameraComponent.cs
// Orthographic and OrthographicHeight; Graphics/Textures/Texture.cs Width and Height), as the engine has them.
namespace Sandbox {
	public partial class CameraComponent {
		public bool Orthographic { get; set; }
		public float OrthographicHeight { get; set; } = 1204;
	}
	public partial class Texture {
		public int Width => 0;
		public int Height => 0;
	}
}
