param([Parameter(Mandatory=$true)][string]$Manifest,[Parameter(Mandatory=$true)][string]$ExpectedSha256,[Parameter(Mandatory=$true)][string]$WorkDirectory)
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'));$work=[IO.Path]::GetFullPath($WorkDirectory)
if(Test-Path -LiteralPath $work){throw 'Use a new retained harmless control directory'}
function Assert-ControlPath([string]$Path) {
    $full=[IO.Path]::GetFullPath($Path)
    if(-not $full.StartsWith($work.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Control path escapes the named workspace'}
    return $full
}
[IO.Directory]::CreateDirectory($work)|Out-Null
$clone=Assert-ControlPath (Join-Path $work 'verified-copy');[IO.Directory]::CreateDirectory($clone)|Out-Null
$data=Get-Content -LiteralPath $Manifest -Raw -Encoding UTF8|ConvertFrom-Json
foreach($row in $data.files) {
    if([IO.Path]::GetFileName($row.path) -cne $row.path){throw 'Unsafe control source'}
    [IO.File]::Copy((Join-Path ([IO.Path]::GetDirectoryName($Manifest)) $row.path),(Assert-ControlPath (Join-Path $clone $row.path)),$false)
}
$copy=Join-Path $clone 'publisher-manifest.json';[IO.File]::Copy($Manifest,$copy,$false)
$lease=$null
try {
    $lease=& (Join-Path $repo 'build/Open-MaintenancePublisher.ps1') -Manifest $copy -ExpectedSha256 $ExpectedSha256
    $entry=Assert-ControlPath (Join-Path $clone $data.entry);$entryMoved=Assert-ControlPath ($entry+'.moved');$folderMoved=Assert-ControlPath ($clone+'-moved')
    $folderRefused=$false;$entryRefused=$false
    try{[IO.Directory]::Move($clone,$folderMoved)}catch [IO.IOException]{$folderRefused=$true}
    try{[IO.File]::Move($entry,$entryMoved)}catch [IO.IOException]{$entryRefused=$true}
    if(-not $folderRefused -or -not $entryRefused){throw 'Verified publisher path replacement was not excluded'}
    $lease.DirectoryPins.Check();$held=$lease.DirectoryPins.HeldDirectoryCount
}finally{if($lease){$lease.Dispose()}}
# Separate nonloaded files prove replacement itself is available after release.
$plain=Assert-ControlPath (Join-Path $work 'plain');[IO.Directory]::CreateDirectory($plain)|Out-Null
$plainEntry=Join-Path $plain 'entry.txt';[IO.File]::WriteAllText($plainEntry,'harmless retained bytes')
$pins=[SiemensPublisherDirectoryLease]::new($plain)
$file=[IO.File]::Open($plainEntry,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read)
$pins.CheckFile($plainEntry,$file.SafeFileHandle);$file.Dispose();$pins.Dispose()
$plainMoved=Assert-ControlPath (Join-Path $work 'plain-after-release');[IO.Directory]::Move($plain,$plainMoved)
[IO.File]::Move((Join-Path $plainMoved 'entry.txt'),(Join-Path $plainMoved 'entry-after-release.txt'))
[ordered]@{state='harmless-publisher-loader-control-passed';ancestorDirectoriesHeld=$held;heldFolderRenameRefused=$folderRefused;heldEntryReplacementRefused=$entryRefused;plainFolderAndEntryMoveAfterRelease=$true;nativeCalls=0;mcpStarted=$false;retainedAt=$work}|ConvertTo-Json
