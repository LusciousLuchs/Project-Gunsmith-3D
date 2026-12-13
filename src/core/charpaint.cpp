// Gunsmith3D - painting the characters' clothes (see charpaint.hpp).
#include "charpaint.hpp"
#include <algorithm>
#include <cmath>
#include <map>
#include <mutex>
#include <thread>
#include <functional>
#include <cstdlib>
#include <cstdio>

namespace charpaint {
namespace {
constexpr double PI_ = 3.14159265358979323846;
struct RGB { float r = 0, g = 0, b = 0; };
RGB hex(const std::string& s) {
    unsigned v = 0x808080;
    if (s.size() >= 7 && s[0] == '#') v = (unsigned)std::strtoul(s.substr(1, 6).c_str(), nullptr, 16);
    return {(float)((v >> 16) & 255), (float)((v >> 8) & 255), (float)(v & 255)};
}
RGB shade(RGB c, float k) { return {std::min(255.f, c.r * k), std::min(255.f, c.g * k), std::min(255.f, c.b * k)}; }
RGB mix(RGB a, RGB b, float t) { t = std::clamp(t, 0.f, 1.f); return {a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t}; }
double ss(double a, double b, double x) { double t = std::clamp((x - a) / (b - a), 0.0, 1.0); return t * t * (3 - 2 * t); }

// ---------------------------------------------------------------- where each texel is on the body
struct Sample { float p[3] = {0, 0, 0}, n[3] = {0, 1, 0}; short bone = -1; unsigned char part = 0; bool set = false; };
struct PosMap { int size = 0; std::vector<Sample> s; };
std::mutex gMapLock;
std::map<std::string, PosMap> gMaps;

const PosMap& posMap(const charmesh::Mesh& m, int size) {
    std::lock_guard<std::mutex> lk(gMapLock);
    const std::string key = m.name + "@" + std::to_string(size);
    auto it = gMaps.find(key);
    if (it != gMaps.end()) return it->second;
    PosMap pm; pm.size = size; pm.s.assign((size_t)size * size, Sample{});
    std::vector<float> depth((size_t)size * size, 0);
    for (size_t f = 0; f + 2 < m.idx.size(); f += 3) {
        const int c[3] = {m.idx[f], m.idx[f + 1], m.idx[f + 2]};
        double U[3], V[3];
        for (int k = 0; k < 3; k++) { U[k] = m.uv[(size_t)c[k] * 2] * size; V[k] = m.uv[(size_t)c[k] * 2 + 1] * size; }
        const double den = (V[1] - V[2]) * (U[0] - U[2]) + (U[2] - U[1]) * (V[0] - V[2]);
        if (std::fabs(den) < 1e-12) continue;
        const int x0 = std::max(0, (int)std::floor(std::min({U[0], U[1], U[2]}))), x1 = std::min(size - 1, (int)std::ceil(std::max({U[0], U[1], U[2]})));
        const int y0 = std::max(0, (int)std::floor(std::min({V[0], V[1], V[2]}))), y1 = std::min(size - 1, (int)std::ceil(std::max({V[0], V[1], V[2]})));
        // (the dominant bone where the three corners' weights meet: summed over them)
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++) {
                const double px = x + 0.5, py = y + 0.5;
                double a = ((V[1] - V[2]) * (px - U[2]) + (U[2] - U[1]) * (py - V[2])) / den;
                double b = ((V[2] - V[0]) * (px - U[2]) + (U[0] - U[2]) * (py - V[2])) / den;
                double g = 1 - a - b;
                const double e = -0.02;   // (a hair over the edge, so neighbouring triangles leave no gap)
                if (a < e || b < e || g < e) continue;
                Sample& S = pm.s[(size_t)y * size + x];
                const double w[3] = {a, b, g};
                double n[3] = {0, 0, 0};
                for (int i = 0; i < 3; i++) {
                    S.p[i] = 0;
                    for (int k = 0; k < 3; k++) S.p[i] += (float)(w[k] * m.pos[(size_t)c[k] * 3 + i]);
                    for (int k = 0; k < 3; k++) n[i] += w[k] * m.nrm[(size_t)c[k] * 3 + i];
                }
                double nl = std::sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]);
                for (int i = 0; i < 3; i++) S.n[i] = (float)(nl > 1e-9 ? n[i] / nl : (i == 1));
                std::map<int, double> bw;
                for (int k = 0; k < 3; k++)
                    for (int j = 0; j < 4; j++) if (m.wt[(size_t)c[k] * 4 + j]) bw[m.bone[(size_t)c[k] * 4 + j]] += w[k] * m.wt[(size_t)c[k] * 4 + j];
                double best = -1;
                for (auto& [bn, v] : bw) if (v > best) { best = v; S.bone = (short)bn; }
                int pk = a >= b && a >= g ? 0 : b >= g ? 1 : 2;
                S.part = m.part[(size_t)c[pk]];
                S.set = true;
            }
    }
    // spread the edges a few texels out, so the picture's filtering never reaches the empty space between pieces
    for (int pass = 0; pass < 4; pass++) {
        std::vector<Sample> next = pm.s;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++) {
                if (pm.s[(size_t)y * size + x].set) continue;
                for (auto [dx, dy] : {std::pair{1, 0}, {-1, 0}, {0, 1}, {0, -1}, {1, 1}, {-1, -1}, {1, -1}, {-1, 1}}) {
                    int X = x + dx, Y = y + dy;
                    if (X < 0 || Y < 0 || X >= size || Y >= size || !pm.s[(size_t)Y * size + X].set) continue;
                    next[(size_t)y * size + x] = pm.s[(size_t)Y * size + X];
                    break;
                }
            }
        pm.s.swap(next);
    }
    return gMaps[key] = std::move(pm);
}

