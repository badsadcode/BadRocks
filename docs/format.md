# What is in the files

Plain glTF 2.0 (GLB) without extensions. Metres, +Y up, right-handed, counter-clockwise faces. The origin is in the middle of the rock **at ground level**: put it on the terrain, and the foot below y = 0 disappears in it. Stalactites are the exception: their origin is at the ceiling, and they reach down from it.

| File | What |
|---|---|
| `name.glb` | the closest level |
| `name_lod1.glb` to `name_lod3.glb` | coarser levels; tiny rocks have fewer |
| `name_collision.glb` | the body for physics, without normals or materials |
| `badrocks_moss_<style>_*.png`, the same for `snow`, `vein`, `crystal`, `gravel` | shared by everything that has some |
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
- `until`: show this level up to this distance in metres. It is measured: at that distance the next level is off by about a pixel and a half, on a screen of 1080 lines with a view of 70 degrees. The last one says where the rock is about four pixels large.
- `collision.shape`: `convex` for loose rocks, which may also be moved; `surface` for formations that stand still.
- `ends`: cliff pieces only. To add a piece, put its first end on the last end of the one before, turned by `turn` degrees around Y. `_cliffs` in [check.gd](../godot/check.gd) does it.

The file also opens as a recipe, in the app and in the command line.

## Cliffs

Cliff pieces, windows and cave mouths fit each other. They have to have the same **family**, height, depth, rock type, style, and the same settings for shape and wear. Seed, width, corner and triangle budget may differ. Their ends then have the same points, normals and colours at every level of detail, so neighbours may show different levels.

### Open backs

A cliff piece is drawn without its back, its ends and its underside, because the ground and its neighbours hide them. That saves up to half of the triangles in the far levels. The collision body is always closed.

- A window has its back, because one looks through it. A cave is closed at the end and drawn from inside.
- For a cliff that stands free, or for the last piece of a row, switch on **Back and ends** (`--set closed=1`).
- Let these pieces cast shadows from both sides (in Godot: *Cast Shadow: Double-Sided*), or the sun shines through them from behind.

## Materials

The textures are nearly grey, with the same average brightness (0.62, linear) for all rocks. Colour, moss, snow and shade come from the vertex colours, multiplied with the texture; so a rock type needs one material however many rocks use it. Moss and snow have an edge of their own: the two nearest levels carry a second surface, a thin skin just above the rock, only where something grows. Its material is a cut-out (`alphaMode: MASK`): the alpha of its texture times that of its vertices decides where it is torn. All rocks share that texture too. It costs a second draw call on those levels; without moss and snow there is none. A rock with snow shows its moss only as colour. Farther levels show both as colour.

Three more things have materials that all rocks of a style share, on every level:

| Skin | What | Edge |
|---|---|---|
| `vein` | bands of a mineral, cut along their borders, just above the rock | cut-out |
| `crystal` | crystals and the inside of a geode, smooth and glossy | solid |
| `gravel` | the bed of scree, moraines and gravel patches | solid |

The mineral is only a vertex colour, so quartz and gold use the same material.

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
