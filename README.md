![TSC 2.0 • Tactical Services Control](docs/media/tsc-cover.webp)

<h1 align="center">Tactical Services Control</h1>

<p align="center">
  <strong>v2.0.0</strong> &nbsp;·&nbsp; SPT 4.1.6 &nbsp;·&nbsp; Solo and Fika
</p>

<p align="center">
  <a href="https://github.com/Tylevo/TacticalServicesControl/releases/tag/v2.0.0">Download</a> &nbsp;·&nbsp;
  <a href="https://www.youtube.com/watch?v=OPE8Nt_qaNo">Trailer</a> &nbsp;·&nbsp;
  <a href="docs/dependencies.md">Installation</a> &nbsp;·&nbsp;
  <a href="docs/usage.md">Controls</a> &nbsp;·&nbsp;
  <a href="docs/fika.md">Co-op</a> &nbsp;·&nbsp;
  <a href="docs/showcase.md">Gallery</a> &nbsp;·&nbsp;
  <a href="https://discord.gg/CKM7e8AfS">Discord</a>
</p>

**TSC** adds **Pilot**, a trader who sells two versions of the Uplink. Carry it as a phone or wear it on your wrist to call in a UAV, air support or a ride out.

If your bag fills up before you're ready to leave, send a helicopter for just your loot.

<table>
  <tr>
    <td width="50%" valign="top">
      <a href="docs/usage.md#wrist-uplink"><img src="docs/media/wrist-uplink-turntable.webp" width="100%" alt="Wrist Uplink showing the graphite menu and a Fulton Skyhook purchase"></a>
      <strong>Wrist Uplink</strong><br>
      Equip it in a special slot. Buy support before a raid or while you play.
    </td>
    <td width="50%" valign="top">
      <a href="docs/usage.md#view-uav-radar"><img src="docs/media/uav-turntable.webp" width="100%" alt="The twin-boom UAV and its camera pod"></a>
      <strong>UAV Recon</strong><br>
      Check the scan on your Uplink or HUD. Only you can see it.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <a href="docs/showcase.md#helicopter-hoist"><img src="docs/media/hoist-first-person.webp" width="100%" alt="First-person view of fitting the harness, securing both leg straps and clipping in"></a>
      <strong>Helicopter pickup</strong><br>
      Clip in and ride the hoist into the cabin. Choose <strong>Covered pickup</strong> for the Icebreaker HH-60 and crew.
    </td>
    <td width="50%" valign="top">
      <a href="docs/usage.md#send-cargo-home"><img src="docs/media/cargo.webp" width="100%" alt="Helicopter lowering and retrieving the green cargo crate"></a>
      <strong>Cargo Transfer</strong><br>
      Load the crate and keep playing. Check your mail after the raid.
    </td>
  </tr>
</table>

## Fulton Skyhook

Up to **four players** can leave on the same plane. Launch the balloon once, then have each rider grab a harness and clip in at the canister. [How to use Fulton](docs/fulton-skyhook.md#clip-in)

## Air support

Choose [Strafe or Double Pass](docs/showcase.md#air-support). On Double Pass, the same A-10 circles back after 35–45 seconds. For mortars, install [Bring Back Artillery Strikes](docs/dependencies.md#optional-features). In co-op, add [Fika Sync](docs/fika.md#co-op-mortar).

## Get started

> [!IMPORTANT]
> **TSC 2.0 requires [UnityToolkit 2.0.3](https://github.com/Tylevo/UnityToolkit-New/releases/tag/v2.0.3) or newer.** Older versions prevent TSC from loading and can cause a `UavDeviceItem` error at startup. When updating, replace the `UnityToolkit` folder in both `BepInEx/plugins` and `BepInEx/patchers`.

If you installed an earlier 2.0 build, move the old `BepInEx/plugins/TscHh60Visual` folder out of SPT. Covered pickup is now built into TSC.

[Install TSC and both dependencies](docs/dependencies.md). In **Traders → Pilot → Trading**, buy the handheld Uplink for **₽100,000**. Keep it in your inventory or trade it plus **₽50,000** for the wrist version. Equip the wrist version in a special slot.

**Hosting a Fika raid with friends?** Use **Heli pickup** while another player is alive. In 2.0.0 you can still buy **Covered pickup**, but the HH-60 won't launch. [See the Fika guide](docs/fika.md#covered-pickup-with-friends).

Tap **Mouse 4** to open or close the Uplink. Hold it during a UAV scan for a quick look.

- Click **Buy**, **Deploy** or **Radar** at the top. The cursor works as soon as the screen opens.
- If you already have a service ready, the Uplink opens on **Deploy**.
- Under **F12 → TSC → Keybinds**, change **Open Uplink** or assign separate Deploy and Radar shortcuts. **Finger follows cursor** is optional under **Uplink**.

[Controls and services](docs/usage.md) · [Default prices](docs/dashboard.md#gameplay-presets) · [Fika limits](docs/fika.md#known-limits) · [All guides](docs/README.md)

## Source and credits

See [what changed in 2.0](CHANGELOG.md) or [build from source](BUILDING.md). The full ZIP includes the [wrist model](docs/client-content.md#wrist-uplink) and [Icebreaker HH-60](docs/client-content.md#icebreaker-hh-60). Both models stay outside the source checkout.

Made by **Tylevo**, based on **SamSWAT’s Fire Support** and **Arys Reloaded**. Thanks to **Choccy** for the Fulton rigs and **hkm4** for talking through ideas with me.

[Credits](docs/credits.md) · [CC BY-NC 4.0](LICENSE) · [Third-party notices](THIRD_PARTY_NOTICES.md) · [Permissions](PERMISSIONS.md) · [Support development](https://ko-fi.com/tylevo)
