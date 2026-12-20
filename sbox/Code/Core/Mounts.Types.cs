// Gunsmith3D - Mounts for attachments (constants from mounts.hpp; the functions are in Mounts.cs and
// Stubs/Mounts.Stubs.cs): Picatinny rails (real parts, slotted to MIL-STD-1913) and typed attachment
// points. No graphics here.
namespace PolyGun;

public static partial class mounts {
	// MIL-STD-1913 (Picatinny), mm
	public const double RAIL_WIDTH = 21.2;     // across the top
	public const double RAIL_HEIGHT = 9.4;     // base to top
	public const double SLOT_PITCH = 10.01;    // slot centre to slot centre
	public const double SLOT_WIDTH = 5.23;
	public const double SLOT_DEPTH = 3.0;
}
