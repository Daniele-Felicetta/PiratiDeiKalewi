# Production Layout 0.1

A deterministic district planner with no engine, HUD or game-state references.
`tools/planlab` compiles the same source as the game.

```csharp
var plan = Production.Layout.DistrictPlan.Create(2026, 39, 29, 5);
```

Arguments are the seed, half width, half depth and road half width, in metres.
The result contains four building footprints/heights, pavement footprints, entrances,
lamp positions, four enemy spawn candidates and three panel positions/rotations.
These are data: the consumer supplies meshes, materials, content IDs and game rules.
The arrays are mutable for serialization; the planner retains no reference or global state.

The current recipe supports a 2x2 district. Roads must be at least 8 metres wide and
building footprints at least 20x12 metres. Invalid or nonfinite dimensions throw
`ArgumentException`. Spawn candidates follow resized bounds with a five metre inset.
Heights are seeded; no global random state is touched. This module plans geometry,
not traversability: the built scene must still pass collision and controller tests.

Prying Eyes maps the three panels in order to southwest, southeast and northwest
weapon shops. Content identity and pricing stay outside this package.

`RoomPlan.Create(recipe, width, depth)` plans a furnished room (parts, doors, stairs,
route and views) from a recipe. It rejects blocked passages, floating or blocked standing
points and stairs that are too steep.
