# Adds the reports of coverlet together and writes how much of our code the tests run, as a table in Markdown. A line counts
# as covered if one of the test projects runs it. Only measures: no number makes it fail.
param(
  [Parameter(Mandatory)] [string] $ReportDir,
  [Parameter(Mandatory)] [string] $OutputPath
)
$ErrorActionPreference = 'Stop'

$reports = @(Get-ChildItem $ReportDir -Filter coverage.cobertura.xml -File -Recurse)
if ($reports.Count -eq 0) { throw "There is no coverage report in $ReportDir" }

# assembly|area -> file:line -> covered
$areas = @{}
foreach ($report in $reports) {
  $reader = [System.Xml.XmlReader]::Create($report.FullName, [System.Xml.XmlReaderSettings]@{ DtdProcessing = 'Ignore' })
  $package = ''; $file = ''; $area = $null; $inMethod = $false
  while ($reader.Read()) {
    if ($reader.NodeType -eq 'EndElement' -and $reader.Name -eq 'methods') { $inMethod = $false }
    if ($reader.NodeType -ne 'Element') { continue }
    switch ($reader.Name) {
      'package' { $package = $reader.GetAttribute('name') }
      'class' {
        $file = $reader.GetAttribute('filename') -replace '\\', '/'
        $name = $package
        # The program is one large project, so its folders are shown one by one.
        if ($package -eq 'HuherkoRemote' -and $file -match '(?:^|/)HuherkoRemote/([^/]+)/') { $name = "$package|$($Matches[1])" }
        elseif ($package -eq 'HuherkoRemote' -and $file -match '^([^/:]+)/') { $name = "$package|$($Matches[1])" }
        elseif ($package -eq 'HuherkoRemote') { $name = "$package|(other)" }
        if (!$areas.ContainsKey($name)) { $areas[$name] = [System.Collections.Generic.Dictionary[string, bool]]::new() }
        $area = $areas[$name]
      }
      # Each line is in the method and once more in the class.
      'methods' { $inMethod = !$reader.IsEmptyElement }
      'line' {
        if ($inMethod) { continue }
        $key = "${file}:$($reader.GetAttribute('number'))"
        $covered = [long]$reader.GetAttribute('hits') -gt 0
        $known = $false
        if (!$area.TryGetValue($key, [ref]$known)) { $area[$key] = $covered }
        elseif ($covered -and !$known) { $area[$key] = $true }
      }
    }
  }
  $reader.Dispose()
}

function Row([string] $name, $lines) {
  $all = 0; $covered = 0
  foreach ($set in $lines) { $all += $set.Count; foreach ($value in $set.Values) { if ($value) { $covered++ } } }
  $percent = if ($all) { (100 * $covered / $all).ToString('0.0', [cultureinfo]::InvariantCulture) } else { '-' }
  "| $name | $covered | $all | $percent % |"
}

$text = @('## Code coverage', '', "Lines that the tests run, from $($reports.Count) test projects. Generated files are left out.", '',
  '| Code | Covered | Lines | |', '|-|-:|-:|-:|')
$text += Row '**All**' $areas.Values
foreach ($assembly in $areas.Keys | ForEach-Object { $_.Split('|')[0] } | Sort-Object -Unique) {
  $own = @($areas.Keys | Where-Object { $_.Split('|')[0] -eq $assembly } | Sort-Object)
  $text += Row "**$assembly**" @($own | ForEach-Object { , $areas[$_] })
  foreach ($key in $own | Where-Object { $_ -like '*|*' }) { $text += Row "&nbsp;&nbsp;$($key.Split('|')[1])" @(, $areas[$key]) }
}
New-Item (Split-Path $OutputPath) -ItemType Directory -Force | Out-Null
$text | Set-Content $OutputPath -Encoding utf8
$text
