param(
    [Parameter(Mandatory=$true)][string]$Root,
    [Parameter(Mandatory=$true)][ValidateSet('prepare','apply','restore')][string]$Action,
    [Parameter(Mandatory=$true)][string]$Plan,
    [string]$ExpectedPlanSha256='',
    [string]$BackendRoot=''
)
$ErrorActionPreference='Stop'
$Action=$Action.ToLowerInvariant()
# Explicit app maintenance through the selected backend's early CLI branch.
# No framework, MCP connection, workspace, worker or Siemens API is started.
function Assert-IndexOrdinary([string]$Path) {
    for($p=[IO.Path]::GetFullPath($Path);$p;$p=[IO.Path]::GetDirectoryName($p)) {
        if((Test-Path -LiteralPath $p) -and ((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Linked maintenance path refused'}
    }
}
if(-not [IO.Path]::IsPathRooted($Root) -or -not [IO.Path]::IsPathRooted($Plan)){throw 'Supply explicit absolute app root and plan paths'}
$Root=[IO.Path]::GetFullPath($Root).TrimEnd('\','/');Assert-IndexOrdinary $Root;Assert-IndexOrdinary $Plan
if(-not $BackendRoot){$BackendRoot=$Root}
if(-not [IO.Path]::IsPathRooted($BackendRoot)){throw 'BackendRoot must be an explicit absolute reviewed app root'}
$BackendRoot=[IO.Path]::GetFullPath($BackendRoot).TrimEnd('\','/');Assert-IndexOrdinary $BackendRoot
if($Action -ne 'prepare' -and $ExpectedPlanSha256 -cnotmatch '^[0-9a-f]{64}$'){throw 'Supply the independently reviewed raw plan SHA256'}
if($Action -eq 'prepare' -and $ExpectedPlanSha256){throw 'Prepare does not accept an apply approval'}
$leases=[Collections.Generic.List[IO.FileStream]]::new()
function Read-IndexPinned([string]$Path,[long]$Maximum,[string]$Expected='') {
    Assert-IndexOrdinary $Path
    $stream=[IO.File]::Open($Path,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read);$leases.Add($stream)
    if($stream.Length -gt $Maximum){throw 'Maintenance input exceeds bound'}
    $sha=[Security.Cryptography.SHA256]::Create()
    try {$hash=[BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}
    if($Expected -and $hash -cne $Expected){throw 'Selected native runtime hash mismatch'}
    $stream.Position=0
    return $stream
}
try {
    $pointerPath=Join-Path $BackendRoot 'launcher/current.json';$pointerStream=Read-IndexPinned $pointerPath 65536
    $reader=[IO.StreamReader]::new($pointerStream,[Text.Encoding]::UTF8,$true,1024,$true);$pointer=$reader.ReadToEnd()|ConvertFrom-Json;$reader.Dispose()
    if($pointer.schemaVersion -ne 1 -or $pointer.snapshotSha256 -cnotmatch '^[0-9a-f]{64}$'){throw 'Invalid native selection pointer'}
    $snapshotPath=Join-Path $BackendRoot ('launcher/snapshots/'+$pointer.snapshotSha256+'.json');$snapshotStream=Read-IndexPinned $snapshotPath 1048576 $pointer.snapshotSha256
    $reader=[IO.StreamReader]::new($snapshotStream,[Text.Encoding]::UTF8,$true,1024,$true);$snapshot=$reader.ReadToEnd()|ConvertFrom-Json;$reader.Dispose()
    if($snapshot.schemaVersion -ne 1 -or $snapshot.profile -cne 'direct-native' -or $snapshot.runtime -cnotmatch '^r/[0-9a-f]{16}$' -or $snapshot.files.Count -lt 4 -or $snapshot.files.Count -gt 250){throw 'Invalid selected native runtime'}
    $runtime=Join-Path $BackendRoot $snapshot.runtime;Assert-IndexOrdinary $runtime
    $seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach($entry in $snapshot.files) {
        if($entry.path -match '\\|(^|/)(\.|\.\.)($|/)|:' -or -not $seen.Add($entry.path) -or $entry.sha256 -cnotmatch '^[0-9a-f]{64}$' -or $entry.bytes -lt 0 -or $entry.bytes -gt 67108864){throw 'Invalid selected native member'}
        $file=[IO.Path]::GetFullPath((Join-Path $runtime $entry.path))
        if(-not $file.StartsWith($runtime+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Runtime member escaped root'}
        $stream=Read-IndexPinned $file 67108864 $entry.sha256
        if($stream.Length -ne $entry.bytes){throw 'Runtime member length differs'}
    }
    if(-not $seen.Contains('SiemensMCPServer.Mcp.exe')){throw 'Native backend is absent'}
    if(@(Get-ChildItem -LiteralPath $runtime -Recurse -File -Force).Count -ne $seen.Count){throw 'Unexpected selected runtime member'}
    $backend=Join-Path $runtime 'SiemensMCPServer.Mcp.exe'
    $arguments=@('--native-index-maintenance',('--root='+$Root),('--action='+$Action),('--plan='+[IO.Path]::GetFullPath($Plan)))
    if($ExpectedPlanSha256){$arguments+='--expected-plan-sha256='+$ExpectedPlanSha256}
    & $backend @arguments | Out-String | Write-Output
    if($LASTEXITCODE -ne 0){throw 'Native index maintenance refused; preserve plan and any partial batch. Do not retry apply.'}
} finally { foreach($stream in $leases){$stream.Dispose()} }
