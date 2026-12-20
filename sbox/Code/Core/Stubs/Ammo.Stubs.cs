// Stubs for the functions ammo.hpp declares (Ammo.Types.cs has its types). Each is replaced by its translation from
// ammo.cpp, which then removes the stub here. The signatures are the contract.
namespace PolyGun;

public static partial class ammo {
	// ---------------------------------------------------------------- ammo.cpp
	// const std::vector<Powder>& powders();          // [0] = "" standard
	public static List<Powder> powders() { throw new NotImplementedException("ammo.powders"); }
	// const Powder& powderOf(const std::string& id); // unknown: standard
	public static Powder powderOf(string id) { throw new NotImplementedException("ammo.powderOf"); }
	// int powderIndex(const std::string& id);
	public static int powderIndex(string id) { throw new NotImplementedException("ammo.powderIndex"); }

	// const std::vector<CaseMat>& caseMats();        // [0] = "" brass
	public static List<CaseMat> caseMats() { throw new NotImplementedException("ammo.caseMats"); }
	// const CaseMat& caseMatOf(const std::string& id);
	public static CaseMat caseMatOf(string id) { throw new NotImplementedException("ammo.caseMatOf"); }
	// int caseMatIndex(const std::string& id);
	public static int caseMatIndex(string id) { throw new NotImplementedException("ammo.caseMatIndex"); }

	// bool hasCase(const Cartridge& c);              // a case is left to extract (not caseless, paper, a muzzle load or a rocket)
	public static bool hasCase(Cartridge c) { throw new NotImplementedException("ammo.hasCase"); }
	// bool checked(const Cartridge& c);              // pressure rules apply (not rockets, recoilless rounds or muzzle loads, which have their own)
	public static bool @checked(Cartridge c) { throw new NotImplementedException("ammo.checked"); }
	// double caseVolume(const Cartridge& c);         // mm3, gross
	public static double caseVolume(Cartridge c) { throw new NotImplementedException("ammo.caseVolume"); }
	// double pressureMPa(const Cartridge& c);        // peak chamber pressure, estimated from the energy and the case (the load included)
	public static double pressureMPa(Cartridge c) { throw new NotImplementedException("ammo.pressureMPa"); }
	// double usualPressureMPa(const Cartridge& c);   // the same at the usual charge
	public static double usualPressureMPa(Cartridge c) { throw new NotImplementedException("ammo.usualPressureMPa"); }
	// double usualBarrelMM(const Cartridge& c);      // the barrel its velocity is for (bore about 4.5 times the case's volume)
	public static double usualBarrelMM(Cartridge c) { throw new NotImplementedException("ammo.usualBarrelMM"); }
	// double barrelFactor(const Cartridge& c, double barrelMM);   // velocity in that barrel against its usual one (1 for standard powder)
	public static double barrelFactor(Cartridge c, double barrelMM) { throw new NotImplementedException("ammo.barrelFactor"); }
	// double unburnt(const Cartridge& c, double barrelMM);        // share of the powder still burning at the muzzle (flash)
	public static double unburnt(Cartridge c, double barrelMM) { throw new NotImplementedException("ammo.unburnt"); }
	// double velocityIn(const Cartridge& c, double barrelMM);     // m/s from that barrel with this load (barrelMM 0: its usual one)
	public static double velocityIn(Cartridge c, double barrelMM) { throw new NotImplementedException("ammo.velocityIn"); }
	// double flashK(const Cartridge& c, double barrelMM);         // the muzzle flash against usual (powder still burning flashes more)
	public static double flashK(Cartridge c, double barrelMM) { throw new NotImplementedException("ammo.flashK"); }
	// double caseHoldsMPa(const Cartridge& c);       // what the case's walls take before they split
	public static double caseHoldsMPa(Cartridge c) { throw new NotImplementedException("ammo.caseHoldsMPa"); }
	// double primerHoldsMPa(const Cartridge& c);     // past this, primers pierce
	public static double primerHoldsMPa(Cartridge c) { throw new NotImplementedException("ammo.primerHoldsMPa"); }
	// double splitChance(const Cartridge& c);        // a shot's chance of a split case from its own walls and pressure
	public static double splitChance(Cartridge c) { throw new NotImplementedException("ammo.splitChance"); }
	// double squibChance(const Cartridge& c);        // a shot's chance of a bullet that stops in the bore (too little powder)
	public static double squibChance(Cartridge c) { throw new NotImplementedException("ammo.squibChance"); }
	// double pierceChance(const Cartridge& c);
	public static double pierceChance(Cartridge c) { throw new NotImplementedException("ammo.pierceChance"); }
	// double burstsAtMPa(const std::string& chamberMaterial);     // a chamber of this material bursts past this
	public static double burstsAtMPa(string chamberMaterial) { throw new NotImplementedException("ammo.burstsAtMPa"); }
	// double crackSpeed(const std::string& material);             // m/s a breech of this material takes into its stop
	public static double crackSpeed(string material) { throw new NotImplementedException("ammo.crackSpeed"); }
	// std::vector<std::string> warnings(const Cartridge& c);      // for the cartridge designer, in game terms
	public static List<string> warnings(Cartridge c) { throw new NotImplementedException("ammo.warnings"); }
	// (0.10.31) the pressure judgement at the end of the push: (P / 250 MPa) x (how far the breech has opened) / (the
	// case head's web, 0.35 x its width x its walls x its strength). Under 0.8 the case is held; up to 1.2 it may split;
	// up to 3 it ruptures (gas into the action, the case stuck, the gun may crack); past 3 the gun comes apart.
	// double ruptureIndex(const Cartridge& c, double gapMM);
	public static double ruptureIndex(Cartridge c, double gapMM) { throw new NotImplementedException("ammo.ruptureIndex"); }

