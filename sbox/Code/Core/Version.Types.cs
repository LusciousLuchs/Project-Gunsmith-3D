// Gunsmith3D - version information (from version.hpp, which CMake generates from src/core/version.hpp.in: the version
// is in CMakeLists.txt (project VERSION and GUNSMITH_STAGE); keep these in step with it).
namespace PolyGun;

public static partial class G {
	public const int GUNSMITH_VERSION_MAJOR = 0;
	public const int GUNSMITH_VERSION_MINOR = 10;
	public const int GUNSMITH_VERSION_PATCH = 30;
	public const string GUNSMITH_STAGE = "alpha";              // dev, alpha, beta, rc, or "" for a release
	public const string GUNSMITH_VERSION = "0.10.30-alpha";    // e.g. 0.1.0-alpha
	public const string GUNSMITH_BUILD = "";                   // git commit when built from a checkout, else ""

	// Blueprint file format. Bump when a change means older versions would load a design wrongly,
	// and teach designFromJson to upgrade the older format.
	public const int GUNSMITH_BLUEPRINT_FORMAT = 1;
}

public static partial class version {
	// inline const char* text() { return GUNSMITH_VERSION; }
	public static string text() => GUNSMITH_VERSION;
	// inline const char* full() { return sizeof(GUNSMITH_BUILD) > 1 ? GUNSMITH_VERSION " (" GUNSMITH_BUILD ")" : GUNSMITH_VERSION; }
	public static string full() => GUNSMITH_BUILD.Length > 0 ? GUNSMITH_VERSION + " (" + GUNSMITH_BUILD + ")" : GUNSMITH_VERSION;
}
