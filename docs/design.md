# How it works

Notes for whoever changes this next.

1. A **recipe** (`RockRecipe`) is plain data. `RockParameters` is the one table of settings: the app's sliders, `--set` and the range checks come from it.
2. A **kind** (`RockKind`, `Kinds/`) turns it into a distance field: negative inside the rock. `Geology.Worn` says how far layers, cracks, chips and roughness have eaten into it, the same way for all kinds. Basalt columns are exact geometry instead, because a field would blunt their edges. A **heap** (`Heap.cs`, `Kinds/Piles.cs`) consists of single stones; see below.
3. `SurfaceNets` makes a fine closed surface from the field. Where the grid cannot tell what is connected, rock gives way to air, so every edge has exactly two triangles.
4. `Simplifier` reduces it, cheapest edge first. All levels come from one run, so they share most of their points.
5. `Dresser` adds normals, texture coordinates from the sides of a box, and colours.
6. `Exporter` writes the files.

## Heaps

Groups, stacks, scree, outcrops, dolmens and crystals are many closed, convex stones, each cut out of space by planes. That gives large flat faces and narrow light edges for a few dozen triangles, and stones that really rest on each other.

- Every stone brings its own coarser versions: with worn edges, with sharp ones, then with 20 and 8 corners.
- `Heap.At(budget)` finds the grain at which the budget is met: smaller stones go, larger ones get simpler. There is no other simplifying.
- Triangles inside another stone or in the ground stay in `Level.Solid` with `Mark.Hidden`, but are not drawn.
- `Heap.Drop` lets a stone fall until it rests on something. Strewn stones may only land on the bed: if they land on each other, they pile up into a tower. They lie along its slope.
- Stones look like what happened to them. `Cuts.Block` broke along cracks, `Cuts.Plate` split along layers, `Cuts.Rolled` was ground round by ice or water (points on an egg, shaded smooth, cheaper than planes).
- Stylized and low-poly heaps have fewer and larger stones (`Bold` and `Few` in `Piles.cs`), so the same seed gives another arrangement in each style.

## Ore

`Deposit.cs` splits a body into chunks, `Mining.cs` dresses them, `Kinds/Ore.cs` says what the body looks like.

- Points are spread through the body, with a layer of them just under its surface. Each of that layer has a mirror image outside. Every place belongs to its nearest point (a Voronoi diagram), and the regions of the inner points are the chunks. Halfway between a point and its mirror image runs the surface.
- So every face belongs to exactly two regions. Where both are chunks, both use the same triangles, one of them turned over. Where one is outside, the face is part of the surface. That is why there can be no gaps and why the surface is always closed.
- Corners are named after the four points they are equally far from, so chunks that share one get the same number for it. Everything after that (joining points that nearly touch, sinking the cracks, swelling the large faces) moves numbered points and cannot tear anything.
- Where regions meet at a blunt angle they would come to a horn far outside. More outer points cut it off.
- Level 0 is not simplified, so that the chunks can look exactly like it: their outer triangles are copied out of it. Only the broken sides are dressed anew, with more ore and without moss.
- Veins are planes through the whole body, so they go on through the chunks.
- `Deposit.Sound` checks every chunk, and another arrangement is tried if one is not closed.

## Hollows and light

A kind may say with `Shape.Lining` how deep a place is inside a hollow, measured before the rock was stretched to its size. `Dresser.Linings` cuts the triangles along that line. Those that are wholly inside are drawn only as lining; the rock below them is dropped. The border overlaps the rock a little and has a torn edge.

Only the exporter and the preview know about light. `Exporter.GlowOf` turns mineral and slider into it.

`Floats` and `Mined` kinds are `Whole`: finished underneath too, without a foot.

## Kinds by shape

`Towers.cs`: an outline turned around one or several upright axes (hoodoo, butte, dome, dripstone). `Shapes.cs`: those with a plan of their own. `Standing.cs`: cliffs; `Face` takes something to carve out of the middle, which is how windows and caves join normal pieces.

## A new kind

Write a `RockKind` in `Kinds/`, add it to `RockKind.All`, give it presets, run `badrocks thumbs`. The tests run over all kinds by themselves. If its shape should be walked through or on, add that to `PlayTests`.

## Decisions

- **Colour in vertices, not in textures.** One small texture set serves hundreds of rocks. Two things need more than that: moss, snow and veins have a cut-out skin for a crisp edge, and sandstone has its bands in the texture too, or the far levels would lose them.
- **No landmarks in textures.** Anything the eye can find again shows how often the picture repeats. Large cracks belong to the shape.
- **Beds have no lines on top.** The texture of sandstone is stretched there. Lines across a slab looked like sawn wood.
- **Cliffs have no backs**, unless asked for (`closed`). The closed shape is still made, for collision, shade and tests.
- **Arches are not designed.** The opening is a polygon with one more bite taken out, one leg is heavy and the other thin, and the skyline steps down. A smooth curve looked carved by hand.
- **Sizes are what the sliders say.** Wear takes something off, so the shape is stretched back afterwards.
- **Cliff ends.** The outline of an end comes from the family alone, never from the seed, width or budget. Its points are pinned while simplifying, the caps go on afterwards, and corners are bent last. Rim normals come from the outline only, otherwise a line would show at each joint.
- **`until` is measured, not guessed**, from the distance between the surfaces.
- **Four threads at most** (`Geo.Threads`), so that a batch leaves the computer usable.
- **No Noor Interchange.** Like the newer siblings it writes plain GLB with a JSON file.

## Known limits

- A chunk is one level of detail. Swap a deposit for its chunks only near the player.
- A deposit in a cave wall would have to be flatter. There is no kind for that yet.
- Heaps collide with every triangle of their stones. For a stone that should roll, export a boulder.
- With several extreme settings at once, a thin cliff can have a few slivers that shade oddly.
- Caves end inside their cliff piece. A tunnel system needs another tool.
