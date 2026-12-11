# Track models: the rider and the bikes drawn in Blender

The track mode ([Track racing](../game/track-mode.md)) first drew its bikes and its rider by code: lofted shapes with a rounded section, a tube for every limb. They were judged, by the maintainer, to look "made
of Roblox" and not like a modern game. This page is about the way out: the models are drawn in **Blender** (a script for every model, headless, no hand editing), exported as FBX into
`godot/DesertPrototype/assets/Moto/` and read by the game at run time. They are shaped and shaded better than the code-built ones; they are **not photographic**, and the page says what is
and is not measured.

## What exists

| Model | Generator | File | Read by |
|---|---|---|---|
| the rider (torso, hump, helmet in five parts, two arms with an elbow and a shoulder protector, two legs with a knee cup and a knee slider, two gloves, two boots with a sole, straps and an ankle shell) | `modelli/moto/rider.py` (shapes), `modelli/moto/genera_moto.py` (materials, previews, export) | `Resources/Moto/pilota.fbx` | `Scripts/Pista/PistaRiderModel.cs` |
| the bikes: superbike, narrow-bodied supersport and naked roadster | `modelli/moto/bike.py` (chassis and bodywork), `modelli/moto/genera_moto.py` (previews, export) | `Resources/Moto/moto0.fbx`, `moto1.fbx`, `moto2.fbx` | `Scripts/Pista/PistaBikeModel.cs` |

Without a file (a build that lacks it) `PistaBikeMesh` keeps drawing that bike or that rider by code, so nothing depends on the models being there (`PistaRiderModel.Disabled` and `PistaBikeModel.Disabled` force the old
ones for a comparison).

## Making and exporting

From `modelli/moto`, with Blender 4.5 (one at a time: each one wants every core; none while a timed test runs):

```powershell
blender -b -P genera_moto.py -- pilota            # the rider on a rough mock of the bike, five views -> render/pilota_*.png (git-ignored)
blender -b -P genera_moto.py -- export_pilota     # the FBX into Resources/Moto (the .blend of the run is in work/, git-ignored)
blender -b -P genera_moto.py -- moto 0 lato tre_quarti dietro_alto   # bike 0 (style 0, 1 or 2) with its rider, the views named -> render/moto0_*.png
blender -b -P genera_moto.py -- moto 2 --solo tre_quarti             # the roadster alone, without number boards -> render/moto2_solo_*.png
blender -b -P genera_moto.py -- export_moto 0     # the FBX of that style into Resources/Moto
```

After an export the game has to import the file again: a full build (`BuildPlayer.Windows`, not `-scriptsOnly`) or the editor does it; a change of the generator that is not followed by an import is not seen.

`geom.py` holds what every model shares: the axes, the constants of the bike, the tube (`tube`), the loft (`loft3d`), smoothing, decimation, the FBX export (which also rewrites the absolute path of the
`.blend` that the exporter writes into the file: the repository is public, `modelli/personaggi/scrub_fbx.py`) and the occlusion baker (`bake_ao`: the bikes and the rider use it). The weapons' hard-surface kit
(`modelli/armi/kit.py`: box, prism, lathe, loft, sweep, rod, boolean cuts) is loaded by `geom.load_armikit()` with its weapon offset switched off, for the models that need hard edges.

**Axes.** The author's axes are x right, y forward, z up, in metres, the bike standing on z = 0 with the middle of its wheelbase at y = 0. The FBX goes out with forward -Z and up Y. Unity's importer then
leaves the conversion in the nodes (a turn of 90 degrees about x) and the vertices in the frame of Blender, x right, y forward, **z down**, so a shader that reads the position of a pixel would see the model on its
side. `Editor/PistaModelPostprocessor.cs` turns the vertices and the normals instead and leaves the nodes with a position only: the mesh of every piece is in the frame of the game (x right, y up, z forward)
round the origin of its node, and the Unity position of a point (x, y, z) of the Blender file is (x, z, y). It also sets the importer (scale 1, readable meshes, imported normals, no tangents, no animation, no
camera or light), and its `GetVersion()` is raised when it changes what it does, so that Unity imports the models again. It only straightens the nodes that hold a mesh: a file must not have an empty as the parent of
its pieces (see the traps).

