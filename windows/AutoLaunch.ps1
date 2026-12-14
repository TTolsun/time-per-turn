# Weekly launch times are local wall times. Task Scheduler uses bit 0 for Sunday.
$script:LaunchUser = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$script:LaunchName = "Time per Turn - $script:LaunchUser"
$script:LaunchSource = 'Time per Turn/WeeklyLaunch'
$script:LaunchEventName = "Local\TimePerTurn-$script:LaunchUser"
$script:LaunchHost = Join-Path ([Environment]::SystemDirectory) 'conhost.exe'

function New-LaunchPreference([bool]$enabled = $false, [int]$days = 2, [int]$minute = 905) {
    [pscustomobject]@{ Enabled = $enabled; Days = $days; Minute = $minute }
}

function Test-LaunchWindow([int]$days, [int]$minute, [datetime]$now) {
    # StartWhenAvailable can deliver stale launches, including after midnight.
    $due = $now.Date.AddMinutes($minute)
    if ($due -gt $now) { $due = $due.AddDays(-1) }
    ($days -band (1 -shl [int]$due.DayOfWeek)) -ne 0 -and ($now - $due).TotalMinutes -le 15
}

function Get-LaunchArguments($pref) {
    $exe = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe'
    $entry = Join-Path $PSScriptRoot 'time-per-turn.ps1'
    '--headless "{0}" -NoProfile -NonInteractive -STA -ExecutionPolicy RemoteSigned -File "{1}" -ScheduledDays {2} -ScheduledMinute {3}' -f $exe, $entry, $pref.Days, $pref.Minute
}

function Get-LaunchTask($root) {
    try { $task = $root.GetTask($script:LaunchName) }
    catch [IO.FileNotFoundException] { return $null }
    if ($task.Definition.RegistrationInfo.Source -cne $script:LaunchSource) {
        throw 'The task name is already used by another program.'
    }
    $task
}

