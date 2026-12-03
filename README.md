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

**Objective.** Keep the settlement connected and rehouse anyone displaced by the surge.

1. **Build.** Left-click a face to spend spores and grow the selected block. Right-click to remove a block. Connect homes and spore pods to the hilltop heart through shared faces. Pods feed the colony. **Grow giant canopy** grows a stalk and cap one spore at a time.
2. **Prepare.** Use **Show network and risks** to find exposed cells and disconnected routes. The forecast marks cells that low runnels can protect in blue, based on the incoming tide's direction. Put homes uphill, build extra hypha routes, and connect cisterns, elevated rain corals, and refuges.
3. **Respond.** Start a surge after connecting your first home. Build hyphae or Alt-click a hypha to close or reopen its routes. Cisterns and elevated rain corals protect connected blocks in tide-arrival order. Connected refuges shelter displaced residents.
4. **Recover.** Reconnect ruins and spend spores to regrow them from a connected spore pod. You can also rebuild a ruined cell by placing a block in its spot. Once the settlement is ready, prepare for a surge from the opposite side.

Open **Island settings** to edit the seed, relief, slope, and roughness. **Regenerate island** applies the fields and starts a fresh settlement. In Unity Scene, enable Gizmos to preview the terrain before Play.

The current version is a playable pre-alpha with an island sandbox and repeatable surge rounds.

## Next Engine Work

- Add slope/roof/window rules so building clusters merge more like a city toy.
- Add mesh-morphing or SDF-style blending for wider bases when adjacent supports touch.
- Save and load grid state.
- Add stronger visual distinction between carved interiors, terraces, and attached buildings.
- Add stair paths and bridge constraints on top of the current supports and entrances.
