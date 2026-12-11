# Asset audit and follow-up

The 28 November 2026 audit identified two missing models in the procedural room kit and flagged props, materials and first-person assets for review. The follow-up used the FBX files imported by Unity, the source generators and the historical 500-floor placement report. Level 0 triangle counts below were measured by reimporting both sets of FBX files in Blender 4.5 and summing the mesh loop triangles outside the LOD objects. Placement counts describe the original sample, which predates Guardaroba.

## Room kit

`arr_vasca` and `chi_occhio` had definitions and placements but no model or prefab. The laundry used the brown box in `RoomKits.Prop` for the tub. The theatre used the stone-coloured box from the same path for the Eye, and the sacrario used the annex fallback. The original report counted 138 tubs and 40 Eyes on the theatre stage. The Eye stays at the original wall anchors in both rooms.

| Prop | Finding and change | L0 triangles before → after |
| --- | --- | ---: |
| `arr_vasca` | Added a hollow porcelain laundry tub with rolled lip, feet, drain and taps. | — → 1,504 |
| `chi_occhio` | Added the cult's Eye as a brass relief with an iris, pupil and rays on a stone plaque. | — → 2,542 |
| `arr_divano` | Replaced the tufted sofa with an Art Deco frame, open lacquered arms, brass-tipped legs and a scalloped green velvet back. | 34,484 → 8,592 |
| `arr_poltrona` | The armchair has its own narrower shell with seven flutes and the same open lacquered frame. | 16,996 → 5,648 |
| `arr_carrello` | The old cases already had bands and the wheels had hubs. Added visible grips, buckles, corners and a separate tyre profile. | 5,016 → 6,372 |
| `arr_banco` | Rebuilt the counter with bowed wings, a thicker marble worktop and a focal marquetry panel created with GPT Image. The register and bell remain on the counter. | 4,640 → 6,290 |
| `arr_palma` | Rebuilt the crown with fuller green fronds and a ribbed planter with brass bands. Added LODs for the denser foliage. | 4,320 → 9,724 |
| `arr_letto` | Added a stepped headboard and footboard with brass trim, green velvet panels, a draped blanket and pillow seams. | 13,532 → 9,432 |
| `chi_pulpito` | The existing pulpit had a canopy and octagonal railing. Added recessed arches, mouldings and a book rest, and opened the rail at the back. | 1,078 → 2,592 |
| `chi_organo` | The old pipes had raised blocks in place of mouths and the console was a shelf. Added contrasting mouths, pipe feet, two manuals, stops and pedals. | 6,326 → 11,830 |
| `chi_confessionale` | The old confessional used flat slabs for curtains and hid its side grilles from the front. Added a front grille, draped fabric and a step. | 1,866 → 3,482 |
| `gu_gargoyle` | The original had ribs, claws and horns. Reworked the flat wing membranes, brows, muzzle and recessed eyes. | 4,320 → 8,012 |
| `chi_candelabro` | Removed the zero-triangle brass mesh and thickened the arms of the seven-candle fixture. | 3,726 → 3,726 |
| `chi_pala` | The stone frame and metal iris were already present. Added a radiating relief and iris detail. | 6,006 → 6,678 |
| `arr_orologio` | The body of the case hid the existing pendulum. Opened the case behind the glass. | 2,816 → 3,220 |
| `arr_pianoforte` | The existing piano had a stand and pedals. Refined the rim, lid support and pedal lyre. | 3,292 → 4,292 |
| `san_scialitica` | Added two side handles and an articulated arm to the surgical lamp. | 2,304 → 2,828 |
| `tea_faro` | The Fresnel lens, yoke and barn doors already existed. Added a visible metal reflector and pivot detail. | 1,384 → 1,900 |
| `gu_incudine` | Recessed the existing painted square into the steel face and modelled a step at the horn. | 1,262 → 1,730 |

The sofa, armchair, bed and potted palm now have three levels of detail using the [phase 5 thresholds](props-phase5.md). The sofa, armchair and bed together use 23,672 triangles at LOD 0, down from 65,012 in the original models. The palm uses 2,857 triangles at LOD 1 and 1,108 at LOD 2. The placement dimensions and colliders still come from `PropDefs`.

![The 19 props photographed after the first pass in Unity with the hotel lighting and torch](images/asset-audit-unity.jpg)

## Art Deco furniture

A second pass rebuilt five of the most visible hotel props after the initial detail changes proved subtle at room scale. The photos compare the first pass with the replacement models in Unity's test room, using the hotel lighting, the torch and a three-quarter view.

![Before and after for the reception counter, sofa, armchair, bed and palm](images/asset-audit-deco.jpg)

The counter's inlay is a single UV panel. The source image is the built-in GPT Image output at `Textures/Hotel/intarsio_banco_base.png` in the Unity project. `ReceptionInlay.mat` supplies the lacquer finish and the kit binds it to the `A_intarsio` role.

The built-in GPT Image prompt for the inlay was:

