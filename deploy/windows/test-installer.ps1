# Installs AgFieldHub for real, checks the installation, updates it, and removes it again (OPS-01, OPS-05).
# Needs administrator rights and a computer without AgFieldHub, for example Windows Sandbox or a CI runner:
#   powershell -ExecutionPolicy Bypass -File deploy\windows\test-installer.ps1 -Setup <setup.exe> [-Update <newer setup.exe>]
param(
    [Parameter(Mandatory)] [string] $Setup,
    [string] $Update = $Setup,
    [string] $Log = (Join-Path $env:TEMP 'agfieldhub-installer-test.log')
)
$ErrorActionPreference = 'Stop'
$program = Join-Path $env:ProgramFiles 'AgFieldHub'
$data = Join-Path $env:ProgramData 'AgFieldHub'
$executable = Join-Path $program 'AgFieldHub.Host.exe'
$settings = Join-Path $program 'agfieldhub.json'
$script:failed = 0
Set-Content $Log "AgFieldHub installer test, $(Get-Date -Format s)" -Encoding utf8

function Write-Result([string] $text) { Write-Host $text; Add-Content $Log $text -Encoding utf8 }

function Assert-That([string] $what, [scriptblock] $check) {
    $detail = ''
    try { $ok = [bool](& $check) } catch { $ok = $false; $detail = " ($_)" }
    if (-not $ok) { $script:failed++ }
    Write-Result "$(if ($ok) { 'ok    ' } else { 'FAILED' }) $what$detail"
}

$silent = '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART'

# Waits for the setup only: with -Wait, a program that it leaves running would block the test.
function Invoke-Setup([string] $path, [string[]] $arguments) {
    $process = Start-Process $path -ArgumentList ($silent + $arguments) -PassThru
    # Without reading the handle now, the exit code is not available later.
    [void]$process.Handle
    if (-not $process.WaitForExit(300000)) { throw 'the setup did not end within 5 minutes' }
    $process.ExitCode
}

# The uninstaller continues in a copy of itself, so its end shows in the registry and the program folder.
function Invoke-Uninstall([string[]] $arguments) {
    Start-Process (Join-Path $program 'unins000.exe') -ArgumentList ($silent + $arguments) -Wait
    for ($i = 0; $i -lt 60 -and (Test-Path $program); $i++) { Start-Sleep -Milliseconds 500 }
}

function Get-Page([string] $address) { (Invoke-WebRequest $address -UseBasicParsing -TimeoutSec 10).StatusCode }

# Who has access to a file or folder, as security identifiers.
function Get-Access([string] $path) {
    (Get-Acl $path).GetAccessRules($true, $true, [Security.Principal.SecurityIdentifier]) | ForEach-Object { $_.IdentityReference.Value } | Sort-Object -Unique
}

# Whether only Windows, administrators and the Windows installer service can change a file: any right to write, delete,
# or change access counts, also the generic ones.
function Test-Protected([string] $path) {
    $trusted = 'S-1-5-18', 'S-1-5-32-544', 'S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464'
    $change = 0x2 -bor 0x4 -bor 0x10 -bor 0x40 -bor 0x100 -bor 0x10000 -bor 0x40000 -bor 0x80000 -bor 0x10000000 -bor 0x40000000
    -not ((Get-Acl $path).GetAccessRules($true, $true, [Security.Principal.SecurityIdentifier]) | Where-Object {
        $_.AccessControlType -eq 'Allow' -and $_.IdentityReference.Value -notin $trusted -and ([int]$_.FileSystemRights -band $change) })
}

function Get-Rule { Get-NetFirewallRule -DisplayName 'AgFieldHub' -ErrorAction SilentlyContinue }

if (-not ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Result 'FAILED This test needs administrator rights.'
    exit 2
}
if ((Get-Service AgFieldHub -ErrorAction SilentlyContinue) -or (Test-Path $program) -or (Test-Path $data) -or (Test-Path "$data-moved") -or (Test-Path (Join-Path $env:SystemDrive 'AgFieldHub Test')) -or (Get-Rule)) {
    Write-Result 'FAILED AgFieldHub or its data is already on this computer. The test would delete it.'
    exit 2
}

Write-Result '== Folders that a user could have prepared'
$elsewhere = Join-Path $env:TEMP 'agfieldhub-elsewhere'
New-Item -ItemType Directory -Force $elsewhere | Out-Null
New-Item -ItemType Junction $data -Target $elsewhere | Out-Null
Assert-That 'a link to another folder is refused' { (Invoke-Setup $Setup @()) -ne 0 -and -not (Test-Path $program) -and -not (Get-ChildItem $elsewhere -Force) }
[IO.Directory]::Delete($data)
Remove-Item $elsewhere -Recurse -Force
New-Item -ItemType Directory $data | Out-Null
Set-Content (Join-Path $data 'agfieldhub.db') 'a database of somebody else'
Assert-That 'data in a folder that others can change is refused' { (Invoke-Setup $Setup @()) -ne 0 -and -not (Test-Path $program) }
Remove-Item (Join-Path $data 'agfieldhub.db')
# Empty, but the guests have access. The checks below find it if they keep that.
icacls $data /grant '*S-1-5-32-546:(OI)(CI)F' | Out-Null

