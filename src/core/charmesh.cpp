// Gunsmith3D - the characters' low-poly models and their skinning (see charmesh.hpp).
#include "charmesh.hpp"
#include <cmath>
#include <map>
#include <mutex>
#include <algorithm>

namespace {
#include "charmodels.inc"
}

namespace charmesh {
namespace {
constexpr double PI_ = 3.14159265358979323846;
struct V3 { double x = 0, y = 0, z = 0; };
V3 v3(const double* a) { return {a[0], a[1], a[2]}; }
V3 v3(const float* a) { return {a[0], a[1], a[2]}; }
V3 sub(V3 a, V3 b) { return {a.x - b.x, a.y - b.y, a.z - b.z}; }
V3 add(V3 a, V3 b) { return {a.x + b.x, a.y + b.y, a.z + b.z}; }
V3 scl(V3 a, double s) { return {a.x * s, a.y * s, a.z * s}; }
double dot(V3 a, V3 b) { return a.x * b.x + a.y * b.y + a.z * b.z; }
V3 cross(V3 a, V3 b) { return {a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x}; }
double len(V3 a) { return std::sqrt(dot(a, a)); }
V3 unit(V3 a) { double l = len(a); return l > 1e-12 ? scl(a, 1 / l) : V3{0, 1, 0}; }
V3 rot(V3 v, V3 k, double c, double s) { return add(add(scl(v, c), scl(cross(k, v), s)), scl(k, dot(k, v) * (1 - c))); }

std::once_flag gOnce;
std::map<std::string, Mesh> gMeshes;
std::map<std::string, Skeleton> gSkels;
void load() {
    std::call_once(gOnce, [] {
        using namespace charmodels;
        for (int i = 0; i < MESH_COUNT; i++) {
            const MeshData& d = MESHES[i];
            Mesh m;
            m.name = d.name;
            m.pos.resize((size_t)d.nv * 3); m.nrm.resize((size_t)d.nv * 3); m.uv.resize((size_t)d.nv * 2);
            for (int k = 0; k < d.nv * 3; k++) { m.pos[k] = d.pos[k] / d.scale; m.nrm[k] = d.nrm[k] / 127.f; }
            for (int k = 0; k < d.nv * 2; k++) m.uv[k] = d.uv[k] / 32768.f;
            m.bone.assign(d.bone, d.bone + d.nv * 4); m.wt.assign(d.wt, d.wt + d.nv * 4);
            m.part.assign(d.part, d.part + d.nv);
            m.idx.assign(d.idx, d.idx + d.ni);
            for (int b = 0; b < d.nb; b++) m.bones.push_back(d.bones[b]);
            for (int v = 0; v < d.nv; v++) {   // (normals as unit lengths again)
                float* n = &m.nrm[(size_t)v * 3];
                float l = std::sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]);
                if (l > 1e-6f) { n[0] /= l; n[1] /= l; n[2] /= l; }
            }
            gMeshes[m.name] = std::move(m);
        }
        for (const auto& s : SKELETONS) {
            Skeleton k;
            k.body = s.body; k.headHw = s.headHw; k.headHd = s.headHd; k.headLen = s.headLen;
            for (int b = 0; b < s.nb; b++) {
                BoneAt a; a.name = s.bones[b].name;
                for (int j = 0; j < 3; j++) { a.a[j] = s.bones[b].a[j]; a.b[j] = s.bones[b].b[j]; a.up[j] = s.bones[b].up[j]; }
                k.bones.push_back(a);
            }
            gSkels[k.body] = k;
        }
    });
}
Xf fromCols(V3 o, V3 x, V3 y, V3 z) {
    Xf f;
    f.r[0] = x.x; f.r[1] = y.x; f.r[2] = z.x;
    f.r[3] = x.y; f.r[4] = y.y; f.r[5] = z.y;
    f.r[6] = x.z; f.r[7] = y.z; f.r[8] = z.z;
    f.t[0] = o.x; f.t[1] = o.y; f.t[2] = o.z;
    return f;
}
// from a bone's bind frame (columns x, y, z at a), scaled along it and across, into frame `to`
Xf boneXf(const Xf& to, V3 a, V3 x, V3 y, V3 z, double sx, double sy, double sz) {
    // local = (x.(p-a) sx, y.(p-a) sy, z.(p-a) sz): rows of the inverse frame, scaled
    Xf L;
    L.r[0] = x.x * sx; L.r[1] = x.y * sx; L.r[2] = x.z * sx;
    L.r[3] = y.x * sy; L.r[4] = y.y * sy; L.r[5] = y.z * sy;
    L.r[6] = z.x * sz; L.r[7] = z.y * sz; L.r[8] = z.z * sz;
    for (int i = 0; i < 3; i++) L.t[i] = -(L.r[i * 3] * a.x + L.r[i * 3 + 1] * a.y + L.r[i * 3 + 2] * a.z);
    return mul(to, L);
}
int boneIndex(const NpcDef& n, const std::string& nm) {
    for (int i = 0; i < (int)n.bones.size(); i++) if (n.bones[i].name == nm) return i;
    return -1;
}
// the bind frames of a body's bones: each the standing character's bone frame, turned the least way onto the
// direction Blender had the bone (so a bone's twist is the game's); and the standing character's thickness there
struct BindBone { V3 a, x, y, z; double len = 1, rx = 1, rz = 1; };
std::map<std::string, std::map<std::string, BindBone>> gBind;
std::mutex gBindLock;
const std::map<std::string, BindBone>& bindOf(const std::string& body) {
    std::lock_guard<std::mutex> lk(gBindLock);
    auto it = gBind.find(body);
    if (it != gBind.end()) return it->second;
    std::map<std::string, BindBone> out;
    const Skeleton* sk = skeleton(body);
    CharLook L; L.on = true; L.body = body;
    NpcDef d = characterFromLook(L, nullptr);
    auto P = npcPose(d);
    for (const auto& ba : sk->bones) {
        int i = boneIndex(d, ba.name);
        BindBone bb;
        bb.a = v3(ba.a);
        V3 ym = sub(v3(ba.b), bb.a);
        bb.len = std::max(1e-3, len(ym));
        ym = unit(ym);
        V3 xr{1, 0, 0}, yr{0, 1, 0}, zr{0, 0, 1};
        if (i >= 0) {
            xr = v3(P[i].x); yr = v3(P[i].y); zr = v3(P[i].z);
            const NpcBone& b = d.bones[i];
            double r = (b.r0 + b.r1) / 2;
            bb.rx = std::max(1e-3, r * b.width); bb.rz = std::max(1e-3, r * b.depth);
        }
        V3 k = cross(yr, ym);
        double s = len(k), c = dot(yr, ym);
        if (s > 1e-9) { k = scl(k, 1 / s); xr = rot(xr, k, c, s); zr = rot(zr, k, c, s); }
        else if (c < 0) { xr = scl(xr, -1); zr = scl(zr, -1); }   // (straight back: half a turn about z... about x is as good)
        bb.x = unit(xr); bb.y = ym; bb.z = unit(cross(bb.x, bb.y));
        out[ba.name] = bb;
    }
    return gBind[body] = out;
}
}  // namespace

