// Gunsmith3D - folder listings for pickers and lists (see filelist.hpp).
#include "app/filelist.hpp"
#include "design.hpp"

#include <algorithm>
#include <chrono>
#include <fstream>
#include <map>
#include <sstream>

namespace fs = std::filesystem;

namespace {
double nowS() { return std::chrono::duration<double>(std::chrono::steady_clock::now().time_since_epoch()).count(); }
struct Listing { double at = -1e9; std::vector<ListedFile> files; };
std::map<std::string, Listing> gListings;   // by folder + extension
struct Seen { fs::file_time_type when{}; std::uintmax_t size = 0; int kind = 0; };
std::map<std::string, Seen> gKinds;         // by file path
}  // namespace

const std::vector<ListedFile>& listFiles(const std::string& dir, const std::string& ext) {
    Listing& L = gListings[dir + "|" + ext];
    const double t = nowS();
    if (t - L.at < 1.5) return L.files;
    L.at = t;
    L.files.clear();
    std::error_code ec;
    for (auto& e : fs::directory_iterator(dir, ec)) {
        const fs::path& p = e.path();
        if (p.extension() != ext) continue;
        std::string name = p.filename().string();
        if (name.empty() || name[0] == '.') continue;
        L.files.push_back({p, p.stem().string()});
    }
    std::sort(L.files.begin(), L.files.end(), [](const ListedFile& a, const ListedFile& b) { return a.path < b.path; });
    return L.files;
}

void listFilesChanged() { for (auto& [k, L] : gListings) L.at = -1e9; }

std::string readWholeFile(const fs::path& file) {
    std::ifstream in(file);
    if (!in) return "";
    std::stringstream ss; ss << in.rdbuf();
    return ss.str();
}

int blueprintKind(const fs::path& file) {
    std::error_code ec;
    const auto when = fs::last_write_time(file, ec);
    const auto size = fs::file_size(file, ec);
    auto it = gKinds.find(file.string());
    if (it != gKinds.end() && it->second.when == when && it->second.size == size) return it->second.kind;
    Design d;
    int kind = designFromJson(readWholeFile(file), d) ? (d.npcGun.on ? 2 : 1) : 0;
    gKinds[file.string()] = {when, size, kind};
    return kind;
}
