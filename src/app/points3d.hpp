// Gunsmith3D - the Move tool's 3D points (0.10.42, the owner's: "edit things not just lengthwise but also vertically and
// horizontally, like Sprocket's point editor where you can drag and edit the vertices"). With Points or Edges picked in
// the panel, the selected part shows every corner on both its faces (or a 3D mesh part's corners): click one (Shift: more),
// drag a box over them, or click an edge to pick its ends. The arrows move what's picked along, up or across the gun, the
// squares between them in two directions at once; dragging a picked dot moves it in the plane the view faces. Symmetry
// moves the matching corner on the other side of the part too, mirrored across its middle.
#pragma once
#include "app/app.hpp"

bool p3Shown();                          // the selected part shows its 3D points now (Points or Edges, a part that has them)
bool p3Busy();                           // a drag is on
bool p3Hovering();                       // the mouse is over a dot, an edge or an arrow of it (other labels keep out of the way)
void p3Frame();                          // keep the picks in step with the part and A.selVs (every frame, before input)
bool p3Input(bool overUI);               // presses and drags: true when it took the mouse
void p3Draw();                           // (2D, the overlay) dots, edges, arrows; pushes the dots as handles
bool p3BoxPick(Rectangle r, bool add);   // a box let go in Points or Edges: what's inside is picked (false: not ours)
bool p3Nudge(double dx, double dy, double dz);   // arrow keys (mm): true when it moved picked points
bool p3Delete();                         // Delete with a 3D mesh part's corners picked: they go (true: done)
int p3Count();                           // points picked
bool p3Middle(P3d& c);                   // the picked points' middle (design mm, y down)
void p3MoveBy(P3d d, const char* label, bool doCommit = true); // the picked points moved by d (mm), with symmetry
void p3Clear();

// (0.10.42) Block and Circle seen from the top or the front draw in that view's plane, through the selected part's
// middle (else the gun's): a block from the top lies flat (12 mm tall), a circle from the top is a disc or post standing
// up, from the front a rod along the gun. The side view draws as it always did.
bool p3ShapeBegin();   // a press with Block or Circle: true when it's ours (the view faces the top or the front)
bool p3ShapeOn();      // a shape is being dragged out in such a plane
void p3ShapeEnd();     // let go: the part is made (or nothing, if it was too small)
void p3ShapeDraw();    // (2D overlay) the shape so far
