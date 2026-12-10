param(
    [ValidateSet('V15.1', 'V19')][string]$TiaPortalVersion = 'V15.1',
    [string]$InstallRoot = (Join-Path $env:LOCALAPPDATA 'SiemensMCPServer/Desktop'),
    [string]$ProgramsDirectory = [Environment]::GetFolderPath('Programs'),
    [switch]$NoShortcut,
    [switch]$Run
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Desktop-Common.ps1')
$package = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$manifest = Get-Content -LiteralPath (Join-Path $package 'distribution.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if ($manifest.format -cne 'siemens-windows-distribution-v1' -or $manifest.version -notmatch '^\d+\.\d+\.\d+$' -or
    $manifest.desktopProfiles -notcontains $TiaPortalVersion) { throw 'Invalid distribution manifest or unavailable API profile.' }
$prefix = 'desktop/' + $TiaPortalVersion + '/'
$files = @($manifest.files | Where-Object { $_.path.StartsWith($prefix, [StringComparison]::Ordinal) })
if (!$files.Count) { throw 'The selected desktop profile is empty.' }
$programFilesRoot = if ($env:ProgramW6432) { $env:ProgramW6432 } else { $env:ProgramFiles }
$api = Join-Path $programFilesRoot ('Siemens/Automation/Portal ' + $TiaPortalVersion.Replace('.', '_') + '/PublicAPI/' + $TiaPortalVersion + '/Siemens.Engineering.dll')
if (!(Test-Path -LiteralPath $api -PathType Leaf)) { throw "Install TIA Portal $TiaPortalVersion with its Openness API before installing this desktop profile. The standalone CLI needs no TIA installation." }
foreach ($file in $files) {
    if ($file.path -notmatch '^desktop/(V15\.1|V19)/[a-zA-Z0-9._/-]+$' -or $file.path.Contains('..') -or $file.sha256 -notmatch '^[0-9a-f]{64}$') { throw 'Invalid payload path or hash.' }
    $source = [IO.Path]::GetFullPath((Join-Path $package $file.path))
    if (!$source.StartsWith($package + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -or
        !(Test-Path -LiteralPath $source -PathType Leaf) -or (Get-Item -LiteralPath $source).Length -ne $file.bytes -or
        (Get-DesktopFileHash $source) -cne $file.sha256) { throw "Package verification failed: $($file.path)" }
}
$root = [IO.Path]::GetFullPath($InstallRoot)
$relative = 'apps/' + $manifest.version + '-' + $TiaPortalVersion.Replace('.', '_') + '-' + [Guid]::NewGuid().ToString('N')
$destination = Join-Path $root $relative
[IO.Directory]::CreateDirectory($destination) | Out-Null
foreach ($file in $files) {
    $target = Join-Path $destination $file.path.Substring($prefix.Length)
    [IO.Directory]::CreateDirectory((Split-Path -Parent $target)) | Out-Null
    Copy-Item -LiteralPath (Join-Path $package $file.path) -Destination $target
    if ((Get-DesktopFileHash $target) -cne $file.sha256) { throw 'Installed payload verification failed. Previous selection is preserved.' }
}
Copy-Item -LiteralPath (Join-Path $package 'LICENSE') -Destination $destination
$executable = Join-Path $destination 'SiemensMCPServer.exe'
$info = [Diagnostics.FileVersionInfo]::GetVersionInfo($executable)
$shortcutPath = $null
if (!$NoShortcut) {
    if ([string]::IsNullOrWhiteSpace($ProgramsDirectory)) { throw 'Start menu location unavailable. Use -NoShortcut.' }
    $directory = Join-Path ([IO.Path]::GetFullPath($ProgramsDirectory)) 'SiemensMCPServer'
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $shortcutPath = Join-Path $directory ("SiemensMCPServer ($TiaPortalVersion).lnk")
    $shell = New-Object -ComObject WScript.Shell
    try {
        $shortcut = $shell.CreateShortcut($shortcutPath)
        try {
            $shortcut.TargetPath = $executable; $shortcut.Arguments = '--tia-version=' + $TiaPortalVersion
            $shortcut.WorkingDirectory = $destination; $shortcut.IconLocation = $executable + ',0'
            $shortcut.Description = 'Comfort / Unified HMI and offline PLC import and export'; $shortcut.Save()
        } finally { [Runtime.InteropServices.Marshal]::FinalReleaseComObject($shortcut) | Out-Null }
    } finally { [Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell) | Out-Null }
}
$receipt = [ordered]@{ format = 'siemens-desktop-install-v1'; installedUtc = [DateTime]::UtcNow.ToString('O'); api = $TiaPortalVersion;
    engineeringVersion = $TiaPortalVersion; directory = $relative; executableSha256 = Get-DesktopFileHash $executable;
    version = $info.ProductVersion; packageVersion = $manifest.version; sourceCommit = $manifest.sourceCommit;
    startMenuShortcut = $shortcutPath; codexSettingsChanged = $false; nativeProjectChanged = $false }
$active = Join-Path $root 'active.json'
$temporary = Join-Path $root ('active-' + [Guid]::NewGuid().ToString('N') + '.tmp')
[IO.File]::WriteAllText($temporary, ($receipt | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
if (Test-Path -LiteralPath $active) { [IO.File]::Replace($temporary, $active, (Join-Path $root ('active-previous-' + [Guid]::NewGuid().ToString('N') + '.json'))) }
else { [IO.File]::Move($temporary, $active) }
Write-Output "Installed desktop $TiaPortalVersion. Start menu shortcut: $shortcutPath"
if ($Run) { & (Join-Path $PSScriptRoot 'Start-Desktop.ps1') -InstallRoot $root }