**What the game and the file agree on.** The constants live twice, in `modelli/moto/geom.py` and in `Scripts/Pista/PistaBikeMesh.cs`, and must say the same thing:

| | value | where it matters |
|---|---|---|
| wheel radius, wheelbase | 0.31 m, 1.40 m | the axles at y = +-0.70, z = 0.31 |
| rake, trail of the steering axis | 24 degrees, 0.64 m from the front axle to the head | the head at (0, 0.440, 0.895) |
| swing arm pivot | (0, -0.30, 0.45) | the rear swing |
| grips | right (0.30, 0.40, 0.905) with clip-ons, (0.30, 0.34, 1.00) on the naked bike | the hands of the rider |
| foot pegs | (+-0.24, -0.22, 0.40) | the feet of the rider |
| hip of the rider | (0, -0.34, 0.945) in the file, `PistaBikeRig.hipBase` in the game | the torso and the legs |
| number plates | nose and tail sides on the painted surface, naked flyscreen (0, 0.539, 1.139), tail end (0, -1.011, 0.853) | curved decals on the imported body and physical mounts for the flyscreen and tail-end plates |

## The bikes

A bike is one **Gun** of the weapons' kit (primitives drawn in a part and a role) built by `bike.py`: the shared running gear (wheels, fork, swing arm, engine, exhaust), the frame and the bodywork of
each style. A **part** is an object of the file with its origin at the pivot of the node of the game's rig that moves it, a **role** is the name of a material, which the game turns into one of its own. The parts
leave the file flat (no parent, no empty): `stage_export_moto` unparents them before the export.

| Part | Pivot | Moves with | Holds |
|---|---|---|---|
| `body` | the origin | the whole bike (it leans and pitches) | frame, engine, exhaust, fairing and belly, tank, seat, seat cowl, lights, fairing mirrors |
| `screen` | the origin | the body on the faired bikes, the steering on the roadster; hidden in the first-person view | the windscreen |
| `needle` | the dial spindle | the body on the faired bikes and the steering on the roadster | the moving tachometer pointer |
| `swing` | (0, -0.30, 0.45) | the swing arm (it turns a little with the shock) | the arm and its cross members |
| `drive_chain`, `drive_pin` | the swing arm pivot and the front sprocket axis | the swing arm, with travel driven by rear wheel rotation | the chain and the front sprocket |
| `shock_top`, `shock_rod`, `shock_spring` | the upper eye, lower eye and upper spring seat | the damper tilts between the two eyes; the spring compresses along its axis | damper and reservoir, shaft and lower seat, powder-coated spring |
| `rear` | the rear axle | the rear wheel (it spins) | tyre, rim and spokes, hub, disc, sprocket |
| `steer` | the steering head | the fork, the bars, the front mudguard (they turn) | the legs, the yokes, the bars, the calipers, the mudguard, and the roadster headlamp, clocks and mirrors |
| `forklow` | the front axle | the lower fork (rises and falls without spinning) | stanchions, axle feet, front calipers and mudguard |
| `front` | the front axle | the front wheel (it spins, rises and falls with the fork) | tyre, rim and spokes, hub, two discs |

Roles: `paint` and `paint2` (the livery; `PistaBikeModel` sets their `_Part` to 0 and 1), `frame`, `metal`, `steel`, `titan`, `header`, `engine`, `casecoat`, `black`, `carbon`, `seat`, `glass` (opaque optics), `mirrorglass` (convex mirrors), `smoke` (the windscreen), `gold`,
`caliper`, `grip`, `chain`, `radiator`, `tyre` (`_Part` 9), `rim` (the rim, the spokes and the hubs), `rimlip` (the machined outer lip), `discF` and `discR` (the brake discs), `lens`, `tailglass` (the red lens) and `taillight` (the emitters). `PistaBikeModel.Role` maps `paint`, `paint2`, `lens` and
`taillight` to the livery's own materials, `rim` to the finish of the livery (`Livery.rim`: silver, black, gold, bronze or white, one material per bike, made in `PistaBikeMesh.Build`), the rest to the ones
`PistaBikeMesh` already makes for the code bike (frame, metal, steel, titan, seat, glass, smoke, gold, tyre) and, for the few that are new, to materials made in `PistaBikeModel.Shared`; a role nobody knows is magenta.
The plate quads built by code carry the livery number. The imported cowl includes the rear and side plate mounts. The rider is a separate model.

