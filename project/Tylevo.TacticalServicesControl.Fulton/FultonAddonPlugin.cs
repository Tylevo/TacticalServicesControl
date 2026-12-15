using BepInEx;
using SamSWAT.FireSupport.ArysReloaded.Integration;
using SamSWAT.FireSupport.ArysReloaded.Unity;
using SPT.Reflection.Patching;
using System;
using System.IO;
using System.Collections.Generic;
using SamSWAT.FireSupport.ArysReloaded.Patches;
using System.Reflection;

namespace SamSWAT.FireSupport.ArysReloaded.Fulton;

/// <summary>Make the bundled Fulton service available after its interaction and ride patches start.</summary>
[BepInPlugin(FultonBridge.AddonGuid, "Tylevo-TacticalServicesControlFulton", ModMetadata.VERSION)]
[BepInDependency(ModMetadata.GUID, ModMetadata.VERSION)]
public class FultonAddonPlugin : BaseUnityPlugin
{
#if TSC_PRIVATE_FILMING
	private void Start() => FultonFilmSetup.Bind();
	private void OnDestroy() => FultonFilmSetup.Unbind();
#endif
	/// <summary>This add-on's plugin folder. Its props and textures are in assets/content/fulton.</summary>
	internal static string Directory { get; private set; }

	private void Awake()
	{
		Directory = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);

		// First: TSC must accept this build, because the rest of the add-on runs TSC's own code.
		var addon = new FultonAddonApi();
		if (!FultonBridge.AcceptBuild(addon, global::SamSWAT.FireSupport.ArysReloaded.ModMetadata.VERSION))
		{
			Logger.LogError("TSC did not accept this TSC Fulton plugin build. The Fulton Skyhook stays off.");
			return;
		}

		// SPT's auto-patch loop logs each failure and proceeds. For Fulton a
		// missing interaction patch would leave paid players unable to board.
		PatchManager manager = null;
		var applied = new Stack<ModulePatch>();
		try
		{
			manager = new PatchManager(this, false);
			LegacyPluginSettings.Import(this);
			FultonSettings.Initialize(Config);
			ModulePatch[] required =
			{
				new FultonInteractionPatch(), new FultonMoveAxesPatch(), new FultonCommandPatch(),
				new FultonDanglePosePatch(), new FultonDangleCameraPatch(),
				new FultonKitLootInitPatch(), new FultonKitActionsPatch(), new FultonKitInventoryMenuPatch(),
				new FultonKitIconPatch(), new FultonKitSpritePatch(), new FultonKitPreviewPatch(),
				new FultonKitPoolReturnPatch()
			};
			foreach (var patch in required)
			{
				applied.Push(patch);
				manager.EnablePatch(patch);
			}
			if (gameObject.AddComponent<FultonSpectator>() == null)
				throw new InvalidOperationException("The Fulton spectator component could not be created.");
			ArmPoseSync.CaptureDress = FultonDangleRig.CaptureDress;
			ArmPoseSync.InFulton = () => FultonDangleRig.Current?.IsRunning == true;
			FultonBridge.SetReady(addon);
		}
		catch (Exception ex)
		{
			Logger.LogError($"Fulton remains locked because startup failed: {ex}");
			while (applied.Count > 0)
			{
				try { manager.DisablePatch(applied.Pop()); }
				catch (Exception cleanup) { Logger.LogWarning($"Fulton patch cleanup failed: {cleanup.Message}"); }
			}
			return;
		}

#if TSC_PRIVATE_FILMING
		if (UnityEngine.Application.isBatchMode) return;
		gameObject.AddComponent<FultonDevTrigger>();
		gameObject.AddComponent<FultonPoseLab>();
		gameObject.AddComponent<FultonFollowCamera>();
		gameObject.AddComponent<FultonAircraftCamera>();
#endif
	}
}