// ---------------------------------------------------------------- the body's landmarks
enum BP { PELVIS, CHEST, NECK, HEAD, UPPER, FORE, HAND, THIGH, SHIN, FOOT, OTHER };
BP partOf(const std::string& nm) {
    static const std::pair<const char*, BP> T[] = {{"Pelvis", PELVIS}, {"Chest", CHEST}, {"Neck", NECK}, {"Head", HEAD}, {"Upper arm", UPPER}, {"Forearm", FORE},
                                                   {"Hand", HAND}, {"Thigh", THIGH}, {"Shin", SHIN}, {"Foot", FOOT}};
    for (auto& [k, v] : T) if (nm.rfind(k, 0) == 0) return v;
    return OTHER;
}
struct Ctx {
    const CharLook& L;
    std::vector<BP> part;
    std::vector<std::array<double, 6>> seg;   // each mesh bone's start and end
    double hip = 918, chestA = 1073, neck = 1413, chin = 1500, shoulderY = 1379, shoulderX = 186, waist = 1000, knee = 505, ankle = 71;
    double hipZ = 0, neckZ = 0, neckR = 58;
    std::vector<std::pair<double, double>> mid;   // the trunk's middle (y, z), measured every 20 mm
    double neckAt[36];                            // the neck's own outline round (0, neckZ), every 10 degrees from straight ahead
    RGB skin, top, pants, shoe, belt;
    bool open = false;   // painting an open shirt (worn over a tee)
    // m: the mesh being painted (its bones); land: the body it's measured against (m itself when that's the body)
    explicit Ctx(const CharLook& look, const charmesh::Mesh& m, const charmesh::Mesh* land = nullptr) : L(look) {
        for (double& r : neckAt) r = neckR;
        const charmesh::Skeleton* sk = charmesh::skeleton(look.body == "female" ? "female" : "male");
        for (auto& nm : m.bones) {
            part.push_back(partOf(nm));
            std::array<double, 6> s{0, 0, 0, 0, 1, 0};
            if (sk) if (const charmesh::BoneAt* b = charmesh::boneAt(*sk, nm)) s = {b->a[0], b->a[1], b->a[2], b->b[0], b->b[1], b->b[2]};
            seg.push_back(s);
        }
        if (sk) {
            auto Y = [&](const char* nm, bool end = false) { const charmesh::BoneAt* b = charmesh::boneAt(*sk, nm); return b ? (end ? b->b[1] : b->a[1]) : 0.0; };
            hip = Y("Pelvis"); chestA = Y("Chest"); neck = Y("Neck"); chin = Y("Head"); shoulderY = Y("Upper arm (right)");
            if (const charmesh::BoneAt* u = charmesh::boneAt(*sk, "Upper arm (right)")) shoulderX = std::fabs(u->a[0]);
            knee = Y("Shin (right)"); ankle = Y("Foot (right)");
            // the body's real middle line (the spine's bones run near the back) at the hips and the neck, and the neck's
            // radius a little above where it meets the shoulders
            const charmesh::Mesh& B = land ? *land : m;
            auto midZ = [&](double y, double& out) {
                double lo = 1e9, hi = -1e9;
                for (int v = 0; v < B.corners(); v++) {
                    const float* q = &B.pos[(size_t)v * 3];
                    if (std::fabs(q[1] - y) < 12 && std::fabs(q[0]) < 30) { lo = std::min(lo, (double)q[2]); hi = std::max(hi, (double)q[2]); }
                }
                if (hi > lo) out = (lo + hi) / 2;
            };
            midZ(hip + 40, hipZ);
            midZ(neck + 45, neckZ);
            for (double y = hip - 120; y <= neck + 100; y += 20) {
                double z = std::nan("");
                midZ(y, z);
                if (!std::isnan(z)) mid.push_back({y, z});
            }
            std::vector<double> hs;   // (high enough to be clear of the shoulders' slope; the middle value)
            for (int v = 0; v < B.corners(); v++) {
                const float* q = &B.pos[(size_t)v * 3];
                const double h = std::hypot(q[0], q[2] - neckZ);
                if (std::fabs(q[1] - (neck + 45)) < 12 && h < 95) hs.push_back(h);
            }
            if (hs.size() > 8) { std::nth_element(hs.begin(), hs.begin() + hs.size() / 2, hs.end()); neckR = hs[hs.size() / 2]; }
            // (an oval, deeper than wide: measured from the middle alone, a shirt climbed the back of the neck's sides
            // and dipped down the middle as a V)
            for (double& r : neckAt) r = -1;
            for (int v = 0; v < B.corners(); v++) {
                const float* q = &B.pos[(size_t)v * 3];
                const double h = std::hypot(q[0], q[2] - neckZ);
                if (std::fabs(q[1] - (neck + 40)) > 16 || h > 1.35 * neckR) continue;
                const int k = ((int)std::floor((std::atan2(q[0], q[2] - neckZ) + PI_) / (2 * PI_) * 36 + 18)) % 36;
                neckAt[k] = std::max(neckAt[k], h);
            }
            for (int pass = 0; pass < 36; pass++)   // (empty bins from their neighbours)
                for (int k = 0; k < 36; k++)
                    if (neckAt[k] < 0) { const double a = neckAt[(k + 35) % 36], b = neckAt[(k + 1) % 36]; if (a > 0 || b > 0) neckAt[k] = a > 0 && b > 0 ? (a + b) / 2 : std::max(a, b); }
            double sm[36];
            for (int k = 0; k < 36; k++) sm[k] = neckAt[k] > 0 ? neckAt[k] : neckR;
            for (int pass = 0; pass < 2; pass++) {
                double nx[36];
                for (int k = 0; k < 36; k++) nx[k] = 0.25 * sm[(k + 35) % 36] + 0.5 * sm[k] + 0.25 * sm[(k + 1) % 36];
                std::copy(nx, nx + 36, sm);
            }
            std::copy(sm, sm + 36, neckAt);
            waist = hip + 0.55 * (chestA - hip);
        }
        skin = hex(L.skin); top = hex(L.topColor); pants = L.top == "coveralls" ? hex(L.topColor) : hex(L.pantsColor); shoe = hex(L.shoes); belt = hex(L.beltColor);
    }
    double tAlong(int bone, const float* p) const {
        if (bone < 0 || bone >= (int)seg.size()) return 0;
        const auto& s = seg[bone];
        double d[3] = {s[3] - s[0], s[4] - s[1], s[5] - s[2]}, l2 = d[0] * d[0] + d[1] * d[1] + d[2] * d[2];
        return l2 > 1e-9 ? ((p[0] - s[0]) * d[0] + (p[1] - s[1]) * d[1] + (p[2] - s[2]) * d[2]) / l2 : 0;
    }
    // how far toward the front a point on the trunk or neck is (-1 straight behind .. 1 straight ahead), from where it is
    // round the body's middle line, not which way the surface faces there (that jumps from triangle to triangle)
    double neckRadius(const float* p) const {   // the neck's outline in p's direction round it
        const double f = (std::atan2(p[0], p[2] - neckZ) + PI_) / (2 * PI_) * 36 + 17.5;
        const int k = (int)std::floor(f);
        const double u = f - k;
        return neckAt[((k % 36) + 36) % 36] * (1 - u) + neckAt[(((k + 1) % 36) + 36) % 36] * u;
    }
    double midAt(double y) const {
        if (mid.empty()) { const double u = std::clamp((y - hip) / std::max(1.0, neck - hip), 0.0, 1.0); return hipZ + (neckZ - hipZ) * u; }
        if (y <= mid.front().first) return mid.front().second;
        for (size_t i = 1; i < mid.size(); i++)
            if (y <= mid[i].first) { const double u = (y - mid[i - 1].first) / (mid[i].first - mid[i - 1].first); return mid[i - 1].second + (mid[i].second - mid[i - 1].second) * u; }
        return mid.back().second;
    }
    double frontOf(const float* p) const {
        // (up the neck its own middle: the trunk's measured one is pulled forward by the chin above it)
        const double zc = midAt(p[1]) + (neckZ - midAt(p[1])) * ss(neck - 50, neck, p[1]);
        const double dx = p[0] * 0.55, dz = p[2] - zc, l = std::hypot(dx, dz);   // (the trunk is wider than deep)
        return l > 1e-6 ? dz / l : 0;
    }
    // how far round its bone a point is from the body's outside (0 = straight out to the side, pi = toward the middle),
    // and from the front: for seams and stripes down a limb
    double sideAngle(int bone, const float* p) const {
        if (bone < 0 || bone >= (int)seg.size()) return 0;
        const auto& s = seg[bone];
        const double t = std::clamp(tAlong(bone, p), 0.0, 1.0);
        const double q[3] = {p[0] - (s[0] + (s[3] - s[0]) * t), 0, p[2] - (s[2] + (s[5] - s[2]) * t)};
        const double out = s[0] + s[3] >= 0 ? 1 : -1;
        return std::atan2(std::fabs(q[2]), q[0] * out);
    }
    double limbFront(int bone, const float* p) const {   // (-1 behind .. 1 in front of the limb's middle line)
        if (bone < 0 || bone >= (int)seg.size()) return 0;
        const auto& s = seg[bone];
        const double t = std::clamp(tAlong(bone, p), 0.0, 1.0);
        const double qx = p[0] - (s[0] + (s[3] - s[0]) * t), qz = p[2] - (s[2] + (s[5] - s[2]) * t), l = std::hypot(qx, qz);
        return l > 1e-6 ? qz / l : 0;
    }
};

