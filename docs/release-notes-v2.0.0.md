# Tylevo's Tactical Services Control v2.0.0

**SPT 4.1.6** · [Watch the trailer](https://www.youtube.com/watch?v=OPE8Nt_qaNo) · [Discord](https://discord.gg/CKM7e8AfS)

Buy an Uplink from **Pilot** to call for support in raid. Send your loot home by helicopter or clip in with up to three friends and leave on the same plane.

## What's new

- **Fulton Skyhook** comes with TSC. Launch the balloon, grab a harness from the separate case and clip in at the canister.
- **Heli pickup** uses a harness and hoist. **Covered pickup** includes the Icebreaker HH-60 and crew.
- **Mouse 4** opens the Uplink by default. Change it under **F12 → TSC → Keybinds → Open Uplink**. Click **Buy**, **Deploy** or **Radar** at the top. Hold during a live scan to check Radar. Separate shortcuts and finger tracking are optional in F12.
- **UAV Recon** covers a 200 m radius for eight minutes. **Focused Sweep** covers a 100 m radius for three minutes with faster updates.
- **Double Pass** brings the same aircraft back after 35–45 seconds.
- **Balanced** has higher service prices, a three-minute cooldown and two stored uses per service. Updating keeps your saved prices.

## Install

Download **`Tylevo.TacticalServicesControl-v2.0.0-SPT4.1.6.zip`** under Assets. The source archives omit the wrist model and HH-60 assets.

**Upgrading from 1.x?** Empty the fourth special slot if your build added one. Back up your profiles and TSC’s `config` and `storage` folders.

1. Close the game, launcher and server. Remove SamSWAT Fire Support or Arys Reloaded if installed. If you have `BepInEx/plugins/TscHh60Visual`, move that folder out of SPT.
2. Install [UnityToolkit 2.0.3](https://github.com/Tylevo/UnityToolkit-New/releases/tag/v2.0.3) and [WTT CommonLib 3.0.8](https://sp-mod.com/mod/2310/wtt-commonlib). Include both prepatchers and the CommonLib server files. Older UnityToolkit builds can cause a `UavDeviceItem` error. Replace both UnityToolkit folders under `BepInEx/plugins` and `BepInEx/patchers`.
3. Extract the full TSC ZIP into your **SPT 4.1.6** folder. Merge `BepInEx` and `SPT_Runtime` and replace matching files. The ZIP includes two TSC plugins and one server mod.
4. Start the server and game. Open **Traders → Pilot → Trading**. The handheld costs ₽100,000. Trade it plus ₽50,000 for the wrist version.

## Fika in 2.0.0

Use the same TSC build on the server, every client and the headless host.

- **Hosting with friends?** Use **Heli pickup** while another player is alive. The Uplink lets you buy **Covered pickup**, but the HH-60 won't launch. If you already paid, you keep the credit when the call is blocked.
- **Fulton on headless** is experimental. It can count bots as teammates. If you're alone and see a teammate warning, you can still grab a harness and clip in. The plane may take up to 28 seconds longer to return.
- **Covered pickup on headless** is experimental. The crew may stay quiet around bots. I haven’t tested the latest sync change in a raid yet.

## Mortars

Install [Bring Back Artillery Strikes](https://sp-mod.com/index.php/mod/3182/bring-back-artillery-strikes). Co-op also needs [Fika Sync](https://sp-mod.com/index.php/addon/170/fika-sync-bring-back-artillery-strikes).

[Installation](dependencies.md) · [Service prices](dashboard.md#gameplay-presets) · [Co-op](fika.md) · [Changelog](../CHANGELOG.md) · [Credits](credits.md)
