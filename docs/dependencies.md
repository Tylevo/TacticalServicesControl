[← TSC guides](README.md)

# Install TSC 2.0

For **SPT 4.1.6**, download [`Tylevo.TacticalServicesControl-v2.0.1-SPT4.1.6.zip`](https://github.com/Tylevo/TacticalServicesControl/releases/tag/v2.0.1) under **Assets**. GitHub's **Source code** downloads are for [building the mod](../BUILDING.md) and don't include the wrist model or the Icebreaker HH-60 and crew.

> **Moving from 1.x?** Empty the fourth special slot if your build added one. TSC 2.0 uses the standard slots. [Back up your profiles and TSC data](#updating-tsc) before replacing files.

## Installation

**TSC 2.0 requires UnityToolkit 2.0.3 or newer.** Older versions prevent TSC from loading and can cause a `UavDeviceItem` error at startup. When updating, replace the `UnityToolkit` folder in both `BepInEx/plugins` and `BepInEx/patchers`.

1. Close the game, launcher and SPT server. Remove SamSWAT Fire Support or Arys Reloaded if installed. If you have `BepInEx/plugins/TscHh60Visual`, move that folder out of SPT. Move standalone Fulton test builds out of the plugins folder.
2. Install [WTT CommonLib 3.0.8](https://sp-mod.com/mod/2310/wtt-commonlib). Include the client, server and serialization prepatcher.
3. Extract [UnityToolkit 2.0.3](https://github.com/Tylevo/UnityToolkit-New/releases/tag/v2.0.3) into your SPT folder. Keep one copy of the plugin and its prepatcher.
4. Extract the full TSC ZIP into the same folder. Merge `BepInEx` and `SPT_Runtime` and replace matching files. The ZIP includes two TSC plugins and one server mod. Covered pickup is built into the main plugin.
5. Start the server, then the game. Go to **Traders → Pilot → Trading** to [buy an Uplink](usage.md#get-the-uplink).

If you run the server on a separate PC, put `SPT_Runtime` on the server and `BepInEx` on each player PC and headless host.

If a service is missing, check these folders.

```text
BepInEx/plugins/Tylevo.TacticalServicesControl/
BepInEx/plugins/Tylevo.TacticalServicesControl.Fulton/
SPT_Runtime/user/mods/Tylevo.TacticalServicesControl/
BepInEx/plugins/UnityToolkit/
BepInEx/patchers/UnityToolkit/
```

**Covered pickup** uses the Icebreaker HH-60 and crew. Regular **Heli pickup** sends the UH-60.

## Optional features

| Feature | What to install |
| --- | --- |
| [Co-op](fika.md) | Matching Fika versions and the same TSC build on the server, all clients and the headless host. |
| Mortar support | [Bring Back Artillery Strikes](https://sp-mod.com/index.php/mod/3182/bring-back-artillery-strikes). Co-op also needs [Fika Sync](fika.md#co-op-mortar). |

## Updating TSC

Stop the server. Back up your profiles and the entire `SPT_Runtime/user/mods/Tylevo.TacticalServicesControl/` folder. Keep `config/` and **all of `storage/`** together. They hold presets, purchases, payment records and pending cargo.

Update the server and both TSC plugins from the same ZIP. Each player PC and headless host needs `Tylevo.TacticalServicesControl` and `Tylevo.TacticalServicesControl.Fulton` under `BepInEx/plugins`. Keep your settings in `BepInEx/config`.

**Still seeing `com.tylevo.tsc2` missing?** Confirm you replaced the files in both TSC plugin folders. Close the game and rename `BepInEx/cache/chainloader_typeloader.dat` to `chainloader_typeloader.dat.bak`. Launch again and check `BepInEx/LogOutput.log` for TSC and Fulton 2.0.1.

**Already getting duplicate mail?** Leave the extra copies unclaimed. This update keeps existing mail. If the server logs `TSC paused BTR package`, send the package ID in [Discord](https://discord.gg/CKM7e8AfS). Keep your profile files private.

Your saved service prices stay in place. To use the new prices, [apply the prices from Balanced](dashboard.md#gameplay-presets). Pilot’s Uplink offers update with the mod.

- **Moving a 4.1.x profile from `SPT/user/mods/`?** Restore TSC's `config/` and `storage/` from the same backup to the new `SPT_Runtime/user/mods/` location before starting the server. Mixing backups can lose purchases.
- **Coming from 4.0.x?** Keep your old install separate. Start with a fresh SPT install, profile and TSC storage.
