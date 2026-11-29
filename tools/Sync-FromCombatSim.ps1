<#
.SYNOPSIS
    Copies the shared ragdoll host files from a commit of FFXIV-CombatSimulator into RagdollSystem.

.DESCRIPTION
    Reads every path listed in tools/sync-files.txt from the given Combat Simulator commit, as a checkout would
    write it (git cat-file --filters <commit>:<path>: line endings as that repository checks them out; uncommitted
    changes there are never picked up), and writes it under RagdollSystem/ here:
      - .cs files: the namespace is rewritten (CombatSimulator -> RagdollSystem: "namespace CombatSimulator",
        "using CombatSimulator" and every "CombatSimulator." qualified name, embedded resource names included) and one
        marker line is added after the licence header. Nothing else changes: bytes, line endings and BOM are kept.
      - every other file: copied byte for byte.
    Then writes SYNCED_FROM (the commit) at the repository root. Running it twice with the same commit changes nothing.
    Refuses any path under Dev/Experimental (the private module is never copied).

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools/Sync-FromCombatSim.ps1 -Commit 4a13372
#>
param(
    [Parameter(Mandatory = $true)][string]$Commit,
    [string]$CombatSimRepo = ''
)

$ErrorActionPreference = 'Stop'
# (Windows PowerShell 5.1 leaves $PSScriptRoot empty in parameter defaults.)
if (-not $CombatSimRepo) { $CombatSimRepo = Join-Path $PSScriptRoot '..\..\FFXIV-CombatSimulator' }
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$destRoot = Join-Path $repoRoot 'RagdollSystem'
$listFile = Join-Path $PSScriptRoot 'sync-files.txt'
$CombatSimRepo = (Resolve-Path $CombatSimRepo).Path

function Invoke-GitBytes([string[]]$GitArgs) {
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = 'git'
    $psi.Arguments = ($GitArgs | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' '
    $psi.WorkingDirectory = $CombatSimRepo
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $p = [System.Diagnostics.Process]::Start($psi)
    $ms = New-Object System.IO.MemoryStream
    $p.StandardOutput.BaseStream.CopyTo($ms)
    $err = $p.StandardError.ReadToEnd()
    $p.WaitForExit()
    if ($p.ExitCode -ne 0) { throw "git $($psi.Arguments) failed: $err" }
    return , $ms.ToArray()
}

$fullCommit = [System.Text.Encoding]::ASCII.GetString((Invoke-GitBytes @('rev-parse', '--verify', "$Commit^{commit}"))).Trim()
$subject = [System.Text.Encoding]::UTF8.GetString((Invoke-GitBytes @('log', '-1', '--format=%cs %s', $fullCommit))).Trim()

$paths = Get-Content $listFile | ForEach-Object { $_.Trim() } | Where-Object { $_ -and -not $_.StartsWith('#') }
$utf8 = New-Object System.Text.UTF8Encoding($false)
$marker = '// Synced from FFXIV-CombatSimulator (CombatSimulator/{0}) by tools/Sync-FromCombatSim.ps1: edit it there, not here.'
$changed = 0

foreach ($path in $paths) {
    $norm = $path.Replace('\', '/')
    if ($norm -match '(^|/)Dev/Experimental(/|$)' -or $norm.Contains('..')) { throw "Refusing to sync '$path'." }
    $bytes = Invoke-GitBytes @('cat-file', '--filters', "${fullCommit}:CombatSimulator/$norm")

    if ($norm.EndsWith('.cs')) {
        $hasBom = $bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF
        $text = $utf8.GetString($bytes, $(if ($hasBom) { 3 } else { 0 }), $bytes.Length - $(if ($hasBom) { 3 } else { 0 }))
        $nl = if ($text.Contains("`r`n")) { "`r`n" } else { "`n" }
        $text = [regex]::Replace($text, '\b(namespace|using)(\s+)CombatSimulator\b', '$1$2RagdollSystem')
        $text = [regex]::Replace($text, '\bCombatSimulator\.', 'RagdollSystem.')
        # The marker goes after the leading block of // comment lines (the MPL header), or first when there is none.
        $lines = [regex]::Split($text, '\r?\n')
        $at = 0
        while ($at -lt $lines.Length -and $lines[$at].StartsWith('//')) { $at++ }
        $markerLine = [string]::Format($marker, $norm)
        $head = if ($at -gt 0) { ($lines[0..($at - 1)] -join $nl) + $nl } else { '' }
        $text = $head + $markerLine + $nl + $text.Substring($head.Length)
        $out = $utf8.GetBytes($text)
        if ($hasBom) { $out = [byte[]](0xEF, 0xBB, 0xBF) + $out }
        $bytes = $out
    }

    $dest = Join-Path $destRoot $norm
    $dir = Split-Path $dest -Parent
    if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir | Out-Null }
    $same = (Test-Path $dest) -and ([System.Linq.Enumerable]::SequenceEqual([byte[]][System.IO.File]::ReadAllBytes($dest), [byte[]]$bytes))
    if (-not $same) {
        [System.IO.File]::WriteAllBytes($dest, $bytes)
        $changed++
        Write-Host "updated  $norm"
    }
}

$syncedFrom = Join-Path $repoRoot 'SYNCED_FROM'
$record = "FFXIV-CombatSimulator $fullCommit`r`n$subject`r`n"
$recordBytes = $utf8.GetBytes($record)
if (-not (Test-Path $syncedFrom) -or -not [System.Linq.Enumerable]::SequenceEqual([byte[]][System.IO.File]::ReadAllBytes($syncedFrom), [byte[]]$recordBytes)) {
    [System.IO.File]::WriteAllBytes($syncedFrom, $recordBytes)
    $changed++
    Write-Host 'updated  SYNCED_FROM'
}
Write-Host "Synced $($paths.Count) file(s) from $fullCommit; $changed changed."
