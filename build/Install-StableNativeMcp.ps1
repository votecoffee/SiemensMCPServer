[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Package,
    [string]$InstallRoot=(Join-Path $env:USERPROFILE 'AppData\Local\SiemensMCPServer\StandaloneNativeMcp'),
    [string]$AcceptanceReceipt='',
    [string]$ExpectedSelectionSha256='',
    [string]$ExpectedAcceptanceSha256='',
    [string]$ExpectedSourceReviewSha256='',
    [string]$ExpectedActualReviewSha256='',
    [string]$PublisherManifest='',
    [string]$ExpectedPublisherManifestSha256='',
    [switch]$AllowWrites,
    [switch]$PilotOnly,
    [switch]$NoPause
)
$ErrorActionPreference='Stop'
[AppContext]::SetSwitch('Switch.System.IO.UseLegacyPathHandling',$false)
[AppContext]::SetSwitch('Switch.System.IO.BlockLongPaths',$false)
function Assert-Ordinary([string]$Path) {
    for($p=[IO.Path]::GetFullPath($Path);$p;$p=[IO.Path]::GetDirectoryName($p)) {
        if((Test-Path -LiteralPath $p) -and ((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Linked native deployment path'}
    }
}
function Get-Digest([string]$Path) {
    $s=[IO.File]::OpenRead($Path);$h=[Security.Cryptography.SHA256]::Create()
    try{return [BitConverter]::ToString($h.ComputeHash($s)).Replace('-','').ToLowerInvariant()}finally{$s.Dispose();$h.Dispose()}
}
function Write-Record([string]$Path,$Value) {
    Assert-Ordinary $Path
    $raw=[Text.UTF8Encoding]::new($false).GetBytes(($Value|ConvertTo-Json -Depth 30 -Compress))
    $s=[IO.File]::Open($Path,[IO.FileMode]::CreateNew)
    try{$s.Write($raw,0,$raw.Length);$s.Flush($true)}finally{$s.Dispose()}
}
try {
    $root=[IO.Path]::GetFullPath($InstallRoot).TrimEnd('\');Assert-Ordinary $root
    if($PilotOnly -and (-not $PSBoundParameters.ContainsKey('InstallRoot') -or $root -eq (Join-Path $env:USERPROFILE 'AppData\Local\SiemensMCPServer\StandaloneNativeMcp'))){throw 'A pilot requires a distinct explicit private root'}
    $zipHash=Get-Digest ((Resolve-Path -LiteralPath $Package).Path)
    $maintenance=$false;$maintenanceV2=$false;$maintenance142259=$false;$maintenanceImageCase=$false;$maintenanceReferenceRead=$false;$maintenanceIdleLifecycle=$false;$maintenanceIdleWorkers=$false;$maintenanceStageSchema=$false;$maintenanceIndependentCleanup=$false;$maintenanceStdioCleanup=$false;$maintenanceFourReaders=$false;$maintenanceReferenceMatcher=$false;$maintenanceManualBudget=$false;$maintenanceSuccessorCoverage=$false;$maintenanceManualPreflight=$false;$maintenancePathBuffer=$false
    if(-not $PilotOnly) {
        if(-not $AcceptanceReceipt){throw 'Exact-package native acceptance receipt is required'}
        $accepted=Get-Content -LiteralPath $AcceptanceReceipt -Raw -Encoding UTF8|ConvertFrom-Json
        if($accepted.format -ceq 'siemens-native-maintenance-acceptance-v1' -or $accepted.format -ceq 'siemens-native-maintenance-acceptance-v2' -or $accepted.format -ceq 'siemens-native-maintenance-publication-142259-v1' -or $accepted.format -ceq 'siemens-native-maintenance-publication-image-case-v1' -or $accepted.format -ceq 'siemens-native-maintenance-publication-reference-read-v1' -or $accepted.format -ceq 'siemens-native-maintenance-publication-idle-lifecycle-v1' -or $accepted.format -ceq 'siemens-native-maintenance-publication-idle-workers-v1' -or $accepted.format -ceq 'siemens-native-maintenance-publication-idle-stage-schema-v1' -or $accepted.format -ceq 'siemens-native-maintenance-publication-independent-worker-cleanup-v1' -or $accepted.format -ceq 'siemens-native-maintenance-publication-worker-stdio-cleanup-v1' -or $accepted.format -ceq 'siemens-native-maintenance-publication-reference-read-concurrency-v1' -or $accepted.format -ceq 'siemens-native-maintenance-publication-reference-matcher-v1' -or $accepted.format -ceq 'siemens-native-maintenance-publication-manual-index-budget-v1' -or $accepted.format -ceq 'siemens-native-maintenance-publication-exact-successor-coverage-v1' -or $accepted.format -ceq 'siemens-native-maintenance-publication-manual-preflight-v1' -or $accepted.format -ceq 'siemens-native-maintenance-publication-physical-path-buffer-v1') {
            if(-not $ExpectedSelectionSha256){throw 'Maintenance adoption requires an exact normal selection preimage'}
            $maintenance=$true
            $maintenanceV2=$accepted.format -ceq 'siemens-native-maintenance-acceptance-v2'
            $maintenance142259=$accepted.format -ceq 'siemens-native-maintenance-publication-142259-v1'
            $maintenanceImageCase=$accepted.format -ceq 'siemens-native-maintenance-publication-image-case-v1'
            $maintenanceReferenceRead=$accepted.format -ceq 'siemens-native-maintenance-publication-reference-read-v1'
            $maintenanceIdleLifecycle=$accepted.format -ceq 'siemens-native-maintenance-publication-idle-lifecycle-v1'
            $maintenanceIdleWorkers=$accepted.format -ceq 'siemens-native-maintenance-publication-idle-workers-v1'
            $maintenanceStageSchema=$accepted.format -ceq 'siemens-native-maintenance-publication-idle-stage-schema-v1'
            $maintenanceIndependentCleanup=$accepted.format -ceq 'siemens-native-maintenance-publication-independent-worker-cleanup-v1'
            $maintenanceStdioCleanup=$accepted.format -ceq 'siemens-native-maintenance-publication-worker-stdio-cleanup-v1'
            $maintenanceFourReaders=$accepted.format -ceq 'siemens-native-maintenance-publication-reference-read-concurrency-v1'
            $maintenanceReferenceMatcher=$accepted.format -ceq 'siemens-native-maintenance-publication-reference-matcher-v1'
            $maintenanceManualBudget=$accepted.format -ceq 'siemens-native-maintenance-publication-manual-index-budget-v1'
            $maintenanceSuccessorCoverage=$accepted.format -ceq 'siemens-native-maintenance-publication-exact-successor-coverage-v1'
            $maintenanceManualPreflight=$accepted.format -ceq 'siemens-native-maintenance-publication-manual-preflight-v1'
            $maintenancePathBuffer=$accepted.format -ceq 'siemens-native-maintenance-publication-physical-path-buffer-v1'
            if($maintenancePathBuffer -and ($zipHash -cne '21b2d99bc4ec092e1239b4a96ceebbe265d0e6b8c3fa9a791b37d82fcf239783' -or $ExpectedAcceptanceSha256 -cnotmatch '^[0-9a-f]{64}$' -or (Get-Digest $AcceptanceReceipt) -cne $ExpectedAcceptanceSha256)){throw 'Path buffer publication requires the exact141801 bundle'}
            if($maintenanceManualPreflight -and ($zipHash -cne '72ac4b1848cde6c4e621319c79da88653126cb3c66f5e28ac545c288aabf3031' -or $ExpectedAcceptanceSha256 -cnotmatch '^[0-9a-f]{64}$' -or (Get-Digest $AcceptanceReceipt) -cne $ExpectedAcceptanceSha256)){throw 'Manual preflight publication requires the exact133856 bundle'}
            if($maintenanceSuccessorCoverage -and ($zipHash -cne 'c9ddddb3e711e68141444836ee9cb662e71a824100cb59c74ac541db9003d135' -or $ExpectedAcceptanceSha256 -cnotmatch '^[0-9a-f]{64}$' -or (Get-Digest $AcceptanceReceipt) -cne $ExpectedAcceptanceSha256)){throw 'Successor coverage publication requires the exact131330 bundle'}
            if($maintenanceManualBudget -and ($zipHash -cne 'fdad40edf0f45b0438d513a88a468304ed695aac9299293dd2674f148b740d63' -or $ExpectedAcceptanceSha256 -cnotmatch '^[0-9a-f]{64}$' -or (Get-Digest $AcceptanceReceipt) -cne $ExpectedAcceptanceSha256)){throw 'Matcher publication requires the exact123832 bundle'}
            if($maintenanceReferenceMatcher -and ($zipHash -cne '76e11bce72b495a79d5175eb084de029c8a01dbd5608a08e8e890f3434242011' -or $ExpectedAcceptanceSha256 -cnotmatch '^[0-9a-f]{64}$' -or (Get-Digest $AcceptanceReceipt) -cne $ExpectedAcceptanceSha256)){throw 'Matcher publication requires the exact120656 bundle'}
            if($maintenanceFourReaders -and ($zipHash -cne '7e777defa0675863a27ba88164930741ec09c0c5e6e56ca2b05b6026a48a239d' -or $ExpectedAcceptanceSha256 -cnotmatch '^[0-9a-f]{64}$' -or (Get-Digest $AcceptanceReceipt) -cne $ExpectedAcceptanceSha256)){throw 'Reader concurrency publication requires the exact113050 bundle'}
            if($maintenanceStdioCleanup -and ($zipHash -cne '27d34d91154963ca4c74f80d5085b9370356b16eab4a4da04b4365eae5648444' -or $ExpectedAcceptanceSha256 -cnotmatch '^[0-9a-f]{64}$' -or (Get-Digest $AcceptanceReceipt) -cne $ExpectedAcceptanceSha256)){throw 'Stdio cleanup publication requires the exact010313 bundle'}
            if($maintenanceIndependentCleanup -and ($zipHash -cne '3b2b976f55cc23e39641e2e1ebb71102dcec12964dbbb01812ac843b52b18812' -or $ExpectedAcceptanceSha256 -cnotmatch '^[0-9a-f]{64}$' -or (Get-Digest $AcceptanceReceipt) -cne $ExpectedAcceptanceSha256)){throw 'Independent cleanup publication requires the exact221022 bundle'}
            if($maintenanceStageSchema -and ($zipHash -cne '4cbf652e14c00f3e654d9a7c13a9d705f98cfd234110709b3637d3c9547ec949' -or $ExpectedAcceptanceSha256 -cnotmatch '^[0-9a-f]{64}$' -or (Get-Digest $AcceptanceReceipt) -cne $ExpectedAcceptanceSha256)){throw 'Stage schema publication requires the exact200629 bundle'}
            if($maintenanceIdleWorkers -and ($zipHash -cne 'a5e2cd69d020c9e5200a12e2ec69edcfcd0a1afcd22c6595d1142c71f14d3e98' -or $ExpectedAcceptanceSha256 -cnotmatch '^[0-9a-f]{64}$' -or (Get-Digest $AcceptanceReceipt) -cne $ExpectedAcceptanceSha256)){throw 'Idle worker publication requires the exact192012 bundle'}
            if($maintenanceIdleLifecycle -and ($zipHash -cne '1e8de29caa22631ce66c45c01ba02f125939f335e6a770049a8af227676459b2' -or $ExpectedAcceptanceSha256 -cnotmatch '^[0-9a-f]{64}$' -or (Get-Digest $AcceptanceReceipt) -cne $ExpectedAcceptanceSha256)){throw 'Idle lifecycle publication requires the exact181203 bundle'}
            if($maintenanceReferenceRead -and ($zipHash -cne '026db6344e096a6958d8fc9cd92acb9f2bb69efa4019f20fc295502bb34d2da4' -or $ExpectedAcceptanceSha256 -cnotmatch '^[0-9a-f]{64}$' -or (Get-Digest $AcceptanceReceipt) -cne $ExpectedAcceptanceSha256)){throw 'Reference-read publication requires the exact164025 bundle'}
            if($maintenanceImageCase -and ($zipHash -cne '46e083adf8961ef882a3168c07c2f32d5dffaf675fdb676ddf7e411424275e0d' -or $ExpectedAcceptanceSha256 -cnotmatch '^[0-9a-f]{64}$' -or (Get-Digest $AcceptanceReceipt) -cne $ExpectedAcceptanceSha256)){throw 'Image-case publication requires the exact160728 bundle'}
            if($maintenance142259 -and ($zipHash -cne 'c6fed4f8b67f5d8080657eb549a35f9ff56d2c749a1e6bda0544db27f476aab8' -or $ExpectedAcceptanceSha256 -cnotmatch '^[0-9a-f]{64}$' -or (Get-Digest $AcceptanceReceipt) -cne $ExpectedAcceptanceSha256)){throw 'Exact142259 publication requires its independently bound bundle'}
            if($maintenanceV2 -and ($ExpectedAcceptanceSha256 -cnotmatch '^[0-9a-f]{64}$' -or (Get-Digest $AcceptanceReceipt) -cne $ExpectedAcceptanceSha256)){throw 'V2 requires the independently supplied exact acceptance bundle hash'}
        } else {
            if($accepted.format){throw 'Unknown acceptance receipt format'}
            if($accepted.candidateZipSha256 -cne $zipHash -or $accepted.metadataPassed -cne $true -or $accepted.pureWorkersPassed -cne $true -or
               $accepted.nativeEditReadback -cne $true -or $accepted.compileSucceeded -cne $true -or $accepted.restoreVerified -cne $true -or
               $accepted.saveReopenVerified -cne $true -or $accepted.disposableTargetsOnly -cne $true -or $accepted.uncertaintyOutstanding -cne $false){throw 'Native acceptance is missing, uncertain or for different bytes'}
        }
    }
    [IO.Directory]::CreateDirectory($root)|Out-Null
    $lock=[IO.File]::Open((Join-Path $root 'publication.lock'),[IO.FileMode]::OpenOrCreate,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None)
    $acceptanceLease=$null;$publisherLease=$null
    try {
        if(-not ('SiemensNativePhysicalPath' -as [type])){Add-Type -TypeDefinition @'
using System;using System.Text;using System.Runtime.InteropServices;
public static class SiemensNativePhysicalPath {
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern uint GetFinalPathNameByHandle(IntPtr h,StringBuilder p,uint n,uint f);
 public static string Resolve(IntPtr h){var b=new StringBuilder(32768);uint n=GetFinalPathNameByHandle(h,b,(uint)b.Capacity,0);if(n==0||n>=b.Capacity)throw new InvalidOperationException("Physical native path unavailable");string p=b.ToString();return p.StartsWith(@"\\?\UNC\")?@"\\"+p.Substring(8):p.StartsWith(@"\\?\")?p.Substring(4):p;}
}
'@}
        $root=[IO.Path]::GetDirectoryName([SiemensNativePhysicalPath]::Resolve($lock.SafeFileHandle.DangerousGetHandle()));Assert-Ordinary $root
        $pointer=Join-Path $root 'launcher\current.json';Assert-Ordinary $pointer
        $prior=if(Test-Path -LiteralPath $pointer){Get-Digest $pointer}else{'absent'}
        if($ExpectedSelectionSha256 -and $ExpectedSelectionSha256 -cne $prior){throw 'Native pointer preimage differs; no retry'}
        $prepared=& (Join-Path $PSScriptRoot 'Install-CodexPlugin.ps1') -Package $Package -PrepareOnly -NativeCandidate -InstallRoot (Join-Path $root 'p')|ConvertFrom-Json
        if($prepared.state -ne 'prepared' -or $prepared.settingsChanged -or $prepared.packageSha256 -cne $zipHash){throw 'Native package preparation failed'}
        $source=$prepared.pluginSource;$build=Get-Content -LiteralPath (Join-Path $source 'build-info.json') -Raw -Encoding UTF8|ConvertFrom-Json
        if($build.profile -cne 'native-direct-candidate' -or $build.sourceHasLocalChanges){throw 'Native package source is not a clean candidate'}
        if($maintenance) {
            # Load only a data validator; never Main/SDK/worker/TIA APIs.
            if($maintenance142259 -or $maintenanceImageCase -or $maintenanceReferenceRead -or $maintenanceIdleLifecycle -or $maintenanceIdleWorkers -or $maintenanceStageSchema -or $maintenanceIndependentCleanup -or $maintenanceStdioCleanup -or $maintenanceFourReaders -or $maintenanceReferenceMatcher -or $maintenanceManualBudget -or $maintenanceSuccessorCoverage -or $maintenanceManualPreflight -or $maintenancePathBuffer) {
                $publisherLease=& (Join-Path $PSScriptRoot 'Open-MaintenancePublisher.ps1') -Manifest $PublisherManifest -ExpectedSha256 $ExpectedPublisherManifestSha256
                $assembly=$publisherLease.Assembly;$method=if($maintenancePathBuffer){'ValidateExactPathBuffer'}elseif($maintenanceManualPreflight){'ValidateExactManualPreflight'}elseif($maintenanceSuccessorCoverage){'ValidateExactSuccessorCoverage'}elseif($maintenanceManualBudget){'ValidateExactManualBudget'}elseif($maintenanceReferenceMatcher){'ValidateExactReferenceMatcher'}elseif($maintenanceFourReaders){'ValidateExactFourReaders'}elseif($maintenanceStdioCleanup){'ValidateExactStdioCleanup'}elseif($maintenanceIndependentCleanup){'ValidateExactIndependentCleanup'}elseif($maintenanceStageSchema){'ValidateExactStageSchema'}elseif($maintenanceIdleWorkers){'ValidateExactIdleWorkers'}elseif($maintenanceIdleLifecycle){'ValidateExactIdleLifecycle'}elseif($maintenanceReferenceRead){'ValidateExactReferenceRead'}elseif($maintenanceImageCase){'ValidateExactImageCase'}else{'ValidateExact142259'}
            } else {
                $assembly=[Reflection.Assembly]::LoadFrom((Join-Path $source 'server/SiemensMCPServer.Mcp.exe'))
                $method=if($maintenanceV2){'ValidateReviewedUpgrade'}else{'Validate'}
            }
            $validator=$assembly.GetType('SiemensMCPServer.Mcp.NativeMaintenanceAcceptance',$true).GetMethod($method)
            $validationArguments=[object[]]@([string](Resolve-Path -LiteralPath $AcceptanceReceipt).Path,[string](Resolve-Path -LiteralPath $Package).Path,[string]$source,[string]$root,[string]$prior,[bool]$AllowWrites)
            if($maintenanceV2 -or $maintenance142259 -or $maintenanceImageCase -or $maintenanceReferenceRead -or $maintenanceIdleLifecycle -or $maintenanceIdleWorkers -or $maintenanceStageSchema -or $maintenanceIndependentCleanup -or $maintenanceStdioCleanup -or $maintenanceFourReaders -or $maintenanceReferenceMatcher -or $maintenanceManualBudget -or $maintenanceSuccessorCoverage -or $maintenanceManualPreflight -or $maintenancePathBuffer){$validationArguments+=([string]$ExpectedAcceptanceSha256)}
            if($maintenance142259 -or $maintenanceImageCase -or $maintenanceReferenceRead -or $maintenanceIdleLifecycle -or $maintenanceIdleWorkers -or $maintenanceStageSchema -or $maintenanceIndependentCleanup -or $maintenanceStdioCleanup -or $maintenanceFourReaders -or $maintenanceReferenceMatcher -or $maintenanceManualBudget -or $maintenanceSuccessorCoverage -or $maintenanceManualPreflight -or $maintenancePathBuffer){$validationArguments+=@([string]$ExpectedSourceReviewSha256,[string]$ExpectedActualReviewSha256)}
            $acceptanceLease=$validator.Invoke($null,$validationArguments)
            $maintenanceBasis=$acceptanceLease.ReportJson|ConvertFrom-Json
        }
        $runtimeRelative='r/'+$zipHash.Substring(0,16);$runtime=Join-Path $root $runtimeRelative;Assert-Ordinary $runtime
        $server=Join-Path $source 'server'
        $entries=@(Get-ChildItem -LiteralPath $server -Recurse -Force -File|Sort-Object FullName|ForEach-Object{
            Assert-Ordinary $_.FullName
            [ordered]@{path=$_.FullName.Substring($server.Length+1).Replace('\','/');bytes=$_.Length;sha256=Get-Digest $_.FullName}
        })
        if($entries.Count -lt 4 -or $entries.Count -gt 250){throw 'Native runtime inventory bound'}
        if(-not(Test-Path -LiteralPath $runtime)){
            $stage=Join-Path $root ('r\.stage-'+[Guid]::NewGuid().ToString('N'));[IO.Directory]::CreateDirectory($stage)|Out-Null
            foreach($entry in $entries){$target=Join-Path $stage $entry.path;[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))|Out-Null;[IO.File]::Copy((Join-Path $server $entry.path),$target,$false);if((Get-Digest $target) -cne $entry.sha256){throw 'Native staging bytes differ'}}
            [IO.Directory]::Move($stage,$runtime)
        }
        if(@(Get-ChildItem -LiteralPath $runtime -Recurse -Force -File).Count -ne $entries.Count){throw 'Native immutable inventory differs'}
        foreach($entry in $entries){$target=Join-Path $runtime $entry.path;Assert-Ordinary $target;if((Get-Digest $target) -cne $entry.sha256){throw 'Native immutable bytes differ'}}
        $assets=@(Get-ChildItem -LiteralPath (Join-Path $source 'native-launcher-assets') -File)
        if($assets.Count -lt 3 -or $assets.Count -gt 20 -or -not($assets.Name -contains 'SiemensMCPServer.NativeLauncher.exe')){throw 'Native stable assets missing'}
        foreach($asset in $assets){
            $target=Join-Path $root $asset.Name;Assert-Ordinary $target
            if(Test-Path -LiteralPath $target){if((Get-Digest $target) -cne (Get-Digest $asset.FullName)){throw 'Native launcher ABI bytes differ; retain live peers for reviewed maintenance'}}
            else{[IO.File]::Copy($asset.FullName,$target,$false)}
        }
        $settings=Join-Path $root 'settings\safeguards.json';Assert-Ordinary $settings
        if(-not(Test-Path -LiteralPath $settings)){
            [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($settings))|Out-Null
            $policy=Get-Content -LiteralPath (Join-Path $source 'scripts/fixtures/native-pilot-policy.json') -Raw|ConvertFrom-Json
            if(-not $PilotOnly){$policy.maxMcpFrontends=4;$policy.maxMetadataFrontends=32;$policy.maxOwnedResources=64;$policy.analysisParallelism=2}
            if($AllowWrites){foreach($field in @('desktopWritesEnabled','mcpWritesEnabled','allowApply','allowCompile','allowSave','allowArchive','allowReopen','allowDelete','allowOverwrite','allowSourceReplacement','allowProjectTextImport')){$policy.$field=$true}}
            Write-Record $settings $policy
        }
        $snapshots=Join-Path $root 'launcher\snapshots';[IO.Directory]::CreateDirectory($snapshots)|Out-Null
        $snapshot=[ordered]@{schemaVersion=1;profile='direct-native';version=$build.displayVersion;packageSha256=$zipHash;runtime=$runtimeRelative;tiaVersion=$build.tiaPortalApi;allowWrites=[bool]$AllowWrites;files=$entries}
        $snapshotStage=Join-Path $snapshots ('.stage-'+[Guid]::NewGuid().ToString('N'));Write-Record $snapshotStage $snapshot;$snapshotHash=Get-Digest $snapshotStage
        $snapshotPath=Join-Path $snapshots ($snapshotHash+'.json')
        if(Test-Path -LiteralPath $snapshotPath){if((Get-Digest $snapshotPath) -cne $snapshotHash){throw 'Native snapshot differs'}}else{[IO.File]::Move($snapshotStage,$snapshotPath)}
        $pluginName=$build.displayVersion+'-'+$zipHash.Substring(0,12);$plugin=Join-Path $root ('CodexMarketplace\plugins\'+$pluginName);Assert-Ordinary $plugin
        $environment=[ordered]@{DOTNET_EnableDiagnostics='0';DOTNET_DbgEnableMiniDump='0';COMPlus_EnableDiagnostics='0';COMPlus_DbgEnableMiniDump='0';DOTNET_STARTUP_HOOKS='';DOTNET_ADDITIONAL_DEPS='';DOTNET_SHARED_STORE='';CORECLR_ENABLE_PROFILING='0';COR_ENABLE_PROFILING='0'}
        $launch=@{mcpServers=@{'siemens-mcp-server'=@{command=(Join-Path $root 'SiemensMCPServer.NativeLauncher.exe');args=@();cwd=$root;env=$environment}}}
        if(-not(Test-Path -LiteralPath $plugin)){
            [IO.Directory]::CreateDirectory($plugin)|Out-Null
            foreach($relative in @('plugin.json','.codex-plugin/plugin.json','LICENSE')){$target=Join-Path $plugin $relative;[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))|Out-Null;[IO.File]::Copy((Join-Path $source $relative),$target,$false)}
            foreach($directory in @('skills','licenses')){Copy-Item -LiteralPath (Join-Path $source $directory) -Destination $plugin -Recurse}
            Write-Record (Join-Path $plugin '.mcp.json') $launch
            $portable=@{mcpServers=@{'siemens-mcp-server'=@{type='stdio';command=(Join-Path $root 'SiemensMCPServer.NativeLauncher.exe');args=@();cwd=$root;env=$environment}}};Write-Record (Join-Path $plugin 'mcp.json') $portable
            $derived=@(Get-ChildItem -LiteralPath $plugin -Recurse -Force -File|Sort-Object FullName|ForEach-Object{[ordered]@{path=$_.FullName.Substring($plugin.Length+1).Replace('\','/');bytes=$_.Length;sha256=Get-Digest $_.FullName}})
            Write-Record (Join-Path $plugin 'manifest.json') $derived
        }else{
            $existing=Get-Content -LiteralPath (Join-Path $plugin '.mcp.json') -Raw|ConvertFrom-Json
            $server=$existing.mcpServers.'siemens-mcp-server'
            if(@($existing.mcpServers.PSObject.Properties).Count -ne 1 -or $server.command -cne $launch.mcpServers.'siemens-mcp-server'.command -or @($server.args).Count -ne 0 -or $server.cwd -cne $root -or @($server.env.PSObject.Properties).Count -ne $environment.Count){throw 'Derived native plugin binding differs'}
            foreach($key in $environment.Keys){if($server.env.$key -cne $environment[$key]){throw 'Derived native environment differs'}}
            foreach($skill in Get-ChildItem -LiteralPath (Join-Path $source 'skills') -Recurse -File){$relative=$skill.FullName.Substring((Join-Path $source 'skills').Length+1);if((Get-Digest (Join-Path $plugin ('skills/'+$relative))) -cne (Get-Digest $skill.FullName)){throw 'Derived native skill bytes differ'}}
            foreach($relative in @('plugin.json','.codex-plugin/plugin.json','LICENSE')){if((Get-Digest (Join-Path $plugin $relative)) -cne (Get-Digest (Join-Path $source $relative))){throw 'Derived native metadata differs'}}
            $derived=Get-Content -LiteralPath (Join-Path $plugin 'manifest.json') -Raw|ConvertFrom-Json
            if(@(Get-ChildItem -LiteralPath $plugin -Recurse -Force -File).Count -ne @($derived).Count+1){throw 'Derived native inventory differs'}
            foreach($entry in $derived){$target=Join-Path $plugin $entry.path;Assert-Ordinary $target;if(-not $target.StartsWith($plugin+'\',[StringComparison]::OrdinalIgnoreCase) -or (Get-Digest $target) -cne $entry.sha256){throw 'Derived native inventory hash differs'}}
        }
        if($AcceptanceReceipt){$acceptance=Join-Path $root 'acceptance';[IO.Directory]::CreateDirectory($acceptance)|Out-Null;$acceptanceHash=Get-Digest $AcceptanceReceipt;$target=Join-Path $acceptance ($acceptanceHash+'.json');if(-not(Test-Path -LiteralPath $target)){[IO.File]::Copy((Resolve-Path -LiteralPath $AcceptanceReceipt).Path,$target,$false)}elseif((Get-Digest $target) -cne $acceptanceHash){throw 'Retained acceptance differs'}}
        $catalogRoot=Join-Path $root 'CodexMarketplace\.agents\plugins';[IO.Directory]::CreateDirectory($catalogRoot)|Out-Null
        $catalog=Join-Path $catalogRoot 'marketplace.json';$catalogStage=$catalog+'.'+[Guid]::NewGuid().ToString('N')+'.tmp'
        Write-Record $catalogStage @{name='siemens-mcp-server-local';interface=@{displayName='SiemensMCPServer (local)'};plugins=@(@{name='siemens-mcp-server';source=@{source='local';path=('./plugins/'+$pluginName)};policy=@{installation='AVAILABLE';authentication='ON_INSTALL'};category='Productivity'})}
        $pointerStage=$pointer+'.'+[Guid]::NewGuid().ToString('N')+'.tmp';Write-Record $pointerStage @{schemaVersion=1;snapshotSha256=$snapshotHash}
        $observed=if(Test-Path -LiteralPath $pointer){Get-Digest $pointer}else{'absent'}
        if($observed -cne $prior){throw 'Native pointer changed while staging; no retry'}
        $backup=$null
        if($prior -eq 'absent'){[IO.File]::Move($pointerStage,$pointer)}elseif((Get-Digest $pointerStage) -cne $prior){$backup=Join-Path $root ('launcher\selection-before-'+[Guid]::NewGuid().ToString('N')+'.json');[IO.File]::Replace($pointerStage,$pointer,$backup)}
        if(Test-Path -LiteralPath $catalog){[IO.File]::Replace($catalogStage,$catalog,($catalog+'.'+[Guid]::NewGuid().ToString('N')+'.bak'))}else{[IO.File]::Move($catalogStage,$catalog)}
        $receipt=[ordered]@{state='selected';profile='direct-native';pilotOnly=[bool]$PilotOnly;version=$build.displayVersion;packageSha256=$zipHash;snapshotSha256=$snapshotHash;selectionSha256=Get-Digest $pointer;priorSelectionSha256=$prior;selectionBackup=$backup;command=(Join-Path $root 'SiemensMCPServer.NativeLauncher.exe');args=@();cwd=$root;env=$environment;runtime=$runtime;pluginSource=$plugin;marketplaceRoot=(Join-Path $root 'CodexMarketplace');safeguardsFile=$settings;settingsChanged=$false;acceptanceKind=$(if($PilotOnly){'pilot-only'}elseif($maintenance){'maintenance-scope'}else{'full-native'});maintenanceBasis=$(if($maintenance){$maintenanceBasis}else{$null});acceptanceReceiptSha256=$(if($AcceptanceReceipt){Get-Digest $AcceptanceReceipt}else{$null});nativeAcceptanceReceiptSha256=$(if(-not $PilotOnly -and $AcceptanceReceipt -and -not $maintenance){Get-Digest $AcceptanceReceipt}else{$null});maintenanceAcceptanceReceiptSha256=$(if($maintenance){Get-Digest $AcceptanceReceipt}else{$null})}
        Write-Record (Join-Path $root ('installation-'+[Guid]::NewGuid().ToString('N')+'.json')) $receipt
        $receipt|ConvertTo-Json -Depth 12
    }finally{if($acceptanceLease){$acceptanceLease.Dispose()};if($publisherLease){$publisherLease.Dispose()};$lock.Dispose()}
}catch{[Console]::Error.WriteLine('Siemens native installation failed: '+$_.Exception.Message);exit 1}
