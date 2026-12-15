# Pilot Questline

This optional add-on gives you three quests to earn the Uplink and unlock Pilot's services. Without it, you can buy both right away.

## Install

Install **Tactical Services Control 2.0.0 for SPT 4.1.6** and its dependencies first. If you already have Pilot Questline 1.3.12 or 1.3.13 for SPT 4.1.5, you can keep it. The quests are the same.

1. Stop the SPT server. Back up your profiles and TSC storage.
2. Merge the add-on's `SPT_Runtime` folder into your SPT folder. In Fika, only the server needs the add-on.
3. Check for `SPT_Runtime/user/mods/Tylevo.TacticalServicesControl/addons/pilot-questline/addon.json`.
4. Restart the server.

On an existing profile, Pilot may already be visible. You still need to finish the quests to buy services or a replacement phone. Borrowing a phone won't skip the quests.

## Quests

1. **Open Channel**. At level 5, give Mechanic 2 Wires and 2 Capacitors to unlock Pilot.
2. **Some Assembly Required**. Give Pilot a Broken GPhone, Electronic components and a Screwdriver. Neither handover needs found-in-raid items.
3. **Back on the Air**. Install Pilot's Radio repeater at the weather station antenna on Shoreline. It takes 40 seconds. Survive Shoreline and turn in the quest for your Uplink and access to services.

Pilot gives you one repeater. Replacements cost ₽20,000. Once you've installed it, you can finish the survival requirement in a later raid. You need a Survived result. A run-through, death, MIA or disconnect won't count.

Replacement phones cost ₽50,000 by default. Phones don't spawn as random loot. The server sets service prices and limits.

## Remove

**Back up your profile and TSC storage first.** Stop the server, move the entire `pilot-questline` folder out of the mod and restart. Removing only the manifest leaves a broken install.

SPT clears quest records when the definitions are missing. If you reinstall the add-on, restore a matching profile backup or expect to repeat the quests. You keep your phones and regain immediate access to Pilot while the add-on is absent.
