# BepInEx keys its type cache by path and modification time. Give different
# DLLs different times even when a release replaces a file at the same path.
function Get-TscPluginTimestamp([string] $Path) {
    $hash = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
    # ZIP stores local times in two-second steps. Use a fixed range starting in 2000.
    $slot = [Convert]::ToUInt32($hash.Substring(0, 8), 16) % 378691200
    return [DateTimeOffset]::new(2000, 1, 1, 0, 0, 0, [TimeSpan]::Zero).AddSeconds(2 * $slot)
}

# Shared by the layout checker and packager. Dependencies are installed
# separately; a manifest cannot expand the release to ship arbitrary DLLs.
function Assert-TscOnlyPackageContract {
    param([Parameter(Mandatory)][object] $Manifest)

    if ($Manifest.schemaVersion -ne 6) {
        throw "Unsupported package allowlist schema '$($Manifest.schemaVersion)'."
    }
    if ($null -ne $Manifest.PSObject.Properties['bundledDependencies'] -or
        $null -ne $Manifest.exactCounts.PSObject.Properties['bundledDlls']) {
        throw 'TSC-only packages must not declare bundled dependencies or bundled DLL exceptions.'
    }

    if ($Manifest.wristDevicePack.path -cne "BepInEx/plugins/Tylevo.TacticalServicesControl/assets/content/ui/tsc_wrist_device.tscpack" -or
        [long] $Manifest.wristDevicePack.length -le 0 -or [long] $Manifest.wristDevicePack.length -gt 32MB -or
        $Manifest.wristDevicePack.sha256 -cnotmatch '^[0-9A-F]{64}$' -or
        $Manifest.requiredFiles -cnotcontains $Manifest.wristDevicePack.path) {
        throw "Invalid external wrist device pack declaration."
    }

    $expectedRoots = @(
        'BepInEx/plugins/Tylevo.TacticalServicesControl',
        'SPT_Runtime/user/mods/Tylevo.TacticalServicesControl',
        'BepInEx/plugins/Tylevo.TacticalServicesControl.Fulton'
    )
    if (@($Manifest.installRoots).Count -ne $expectedRoots.Count -or
        @($Manifest.installRoots | Where-Object { $expectedRoots -cnotcontains $_ }).Count -ne 0 -or
        @($Manifest.installRoots | Select-Object -Unique).Count -ne $expectedRoots.Count) {
        throw 'Expected the TSC client, Fulton and server directories.'
    }
    foreach ($root in $expectedRoots) {
        $destination = "$root/LICENSE"
        $license = @($Manifest.copiedFiles | Where-Object { $_.source -ceq 'LICENSE' -and $_.destination -ceq $destination })
        if ($license.Count -ne 1 -or $Manifest.requiredFiles -cnotcontains $destination) {
            throw "Missing project LICENSE mapping for '$root'."
        }
    }
    $client = @($Manifest.mirrors | Where-Object { $_.destination -ceq $expectedRoots[0] })
    foreach ($media in @('audio/tsc_harness.tscdata', 'ui/tsc_ui.tscdata', 'ui/TypeNotices.txt',
                         'vehicles/tsc_recon.tscdata', 'vehicles/tsc_flight.txt')) {
        $relative = "assets/content/$media"
        if ($client.Count -ne 1 -or $client[0].files -cnotcontains $relative -or
            $Manifest.requiredFiles -cnotcontains "$($expectedRoots[0])/$relative") {
            throw "Missing client media or notice: '$relative'."
        }
    }

    if ($Manifest.hh60Payload.root -cne "$($expectedRoots[0])/assets/content/vehicles/hh60" -or
        $Manifest.hh60Payload.sceneSha256 -cnotmatch '^[0-9A-F]{64}$' -or
        $Manifest.requiredFiles -cnotcontains "$($Manifest.hh60Payload.root)/scene.json" -or
        $Manifest.requiredFiles -cnotcontains "$($Manifest.hh60Payload.root)/THIRD_PARTY_NOTICES.txt" -or
        @($Manifest.copiedFiles | Where-Object {
            $_.source -ceq 'extras/hh60-visual/THIRD_PARTY_NOTICES.txt' -and
            $_.destination -ceq "$($Manifest.hh60Payload.root)/THIRD_PARTY_NOTICES.txt"
        }).Count -ne 1) {
        throw 'Missing or invalid HH-60 package declaration.'
    }

    if ([int] $Manifest.exactCounts.builtDlls -ne 5 -or
        [int] $Manifest.exactCounts.'.dll' -ne 5 -or
        [int] $Manifest.exactCounts.'.bundle' -ne 8) {
        throw 'TSC packages require exactly five built TSC DLLs and eight TSC bundles.'
    }

    $expectedArtifacts = @{
        'BepInEx/plugins/Tylevo.TacticalServicesControl.Fulton/Tylevo.TacticalServicesControl.Fulton.dll' = @(
            'project/Tylevo.TacticalServicesControl.Fulton/Build/SPT-4.1/netstandard2.1/Tylevo.TacticalServicesControl.Fulton.dll',
            'Tylevo.TacticalServicesControl.Fulton'
        )
        'BepInEx/plugins/Tylevo.TacticalServicesControl/Tylevo.TacticalServicesControl.Core.dll' = @(
            'project/SamSWAT.FireSupport/Build/SPT-4.1/netstandard2.1/SamSWAT.FireSupport.ArysReloaded.Core.dll',
            'SamSWAT.FireSupport.ArysReloaded.Core'
        )
        'BepInEx/plugins/Tylevo.TacticalServicesControl/Tylevo.TacticalServicesControl.Fika.dll' = @(
            'project/SamSWAT.FireSupport.Fika/Build/SPT-4.1/netstandard2.1/SamSWAT.FireSupport.ArysReloaded.Fika.dll',
            'SamSWAT.FireSupport.ArysReloaded.Fika'
        )
        'BepInEx/plugins/Tylevo.TacticalServicesControl/Tylevo.TacticalServicesControl.Fika.Interop.dll' = @(
            'project/SamSWAT.FireSupport.Fika.Interop/Build/SPT-4.1/netstandard2.1/Tylevo.TacticalServicesControl.Fika.Interop.dll',
            'Tylevo.TacticalServicesControl.Fika.Interop'
        )
        'SPT_Runtime/user/mods/Tylevo.TacticalServicesControl/Tylevo.TacticalServicesControl.Server.dll' = @(
            'project/SamSWAT.FireSupport.Server/Build/SPT-4.1/net10.0/Tylevo.TacticalServicesControl.Server.dll',
            'Tylevo.TacticalServicesControl.Server'
        )
    }
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($artifact in $Manifest.buildArtifacts) {
        $destination = [string] $artifact.destination
        if ($expectedArtifacts.Keys -cnotcontains $destination -or -not $seen.Add($destination)) {
            throw "Unexpected or duplicate TSC DLL destination: '$destination'."
        }
        $expected = $expectedArtifacts[$destination]
        if ($artifact.source -cne $expected[0] -or $artifact.assemblyName -cne $expected[1]) {
            throw "TSC DLL '$destination' must use its fixed project output and assembly identity."
        }
    }
    if ($seen.Count -ne $expectedArtifacts.Count) { throw 'The package must map all five built TSC DLLs exactly once.' }

    # Fulton loads its art next to its own DLL. A DLL-only install still registers
    # the phone service but renders placeholder objects for the entire pickup.
    $component = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../project/Tylevo.TacticalServicesControl.Fulton/package-files.json') | ConvertFrom-Json
    foreach ($required in @($component.mirror, $component.serverMirror)) {
        $matchesByPath = @($Manifest.mirrors | Where-Object {
            $_.source -ceq $required.source -and $_.destination -ceq $required.destination
        })
        if ($matchesByPath.Count -ne 1 -or
            (Compare-Object -ReferenceObject $required.files -DifferenceObject $matchesByPath[0].files -CaseSensitive)) {
            throw "Incomplete Fulton package at '$($required.destination)'. Check the component file list."
        }
    }

    # Quest data is shipped only by the optional addon. Editing the base
    # allowlist must not silently enable progression for every installation.
    $destinations = @(
        foreach ($mirror in $Manifest.mirrors) {
            foreach ($file in $mirror.files) { [string] $mirror.destination + '/' + [string] $file }
        }
        foreach ($file in $Manifest.copiedFiles) { [string] $file.destination }
    )
    foreach ($destination in $destinations) {
        if ($destination.Replace('\', '/') -match '(?i)(?:^|/)(?:addons|CustomQuests)(?:/|$)|(?:^|/)pilot_repeater\.json$') {
            throw "The base TSC package cannot contain optional questline data: '$destination'."
        }
    }
}

# This closed data-only inventory is shared by addon staging and validation.
# The install root belongs to the main server mod, so no additional DLL or
# independently loaded SPT mod is needed.
function Get-TscPilotQuestlinePackageContract {
    return [pscustomobject] @{
        Source = 'addons/pilot-questline'
        Destination = 'SPT_Runtime/user/mods/Tylevo.TacticalServicesControl/addons/pilot-questline'
        Files = @(
            'addon.json'
            'README.md'
            'db/CustomAssortSchemes/pilot_repeater.json'
            'db/CustomQuests/5a7c2eca46aef81a7ca2145d/Locales/en.json'
            'db/CustomQuests/5a7c2eca46aef81a7ca2145d/Quests/open_channel.json'
            'db/CustomQuests/66f51f3a0000000000000a60/Locales/en.json'
            'db/CustomQuests/66f51f3a0000000000000a60/QuestAssort/pilot_introduction.json'
            'db/CustomQuests/66f51f3a0000000000000a60/Quests/pilot_introduction.json'
        )
    }
}

# The reviewed scene indexes the exact mesh and texture bytes. Extra files
# in the local export (including the collider overlay) never enter the ZIP.
function Read-TscHh60Scene {
    param([IO.Stream] $Stream, [long] $Length, $Spec)
    try {
        if ($Length -lt 1 -or $Length -gt 2MB) { throw 'Invalid HH-60 scene size.' }
        $buffer = [IO.MemoryStream]::new()
        try {
            $Stream.CopyTo($buffer)
            $buffer.Position = 0
            if ((Get-FileHash -InputStream $buffer -Algorithm SHA256).Hash -cne $Spec.sceneSha256) {
                throw 'HH-60 scene.json does not match this release.'
            }
            $scene = [Text.Encoding]::UTF8.GetString($buffer.ToArray()) | ConvertFrom-Json
        }
        finally { $buffer.Dispose() }
    }
    finally { $Stream.Dispose() }

    if ($scene.schema -ne 2 -or $scene.crew.Count -ne 5 -or
        $scene.meshes.Count -ne 117 -or $scene.textures.Count -ne 166 -or $scene.files.Count -ne 283) {
        throw 'Incomplete HH-60 scene or crew.'
    }
    $inventory = @{}
    foreach ($entry in $scene.files) {
        if ($entry.file -cnotmatch '^(meshes|textures)/[0-9]{4}\.bin$' -or
            $entry.sha256 -cnotmatch '^[0-9A-F]{64}$') {
            throw 'Invalid HH-60 asset record.'
        }
        $inventory.Add("$($Spec.root)/$($entry.file)", $entry.sha256)
    }
    return $inventory
}

function Assert-TscHh60File {
    param([IO.Stream] $Stream, [string] $Entry, $Inventory)
    try {
        if ((Get-FileHash -InputStream $Stream -Algorithm SHA256).Hash -cne $Inventory[$Entry]) {
            throw "HH-60 asset checksum mismatch: $Entry"
        }
    }
    finally { $Stream.Dispose() }
}

# Keep the release payload outside the public source and verify the exact bytes
# both before staging and when checking an extracted directory or a ZIP.
function Assert-WristDeviceStream {
    param([IO.Stream] $Stream, [long] $Length, $Spec)
    if ($Length -ne [long] $Spec.length) { throw "Wrist device pack size mismatch." }
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $hash = [BitConverter]::ToString($sha.ComputeHash($Stream)).Replace('-', '') }
    finally { $sha.Dispose() }
    if ($hash -cne $Spec.sha256) { throw "Wrist device pack SHA-256 mismatch." }
}

function Assert-WristDeviceFile {
    param([string] $Path, $Spec)
    if ([string]::IsNullOrWhiteSpace($Path) -or !(Test-Path -LiteralPath $Path -PathType Leaf)) {
        throw "Supply the licensed wrist pack using -WristDevicePack or TSC_WRIST_PACK."
    }
    $file = [IO.File]::OpenRead((Resolve-Path -LiteralPath $Path).Path)
    try { Assert-WristDeviceStream -Stream $file -Length $file.Length -Spec $Spec }
    finally { $file.Dispose() }
}
