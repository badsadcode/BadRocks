# What is in the files

Plain glTF 2.0 (GLB). Only light brighter than white uses an extension, `KHR_materials_emissive_strength`, and loaders that do not know it still show the light, only dimmer. Metres, +Y up, right-handed, counter-clockwise faces. The origin is in the middle of the rock **at ground level**: put it on the terrain, and the foot below y = 0 disappears in it. Stalactites are the exception: their origin is at the ceiling, and they reach down from it. A floating rock has its origin below its lowest point and nothing in the ground.

| File | What |
|---|---|
| `name.glb` | the closest level |
| `name_lod1.glb` to `name_lod3.glb` | coarser levels; tiny rocks have fewer |
| `name_collision.glb` | the body for physics, without normals or materials |
| `badrocks_moss_<style>_*.png`, the same for `snow`, `vein`, `lining`, `crystal`, `gravel` | shared by everything that has some |
| `name_chunks.glb`, `name_lumps.glb`, and the same with `_collision` | ore only: what it breaks into |
| `name.rock.json` | everything a program wants to know, and the recipe |
| `badrocks_<type>_<style>_color.png`, `_normal.png`, `_surface.png` | shared by all rocks of that type and style |

`--inside` copies the textures into each GLB file. `--godot` also puts the body into `name.glb` as a node that Godot turns into a static body.

## name.rock.json

```json
{
  "format": "badrocks/1",
  "rock": { "kind": "cliff", "type": "limestone", "style": "realistic", "buried": 2.3, "fitsSlope": 25 },
  "levels": [ { "model": "name.glb", "triangles": 950, "skins": { "moss": 52 }, "error": 0.03, "until": 25 } ],
  "bounds": { "min": [-4, -2.3, -1.8], "max": [4, 6, 1.6] },
  "recipe": { },
  "collision": { "model": "name_collision.glb", "shape": "surface", "triangles": 372 },
  "ends": [ { "at": [-4, 0, 0], "turn": 0 }, { "at": [4, 0, 0], "turn": 0 } ]
}
```

- `triangles`: all that is drawn, `skins` included.
- `skins`: the parts with a material of their own, in the order of the surfaces after the first, each with its triangles.
- `hangs`: only there, and `true`, if the origin is at the ceiling.
- `floats`: only there, and `true`, if the rock hangs in the air. Place it at any height.
- `glow`: only there if something shines; see below.
- `until`: show this level up to this distance in metres. It is measured: at that distance the next level is off by about a pixel and a half, on a screen of 1080 lines with a view of 70 degrees. The last one says where the rock is about four pixels large.
- `collision.shape`: `convex` for loose rocks, which may also be moved; `surface` for formations that stand still.
- `ends`: cliff pieces only. To add a piece, put its first end on the last end of the one before, turned by `turn` degrees around Y. `_cliffs` in [check.gd](../godot/check.gd) does it.

The file also opens as a recipe, in the app and in the command line.

## Ore

A deposit is an ordinary rock file first: one mesh with coarser levels, its origin at ground level, `rock.buried` metres of it below. Placed like any other rock it lies as deep as it should. It is finished underneath too, because players dig it free. The chunks are only needed once somebody starts mining.

```json
"deposit": { "mineral": "copper", "height": 5, "showing": 0.22, "buried": 3.9 },
"chunks": {
  "model": "name_chunks.glb", "triangles": 4785, "collision": "name_chunks_collision.glb",
  "pieces": [ { "node": "chunk_00", "at": [1.2, -0.8, 0.4], "volume": 3.6, "ore": 0.41, "triangles": 180, "touches": [3, 7, 12] } ]
},
"lumps": { "model": "name_lumps.glb", "triangles": 540, "collision": "name_lumps_collision.glb", "pieces": [ { "node": "lump_00", "at": [-0.75, 0, 0], "volume": 0.001, "ore": 0.6, "triangles": 130 } ] }
```

