using System;
using System.Reflection;
using BepInEx.Bootstrap;
using Comfort.Common;
using EFT;
using UnityEngine;

namespace TscHh60Visual
{
    public sealed partial class Hh60Controller
    {
        internal static bool TryGetLocalRaid(out GameWorld world, out Player caller, out string reason)
        {
            world = Singleton<GameWorld>.Instance;
            caller = world == null ? null : world.MainPlayer;
            // With Fika, only a raid that this game hosts may fly the escort.
            if (!FikaAllowsEscort(out reason)) return false;
            var game = Singleton<AbstractGame>.Instance;
            if (world == null || caller == null || !caller.IsYourPlayer || caller.IsAI ||
                caller.HealthController == null || !caller.HealthController.IsAlive || game == null ||
                (game.Status != GameStatus.Started && game.Status != GameStatus.Running))
            {
                reason = "A live solo raid is required.";
                return false;
            }
            for (var type = world.GetType(); type != null; type = type.BaseType)
                if (type.Name.IndexOf("Hideout", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    reason = "Covered pickup is unavailable in the hideout.";
                    return false;
                }
            // Accommodate unfamiliar networking plugins by refusing additional human actors.
            foreach (var player in world.AllAlivePlayersList)
                if (player != null && player != caller && !player.IsAI)
                {
                    reason = "Covered pickup requires a solo raid or a supported headless host.";
                    return false;
                }
            reason = null;
            return true;
        }

        internal static bool DedicatedPickupAvailable(bool asHost, out string reason)
        {
            if (!IsReady || !IsPickupPeer(asHost))
            {
                reason = "Use the same TSC ZIP on the headless host and every client.";
                return false;
            }
            reason = null;
            return asHost || TryGetPickupCaller(out _, out _, out reason);
        }

        private static bool IsPickupPeer(bool asHost)
        {
            if (!Chainloader.PluginInfos.TryGetValue("com.fika.core", out var info)) return false;
            Type utils = info?.Instance?.GetType().Assembly.GetType("Fika.Core.Main.Utils.FikaBackendUtils", false);
            return FikaFlag(utils, "IsServer") == asHost && FikaFlag(utils, "IsClient") == !asHost &&
                   FikaFlag(utils, "IsHeadless") == asHost;
        }

        private static bool TryGetPickupCaller(out GameWorld world, out Player caller, out string reason)
        {
            world = Singleton<GameWorld>.Instance;
            caller = world == null ? null : world.MainPlayer;
            var game = Singleton<AbstractGame>.Instance;
            if (world == null || caller == null || !caller.IsYourPlayer || caller.IsAI ||
                caller.HealthController == null || !caller.HealthController.IsAlive || game == null ||
                (game.Status != GameStatus.Started && game.Status != GameStatus.Running))
            {
                reason = "A live player in the dedicated raid is required.";
                return false;
            }
            reason = null;
            return true;
        }

        private static bool FikaAllowsEscort(out string reason)
        {
            bool loaded = Chainloader.PluginInfos.TryGetValue("com.fika.core", out var info);
            if (!loaded) return EscortBenchSafetyPolicy.FikaAllowsLocalEscort(false, null, null, null, out reason);
            Type utils = null;
            try { utils = info?.Instance?.GetType().Assembly.GetType("Fika.Core.Main.Utils.FikaBackendUtils", false); }
            catch (Exception error) { Log?.LogWarning("[CoveredPickup] Fika raid role lookup failed: " + error.GetBaseException().Message); }
            return EscortBenchSafetyPolicy.FikaAllowsLocalEscort(true, FikaFlag(utils, "IsServer"), FikaFlag(utils, "IsClient"),
                FikaFlag(utils, "IsHeadless"), out reason);
        }

        private static bool? FikaFlag(Type utils, string name)
        {
            try
            {
                var property = utils?.GetProperty(name, BindingFlags.Public | BindingFlags.Static);
                if (property == null || property.PropertyType != typeof(bool)) return null;
                return (bool)property.GetValue(null, null);
            }
            catch { return null; }
        }
    }
}
