<#
.SYNOPSIS
Finds places where the name of the original project, mRemoteNG, came back.

.DESCRIPTION
Checks the names and contents of all files in Git. original-name-allowlist.txt lists the places where the name has to stay.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$options = [System.Text.RegularExpressions.RegexOptions] 'IgnoreCase, CultureInvariant, Compiled'
# The second part is for names such as ImportFromRemoteDesktopManager.
$name = [regex]::new('mremote(?!DesktopManager)|mrng|\bmRp\.', $options)
$binary = '.png', '.ico', '.gif', '.exe', '.dll', '.nupkg', '.bmp', '.jpg', '.db'

$entries = foreach ($line in Get-Content (Join-Path $PSScriptRoot 'original-name-allowlist.txt')) {
    if (!$line.Trim() -or $line.StartsWith('#')) { continue }
    $parts = $line -split ' \| ', 0
    if ($parts.Count -lt 3) { throw "Not 'path | allowed text | reason': $line" }
    [pscustomobject]@{ Path = $parts[0]; Text = [regex]::new($parts[1..($parts.Count - 2)] -join ' | ', 'CultureInvariant, Compiled'); Line = $line; Used = $false }
}

$found = [System.Collections.Generic.List[string]]::new()
function Test-Text([string] $Path, [string] $Text, [string] $Place, $Allowed) {
    foreach ($entry in $Allowed) {
        # An entry is only used if it takes something away that is not allowed otherwise.
        $rest = $entry.Text.Replace($Text, ' ')
        if ($name.Matches($rest).Count -lt $name.Matches($Text).Count) { $entry.Used = $true; $Text = $rest }
        if (!$name.IsMatch($Text)) { return }
    }
    $found.Add("$($Place): $($Text.Trim())")
}

$files = git -C $root -c core.quotepath=off ls-files
if ($LASTEXITCODE -ne 0) { throw 'git ls-files failed' }
foreach ($file in $files) {
    $allowed = @($entries | Where-Object { $file -like $_.Path })
    if ($name.IsMatch($file)) { Test-Text $file $file "$file (name of the file)" $allowed }
    if ([System.IO.Path]::GetExtension($file) -in $binary) { continue }
    $number = 0
    foreach ($line in [System.IO.File]::ReadLines((Join-Path $root $file))) {
        $number++
        if ($name.IsMatch($line)) { Test-Text $file $line "$($file):$number" $allowed }
    }
}

$found | ForEach-Object { Write-Host "::error title=Name of the original project::$($_.Substring(0, [Math]::Min(300, $_.Length)))" }
$unused = @($entries | Where-Object { !$_.Used })
$unused | ForEach-Object { Write-Host "::error title=Unused entry in the allowlist::$($_.Line)" }
Write-Host "Checked $(@($files).Count) files: $($found.Count) places with the old name are not in the list, $($unused.Count) entries of the list are unused"
if ($found.Count -gt 0 -or $unused.Count -gt 0) { exit 1 }
