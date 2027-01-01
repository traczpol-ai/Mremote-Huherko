# Answers the questions of Huherko Remote for the master password from outside, through UI Automation. The program has no switch to leave
# them out. Needs a desktop, which the runners of GitHub have.
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes

# Waits until a window of the process has the control. The name of a control is its automation ID.
function Find-Control([int] $ProcessId, [string] $Name, [int] $Seconds = 60) {
    $ofProcess = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $ProcessId)
    $hasName = [System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $Name)
    for ($end = (Get-Date).AddSeconds($Seconds); (Get-Date) -lt $end; Start-Sleep -Milliseconds 500) {
        foreach ($window in [System.Windows.Automation.AutomationElement]::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children, $ofProcess)) {
            try { $control = $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $hasName) }
            catch [System.Windows.Automation.ElementNotAvailableException] { continue } # The window was just closed.
            if ($control) { return $control }
        }
    }
    throw "No window has the control $Name"
}

function Invoke-Button([int] $ProcessId, [string] $Name) {
    $button = Find-Control $ProcessId $Name
    Write-Output "Pressing '$($button.Current.Name)'"
    $button.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}

function Set-Text([int] $ProcessId, [string] $Name, [string] $Text) {
    (Find-Control $ProcessId $Name).GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($Text)
}

# The program asks for a new master password and offers to close the list instead.
function Wait-MasterPasswordQuestion([int] $ProcessId) {
    foreach ($name in 'command0', 'command1') { Write-Output "Offered: '$((Find-Control $ProcessId $name).Current.Name)'" }
}

function Set-MasterPassword([int] $ProcessId, [string] $Password, [switch] $HasList) {
    Invoke-Button $ProcessId 'command0'
    Set-Text $ProcessId 'txtVerify' $Password
    Set-Text $ProcessId 'txtPassword' $Password
    Invoke-Button $ProcessId 'btnOK'
    # Says where the copy of the list is, and keeps it.
    if ($HasList) { Invoke-Button $ProcessId 'command0' }
}

function Enter-MasterPassword([int] $ProcessId, [string] $Password) {
    Set-Text $ProcessId 'txtPassword' $Password
    Invoke-Button $ProcessId 'btnOK'
}
