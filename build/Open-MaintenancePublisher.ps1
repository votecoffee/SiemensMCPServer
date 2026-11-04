param([Parameter(Mandatory=$true)][string]$Manifest,[Parameter(Mandatory=$true)][string]$ExpectedSha256)
$ErrorActionPreference='Stop'
if($PSVersionTable.PSEdition -ne 'Desktop'){throw 'Use Windows PowerShell: powershell.exe -NoProfile -File. This operator validator targets .NET Framework4.8; PowerShell Core may preload incompatible JSON assemblies.'}
$held=[Collections.Generic.List[IDisposable]]::new()
if(-not ('SiemensPublisherDirectoryLease' -as [type])) { Add-Type -TypeDefinition @'
using System;using System.IO;using System.Text;using System.Collections.Generic;using System.ComponentModel;using System.Runtime.InteropServices;using Microsoft.Win32.SafeHandles;
public sealed class SiemensPublisherDirectoryLease:IDisposable {
 [StructLayout(LayoutKind.Sequential)]struct Info {public uint Attributes;public System.Runtime.InteropServices.ComTypes.FILETIME Created,Accessed,Written;public uint Volume,High,Low,Links,IndexHigh,IndexLow;}
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern SafeFileHandle CreateFile(string p,uint a,uint s,IntPtr x,uint m,uint f,IntPtr t);
 [DllImport("kernel32.dll",SetLastError=true)]static extern bool GetFileInformationByHandle(SafeFileHandle h,out Info i);
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern uint GetFinalPathNameByHandle(SafeFileHandle h,StringBuilder p,uint n,uint f);
 readonly List<SafeFileHandle> handles=new List<SafeFileHandle>();readonly List<string> paths=new List<string>();
 public int HeldDirectoryCount {get{return handles.Count;}}
 static string Physical(SafeFileHandle h){var b=new StringBuilder(32768);uint n=GetFinalPathNameByHandle(h,b,(uint)b.Capacity,0);if(n==0||n>=b.Capacity)throw new Win32Exception();string p=b.ToString();return p.StartsWith(@"\\?\UNC\")?@"\\"+p.Substring(8):p.StartsWith(@"\\?\")?p.Substring(4):p;}
 void Pin(string path){string parent=Path.GetDirectoryName(path);if(parent!=null)Pin(parent);var h=CreateFile(path,0x80000000,3,IntPtr.Zero,3,0x02200000,IntPtr.Zero);if(h.IsInvalid){h.Dispose();throw new Win32Exception();}handles.Add(h);paths.Add(path);Check();}
 public SiemensPublisherDirectoryLease(string path){try{Pin(Path.GetFullPath(path));}catch{Dispose();throw;}}
 public void Check(){for(int n=0;n<handles.Count;n++){Info i;if(!GetFileInformationByHandle(handles[n],out i))throw new Win32Exception();if((i.Attributes&0x410)!=0x10||!string.Equals(Physical(handles[n]),paths[n],StringComparison.OrdinalIgnoreCase))throw new IOException("Publisher ancestor identity changed");}}
 public void CheckFile(string path,SafeFileHandle h){Check();if(!string.Equals(Physical(h),Path.GetFullPath(path),StringComparison.OrdinalIgnoreCase))throw new IOException("Publisher leaf no longer belongs to retained ancestors");}
 public void Dispose(){for(int n=handles.Count-1;n>=0;n--)handles[n].Dispose();handles.Clear();paths.Clear();}
}
'@ }
$directoryPins=$null
function Assert-PublisherOrdinary([string]$Path) {
    for($p=[IO.Path]::GetFullPath($Path);$p;$p=[IO.Path]::GetDirectoryName($p)) {
        if((Test-Path -LiteralPath $p) -and ((Get-Item -LiteralPath $p -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Linked publisher input'}
    }
}
function Read-PublisherFile([string]$Path) {
    Assert-PublisherOrdinary $Path
    $directoryPins.Check()
    $stream=[IO.File]::Open($Path,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::Read);$held.Add($stream);$directoryPins.CheckFile($Path,$stream.SafeFileHandle)
    if($stream.Length -gt 8MB){throw 'Publisher member bound'}
    $memory=[IO.MemoryStream]::new();try{$stream.CopyTo($memory);return ,$memory.ToArray()}finally{$memory.Dispose()}
}
function Get-PublisherDigest([byte[]]$Raw) {
    $algorithm=[Security.Cryptography.SHA256]::Create();try{[BitConverter]::ToString($algorithm.ComputeHash($Raw)).Replace('-','').ToLowerInvariant()}finally{$algorithm.Dispose()}
}
try {
    if($ExpectedSha256 -cnotmatch '^[0-9a-f]{64}$'){throw 'Independently supplied publisher manifest hash required'}
    $Manifest=[IO.Path]::GetFullPath($Manifest);$root=[IO.Path]::GetDirectoryName($Manifest)
    $directoryPins=[SiemensPublisherDirectoryLease]::new($root);$held.Add($directoryPins)
    $raw=Read-PublisherFile $Manifest
    if((Get-PublisherDigest $raw) -cne $ExpectedSha256){throw 'Publisher manifest hash differs'}
    $data=[Text.Encoding]::UTF8.GetString($raw)|ConvertFrom-Json
    $oldPublisher=$data.format -ceq 'siemens-exact142259-publisher-v1' -and $data.runtimePackageSha256 -ceq 'c6fed4f8b67f5d8080657eb549a35f9ff56d2c749a1e6bda0544db27f476aab8'
    $casePublisher=$data.format -ceq 'siemens-exact-image-case-publisher-v1' -and $data.runtimePackageSha256 -ceq '46e083adf8961ef882a3168c07c2f32d5dffaf675fdb676ddf7e411424275e0d' -and $data.runtimeSourceCommit -ceq 'f880de8cc4a58f42410753ab3503e8d9548da702'
    $referencePublisher=$data.format -ceq 'siemens-exact-reference-read-publisher-v1' -and $data.runtimePackageSha256 -ceq '026db6344e096a6958d8fc9cd92acb9f2bb69efa4019f20fc295502bb34d2da4' -and $data.runtimeSourceCommit -ceq 'a04fa51bc662bc3e557e29ac84bb02b59eed952a'
    $idlePublisher=$data.format -ceq 'siemens-exact-idle-lifecycle-publisher-v1' -and $data.runtimePackageSha256 -ceq '1e8de29caa22631ce66c45c01ba02f125939f335e6a770049a8af227676459b2' -and $data.runtimeSourceCommit -ceq '02e99a6c1a4dc728f22848848b20edd3ceff8f60'
    $idleWorkersPublisher=$data.format -ceq 'siemens-exact-idle-workers-publisher-v1' -and $data.runtimePackageSha256 -ceq 'a5e2cd69d020c9e5200a12e2ec69edcfcd0a1afcd22c6595d1142c71f14d3e98' -and $data.runtimeSourceCommit -ceq '60cf1fe938f0cf6d3bfafabbd403d9adb44ef373'
    $stageSchemaPublisher=$data.format -ceq 'siemens-exact-idle-stage-schema-publisher-v1' -and $data.runtimePackageSha256 -ceq '4cbf652e14c00f3e654d9a7c13a9d705f98cfd234110709b3637d3c9547ec949' -and $data.runtimeSourceCommit -ceq 'fb7e47d91e503147c0b746ceb3fddf3b4ec9eace'
    $cleanupPublisher=$data.format -ceq 'siemens-exact-independent-worker-cleanup-publisher-v1' -and $data.runtimePackageSha256 -ceq '3b2b976f55cc23e39641e2e1ebb71102dcec12964dbbb01812ac843b52b18812' -and $data.runtimeSourceCommit -ceq '4485fa811358021d876baa95976a2f59450d2ff6'
    $stdioPublisher=$data.format -ceq 'siemens-exact-worker-stdio-cleanup-publisher-v1' -and $data.runtimePackageSha256 -ceq '27d34d91154963ca4c74f80d5085b9370356b16eab4a4da04b4365eae5648444' -and $data.runtimeSourceCommit -ceq 'a704ae2f675796913d127746cec956469c6b69b0'
    $fourReadersPublisher=$data.format -ceq 'siemens-exact-reference-read-concurrency-publisher-v1' -and $data.runtimePackageSha256 -ceq '7e777defa0675863a27ba88164930741ec09c0c5e6e56ca2b05b6026a48a239d' -and $data.runtimeSourceCommit -ceq 'cc4fc427e356eebec4b131dd2a57a14549f33cf6'
    $referenceMatcherPublisher=$data.format -ceq 'siemens-exact-reference-matcher-publisher-v1' -and $data.runtimePackageSha256 -ceq '76e11bce72b495a79d5175eb084de029c8a01dbd5608a08e8e890f3434242011' -and $data.runtimeSourceCommit -ceq 'e9fd24909f623712a7ca50cd4f3ab613cf70dc73'
    $manualBudgetPublisher=$data.format -ceq 'siemens-exact-manual-index-budget-publisher-v1' -and $data.runtimePackageSha256 -ceq 'fdad40edf0f45b0438d513a88a468304ed695aac9299293dd2674f148b740d63' -and $data.runtimeSourceCommit -ceq '783ab2c886b6cba4b392b0a7aa7ed44e178c758a'
    $successorCoveragePublisher=$data.format -ceq 'siemens-exact-successor-coverage-publisher-v1' -and $data.runtimePackageSha256 -ceq 'c9ddddb3e711e68141444836ee9cb662e71a824100cb59c74ac541db9003d135' -and $data.runtimeSourceCommit -ceq '2a47acf380577586957a8c151258ba5b6f630356'
    $manualPreflightPublisher=$data.format -ceq 'siemens-exact-manual-preflight-publisher-v1' -and $data.runtimePackageSha256 -ceq '72ac4b1848cde6c4e621319c79da88653126cb3c66f5e28ac545c288aabf3031' -and $data.runtimeSourceCommit -ceq '582f298c5819d413c86df5739b19f5cd101b9273'
    $pathBufferPublisher=$data.format -ceq 'siemens-exact-physical-path-buffer-publisher-v1' -and $data.runtimePackageSha256 -ceq '21b2d99bc4ec092e1239b4a96ceebbe265d0e6b8c3fa9a791b37d82fcf239783' -and $data.runtimeSourceCommit -ceq '3d4112ea66a8e3acbbd59c47a120a0ac6ece342f'
    if((-not $oldPublisher -and -not $casePublisher -and -not $referencePublisher -and -not $idlePublisher -and -not $idleWorkersPublisher -and -not $stageSchemaPublisher -and -not $cleanupPublisher -and -not $stdioPublisher -and -not $fourReadersPublisher -and -not $referenceMatcherPublisher -and -not $manualBudgetPublisher -and -not $successorCoveragePublisher -and -not $manualPreflightPublisher -and -not $pathBufferPublisher) -or $data.entry -cne 'SiemensMCPServer.MaintenancePublisher.dll'){throw 'Unsupported publisher manifest'}
    $names=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase);$total=0L
    if(@($data.files).Count -lt 2 -or @($data.files).Count -gt 32){throw 'Publisher inventory bound'}
    foreach($row in $data.files) {
        if(-not $row.path -or [IO.Path]::GetFileName($row.path) -cne $row.path -or $row.path -match '[\\/:]' -or $row.path -match '\.exe$|^Siemens\.Engineering' -or -not $names.Add([string]$row.path)){throw 'Invalid/duplicate publisher member'}
        $bytes=Read-PublisherFile (Join-Path $root $row.path);$total+=$bytes.Length
        if($total -gt 64MB -or $bytes.Length -ne $row.bytes -or (Get-PublisherDigest $bytes) -cne $row.sha256){throw 'Publisher payload differs'}
    }
    if(-not $names.Contains($data.entry)){throw 'Publisher entry absent'}
    $actual=@(Get-ChildItem -LiteralPath $root -Force -File|Where-Object {$_.FullName -ine $Manifest})
    if($actual.Count -ne $names.Count -or @($actual|Where-Object {-not $names.Contains($_.Name)}).Count -or @(Get-ChildItem -LiteralPath $root -Force -Directory).Count){throw 'Unlisted publisher payload'}
    $directoryPins.Check()
    $assembly=[Reflection.Assembly]::LoadFrom((Join-Path $root $data.entry))
    if($assembly.GetName().Name -cne 'SiemensMCPServer.MaintenancePublisher'){throw 'Publisher assembly identity differs'}
    $directoryPins.Check()
    $lease=[pscustomobject]@{Assembly=$assembly;Files=$held;DirectoryPins=$directoryPins;ManifestSha256=$ExpectedSha256;Manifest=$Manifest}
    $lease|Add-Member -MemberType ScriptMethod -Name Dispose -Value {for($i=$this.Files.Count-1;$i -ge 0;$i--){$this.Files[$i].Dispose()};$this.Files.Clear()}
    return $lease
}catch{for($i=$held.Count-1;$i -ge 0;$i--){$held[$i].Dispose()};throw}
