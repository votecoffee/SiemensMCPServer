param([Parameter(Mandatory=$true)][string]$OutputDirectory, [switch]$ImageCase, [switch]$ReferenceRead, [switch]$IdleLifecycle, [switch]$IdleWorkers, [switch]$StageSchema, [switch]$IndependentCleanup, [switch]$StdioCleanup, [switch]$FourReaders, [switch]$ReferenceMatcher, [switch]$ManualBudget)
$ErrorActionPreference='Stop'
if(([int][bool]$ImageCase+[int][bool]$ReferenceRead+[int][bool]$IdleLifecycle+[int][bool]$IdleWorkers+[int][bool]$StageSchema+[int][bool]$IndependentCleanup+[int][bool]$StdioCleanup+[int][bool]$FourReaders+[int][bool]$ReferenceMatcher+[int][bool]$ManualBudget) -gt 1){throw 'Select exactly one fixed operator transition'}
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'));$output=[IO.Path]::GetFullPath($OutputDirectory)
if(Test-Path -LiteralPath $output){throw 'Use a new publisher output directory; previous reviewed bytes are retained'}
$commit=(& git -C $repo rev-parse HEAD);if($LASTEXITCODE -ne 0 -or (& git -C $repo status --porcelain)){throw 'Commit the clean operator sources before publishing its bundle'}
& dotnet publish (Join-Path $repo 'MaintenancePublisher/SiemensMCPServer.MaintenancePublisher.csproj') -c Release --nologo -v minimal -p:RestoreLockedMode=true -o $output
if($LASTEXITCODE -ne 0){throw 'Publisher library build failed; incomplete output retained'}
foreach($name in @('Publish-Reviewed142259Maintenance.ps1','Publish-ReviewedImageCaseMaintenance.ps1','Publish-ReviewedReferenceReadMaintenance.ps1','Publish-ReviewedIdleLifecycleMaintenance.ps1','Publish-ReviewedIdleWorkersMaintenance.ps1','Publish-ReviewedStageSchemaMaintenance.ps1','Publish-ReviewedIndependentCleanupMaintenance.ps1','Publish-ReviewedStdioCleanupMaintenance.ps1','Publish-ReviewedFourReadersMaintenance.ps1','Publish-ReviewedReferenceMatcherMaintenance.ps1','Publish-ReviewedManualBudgetMaintenance.ps1','Open-MaintenancePublisher.ps1','Install-StableNativeMcp.ps1','Install-CodexPlugin.ps1','Version-Common.ps1')){[IO.File]::Copy((Join-Path $PSScriptRoot $name),(Join-Path $output $name),$false)}
[IO.File]::Copy((Join-Path $repo 'LICENSE'),(Join-Path $output 'LICENSE'),$false)
[IO.File]::Copy((Join-Path $repo 'plugin/licenses/DotNet-MIT.txt'),(Join-Path $output 'DOTNET-LICENSE.txt'),$false)
$files=@(Get-ChildItem -LiteralPath $output -File|Sort-Object Name|ForEach-Object{
    $raw=[IO.File]::ReadAllBytes($_.FullName);$h=[Security.Cryptography.SHA256]::Create()
    try{[ordered]@{path=$_.Name;bytes=$raw.Length;sha256=[BitConverter]::ToString($h.ComputeHash($raw)).Replace('-','').ToLowerInvariant()}}finally{$h.Dispose()}
})
$data=[ordered]@{format='siemens-exact142259-publisher-v1';entry='SiemensMCPServer.MaintenancePublisher.dll';operatorSourceCommit=$commit;runtimeSourceCommit='c174757abc3552dc751479cb3f175f6e7ebaa1fc';runtimePackageSha256='c6fed4f8b67f5d8080657eb549a35f9ff56d2c749a1e6bda0544db27f476aab8';files=$files}
if($ImageCase){$data.format='siemens-exact-image-case-publisher-v1';$data.runtimeSourceCommit='f880de8cc4a58f42410753ab3503e8d9548da702';$data.runtimePackageSha256='46e083adf8961ef882a3168c07c2f32d5dffaf675fdb676ddf7e411424275e0d'}
if($ReferenceRead){$data.format='siemens-exact-reference-read-publisher-v1';$data.runtimeSourceCommit='a04fa51bc662bc3e557e29ac84bb02b59eed952a';$data.runtimePackageSha256='026db6344e096a6958d8fc9cd92acb9f2bb69efa4019f20fc295502bb34d2da4'}
if($IdleLifecycle){$data.format='siemens-exact-idle-lifecycle-publisher-v1';$data.runtimeSourceCommit='02e99a6c1a4dc728f22848848b20edd3ceff8f60';$data.runtimePackageSha256='1e8de29caa22631ce66c45c01ba02f125939f335e6a770049a8af227676459b2'}
if($IdleWorkers){$data.format='siemens-exact-idle-workers-publisher-v1';$data.runtimeSourceCommit='60cf1fe938f0cf6d3bfafabbd403d9adb44ef373';$data.runtimePackageSha256='a5e2cd69d020c9e5200a12e2ec69edcfcd0a1afcd22c6595d1142c71f14d3e98'}
if($StageSchema){$data.format='siemens-exact-idle-stage-schema-publisher-v1';$data.runtimeSourceCommit='fb7e47d91e503147c0b746ceb3fddf3b4ec9eace';$data.runtimePackageSha256='4cbf652e14c00f3e654d9a7c13a9d705f98cfd234110709b3637d3c9547ec949'}
if($IndependentCleanup){$data.format='siemens-exact-independent-worker-cleanup-publisher-v1';$data.runtimeSourceCommit='4485fa811358021d876baa95976a2f59450d2ff6';$data.runtimePackageSha256='3b2b976f55cc23e39641e2e1ebb71102dcec12964dbbb01812ac843b52b18812'}
if($StdioCleanup){$data.format='siemens-exact-worker-stdio-cleanup-publisher-v1';$data.runtimeSourceCommit='a704ae2f675796913d127746cec956469c6b69b0';$data.runtimePackageSha256='27d34d91154963ca4c74f80d5085b9370356b16eab4a4da04b4365eae5648444'}
if($FourReaders){$data.format='siemens-exact-reference-read-concurrency-publisher-v1';$data.runtimeSourceCommit='cc4fc427e356eebec4b131dd2a57a14549f33cf6';$data.runtimePackageSha256='7e777defa0675863a27ba88164930741ec09c0c5e6e56ca2b05b6026a48a239d'}
if($ReferenceMatcher){$data.format='siemens-exact-reference-matcher-publisher-v1';$data.runtimeSourceCommit='e9fd24909f623712a7ca50cd4f3ab613cf70dc73';$data.runtimePackageSha256='76e11bce72b495a79d5175eb084de029c8a01dbd5608a08e8e890f3434242011'}
if($ManualBudget){$data.format='siemens-exact-manual-index-budget-publisher-v1';$data.runtimeSourceCommit='783ab2c886b6cba4b392b0a7aa7ed44e178c758a';$data.runtimePackageSha256='fdad40edf0f45b0438d513a88a468304ed695aac9299293dd2674f148b740d63'}
$path=Join-Path $output 'publisher-manifest.json';[IO.File]::WriteAllText($path,($data|ConvertTo-Json -Depth 6),[Text.UTF8Encoding]::new($false))
$raw=[IO.File]::ReadAllBytes($path);$h=[Security.Cryptography.SHA256]::Create()
try{[ordered]@{state='built-not-published';manifest=$path;sha256=[BitConverter]::ToString($h.ComputeHash($raw)).Replace('-','').ToLowerInvariant();operatorSourceCommit=$commit;runtimeRebuilt=$false}|ConvertTo-Json}finally{$h.Dispose()}
