param(
    [Parameter(Mandatory = $true)][string]$Destination,
    [Parameter(Mandatory = $true)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$DistributionVersion,
    [ValidateSet('V15.1', 'V19')][string[]]$TiaVersions = @('V15.1', 'V19'),
    [string]$ScratchRoot = (Join-Path ([IO.Path]::GetTempPath()) ('SiemensMCPServer-release-' + [Guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$output = [IO.Path]::GetFullPath($Destination)
$scratch = [IO.Path]::GetFullPath($ScratchRoot)
if (Test-Path -LiteralPath $output) { throw 'Choose a fresh release destination.' }
if (Test-Path -LiteralPath $scratch) { throw 'Choose a fresh, uniquely owned scratch directory.' }
[IO.Directory]::CreateDirectory($output) | Out-Null
[IO.Directory]::CreateDirectory($scratch) | Out-Null
$package = Join-Path $output 'package'
[IO.Directory]::CreateDirectory($package) | Out-Null

function Publish-ReleaseProject([string]$Project, [string]$Target, [string]$BuildRoot, [string[]]$Options) {
    & dotnet publish (Join-Path $repo $Project) -c Release --nologo -v minimal -o $Target `
        "-p:ArtifactsPath=$BuildRoot" '-p:UseArtifactsOutput=true' '-p:RestoreLockedMode=true' `
        '-p:DebugType=None' '-p:DebugSymbols=false' @Options
    if ($LASTEXITCODE -ne 0) { throw "Publish failed: $Project" }
}

# A single downloadable CLI includes the Windows x64 .NET runtime. Native jobs
# additionally use the versioned workers in the complete ZIP.
$cliOutput = Join-Path $scratch 'cli-publish'
Publish-ReleaseProject 'Middleware/SiemensMCPServer.Cli.csproj' $cliOutput (Join-Path $scratch 'cli-build') `
    @('-r', 'win-x64', '--self-contained', 'true', '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true')
$cli = Join-Path $cliOutput 'SiemensMCPServer.Cli.exe'
Copy-Item -LiteralPath $cli -Destination (Join-Path $package 'SiemensMCPServer.Cli.exe')
Copy-Item -LiteralPath $cli -Destination (Join-Path $output 'SiemensMCPServer.Cli-win-x64.exe')

$feature = Join-Path $scratch 'feature-publish'
Publish-ReleaseProject 'Extensions/SiemensMCPServer.ExtensionWorker.csproj' $feature (Join-Path $scratch 'feature-build') @()
$profiles = @()
foreach ($version in ($TiaVersions | Sort-Object -Unique)) {
    $desktop = Join-Path $package "desktop/$version"
    $desktopBuild = Join-Path $scratch "desktop-build/$version"
    Publish-ReleaseProject 'SiemensMCPServer.csproj' $desktop $desktopBuild @(
        "-p:TiaPortalVersion=$version", "-p:OutputPath=$desktopBuild/bin/", "-p:IntermediateOutputPath=$desktopBuild/obj/")
    $native = Join-Path $package "native/$version"
    $nativeBuild = Join-Path $scratch "native-build/$version"
    Publish-ReleaseProject 'Middleware/Native/SiemensMCPServer.NativeJob.csproj' $native $nativeBuild @(
        "-p:TiaPortalVersion=$version", "-p:OutputPath=$nativeBuild/bin/", "-p:IntermediateOutputPath=$nativeBuild/obj/")
    & (Join-Path $PSScriptRoot 'Build-Extensions.ps1') -Destination (Join-Path $native 'extensions') -WorkerDirectory $feature -CompactLayout
    $catalog = Join-Path $native 'catalog.json'
    $worker = Start-Process -FilePath (Join-Path $native 'SiemensMCPServer.NativeJob.exe') -ArgumentList "--catalog `"$catalog`"" -WindowStyle Hidden -PassThru
    try {
        if (!$worker.WaitForExit(15000)) { $worker.Kill(); throw 'Catalog generation exceeded its deadline.' }
        if ($worker.ExitCode -ne 0 -or !(Test-Path -LiteralPath $catalog)) { throw "Catalog generation failed: $version" }
    } finally { $worker.Dispose() }
    $profiles += $version
}
if (Get-ChildItem -LiteralPath $package -Recurse -File -Filter 'Siemens.Engineering*') {
    throw 'Vendor engineering assemblies must come from the user-installed TIA Portal API.'
}
$build = Join-Path $package 'build'
[IO.Directory]::CreateDirectory($build) | Out-Null
foreach ($name in @('Install-PortableDesktop.ps1', 'Start-Desktop.ps1', 'Desktop-Common.ps1')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $build
}
Copy-Item -LiteralPath (Join-Path $repo 'distribution/Install.cmd'), (Join-Path $repo 'distribution/Run.cmd') -Destination $package
Copy-Item -LiteralPath (Join-Path $repo 'distribution/README.txt') -Destination $package
Copy-Item -LiteralPath (Join-Path $repo 'distribution/THIRD-PARTY-NOTICES.txt') -Destination $package
Copy-Item -LiteralPath (Join-Path $repo 'distribution/licenses') -Destination (Join-Path $package 'licenses') -Recurse
Copy-Item -LiteralPath (Join-Path (Split-Path -Parent (Get-Command dotnet).Source) 'ThirdPartyNotices.txt') -Destination (Join-Path $package 'licenses/dotnet-runtime-third-party-notices.txt')
Copy-Item -LiteralPath (Join-Path $repo 'LICENSE') -Destination $package
Copy-Item -LiteralPath (Join-Path $repo 'examples/translation-review') -Destination (Join-Path $package 'examples') -Recurse
$utf8 = [Text.UTF8Encoding]::new($false)
$files = @(Get-ChildItem -LiteralPath $package -Recurse -File | Sort-Object FullName | ForEach-Object {
    [ordered]@{ path = $_.FullName.Substring($package.Length + 1).Replace('\', '/'); bytes = $_.Length; sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() }
})
$commit = (& git -C $repo rev-parse HEAD).Trim()
$manifest = [ordered]@{ format = 'siemens-windows-distribution-v1'; version = $DistributionVersion; sourceCommit = $commit;
    desktopProfiles = $profiles; cliVersion = (& $cli --version).Trim(); selfContainedCli = $true; files = $files }
[IO.File]::WriteAllText((Join-Path $package 'distribution.json'), ($manifest | ConvertTo-Json -Depth 8), $utf8)
$zip = Join-Path $output 'SiemensMCPServer-Windows-x64.zip'
[IO.Compression.ZipFile]::CreateFromDirectory($package, $zip, [IO.Compression.CompressionLevel]::Optimal, $false)
$sums = @('SiemensMCPServer-Windows-x64.zip', 'SiemensMCPServer.Cli-win-x64.exe') | ForEach-Object {
    (Get-FileHash -LiteralPath (Join-Path $output $_) -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + $_
}
[IO.File]::WriteAllText((Join-Path $output 'SHA256SUMS.txt'), ($sums -join "`n") + "`n", $utf8)
Write-Output "Release prepared: $output"
Write-Output "Build scratch retained for review: $scratch"