const Mesh* mesh(const std::string& name) {
    load();
    auto it = gMeshes.find(name);
    return it == gMeshes.end() ? nullptr : &it->second;
}
std::vector<std::string> meshNames() {
    load();
    std::vector<std::string> out;
    for (auto& [k, v] : gMeshes) out.push_back(k);
    return out;
}
const Skeleton* skeleton(const std::string& body) {
    load();
    auto it = gSkels.find(body);
    if (it == gSkels.end()) it = gSkels.find("male");
    return it == gSkels.end() ? nullptr : &it->second;
}
const BoneAt* boneAt(const Skeleton& s, const std::string& name) {
    for (auto& b : s.bones) if (b.name == name) return &b;
    return nullptr;
}
std::string bodyOf(const NpcDef& n) { return n.look.body == "female" ? "female" : "male"; }

Xf mul(const Xf& a, const Xf& b) {
    Xf o;
    for (int i = 0; i < 3; i++) {
        for (int j = 0; j < 3; j++) o.r[i * 3 + j] = a.r[i * 3] * b.r[j] + a.r[i * 3 + 1] * b.r[3 + j] + a.r[i * 3 + 2] * b.r[6 + j];
        o.t[i] = a.r[i * 3] * b.t[0] + a.r[i * 3 + 1] * b.t[1] + a.r[i * 3 + 2] * b.t[2] + a.t[i];
    }
    return o;
}
Xf frameXf(const double o[3], const double x[3], const double y[3], const double z[3]) { return fromCols(v3(o), v3(x), v3(y), v3(z)); }
void apply(const Xf& f, const double p[3], double out[3]) {
    for (int i = 0; i < 3; i++) out[i] = f.r[i * 3] * p[0] + f.r[i * 3 + 1] * p[1] + f.r[i * 3 + 2] * p[2] + f.t[i];
}