Write-Result '== New installation'
Assert-That 'setup succeeds' { (Invoke-Setup $Setup @()) -eq 0 }
Assert-That 'a silent setup does not open the browser' {
    Start-Sleep -Seconds 3
    -not (Get-CimInstance Win32_Process | Where-Object { $_.CommandLine -match 'http://localhost:5080' })
}
$service = (New-Object Security.Principal.NTAccount 'NT SERVICE\AgFieldHub').Translate([Security.Principal.SecurityIdentifier]).Value
$allowed = @('S-1-5-18', 'S-1-5-32-544', $service) | Sort-Object
Assert-That 'the service runs' { (Get-Service AgFieldHub).Status -eq 'Running' }
Assert-That 'the service starts with Windows' { (Get-CimInstance Win32_Service -Filter "Name='AgFieldHub'").StartMode -eq 'Auto' }
Assert-That 'the service has its own account' { (Get-CimInstance Win32_Service -Filter "Name='AgFieldHub'").StartName -eq 'NT SERVICE\AgFieldHub' }
Assert-That 'AgFieldHub answers on this computer' { (Get-Page 'http://localhost:5080/') -eq 200 }
Assert-That 'AgFieldHub answers at the name of the computer' { (Get-Page "http://${env:COMPUTERNAME}:5080/") -eq 200 }
Assert-That 'the set-up code is there' { (Get-Content (Join-Path $data 'setup-code.txt')) -match '^\w{4}(-\w{4}){3}$' }
Assert-That 'the log shows the kind of installation' { Select-String -Path (Join-Path $data 'logs\*.log') -Pattern 'Installation: Windows installer' -Quiet }
Assert-That 'the data folder belongs to the administrators' { (Get-Acl $data).GetOwner([Security.Principal.SecurityIdentifier]).Value -eq 'S-1-5-32-544' }
foreach ($path in $data, (Join-Path $data 'agfieldhub.db'), (Join-Path $data 'keys'), $settings) {
    Assert-That "only administrators and the service can open $path" { -not (Compare-Object @(Get-Access $path) $allowed) }
}
Assert-That 'users cannot change the program' { Test-Protected $executable }
Assert-That 'the firewall is open for private and domain networks only' { "$((Get-Rule).Profile)" -eq 'Domain, Private' }
Assert-That 'the firewall is open for the port only' { ((Get-Rule) | Get-NetFirewallPortFilter).LocalPort -eq '5080' }
Assert-That 'a backup by command works' { & $executable backup | Out-Null; $LASTEXITCODE -eq 0 }
Assert-That 'the service can restart after the backup' { Restart-Service AgFieldHub; & $executable status --wait 60 | Out-Null; $LASTEXITCODE -eq 0 }

Write-Result '== Update'
$code = Get-Content (Join-Path $data 'setup-code.txt')
$json = Get-Content $settings -Raw | ConvertFrom-Json
$json | Add-Member 'OperatorSetting' 'kept'
$json | ConvertTo-Json | Set-Content $settings -Encoding utf8
Set-Content (Join-Path $program 'left-over.dll') 'from an older version'
Assert-That 'setup succeeds' { (Invoke-Setup $Update @()) -eq 0 }
Assert-That 'AgFieldHub answers' { (Get-Page 'http://localhost:5080/') -eq 200 }
Assert-That 'the data is kept' { (Get-Content (Join-Path $data 'setup-code.txt')) -eq $code }
Assert-That 'the operator''s own settings are kept' { (Get-Content $settings -Raw | ConvertFrom-Json).OperatorSetting -eq 'kept' }
Assert-That 'files of the older version are gone' { -not (Test-Path (Join-Path $program 'left-over.dll')) }
Assert-That 'there is one firewall rule' { @(Get-Rule).Count -eq 1 }
if ($Update -ne $Setup) {
    $updated = & $executable --version
    Assert-That 'the older version is refused' { (Invoke-Setup $Setup @()) -ne 0 }
    Assert-That 'the newer version still runs' { (& $executable --version) -eq $updated -and (Get-Page 'http://localhost:5080/') -eq 200 }
}

