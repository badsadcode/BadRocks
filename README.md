# BadRocks

Makes rocks for games: 64 kinds, from cobbles, scree and balanced rocks to cliffs with caves, natural bridges, lava, dripstone, crystals, dolmens and ore to mine to the formations of an alien planet. From twelve rock types, in a realistic, a stylized and a low-poly style. The same recipe always gives the same rock.

![Every kind, stylized](docs/images/kinds.png)

- **Cheap.** Half of the kinds take at most 1150 triangles close up in the realistic style, 680 stylized and 330 low-poly. The extremes are a realistic cobble with 130 and a large, overgrown karst tower with 2850; bodies of ore take 2000 to 5000, because they are finished on every side. Up to three coarser levels follow. One material, and another one for each of moss or snow, veins, linings, crystals and gravel. All rocks of one type and style share three small textures.
- **Ready to place.** The origin is on the ground, and the foot goes deep enough for the slope you ask for.
- **Solid.** Closed surfaces with normals pointing out. Loose rocks get a convex body, formations one to walk on and through.
- **Cliffs that fit.** Pieces of one family, those with a window or a cave included, meet without a gap or a line, at every level of detail, with corners of any angle.

- **Ore to dig for.** Large deposits of copper, tin, iron, silver, coal, salt or gold lie mostly under the ground. They break into chunks that fit each other exactly, and come with small lumps to pick up.

- **Not only Earth.** Jagged monoliths, splintered claws, stone rings, hives, floating rocks and more, four alien rock types, and minerals that glow in the exported files, if you want them to.

![Alien formations by day and by night](docs/images/alien.png)

![Deposits dug free, as they lie in the ground, and in chunks](docs/images/ore.png)

![Six arches and six sea stacks that differ only in their seeds](docs/images/seeds.png)

![Cliff pieces with different seeds, widths and corners](docs/images/cliff.png)

## Use

Needs the .NET 10 SDK.

```powershell
dotnet run --project src/BadRocks.App -c Release
```

Pick a rock at the left, change its rock type and style, drag sliders, press **Export GLB**. **Five seeds** shows a row of relatives; cliff pieces stand joined there.

The command line does the same for many rocks at once:

```powershell
dotnet run --project src/BadRocks.Cli -c Release -- make boulder --rock basalt --style stylized --count 5 --set moss=0.4 --out rocks
dotnet run --project src/BadRocks.Cli -c Release -- batch godot/check.json --godot --out rocks
dotnet run --project src/BadRocks.Cli -c Release -- help
```

## More

- [docs/kinds.md](docs/kinds.md): every kind of rock and what it is
- [docs/format.md](docs/format.md): what is in the exported files, and how a game should use them
- [docs/design.md](docs/design.md): how it works inside, and why

## Tests

```powershell
dotnet test
```

They take about eight minutes. For everyday work, `$env:BADROCKS_QUICK = 1` runs the same checks over fewer rocks in about a minute and a half. `godot/` holds a second check that loads real exports in Godot 4.8 and sends a person through the arches, into the caves along the cliffs, and takes deposits apart; `godot/check.gd` says how to run it.
