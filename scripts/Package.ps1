#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$LoaderZip,
    [Parameter(Mandatory)][string]$OutputDir,
    [string]$GameDir=$env:SILKSONG_DIR
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/..").Path
$pack=(Resolve-Path -LiteralPath $LoaderZip).Path
if((Get-FileHash $pack).Hash -ne 'A343275C6953FF12233E059D6D406FBDB9FAF795FA695F12D5E7AD5C70FB6DA7'){throw 'Expected BepInExPack Silksong 1.0.3'}
if(!$GameDir){throw 'Set GameDir or SILKSONG_DIR'}
$game=(Resolve-Path -LiteralPath $GameDir).Path
$out=[IO.Path]::GetFullPath($OutputDir,$PWD.Path)
if((Test-Path $out) -and (Get-ChildItem -LiteralPath $out -Force)){throw 'Select a new or empty output folder'}
dotnet build "$root/src/SilkPoint.csproj" -c Release "-p:GameDir=$game" -v quiet
if($LASTEXITCODE){throw 'Build failed'}
foreach($suite in 'Balance','Forge','Arsenal','Overdrive'){
    pwsh -NoProfile -File "$root/qa/$suite.Tests.ps1"
    if($LASTEXITCODE){throw "$suite tests failed"}
}
$version=([xml](Get-Content "$root/src/SilkPoint.csproj" -Raw)).Project.PropertyGroup.Version
if($version -notmatch '^\d+\.\d+\.\d+$'){throw 'Expected a three-part version'}
if(!(Select-String -LiteralPath "$root/src/Plugin.cs" -SimpleMatch ('[BepInPlugin(Id, "SilkPoint", "' + $version + '")]') -Quiet)){
    throw 'Inconsistent plugin version'
}
foreach($file in 'README.md','RELEASE_NOTES.md','docs/install/Full.txt','docs/install/Mod.txt','docs/install/Common.txt','docs/枪械手册.md'){
    if(!(Select-String -LiteralPath "$root/$file" -SimpleMatch $version -Quiet)){throw "Check version in $file"}
}
$dll="$root/src/bin/Release/netstandard2.1/SilkPoint.dll"
if([Reflection.AssemblyName]::GetAssemblyName($dll).Version -ne [version]"$version.0"){throw 'Unexpected plugin version'}
$stage=Join-Path ([IO.Path]::GetTempPath()) ('SilkPoint-'+[guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $stage
$z=[IO.Compression.ZipFile]::OpenRead($pack)
function Copy-PackEntry($key,$dest){
    $e=$z.GetEntry($key)
    if(!$e){throw "Missing $key"}
    $null=[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))
    [IO.Compression.ZipFileExtensions]::ExtractToFile($e,$dest,$false)
}
try{
    $sums=foreach($flavor in 'Mod','Full'){
        $base="$stage/$flavor"
        $plugin="$base/BepInEx/plugins/SilkPoint"
        $null=[IO.Directory]::CreateDirectory($plugin)
        Copy-Item $dll,"$root/docs/枪械手册.md","$root/CREDITS.md" -Destination $plugin
        $guide="$root/docs/install"
        $text=(Get-Content "$guide/$flavor.txt" -Raw).TrimEnd()+[Environment]::NewLine*2+(Get-Content "$guide/Common.txt" -Raw)
        [IO.File]::WriteAllText("$base/安装说明.txt",($text -replace '\r?\n',[Environment]::NewLine),[Text.UTF8Encoding]::new($true))
        if($flavor -eq 'Full'){
            $runtime=@('winhttp.dll','doorstop_config.ini','.doorstop_version','steam_appid.txt','BepInEx/config/BepInEx.cfg')
            $runtime+=@('0Harmony','0Harmony20','BepInEx','BepInEx.Harmony','BepInEx.Preloader','HarmonyXInterop','Mono.Cecil','Mono.Cecil.Mdb','Mono.Cecil.Pdb','Mono.Cecil.Rocks','MonoMod.RuntimeDetour','MonoMod.Utils')|ForEach-Object {"BepInEx/core/$_.dll"}
            foreach($file in $runtime){Copy-PackEntry "BepInExPack/$file" "$base/$file"}
            if([Reflection.AssemblyName]::GetAssemblyName("$base/BepInEx/core/BepInEx.dll").Version -ne [version]'5.4.23.4'){throw 'Unexpected BepInEx version'}
            Copy-Item "$root/NOTICE" "$plugin/ThirdParty" -Recurse
            foreach($meta in 'manifest.json','README.md'){Copy-PackEntry $meta "$plugin/ThirdParty/BepInExPack/$meta"}
        }
        $name="SilkPoint-v$version-$flavor.zip"
        [IO.Compression.ZipFile]::CreateFromDirectory($base,"$stage/$name",[IO.Compression.CompressionLevel]::Optimal,$false,[Text.Encoding]::UTF8)
        $check="$stage/check-$flavor"
        [IO.Compression.ZipFile]::ExtractToDirectory("$stage/$name",$check)
        if((Get-FileHash "$check/BepInEx/plugins/SilkPoint/SilkPoint.dll").Hash -ne (Get-FileHash $dll).Hash){throw 'Plugin mismatch'}
        $bins=@(Get-ChildItem $check -Filter '*.dll' -Recurse)
        if($bins.Count -ne $(if($flavor -eq 'Full'){14}else{1})){throw 'Unexpected DLL count'}
        "$((Get-FileHash "$stage/$name").Hash)  $name"
    }
    $null=[IO.Directory]::CreateDirectory($out)
    Copy-Item "$stage/*.zip","$root/RELEASE_NOTES.md" -Destination $out
    $sums|Set-Content "$out/SHA256SUMS.txt" -Encoding ascii
    $sums
}finally{
    $z.Dispose()
    if((Split-Path $stage -Leaf) -match '^SilkPoint-[0-9a-f]{32}$' -and (Split-Path $stage -Parent) -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath())){
        Remove-Item -LiteralPath $stage -Force -Recurse
    }
}
