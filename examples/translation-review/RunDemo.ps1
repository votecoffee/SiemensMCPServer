param(
    [string]$Cli = (Join-Path $PSScriptRoot '../SiemensMCPServer.Cli.exe'),
    [string]$OutputDirectory = (Join-Path $PSScriptRoot ('review-output-' + [Guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference = 'Stop'
$cliPath = [IO.Path]::GetFullPath($Cli)
if (!(Test-Path -LiteralPath $cliPath -PathType Leaf)) { throw 'Pass -Cli with the absolute path of SiemensMCPServer.Cli.exe.' }
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw 'Choose a new output directory. The demo never replaces an existing result.' }
[IO.Directory]::CreateDirectory($output) | Out-Null
$source = Join-Path $PSScriptRoot 'MachineStatus.xml'
$edits = Join-Path $PSScriptRoot 'edits.json'
$utf8 = [Text.UTF8Encoding]::new($false)
function Get-DemoHash([string]$Path) {
    $algorithm = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::OpenRead($Path)
    try { return [BitConverter]::ToString($algorithm.ComputeHash($stream)).Replace('-', '').ToLowerInvariant() }
    finally { $stream.Dispose(); $algorithm.Dispose() }
}
function Invoke-DemoStep([string]$Name, [string[]]$CliArguments) {
    $reply = & $cliPath @CliArguments
    if ($LASTEXITCODE -ne 0) { throw "CLI step failed: $Name" }
    $json = $reply -join "`n"
    [IO.File]::WriteAllText((Join-Path $output ($Name + '.json')), $json, $utf8)
    $result = $json | ConvertFrom-Json
    if ($result.status -cne 'ok') { throw "Unexpected result for $Name" }
    return $result
}
Write-Host '1/4 Inspect the saved XML'
$before = Invoke-DemoStep 'inspect' @('inspect-export', '--input', $source)
Write-Host "    $($before.result.name), $($before.result.translations) translations"
Write-Host '2/4 Preview the selected English translation'
$preview = Invoke-DemoStep 'preview' @('preview-translation', '--input', $source, '--expected-sha256', $before.input.sha256, '--edits', $edits)
Write-Host '    Ready -> Ready / for production; the Spanish translation stays unchanged'
Write-Host '3/4 Write a separately hashed review copy'
$copy = Join-Path $output 'MachineStatus-review.xml'
$written = Invoke-DemoStep 'write' @('write-translation-copy', '--input', $source, '--expected-sha256', $before.input.sha256,
    '--edits', $edits, '--expected-candidate-sha256', $preview.candidate.sha256, '--output', $copy)
Write-Host '4/4 Reopen the copy and verify the input and translations'
$after = Invoke-DemoStep 'verify' @('inspect-export', '--input', $copy)
if (!$written.output.readbackVerified -or $after.input.sha256 -cne $preview.candidate.sha256 -or
    (Get-DemoHash $source) -cne $before.input.sha256) { throw 'Hash/readback verification failed.' }
$english = @($after.result.rows | Where-Object { $_.entry -ceq '1' -and $_.culture -ceq 'en-US' })
$spanish = @($after.result.rows | Where-Object { $_.entry -ceq '1' -and $_.culture -ceq 'es-MX' })
$originalSpanish = @($before.result.rows | Where-Object { $_.entry -ceq '1' -and $_.culture -ceq 'es-MX' })
if ($english.Count -ne 1 -or $english[0].text -cne "Ready`nfor production" -or $spanish.Count -ne 1 -or $spanish[0].text -cne $originalSpanish[0].text) {
    throw 'Translation verification failed.'
}
Write-Host "Verified. Original preserved. Receipts and review copy: $output"