**Drilled discs.** `brake_track` builds two staggered rows of 24 chamfered through-holes, so the colour, depth and shadow passes share the same geometry. The front track spans 0.112 to 0.165 m from the axle and the rear track spans 0.082 to 0.130 m. `PistaBikeModel.Shared` supplies those same radii to `PistaPaint.shader`, which maps the GPT Image texture `SweptSteel.png` around the track to vary the colour and roughness of the pad contact area.

The five split spokes have rounded, dished cross sections with thicker roots and wider feet at the wheel barrel. The stepped hub includes separate bearing rings and dust seals. `ForgedAlloy.png` is a GPT Image scan used for microtexture under the livery colour, with a separate machined finish on the lip and bearing rings.

**Plain parts and the baked occlusion.** `PistaTex.Plain` draws the solid mechanical parts with `PistaPaint.shader` as part 30, so that the occlusion baked into the file reaches them. The material provides its colour, `_Smooth` and `_Metal`. `bake_ao` (called by `stage_export_moto`, 64 rays of 0.14 m per vertex against every part of the bike except the windscreen, written in the colour
attribute `Col` with the same value in the three channels, never below 0.10) says how much of the sky a vertex sees: the creases between the tank and the fairing, under the tail, round the engine and the swing arm are
darker. The shader multiplies the **ambient light and the reflections** with it (URP's `surfaceData.occlusion` leaves the sun alone) and reads it in the **green** channel of the vertex colour when the material's `_AO` is 1:
the meshes drawn by code tag their part in the *red* channel and keep the green at 255 (`PistaBikeMesh.Tag`), so a tagged mesh on a material that reads the occlusion (the backs of the number plates wear the paint of the
bike) stays lit. `PistaBikeMesh.Build` switches `_AO` on for the plain materials of the kit only when the bike wears a model.

**Surface detail.** GPT Image supplied a material sheet of twill carbon, pebbled saddle vinyl, brushed metal and sand-cast alloy, plus a scan of scuffed tyre rubber. The five 512-pixel grayscale tiles in `Resources/Moto` use repeat wrapping, linear sampling and mipmaps. Each material chooses a tile size and relief in metres. The shader blends three projections in the frame of the mesh, using the tile for colour variation, smoothness and bump. The wheels use an angled tread pattern in axle space, and the brake tracks have concentric machining marks. The desert's Ruggine uses the same surface tiles on its built-in meshes.

The faired bikes use tapered twin spars that meet the steering head at both bearing seats. The roadster uses a steel trellis with round tubes and visible engine mounts. All three share the swingarm pivot hardware and cast footpeg hangers.

The seat rails meet the main frame and the upper shock cross brace. They tuck inside the tail cowl and support a moulded seat pan on rubber isolators. The roadster uses round rails and the faired bikes use tapered oval rails. The lower stays have visible mounting hardware.

The folding footpegs have a visible hinge pin and serrated steel tread. The left pedal carries the rubber gearshift toe peg and adjustable linkage. The right pedal carries a ribbed brake pad, pushrod, master cylinder and hose.

The track bikes use a second GPT Image scan, `CarbonTwill.png`, for the cloth under a separate satin resin lobe. The `fender` role uses metre-based UVs along the arc of the front wheel, so the weave follows the panel across its crown and shoulders. The other carbon parts use triplanar sampling. For the paint and carbon, the shader widens highlights where the surface normal varies sharply within a pixel.

The imported tyres use the `treaded` material role. The angled grooves are recessed into the carcass mesh, while UVs mark the darker groove floors and the slightly smoother central running band. `TyreGrain.png` supplies the tread relief. The sidewalls use the finer GPT Image `SidewallGrain.png` scan and `SidewallMarks.png` for the embossed markings and sizes. The marks follow the wheel mesh as it turns and fade when they get too small to resolve. The crown keeps the original 0.31 m radius.

On the track and in the garage, the rig settles 5 mm visually and passes the floor at each wheel to its tyre submesh. The shader caps the local deformation at 9 mm and shares it between lighting, shadow and depth passes. The plane is evaluated in the rotating wheel's coordinates so the flat area stays against the ground. The physics model keeps its original wheel radius and suspension.

The coated motor covers and oil sump use a sixth linear tile, `CeramicCoat.png`, made from a GPT Image macro of satin ceramic-coated alloy. The color ramp in `TitaniumTemper.png` comes from the same material sheet. `PistaPaint` part 32 reads it along the pipes toward the collector. The weld bands are geometry, so they catch light at glancing angles. The shader derives the relief from deformed positions relative to the object origin. Leaving out the world translation preserves precision when the showroom is far from the origin.

**Showroom reflections.** `GarageStage` gives the rotating bike a local HDR cubemap with rectangular studio lights. Its influence is limited to the stage and the probe is enabled while the showroom is open. The showroom has a beveled metal plinth, a charcoal studio backdrop generated with GPT Image, and Neutral tone mapping on a dedicated volume layer. The paint and windscreen shaders use URP's reflection-probe blending, so the same models pick up the local lighting out on the circuit or in the desert. The paint shader fades individual metallic pigment grains with pixel footprint.

The circuit and desert share an outdoor reflection cubemap made from a GPT Image panorama of an open horizon under a cloud bank. `DesertSky` scales its strength with the time and weather, fades through covered spaces, and restores the original environment when the outdoor mode ends. The garage uses its local probe.

**The windscreen** is the role `smoke`, drawn with `PistaGlass.shader`. A curved acrylic shell with a thin edge trim uses premultiplied blending to add specular reflections to the rider and the road seen behind it. The acrylic has a bulk transmission of 0.80 and an index of refraction of 1.49. Fresnel losses and the longer path through the acrylic reduce transmission towards grazing angles. The shader filters narrow reflections with the pixel footprint, writes no depth and casts no shadow. The mirrors and the unsupported-shader fallback use opaque glass.

**Panel joints.** The fairing has shallow recessed grooves with dark seals beneath the painted surface. `seam` follows a sampled path in the loft on both flanks. `ring_seam` uses a closed cutter around the nose at `NOSE_SEAM_Y`. `LOWER_SEAM` also defines the paint transition in `PistaPaint` and guides the quarter-turn fasteners.

**Final drive.** The roller chain follows two external tangents and wraps around both toothed sprockets. Alternating plate widths, chamfered rollers, seals and rivets are geometry. The sprockets have machined tooth flanks, with the valleys between teeth aligned to the rollers at rest. The rear ring bolts to a separate five-arm cast carrier. The plates use the GPT Image `NitridedSteel.png` scan, while the sprockets use `BrushedAlloy.png`. The swingarm includes a recessed pocket, axle adjusters and a polymer guide. Rear wheel rotation drives chain travel and the front sprocket ratio. `ChainPath.bytes` is exported with the bike and sampled in the shader. Each plate moves as a rigid piece between its two rollers in the colour, shadow and depth passes.

**The bodywork.** The fairing and the belly pan are **one shell**, a loft of sections from a table of rows `(y, hwb, hwm, hwt, zb, zm, zt, rb, rm, rt)`: a bottom edge (half width `hwb`, height `zb`), a **shoulder**
(`hwm` at `zm`, the widest place, where the side has its crease) and a top edge (`hwt` at `zt`), the corners rounded with `rb`, `rm` and `rt` (`rpoly`: a quadratic arc of three points on every corner, so every section has
the same number of points and the rows can be blended with a Catmull-Rom). The same sections draw the tanks and seat cowl, with the cowl shoulder high so that its sides are upright where the number plates are. `fairing_shell` builds the side ducts directly into the loft. Their bevelled mouths share vertices with the surrounding panels and lead to recessed liners and vanes. Details that lie
on the unbroken flank, such as the small gills, are placed by `flank(rows, y, z, side)`, which finds the surface at that place and returns the position and the angles that lay a plate on it, so that they follow a table that
changes. The constraints that the tables carry: ahead of y = 0.40 the lower edge of the fairing stays above the front wheel and its mudguard (they rise with the fork and turn), behind the wheel it drops to the
belly, whose bottom is above the collector of the exhaust (z 0.28). Behind the side ducts the shell has an inner wall and a thin return edge around the rear opening. It tapers in height and width under the tank and seat. The exporter transfers the split normals from the uncut shell to the surviving painted surface so the booleans around the openings keep the original highlights.

The superbike has paired projectors, the supersport has segmented light strips and a shorter silencer, and the naked bike has stacked projectors over the radiator. The projector meshes include stepped shells, steel bezels, annular running lights and convex optics. The fork lowers have separate axle bosses, hex fasteners and dust seals. The sport shells are cut back around the engine covers. The wheels pair split spokes with a narrow machined lip. The models also include floating brake carriers, cooling fins, coolant hoses, a shock spring and textured carbon heel guards. Every bike of the same style shares one copy of each mesh part.

The instrument clusters have recessed analogue dials and backlit LCDs. `TachometerFace.png` prints a fixed scale from 0 to 16,000 rpm on the dial. The pointer pivots through 240 degrees using the interpolated engine speed. The `lcd` role carries panel UVs and reads the displayed speed in km/h and selected gear from the same pose. The display has its own reflection and contrast at grazing angles. The roadster clocks, flyscreen and front number plate turn with the headlight. Two brackets with visible fasteners attach the flyscreen to the lamp housing. The faired bikes carry the instruments above the nose panels.

The fuel filler follows the local crown of each tank. A cut in the painted shell seats the rubber gasket and brushed-alloy flange around the hinged lid, lock and recessed fasteners. The normal transfer also covers the tank so the paint stays smooth around the opening.

The roadster mirrors are mounted on the handlebar control housings. On faired bikes the same adjustable joints sit on the nose panels. The mirrors use slightly convex polished surfaces and reflect the environment probes.

The handlebars have moulded rubber grips, recessed bar-end screws and separate switch housings. The right perch carries the brake reservoir with its fluid sight glass. The left perch carries a cable adjuster. `GripRubber.png` is a GPT Image macro used to give the grip rubber its fine relief.

The crankcase tapers around the shafts, with separate covers, gaskets and mounting bosses. The four cylinders have scalloped jackets and radiused fins, with a separate tapered cam cover, gasket, recessed fasteners and ignition leads. `HeadAlloy.png` is a GPT Image macro used for the satin alloy. Four header pipes meet in pairs before the under-engine collector. A recessed opening behind the radiator clears the headers on the two faired models. The roadster's headlight sits on visible fork brackets, and the tank uses shouldered sections with a narrower lower edge above the frame.

The radiator core has curved coolant tubes and corrugated aluminum fins with separate tanks and isolating mounts. `RadiatorAlloy.png` is a GPT Image macro of the anodized surface. The roadster shrouds taper and curve around the exposed end tanks. The upper rubber hose joins the cylinder-head outlet and the lower hose joins the water-pump cover. Both terminate on cast spigots and have visible steel clamps.

The silencer has a rolled inlet collar around the mid-pipe and a support strap tied to the footpeg hanger. The carbon end cap carries four fasteners and surrounds a recessed metal outlet with a dark baffle.

The brake calipers have separate cast cheeks, pads and a bridge outside the disc radius. At the front, each caliper bolts behind the stanchion to two ears in the axle casting. The calipers and mudguard move with the front axle under suspension travel. Each front hose runs from the caliper to a fixed guide. Its axial UV drives a bend in the forward, shadow and depth passes so its lower end moves with the caliper. `BrakeBraid.png` is a GPT Image scan of the braided sheath. The upper hoses feed a junction on the steering assembly and the rear hose follows the swingarm.

The rear caliper has a single piston and two mounting bolts on a cast axle carrier. The rear disc has a five-arm carrier with separate fasteners. The axle collars and locknuts sit on tapered adjuster blocks. The swingarm's cross member sits ahead of the tyre, and the arms leave room for the tyre and silencer as the suspension moves.

The rear shock pivots from the frame cross brace to the swingarm clevis. Its polished shaft slides inside the damper, and the spring compresses between its two seats as the swingarm moves. The spring uses the GPT Image `CeramicCoat.png` texture for the fine relief of its powder coating. Its preload collar, exposed threads and piggyback reservoir are modelled separately.

Add `-pistabikeshots` to the garage menu test to capture each selected bike with and without its rider at runtime. The standalone shots end in `_solo.png`. Detail shots cover the engine (`_blocco.png`), instruments at rest (`_strumenti.png`) and at 8,000 rpm (`_contagiri.png`), tank (`_serbatoio.png`), rear brake pedal (`_pedana.png`), silencer (`_scarico.png`), front wheel (`_freno.png`), rear tyre sidewall (`_fianco_gomma.png`), moving chain (`_catena_in_marcia.png`), rear contact patch (`_appoggio.png`) and rear shock at rest (`_mono.png`) and compressed (`_mono_compresso.png`).

The tail includes a fitted undertray, two flanged rear plate brackets and a curved red lens. The light pipe and the small optics use the existing brake-responsive emission. The `number_decals` mesh follows the nose of each faired bike and the sides of each tail cowl. The decals and the physical plates use the same dynamic livery colours. Their slanted numerals come from a GPT Image sheet of digits zero through nine, cropped to ten 96 × 96 grayscale cells in `Resources/Moto/RaceNumberMasks.bytes`. The file stores one ink-coverage byte per texel, from the bottom row to the top of each digit. `PistaPlates` composites the cells into a mipmapped plate for each number and border colour. The masks also work in graphics-free tests.

## The rider

The rider is built for a bike with clip-ons (the naked bike moves the gloves and the hands of the arms by the difference of the grips, `PistaRiderModel.GripDelta`) in a deep tuck: the torso 28 degrees above the horizontal,
a hump on the back, the head low behind the screen. It is 32 thousand triangles (torso 9000, boots 2300 each, gloves 1600 each, helmet 6200, arms 1700 each, legs 2400 each), shared by the twelve riders of a grid.

**Parts and roles.** Every piece is a mesh node, and the name of its material is its **role**: the game maps `sharedMaterials[i].name` to its own material, so the materials of the file only carry names.

| Node | Roles (materials) | In the game |
|---|---|---|
| `torso`, `hump` | `suit`, `hump` | children of `Busto` (the torso of the rig), hidden in the first-person view |
| `helmet_shell`, `helmet_seal`, `helmet_visor`, `helmet_black` | `helmet`, `seal`, `visor` | children of `Testa`, hidden in the first-person view; the livery stripes are `PistaPaint` part 8 |
| `glove_L`, `glove_R` | `glove` | children of the steering (they turn with it) |
| `boot_L`, `boot_R` | `boot`, `seal` (the sole), `slider` (the shell on the ankle) | children of the body of the bike |
| `arm_L`, `arm_R` | `arm_upper`, `arm_fore` (the elbow and the shoulder protector are in the second) | skinned over two bones each; hidden in the first-person view (the camera is between the shoulders and, at full tuck, an arm fills a fifth of the picture: the gloves stay) |
| `leg_L`, `leg_R` | `leg_thigh`, `leg_shin` (the knee cup is in the second), `slider` | skinned over two bones each (the knee cup and the slider are joined to the leg) |
| `J_*` (empties) | | the rest joints: `hip_c`, `head`, `neck`, `shoulder_c`, `shoulder/elbow/wrist/grip/hip/knee/ankle/peg` on both sides |

Roles that are distinct materials (a thigh, a shin and a slider are three; a boot, a sole and a shell are three) keep their material slots apart when the objects are joined; two equal materials would be merged by Blender and the slot lost.

**The livery.** `PistaPaint.shader` draws it from the position of the pixel in the part's own frame, so a part must have its node at the origin the shader expects (the torso and the hump at the hips, the helmet at the middle
of the head, the others at the origin of the bike). The mesh has no vertex tag: the part is the material's `_Part` (set from the role by `PistaRiderModel.Part`): 20 the torso, 21 the hump, 22 a thigh, 23 a shin, 24 an
upper arm, 25 a forearm, 26 a knee slider, 27 the leather of a glove or a boot, 8 the helmet. The limbs also carry texture coordinates (u round the limb, v along each part, restarting at the elbow and the knee), which the
patterns of the suit read. `_AO` (1) makes the green channel of a vertex colour the baked occlusion (see the bikes): the rider's file carries it too (below).

