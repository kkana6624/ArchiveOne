param(
    [string]$ArtifactDirectory = '',
    [switch]$KeepOpen
)

# Requires a Debug build, WinApp CLI 0.7+, and an unlocked local Windows desktop.
# --ui-test replaces only drive/network dependencies and requires an isolated settings path.
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (-not $ArtifactDirectory) { $ArtifactDirectory = Join-Path $repo ('artifacts/ui-smoke/' + [guid]::NewGuid().ToString('N')) }
$ArtifactDirectory = [IO.Path]::GetFullPath($ArtifactDirectory)
if (Test-Path -LiteralPath $ArtifactDirectory) { throw 'Choose a new artifact directory; existing evidence is preserved.' }
New-Item -ItemType Directory -Path $ArtifactDirectory -Force | Out-Null
$winapp = (Get-Command winapp -ErrorAction SilentlyContinue).Source
if (-not $winapp) { $winapp = Join-Path $env:LOCALAPPDATA 'Microsoft/WindowsApps/winapp.exe' }
$previousWorkflow = $env:WINAPP_UI_WORKFLOW_ID
$env:WINAPP_UI_WORKFLOW_ID = [guid]::NewGuid().ToString('N')
$results = [Collections.Generic.List[object]]::new()
$screenshots = [Collections.Generic.List[string]]::new()
$script:AppPid = 0
$script:hwnd = ''
$script:configured = $false
$testProfilePath = Join-Path $ArtifactDirectory 'profile.json'
$output = Join-Path $ArtifactDirectory 'rips'
$editedTitle = 'Edited in the WinUI app'

function Invoke-WinAppChecked {
    param([string[]]$Arguments)
    $global:LASTEXITCODE = $null
    $response = @(& $winapp @Arguments)
    if ($null -eq $global:LASTEXITCODE -or $global:LASTEXITCODE -ne 0) {
        throw "winapp $($Arguments -join ' ') failed: $($response -join [Environment]::NewLine)"
    }
    $response
}
function Invoke-Ui {
    param([string[]]$Arguments)
    Invoke-WinAppChecked -Arguments (@('ui') + $Arguments + @('-a', "$script:AppPid"))
}
function Test-UI {
    param([string]$Name, [scriptblock]$Script)
    try { & $Script | Out-Null; $results.Add(@{ name = $Name; status = 'PASS' }) }
    catch { $results.Add(@{ name = $Name; status = 'FAIL'; detail = "$_" }) }
}
function Assert-Enabled {
    param([string]$Selector, [bool]$Expected)
    $response = Invoke-Ui -Arguments @('get-property', $Selector, '--property', 'IsEnabled', '--json') | ConvertFrom-Json
    if ([bool]::Parse($response.properties.IsEnabled) -ne $Expected) { throw "Unexpected enabled state: $Selector" }
}
function Save-Screenshot {
    param([string]$Name)
    $path = Join-Path $ArtifactDirectory $Name
    Invoke-WinAppChecked -Arguments @('ui', 'screenshot', '-w', $script:hwnd, '--output', $path) | Out-Null
    if (-not (Test-Path -LiteralPath $path) -or (Get-Item -LiteralPath $path).Length -eq 0) { throw "Missing screenshot: $path" }
    $screenshots.Add($path)
}
function Set-Theme {
    param([string]$Item)
    Invoke-Ui -Arguments @('invoke', 'ThemeSelector', '--action', 'expand') | Out-Null
    $label = @{ ThemeDark = 'ダーク'; ThemeLight = 'ライト'; ThemeSystem = 'システム設定に従う' }[$Item]
    Invoke-Ui -Arguments @('invoke', $label, '--type', 'ListItem', '--action', 'select') | Out-Null
    Invoke-Ui -Arguments @('invoke', 'ThemeSelector', '--action', 'collapse') | Out-Null
    Invoke-Ui -Arguments @('wait-for', 'ThemeSelector', '--value', $label, '-t', '3000') | Out-Null
}
function Resize-TestWindow {
    param([double]$Width, [double]$Height)
    Add-Type -AssemblyName UIAutomationClient
    $element = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr][long]$script:hwnd)
    $transform = $element.GetCurrentPattern([System.Windows.Automation.TransformPattern]::Pattern)
    $transform.Resize($Width, $Height)
}