	// ---- in the simulation (Sim's fields: fouling, boreWear, pinDamage, boreBlocked, caseStuck, stuckWhy, wrecked...)
	// void onShot(sim::Sim& S);                      // a round just went off in the swapped-in chamber (fireChamber)
	public static void onShot(sim.Sim S) { throw new NotImplementedException("ammo.onShot"); }
	// bool strikeFails(sim::Sim& S);                 // a pierced primer earlier has damaged the pin: this strike may be too light
	public static bool strikeFails(sim.Sim S) { throw new NotImplementedException("ammo.strikeFails"); }
	// void pressureEnd(sim::Sim& S, int chamber, double gapMM);   // the push has ended: was the case held?
	public static void pressureEnd(sim.Sim S, int chamber, double gapMM) { throw new NotImplementedException("ammo.pressureEnd"); }
	// bool slips(sim::Sim& S, double pressureLeft);  // extraction: does the claw tear off the rim this time?
	public static bool slips(sim.Sim S, double pressureLeft) { throw new NotImplementedException("ammo.slips"); }
	// void breechSpeed(sim::Sim& S, double v);       // the breech's speed against the chamber, each substep (cracks)
	public static void breechSpeed(sim.Sim S, double v) { throw new NotImplementedException("ammo.breechSpeed"); }
	// void wreck(sim::Sim& S, int malf, const std::string& why);  // it's broken: no more shots until it's mended (restarted)
	public static void wreck(sim.Sim S, int malf, string why) { throw new NotImplementedException("ammo.wreck"); }
	// void clean(sim::Sim& S);                       // fouling gone
	public static void clean(sim.Sim S) { throw new NotImplementedException("ammo.clean"); }
	// bool knockOut(sim::Sim& S);                    // a case stuck in the chamber (the claw tore off it) pried out; false if none
	public static bool knockOut(sim.Sim S) { throw new NotImplementedException("ammo.knockOut"); }
	// void clearBore(sim::Sim& S);                   // a squib's bullet driven out of the bore with a rod
	public static void clearBore(sim.Sim S) { throw new NotImplementedException("ammo.clearBore"); }
	// std::string state(const sim::Sim& S);          // fouling / wear / pin, in words ("" when there's nothing to say)
	public static string state(sim.Sim S) { throw new NotImplementedException("ammo.state"); }
}
