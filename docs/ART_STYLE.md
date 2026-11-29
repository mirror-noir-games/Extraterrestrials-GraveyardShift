# Art style guide

One look for every piece of pixel art in Graveyard Shift: map, buildings, characters, aliens, effects and UI.
A fine pixel grid with a lot of detail per object, like Graveyard Keeper.

## The grid

| | Value |
|---|---|
| Game resolution | **960×540** art pixels (Pixel Perfect Camera reference resolution), 60×34 cells visible |
| Standard screen | **1920×1080**: one art pixel is exactly 2×2 screen pixels (4×4 at 4K) |
| Tile | 16×16 px, 16 Pixels Per Unit, on every sprite |
| Sprite scale in the scene | always 1. Never scale a sprite up: a 2× sprite has pixels twice the size of everything else |
| Wide screens | 16:9 to 32:9: the view stays 540 tall and gets wider (1280×540 at 21:9, 1920×540 at 32:9) |
| Co-op split screen | each half is half the view at the same pixel size (480×540 at 16:9, 960×540 at 32:9) |

At 1440p the scale is 2.67 (uneven); that's accepted, like Graveyard Keeper.

## Sizes

Sizes are the canvas; the drawn body is a bit smaller. All face **east** (the game rotates them).

| What | Canvas | Drawn | Notes |
|---|---|---|---|
| Marine, colonist | 32×32 | about 24–28 px | about 1.7 cells; 54 px on a 1080p screen. Marines hold no gun: the gun in hand is its own sprite |
| Gun in hand (`gun_<weapon>`) | cropped, 24–28 px long | 8–12 px tall | pointing right, drawn from the side so each weapon reads; on the body at `NightSceneBuilder.GunGrip` |
| Sprinter, Hopper, Drooler | 32×32 | 22–27 px | |
| Crawler | 32×32 | 16–20 px | |
| Grabber | 32×32 or 40×40 | about 28 px | |
| Bruiser | 48×48 | 40–44 px | |
| Buildings | their footprint in cells × 16 | fills the footprint | e.g. barracks 160×96 (10×6 cells), shelter 96×96 |
| Props (crates, barrels, lamps) | 16×16 or 32×32 | | |
| Effects (muzzle flash, blood, acid) | 16–48 | | same pixel size, no smooth scaling |

Units are sized against the map, not the screen. PixelLab Pro fills the canvas, so the canvas sets the size:
generate a Bruiser at 48, not 64.

## How it's drawn

- **View (hard requirement):** high top-down, seen straight from above. Roofs, helmets, backs and carapaces only:
  never a wall, a facade with windows or doors, a face, or a head in profile. Reject any generated candidate that
  shows one, however good it looks otherwise. Legs splay out to both sides symmetrically. Round tanks are flat
  circles, with no side band.
- **Outline:** 1 px, dark (`#121416`), on characters, aliens, props and the outer edge of buildings. Ground tiles
  have none.
- **Light:** from the top-left. Shade each material with 3–5 tones; highlights on the top-left edges, shadow on
  the bottom-right.
- **Detail:** about one readable feature every 4–6 px (vents, rivets, plates, straps). Big flat areas get grime,
  rust and wear, as on the PALands ground.
- **Colour:** everything is snapped to the shared palette (below). Muted, dark and gritty; strong colour is kept
  for signals: fire and muzzle flashes (orange/yellow), acid and Drooler sacs (green), alien eyes, the medic cross,
  hazard stripes.
- **Readability:** marines read as olive with a lighter helmet; aliens are darker than the ground and carry a glow
  (eyes) so they read at night. There are no markers on the map: the controlled marine shows on its squad card,
  and co-op players get a coloured disc.

## The palette

