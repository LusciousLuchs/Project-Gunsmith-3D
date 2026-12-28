// Gunsmith3D - folder listings for pickers and lists (0.10.39). They used to read the folder, and often parse every
// file in it, every frame they were on screen: with fifty blueprints that was over 15 ms a frame. Now the folder is
// read again at most every 1.5 s, and a file only when it's new or has changed since it was last read.
#pragma once
#include <filesystem>
#include <string>
#include <vector>

struct ListedFile {
    std::filesystem::path path;
    std::string stem;      // the file name without its extension
};
// The folder's files with this extension (".json"), sorted by path; hidden ones (starting with '.') left out.
const std::vector<ListedFile>& listFiles(const std::string& dir, const std::string& ext);
void listFilesChanged();   // files were saved, renamed or deleted (or a picker opened): every folder is read again next time
// A blueprint file as a picker needs it: 1 a gun, 2 a gun made for NPCs, 0 it can't be read (read once per change)
int blueprintKind(const std::filesystem::path& file);
// The file's whole text ("" if it can't be read)
std::string readWholeFile(const std::filesystem::path& file);