Xf inverse(const Xf& f) {
    const double* m = f.r;
    const double det = m[0] * (m[4] * m[8] - m[5] * m[7]) - m[1] * (m[3] * m[8] - m[5] * m[6]) + m[2] * (m[3] * m[7] - m[4] * m[6]);
    const double k = std::fabs(det) > 1e-18 ? 1 / det : 0;
    Xf o;
    o.r[0] = (m[4] * m[8] - m[5] * m[7]) * k; o.r[1] = (m[2] * m[7] - m[1] * m[8]) * k; o.r[2] = (m[1] * m[5] - m[2] * m[4]) * k;
    o.r[3] = (m[5] * m[6] - m[3] * m[8]) * k; o.r[4] = (m[0] * m[8] - m[2] * m[6]) * k; o.r[5] = (m[2] * m[3] - m[0] * m[5]) * k;
    o.r[6] = (m[3] * m[7] - m[4] * m[6]) * k; o.r[7] = (m[1] * m[6] - m[0] * m[7]) * k; o.r[8] = (m[0] * m[4] - m[1] * m[3]) * k;
    for (int i = 0; i < 3; i++) o.t[i] = -(o.r[i * 3] * f.t[0] + o.r[i * 3 + 1] * f.t[1] + o.r[i * 3 + 2] * f.t[2]);
    return o;
}

Xf handToModel(const std::string& body, int side) {
    using namespace charmodels;
    const charmodels::HandFrame* hf = &HAND_FRAMES[0];
    for (int i = 0; i < HAND_FRAME_COUNT; i++) if (body == HAND_FRAMES[i].body) hf = &HAND_FRAMES[i];
    // p_model = w + (1/s) (X hx' + Y hy' + Z hz'), h' = h - (-48, 0, 0)
    const double k = 1 / hf->s;
    Xf f = fromCols(v3(hf->w), scl(v3(hf->x), k), scl(v3(hf->y), k), scl(v3(hf->z), k));
    for (int i = 0; i < 3; i++) f.t[i] += 48 * f.r[i * 3];   // (the wrist is at x = -48 in hand space)
    if (side < 0) {   // the other hand: the same, reflected across the body's middle
        Xf M; M.r[0] = -1;
        f = mul(M, f);
    }
    return f;
}

Xf boneXf(const NpcDef& n, const std::string& bone, const Xf& frame) {
    const auto& bind = bindOf(bodyOf(n));
    auto bi = bind.find(bone);
    int i = boneIndex(n, bone);
    if (bi == bind.end() || i < 0) return frame;
    const BindBone& b = bi->second;
    const NpcBone& nb = n.bones[i];
    const double r = (nb.r0 + nb.r1) / 2;
    return boneXf(frame, b.a, b.x, b.y, b.z, r * nb.width / b.rx, nb.len / b.len, r * nb.depth / b.rz);
}
Xf handXf(const NpcDef& n, int side, const Xf& frame) {
    return mul(boneXf(n, side > 0 ? "Hand (right)" : "Hand (left)", frame), handToModel(bodyOf(n), side));
}
Xf handBoneFrame(const NpcDef& n, int side, const Xf& hand) {
    // handXf(F) = F L H (L: the bone's bind, H: handToModel), so F = hand (L H)^-1
    Xf LH = handXf(n, side, Xf{});
    return mul(hand, inverse(LH));
}

