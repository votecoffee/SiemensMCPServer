param(
    [Parameter(Mandatory = $true)][string]$Destination,
    [ValidateSet('V15.1','V16','V17','V18','V19','V20','V21')][string[]]$TiaVersions = @()
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$destinationPath = [IO.Path]::GetFullPath($Destination)
if (Test-Path -LiteralPath $destinationPath) { throw 'Publish into a fresh directory.' }

function Publish-Project([string]$Project, [string]$Output, [string[]]$Options = @()) {
    & dotnet publish (Join-Path $repo $Project) -c Release --nologo -v minimal -o $Output @Options
    if ($LASTEXITCODE -ne 0) { throw "Publish failed for $Project" }
}

Publish-Project 'Middleware/SiemensMCPServer.Cli.csproj' $destinationPath @('-r','win-x64','--self-contained','false')
if ($TiaVersions.Count) {
    # Build the feature worker once and stage verified module bundles beside each versioned native worker.
    $featureProject = Join-Path $repo 'Extensions/SiemensMCPServer.ExtensionWorker.csproj'
    $properties = & dotnet msbuild $featureProject -nologo '-p:Configuration=Release' '-getProperty:TargetDir'
    if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve the feature worker build directory.' }
    $featureOutput = ($properties | Select-Object -Last 1).Trim()
    & dotnet build $featureProject -c Release --nologo -v minimal '-p:RestoreLockedMode=true'
    if ($LASTEXITCODE -ne 0) { throw 'Feature worker build failed.' }
    foreach ($version in ($TiaVersions | Sort-Object -Unique)) {
        $native = Join-Path $destinationPath "native/$version"
        Publish-Project 'Middleware/Native/SiemensMCPServer.NativeJob.csproj' $native @("-p:TiaPortalVersion=$version",'-p:RestoreLockedMode=true')
        & (Join-Path $PSScriptRoot 'Build-Extensions.ps1') -Destination (Join-Path $native 'extensions') -WorkerDirectory $featureOutput -CompactLayout
        $catalog = Join-Path $native 'catalog.json'
        $worker = Start-Process -FilePath (Join-Path $native 'SiemensMCPServer.NativeJob.exe') -ArgumentList "--catalog `"$catalog`"" -WindowStyle Hidden -PassThru
        try {
            if (!$worker.WaitForExit(15000)) {
                $worker.Kill()
                throw 'Native catalog generation exceeded its deadline.'
            }
            if ($worker.ExitCode -ne 0 -or !(Test-Path -LiteralPath $catalog -PathType Leaf)) { throw "Catalog failed for $version" }
            $operations = Get-Content -LiteralPath $catalog -Raw | ConvertFrom-Json
            if (!$operations.Count) { throw "Empty native catalog for $version" }
        }
        finally { $worker.Dispose() }
    }
}
if (Get-ChildItem -LiteralPath $destinationPath -Recurse -File -Filter 'Siemens.Engineering*') {
    throw 'Siemens engineering assemblies must come from the installed TIA Portal API.'
}