**Skinning and the pose.** Each limb has two bones (shoulder to elbow, elbow to wrist; hip to knee, knee to ankle). The weights are worked out in the game from the side of a plane at the joint that a vertex is on, blended
over 4.5 cm for an arm and 6 cm for a leg; the skinned meshes are made once and shared, because the rest pose is the same for every rider. Every frame `PistaRiderRig.Pose` puts the bones: the shoulder follows the torso, the
wrist the steering, the hip the pelvis, the ankle the peg, and a two-bone solution bends the elbow down and a little out and the knee forward (the knee of the inside leg goes out when the rider hangs off the bike),
stretching a bone when the target is out of reach. The elbow bends toward a pole 0.20 to the side, 0.05 forward and 0.55 down (`ELBOW_OUT` in `rider.py` and `PistaRiderRig.Pose` must say the same, or the arm of the file
is not the arm of the first frame): the first version had 0.42, which puts the elbows 0.36 m from the middle of the bike (worked out from the rest joints), wider than the grips, and the front photograph shows the
wings of a puppet; with 0.20 the elbows are at 0.269 m, which `-pistariderlog` writes both for the rest joints of the file and for the first frame of the game (the same 0.269, so the file and the game agree). The bones are
children of the body of the bike, so a bike that leans takes its rider along.

