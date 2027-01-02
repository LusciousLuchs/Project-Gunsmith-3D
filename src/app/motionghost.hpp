// (0.10.44, the owner's: "a ghost feature that tells a part's range of motion, to help making building mechanisms
// easier") The selected moving part's range of motion (core motion.hpp), worked out on a worker thread whenever the
// design or the pick changes, and shown in the designer as see-through copies at each end of its travel.
#pragma once
#include "motion.hpp"

void motionGhostTick();                     // every frame: starts and collects the work
const motion::Range* motionGhostRange();    // the selected part's, worked out for the design as it is now (else null)
bool motionGhostBusy();                     // the selected part's is being worked out
bool motionGhostOn();                       // shown now (the switch, Build mode, a part picked)
void motionGhostLabels();                   // the labels at each end, drawn over the view