function Get-LaunchState($fallback) {
    $ErrorActionPreference = 'Stop'
    $service = New-Object -ComObject Schedule.Service
    $service.Connect()
    $task = Get-LaunchTask ($service.GetFolder('\'))
    $state = [pscustomobject]@{ Preference = $fallback; Repair = $false; Next = $null; Task = $task; Xml = [string]$task.Xml }
    if (-not $task) {
        $state.Repair = $fallback.Enabled
        return $state
    }

    $def = $task.Definition
    $state.Repair = $true
    $state.Preference = New-LaunchPreference $true $fallback.Days $fallback.Minute
    if ($def.Triggers.Count -ne 1 -or $def.Actions.Count -ne 1) { return $state }
    $weekly = $def.Triggers.Item(1)
    $action = $def.Actions.Item(1)
    if ($weekly.Type -ne 3 -or $weekly.DaysOfWeek -lt 1 -or $weekly.DaysOfWeek -gt 127 -or
        $weekly.StartBoundary -notmatch 'T([01]\d|2[0-3]):([0-5]\d):00$') { return $state }
    $pref = New-LaunchPreference $true $weekly.DaysOfWeek (60 * [int]$Matches[1] + [int]$Matches[2])
    $state.Preference = $pref
    if (-not $task.Enabled -or -not $weekly.Enabled -or $weekly.WeeksInterval -ne 1 -or
        $weekly.EndBoundary -or $weekly.Repetition.Interval -or $action.Type -ne 0 -or
        $action.Path -ne $script:LaunchHost -or $action.Arguments -cne (Get-LaunchArguments $pref) -or
        $action.WorkingDirectory -or $def.Principal.LogonType -ne 3 -or $def.Principal.RunLevel -ne 0 -or
        -not $def.Settings.StartWhenAvailable -or $def.Settings.DisallowStartIfOnBatteries -or
        $def.Settings.StopIfGoingOnBatteries -or -not $def.Settings.AllowDemandStart) { return $state }
    $state.Next = $task.NextRunTime
    $state.Repair = $state.Next -lt (Get-Date)
    $state
}

function Set-LaunchTask($pref) {
    $ErrorActionPreference = 'Stop'
    $service = New-Object -ComObject Schedule.Service
    $service.Connect()
    $root = $service.GetFolder('\')
    $existing = Get-LaunchTask $root
    if (-not $pref.Enabled) {
        if ($existing) { $root.DeleteTask($script:LaunchName, 0) }
        return
    }
    if ($pref.Days -lt 1 -or $pref.Days -gt 127 -or $pref.Minute -lt 0 -or $pref.Minute -gt 1439) {
        throw 'Select at least one day and a valid time.'
    }
    $def = $service.NewTask(0)
    $def.RegistrationInfo.Source = $script:LaunchSource
    $def.RegistrationInfo.Description = 'Open Time per Turn for the signed-in user. Change the schedule in Settings.'
    $def.Principal.UserId = $script:LaunchUser
    $def.Principal.LogonType = 3 # TASK_LOGON_INTERACTIVE_TOKEN
    $def.Principal.RunLevel = 0
    $def.Settings.StartWhenAvailable = $true
    $def.Settings.DisallowStartIfOnBatteries = $false
    $def.Settings.StopIfGoingOnBatteries = $false
    $def.Settings.ExecutionTimeLimit = 'PT0S'
    # Save verification must reach the timer even if Windows launched it.
    $def.Settings.MultipleInstances = 0
    $weekly = $def.Triggers.Create(3) # TASK_TRIGGER_WEEKLY
    $weekly.DaysOfWeek = $pref.Days
    $weekly.WeeksInterval = 1
    $weekly.StartBoundary = [datetime]::Today.AddMinutes($pref.Minute).ToString("yyyy-MM-dd'T'HH:mm:ss", [cultureinfo]::InvariantCulture)
    $action = $def.Actions.Create(0)
    $action.Path = $script:LaunchHost
    $action.Arguments = Get-LaunchArguments $pref
    $mode = if ($existing) { 4 } else { 2 } # Update only our own task, or create exclusively.
    $root.RegisterTaskDefinition($script:LaunchName, $def, $mode, $script:LaunchUser, $null, 3, $null)
}

function Restore-LaunchTask([string]$previousXml, [string]$writtenXml) {
    $service = New-Object -ComObject Schedule.Service
    $service.Connect()
    $root = $service.GetFolder('\')
    $task = Get-LaunchTask $root
    if ([string]$task.Xml -ceq $previousXml) { return }
    if ([string]$task.Xml -cne $writtenXml) { throw 'The task changed during verification.' }
    if ($previousXml) {
        # Restore the original path, triggers and enabled state without firing registration triggers.
        $mode = if ($task) { 4 } else { 2 }
        [void]$root.RegisterTask($script:LaunchName, $previousXml, ($mode -bor 32), $script:LaunchUser, $null, 3, $null)
    } else {
        $root.DeleteTask($script:LaunchName, 0)
    }
}

function Invoke-LaunchSave($draft, $signal, [string]$expectedXml) {
    $ErrorActionPreference = 'Stop'
    $before = Get-LaunchState $draft
    if ($before.Xml -cne $expectedXml) { throw 'The schedule changed. Reopen Settings and try again.' }
    $written = Set-LaunchTask $draft
    try {
        $writtenXml = [string]$written.Xml
        $saved = Get-LaunchState $draft
        if (-not $draft.Enabled) {
            if ($saved.Task) { throw 'Windows did not remove the schedule.' }
        } else {
            if (-not $saved.Task -or $saved.Repair -or $saved.Xml -cne $writtenXml -or
                $saved.Preference.Days -ne $draft.Days -or $saved.Preference.Minute -ne $draft.Minute) {
                throw 'The Windows task does not match the selected schedule.'
            }
            [void]$signal.Reset()
            [void]$saved.Task.Run($null)
            if (-not $signal.WaitOne(12000)) { throw 'No response within 12 seconds. Check the timer folder and Task Scheduler permissions.' }
        }
        # Keep COM objects on this runspace's thread.
        [pscustomobject]@{ Preference = $draft; Next = $saved.Next; Xml = $saved.Xml; Repair = $false }
    } catch {
        $reason = $_.Exception.Message
        try { Restore-LaunchTask $before.Xml $writtenXml }
        catch { throw "$reason`n`nRecovery failed. Check Windows Task Scheduler.`n$($_.Exception.Message)" }
        if ($before.Xml) { throw "$reason`n`nThe previous schedule was restored." }
        throw "$reason`n`nNo new schedule was kept."
    }
}
