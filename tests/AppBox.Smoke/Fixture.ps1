# Build a per-user, file-only MSI without product registration or custom actions.
param([string]$Root, [string]$Marker)
$ErrorActionPreference = 'Stop'
function Invoke-InstallerMethod($Object, $Name, [object[]]$Arguments) {
    $Object.GetType().InvokeMember($Name, 'InvokeMethod', $null, $Object, $Arguments)
}
$installer = New-Object -ComObject WindowsInstaller.Installer
$db = Invoke-InstallerMethod $installer OpenDatabase @("$Root\Fixture.msi", 3)
function Add-InstallerTable($Name, $Columns, $Types, $Keys, [string[]]$Rows) {
    $lines = @($Columns, $Types, "$Name|$Keys") + $Rows
    $lines.Replace('|', [string][char]9) | Set-Content -Encoding Ascii -LiteralPath "$Root\$Name.idt"
    Invoke-InstallerMethod $db Import @($Root, "$Name.idt")
}
function New-InstallerId { [guid]::NewGuid().ToString('B').ToUpperInvariant() }
Copy-Item -LiteralPath "$Root\source\Fixture.exe" -Destination "$Root\Sample.exe"
$size = (Get-Item -LiteralPath "$Root\Sample.exe").Length
Add-InstallerTable Property 'Property|Value' 's72|l0' Property @(
    "ProductCode|$(New-InstallerId)",'ProductName|AppBox Sample','ProductVersion|1.0.0','Manufacturer|AppBox','ProductLanguage|1033')
Add-InstallerTable Directory 'Directory|Directory_Parent|DefaultDir' 's72|S72|l255' Directory @(
    'TARGETDIR||SourceDir','LocalAppDataFolder|TARGETDIR|.',"DEST|LocalAppDataFolder|$($Marker):.")
Add-InstallerTable Component 'Component|ComponentId|Directory_|Attributes|Condition|KeyPath' 's72|S38|s72|i2|S255|S72' Component @("Sample|$(New-InstallerId)|DEST|0||App")
Add-InstallerTable Feature 'Feature|Feature_Parent|Title|Description|Display|Level|Directory_|Attributes' 's38|S38|L64|L255|I2|i2|S72|i2' Feature @('Main||Sample||1|1||0')
Add-InstallerTable FeatureComponents 'Feature_|Component_' 's38|s72' 'Feature_|Component_' @('Main|Sample')
Add-InstallerTable File 'File|Component_|FileName|FileSize|Version|Language|Attributes|Sequence' 's72|s72|l255|i4|S72|S20|I2|i4' File @("App|Sample|Sample.exe|$size|||16384|1")
Add-InstallerTable Media 'DiskId|LastSequence|DiskPrompt|Cabinet|VolumeLabel|Source' 'i2|i4|L64|S255|S32|S72' DiskId @('1|1||#files.cab||')
Add-InstallerTable InstallExecuteSequence 'Action|Condition|Sequence' 's72|S255|I2' Action @(
    'CostInitialize||800','FileCost||900','CostFinalize||1000','InstallValidate||1400',
    'InstallInitialize||1500','InstallFiles||4000','InstallFinalize||6600')
$summary = $db.GetType().InvokeMember('SummaryInformation','GetProperty',$null,$db,@(10))
foreach ($item in @{7='Intel;1033';9=(New-InstallerId);14=200;15=10}.GetEnumerator()) {
    $summary.GetType().InvokeMember('Property','SetProperty',$null,$summary,@($item.Key,$item.Value))
}
Invoke-InstallerMethod $summary Persist @()
Invoke-InstallerMethod $db Commit @()