std::vector<Xf> bodyBones(const NpcDef& n, const Mesh& m, const std::vector<Xf>& frames) {
    const auto& bind = bindOf(bodyOf(n));
    std::vector<Xf> out(m.bones.size());
    for (size_t k = 0; k < m.bones.size(); k++) {
        auto bi = bind.find(m.bones[k]);
        int i = boneIndex(n, m.bones[k]);
        if (bi == bind.end() || i < 0 || i >= (int)frames.size()) {   // (a bone this character hasn't: carried by its first)
            if (!frames.empty()) out[k] = frames[0];
            continue;
        }
        const BindBone& b = bi->second;
        const NpcBone& nb = n.bones[i];
        const double r = (nb.r0 + nb.r1) / 2;
        out[k] = boneXf(frames[i], b.a, b.x, b.y, b.z, r * nb.width / b.rx, nb.len / b.len, r * nb.depth / b.rz);
    }
    return out;
}

void relaxedDigits(DigitPose out[DIGIT_COUNT]) {
    for (int d = 0; d < DIGIT_COUNT; d++) out[d] = DigitPose{};
    const double k[DIGIT_COUNT] = {0, 0.8, 1.0, 1.15, 1.3};   // (the little finger curls the most)
    for (int d = DIGIT_INDEX; d <= DIGIT_PINKY; d++) {
        out[d].bend[0] = 14 * k[d]; out[d].bend[1] = 24 * k[d]; out[d].bend[2] = 12 * k[d];
    }
    out[DIGIT_THUMB].bend[0] = 8; out[DIGIT_THUMB].bend[1] = 12; out[DIGIT_THUMB].bend[2] = 10;
    out[DIGIT_THUMB].spread = 12; out[DIGIT_THUMB].oppose = 15;
}

std::vector<Xf> handBonesXf(const Mesh& hand, const DigitPose dg[DIGIT_COUNT], HV armDir) {
    std::map<std::string, const charmodels::BoneAt*> bind;
    for (int i = 0; i < charmodels::HAND_BONE_COUNT; i++) bind[charmodels::HAND_BONES[i].name] = &charmodels::HAND_BONES[i];
    struct Cur { V3 a, b, up; };
    std::map<std::string, Cur> cur;
    for (const HandBone& hb : handBones(dg)) cur[hb.name] = {{hb.a.x, hb.a.y, hb.a.z}, {hb.b.x, hb.b.y, hb.b.z}, {hb.up.x, hb.up.y, hb.up.z}};
    {
        HV w = handWrist();
        V3 d = unit({armDir.x, armDir.y, armDir.z});
        cur["wrist"] = {{w.x, w.y, w.z}, add({w.x, w.y, w.z}, scl(d, 40)), {0, -1, 0}};
    }
    auto frame = [](V3 a, V3 b, V3 up, V3& x, V3& y, V3& z, double& l) {
        y = sub(b, a); l = std::max(1e-3, len(y)); y = unit(y);
        x = sub(up, scl(y, dot(up, y)));
        if (len(x) < 1e-6) x = cross(y, {0, 0, 1});
        x = unit(x); z = unit(cross(x, y));
    };
    std::vector<Xf> out(hand.bones.size());
    for (size_t k = 0; k < hand.bones.size(); k++) {
        auto bi = bind.find(hand.bones[k]);
        auto ci = cur.find(hand.bones[k]);
        if (bi == bind.end() || ci == cur.end()) continue;
        V3 bx, by, bz, cx, cy, cz; double bl, cl;
        frame(v3(bi->second->a), v3(bi->second->b), v3(bi->second->up), bx, by, bz, bl);
        frame(ci->second.a, ci->second.b, ci->second.up, cx, cy, cz, cl);
        out[k] = boneXf(fromCols(ci->second.a, cx, cy, cz), v3(bi->second->a), bx, by, bz, 1, cl / bl, 1);
    }
    return out;
}

