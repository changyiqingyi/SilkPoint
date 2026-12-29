# 从源码构建

环境为 Windows x64、PowerShell 7、.NET 7 SDK 或兼容版本。需要本地 Steam 游戏和 BepInEx 5。验证环境为游戏 1.1.33502、BepInEx 5.4.23.4。项目引用本地的游戏托管程序集、BepInEx 和 Harmony，使用 .NET Standard 2.1，无需还原第三方 NuGet 包。角色锚点表随 DLL 嵌入。

在仓库根目录运行，按实际位置修改路径。

```powershell
$env:SILKSONG_DIR = 'X:\SteamLibrary\steamapps\common\Hollow Knight Silksong'
dotnet build src/SilkPoint.csproj -c Release
foreach ($suite in 'Balance','Forge','Arsenal','Overdrive') {
    pwsh -NoProfile -File "qa/$suite.Tests.ps1"
    if ($LASTEXITCODE) { throw "$suite failed" }
}
```

也可以通过 `-p:GameDir=...` 指定游戏目录。将 `src/bin/Release/netstandard2.1/SilkPoint.dll` 放入游戏目录下的 `BepInEx/plugins/SilkPoint/`。不需要复制编译时引用的游戏 DLL。

## 生成两种安装包

准备未解压的 [BepInExPack Silksong 1.0.3](https://thunderstore.io/c/hollow-knight-silksong/p/silksong_modding/BepInExPack_Silksong/1.0.3/) ZIP，脚本会运行四组测试，检查 SHA-256、插件和说明文件版本、包内路径及两版 DLL 的一致性。输出目录使用新目录。

```powershell
pwsh -NoProfile -File scripts/Package.ps1 -LoaderZip 'X:\Downloads\pack.zip' -OutputDir './dist/v1.1.0'
```

Mod 包只含插件及说明。Full 包另含 Windows 加载器、默认配置和第三方声明。两版均不收集本机 plugins、存档、配置、游戏程序集或录制素材。验证下载文件可用 `Get-FileHash -Algorithm SHA256` 对照 SHA256SUMS.txt。
