# Inspect metadata without loading BepInEx or running game code.
param([Parameter(Mandatory)][string]$Path, [switch]$PrivateFilming)
$ErrorActionPreference = 'Stop'
$pe = [System.Reflection.PortableExecutable.PEReader]::new([IO.File]::OpenRead((Resolve-Path -LiteralPath $Path).Path))
try {
    $md = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
    $types = foreach ($handle in $md.TypeDefinitions) {
        $type = $md.GetTypeDefinition($handle)
        $md.GetString($type.Name)
    }
    foreach ($name in 'FultonInteractionPatch', 'FultonSpectator', 'FultonGuest', 'FultonService') {
        if ($name -notin $types) { throw "Missing gameplay type $name in $Path" }
    }
    foreach ($name in 'FultonFilmSetup', 'FultonFilmClock', 'FultonDevTrigger', 'FultonAircraftCamera',
                      'FultonFollowCamera', 'FultonPoseLab', 'FultonCameraLook', 'FultonCameraLighting',
                      'FultonFollowView', 'FultonAircraftCameraPolicy') {
        if (($name -in $types) -ne $PrivateFilming.IsPresent) { throw "Wrong build for $name in $Path" }
    }
    if (!$PrivateFilming) {
        foreach ($handle in $md.MethodDefinitions) {
            $name = $md.GetString($md.GetMethodDefinition($handle).Name)
            if ($name -match '^get_(DeveloperTrigger|PoseLab|AircraftCamera|FollowCamera)|^TakeStartRequest$') {
                throw "Unexpected filming control $name in $Path"
            }
        }
    }
    Write-Host "Verified Fulton assembly (private filming = $($PrivateFilming.IsPresent))."
} finally {
    $pe.Dispose()
}