**Protectors, boots and the occlusion.** The first rider was tubes with a ball on the knee; the second one has the parts that make a racing suit read as one. Every addition reuses a role that already exists, so
the game needs no code for it (a new material name would fall back to the plain suit, `PistaRiderModel.Role`) and every piece is one more object joined into the node of its limb:

- `hug_pad` (`rider.py`) builds a **plate wrapped on a sphere round a joint**: an oval outline (a superellipse), a list of layers `(height above the surface, scale of the outline)`, the lowest ones buried in the
  limb. A sphere of the radius of the limb round the joint lies inside a tube that bends there, so the plate never hangs in the air where the limb falls away (a flat plate did, on the knee, which is bent by
  114 degrees). `DOME` (a soft shoulder, a rounded top: the knee cup and the elbow cup, in the material of the shin and of the forearm) and `PUCK` (a flat top with a chamfer: the knee slider, the plastic of part 26)
  are the two profiles. The cup is in front of the knee and a little to the outside, the slider on the outside, 66 degrees apart and 6 mm higher, so that the two never cut each other (when they did, the edge of the
  slider was a torn line).
- The **legs** have a calf and a narrower knee (seven control points), the **sleeves** a forearm that tapers to the wrist under the cuff of the glove (a forearm as thick as the upper arm was a sausage), and both
  start **inside** the torso and the pelvis: a tube that starts at the joint leaves a flat disc outside the body (the thigh showed a cut under the hump, the shoulder a ball where a cap of the torso stuck out).
  A shoulder protector in the same way made a ball joint of the shoulder and was dropped.
