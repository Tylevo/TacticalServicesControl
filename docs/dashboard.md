[← TSC guides](README.md)

# Server dashboard

Start the SPT server and open **SIC → Mod pages → Tactical Services Control** from the launcher. Set prices, cooldowns and available services here. Use **F12** for your own controls and colors.

## Save settings

| Button | What it does |
| --- | --- |
| **Save Config** | Applies your edits and saves `config/tsc-config.json`. |
| **Reload Config** | Gets the settings the server is using now. |
| **Reload From Disk** | Reads and applies the saved file. |

If you use **SIC → Config Editor → Mods → Tactical Services Control** instead, choose **Apply to Runtime** and then **Save to Disk** to keep the change after a restart. If someone else saved first, note your edits and reload the current settings before trying again.

## Gameplay presets

New installs use **Balanced** with a three-minute cooldown and two stored uses per service. Choose **Casual** for shorter cooldowns, **Hardcore** for tighter limits, **Barter** for item payments or **Classic 1.3.12** for the older defaults.

**Upgrading?** Your saved service prices stay in place. To change just the prices, pick **Balanced** and select prices under **Apply to**. Check the currency before saving. Pilot’s two Uplink offers update with the mod.

1. Select a preset and choose what to change under **Apply to**. You can limit changes to prices or a service category.
2. Choose **Preview preset** and check each price and currency. Changing a currency alone **doesn't convert the amount**.
3. Select **Apply to draft**, make any adjustments, then **Save Config**.

Each service can cost RUB, USD, EUR, GP coins or Bitcoin. The caller pays from their stash. In phone mode, deploying spends a stored use. It never buys one automatically.

| Service | Balanced price |
| --- | ---: |
| Focused Sweep | ₽60,000 |
| UAV | ₽150,000 |
| Cargo transfer | ₽225,000 |
| Mortar | ₽275,000 |
| Heli pickup | ₽325,000 |
| A-10 | ₽400,000 |
| Fulton Skyhook | ₽500,000 |
| Double Pass | ₽700,000 |
| Covered pickup | ₽750,000 |

Pilot sells the handheld Uplink for ₽100,000. The wrist upgrade costs one handheld Uplink plus ₽50,000. These two offers are separate from service presets.

One Fulton call covers up to four riders. Pilot’s kit uses the same price. Setting it to zero removes the kit from his store.

Double Pass takes 35 to 45 seconds between passes. Older presets with shorter delays use 35 seconds.

## Share a preset

**Save current as preset** stores the draft in the host's `config/presets/` folder. It doesn't change the live settings. **Export current JSON** and **Get share code** both include unsaved edits.

To import, use **Open JSON file** or paste a `TSC1.` code into **Preview pasted preset**. Review the values, apply to draft and save. Back up the preset folder with your server configuration.

## UH-60 cargo grid size

Under **UH-60 Services**, set **Cargo Grid Columns** (0–10) and **Cargo Grid Rows** (0–30). A zero keeps that dimension at the game's default. Changes apply the next time the transfer screen opens. Headless hosts always use the default grid size.

## Access

Keep the dashboard local. The server stores its admin token in `config/tsc-admin-token.txt`. Keep it out of screenshots, support requests and shared presets. See [Security](../SECURITY.md) and [Privacy](../PRIVACY.md).