// a smooth noise in 3D (0..1)
double hash3(int i, int j, int k, unsigned seed) {
    unsigned x = (unsigned)(i * 73856093) ^ (unsigned)(j * 19349663) ^ (unsigned)(k * 83492791) ^ (seed * 2654435761u);
    x ^= x >> 13; x *= 0x5bd1e995; x ^= x >> 15;
    return (x & 0xffff) / 65535.0;
}
double noise3(double x, double y, double z, unsigned seed) {
    int i = (int)std::floor(x), j = (int)std::floor(y), k = (int)std::floor(z);
    double fx = x - i, fy = y - j, fz = z - k;
    fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); fz = fz * fz * (3 - 2 * fz);
    auto L = [](double a, double b, double t) { return a + (b - a) * t; };
    return L(L(L(hash3(i, j, k, seed), hash3(i + 1, j, k, seed), fx), L(hash3(i, j + 1, k, seed), hash3(i + 1, j + 1, k, seed), fx), fy),
             L(L(hash3(i, j, k + 1, seed), hash3(i + 1, j, k + 1, seed), fx), L(hash3(i, j + 1, k + 1, seed), hash3(i + 1, j + 1, k + 1, seed), fx), fy), fz);
}
RGB camo(RGB base, const float* p) {   // woodland blotches in four colours
    double a = noise3(p[0] / 70, p[1] / 70, p[2] / 70, 1) * 0.7 + noise3(p[0] / 30, p[1] / 30, p[2] / 30, 2) * 0.3, c = noise3(p[0] / 55, p[1] / 55, p[2] / 55, 3);
    if (a > 0.6) return {48, 40, 30};
    if (c > 0.64) return {30, 34, 26};
    if (a < 0.36) return shade(base, 1.25f);
    return base;
}
RGB plaid(RGB base, const float* p, const float* n) {   // a check: dark bands and thin light lines both ways
    // (across: x on the front and back, z on the sides; along: y)
    const double u = std::fabs(n[0]) > 0.7 ? p[2] : p[0], v = p[1];
    auto band = [](double q, double period, double w) { double f = std::fmod(std::fabs(q), period); return f < w ? 1.0 : 0.0; };
    double d = 0.5 * band(u + 400, 64, 24) + 0.5 * band(v + 400, 64, 24);
    RGB c = mix(base, shade(base, 0.45f), (float)d);
    double light = std::max(band(u + 431, 64, 3), band(v + 431, 64, 3));
    return mix(c, mix(base, RGB{235, 225, 205}, 0.55f), (float)(0.6 * light));
}

