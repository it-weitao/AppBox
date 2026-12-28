param([string]$Dotnet = 'dotnet', [string]$Wix = 'wix')
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$version = ([xml](Get-Content -LiteralPath "$repo\Directory.Build.props" -Raw)).Project.PropertyGroup.Version
$work = Join-Path $repo ("artifacts\build-" + [guid]::NewGuid().ToString('N'))
$publish = Join-Path $work 'bin'
$base = Join-Path $repo "artifacts\AppBox-$version-win-x64"
& $Dotnet publish "$repo\src\AppBox.Desktop" -c Release --self-contained true -r win-x64 -p:DebugType=None -p:DebugSymbols=false -o $publish
if ($LASTEXITCODE) { throw 'Publish failed' }
$msiVersion = ($version -split '-')[0]
$fragment = [Text.StringBuilder]::new()
$feature = [Text.StringBuilder]::new()
$index = 0
$number = 0
foreach ($dir in @((Get-Item -LiteralPath $publish)) + @(Get-ChildItem -LiteralPath $publish -Directory | Sort-Object Name)) {
    $index++
    $id = "Folder" + $dir.Name.Replace('-','_')
    $sha = [Security.Cryptography.SHA256]::Create()
    $component = [guid]::new([byte[]]($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes("AppBox.Windows.$id"))[0..15]))
    $sha.Dispose()
    if ($index -gt 1) { [void]$fragment.AppendLine("<Directory Id='$id' Name='$($dir.Name)'>") }
    [void]$fragment.AppendLine("<Component Id='AppFiles$index' Guid='$component'>")
    [void]$fragment.AppendLine("<RegistryValue Root='HKCU' Key='Software\AppBox\Setup' Name='$id' Type='integer' Value='1' KeyPath='yes' />")
    [void]$fragment.AppendLine("<RemoveFolder Id='Remove$index' On='uninstall' />")
    foreach ($file in Get-ChildItem -LiteralPath $dir.FullName -File | Sort-Object Name) {
        $number++
        $path = [System.Security.SecurityElement]::Escape($file.FullName)
        $fileId = if ($file.Name -eq 'AppBox.exe') { 'DesktopApp' } else { "File$number" }
        [void]$fragment.AppendLine("<File Id='$fileId' Source='$path' />")
    }
    if ($index -eq 1) {
        [void]$fragment.AppendLine("<Shortcut Id='StartShortcut' Directory='ProgramMenuFolder' Name='AppBox' Target='[#DesktopApp]' WorkingDirectory='INSTALLDIR' Icon='IconApp' />")
    }
    [void]$fragment.AppendLine('</Component>')
    if ($index -gt 1) { [void]$fragment.AppendLine('</Directory>') }
    [void]$feature.AppendLine("<ComponentRef Id='AppFiles$index' />")
}
if ($number -ne @(Get-ChildItem $publish -Recurse -File).Count) { throw 'Unexpected subdirectory layout' }
$icon = [Security.SecurityElement]::Escape("$repo\src\AppBox.Desktop\AppBox.ico")
@"
<Wix xmlns='http://wixtoolset.org/schemas/v4/wxs'>
 <Package Name='AppBox' Manufacturer='AppBox' Version='$msiVersion' Scope='perUser' UpgradeCode='E6FF15A5-90CF-4663-9458-56AF1C421EC9'>
  <MajorUpgrade AllowSameVersionUpgrades='yes' DowngradeErrorMessage='A newer AppBox is installed.' />
  <MediaTemplate EmbedCab='yes' CompressionLevel='medium' />
  <Icon Id='IconApp' SourceFile='$icon' />
  <Property Id='ARPPRODUCTICON' Value='IconApp' />
  <StandardDirectory Id='ProgramMenuFolder' />
  <StandardDirectory Id='LocalAppDataFolder'>
   <Directory Id='INSTALLDIR' Name='AppBoxDesktop'>
    $fragment
   </Directory>
  </StandardDirectory>
  <Feature Id='Main' Title='AppBox' Level='1'>$feature</Feature>
 </Package>
</Wix>
"@ | Set-Content -LiteralPath "$work\AppBox.wxs" -Encoding utf8
& $Wix build "$work\AppBox.wxs" -arch x64 -intermediateFolder "$work\obj" -pdbtype none -o "$work\AppBox.msi"
if ($LASTEXITCODE) { throw 'Installer build failed' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($publish, "$work\AppBox.zip")
foreach ($ext in 'msi','zip') {
    Copy-Item -LiteralPath "$work\AppBox.$ext" -Destination "$base.$ext" -Force
    $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath "$base.$ext").Hash.ToLowerInvariant()
    "$hash  $(Split-Path "$base.$ext" -Leaf)" | Set-Content -LiteralPath "$base.$ext.sha256" -Encoding ascii
}
Get-Item "$base.*" | Select-Object Name, Length
