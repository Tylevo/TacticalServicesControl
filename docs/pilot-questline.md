[← TSC guides](README.md)

# Existing Pilot Questline installs

The TSC 2.0 ZIP for SPT 4.1.6 leaves this add-on out. Existing installs can keep their quest progress. Without it, Pilot sells the phone and services right away.

## Install or remove the add-on

If you have **Pilot Questline 1.3.12 or 1.3.13 for SPT 4.1.5**, keep it. In co-op, install the pack only on the SPT server.

Close the game and server, then merge the add-on's `SPT_Runtime` folder into your SPT installation. Check for `SPT_Runtime/user/mods/Tylevo.TacticalServicesControl/addons/pilot-questline/` and restart the server.

**Back up profiles and TSC storage before removing the add-on.** Starting the server without its quest definitions clears quest progress, including completed quests. To return to immediate access, stop the game and server, move only the `pilot-questline` folder out of the mod, and restart.

## Questline

| Quest | What to do | Base rewards |
| --- | --- | --- |
| **Open Channel** · Mechanic | Reach level 5. Hand over 2 Wires and 2 Capacitors. | Pilot access, 2,500 XP, ₽20,000, +0.01 Mechanic rep |
| **Some Assembly Required** · Pilot | Hand over a Broken GPhone, Electronic components and a Screwdriver. | 3,000 XP, ₽25,000, +0.03 Pilot rep |
| **Back on the Air** · Pilot | Install the supplied Radio repeater at Shoreline's weather-station antenna for 40 seconds. Survive Shoreline, then report to Pilot. | Uplink, service access, 4,000 XP, ₽125,000, +0.04 Pilot rep |

The first two quests accept items without the found-in-raid tag. If you lose the repeater, Pilot sells replacements for ₽20,000. A completed installation survives death. You can extract on a later raid, but a run-through won't count.

Each player has to finish the quests to buy support, even with a borrowed phone. [Passengers can still join an extraction](fika.md).