// what the top is like
struct TopKind { float puff, drop; bool sleeves, shortSleeves, collar, vneck, jacket; float sleeveEnd; };
TopKind topKind(const CharLook& L) {
    const std::string& t = L.top;
    const bool tucked = L.belt || !L.toolBelt.empty();
    if (t == "tank") return {1.2f, tucked ? 0.f : 40.f, false, false, false, false, false, 0};
    if (t == "longsleeve") return {1.5f, tucked ? 0.f : 40.f, true, false, false, false, false, 0.96f};
    if (t == "polo") return {1.8f, tucked ? 0.f : 35.f, false, true, true, true, false, 0.4f};
    if (t == "workshirt") return {2.5f, 0.f, true, false, true, true, false, 0.96f};
    if (t == "flannel") return {3.0f, tucked ? 0.f : 60.f, true, false, true, true, false, 0.96f};
    if (t == "openflannel") return {3.0f, 60.f, true, false, true, true, false, 0.96f};   // (never tucked: it hangs open over a tee)
    if (t == "hunting" || t == "camo") return {6.f, 90.f, true, false, true, false, true, 0.97f};
    if (t == "hivis") return {5.f, 80.f, true, false, true, false, true, 0.97f};
    if (t == "coveralls") return {4.f, 0.f, true, false, true, false, true, 0.97f};
    if (t == "shopcoat") return {4.5f, 50.f, true, false, true, false, true, 0.97f};
    return {1.5f, tucked ? 0.f : 40.f, false, true, false, false, false, 0.45f};   // tshirt
}
// the shirt and trousers meshes a look wears (made in Blender as loose layers over the body)
const char* topMesh(const CharLook& L) {
    const std::string& t = L.top;
    if (t == "tank") return "top_tank";
    if (t == "openflannel") return "top_open";
    if (t == "polo" || t == "workshirt" || t == "flannel") return "top_v";
    return "top_crew";
}
const char* collarMesh(const CharLook& L) {
    const std::string& t = L.top;
    if (t == "polo" || t == "workshirt" || t == "flannel" || t == "openflannel") return "collar_v";
    if (topKind(L).jacket) return "collar_crew";
    return nullptr;
}
// how much further out than the mesh thicker cloth stands (mm); kept small under an apron or a belt, which were made
// against the plain layers
double garmentPuff(const CharLook& L, bool top) {
    const std::string& t = L.top;
    double k;
    if (top) k = t == "hunting" || t == "camo" || t == "hivis" ? 2.5 : t == "coveralls" || t == "shopcoat" ? 1.5 : t == "flannel" || t == "workshirt" ? 1.0 : t == "polo" ? 0.5 : 0;
    else k = t == "coveralls" ? 1.0 : L.pants == "cargo" || L.pants == "work" || L.pants == "camo" ? 0.8 : L.pants == "jeans" ? 0.3 : 0;
    if (!L.apron.empty() || !L.toolBelt.empty() || L.belt) k = std::min(k, top ? 0.8 : 0.3);
    return k;
}

enum Cover { SKIN, TOP, PANTS, SOCK, SHOE };
Cover coverAt(const Ctx& C, const Sample& s, double& t) {
    const CharLook& L = C.L;
    const BP bp = s.bone >= 0 && s.bone < (int)C.part.size() ? C.part[s.bone] : OTHER;
    t = C.tAlong(s.bone, s.p);
    const TopKind K = topKind(L);
    const bool coverall = L.top == "coveralls";
    const float y = s.p[1];
    // under a shop coat's skirt the legs are painted as the coat (where its own mesh hangs over them: a leg standing out
    // through it at the hips shows the coat, not trousers); only the opening at the front shows the trousers
    const bool underCoat = L.top == "shopcoat" && y > C.knee + 80 && y < C.waist - K.drop && !(std::fabs(s.p[0]) < 70 && C.frontOf(s.p) > 0.5);
    switch (bp) {
    case FOOT: return SHOE;
    case SHIN:
        if (L.pants == "shorts" && !coverall) return t > 0.86 ? (L.feet == "shoes" ? SOCK : SHOE) : SKIN;
        return PANTS;   // (long trousers reach the shoes; boots and wellies go over them)
    case THIGH:
        // (the thighs' own corners reach up the hips at the sides: above the top's hem they're the top, as on the trunk;
        // they were all trousers, and every top's hem went ragged at the hips)
        if (underCoat || (!coverall && y >= C.waist - K.drop)) return TOP;
        if (L.pants == "shorts" && !coverall && t > 0.5) return SKIN;
        return PANTS;
    case HAND: return SKIN;
    case UPPER:
        if (!K.sleeves && !K.shortSleeves) return SKIN;
        if (K.shortSleeves) return t < K.sleeveEnd ? TOP : SKIN;
        return TOP;
    case FORE: return K.sleeves && t < K.sleeveEnd ? TOP : SKIN;
    default: break;
    }
    // the trunk and the neck
    if (y < C.waist - K.drop && !coverall) return underCoat ? TOP : PANTS;
    // the neckline, higher behind than in front
    // (a distance round the neck's base, not a height: a level cut across the sloping shoulders wandered with every
    // facet of the low-poly body)
    const double front = std::pow(std::clamp((C.frontOf(s.p) + 1) / 2, 0.0, 1.0), 2.0);   // (0 behind, 1/4 at the sides, 1 in front)
    {
        const double baseY = C.neck - 6, dy = y - baseY, h = std::hypot(s.p[0], s.p[2] - C.neckZ);
        const double w = ss(-0.45, 0.15, C.frontOf(s.p));   // (the neck's own outline behind; a round one in front, for a smooth scoop)
        const double d = dy >= 0 ? h : std::hypot(h, dy), rn = C.neckRadius(s.p) * (1 - w) + C.neckR * w;
        double R = K.collar ? rn + 3 + 10 * front : rn + 5 + 24 * front;
        if (L.top == "tank") R = rn + 14 + 44 * front;
        // a tank top's straps over the shoulders, between the neckline and the arm holes
        const bool strap = L.top == "tank" && std::fabs(s.p[0]) > C.shoulderX * 0.36 && std::fabs(s.p[0]) < C.shoulderX * 0.58;
        if (d < R && !strap) return SKIN;
    }
    if (K.vneck && s.p[2] > 0 && front > 0.3) {   // the open collar: a V down the front
        const double vb = L.top == "polo" ? C.neck - 45 : C.neck - 75;
        if (y > vb && std::fabs(s.p[0]) < (y - vb) * 0.42) return SKIN;
    }
    if (L.top == "tank" && y > C.shoulderY - 140 &&   // the arm holes: from the straps round to the side, not into the chest
        std::fabs(s.p[0]) > C.shoulderX * (0.58 + 0.36 * ss(C.shoulderY - 40, C.shoulderY - 140, y))) return SKIN;
    return TOP;
}

