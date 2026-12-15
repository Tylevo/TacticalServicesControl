# Neptune rescue aircraft

Start in `extras/fulton-assets` with a merged payload from `build_neptune.py` that contains the original Body, PropLeft and PropRight. Use Blender 4.5 for the UV layout. The other three commands use Python with NumPy and OpenCV.

```sh
blender -b --factory-startup --python-exit-code 1 -P rescue/unwrap.py -- work/runtime/fulton_props.json work/charts.npz
python rescue/raster.py work/charts.npz work/surface.npy
python rescue/paint.py work/surface.npy ../../art-inputs/UplinkUI/tsc.png work/rescue
python rescue/mesh.py work/runtime/fulton_props.json work/charts.npz work/rescue
python verify_payload.py work/rescue/fulton_props.json
```

The UV layout and the paint maps depend on the same triangle order. Always derive them from the same input. Run the pass once per fresh conversion. The mesh script adds exterior fittings to Body and leaves the propeller pivots and all aircraft anchors in place.

Copy the four files in `work/rescue` to the Fulton plugin's `CopyToOutput/assets/content/fulton` folder. Test the canopy trim and yoke mounts from the front and the recovery hatch from below. Keep the aircraft attribution in the plugin's `THIRD_PARTY_NOTICES.txt`.

The underlying Lockheed P2V Neptune is by helijah, licensed under CC BY 4.0. See the [model credits](../../../THIRD_PARTY_NOTICES.md).
