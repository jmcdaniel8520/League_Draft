param([switch]$Tests)
$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
    $compiler = Get-ChildItem -Path "$env:ProgramFiles\dotnet\sdk\*\Roslyn\bincore\csc.dll" | Sort-Object { [version]$_.Directory.Parent.Parent.Name.Split('-')[0] } -Descending | Select-Object -First 1
    if (!$compiler) {throw 'Building from source requires a .NET SDK (6 or newer).'}
    $refRoot = Join-Path "$env:ProgramFiles" 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'
    if (!(Test-Path -LiteralPath $refRoot)) { $refRoot=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8' }
    $refs=foreach ($item in 'mscorlib','System','System.Core','System.Xml','System.Xaml','System.Web.Extensions','PresentationCore','PresentationFramework','WindowsBase','System.Drawing','System.Windows.Forms','System.Net.Http','System.Security') {
        $refFile=Join-Path $refRoot "$item.dll"
        if (!(Test-Path -LiteralPath $refFile)) {
            $refFile=Join-Path $env:windir "Microsoft.NET\Framework64\v4.0.30319\$item.dll"
            if (!(Test-Path -LiteralPath $refFile)) { $refFile=Join-Path $env:windir "Microsoft.NET\Framework64\v4.0.30319\WPF\$item.dll" }
        }
        "/reference:$refFile"
    }
    $assets = @('roster.txt','threats.txt','jungle.txt','riot.cer','lanes.txt','vs.ico') + (0..5 | ForEach-Object {"champion$_.png"})
    $sources=@('Client.cs','Draft.cs','Positions.cs','Profiles.cs')
    $extra=@()
    if(Test-Path -LiteralPath 'Window.cs') {
        $sources+='Window.cs','RoleView.cs','AccountView.cs'
        $assets+='Layout.xaml'
        $extra+='/define:DESKTOP'
        $extra+='/win32icon:vs.ico'
    }
    $embedded=foreach ($file in $assets) {"/resource:$file,$file"}
    if($Tests) {
        $sources+='Tests.cs'
        $extra+='/define:TEST','/main:JungleDraft.Tests','/target:exe','/out:Checks.exe'
    } else {
        $extra+='/target:winexe','/out:League Draft.exe'
    }
    & dotnet $compiler.FullName /noconfig /nostdlib+ /nologo /optimize+ /deterministic+ /langversion:10 /utf8output /codepage:65001 @refs @embedded @extra @sources
    if ($LASTEXITCODE -ne 0) {throw 'Compilation failed.'}
} finally { Pop-Location }