- `height` is that of the whole body, `showing` the share of it above the ground. If `showing` is 0, its top is 0.4 m under the ground.
- To start mining, put the chunk file exactly where the deposit is and hide the deposit and its body. Nothing changes to the eye: the chunks have the same points, normals, colours and textures as level 0. If a coarser level is showing, swap at a distance where level 0 would show.
- Each chunk is a node at `at`, where its weight is, with a closed mesh. The sides where it breaks off are the same faces as those of its neighbours, so nothing shines through and nothing shows until one is gone.
- Its body has the same node name in the collision file, or is a child of the mesh with `--godot`. It is convex and 3 % smaller than the chunk, so that neighbours do not push each other.
- `volume` is in cubic metres, `ore` the share that is ore, from 0 to 1: good for deciding how much a chunk yields. A few chunks can have nearly none.
- `touches` are the numbers of the neighbours. Chunks that are no longer connected to one that lies in the ground can fall.
- `lumps` are small pieces to pick up, 15 to 30 cm large. They lie side by side in their file, so ignore `at` when you use one.

## Cliffs

Cliff pieces, windows and cave mouths fit each other. They have to have the same **family**, height, depth, rock type, style, and the same settings for shape and wear. Seed, width, corner and triangle budget may differ. Their ends then have the same points, normals and colours at every level of detail, so neighbours may show different levels.

### Open backs

A cliff piece is drawn without its back, its ends and its underside, because the ground and its neighbours hide them. That saves up to half of the triangles in the far levels. The collision body is always closed.

- A window has its back, because one looks through it. A cave is closed at the end and drawn from inside.
- For a cliff that stands free, or for the last piece of a row, switch on **Back and ends** (`--set closed=1`).
- Let these pieces cast shadows from both sides (in Godot: *Cast Shadow: Double-Sided*), or the sun shines through them from behind.

## Materials

The textures are nearly grey, with the same average brightness (0.62, linear) for all rocks. Colour, moss, snow and shade come from the vertex colours, multiplied with the texture; so a rock type needs one material however many rocks use it. Moss and snow have an edge of their own: the two nearest levels carry a second surface, a thin skin just above the rock, only where something grows. Its material is a cut-out (`alphaMode: MASK`): the alpha of its texture times that of its vertices decides where it is torn. All rocks share that texture too. It costs a second draw call on those levels; without moss and snow there is none. A rock with snow shows its moss only as colour. Farther levels show both as colour.

Four more things have materials that all rocks of a style share, on every level:

| Skin | What | Edge |
|---|---|---|
| `vein` | bands of a mineral, ore included, cut along their borders, just above the rock | cut-out |
| `lining` | the inside of a hollow; only its border overlaps the rock, deeper in the rock below it is left out | cut-out |
| `crystal` | crystals and the inside of a geode, smooth and glossy | solid |
| `gravel` | the bed of scree, moraines and gravel patches | solid |

The mineral is only a vertex colour, so quartz and gold use the same material. Unless it glows:

### Glow

With **Glow** above 0, `vein`, `lining` and `crystal` shine by themselves, in the colour of light that belongs to the mineral. That colour is in the material, so there is one for each mineral and each of five steps of brightness (`..._lumenite_glow60`). The textures stay shared.

A glowing material does not light anything around it. If the ground and walls should catch the light, put a lamp there; the JSON says where:

```json
"glow": { "mineral": "lumenite", "color": [0.036, 1, 0.8], "strength": 1.2, "at": [0.1, 2.2, 0], "area": 3.4 }
```

`color` is linear, `at` is the middle of all that shines, `area` how much of it there is in square metres.

Rolled, dripped and molten kinds (cobbles, stone balls, dripstone, lava, travertine) have their own stylized textures (`badrocks_<type>_rolled_stylized_*`), without chips.

Low-poly rocks share one material without textures.

Wetness is the only other difference: it lowers the roughness factor in four steps, and each step is a material of its own.

One set takes about 4 MB of video memory at 1024 pixels, compressed and with mipmaps.

## Many rocks

Gravel, scree and moraines are patches that are made to overlap each other.

A handful of seeds per kind, turned and scaled a little, is enough for a landscape. Draw each one as instances (`MultiMesh` in Godot), a set per level.

## Batch files

```json
{
  "out": "rocks",
  "rocks": [
    { "kind": "boulder", "rock": "granite", "style": "stylized", "count": 5, "seed": 1, "name": "Mossy", "set": { "moss": 0.5, "height": 2 } }
  ]
}
```

Only `kind` is needed; a preset such as `desert_arch` works there too. `badrocks settings <kind>` lists what `set` understands.