> Create an original 1930s Italian Art Deco marquetry panel as a flat, production-ready PBR base-color texture for the front of a reception counter in a gothic hotel video game. Output one wide landscape image, approximately 3:2 or 16:10, perfectly orthographic, centered and symmetrical, filled edge-to-edge by the inlay surface. A single rising sunburst fan, broad geometric sun rays in warm antique brass and ivory-toned burl, subtle stepped corners, against a deep petrol green lacquer ground. Keep the bold graphic hierarchy readable from across a dark room. Use the finish of physical inlaid wood and metal, softly timeworn with restrained detail. Use diffuse, even cross-polarized albedo lighting, with no scene or environment visible. No eye icon, text, lettering, labels, logo, perspective, drop shadows, glare, actual frame, surrounding countertop, or border. Keep the full fan visible with a modest dark green margin.

## Materials and first person

The [material quality pass](textures.md#material-quality-pass) later compared the tileable surfaces directly under Unity lighting and
selected GPT Image scans for twelve of the existing material sets.

The walnut, parquet, carpet, damask, leather and portal oak use their existing material roles. The updated maps retain the room palettes. Walnut has more directional pores and fewer repeating scratches. Parquet has board-specific wear, narrower tonal gaps and a slight cup. Carpet and damask retain their motifs with irregular edges and fibre relief. The portal grain varies by board.

Leather uses a GPT Image source at `modelli/hotel/materials/cuoio_scan.png`. The generator fits it to the existing colour target at 1024 square and uses the fine grain for the normal and smoothness maps. The Unity photo of `arr_carrello` shows the final material.

The sleeve already had a seam and an elbow patch in its texture generator. The updated tangent-space normal map gives the seam more relief and adds folds at the inside elbow. The mean adjacent-pixel difference of the red and green channels rose from 0.0015 to 0.0051. The cloth detail tile introduces small shifts and variations in the weave.

The white marble has visible veins in the base map. Comparing the contrast of a white slab to a black-and-white checkerboard combines different sources of contrast, so the existing Carrara remains the default. The monk's 512-pixel metal atlas covers the necklace, where the roughness and metallic response carry much of the detail. The theme enemies and the [phase 5 props](props-phase5.md) stay in their current roles.

The Turibolo has grain aligned separately on the upright stock, crosspiece and foregrip. The knife already had a crossguard and a diamond-section blade. The blade is now canted so its bevel appears from the side. The imported Salterio magazine measures 0.076 m across its axis and 0.160 m across its face. The flattened drum already has a hub and ribs, so the original stays in use.

## Replacement decision

The changes above repair the same silhouettes, service functions and close-up surfaces at the same placements. The new versions therefore use the existing asset IDs. Both missing IDs now resolve to models. The art changes leave the procedural placement rules and colliders intact. The old sofa and bed would add triangle cost in the same slots, and a table palm would need a separate placement role. The contrasting checkerboards already have distinct looks and continue to alternate as described in [textures.md](textures.md).

## Reproducing the assets

Run the existing Blender generators with `build` and the IDs in the table. The base hotel meshes come from `modelli/hotel/genera_arredi.py`, the bed and piano from `genera_arredi2.py`, the tub and lamps from `genera_arredi3.py`, and the Guardaroba props from `genera_arredi4.py`. Use `modelli/chiesa/genera_chiesa.py` for the church meshes. Copy the FBX outputs into the matching `Models/Arredi` or `Models/Chiesa` directory. `TorreBuilder.FillKit` reads those directories when building the scene and assigns the materials using their existing roles.

Use `--solo` in `modelli/hotel/genera_texture.py` for walnut, damask, carpet and leather, and in `genera_texture_chiesa.py` for parquet and oak. `genera_braccia.py -- manica` produces the sleeve UV data that `genera_texture_braccia.py manica dettaglio` uses. Use `modelli/armi/genera_armi.py -- bake tu_turibolo kn_coltello`, followed by `modelli/armi/pack_tex.py` and `ArmiImport.Run` for the two weapon atlases.

The built-in GPT Image prompt for the leather was:

> Generate a square photorealistic PBR base-color material tile for a Unity game. Full-bleed orthographic close-up of aged dark chestnut-brown full-grain leather used on 1930s hotel luggage. The surface has small soft irregular pores with subtly rubbed chestnut patches and a few very fine shallow marks, at a scale consistent with a 30 cm swatch. Diffuse cross-polarized scan appearance with even neutral illumination and no directional highlights, shadows, gradients, baked ambient occlusion, folds, seams, borders, stitching, letters, or objects. Restrained low-contrast texture suitable for a dimly lit hotel. Make the texture seamless across both pairs of opposite edges and avoid any large recognizable repeat. Output one square image showing only the leather material.

## Verification

Unity 6000.6.7f1 imported both updated weapon atlases and built the room kit with 64 registered props. The two new prefabs had valid meshes. Reimporting the knife and Turibolo in Blender confirmed that their existing anchor positions matched the original FBX files. `PropShots` rendered two angles of all 19 changed props and a closer view of the final leather. On the second pass Unity verified the inlay texture and three LODs on the sofa, armchair, bed and palm, and photographed all five replacements. These captures use the hotel lighting and materials in the editor's test room. Frame timing and a playthrough remain unmeasured.
