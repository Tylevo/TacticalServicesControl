# Hoist props

The hoist's props, made from scratch in Blender 4.2 with the Fulton asset pipeline
(`../fulton-assets/build_fulton_assets.py`): the rescue hoist unit (`Boom`), the hook block
(`Hook`), the chest harness (`Harness`, the Fulton chest harness with a second D-ring, two
lifting straps and a master link) and the sit harness (`Seat`: waist belt, belay loop, leg
loops and the three joining straps). The game loads them without asset bundles
(`HoistPropLibrary`) from `assets/content/hoist`.

## Rebuild the current game models

Run this from the TSC repository root with Blender 4.5 LTS. Choose a staging directory outside the shipped assets.

```powershell
blender -b --factory-startup --python-exit-code 1 -P extras/hoist-assets/detail_hoist.py -- ../_Previews/TSC_hoist_detail
```

The builder reads the existing JSON files under `project/SamSWAT.FireSupport/CopyToOutput/assets/content/hoist`.
They supply the part names, pivots, rotations, anchors, texture paths, boom and original harness and seat.
`detail_hoist.py` creates the shared hook, v2 chest harness and v2 seat. `hoist_trims.py` generates their
webbing, markings, normal maps and metallic/smoothness masks. The Unity loader still uses one atlas per prop.

The output directory contains editable Blender files with packed textures, FBX exports and a `runtime`
directory. Copy the two JSON files and nine textures in `runtime` back to the hoist asset directory together.
The meshes and their trim sheets share UV coordinates. Mixing generations gives the wrong surface finish.
Run `dotnet run --project project/Tylevo.TacticalServicesControl.RegressionTests -c Release` from the
repository root to check both payloads. Check strap fit over a shirt and a rig in a raid after changing geometry.

## First-person harness delivery

To update the test take, save the existing Blender project and export the clip from the repository root.
The audio directory holds the three 48 kHz mono cues from the Fulton plan exporter's `--sounds` option.
Keep the harness, delivery and adjustable leg sling collections (02, 03 and 09) and the 59 game bones.
The original leg loops remain in the file for Fulton. The helicopter uses the open slings during fitting.
The exporter reads `hoist_props_v2.json` beside the output file to match animated vertices
to the worn harness. Edit the motion with shape keys so the base geometry still matches.

```powershell
$workspace = "../_Previews/TSC_Harness_Animation"
$target = "project/SamSWAT.FireSupport/CopyToOutput/assets/content/hoist/hoist_delivery.bin"
blender -b "../_Previews/TSC_Hoist_Fabric/Hoist - Fabric and leg straps.blend" --python-exit-code 1 -P extras/hoist-assets/export_delivery.py -- "$workspace/work/audio" $target
```

The TSCDON03 file contains 738 samples at 60 Hz. The game lowers the packed kit on the live cable.
The interaction runs for 11.3 seconds from Blender frame 43 to 721. The waist buckle closes at 340,
the leg buckles at 420 and 492, and the operator pulls the straps at 524 and 544. The hook locks
at 673 and the live lift takes over on frames 689–721. Ship the core and Fulton DLLs with this clip.
Keep these timings in `HoistDeliveryClip` in sync with the timeline markers. The temporary mix, forest,
aircraft and character models stay in the Blender project. The game uses the local player's body and kit.

For a test, enable **Hoist harness delivery** under **Main Settings** with the hoist, pose and v2 settings on.
Try cancelling after the belt closes, then pick up the kit again. Check that the chest buckle stays
in place through the first pull and that each loop moves with its thigh. Try a shirt and a bulky rig.
Disable delivery for the original timed clip-on at the next pickup.

## Original build

The original scripts below can regenerate the base assets. Run the detail build last to restore the current models.

```
python make_hoist_decals.py <work>/decals
cp ../fulton-assets/decals/harness_lift.png <work>/decals/
blender -b --factory-startup --python build_hoist_assets.py -- <work> <work>/decals
```

With Blender as a Python module (bpy 4.2 on Python 3.11) use
`python blender_run.py build_hoist_assets.py -- <work> <work>/decals` (the wrapper imports
`bpy` first). `--fast` makes a quick, low-sample bake for checks. Then copy
`<work>/runtime/hoist_props.json` and `<work>/textures/hoist_*` into
`project/SamSWAT.FireSupport/CopyToOutput/assets/content/hoist/`. The regression tests
(`HoistPropPayloadTests`) check the payload against the game code's numbers.

## Cargo case

Use Blender 4.5 for the cargo carrier. Run these commands in this directory.

```
blender -b --factory-startup --python-exit-code 1 -P build_cargo.py -- <work>
blender -b <work>/TSC-cargo.blend --python-exit-code 1 -P preview_cargo.py -- <work>
```

The first command writes the case payload and three original textures directly
to the hoist content folder. Add `--proof` after the work path for a fast
procedural render without changing game files. Use `--cpu` to bake without
OptiX. The second command renders the delivery and pickup timeline. Add
`--check` for three stills. The Blender scene shows the TSC shell.

In a raid, the game can supply the case body and lid with their own materials.
The carrier, latches, lid rails, spreader and webbing stay on both variants.
The single straight web in the payload is one metre long along Unity Y.
The runtime bends four instances between the pins. Keep the rails and the
lid on the same pivot. Run `HoistPropPayloadTests` and `CargoMotionTests`
after an export.

## Previews

- `preview_hoist.py <out.png> --blend <work>/blend/Hoist_<Asset>.blend`: a textured sheet of one prop.
- `preview_rider.py --rig <rig.blend> --pose <pose.json> --work <work> --out <prefix>`: the
  harness on an EFT character in the hoist pose (`--views full|close`, `--hide <object>`).

The character rig for `preview_rider.py` holds meshes and textures from the game. It is
for development previews only: it is not in this repository, and nothing made from it
ships.