`Tools/Art/palette.png` / `palette.hex`, 72 colours: 36 taken from the art in the game (mostly the PALands
ground and props, which cover most of the screen and can't be repainted) and fixed ramps for outline, fire, acid,
alien violet, marine olive, steel and glass, chitin and rust, medic green and light.

```
python3 Tools/Art/palette.py build              # rebuild it from the game's art
python3 Tools/Art/palette.py apply in.png out.png   # snap a sprite to it
python3 Tools/Art/palette.py audit              # how far each game sprite is off it
```

Snapping uses perceptual (CIELAB) distance, so a green cross stays green instead of turning grey.

Kept off the palette: the portraits (snapping turns skin tones yellow-green), the title, ending and story
pictures, the day-shift wall backdrop and the studio logo.

## Making new art (PixelLab)

1. Generate sprites with PixelLab Pro (`Tools/Art/generate_pro.py`) at the canvas size above, with a top-down reference
   image (an existing sprite, scaled to the canvas) and the usage "camera angle and layout reference only".
   The prompt ends with the shared style text:
   *seen from directly above (true top-down, no side faces visible), detailed hi-res pixel art like a modern indie
   game, crisp 1px dark outline, rich shading with 4-5 tones per colour, light from the top-left, muted gritty
   sci-fi colours*.
   Tiles and UI go through `Tools/Art/pixellab_job.py <endpoint> <request.json> <name> --palette`, which locks
   the output to the palette (`--palette=<file.hex>` for a part of it).
2. Pick one (strictly top-down, see above), snap it to the palette (`palette.py apply`), clean it up in Aseprite if needed.
3. Put it in `Assets/Art/Sprites/` (16 PPU, Point, no compression, no mipmaps).

Picks are listed in `Tools/Art/clean_sprites.py`, which copies them into the game and snaps them to the palette.

For buildings, the reference that keeps them roof-only and on the same footprint is a plain roof silhouette plus
an existing top-down building for style, with the usage "first image: footprint and camera angle (roof only, no
walls); second image: style".

## Ground

- The ground is PALands 16×16: at 960×540 its pixels are the same size as everything else.
- PALands' 32×32 folders are **not** more detailed: they're the 16×16 art scaled exactly 2× (every 2×2 block is one
  colour). Using them would double the ground's pixel size. Don't.
- The fence, gate, crate and road tiles are our own (`draw_map_tiles.py`), snapped to the palette; their mesh and
  shadows keep their transparency.
- Ground requests to PixelLab use only the earthy part of the palette (no steel blue, violet or acid), or concrete
  comes out blue. With the default `outline` guide mode every tile gets a dark frame; use `segmentation`.

## UI

- UI pixel art is drawn at the **game's pixel size**: 2 reference units per art pixel (`UiPixels.Size`), so 2
  screen pixels at 1080p and 4 at 4K, like the map. The frames (`ui15_*`) have their 9-slice borders in `UiBorders`
  (NightSceneBuilder), and HUD layouts are in a 3-unit pixel (`LayoutPx`). The weapon panel is a plain info plate
  with the icon backing in its slot.
- Portraits and the weapon icons are 48 px.
- HUD icons (shelter cross, power bolt, radio speaker) are drawn at the UI pixel size with a dark outline.
- Text: Press Start 2P at multiples of 16 px (16 for body, 32 for titles and buttons), so a font pixel is 1 or 2
  art pixels.
- Frames are 9-sliced. Generate them with PixelLab Pro from an existing frame scaled to the new canvas as a layout
  reference, and ask for "blank, NO text, NO icons", or PixelLab bakes labels and screens into them. Pro draws them
  smaller than the canvas, so they're cropped and their borders measured; frames drawn open in the middle get a dark
  screen filled in (`FILLED` in `clean_sprites.py`). Reject candidates with see-through holes in the frame.

## Aliens

Each type has four looks (`<id>`, `<id>_2` to `_4`) picked at random on spawn, each with its own move and bite (or
carry) animation from `Tools/Art/animate.py`. Glowing pixels are exactly the palette's yellow and fire colours and
the brightest acid greens (`GLOW` in `clean_sprites.py`); a look without any gets two yellow eye pixels painted on
its head.

## Pictures

- **Title picture:** a 640×180 (32:9) scene in the style of the ending pictures, at deep night in the rain: the
  marines stand inside the colony behind the closed gate, shining flashlights out through the fence at aliens
  creeping up in the foreground, with clouds over the sky, a haze behind the fence, fog banks along the ground (the
  aliens' eyes glow through), and rain streaks lit in the beams. The action is in its middle 16:9; narrower screens
  crop the sides. The itch.io cover is cut from its middle.
- **Ending and story pictures** (3 ending, the story's in `Assets/Resources/Story/`): painted illustrations, not
  pixel-grid art in the map, so not top-down.

## Colony dressing

- **Props** come from PixelLab Pro with a reference made of top-down props (`Tools/Art/init/ref_colony_props_2.png`)
  and prompts that ask for the top surface only (no front panel, doors or sides). A kind can have several variants;
  they're padded to one size (`clean_sprites.py` `PROPS`), so any of them fits the spot.
- **Glows are light, not art**: lit windows and indicator lights are the roof's own glass and lamp pixels recoloured to
  warm palette tones (`building_glow.py`); beacons, chase lights and moths are tiny palette dots. They're drawn unlit,
  at 60% for windows.
- **Smoke** is faint (about 20% opacity); a hurt generator's at most 50%.
- **No decals:** PixelLab decals come on square concrete patches, which show as tiles on our floor. Teal stains read
  as alien acid and are out.