- The **boot** is no longer a union of blobs: a loft of sections for the foot (`FOOT`, from the heel to a round toe, read with a Catmull-Rom like the helmet's table), a slab for the sole (`seal`, dark rubber, a
  heel block 34 mm high, 4 mm wider than the foot), a shaft with a band at the top and a strap, and a plastic shell (`slider`) on the outside of the ankle. 2300 triangles, as many as before.
- The **helmet** has a visor that is a wedge (its lower edge rises and its upper edge falls toward the sides, the lowest row is shorter), no spoiler and no vents on the chin bar: the small fin read as an ear
  from the side and as a pig's tail from behind, three round vents in a row as nostrils and one slot as a mouth.
- **Occlusion.** `stage_export_pilota` bakes it (`bake_ao`, 48 rays of 0.10 m, never below 0.30) against the rider alone: arms against the trunk, thighs against the pelvis, the chin under the helmet, the fingers
  round the grip. The bike is not in it (the styles share this rider and the pose moves him), so the thighs do not darken where they touch the tank; the shader multiplies only the ambient light and the reflections.
- The knee slider is a plain grey with fine streaks in the shader (part 26, and part 5 for the one drawn by code): a coarse noise made it look like a ball of felt.

## How it is checked

- `-pistamenutest -pistamenugarage` (menu tests): every painted material of a rig wears the shader, every part has the number the shader expects (by vertex tag for what is drawn by code, by `_Part` for the models), the
  body mesh of a model, and the torso of the rider, carry their baked occlusion (at least one vertex in a hundred with a green channel under 235: a file that lost its colours on the way in would pass every other check; the torso of the rider has 292 of its 4,502 vertices under it, read by making the threshold impossible once), and the
  picture of the showroom has no magenta pixel. `-pistabikeshots -pistabikes 0,2,3` takes the photographs of the bikes (`hotel_build/prove/pista/bici_N_{lato,davanti,dietro,motore,pilota}.png`): it is the way to
  see whether a piece is where it should be, because the checks only count.
