// Gunsmith3D - the characters' low-poly models (made in Blender by tools/make_character_models.py: charmodels.inc) and
// their skinning: a body (with its head as a mesh of its own), one hand, hair and clothes, each corner carried by up
// to four bones. No graphics here: the app uploads and draws what skin() gives it, and paints the clothes (charpaint).
#pragma once
#include "npc.hpp"
#include "hand.hpp"
#include <functional>
#include <initializer_list>
#include <string>
#include <vector>

namespace charmesh {

struct Mesh {   // as Blender made it: mm (hair: units of the head's size), corners shared between triangles
    std::string name;
    std::vector<float> pos, nrm, uv;         // 3, 3, 2 per corner
    std::vector<unsigned char> bone, wt;     // 4 per corner: this mesh's bone numbers and weights (/255)
    std::vector<unsigned char> part;         // per corner: which part of a piece of clothing it is (0 the main cloth)
    std::vector<unsigned short> idx;         // triangles
    std::vector<std::string> bones;
    int corners() const { return (int)pos.size() / 3; }
};
const Mesh* mesh(const std::string& name);   // nullptr when there's no such model
std::vector<std::string> meshNames();

// a body's bones as Blender rigged them (mm: y up from the ground, z forward, x to the figure's left), and its head's
// measured size (the game's head bone is sized from it)
struct BoneAt { std::string name; double a[3], b[3], up[3]; };
struct Skeleton { std::string body; double headHw = 75, headHd = 100, headLen = 225; std::vector<BoneAt> bones; };
const Skeleton* skeleton(const std::string& body);   // "male", "female" (anything else: male)
const BoneAt* boneAt(const Skeleton& s, const std::string& name);
std::string bodyOf(const NpcDef& n);                  // "male" / "female" from its look

// an affine transform: p' = R p + t (R row-major), mm -> wherever
struct Xf { double r[9] = {1, 0, 0, 0, 1, 0, 0, 0, 1}, t[3] = {0, 0, 0}; };
Xf mul(const Xf& a, const Xf& b);   // a after b
Xf frameXf(const double o[3], const double x[3], const double y[3], const double z[3]);   // the columns x, y, z at o
void apply(const Xf& f, const double p[3], double out[3]);

// each of a body mesh's bones, from where Blender had it to where character n's bone is: frames[i] is n's bone i as
// the drawing has it (its origin at the bone's start, its axes its x, y, z, already scaled to the world). Lengths and
// thickness follow n's own bones against its body's standing ones.
std::vector<Xf> bodyBones(const NpcDef& n, const Mesh& m, const std::vector<Xf>& frames);
// the hand's bones (hand space) for these digits; armDir: the forearm's way from the wrist (hand space)
std::vector<Xf> handBonesXf(const Mesh& hand, const DigitPose dg[DIGIT_COUNT], HV armDir = {-1, 0, 0});
// the hand (hand space, mm) to where a body's hand is as Blender made it (model mm): side +1 the "(right)" hand, -1
// the "(left)" (mirrored: draw it with culling off)
Xf handToModel(const std::string& body, int side);
// one bone of n from its bind place to `frame` (as bodyBones does for each of a mesh's bones)
Xf boneXf(const NpcDef& n, const std::string& bone, const Xf& frame);
// a hand on n's arm: hand space -> the world, with n's Hand bone at `frame`
Xf handXf(const NpcDef& n, int side, const Xf& frame);
// the other way: the frame n's Hand bone needs so its hand is the hand at `hand` (hand space -> the world)
Xf handBoneFrame(const NpcDef& n, int side, const Xf& hand);
Xf inverse(const Xf& f);
// a relaxed hand hanging at the side
void relaxedDigits(DigitPose out[DIGIT_COUNT]);
// m with the part where cut(corner) > 0 cut away: triangles across the line are clipped, the new corners between two
// old ones (place, normal, texture spot and weights shared out); cut is read once per corner and must change smoothly
// over the mesh. Its texture spots stay inside the old triangles', so it takes the same picture.
Mesh clip(const Mesh& m, const std::function<double(int corner)>& cut);
// each corner moved d(corner) mm out along its normal
void puff(Mesh& m, const std::function<double(int corner)>& d);
// how much of a corner the named bones carry (0..1)
double weightOf(const Mesh& m, int corner, std::initializer_list<const char*> bones);
// the corners of m carried by its bones (positions and normals, 3 floats each)
void skin(const Mesh& m, const std::vector<Xf>& bones, std::vector<float>& pos, std::vector<float>& nrm);
// which corners the legs carry (Thigh, Shin and Foot bones over half their weight): 1 / 0 per corner
std::vector<unsigned char> legCorners(const Mesh& m);
// each corner's neighbours along the triangles' edges
std::vector<std::vector<int>> neighbours(const Mesh& m);
// a piece that hangs from the hips (an apron: below them its corners go with the pelvis, so it keeps its flat front
// whatever the legs do): after skin(), its corners are pushed forward (the pelvis's forward) until they're 8 mm in
// front of legPts (the legs as drawn this frame, 3 floats each: the body's and the trousers' leg corners), and the
// push spread to their neighbours (nb) as cloth would drape over a knee. s: the body's skeleton; bones as given to
// skin().
void clearLegs(const Mesh& m, const Skeleton& s, const std::vector<Xf>& bones, std::vector<float>& pos,
               const std::vector<float>& legPts, const std::vector<std::vector<int>>& nb);

}  // namespace charmesh
