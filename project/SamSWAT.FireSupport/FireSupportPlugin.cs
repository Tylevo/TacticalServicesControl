using BepInEx;
using BepInEx.Logging;
using SamSWAT.FireSupport.ArysReloaded.Unity;
using SPT.Reflection.Patching;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace SamSWAT.FireSupport.ArysReloaded;

[BepInPlugin(ModMetadata.GUID, "Tylevo-TacticalServicesControl", ModMetadata.VERSION)]
[BepInIncompatibility(LegacyPluginSettings.PreviousGuid)]
[BepInDependency("com.SPT.core", ModMetadata.TARGET_SPT_VERSION)]
[BepInDependency("com.arys.unitytoolkit", "2.0.3")]
[BepInDependency("com.wtt.commonlib", "3.0.0")]
// Optional: the Mortar strike service uses Mortar Strikes by harmonyzt when it is installed.
[BepInDependency(Integration.MortarBridge.MortarGuid, BepInDependency.DependencyFlags.SoftDependency)]
// TSC is a derivative replacement for Arys' Fire Support and shares its
// assembly identity for bundle compatibility; running both corrupts type and
// bundle resolution, so BepInEx must never load them together.
[BepInIncompatibility("com.samswat.firesupport.arysreloaded")]
public class FireSupportPlugin : BaseUnityPlugin
{
	private readonly List<UpdatableComponentBase> _componentsToUpdate = [];
	private Predicate<UpdatableComponentBase> _isMarkedForRemovalPredicate;

	public static FireSupportPlugin Instance { get; private set; }

	internal static ClientContent Content { get; private set; }
	internal static string Directory { get; private set; }
	internal static ManualLogSource LogSource { get; private set; }

	private void Awake()
	{
		var assembly = Assembly.GetExecutingAssembly();

		Instance = this;
		LogSource = Logger;
		Directory = Path.GetDirectoryName(assembly.Location);
		Content = new ClientContent(Directory);

		new PatchManager(this, true).EnablePatches();

		LegacyPluginSettings.Import(this);
		PluginSettings.Initialize(Config);
		FireSupportServerConfigClient.Initialize();
		gameObject.AddComponent<UavPhoneHotkeyController>();
		gameObject.AddComponent<UplinkArmTabletController>();
		gameObject.AddComponent<RemoteArmPresenter>();
		gameObject.AddComponent<TscHh60Visual.Hh60Controller>().Initialize(Directory, Logger);
	}

	private void Update()
	{
		UpdateComponents();
	}

	public void RegisterComponent(UpdatableComponentBase component)
	{
		_componentsToUpdate.Add(component);
	}

	private void UpdateComponents()
	{
		if (_componentsToUpdate.Count == 0)
		{
			return;
		}

		_componentsToUpdate.RemoveAll(_isMarkedForRemovalPredicate ??= UpdatableComponentBase.IsMarkedForRemoval);

		int count = _componentsToUpdate.Count;
		for (var i = 0; i < count; i++)
		{
			UpdatableComponentBase component = _componentsToUpdate[i];

			if (!component.IsMarkedForRemoval() && component.HasFinishedInitialization)
			{
				component.ManualUpdate();
			}
		}
	}
}
