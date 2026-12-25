$ErrorActionPreference='Stop'; Set-Location $PSScriptRoot
$fw="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"; $w="$fw\WPF"
& "$fw\csc.exe" /nologo /codepage:65001 /optimize /platform:anycpu /target:winexe /out:FpsAdvisor.exe /win32manifest:src\app.manifest "/r:$w\PresentationFramework.dll" "/r:$w\PresentationCore.dll" "/r:$w\WindowsBase.dll" /r:System.Xaml.dll /r:System.Management.dll /r:System.Web.Extensions.dll /res:src\data\gpus.txt,gpus.txt /res:src\data\cpus.txt,cpus.txt /res:src\data\games.txt,games.txt /res:src\data\reqs.txt,reqs.txt /res:src\Main.xaml,Main.xaml src\Core.cs src\Fx.cs src\Ui.cs
exit $LASTEXITCODE
