[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$toolsRoot = Split-Path $PSScriptRoot -Parent
$repositoryRoot = Split-Path $toolsRoot -Parent
. (Join-Path $toolsRoot 'PackageContract.ps1')
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Assert-Rejected([scriptblock] $Action, [string] $Description) {
    $rejected = $false
    try { & $Action | Out-Null } catch { $rejected = $true }
    if (-not $rejected) { throw "Expected rejection: $Description" }
    Write-Host "PASS $Description"
}
function Write-Fixture([string] $Root, [string] $Relative, [byte[]] $Bytes) {
    $destination = Join-Path $Root $Relative
    [void] [IO.Directory]::CreateDirectory((Split-Path $destination -Parent))
    [IO.File]::WriteAllBytes($destination, $Bytes)
}

$temporaryRoot = Join-Path ([IO.Path]::GetTempPath()) ('tsc-package-contract-' + [Guid]::NewGuid().ToString('N'))
[void] [IO.Directory]::CreateDirectory($temporaryRoot)
try {
    $manifestText = Get-Content -LiteralPath (Join-Path $toolsRoot 'package-layout.allowlist.json') -Raw
    $plugin = Join-Path $temporaryRoot 'test.dll'
    [IO.File]::WriteAllBytes($plugin, [byte[]] (1, 2, 3))
    $stamp = Get-TscPluginTimestamp $plugin
    if ($stamp.Year -lt 2000 -or $stamp.Second % 2 -ne 0 -or $stamp -ne (Get-TscPluginTimestamp $plugin)) {
        throw 'Unstable BepInEx ZIP timestamp.'
    }
    [IO.File]::WriteAllBytes($plugin, [byte[]] (1, 2, 4))
    if ($stamp -eq (Get-TscPluginTimestamp $plugin)) { throw 'Changed DLL would reuse its cached plugin ID.' }
    Write-Host 'PASS deterministic plugin timestamp changes with DLL contents'

    $manifest = $manifestText | ConvertFrom-Json
    Assert-TscOnlyPackageContract -Manifest $manifest
    Write-Host 'PASS reviewed manifest declares five TSC DLLs, eight Unity bundles, the wrist pack and HH-60 assets'
    foreach ($root in $manifest.installRoots) {
        $changed = $manifestText | ConvertFrom-Json
        $changed.copiedFiles = @($changed.copiedFiles | Where-Object { $_.destination -cne "$root/LICENSE" })
        Assert-Rejected { Assert-TscOnlyPackageContract $changed } "missing LICENSE in $root"
    }
    foreach ($missing in @('audio/tsc_harness.tscdata', 'ui/tsc_ui.tscdata', 'ui/TypeNotices.txt', 'vehicles/tsc_recon.tscdata')) {
        $changed = $manifestText | ConvertFrom-Json
        $changed.mirrors[0].files = @($changed.mirrors[0].files | Where-Object { $_ -cne "assets/content/$missing" })
        Assert-Rejected { Assert-TscOnlyPackageContract $changed } "missing $missing"
    }
    $changed = $manifestText | ConvertFrom-Json
    $changed.hh60Payload.root = 'BepInEx/plugins/TscHh60Visual/payload'
    Assert-Rejected { Assert-TscOnlyPackageContract $changed } 'separate HH-60 payload'
    $changed = $manifestText | ConvertFrom-Json
    $changed.buildArtifacts += [pscustomobject]@{ destination = 'BepInEx/plugins/TscHh60Visual/TscHh60Visual.dll' }
    Assert-Rejected { Assert-TscOnlyPackageContract $changed } 'standalone HH-60 plugin'
    $wrongPath = $manifestText | ConvertFrom-Json
    $wrongPath.wristDevicePack.path = "BepInEx/plugins/Tylevo.TacticalServicesControl/unknown.dll"
    Assert-Rejected { Assert-TscOnlyPackageContract $wrongPath } "wrist pack cannot introduce an executable"

    foreach ($missing in @('assets/content/fulton/fulton_props.json', 'assets/content/fulton/fulton_case_normal.png',
            'assets/content/fulton/fulton_neptune_albedo.jpg', 'db/CustomItems/FultonKit.json', 'db/CustomAssortSchemes/pilot_fulton_kit.json')) {
        $changed = $manifestText | ConvertFrom-Json
        $mirror = $changed.mirrors | Where-Object { $_.files -ccontains $missing }
        $mirror.files = @($mirror.files | Where-Object { $_ -cne $missing })
        Assert-Rejected { Assert-TscOnlyPackageContract $changed } "missing Fulton file: $missing"
    }

    # Fixture payloads test inventory/security rules without checking in,
    # loading, or downloading game and dependency assemblies.
    $fixtureBytes = [Text.Encoding]::UTF8.GetBytes('synthetic-package-fixture')
    $packageRoot = Join-Path $temporaryRoot 'package'
    foreach ($mirror in $manifest.mirrors) {
        foreach ($relative in $mirror.files) {
            $bytes = $fixtureBytes
            if ($relative -match '\.tscdata$|/(TypeNotices|tsc_flight)\.txt$') {
                $bytes = [IO.File]::ReadAllBytes((Join-Path $repositoryRoot "$($mirror.source)/$relative"))
            }
            Write-Fixture $packageRoot ($mirror.destination + '/' + $relative) $bytes
        }
    }
    foreach ($artifact in $manifest.buildArtifacts) { Write-Fixture $packageRoot $artifact.destination $fixtureBytes }
    $license = [IO.File]::ReadAllBytes((Join-Path $repositoryRoot 'LICENSE'))
    foreach ($file in $manifest.copiedFiles) {
        if ($file.source -ceq 'LICENSE') { Write-Fixture $packageRoot $file.destination $license }
        elseif ($file.source -ceq 'extras/hh60-visual/THIRD_PARTY_NOTICES.txt') {
            Write-Fixture $packageRoot $file.destination ([IO.File]::ReadAllBytes((Join-Path $repositoryRoot $file.source)))
        }
        else { Write-Fixture $packageRoot $file.destination $fixtureBytes }
    }
    foreach ($file in $manifest.baselineAssetArchive.files) { Write-Fixture $packageRoot $file.path $fixtureBytes }
    $manifest.wristDevicePack.length = $fixtureBytes.Length
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $manifest.wristDevicePack.sha256 = [BitConverter]::ToString($sha.ComputeHash($fixtureBytes)).Replace('-', '') }
    finally { $sha.Dispose() }
    $payload = $manifest.hh60Payload.root
    $assets = @(foreach ($folder in @('meshes','textures')) {
        $count = if ($folder -eq 'meshes') { 117 } else { 166 }
        for ($i = 0; $i -lt $count; $i++) {
            $leaf = '{0}/{1:D4}.bin' -f $folder,$i
            Write-Fixture $packageRoot "$payload/$leaf" $fixtureBytes
            [pscustomobject]@{file=$leaf;sha256=$manifest.wristDevicePack.sha256}
        }
    })
    $synthetic = [ordered]@{schema=2;crew=@(1..5);meshes=@(1..117);textures=@(1..166);files=$assets} | ConvertTo-Json -Depth 6 -Compress
    Write-Fixture $packageRoot "$payload/scene.json" ([Text.Encoding]::UTF8.GetBytes($synthetic))
    $manifest.hh60Payload.sceneSha256 = (Get-FileHash -LiteralPath (Join-Path $packageRoot "$payload/scene.json")).Hash
    $manifestText = $manifest | ConvertTo-Json -Depth 32
    $fixtureManifestPath = Join-Path $temporaryRoot 'manifest.json'
    [IO.File]::WriteAllText($fixtureManifestPath, $manifestText, [Text.UTF8Encoding]::new($false))
    $checker = Join-Path $toolsRoot 'Test-PackageLayout.ps1'
    Assert-Rejected { & $checker -Path $packageRoot -ManifestPath $fixtureManifestPath -SourceRoot $repositoryRoot } 'missing wrist pack'
    $wrong = [byte[]] $fixtureBytes.Clone()
    $wrong[0] = 0
    Write-Fixture $packageRoot $manifest.wristDevicePack.path $wrong
    Assert-Rejected { & $checker -Path $packageRoot -ManifestPath $fixtureManifestPath -SourceRoot $repositoryRoot } 'wrong wrist pack checksum'
    $wrongZip = Join-Path $temporaryRoot 'wrong-wrist.zip'
    [IO.Compression.ZipFile]::CreateFromDirectory($packageRoot, $wrongZip)
    Assert-Rejected { & $checker -Path $wrongZip -ManifestPath $fixtureManifestPath -SourceRoot $repositoryRoot } 'wrong wrist pack in ZIP'
    Write-Fixture $packageRoot $manifest.wristDevicePack.path $fixtureBytes
    & $checker -Path $packageRoot -ManifestPath $fixtureManifestPath -SourceRoot $repositoryRoot
    $zipPath = Join-Path $temporaryRoot 'valid.zip'
    [IO.Compression.ZipFile]::CreateFromDirectory($packageRoot, $zipPath)
    & $checker -Path $zipPath -ManifestPath $fixtureManifestPath -SourceRoot $repositoryRoot
    Write-Host 'PASS complete TSC-only directory and ZIP'
    foreach ($relative in @('LICENSE', 'assets/content/ui/tsc_ui.tscdata')) {
        $item = $manifest.installRoots[0] + '/' + $relative
        $original = [IO.File]::ReadAllBytes((Join-Path $packageRoot $item))
        Write-Fixture $packageRoot $item $fixtureBytes
        Assert-Rejected { & $checker -Path $packageRoot -ManifestPath $fixtureManifestPath -SourceRoot $repositoryRoot } "modified $relative"
        Write-Fixture $packageRoot $item $original
    }

    foreach ($leaf in @('scene.json', 'meshes/0000.bin', 'textures/0165.bin')) {
        $original = [IO.File]::ReadAllBytes((Join-Path $packageRoot "$payload/$leaf"))
        Write-Fixture $packageRoot "$payload/$leaf" $wrong
        Assert-Rejected { & $checker -Path $packageRoot -ManifestPath $fixtureManifestPath -SourceRoot $repositoryRoot } "modified HH-60 $leaf"
        $bad = Join-Path $temporaryRoot ('wrong-' + [IO.Path]::GetFileName($leaf) + '.zip')
        [IO.Compression.ZipFile]::CreateFromDirectory($packageRoot, $bad)
        Assert-Rejected { & $checker -Path $bad -ManifestPath $fixtureManifestPath -SourceRoot $repositoryRoot } "modified HH-60 $leaf in ZIP"
        Write-Fixture $packageRoot "$payload/$leaf" $original
    }
    $forbiddenPaths = @(
        "$payload/collider-overlay.json",
        "$payload/icebreaker_scenes.bundle",
        'BepInEx/plugins/UnityToolkit/UnityToolkit.dll',
        'BepInEx/plugins/UnityToolkit/Assemblies.jsonc',
        'BepInEx/patchers/UnityToolkit/UnityToolkit-Prepatcher.dll',
        'BepInEx/plugins/Tylevo.TacticalServicesControl/UnityToolkit.dll',
        'BepInEx/plugins/Tylevo.TacticalServicesControl/UnityToolkit-Prepatcher.dll',
        'BepInEx/plugins/Tylevo.TacticalServicesControl/Unity.Collections.dll',
        'BepInEx/plugins/Tylevo.TacticalServicesControl/VContainer.dll',
        'BepInEx/plugins/Tylevo.TacticalServicesControl/System.Runtime.CompilerServices.Unsafe.dll',
        'BepInEx/plugins/Tylevo.TacticalServicesControl/Assembly-CSharp.dll',
        'BepInEx/plugins/Tylevo.TacticalServicesControl/WTT-ClientCommonLib.dll',
        'BepInEx/plugins/Tylevo.TacticalServicesControl/Fika.Core.dll',
        'BepInEx/plugins/Tylevo.TacticalServicesControl/unknown-third-party.dll',
        'SPT_Runtime/user/mods/Tylevo.TacticalServicesControl/SPTarkov.Server.Core.dll',
        'SPT_Runtime/user/mods/Tylevo.TacticalServicesControl/UnityToolkit.dll',
        'SPT_Runtime/user/mods/Tylevo.TacticalServicesControl/unknown-third-party.dll',
        'SPT_Runtime/user/mods/Tylevo.TacticalServicesControl/config/tsc-config.json',
        'SPT_Runtime/user/mods/Tylevo.TacticalServicesControl/storage/authorizations.json',
        'SPT_Runtime/user/mods/Tylevo.TacticalServicesControl/addons/pilot-questline/addon.json',
        'SPT_Runtime/user/mods/Tylevo.TacticalServicesControl/db/CustomQuests/5a7c2eca46aef81a7ca2145d/Quests/open_channel.json',
        'SPT_Runtime/user/mods/Tylevo.TacticalServicesControl/db/CustomAssortSchemes/pilot_repeater.json',
        'SPT_Runtime/user/profiles/private-profile.json'
    )
    foreach ($relative in $forbiddenPaths) {
        Write-Fixture $packageRoot $relative $fixtureBytes
        Assert-Rejected { & $checker -Path $packageRoot -ManifestPath $fixtureManifestPath -SourceRoot $repositoryRoot } "directory rejects $relative"
        $badZipPath = Join-Path $temporaryRoot 'forbidden.zip'
        [IO.Compression.ZipFile]::CreateFromDirectory($packageRoot, $badZipPath)
        Assert-Rejected { & $checker -Path $badZipPath -ManifestPath $fixtureManifestPath -SourceRoot $repositoryRoot } "ZIP rejects $relative"
        [IO.File]::Delete($badZipPath)
        [IO.File]::Delete((Join-Path $packageRoot $relative))
    }

    $probe = Join-Path $packageRoot $manifest.buildArtifacts[0].destination
    [IO.File]::Delete($probe)
    Assert-Rejected { & $checker -Path $packageRoot -ManifestPath $fixtureManifestPath -SourceRoot $repositoryRoot } 'missing required TSC DLL'
    [IO.File]::WriteAllBytes($probe, $fixtureBytes)

    $changed = $manifestText | ConvertFrom-Json
    $changed | Add-Member -NotePropertyName bundledDependencies -NotePropertyValue @()
    Assert-Rejected { Assert-TscOnlyPackageContract $changed } 'legacy dependency exception even when empty'
    $changed = $manifestText | ConvertFrom-Json
    $changed.exactCounts | Add-Member -NotePropertyName bundledDlls -NotePropertyValue 0
    Assert-Rejected { Assert-TscOnlyPackageContract $changed } 'legacy bundled DLL count even when zero'
    $changed = $manifestText | ConvertFrom-Json
    $changed.schemaVersion = 4
    Assert-Rejected { Assert-TscOnlyPackageContract $changed } 'old bundling manifest schema'
    $changed = $manifestText | ConvertFrom-Json
    $changed.installRoots += 'BepInEx/plugins/UnityToolkit'
    Assert-Rejected { Assert-TscOnlyPackageContract $changed } 'extra dependency install root'
    $changed = $manifestText | ConvertFrom-Json
    $changed.exactCounts.'.dll' = 18
    Assert-Rejected { Assert-TscOnlyPackageContract $changed } 'expanded DLL count'
    $changed = $manifestText | ConvertFrom-Json
    $changed.buildArtifacts[0].destination = 'BepInEx/plugins/Tylevo.TacticalServicesControl/UnityToolkit.dll'
    Assert-Rejected { Assert-TscOnlyPackageContract $changed } 'foreign DLL substituted into build mappings'
    $changed = $manifestText | ConvertFrom-Json
    $changed.buildArtifacts[0].source = 'external/UnityToolkit.dll'
    Assert-Rejected { Assert-TscOnlyPackageContract $changed } 'foreign output renamed as a TSC DLL'
    $changed = $manifestText | ConvertFrom-Json
    $changed.buildArtifacts[0].assemblyName = 'UnityToolkit'
    Assert-Rejected { Assert-TscOnlyPackageContract $changed } 'foreign assembly identity under a TSC filename'

    foreach ($relative in @('addons/pilot-questline/addon.json', 'db/CustomQuests/intro.json', 'db/CustomAssortSchemes/pilot_repeater.json')) {
        $changed = $manifestText | ConvertFrom-Json
        $changed.mirrors[1].files += $relative
        Assert-Rejected { Assert-TscOnlyPackageContract $changed } "base allowlist cannot include optional progression via mirrors: $relative"
        $changed = $manifestText | ConvertFrom-Json
        $changed.copiedFiles += [pscustomobject] @{ source = ('addons/pilot-questline/' + $relative); destination = ($manifest.installRoots[1] + '/' + $relative) }
        Assert-Rejected { Assert-TscOnlyPackageContract $changed } "base allowlist cannot include optional progression via copied files: $relative"
    }

    # Even an edited allowlist cannot authorize another DLL via mirrors or
    # copied files inside a TSC directory.
    foreach ($addition in @('copiedFiles', 'mirrors')) {
        $changed = $manifestText | ConvertFrom-Json
        if ($addition -eq 'copiedFiles') {
            $changed.copiedFiles += [pscustomobject]@{
                source='external/custom.dll'
                destination='BepInEx/plugins/Tylevo.TacticalServicesControl/custom.dll'
            }
        } else {
            $changed.mirrors[0].files += 'custom.dll'
        }
        [IO.File]::WriteAllText($fixtureManifestPath, ($changed | ConvertTo-Json -Depth 20), [Text.UTF8Encoding]::new($false))
        Assert-Rejected { & $checker -Path $packageRoot -ManifestPath $fixtureManifestPath -SourceRoot $repositoryRoot } "allowlist cannot authorize third-party DLLs via $addition"
    }
    Write-Host 'TSC-only package contract tests passed.'
} finally {
    $resolvedTemporary = [IO.Path]::GetFullPath($temporaryRoot)
    $temporaryPrefix = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    if (-not $resolvedTemporary.StartsWith($temporaryPrefix, [StringComparison]::OrdinalIgnoreCase) -or
        [IO.Path]::GetFileName($resolvedTemporary) -notmatch '^tsc-package-contract-[0-9a-f]{32}$') {
        throw 'Refusing cleanup outside the unique test directory.'
    }
    Remove-Item -LiteralPath $resolvedTemporary -Recurse -Force
}
