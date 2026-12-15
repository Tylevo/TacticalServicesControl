[← TSC guides](README.md)

# Fika and headless hosts

Use matching Fika versions and the [same TSC build](dependencies.md) on the SPT server, every player PC and the headless host. You can play solo without Fika.

## Who can call a pickup?

| Service | Player-hosted raid | Headless host |
| --- | --- | --- |
| [Fulton Skyhook](fulton-skyhook.md#multiplayer) | The host calls it. Up to three others can join. | Any player with access can call it. One pickup at a time, up to four riders. Experimental. |
| Fulton backpack shipment | Host only | Unavailable |
| [Cargo Transfer](usage.md#send-cargo-home) | Host only | Only the caller can load the crate. It uses the default grid size. |
| Covered pickup | Host only, with no other players alive. | Any player with access can call it. Experimental. |

The host sets prices, cooldowns and available services. Each player pays from their own stash. Only the caller sees their UAV scan.

## Covered pickup with friends

If you're hosting and another player is alive, use **Heli pickup**. In 2.0.0 the Uplink still lets you buy **Covered pickup** for ₽750,000 at the default price. The HH-60 won't launch while another player is alive. If you already paid, you keep the credit when the call is blocked.

## Covered pickup on a headless host

The full TSC ZIP includes the Icebreaker HH-60 and crew. Install the full ZIP on the headless host and every client. Move any old `BepInEx/plugins/TscHh60Visual/` folder out of SPT. Check that **Covered pickup** is enabled on the host and restart it after updating.

In a headless raid on Reserve, the HH-60 lowered the hook but the crew stayed quiet around nearby bots. The host now tells the caller which bots are hostile. I haven’t tested that change in a raid yet. If you only need the hoist, use **Heli pickup**.

## Co-op mortar

Install [Bring Back Artillery Strikes](https://sp-mod.com/index.php/mod/3182/bring-back-artillery-strikes) and [Fika Sync](https://sp-mod.com/index.php/addon/170/fika-sync-bring-back-artillery-strikes) by Harmony on each client and the headless host. Keep one copy of Fika Sync per install. Check the TSC folder for older copies.

## Troubleshooting

- **“Fulton case unconfirmed by a teammate” while playing alone?** On a headless host, Fulton can count bots as teammates and add 18 or 28 seconds to the return flight. If you can see the case, grab a harness and clip in as usual. If a real teammate can't see it, check that everyone has the same TSC build.

- **Service locked on a headless host?** Check the TSC build on both PCs. Look for `TSC dedicated services ready.` and the host's service settings in the client's `BepInEx/LogOutput.log`.
- **Lost access after a restart?** Refresh TSC and check that the caller has unlocked Pilot.
- **Can't see a pickup?** Save both players' logs from the same raid. Include the map, caller, host type and versions in your [bug report](https://discord.gg/CKM7e8AfS). Remove tokens and profile data first.

## Known limits

We tested UAV scans, Cargo Transfer and Double Pass on a headless host. We also tested Fulton solo and with two riders in a player-hosted raid. Co-op mortar sync worked in a headless test on Fika 2.4.6.

Fulton and Covered pickup are still experimental on headless hosts. The separate A-10 option also needs more testing there. Cargo delivery after reconnecting needs more testing. If the server crashes or stays offline before a payment settles, you may get a refund for a service you already used.