Push-Location $repo
try {
    $launch = Invoke-WinAppChecked -Arguments @('run', 'ArchiveOne.Presentation/ArchiveOne.Presentation.csproj',
        '--no-build', '--arch', 'x64', '-p', 'Platform=x64', '--devtools', 'off', '--detach', '--json',
        '--', '--ui-test', '--settings-path', $testProfilePath) | ConvertFrom-Json
    if ($launch.Error -or -not $launch.ProcessId) { throw 'No local app PID in launch result.' }
    $script:AppPid = [int]$launch.ProcessId
    Invoke-Ui -Arguments @('wait-for', 'NavRip', '-t', '5000') | Out-Null
    $windows = @(Invoke-Ui -Arguments @('list-windows', '--json') | ConvertFrom-Json)
    $main = $windows | Where-Object { $_.hwnd -and $_.title -eq 'ArchiveOne' } | Select-Object -First 1
    if (-not $main) { throw 'No ArchiveOne window in the captured process.' }
    $script:hwnd = [string]$main.hwnd

    Test-UI 'Initial empty state' {
        Invoke-Ui -Arguments @('wait-for', 'StartRip', '-t', '3000')
        Assert-Enabled 'StartRip' $false
        Save-Screenshot '01-empty.png'
    }
    Test-UI 'Settings, isolated output, dark theme' {
        Invoke-Ui -Arguments @('invoke', 'NavSettings')
        Invoke-Ui -Arguments @('wait-for', 'OutputDirectory', '-t', '3000')
        Invoke-Ui -Arguments @('set-value', 'OutputDirectory', $output)
        Invoke-Ui -Arguments @('invoke', 'EnableFLAC', '--action', 'toggle-off')
        Invoke-Ui -Arguments @('invoke', 'EnableMP3', '--action', 'toggle-off')
        Set-Theme 'ThemeDark'
        Save-Screenshot '02-settings-dark.png'
        Set-Theme 'ThemeLight'
        Invoke-Ui -Arguments @('invoke', 'SaveSettings')
        Invoke-Ui -Arguments @('wait-for', 'SettingsStatus', '--value', '設定を保存しました。', '--contains', '-t', '3000')
        $saved = Get-Content -LiteralPath $testProfilePath -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($saved.OutputDirectory -ne $output -or $saved.ThemeIndex -ne 1) { throw 'Preferences did not persist.' }
        $script:configured = $true
        Save-Screenshot '03-settings-light.png'
    }
    Test-UI 'Load simulated disc' {
        Invoke-Ui -Arguments @('invoke', 'NavRip')
        Invoke-Ui -Arguments @('invoke', 'DetectDrives')
        Invoke-Ui -Arguments @('wait-for', 'LoadDisc', '--property', 'IsEnabled', '--value', 'True', '-t', '3000')
        Invoke-Ui -Arguments @('invoke', 'LoadDisc')
        Invoke-Ui -Arguments @('wait-for', 'SelectTrack2', '-t', '3000')
        Invoke-Ui -Arguments @('wait-for', 'StartRip', '--property', 'IsEnabled', '--value', 'True', '-t', '3000')
        Save-Screenshot '04-loaded-disc.png'
    }
    Test-UI 'Edit shared metadata and prevent unapplied ripping' {
        Invoke-Ui -Arguments @('invoke', 'NavMetadata')
        Invoke-Ui -Arguments @('wait-for', 'EditTitle1', '-t', '3000')
        Invoke-Ui -Arguments @('set-value', 'EditTitle1', $editedTitle)
        Assert-Enabled 'ApplyMetadata' $true
        Save-Screenshot '05-metadata.png'
        Invoke-Ui -Arguments @('invoke', 'NavRip')
        Assert-Enabled 'StartRip' $false
        Save-Screenshot '06-pending-edits.png'
        Invoke-Ui -Arguments @('invoke', 'NavMetadata')
        Invoke-Ui -Arguments @('invoke', 'ApplyMetadata')
        Assert-Enabled 'ApplyMetadata' $false
        Invoke-Ui -Arguments @('invoke', 'NavRip')
        Assert-Enabled 'StartRip' $true
    }
    Test-UI 'Encode, tag, commit and read back UI-edited output' {
        if (-not $script:configured) { throw 'Refusing to rip without the verified isolated output directory.' }
        Invoke-Ui -Arguments @('invoke', 'StartRip')
        Invoke-Ui -Arguments @('wait-for', 'RipStatus', '--value', '取り込みが完了', '--contains', '-t', '10000')
        & dotnet run --project tools/UiSmokeVerifier/UiSmokeVerifier.csproj --no-build -- $output $editedTitle
        if ($LASTEXITCODE -ne 0) { throw 'GUI output tag/UUID verification failed.' }
        Save-Screenshot '07-completed.png'
    }
    Test-UI 'Discard confirmation keeps or restores edits' {
        Invoke-Ui -Arguments @('invoke', 'NavMetadata')
        Invoke-Ui -Arguments @('set-value', 'EditTitle1', 'Pending edit')
        Invoke-Ui -Arguments @('invoke', 'DiscardMetadata')
        Invoke-Ui -Arguments @('wait-for', '編集を続ける', '--type', 'Button', '-t', '3000')
        Save-Screenshot '08-discard-dialog.png'
        Invoke-Ui -Arguments @('invoke', '編集を続ける', '--type', 'Button')
        Invoke-Ui -Arguments @('wait-for', '編集を続ける', '--type', 'Button', '--gone', '-t', '3000')
        Invoke-Ui -Arguments @('wait-for', 'EditTitle1', '--value', 'Pending edit', '-t', '3000')
        Invoke-Ui -Arguments @('invoke', 'DiscardMetadata')
        Invoke-Ui -Arguments @('invoke', '編集を破棄する', '--type', 'Button')
        Invoke-Ui -Arguments @('wait-for', '編集を続ける', '--type', 'Button', '--gone', '-t', '3000')
        Invoke-Ui -Arguments @('wait-for', 'EditTitle1', '--value', $editedTitle, '-t', '3000')
    }
    Test-UI 'Responsive narrow window and keyboard focus' {
        Invoke-Ui -Arguments @('invoke', 'NavRip')
        $scale = $main.width / 1240.0
        Resize-TestWindow (620 * $scale) (820 * $scale)
        Invoke-Ui -Arguments @('focus', 'StartRip')
        Invoke-Ui -Arguments @('send-keys', 'tab', '--via', 'send-input')
        Invoke-Ui -Arguments @('get-focused', '--json')
        Save-Screenshot '09-narrow.png'
        Resize-TestWindow (1240 * $scale) (820 * $scale)
    }
    Test-UI 'Interactive app controls have AutomationIds' {
        Invoke-Ui -Arguments @('invoke', 'NavSettings')
        $tree = Invoke-Ui -Arguments @('inspect', '--interactive', '--json') | ConvertFrom-Json
        $tree | ConvertTo-Json -Depth 30 | Set-Content -LiteralPath (Join-Path $ArtifactDirectory 'accessibility-tree.json') -Encoding UTF8
        function Get-Elements($nodes) { foreach ($node in $nodes) { if ($null -ne $node) { $node; Get-Elements $node.children } } }
        $controls = @(Get-Elements @($tree.windows | ForEach-Object { $_.elements }) | Where-Object {
            $_.type -match '^(Button|ComboBox|CheckBox|Edit|ListItem)$'
        })
        if (-not $controls.Count) { throw 'No controls were inspected.' }
        $missing = @($controls | Where-Object { -not $_.automationId -and $_.type -ne 'MenuItem' })
        if ($missing.Count) { throw "Controls missing AutomationId: $($missing.name -join ', ')" }
    }
} catch {
    $results.Add(@{ name = 'UI setup'; status = 'FAIL'; detail = "$_" })
} finally {
    if ($script:AppPid -gt 0 -and -not $KeepOpen) {
        try { Invoke-Ui -Arguments @('invoke', 'Close') | Out-Null }
        catch { $results.Add(@{ name = 'Close test app'; status = 'FAIL'; detail = "$_" }) }
    }
    try { Invoke-WinAppChecked -Arguments @('ui', 'yield') | Out-Null }
    catch { $results.Add(@{ name = 'Release UI workflow'; status = 'FAIL'; detail = "$_" }) }
    $env:WINAPP_UI_WORKFLOW_ID = $previousWorkflow
    Pop-Location
}
$failed = @($results | Where-Object { $_.status -eq 'FAIL' }).Count
$report = [ordered]@{ target = 'local'; appPid = $script:AppPid; passed = $results.Count - $failed; failed = $failed;
    results = @($results.ToArray()); screenshots = @($screenshots.ToArray()); profile = $testProfilePath; output = $output }
$resultPath = Join-Path $ArtifactDirectory 'results.json'
$report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $resultPath -Encoding UTF8
Write-Output "Passed: $($report.passed), failed: $failed. Results: $resultPath"
if ($failed) { exit 1 }