- `-pistariderlog` writes the nodes of the model (position, rotation, bounds in the frame of the body), the rest joints and the first pose in the log: what to read first when a limb is not where it should be.
- `-autotest -pistatest -pistaperf -pistabot -pistalaps 1 -pistarivals 11 -seed 777` (a graphics device, no `-nographics`; without `-autotest` the mode does not start and the test fails with "no director") measures
  a frame of a full race; see the cost in [Track racing](../game/track-mode.md). The race tests need `-pistabot` too: without it nobody drives the bike of the player, it never leaves the grid and about
  eight checks fail for that reason alone.
- The shape of the models is judged **only by photographs**: nobody has ridden a race with them, and nobody has compared them with a photograph of a real bike.

## Traps found

- A node dropped and rebuilt (`Destroy` and a new object) loses its rotation: the first skinned limbs lay on the ground behind the bike. The rotation is now baked into the mesh by the postprocessor, and the skinning
  also carries the vertices through the matrix of their node into the frame of the body, whatever the importer did.
- The postprocessor straightens only the nodes that hold a mesh. The first bike FBX had the Gun's empty (`moto0`) as the parent of every part: the empty kept the 90 degrees, and the parts, re-parented keeping their
  world position, came into the game standing on their edges, the front wheel under the floor. The parts are now exported with no parent.