RGB topDetail(const Ctx& C, const Sample& s, double t, RGB c) {
    const CharLook& L = C.L;
    const std::string& k = L.top;
    const BP bp = s.bone >= 0 && s.bone < (int)C.part.size() ? C.part[s.bone] : OTHER;
    const bool trunk = bp == PELVIS || bp == CHEST || bp == NECK, arm = bp == UPPER || bp == FORE;
    const float x = s.p[0], y = s.p[1], ax = std::fabs(x);
    const bool front = C.frontOf(s.p) > 0.3;
    if (k == "camo") c = camo(c, s.p);
    if (k == "flannel") c = plaid(c, s.p, s.n);
    const RGB base = c;
    // pockets on the chest: a rectangle with a flap and a stitched edge
    auto pocket = [&](double cx, double y0, double y1, double w, bool flap) {
        const double dx = std::fabs(x - cx), inside = std::min(w - dx, std::min(y - y0, y1 - y));
        if (!front || !trunk || inside < 0) return;
        if (flap && y > y1 - 24) c = shade(base, 0.82f);
        if (inside < 2.2) c = shade(base, 0.7f);
        if (flap && std::fabs(y - (y1 - 24)) < 1.4) c = shade(base, 0.6f);
    };
    const double py1 = C.shoulderY - 95, py0 = C.shoulderY - 195;
    const double pcx = C.open ? 66 : 55;   // (an open shirt's pockets clear of its opening)
    if (k == "workshirt" || k == "flannel") { pocket(pcx, py0, py1, 32, true); pocket(-pcx, py0, py1, 32, true); }
    if (k == "coveralls" || k == "shopcoat") pocket(60, py0, py1, 34, k == "coveralls");
    if (k == "hunting") { pocket(58, py0 + 10, py1, 34, true); pocket(-58, py0 + 10, py1, 34, true); }
    // buttons down a placket, or a zip
    if (trunk && front) {
        const bool zip = k == "hunting" || k == "hivis" || k == "camo" || k == "coveralls";
        const bool buttons = k == "workshirt" || k == "flannel" || k == "polo" || k == "shopcoat";
        if (zip && ax < 2.6) c = shade(base, 0.62f);
        if (buttons) {
            const double bottom = k == "polo" ? C.neck - 140 : C.waist - topKind(L).drop;
            if (ax < 9 && y > bottom) c = shade(base, 0.93f);
            if (ax < 1.1 && y > bottom) c = shade(base, 0.75f);
            const double step = k == "shopcoat" ? 110 : k == "polo" ? 38 : 80;
            for (double by = C.neck - (k == "polo" ? 55 : 85); by > bottom + 10; by -= step)
                if (std::hypot(x, y - by) < 4.2) c = k == "shopcoat" ? RGB{40, 40, 44} : mix(base, RGB{235, 230, 220}, 0.6f);
        }
    }
    if (k == "hivis") {   // reflective bands round the body and the arms, braces over the shoulders
        const RGB refl{208, 210, 212};
        if (trunk && ((y > C.waist + 45 && y < C.waist + 90) || (y > C.waist + 165 && y < C.waist + 210))) c = refl;
        if (trunk && y > C.waist + 210 && std::fabs(ax - 62) < 13) c = refl;
        if (bp == UPPER && t > 0.6 && t < 0.72) c = refl;
        if (bp == FORE && t > 0.4 && t < 0.52) c = refl;
    }
    if (arm && bp == FORE && t > 0.86) {   // the cuff
        if (k == "hunting") c = {58, 44, 34};
        else if (topKind(L).jacket || k == "workshirt" || k == "flannel") c = shade(base, 0.85f);
    }
    if (k == "hunting" && bp == PELVIS && front && ax > 40 && ax < 115 && y > C.waist - 70 && y < C.waist + 10) c = shade(base, 0.8f);   // hand-warmer pockets
    return c;
}

RGB pantsDetail(const Ctx& C, const Sample& s, double t, RGB c) {
    const CharLook& L = C.L;
    if (L.top == "coveralls") {
        const BP bp = C.part[s.bone];
        if (bp == SHIN && t < 0.22 && C.limbFront(s.bone, s.p) > 0.4) c = shade(c, 0.85f);   // knee pads
        return c;
    }
    const BP bp = s.bone >= 0 ? C.part[s.bone] : OTHER;
    const std::string& k = L.pants;
    const RGB base = k == "camo" ? camo(c, s.p) : c;
    c = base;
    if (k == "cargo" && bp == THIGH && t > 0.38 && t < 0.64 && C.sideAngle(s.bone, s.p) < 0.95) {
        c = shade(base, 0.85f);
        if (t < 0.43) c = shade(base, 0.72f);   // (its flap)
    }
    if (k == "work" && C.limbFront(s.bone, s.p) > 0.45 && ((bp == SHIN && t < 0.14) || (bp == THIGH && t > 0.86))) c = shade(base, 0.8f);   // knee patches
    if (k == "jeans") {
        if ((bp == THIGH || bp == SHIN) && std::fabs(C.sideAngle(s.bone, s.p)) < 0.06) c = mix(base, RGB{200, 150, 80}, 0.3f);   // the side seams
        if (bp == PELVIS && C.frontOf(s.p) < -0.5) {   // back pockets
            const double ax = std::fabs(s.p[0]), y = s.p[1];
            const double in = std::min({ax - 25, 95 - ax, y - (C.hip - 30), (C.waist - 25) - y});
            if (in > 0 && in < 2) c = mix(base, RGB{200, 150, 80}, 0.5f);
        }
    }
    if (L.pants == "shorts" && bp == THIGH && std::fabs(t - 0.48) < 0.012) c = shade(base, 0.82f);   // the hem
    if (s.p[1] > C.waist - 4 && (bp == PELVIS || bp == CHEST)) c = shade(base, 0.86f);   // the waistband
    return c;
}

struct Ink { RGB c; float puff = 0; };
Ink bodyInk(const Ctx& C, const Sample& s) {
    double t = 0;
    const Cover cv = coverAt(C, s, t);
    switch (cv) {
    case SKIN: return {C.skin, 0};
    // (0.10.23: shirts and trousers are their own layers over the body: under them it's skin, drawn in a little so a
    // low-poly body's facets can't poke through the cloth)
    case TOP: return {C.skin, -2.f};
    case PANTS: return {C.skin, -2.f};
    case SOCK: return {RGB{214, 210, 202}, 0.8f};
    case SHOE: return {C.shoe, 2.5f};
    }
    return {C.skin, 0};
}

