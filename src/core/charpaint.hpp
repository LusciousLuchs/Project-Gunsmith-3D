// Gunsmith3D - painting the characters' clothes (0.10.23): each low-poly mesh (charmesh) has texture coordinates from
// Blender; every texel of its picture knows where on the body it is (the body as Blender made it, mm), so a look's
// shirt, trousers, pockets, zips, bands and patterns are worked out from that place, and come out the same across the
// texture's seams. No graphics here: the app uploads the pictures.
#pragma once
#include "charmesh.hpp"
#include "npc.hpp"
#include <string>
#include <vector>

namespace charpaint {

struct Picture { int w = 0, h = 0; std::vector<unsigned char> rgba; };

// the body's picture for a look (skin, top, trousers, socks; the head is painted by the app's head paint)
Picture paintBody(const CharLook& L, const charmesh::Mesh& body, int size = 512);
// a piece of clothing or hair (`piece` as piecesOf names it; its mesh is "<body>_<piece>" up to any '#') painted for a
// look; `body` is the body mesh the clothes are measured against
Picture paintPiece(const CharLook& L, const std::string& piece, const charmesh::Mesh& m, const charmesh::Mesh& body, int size = 256);
// the piece's mesh as this look wears it: a shirt's hem and short sleeves, shorts' legs cut; thicker cloth stood off a
// little more. The picture paintPiece made from the whole mesh fits it.
charmesh::Mesh dressPiece(const CharLook& L, const std::string& piece, const charmesh::Mesh& m, const charmesh::Mesh& body);
// the mesh a piece is drawn with ("top_crew#under" -> "top_crew")
std::string pieceMesh(const std::string& piece);
// how far each corner of the body stands off the skin in this look (mm): a jacket more than a T-shirt
std::vector<float> puffBody(const CharLook& L, const charmesh::Mesh& body);
// which pieces this look wears over the body (mesh names without the body's prefix: "hair_short", "apron_shop", ...)
std::vector<std::string> piecesOf(const CharLook& L);
// a text that changes whenever the look's paint would
std::string paintKey(const CharLook& L);

// the choices the character maker offers (id, words)
struct Choice { const char* id; const char* name; };
const std::vector<Choice>& tops();
const std::vector<Choice>& pants();
const std::vector<Choice>& feet();
const std::vector<Choice>& aprons();
const std::vector<Choice>& toolBelts();
const std::vector<Choice>& hairs();
const std::vector<Choice>& hats();
// a top's / trousers' / apron's usual colour (when the kind is picked)
std::string usualColor(const std::string& what, const std::string& kind);

}  // namespace charpaint
