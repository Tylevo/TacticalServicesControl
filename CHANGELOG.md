# Changelog

## 2.0.1

- **Fulton** could fail to load after an upgrade because BepInEx still saw TSC 1.3.13. Installing the full 2.0.1 ZIP refreshes the plugin versions automatically.
- **BTR delivery** could send the same bag every 30 seconds. TSC now checks the contents of each bag even when SPT changes the item IDs. If the server can't verify a delivery, it pauses that package and keeps the items in the queue. Other deliveries still go through.

**Already getting duplicate mail?** Leave the extra copies unclaimed. This update keeps existing mail. If the server logs `TSC paused BTR package`, send the package ID in [Discord](https://discord.gg/CKM7e8AfS). Keep your profile files private.

## 2.0.0

This build targets **SPT 4.1.6** with **UnityToolkit 2.0.3** and **WTT CommonLib 3.0.8**.

**Moving from 1.x?** Empty the fourth special slot if your build added one. Back up your profiles and TSC's `config` and `storage` folders before [installing 2.0](docs/dependencies.md).

- Tap **Mouse 4** to open or close the Uplink. Hold it during a scan to check Radar. The top bar switches between Buy, Deploy and Radar. The cursor works automatically. Separate shortcuts and finger tracking are optional in F12.
- **Wrist Uplink** fits a standard special slot and stays horizontal across all three screens. The handheld costs ₽100,000. Trade it plus ₽50,000 for the wrist version.
- **Fulton Skyhook** is included. One balloon and a four-harness case cover up to four riders. The solo pickup keeps your view full screen when the line catches. Solo players and player hosts can also send a backpack home.
- **Heli pickup** uses a harness and hoist. **Cargo Transfer** lowers a crate for your loot and includes delivery.
- **UAV Recon** runs for eight minutes over a 200 m radius. **Focused Sweep** updates faster for three minutes over a 100 m radius. Both use the new UAV model and engine sound.
- **Double Pass** sends the same aircraft back from another angle after 35–45 seconds. The visual effects now stay with the aircraft on headless hosts.
- **Covered pickup** includes the Icebreaker HH-60 and crew. Regular pickups use the UH-60.
- **Mortar support** needs [extra mods](docs/dependencies.md#optional-features).
- **Balanced** raises all nine service prices. The default cooldown is three minutes, with two stored uses per service. Existing servers keep their prices. [See prices and presets](docs/dashboard.md#gameplay-presets).
- **Fika** supports more pickups on headless hosts. Fulton and Covered pickup are experimental there. [See who can call each service](docs/fika.md).

## Earlier releases

TSC 1.x added UAV radar, Pilot's Services tab, Cargo Transfer and the optional Pilot Questline.

[Full 1.x changelog](https://github.com/Tylevo/Tylevo.TacticalServicesControl/blob/0110472eb7dd0ca784c9cb06eba5a01255fc1ea9/CHANGELOG.md)