void runRows(int rows, const std::function<void(int, int)>& job) {
    int nt = std::clamp((int)std::thread::hardware_concurrency(), 1, 8);
    if (rows < 64) nt = 1;
    std::vector<std::thread> th;
    for (int i = 0; i < nt; i++) th.emplace_back(job, rows * i / nt, rows * (i + 1) / nt);
    for (auto& t : th) t.join();
}
}  // namespace

Picture paintBody(const CharLook& L, const charmesh::Mesh& body, int size) {
    const PosMap& pm = posMap(body, size);
    Ctx C(L, body);
    Picture pic; pic.w = pic.h = size; pic.rgba.assign((size_t)size * size * 4, 255);
    // each texel painted from four points spread over it (its corner and the half-way points to its neighbours on the
    // same piece of the map): edges between colours (necklines, pockets, stripes) come out smooth, not stepped
    auto near = [&](int x, int y, const Sample& a) -> const Sample* {
        if (x >= size || y >= size) return nullptr;
        const Sample& b = pm.s[(size_t)y * size + x];
        if (!b.set) return nullptr;
        const float d0 = b.p[0] - a.p[0], d1 = b.p[1] - a.p[1], d2 = b.p[2] - a.p[2];
        return d0 * d0 + d1 * d1 + d2 * d2 < 14.f * 14.f ? &b : nullptr;   // (further: another island of the map)
    };
    if (const char* dbg = std::getenv("GUNSMITH_PAINTDBG")) {   // (debugging) the texels nearest a point
        float q[3] = {0, 0, 0};
        std::sscanf(dbg, "%f,%f,%f", &q[0], &q[1], &q[2]);
        std::vector<std::pair<float, size_t>> best;
        for (size_t i = 0; i < pm.s.size(); i++) if (pm.s[i].set) { float d = 0; for (int e = 0; e < 3; e++) d += (pm.s[i].p[e] - q[e]) * (pm.s[i].p[e] - q[e]); best.push_back({d, i}); }
        std::partial_sort(best.begin(), best.begin() + std::min<size_t>(5, best.size()), best.end());
        for (size_t k = 0; k < std::min<size_t>(5, best.size()); k++) {
            const Sample& s = pm.s[best[k].second];
            double t; Cover cv = coverAt(C, s, t);
            std::printf("paintdbg p %.0f %.0f %.0f n %.2f %.2f %.2f bone %d cover %d front %.2f neckZ %.0f neckR %.0f neck %.0f\n", s.p[0], s.p[1], s.p[2], s.n[0], s.n[1], s.n[2], s.bone, (int)cv, C.frontOf(s.p), C.neckZ, C.neckR, C.neck);
        }
    }
    runRows(size, [&](int y0, int y1) {
        for (int y = y0; y < y1; y++)
            for (int x = 0; x < size; x++) {
                const Sample& s = pm.s[(size_t)y * size + x];
                RGB c = C.skin;
                if (s.set) {
                    const Sample *b = near(x + 1, y, s), *cc = near(x, y + 1, s), *d = b && cc ? near(x + 1, y + 1, s) : nullptr;
                    float r = 0, g = 0, bl = 0;
                    for (int k = 0; k < 4; k++) {
                        const float i = (k & 1) ? 0.5f : 0.f, j = (k & 2) ? 0.5f : 0.f;
                        Sample q = s;
                        for (int e = 0; e < 3; e++) {
                            float v = s.p[e], nv = s.n[e];
                            if (b) { v += (b->p[e] - s.p[e]) * i; nv += (b->n[e] - s.n[e]) * i; }
                            if (cc) { v += (cc->p[e] - s.p[e]) * j; nv += (cc->n[e] - s.n[e]) * j; }
                            if (d) { v += (d->p[e] - b->p[e] - cc->p[e] + s.p[e]) * i * j; nv += (d->n[e] - b->n[e] - cc->n[e] + s.n[e]) * i * j; }
                            q.p[e] = v; q.n[e] = nv;
                        }
                        const float nl = std::sqrt(q.n[0] * q.n[0] + q.n[1] * q.n[1] + q.n[2] * q.n[2]);
                        if (nl > 1e-6f) for (float& v : q.n) v /= nl;
                        const RGB k1 = bodyInk(C, q).c;
                        r += k1.r; g += k1.g; bl += k1.b;
                    }
                    c = {r / 4, g / 4, bl / 4};
                }
                unsigned char* o = &pic.rgba[((size_t)y * size + x) * 4];
                o[0] = (unsigned char)std::clamp(c.r, 0.f, 255.f); o[1] = (unsigned char)std::clamp(c.g, 0.f, 255.f); o[2] = (unsigned char)std::clamp(c.b, 0.f, 255.f);
            }
    });
    return pic;
}

std::vector<float> puffBody(const CharLook& L, const charmesh::Mesh& body) {
    Ctx C(L, body);
    std::vector<float> out(body.corners(), 0.f);
    for (int v = 0; v < body.corners(); v++) {
        Sample s;
        for (int i = 0; i < 3; i++) { s.p[i] = body.pos[(size_t)v * 3 + i]; s.n[i] = body.nrm[(size_t)v * 3 + i]; }
        int best = -1, bw = -1;
        for (int j = 0; j < 4; j++) if (body.wt[(size_t)v * 4 + j] > bw) { bw = body.wt[(size_t)v * 4 + j]; best = body.bone[(size_t)v * 4 + j]; }
        s.bone = (short)best; s.set = true;
        out[v] = bodyInk(C, s).puff;
        // inside the shoes, boots and rubber boots the leg is drawn in a little (the trousers tucked in), so the low-poly
        // leg can't poke through their sides (it did, in patches, wherever its flat faces stood further out than the boot's)
        const double top = L.feet == "wellies" ? C.knee - 80 : L.feet == "boots" ? C.ankle + 125 : C.ankle + 28;
        if (s.p[1] < top - 15) out[v] = -3.f;
    }
    if (std::getenv("GUNSMITH_NOPUFF")) std::fill(out.begin(), out.end(), 0.f);
    return out;
}

std::string pieceMesh(const std::string& piece) {
    const size_t h = piece.find('#');
    return h == std::string::npos ? piece : piece.substr(0, h);
}

