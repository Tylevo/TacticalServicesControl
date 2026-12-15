[← Tactical Services Control](README.md)

# Build TSC 2.0

To play, install the [full TSC ZIP](docs/dependencies.md). If you build from source without the [wrist pack](docs/client-content.md#wrist-uplink), both Uplinks use the handheld model.

## Run checks without the game

Use PowerShell, Git, the **.NET SDK 10.0.201** pinned in `global.json` and Node.js 22. Run this from the repository root.

```powershell
./tools/verify-ci.ps1
```

This checks release metadata, source files, package layouts and regression tests. The [GitHub workflow](.github/workflows/verify.yml) also runs the HH-60 exporter tests with Python 3.11.

## Build the plugins

1. Prepare an external **SPT 4.1.6** installation with [UnityToolkit 2.0.3](tools/dependencies/unitytoolkit/README.md), WTT CommonLib 3.0.8 and the Fika 2.4.6 client references for the interop project.
2. Copy [Shared.User.props.example](Shared.User.props.example) to `Shared.User.props`. Set `SptDir` to the installation root containing `BepInEx` and `SPT_Runtime`. Set `SptSharedAssembliesDir` to the external reference folder containing `410x/hollowed.dll` from the matching SPT.Modules build.
3. Build the solution. The five projects include the HH-60 code in the main client.

```powershell
dotnet build ./SamSWAT.FireSupport.ArysReloaded.sln -c "SPT-4.1 Release"
```

Keep game references and dependency binaries outside the checkout. [Seasonal Modifiers](docs/seasonal-modifiers-integration.md) uses a separate integration API.

## Package a release

Start from a clean commit. Supply the [wrist pack and HH-60 payload](docs/client-content.md), the original baseline archive and fresh output paths outside the checkout. Replace the example paths with your own.

```powershell
$env:TSC_WRIST_PACK = 'C:\BuildInputs\tsc_wrist_device.tscpack'
$env:TSC_HH60_PAYLOAD = 'C:\BuildInputs\HH60\payload'
$verify = @{
    SptDir = 'C:\BuildReferences\TSC'
    SptSharedAssembliesDir = 'C:\BuildReferences\EFT'
    EvidencePath = 'C:\BuildOutput\tsc-build.json'
}
./tools/verify-local.ps1 @verify

$package = @{
    BaselineAssetArchive = 'C:\BuildInputs\Tylevo.TacticalServicesControl-v1.0.8-SPT4.0.13.zip'
    OutputDirectory = 'C:\BuildOutput\tsc-candidate'
    BuildEvidencePath = $verify.EvidencePath
}
./tools/New-ReleasePackage.ps1 @package
```

The evidence file must be new and the output folder empty or new. The packager checks all five DLLs against the verified commit, then compares the staged files with the extracted ZIP. Keep the evidence file and content report outside the download. To stage the [optional quest pack](addons/pilot-questline/README.md) separately, add `-IncludePilotQuestline` to the package command.

Keep [license notices](THIRD_PARTY_NOTICES.md) with their assets. Game assemblies, dependency installs, logs, profiles and local configuration stay out of the package.
