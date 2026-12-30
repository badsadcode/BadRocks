# Kinds of rock

![Every kind, realistic](images/kinds_realistic.png)

All of these are made. The pictures show them in this order, row by row; there is one in [low-poly](images/kinds_lowpoly.png) too. The name in brackets is what the command line and recipes call it. Presets are kinds with other settings.

## Loose

| Kind | What it is |
|---|---|
| Boulder (`boulder`) | A single large rock. Presets: glacial erratic, tide-worn rock, bubbly lava, obsidian, quartz and gold veins |
| River cobble (`cobble`) | Fist to head size, rolled smooth |
| Slab (`slab`) | A flat piece split along a layer |
| Boulder group (`boulder_group`) | Large boulders that lean on each other, with smaller ones around |
| Rock cluster (`rock_cluster`) | Pointed rocks close together, like a small mountain range |
| Cracked rock (`cracked_rock`) | One rock that frost has split into blocks, still in place |
| Leaning rock (`leaning_rock`) | A long block that has tipped over and rests on others |
| Slab stack (`slab_stack`) | Flat pieces on top of each other |
| Jagged rocks (`jagged_rocks`) | Sharp, tilted teeth, freshly broken by frost |
| Gravel (`gravel`) | A flat patch of pebbles, to lay beside others |
| Scree, talus (`scree`) | The slope of broken stones under a cliff. Scree is the small stuff, talus the large blocks. Clinker lava (aa) is a preset too |
| Moraine (`moraine`) | The ridge of mixed rubble that a glacier pushed up and left |
| Concretion (`concretion`) | A nearly perfect stone ball that grew inside softer rock, such as the Moeraki Boulders |

## Standing

| Kind | What it is |
|---|---|
| Cliff piece (`cliff`) | Part of a rock face, with straight pieces and corners that join |
| Outcrop (`outcrop`) | Bedrock that breaks through the ground in blocky steps |
| Tor (`tor`) | A pile of rounded granite blocks on a hilltop, left when the softer rock around them went |
| Balanced rock (`balanced_rock`) | A huge boulder on one or two small ones |
| Stacked formation (`stacked_rock`) | Large stones balanced on top of each other |
| Spire, pinnacle (`spire`) | A bundle of pillars that rises to one point |
| Hoodoo (`hoodoo`) | A thin column with a hard cap that keeps the rain off it |
| Mushroom rock (`mushroom_rock`) | Wide top, narrow foot, worn by blown sand |
| Butte, mesa (`butte`) | Flat-topped hills with cliffs around. A mesa is wider than it is high, a butte higher than it is wide |
| Inselberg, bornhardt (`inselberg`) | A smooth stone dome alone in a plain, such as the Sugarloaf |
| Yardang (`yardang`) | A long, streamlined ridge cut by the wind, like an upturned boat |
| Karst tower (`karst_tower`) | A steep, green limestone hill, as in Guilin or Ha Long Bay |

## Openings

| Kind | What it is |
|---|---|
| Stone arch (`arch`) | A fin of rock with a hole worn through |
| Natural bridge (`natural_bridge`) | Like an arch, but cut by a river and flat enough to cross |
| Window (`cliff_window`) | A cliff piece with a hole high up |
| Cave mouth, sea cave (`sea_cave`) | A cliff piece with a cave at its foot |

## Coast

| Kind | What it is |
|---|---|
| Sea stack (`sea_stack`) | A tower that the sea has cut off |
| Sea arch | An arch with its feet in the water: a preset of the arch |
| Wave-cut shelf (`wave_shelf`) | The flat step that waves leave at the foot of a cliff |

## Volcanic

| Kind | What it is |
|---|---|
| Basalt columns (`basalt_columns`) | Lava that shrank into columns as it cooled |
| Pillow lava (`pillow_lava`) | Round cushions, from lava that ran into water |
| Ropy lava, pahoehoe (`lava_flow`) | A tongue of lava whose skin was pushed into ropes |
| Obsidian | Black volcanic glass that breaks in curved shells: a rock type, for every kind |