- `bmesh` faces made by hand have no normal until `normal_update()`: `orient_outward` judged every patch inside out, so the visor and its seal were drawn with their faces turned in, invisible from outside with back-face culling
  (a Cycles preview shows both sides and hides the fault).
- A smoothstep between the rows of a table flattens the profile at every row: the helmet showed a ring at each of them. A Catmull-Rom through the rows is smooth.
- Two equal materials on one object are merged by the importer; give every role its own.
- A ring of metal behind a wheel (a carrier for the brake disc) hides the spokes from the side: the wheels looked like solid plates. Discs are rings with a hole, and nothing but the hub is round behind a spoke.
- A bodywork made of superellipse sections looked like an egg. Rounded-trapezoid and shoulder sections, with 45 degree facets that the smoothing angle (40 degrees) turns into hard edges, look like panels.
- The number of triangles of a part moves by a few from export to export (the boolean cuts), so two exports of the same script are not byte-identical files: do not compare them, look at the photographs.
- The baked occlusion is read from the **green** channel of the vertex colour, not the red: the meshes drawn by code tag their part in the red (the paint of a bike that wears a model also covers the backs of the number
  plates, which are code meshes tagged 1), and a first design that read the red would have drawn those backs black. A tagged mesh keeps its green at 255.
- A joint drawn as a pipe along a curved surface would sink into it between two samples (the sag of a straight piece over eight centimetres on a 30 cm curve is about its radius): `seam` samples the line every 2 cm and lifts
  the pipe by a third of its radius. A precaution taken from the start, not a fault that was met: the photographs show the joints whole.
