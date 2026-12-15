[← TSC guides](README.md)

# Fulton Skyhook

**Fulton Skyhook comes with TSC 2.0.** One pickup covers up to four riders. On Balanced it costs ₽500,000 whether you’re alone or with friends. Pick a flat clearing away from trees, power lines and the edge of the map.

## Start a pickup

Buy **Fulton Skyhook** from Pilot before the raid or choose **Buy → Extraction → Fulton Skyhook** on your Uplink. Use **Deploy** for a saved pickup. Look for a balloon canister and a separate harness case. If there's no room for a parachute drop, the kit can appear beside you.

If you brought a **Fulton STARS surface-to-air recovery kit** from Pilot, the pickup is already paid for. Right-click the kit and choose **Deploy Fulton kit**, or interact with it on the ground.

## Clip in

1. Use **F** at the canister to launch the balloon. Only one person needs to do this.
2. Step up to the separate case and press **F** to put on a harness. The case holds four, even in solo raids.
3. Return to the canister and press **F** to clip in. Wait for confirmation and stay nearby.
4. The plane catches the line and lifts each rider in sequence. You can leave alone without waiting for a second rider.

Missed the first pass? The plane can circle once if it has time and room. Press **End** to cancel before the catch. If your kit drops to the ground, pick it back up. Once the plane catches the line, the pickup is spent.

## Multiplayer

In player-hosted raids, the host calls Fulton. On a [headless host](fika.md), anyone with access can call it. Headless pickups are experimental. Only one can run at a time.

There's a clip on each side of the canister. Spread out and take the clip closest to you. You can ride along even if you aren't in the caller's group.

## Cargo Fulton

If you're solo or hosting the raid, you can send a backpack home. Carry a kit **outside the bag you're sending**. Right-click the bag or interact with it on the ground and choose **Fulton to stash**. Leave both items in place until the catch.

Pilot sends the bag by mail after the raid. Quest items can't go in the shipment. The map must support item delivery. For loose items, use [helicopter cargo](usage.md#send-cargo-home).

## Troubleshooting

- **“Fulton case unconfirmed by a teammate” when you're alone?** A [headless host](fika.md#troubleshooting) can count bots as teammates. If you see the case, grab a harness and clip in as usual. The plane may take up to 28 seconds longer to return.

- **No prompt?** Move closer and face the case or canister. The harnesses are in a separate case. If there’s no room for both pieces, move to flatter ground and try again.
- **Seeing placeholder models?** Restore the complete `Tylevo.TacticalServicesControl.Fulton` folder from the same ZIP as the main plugin. Look for `TSC Fulton props loaded` and `TSC Fulton four-person case ready` in `BepInEx/LogOutput.log`.
- **Prefer fewer effects?** Turn off **F12 → Display → Fulton ride effects** to disable the pickup blur, dark edges and wind. The exit fade stays on. For the individual camera settings, close the game and open `BepInEx/config/com.tylevo.tsc2.fulton.cfg`.

<details>
<summary>Fulton config file settings</summary>

| Setting | Default | Range |
| --- | ---: | --- |
| Balloon rise seconds | 4 | 2–30 |
| Aircraft approach seconds | 10 | 4–60 |

These settings cover individual stages. Delivery, the turn and any extra approach add time.

</details>
