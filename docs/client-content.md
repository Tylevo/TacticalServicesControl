# Client content

The full TSC ZIP includes the artwork, harness sounds, wrist model and Icebreaker HH-60 with its crew. When updating, copy each plugin and its matching assets together.

Core looks under `BepInEx/plugins/Tylevo.TacticalServicesControl/assets/content/`. It opens each media archive on first use, checks its SHA-256 and keeps the original bytes in memory. The handheld phone, wrist screen and observed wrist display share the UI pack.

| File | Contains |
| --- | --- |
| `ui/tsc_ui.tscdata` | Service art, icons, color palettes, font sheet and glyph metrics |
| `audio/tsc_harness.tscdata` | 20 original mono WAV files shared by the hoist and Fulton harnesses |
| `vehicles/tsc_recon.tscdata` | Recon mesh and materials |
| `ui/tsc_wrist_device.tscpack` | Licensed [wrist device](#wrist-uplink), supplied separately to the release build |

## Wrist Uplink

If the [wrist pack](../THIRD_PARTY_NOTICES.md#military-wrist-tablet) is missing or fails the size or SHA-256 check, both Uplinks use the handheld model. Restore `ui/tsc_wrist_device.tscpack` from the matching ZIP and restart the game. Check `BepInEx/LogOutput.log` for the wrist device message.

For developers, keep the pack outside the source checkout. Set `TSC_WRIST_PACK` to its absolute path for the optional fit, gesture, display and material tests. Packaging requires that variable or `-WristDevicePack`. When changing the art, update the size and digest in `WristDevicePack.cs` and `tools/package-layout.allowlist.json` together.

## Icebreaker HH-60

The HH-60 and crew are in `BepInEx/plugins/Tylevo.TacticalServicesControl/assets/content/vehicles/hh60/`. If Covered pickup reports missing files, restore that folder from the same TSC ZIP on each client and the headless host.

The [release build](../BUILDING.md#package-a-release) reads `TSC_HH60_PAYLOAD` or `-Hh60Payload` from outside the checkout. Point it at the folder containing `scene.json`, `meshes/` and `textures/`. The packager checks the scene and every file it lists. Keep the [asset notice](../extras/hh60-visual/THIRD_PARTY_NOTICES.txt) with the model.

## Rebuilding media

The three `.tscdata` files are ordinary uncompressed ZIPs containing data only. They ship in the source checkout so a normal build needs no asset tools. To refresh them, use a local input folder outside version control.

1. Put the original WAV files in `art-inputs/Harness`, the recon export in `art-inputs/Recon` and the UI images, `type.bin` and `TypeNotices.txt` in `art-inputs/UplinkUI`. The two detail images come from `ui/pilot-services` in the client output tree.
2. From the project root run `python tools/pack-content.py art-inputs`. Review changed assets, update the corresponding checksums in `Unity/ClientContent.cs` in the Core project and run `tools/verify-local.ps1`.
3. Use the [wrist pack instructions](#wrist-uplink) for a full release. Supply only game-ready data to the package step.

## Attribution

The release copies the project [LICENSE](../LICENSE) into the main plugin, Fulton plugin and server mod folders. Preserve the [third-party notices](../THIRD_PARTY_NOTICES.md), `ui/TypeNotices.txt` and `vehicles/tsc_flight.txt` with the corresponding assets. Third-party terms still apply to their respective files.