Mesh clip(const Mesh& m, const std::function<double(int)>& cut) {
    const int n = m.corners();
    std::vector<double> f(n);
    for (int v = 0; v < n; v++) f[v] = cut(v);
    Mesh o;
    o.name = m.name + "~cut"; o.bones = m.bones;
    std::vector<int> remap(n, -1);
    auto keep = [&](int v) {
        if (remap[v] < 0) {
            remap[v] = o.corners();
            for (int i = 0; i < 3; i++) { o.pos.push_back(m.pos[(size_t)v * 3 + i]); o.nrm.push_back(m.nrm[(size_t)v * 3 + i]); }
            for (int i = 0; i < 2; i++) o.uv.push_back(m.uv[(size_t)v * 2 + i]);
            for (int i = 0; i < 4; i++) { o.bone.push_back(m.bone[(size_t)v * 4 + i]); o.wt.push_back(m.wt[(size_t)v * 4 + i]); }
            o.part.push_back(m.part[v]);
        }
        return remap[v];
    };
    std::map<std::pair<int, int>, int> between;
    auto cross = [&](int a, int b) {   // the new corner where the cut crosses a-b (a kept, b cut away)
        auto key = std::minmax(a, b);
        auto it = between.find(key);
        if (it != between.end()) return it->second;
        const double u = f[a] / (f[a] - f[b]);
        const int k = o.corners();
        double nr[3];
        for (int i = 0; i < 3; i++) {
            o.pos.push_back((float)(m.pos[(size_t)a * 3 + i] * (1 - u) + m.pos[(size_t)b * 3 + i] * u));
            nr[i] = m.nrm[(size_t)a * 3 + i] * (1 - u) + m.nrm[(size_t)b * 3 + i] * u;
        }
        const double l = std::sqrt(nr[0] * nr[0] + nr[1] * nr[1] + nr[2] * nr[2]);
        for (int i = 0; i < 3; i++) o.nrm.push_back((float)(l > 1e-9 ? nr[i] / l : m.nrm[(size_t)a * 3 + i]));
        for (int i = 0; i < 2; i++) o.uv.push_back((float)(m.uv[(size_t)a * 2 + i] * (1 - u) + m.uv[(size_t)b * 2 + i] * u));
        std::map<int, double> w;   // (both corners' weights shared out, the four biggest kept)
        for (int i = 0; i < 4; i++) {
            w[m.bone[(size_t)a * 4 + i]] += m.wt[(size_t)a * 4 + i] * (1 - u);
            w[m.bone[(size_t)b * 4 + i]] += m.wt[(size_t)b * 4 + i] * u;
        }
        std::vector<std::pair<double, int>> ws;
        for (auto& [bn, v] : w) if (v > 0) ws.push_back({v, bn});
        std::sort(ws.rbegin(), ws.rend());
        ws.resize(std::min<size_t>(4, ws.size()));
        double sum = 0;
        for (auto& p : ws) sum += p.first;
        int given = 0;
        for (int i = 0; i < 4; i++) {
            const bool has = i < (int)ws.size() && sum > 0;
            int q = has ? (int)std::lround(ws[i].first / sum * 255) : 0;
            if (has && i == (int)ws.size() - 1) q = 255 - given;
            given += q;
            o.bone.push_back(has ? (unsigned char)ws[i].second : 0);
            o.wt.push_back((unsigned char)std::clamp(q, 0, 255));
        }
        o.part.push_back(m.part[a]);
        between[key] = k;
        return k;
    };
    for (size_t t = 0; t + 2 < m.idx.size(); t += 3) {
        const int c[3] = {m.idx[t], m.idx[t + 1], m.idx[t + 2]};
        const bool in[3] = {f[c[0]] <= 0, f[c[1]] <= 0, f[c[2]] <= 0};
        if (!in[0] && !in[1] && !in[2]) continue;
        std::vector<int> poly;
        for (int k = 0; k < 3; k++) {
            const int a = c[k], b = c[(k + 1) % 3];
            const bool ia = in[k], ib = in[(k + 1) % 3];
            if (ia) poly.push_back(keep(a));
            if (ia != ib) poly.push_back(ia ? cross(a, b) : cross(b, a));
        }
        for (size_t k = 1; k + 1 < poly.size(); k++) {
            o.idx.push_back((unsigned short)poly[0]); o.idx.push_back((unsigned short)poly[k]); o.idx.push_back((unsigned short)poly[k + 1]);
        }
    }
    return o;
}