else { Write-Result 'SKIPPED the update from an older version: no newer installer was given' }
Assert-That 'other folders are refused' { (Invoke-Setup $Update @("/DIR=`"$program 2`"")) -ne 0 -and (Invoke-Setup $Update @("/DataFolder=$data-2")) -ne 0 -and -not (Test-Path "$program 2") }
& $executable configure --address 'https://*:5080' | Out-Null
Assert-That 'an address of the operator is kept' { [void](Invoke-Setup $Update @()); (Get-Content $settings -Raw | ConvertFrom-Json).Urls -eq 'https://*:5080' }
Assert-That 'a given port is set' { (Invoke-Setup $Update @('/Port=5098')) -eq 0 -and (Get-Page 'http://localhost:5098/') -eq 200 -and ((Get-Rule) | Get-NetFirewallPortFilter).LocalPort -eq '5098' }

Write-Result '== After an interrupted first installation'
Stop-Service AgFieldHub
Remove-Item $settings
sc.exe delete AgFieldHub | Out-Null
Assert-That 'setup completes it' { (Invoke-Setup $Update @('/Port=5080')) -eq 0 -and (Get-Page 'http://localhost:5080/') -eq 200 }
Assert-That 'the data is still used' { (Get-Content (Join-Path $data 'setup-code.txt')) -eq $code -and (Get-Content $settings -Raw | ConvertFrom-Json).AgFieldHub.DataFolder -eq $data }

Write-Result '== An installation that does not start'
$working = Get-Content $settings -Raw
Set-Content $settings '{ "Urls": '
Assert-That 'setup reports it' { (Invoke-Setup $Update @()) -ne 0 }
Set-Content $settings $working
Assert-That 'setup repairs it afterwards' { (Invoke-Setup $Update @()) -eq 0 }

Write-Result '== Uninstalling, data kept'
Invoke-Uninstall @()
Assert-That 'the service is gone' { -not (Get-Service AgFieldHub -ErrorAction SilentlyContinue) }
Assert-That 'the program is gone' { -not (Test-Path $program) }
Assert-That 'the firewall rule is gone' { -not (Get-Rule) }
Assert-That 'the data is kept' { Test-Path (Join-Path $data 'agfieldhub.db') }

Write-Result '== Installing again, for this computer only, with another port and program folder'
$program = Join-Path $env:SystemDrive 'AgFieldHub Test'
$executable = Join-Path $program 'AgFieldHub.Host.exe'
Assert-That 'setup succeeds' { (Invoke-Setup $Update @('/Access=local', '/Port=5099', "/DIR=`"$program`"")) -eq 0 }
Assert-That 'users cannot change the program' { (Test-Path $executable) -and (Test-Protected $executable) -and (Test-Protected $program) }
Assert-That 'AgFieldHub answers at the port' { (Get-Page 'http://localhost:5099/') -eq 200 }
Assert-That 'it uses the kept data' { (Get-Content (Join-Path $data 'setup-code.txt')) -eq $code }
Assert-That 'it listens on this computer only' {
    -not (Get-NetTCPConnection -State Listen -LocalPort 5099 | Where-Object LocalAddress -notin '127.0.0.1', '::1')
}
Assert-That 'the firewall stays closed' { -not (Get-Rule) }

Write-Result '== Uninstalling, data deleted'
# The operator has moved the data. The uninstaller must find it.
Stop-Service AgFieldHub
$moved = Join-Path $env:ProgramData 'AgFieldHub-moved'
Move-Item $data $moved
$data = $moved
& $executable configure --data-folder $data | Out-Null
Set-Content (Join-Path $data 'not-ours.txt') 'a file of the user'
Invoke-Uninstall @('/DeleteData=1')
Assert-That 'only the user''s own file is left' { (Get-ChildItem $data -Force).Name -eq 'not-ours.txt' }
Remove-Item $data -Recurse -Force
Assert-That 'the program is gone' { -not (Test-Path $program) }
$program = Join-Path $env:ProgramFiles 'AgFieldHub'
$data = Join-Path $env:ProgramData 'AgFieldHub'

Write-Result '== Setup refuses'
$occupied = Join-Path $env:TEMP 'agfieldhub-occupied'
New-Item -ItemType Directory -Force $occupied | Out-Null
Set-Content (Join-Path $occupied 'other.txt') 'other'
Assert-That 'a data folder with other files' { (Invoke-Setup $Setup @("/DataFolder=$occupied")) -ne 0 -and -not (Test-Path $program) }
Remove-Item $occupied -Recurse -Force
$listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Any, 5080)
$listener.Start()
Assert-That 'a port in use' { (Invoke-Setup $Setup @()) -ne 0 -and -not (Test-Path $program) }
$listener.Stop()

Write-Result $(if ($script:failed) { "$script:failed CHECKS FAILED" } else { 'ALL CHECKS PASSED' })
exit [Math]::Min($script:failed, 1)
