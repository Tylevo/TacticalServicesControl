# Tylevo's Tactical Services Control v2.0.1

Call in UAV scans, air support and extractions from your phone or wrist. Send your loot home by helicopter, or clip in with up to three friends and let a plane pull you out of Tarkov.

![Tactical Services Control 2.0. The Uplink, UAV, A-10 and helicopter hoist.](media/tsc-cover.webp)

**Tactical Services Control** adds **Pilot** to your traders. Buy an **Uplink** from him, take it into a raid and call for support.

[Watch the 2.0 trailer](https://www.youtube.com/watch?v=OPE8Nt_qaNo) · [Discord](https://discord.gg/CKM7e8AfS)

## Gallery

### Wrist

![Wrist Uplink showing a Fulton Skyhook purchase.](media/wrist-uplink-turntable.webp)

Equip the **Wrist Uplink** in a special slot. The screen stays horizontal on Buy, Deploy and Radar. The cursor works as soon as you open it.

### Phone

![Handheld Uplink showing UAV Recon and Focused Sweep.](media/handheld-uplink.webp)

Carry the **handheld Uplink** in your inventory or a special slot. Switching devices keeps your purchases.

### UAV

![The UAV and its camera pod.](media/uav-turntable.webp)

**UAV Recon** covers a 200 m radius for eight minutes and updates every five seconds. **Focused Sweep** covers a 100 m radius for three minutes and updates every 0.75 seconds. Only you see your scan.

### A-10

![The A-10 model used in TSC 2.0.](media/a10-turntable.webp)

Choose **Strafe** for one pass. With **Double Pass**, the same A-10 circles back from another angle 35–45 seconds later.

### Mortars

![Mortar support icon on the Uplink.](media/mortar-support.webp)

Install [Bring Back Artillery Strikes](https://sp-mod.com/index.php/mod/3182/bring-back-artillery-strikes) by Harmony. For co-op, add [Fika Sync](https://sp-mod.com/index.php/addon/170/fika-sync-bring-back-artillery-strikes) to each client and the headless host.

### Hoist

![A player suspended from the helicopter hoist.](media/hoist-turntable.webp)

With **Heli pickup**, the UH-60 lowers a harness and hoists you into the cabin.

### Clip-in

![First-person view of fitting the harness and clipping in.](media/hoist-first-person.webp)

Face the harness and press **F**. Your PMC buckles the chest and leg straps.

### Cargo

![The helicopter lowers a crate and lifts it back into the cabin.](media/cargo.webp)

Fill the **Cargo Transfer** crate and keep playing. Pilot mails your loot after the raid at no extra charge.

### HH-60

![The Icebreaker HH-60 with the cabin door open.](media/hh60-turntable.webp)

**Covered pickup** sends the Icebreaker HH-60 and crew. Regular **Heli pickup** sends the UH-60.

---

## Field guide

### Install

**Updating from 2.0.0?** Back up your profiles and TSC data, then replace matching files from the full ZIP. Keep both TSC plugin folders. If you received duplicate BTR mail, leave the extra copies unclaimed.

**TSC 2.0 requires UnityToolkit 2.0.3 or newer.** Older versions prevent TSC from loading and can cause a `UavDeviceItem` error at startup. When updating, replace the `UnityToolkit` folder in both `BepInEx/plugins` and `BepInEx/patchers`.

**Upgrading from 1.x?** Move anything in TSC's fourth special slot to your stash first. Both Uplinks now use the standard slots. Once SPT is closed, back up your profiles and TSC's `config` and `storage` folders.

1. Close the game, launcher and server. Remove SamSWAT Fire Support or Arys Reloaded if installed. If you have `BepInEx/plugins/TscHh60Visual`, move that folder out of SPT.
2. Install [UnityToolkit 2.0.3](https://github.com/Tylevo/UnityToolkit-New/releases/tag/v2.0.3) (plugin and prepatcher) and [WTT CommonLib 3.0.8](https://sp-mod.com/mod/2310/wtt-commonlib) (client, server and serialization prepatcher).
3. Extract the full TSC ZIP into your **SPT 4.1.6** folder. Merge `BepInEx` and `SPT_Runtime` and replace matching files. The ZIP includes two TSC plugins and one server mod.
4. Start the server, then launch the game. Find **Pilot** under **Traders**.

### Pilot

![Pilot flying over the water at dusk.](../project/SamSWAT.FireSupport/CopyToOutput/assets/content/ui/pilot-services/pilot-banner.png)

Pilot sells the handheld Uplink for **₽100,000**. Trade it and **₽50,000** for the Wrist Uplink. Buy support before a raid under **Traders → Pilot → Services**.

### Controls

- Tap **Mouse 4** to open the Uplink, close it or answer a call. Hold during a UAV scan to check Radar.
- Click **Buy**, **Deploy** or **Radar** at the top. Under **Buy**, choose **Extraction**, **Fire support** or **Recon**. Right click goes back.
- The Uplink opens on **Deploy** if you already have a service ready. Otherwise it opens on **Buy**.
- Press **F** at the harness, canister or crate.

Under **F12 → TSC → Keybinds**, change **Open Uplink** (`Mouse3`) or set separate Deploy and Radar shortcuts. Leave **Cursor modifier** on **None** for automatic mouse control. **Finger follows cursor** is off by default under **Uplink**.

### Fulton

**Fulton Skyhook** is included. Order a pickup or bring a kit from Pilot. Up to four players can leave on one plane.

1. One player presses **F** at the canister to launch the balloon.
2. Each rider presses **F** at the separate case to put on a harness. It holds four, even in solo raids.
3. Return to the canister and press **F** to clip in. The plane lifts you one at a time.

You can ride alone, too. If you're playing solo or hosting the raid, you can also use a kit to send a backpack home.

### Pricing

**Balanced** gives you two stored uses per service and a three-minute cooldown. One Fulton pickup covers the whole group.

- **Recon** · Focused Sweep ₽60,000 · UAV Recon ₽150,000
- **Fire support** · Mortar ₽275,000 · A-10 ₽400,000 · Double Pass ₽700,000
- **Extraction** · Cargo Transfer ₽225,000 · Heli pickup ₽325,000 · Fulton ₽500,000 · Covered pickup ₽750,000

Updating keeps your saved service prices. To switch to these, open **SIC → Mod pages → Tactical Services Control**. Choose **Balanced**, select prices under **Apply to**, then **Preview preset → Apply to draft → Save Config**. Check the currency first. Changing it won’t convert the amount.

### Co-op

Match TSC versions across the server, players and headless host.

In **player-hosted raids**, the host calls Fulton or Cargo Transfer. Other players can join Fulton. Use **Heli pickup** while another player is alive.

On **headless hosts**, Fulton and Covered pickup are experimental. Only the caller can load the cargo crate.

For co-op mortars, install both mods listed under **Mortars**. Keep one copy of Fika Sync per client and headless host.

### Known issues

**Covered pickup with friends** · If you're hosting and another player is alive, the Uplink lets you buy Covered pickup but the HH-60 won't launch. Use **Heli pickup** instead. If you already paid, you keep the credit when the call is blocked.

**Fulton on Fika headless** · Playing alone and getting a warning that a teammate hasn't confirmed the case? Fulton can count bots as teammates and add up to 28 seconds to the return flight. If you see the case, grab a harness and clip in as usual.

**Covered pickup on Fika headless** · The HH-60 came in and lowered the hook, but the crew stayed quiet around nearby bots. I changed how the host tells the crew which bots are hostile. I haven’t tested that change in a raid yet.

If you run into any of these issues, send both `BepInEx/LogOutput.log` files from the same raid in [Discord](https://discord.gg/CKM7e8AfS). Remove tokens and profile details first.

### Credits

TSC by **Tylevo**, based on SamSWAT's Fire Support and Arys Reloaded. Thanks to **Choccy** for the Fulton rigs and **hkm4** for talking through ideas with me.

- [Manimal Hacker Mod](https://github.com/danauraborealis/ManimalHackerMod) by **danauraborealis** supplied the original phone assets. Only the handheld animation remains.
- [Accurate Circular Radar](https://sp-mod.com/index.php/mod/1100/accurate-circular-radar) by **Tyrian and Leonana69** inspired the UAV display.
- Bring Back Artillery Strikes and Fika Sync by **Harmony**. *Military wrist tablet* from CGTrader.
- [A-10 ThunderBolt II](https://sketchfab.com/3d-models/a-10-thunderbolt-ii-623514b5f1f9483a9bbee7f25da77468) by **KOG_THORNS**. Rescaled for TSC with updated materials.
- [Lockheed P2V Neptune](https://sketchfab.com/3d-models/lockheed-p2v-neptune-3ddd00be9a31482785c6882f36686171) by **helijah**. Adapted with Fulton fittings and rescue markings.

Both aircraft models use [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).

[All guides](https://github.com/Tylevo/TacticalServicesControl/tree/main/docs) · [Report an issue](https://discord.gg/CKM7e8AfS)