void puff(Mesh& m, const std::function<double(int)>& d) {
    for (int v = 0; v < m.corners(); v++) {
        const double k = d(v);
        if (k != 0) for (int i = 0; i < 3; i++) m.pos[(size_t)v * 3 + i] += (float)(m.nrm[(size_t)v * 3 + i] * k);
    }
}

double weightOf(const Mesh& m, int v, std::initializer_list<const char*> bones) {
    double s = 0;
    for (int i = 0; i < 4; i++) {
        const int b = m.bone[(size_t)v * 4 + i];
        if (b >= (int)m.bones.size() || !m.wt[(size_t)v * 4 + i]) continue;
        for (const char* nm : bones) if (m.bones[b] == nm) { s += m.wt[(size_t)v * 4 + i] / 255.0; break; }
    }
    return s;
}

void skin(const Mesh& m, const std::vector<Xf>& bones, std::vector<float>& pos, std::vector<float>& nrm) {
    const int nv = m.corners();
    pos.assign((size_t)nv * 3, 0.f); nrm.assign((size_t)nv * 3, 0.f);
    for (int v = 0; v < nv; v++) {
        const float* p = &m.pos[(size_t)v * 3];
        const float* n = &m.nrm[(size_t)v * 3];
        double P[3] = {0, 0, 0}, N[3] = {0, 0, 0};
        for (int j = 0; j < 4; j++) {
            int w = m.wt[(size_t)v * 4 + j];
            if (!w) continue;
            int b = m.bone[(size_t)v * 4 + j];
            if (b >= (int)bones.size()) continue;
            const Xf& f = bones[b];
            const double k = w / 255.0;
            for (int i = 0; i < 3; i++) {
                P[i] += k * (f.r[i * 3] * p[0] + f.r[i * 3 + 1] * p[1] + f.r[i * 3 + 2] * p[2] + f.t[i]);
                N[i] += k * (f.r[i * 3] * n[0] + f.r[i * 3 + 1] * n[1] + f.r[i * 3 + 2] * n[2]);
            }
        }
        double l = std::sqrt(N[0] * N[0] + N[1] * N[1] + N[2] * N[2]);
        if (l < 1e-12) l = 1;
        for (int i = 0; i < 3; i++) { pos[(size_t)v * 3 + i] = (float)P[i]; nrm[(size_t)v * 3 + i] = (float)(N[i] / l); }
    }
}

std::vector<unsigned char> legCorners(const Mesh& m) {
    std::vector<unsigned char> out((size_t)m.corners(), 0);
    std::vector<unsigned char> isLeg(m.bones.size(), 0);
    for (size_t i = 0; i < m.bones.size(); i++)
        isLeg[i] = m.bones[i].rfind("Thigh", 0) == 0 || m.bones[i].rfind("Shin", 0) == 0 || m.bones[i].rfind("Foot", 0) == 0;
    for (int v = 0; v < m.corners(); v++) {
        int w = 0;
        for (int j = 0; j < 4; j++) {
            const int b = m.bone[(size_t)v * 4 + j];
            if (b < (int)isLeg.size() && isLeg[b]) w += m.wt[(size_t)v * 4 + j];
        }
        out[(size_t)v] = w > 128;
    }
    return out;
}

std::vector<std::vector<int>> neighbours(const Mesh& m) {
    std::vector<std::vector<int>> nb((size_t)m.corners());
    auto link = [&](int a, int b) {
        if (a == b) return;
        auto& l = nb[(size_t)a];
        if (std::find(l.begin(), l.end(), b) == l.end()) l.push_back(b);
    };
    for (size_t t = 0; t + 2 < m.idx.size(); t += 3)
        for (int k = 0; k < 3; k++) { const int a = m.idx[t + k], b = m.idx[t + (k + 1) % 3]; link(a, b); link(b, a); }
    return nb;
}