Picture paintPiece(const CharLook& L, const std::string& pieceName, const charmesh::Mesh& piece, const charmesh::Mesh& body, int size) {
    const PosMap& pm = posMap(piece, size);
    const std::string& nm = piece.name;
    auto has = [&](const char* k) { return nm.find(k) != std::string::npos; };
    const RGB hair = hex(L.hairColor), top = hex(L.topColor), shoe = hex(L.shoes), apron = hex(L.apronColor), tb = hex(L.toolBeltColor), belt = hex(L.beltColor);
    const RGB metal{104, 104, 100}, sole{34, 31, 29}, wood{168, 122, 74}, steel{128, 132, 138}, tape{224, 176, 32}, rubber{30, 30, 32};
    const bool under = pieceName.find("#under") != std::string::npos;
    const bool shirt = has("_top_"), trousers = has("_trousers");
    // (shirts and trousers: their details worked out on the body, measured from the body itself; an open shirt painted as
    // the flannel it is)
    CharLook L2 = L;
    if (L.top == "openflannel") L2.top = "flannel";
    Ctx C(L2, piece, &body);
    C.open = L.top == "openflannel";
    const RGB tee = hex(L.underColor);
    Picture pic; pic.w = pic.h = size; pic.rgba.assign((size_t)size * size * 4, 255);
    runRows(size, [&](int y0, int y1) {
        for (int y = y0; y < y1; y++)
            for (int x = 0; x < size; x++) {
                const Sample& s = pm.s[(size_t)y * size + x];
                const int part = s.part;
                RGB c{128, 128, 128};
                if (under) {
                    c = tee;
                } else if (shirt) {
                    c = topDetail(C, s, C.tAlong(s.bone, s.p), C.top);
                } else if (trousers) {
                    c = pantsDetail(C, s, C.tAlong(s.bone, s.p), C.pants);
                } else if (has("hair")) {   // a little variation, streaked along the hair's fall
                    double v = noise3(s.p[0] / 4, s.p[1] / 40, s.p[2] / 4, 7) * 0.6 + noise3(s.p[0] / 12, s.p[1] / 90, s.p[2] / 12, 8) * 0.4;
                    c = shade(hair, (float)(0.8 + 0.35 * v));
                } else if (has("collar")) {
                    c = L.top == "hunting" ? RGB{58, 44, 34} : L.top == "flannel" || L.top == "openflannel" ? plaid(top, s.p, s.n) : L.top == "camo" ? camo(top, s.p) : top;
                    if (part == 1) c = shade(c, 0.8f);
                } else if (has("shoes") || has("boots") || has("wellies")) {
                    c = part == 1 ? (has("wellies") ? shade(shoe, 0.6f) : sole) : part == 2 ? shade(shoe, 0.55f) : part == 3 ? metal : shoe;
                } else if (has("apron")) {
                    RGB cl = apron;
                    c = part == 1 ? shade(cl, 0.7f) : part == 2 ? shade(cl, 0.86f) : part == 3 ? metal : cl;
                    if (has("leather") && part == 0) c = shade(cl, (float)(0.9 + 0.2 * noise3(s.p[0] / 25, s.p[1] / 25, s.p[2] / 25, 9)));
                } else if (has("toolbelt")) {
                    c = part == 0 ? tb : part == 1 ? shade(tb, 1.12f) : part == 2 ? metal : part == 3 ? wood : part == 4 ? steel : part == 5 ? tape : part == 6 ? rubber : tb;
                } else if (has("belt")) {
                    c = part == 1 ? metal : belt;
                } else if (has("coat")) {
                    c = part == 2 ? shade(top, 0.9f) : top;
                }
                unsigned char* o = &pic.rgba[((size_t)y * size + x) * 4];
                o[0] = (unsigned char)std::clamp(c.r, 0.f, 255.f); o[1] = (unsigned char)std::clamp(c.g, 0.f, 255.f); o[2] = (unsigned char)std::clamp(c.b, 0.f, 255.f);
            }
    });
    return pic;
}

charmesh::Mesh dressPiece(const CharLook& L, const std::string& pieceName, const charmesh::Mesh& m, const charmesh::Mesh& body) {
    const std::string base = pieceMesh(pieceName);
    const bool shirt = base.rfind("top_", 0) == 0, trousers = base == "trousers", collar = base.rfind("collar_", 0) == 0;
    if (!shirt && !trousers && !collar) return m;
    const bool under = pieceName.find("#under") != std::string::npos;
    Ctx C(L, m, &body);
    const charmesh::Skeleton* sk = charmesh::skeleton(L.body == "female" ? "female" : "male");
    // a cut across a limb: the plane through its bone at t, square to it, away from the body; only on that limb (the
    // limb's weight in it fades the cut out toward the trunk, so it changes smoothly)
    auto across = [&](const char* bone, double t, std::initializer_list<const char*> limb) -> std::function<double(int)> {
        const charmesh::BoneAt* b = sk ? charmesh::boneAt(*sk, bone) : nullptr;
        if (!b) return [](int) { return -1.0; };
        double d[3] = {b->b[0] - b->a[0], b->b[1] - b->a[1], b->b[2] - b->a[2]};
        const double l = std::sqrt(d[0] * d[0] + d[1] * d[1] + d[2] * d[2]);
        for (double& v : d) v /= std::max(l, 1e-6);
        const double o[3] = {b->a[0] + (b->b[0] - b->a[0]) * t, b->a[1] + (b->b[1] - b->a[1]) * t, b->a[2] + (b->b[2] - b->a[2]) * t};
        std::vector<const char*> names(limb);
        return [&m, d0 = d[0], d1 = d[1], d2 = d[2], o0 = o[0], o1 = o[1], o2 = o[2], names](int v) {
            const float* p = &m.pos[(size_t)v * 3];
            double w = 0;
            for (int i = 0; i < 4; i++) {
                const int bn = m.bone[(size_t)v * 4 + i];
                if (bn < (int)m.bones.size()) for (const char* nm : names) if (m.bones[bn] == nm) w += m.wt[(size_t)v * 4 + i] / 255.0;
            }
            return std::min((p[0] - o0) * d0 + (p[1] - o1) * d1 + (p[2] - o2) * d2, 200 * (w - 0.5));
        };
    };
    std::vector<std::function<double(int)>> cuts;
    if (shirt) {
        const TopKind K = topKind(L);
        if (L.top != "coveralls") {   // the hem (the arms hanging past it are left alone)
            const double hemY = C.waist - (under ? 50.0 : K.drop);
            cuts.push_back([&m, hemY](int v) {
                const double arm = charmesh::weightOf(m, v, {"Upper arm (left)", "Forearm (left)", "Hand (left)", "Upper arm (right)", "Forearm (right)", "Hand (right)"});
                return std::min(hemY - m.pos[(size_t)v * 3 + 1], 200 * (0.5 - arm));
            });
        }
        if (under || K.shortSleeves) {
            const double t = under ? 0.42 : K.sleeveEnd;
            cuts.push_back(across("Upper arm (right)", t, {"Upper arm (right)", "Forearm (right)", "Hand (right)"}));
            cuts.push_back(across("Upper arm (left)", t, {"Upper arm (left)", "Forearm (left)", "Hand (left)"}));
        }
    }
    if (trousers && L.pants == "shorts" && L.top != "coveralls") {
        cuts.push_back(across("Thigh (right)", 0.5, {"Thigh (right)", "Shin (right)", "Foot (right)"}));
        cuts.push_back(across("Thigh (left)", 0.5, {"Thigh (left)", "Shin (left)", "Foot (left)"}));
    }
    charmesh::Mesh out = cuts.empty() ? m : charmesh::clip(m, [&](int v) {
        double f = -1e9;
        for (auto& c : cuts) f = std::max(f, c(v));
        return f;
    });
    const double k = under ? 0.0 : garmentPuff(L, !trousers);
    if (k > 0) charmesh::puff(out, [k](int) { return k; });
    return out;
}

