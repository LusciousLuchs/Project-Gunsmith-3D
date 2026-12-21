// More of s&box's interface for the rounds, files and parts library port (copied from the engine source: Panel.Input.cs
// MousePosition, Panel.Layout.cs ScaleToScreen/ScaleFromScreen, Panel.Event.cs OnRightClick/OnDoubleClick).
using Sandbox;

namespace Sandbox.UI {
	public partial class Panel {
		public Vector2 MousePosition => default;   // (the mouse, local to the panel's top left, in screen pixels)
		public float ScaleToScreen { get; internal set; } = 1.0f;
		public float ScaleFromScreen => 1.0f / ScaleToScreen;
		protected virtual void OnRightClick(MousePanelEvent e) { }
		protected virtual void OnDoubleClick(MousePanelEvent e) { }
	}
}
