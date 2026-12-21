param(
    [Parameter(Mandatory = $true)] [string] $GameDir,
    [switch] $SkipAnalyzers
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$game = (Resolve-Path -LiteralPath $GameDir).Path
foreach ($relative in @('MelonLoader/Il2CppAssemblies/Assembly-CSharp.dll', 'MelonLoader/net6/MelonLoader.dll', 'Mods/Starlight.dll')) {
    if (-not (Test-Path -LiteralPath (Join-Path $game $relative) -PathType Leaf)) {
        throw "Missing $relative. Use your own Slime Rancher 2 installation with MelonLoader 0.7.3 and Starlight 4.0.4; launch it once to generate the game interfaces."
    }
}
$buildArgs = @('build', 'SR2MP/SR2MP.csproj', '-c', 'Release', "-p:GameDir=$game", '--nologo')
if ($SkipAnalyzers) { $buildArgs += '-p:RunAnalyzers=false' }
Push-Location $repo
try {
    & dotnet @buildArgs
    if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE." }
    Write-Output "Built $(Join-Path $repo 'SR2MP/bin/Release/net6.0/SR2MP.dll')"
    Write-Output 'A compiled DLL still requires tests with the real game and multiple players.'
} finally {
    Pop-Location
}