void clearLegs(const Mesh& m, const Skeleton& s, const std::vector<Xf>& bones, std::vector<float>& pos,
               const std::vector<float>& legPts, const std::vector<std::vector<int>>& nb) {
    int pel = -1;
    for (size_t i = 0; i < m.bones.size(); i++) if (m.bones[i] == "Pelvis") pel = (int)i;
    const BoneAt* th = boneAt(s, "Thigh (right)");
    if (pel < 0 || pel >= (int)bones.size() || !th || legPts.empty()) return;
    const Xf& P = bones[pel];
    double ax[3][3], k[3];   // the pelvis's side, up and forward (the model's x, y, z), unit length; k: world per mm
    for (int c = 0; c < 3; c++) {
        double l = 0;
        for (int i = 0; i < 3; i++) { ax[c][i] = P.r[i * 3 + c]; l += ax[c][i] * ax[c][i]; }
        l = std::sqrt(l);
        if (l < 1e-12) return;
        for (int i = 0; i < 3; i++) ax[c][i] /= l;
        k[c] = l;
    }
    auto local = [&](const float* p, double out[3]) {   // (mm, as the model has them)
        const double d[3] = {p[0] - P.t[0], p[1] - P.t[1], p[2] - P.t[2]};
        for (int c = 0; c < 3; c++) out[c] = (d[0] * ax[c][0] + d[1] * ax[c][1] + d[2] * ax[c][2]) / k[c];
    };
    // the legs' front, in 20 mm cells across and up (the pelvis's frame, from the model's origin on the ground): how
    // far forward any leg corner there is
    const double CELL = 20, S0 = -400, U0 = -300;
    const int NS = 40, NU = 110;
    std::vector<float> front((size_t)NS * NU, -1e9f);
    for (size_t i = 0; i + 2 < legPts.size(); i += 3) {
        double q[3];
        local(&legPts[i], q);
        const int si = (int)std::floor((q[0] - S0) / CELL), ui = (int)std::floor((q[1] - U0) / CELL);
        if (si < 0 || si >= NS || ui < 0 || ui >= NU) continue;
        float& f = front[(size_t)ui * NS + si];
        f = std::max(f, (float)q[2]);
    }
    const double hipY = th->a[1];
    const int nv = std::min(m.corners(), (int)pos.size() / 3);
    std::vector<float> push((size_t)nv, 0.f);
    std::vector<unsigned char> hangs((size_t)nv, 0);
    for (int v = 0; v < nv; v++) {
        if (m.pos[(size_t)v * 3 + 1] > hipY + 40) continue;   // (above it, the apron lies on the body as made)
        hangs[(size_t)v] = 1;
        double q[3];
        local(&pos[(size_t)v * 3], q);
        const int si = (int)std::floor((q[0] - S0) / CELL), ui = (int)std::floor((q[1] - U0) / CELL);
        float best = -1e9f;
        for (int du = -1; du <= 1; du++)
            for (int ds = -2; ds <= 2; ds++) {
                const int a = si + ds, b = ui + du;
                if (a < 0 || a >= NS || b < 0 || b >= NU) continue;
                best = std::max(best, front[(size_t)b * NS + a]);
            }
        if (best > -1e8f) push[(size_t)v] = (float)std::max(0.0, best + 8 - q[2]);
    }
    // (spread, as cloth draped over a knee: each corner at least 3/4 of its most pushed neighbour)
    for (int pass = 0; pass < 5; pass++) {
        std::vector<float> nx = push;
        for (int v = 0; v < nv; v++) {
            if (!hangs[(size_t)v] || v >= (int)nb.size()) continue;
            for (int w : nb[(size_t)v]) if (w < nv) nx[(size_t)v] = std::max(nx[(size_t)v], 0.75f * push[(size_t)w]);
        }
        push.swap(nx);
    }
    for (int v = 0; v < nv; v++)
        if (push[(size_t)v] > 0)
            for (int i = 0; i < 3; i++) pos[(size_t)v * 3 + i] += (float)(ax[2][i] * push[(size_t)v] * k[2]);
}

}  // namespace charmesh
