# Verify every tracked-style .ps1 file is safe for Windows PowerShell 5.1.
# WHY (ADR #78 / suggestions P2): PS 5.1 reads UTF-8 files without BOM as ANSI,
#   which corrupts multibyte Chinese comments and can make Parser::ParseFile fail
#   or silently swallow adjacent KEY=VALUE lines. ADR #78 fixed 16 scripts by
#   adding UTF-8 BOM; this check prevents regressions when new scripts are added.
# Read-only: prints a summary and exits 1 on any violation.
$ErrorActionPreference = 'Stop'
$RepoRoot = Split-Path $PSScriptRoot -Parent
$ExcludedDirs = @('.git', 'node_modules', '_tmp', '_backups', 'obj', 'bin', 'test-results')

$files = @(Get-ChildItem -LiteralPath $RepoRoot -Recurse -File -Filter '*.ps1' | Where-Object {
  $rel = $_.FullName.Substring($RepoRoot.Length).TrimStart('\', '/')
  $parts = $rel -split '[\\/]'
  -not ($parts | Where-Object { $ExcludedDirs -contains $_ })
})

$errors = @()
foreach ($f in $files) {
  $bytes = [System.IO.File]::ReadAllBytes($f.FullName)
  $hasBom = ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF)
  $nonAscii = $false
  for ($i = 0; $i -lt $bytes.Length; $i++) {
    if ($bytes[$i] -gt 127) { $nonAscii = $true; break }
  }
  $rel = $f.FullName.Substring($RepoRoot.Length).TrimStart('\', '/')
  if ($nonAscii -and -not $hasBom) {
    $errors += "$rel : non-ASCII content without UTF-8 BOM (PS 5.1 ANSI hazard)"
  }
  $tokens = $null
  $parseErrors = $null
  $null = [System.Management.Automation.Language.Parser]::ParseFile($f.FullName, [ref]$tokens, [ref]$parseErrors)
  if ($parseErrors.Count -gt 0) {
    foreach ($pe in $parseErrors) {
      $errors += "$rel : parse error at line $($pe.Extent.StartLineNumber): $($pe.Message)"
    }
  }
}

Write-Host "PowerShell script check: $($files.Count) files, $($errors.Count) errors"
foreach ($e in $errors) { Write-Host "  ERROR: $e" }
if ($errors.Count -gt 0) { exit 1 }
Write-Host 'OK: all .ps1 files have valid syntax and PS 5.1-safe encoding'
exit 0
