[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Package,
    [Parameter(Mandatory=$true)][string]$InstallRoot,
    [Parameter(Mandatory=$true)][string]$AcceptanceReceipt,
    [Parameter(Mandatory=$true)][string]$ExpectedSelectionSha256,
    [Parameter(Mandatory=$true)][string]$ExpectedAcceptanceSha256,
    [Parameter(Mandatory=$true)][string]$ExpectedSourceReviewSha256,
    [Parameter(Mandatory=$true)][string]$ExpectedActualReviewSha256,
    [Parameter(Mandatory=$true)][string]$PublisherManifest,
    [Parameter(Mandatory=$true)][string]$ExpectedPublisherManifestSha256,
    [switch]$AllowWrites,
    [switch]$Publish
)
$ErrorActionPreference='Stop'
if($PSVersionTable.PSEdition -ne 'Desktop'){throw 'Use Windows PowerShell: powershell.exe -NoProfile -File. This operator validator targets .NET Framework4.8; PowerShell Core may preload incompatible JSON assemblies.'}
if($Publish) {
    $installArguments=@{};foreach($key in $PSBoundParameters.Keys){if($key -ne 'Publish'){$installArguments[$key]=$PSBoundParameters[$key]}}
    & (Join-Path $PSScriptRoot 'Install-StableNativeMcp.ps1') @installArguments -NoPause
    return
}
$module=$null;$lease=$null
try {
    $module=& (Join-Path $PSScriptRoot 'Open-MaintenancePublisher.ps1') -Manifest $PublisherManifest -ExpectedSha256 $ExpectedPublisherManifestSha256
    $method=$module.Assembly.GetType('SiemensMCPServer.Mcp.NativeMaintenanceAcceptance',$true).GetMethod('ValidateExactIndependentCleanup')
    $arguments=[object[]]@([IO.Path]::GetFullPath($AcceptanceReceipt),[IO.Path]::GetFullPath($Package),'',[IO.Path]::GetFullPath($InstallRoot),$ExpectedSelectionSha256,[bool]$AllowWrites,$ExpectedAcceptanceSha256,$ExpectedSourceReviewSha256,$ExpectedActualReviewSha256)
    $lease=$method.Invoke($null,$arguments)
    [ordered]@{state='validated-not-published';runtimeRebuilt=$false;normalInstallationChanged=$false;publisherManifestSha256=$ExpectedPublisherManifestSha256;acceptance=($lease.ReportJson|ConvertFrom-Json)}|ConvertTo-Json -Depth 16
}finally{if($lease){$lease.Dispose()};if($module){$module.Dispose()}}
