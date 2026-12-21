param(
    [Parameter(Mandatory = $true)] [string] $ModDll,
    [string] $OutputDir = (Join-Path $PSScriptRoot 'bin')
)
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The Windows .NET Framework C# compiler is required.'
}
$mod = (Resolve-Path -LiteralPath $ModDll).Path
$hash = (Get-FileHash -LiteralPath $mod -Algorithm SHA256).Hash.ToLowerInvariant()
if ($hash -ne 'fd9d1e718c3528f79e2f0decc56244261ee7d031a43a9ba263c6ed1415415308') {
    throw 'This setup release requires the tested 0.3.9-mrgbbn.1 DLL. For a new mod build, review and update both the build check and Program.cs payload hash.'
}
$destination = [System.IO.Path]::GetFullPath($OutputDir)
New-Item -ItemType Directory -Path $destination -Force | Out-Null
$exe = Join-Path $destination 'Mrgbbn-Coop-Setup.exe'
$compilerArgs = @(
    '/nologo', '/target:winexe', '/platform:x64', '/langversion:5', '/optimize+', '/debug-', '/warnaserror+',
    '/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll', '/reference:System.Net.Http.dll',
    '/reference:System.IO.Compression.dll', '/reference:System.IO.Compression.FileSystem.dll',
    ('/win32manifest:' + (Join-Path $PSScriptRoot 'app.manifest')),
    ('/resource:' + $mod + ',SR2MP.dll'),
    ('/out:' + $exe),
    (Join-Path $PSScriptRoot 'Program.cs'), (Join-Path $PSScriptRoot 'InstallerCore.cs')
)
& $compiler @compilerArgs
if ($LASTEXITCODE -ne 0) { throw 'Setup build failed.' }
Write-Output $exe