## Caves and minerals

| Kind | What it is |
|---|---|
| Stalactite, stalagmite, column (`stalactite`, `stalagmite`, `cave_column`) | Hanging, standing, and grown together |
| Flowstone (`flowstone`) | Stone curtains where water ran down a wall |
| Crystals (`crystals`) | Clusters of prisms, in sixteen minerals |
| Geode (`geode`) | A plain stone, hollow and full of crystals |
| Mineral vein | A band of quartz, gold or ore: a setting of all kinds that are not made of single stones |
| Tufa tower (`tufa_tower`) | A lumpy chimney that grew under a salt lake |
| Travertine terraces (`travertine`) | Steps of shallow pools, as at Pamukkale |

## Ore

| Kind | What it is |
|---|---|
| Ore deposit (`ore_deposit`) | A large body of rock with ore in it, mostly under the ground, that comes apart in chunks. Presets: `copper_deposit`, `tin_deposit`, `iron_deposit`, `silver_deposit`, `coal_deposit`, `salt_deposit`, `gold_deposit` |

Any mineral and any rock type go together. **Showing** says how much of it is above the ground; at 0 nothing is. **Chunk size** is that of the pieces in metres.

## Alien

Formations that no wind, water or frost on Earth would make.

| Kind | What it is |
|---|---|
| Meteorite (`meteorite`) | A dark crust with hollows like thumbprints |
| Impact crater (`crater`) | A ring wall with a hill in the middle, for flat ground |
| Jagged monolith (`monolith`) | Tall blades of rock grown together, leaning, with splintered tops |
| Splintered claws (`splinter_claws`) | Broad, fibrous blades that curl over and end in splinters |
| Ribbed arch (`ribbed_arch`) | A huge arch with one heavy foot, eaten into oval hollows |
| Canopy rock (`canopy_rock`) | Trunks that spread into one wide roof; one can walk under it |
| Claw rocks (`claw_rocks`) | Long, curved horns that bend the same way |
| Twisted spire (`twisted_spire`) | A ribbed tower that winds around itself |
| Plate tower (`plate_tower`) | Wide plates on a thin stem |
| Stone rings (`stone_rings`) | Loops of rock standing on end; one can walk through the largest |
| Hive rock (`hive_rock`) | A dome full of round holes, lined with a mineral that shines |
| Branching rock (`branching_rock`) | Grown like a coral or a leafless tree |
| Glowing vents (`vent_rocks`) | Chimneys with something shining inside |
| Stone bloom (`stone_bloom`) | Petals of rock around a shining core |
| Floating rock (`floating_rock`) | Flat on top, roots of stone below, finished on every side |
| Step crystals (`step_crystals`) | Cubes with stairs leading into them, in the colours of bismuth |

**Rock types** of the same world: umbral stone (plum), rust stone (red), viridian (blue-green) and bone stone (pale). Every other kind can be made of them too, so there are alien boulders, cliffs, arches and hoodoos, and these formations can be made of granite.

**Minerals**: lumenite (teal), emberite (amber), voltite (violet), xenite (green) and bismuth. **Glow** lets any mineral shine, in veins, crystals and hollows. It is 0 unless a preset or kind says otherwise. **Night** in the app, or `--night`, shows it.

## Surfaces

| Kind | What it is |
|---|---|
| Flagstones (`flagstones`) | Thin slabs lying side by side |
| Limestone pavement (`limestone_pavement`) | Flat blocks (clints) between deep gaps (grikes) |
| Honeycomb weathering (tafoni) | Rounded hollows that salt makes: the setting **Pits** |
| Moss, lichen, snow, wetness, tide line | Settings of all kinds |

## Set by people

| Kind | What it is |
|---|---|
| Standing stone, menhir (`standing_stone`) | A rough stone put on end. BadProps has a carved rune stone; this is the plain one |
| Dolmen (`dolmen`) | A stone table: a burial chamber without its mound |
| Cairn (`cairn`) | A heap of stones that marks a path or a grave |
| Dry stone wall | Not here: BadVillages makes them |
