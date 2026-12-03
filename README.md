# Pillars Above

Prototype foundation for a vertical stone-pillar building game inspired by Townscaper-style one-click creation, but built around a lower-weight 3D grid carved into a sea pillar.

## Current Engine Slice

- An irregular quadrilateral grid for the water, stone pillar, and building cells.
- Building cells expand from the selected face into a neighboring grid cell.
- Authored building tiles deform to the shape of each cell and update as neighbors change.
- Orbit, pan, zoom, and vertical camera movement around the pillar.
- Procedural water, shore foam, lighting, and fog.

## Try It

Open `Assets/Scenes/SampleScene.unity` and press Play.

- Left click the water or a block face to place one block.
- Right click a building or stone block to remove it.
- Hold the middle mouse button and move the mouse to orbit. Hold Shift and move the mouse to pan.
- Use the mouse wheel to zoom and Q / E to move vertically.
- Hold Backspace to show the grid.

## Sea Mushroom City

Start at the hilltop heart. Spend spores to build face-connected hyphae, homes, cisterns, refuges, and spore pods. Connected pods replenish spores. Alt-click a hypha to close or reopen that route.

- Connect a home to unlock the first surge. High ground keeps homes above the waterline, cisterns protect connected blocks, and refuges shelter displaced settlers.
- Build or isolate hypha routes while the front moves. Low unprotected blocks can become ruins.
- Reconnect a ruin to grow it from a connected spore pod, or place a block at its grid cell to rebuild it directly. Prepare again before the next surge.
- Grow the giant canopy from the heart. The stalk and cap grow one grid cell at a time, spending one spore per cell.

The in-game **Island settings** panel previews edits in its fields. **Regenerate island** applies the seed, relief, slope, and roughness and starts a fresh settlement. Unity Scene shows the terrain preview with Gizmos enabled.

## Next Engine Work

- Replace the first-pass procedural panels with authored isolated/connected meshes for each structure type.
- Add slope/roof/window rules so building clusters merge more like a city toy.
- Add mesh-morphing or SDF-style blending for wider bases when adjacent supports touch.
- Save and load grid state.
- Add stronger visual distinction between carved interiors, terraces, and attached buildings.
- Add stair paths and bridge constraints on top of the current supports and entrances.