std::vector<std::string> piecesOf(const CharLook& L) {
    std::vector<std::string> out;
    if (L.hair == "short" || L.hair == "long" || L.hair == "ponytail" || L.hair == "bun") out.push_back("hair_" + L.hair);
    // the shirt and trousers (an open shirt over a tee), and a collar on a shirt or jacket
    if (L.top == "openflannel") out.push_back("top_crew#under");
    out.push_back(topMesh(L));
    if (const char* c = collarMesh(L)) out.push_back(c);
    out.push_back("trousers");
    if (L.top == "shopcoat") out.push_back("coat");
    out.push_back(L.feet == "boots" ? "boots" : L.feet == "wellies" ? "wellies" : "shoes");
    if (L.belt && topKind(L).drop == 0 && L.top != "coveralls") out.push_back("belt");
    if (L.apron == "shop" || L.apron == "leather" || L.apron == "half") out.push_back("apron_" + L.apron);
    if (L.toolBelt == "leather" || L.toolBelt == "utility") out.push_back("toolbelt_" + L.toolBelt);
    return out;
}

std::string paintKey(const CharLook& L) {
    std::string k = L.body + "|" + L.skin + "|" + L.hair + L.hairColor + "|" + L.top + L.topColor + "|" + L.pants + L.pantsColor + "|" + L.feet + L.shoes + "|" +
                    (L.belt ? "b" : "-") + L.beltColor + "|" + L.apron + L.apronColor + "|" + L.toolBelt + L.toolBeltColor +
                    (L.top == "openflannel" ? "|" + L.underColor : "");
    return k;
}

const std::vector<Choice>& tops() {
    static const std::vector<Choice> v = {{"tshirt", "T-shirt"}, {"longsleeve", "Long sleeves"}, {"tank", "Tank top"}, {"polo", "Polo shirt"},
                                          {"workshirt", "Work shirt"}, {"flannel", "Flannel shirt"}, {"openflannel", "Open flannel over a tee"}, {"shopcoat", "Shop coat"}, {"coveralls", "Coveralls"},
                                          {"hivis", "Hi-vis jacket"}, {"hunting", "Hunting jacket"}, {"camo", "Camo jacket"}};
    return v;
}
const std::vector<Choice>& pants() {
    static const std::vector<Choice> v = {{"long", "Trousers"}, {"jeans", "Jeans"}, {"work", "Work trousers"}, {"cargo", "Cargo trousers"}, {"camo", "Camo trousers"},
                                          {"shorts", "Shorts"}};
    return v;
}
const std::vector<Choice>& feet() {
    static const std::vector<Choice> v = {{"shoes", "Shoes"}, {"boots", "Work boots"}, {"wellies", "Rubber boots"}};
    return v;
}
const std::vector<Choice>& aprons() {
    static const std::vector<Choice> v = {{"", "None"}, {"shop", "Shop apron"}, {"leather", "Leather apron"}, {"half", "Waist apron"}};
    return v;
}
const std::vector<Choice>& toolBelts() {
    static const std::vector<Choice> v = {{"", "None"}, {"leather", "Leather tool belt"}, {"utility", "Utility belt"}};
    return v;
}
const std::vector<Choice>& hairs() {
    static const std::vector<Choice> v = {{"none", "None"}, {"buzz", "Buzz cut"}, {"short", "Short"}, {"long", "Long"}, {"ponytail", "Ponytail"}, {"bun", "Bun"}};
    return v;
}
const std::vector<Choice>& hats() {
    static const std::vector<Choice> v = {{"", "None"}, {"cap", "Cap"}, {"bump", "Bump cap"}, {"beanie", "Beanie"}};
    return v;
}
std::string usualColor(const std::string& what, const std::string& kind) {
    if (what == "top") {
        if (kind == "hivis") return "#e3e83a";
        if (kind == "hunting") return "#e8641c";
        if (kind == "camo") return "#56603e";
        if (kind == "coveralls") return "#3a4a66";
        if (kind == "shopcoat") return "#8e969c";
        if (kind == "workshirt") return "#5d7088";
        if (kind == "flannel" || kind == "openflannel") return "#8a2e2a";
        if (kind == "polo") return "#2f4a3a";
    }
    if (what == "pants") {
        if (kind == "jeans") return "#3b4f6e";
        if (kind == "work") return "#4a4034";
        if (kind == "camo") return "#56603e";
        if (kind == "cargo") return "#5f5a46";
    }
    if (what == "apron") {
        if (kind == "leather") return "#6e4a2c";
        if (kind == "half") return "#a58f6a";
        return "#6b5a44";
    }
    if (what == "toolbelt") return kind == "utility" ? "#2a2a2c" : "#6e4a2c";
    return "";
}

}  // namespace charpaint
