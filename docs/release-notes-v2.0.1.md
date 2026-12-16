# Tylevo's Tactical Services Control v2.0.1

**SPT 4.1.6** · [Install guide](https://github.com/Tylevo/TacticalServicesControl/blob/main/docs/dependencies.md) · [Discord](https://discord.gg/CKM7e8AfS)

- **Fulton** could fail to load after an upgrade because BepInEx still saw TSC 1.3.13. Installing the full 2.0.1 ZIP refreshes the plugin versions automatically.
- **BTR delivery** could send the same bag every 30 seconds. TSC now checks the contents of each bag even when SPT changes the item IDs. If the server can't verify a delivery, it pauses that package and keeps the items in the queue. Other deliveries still go through.

## Updating

Close the game, launcher and server. Back up your profiles and TSC's `config` and `storage` folders. If you're coming from 1.x, empty the extra special slot before upgrading.

Extract **`Tylevo.TacticalServicesControl-v2.0.1-SPT4.1.6.zip`** into your SPT folder and replace matching files. Keep both TSC plugin folders, including Fulton. For Fika, update the server, every client and the headless host together.

**Already getting duplicate mail?** Leave the extra copies unclaimed. This update keeps existing mail. If the server logs `TSC paused BTR package`, send the package ID in [Discord](https://discord.gg/CKM7e8AfS). Keep your profile files private.
