# -Carbon also builds the unfinished Carbon editor. Without it the library shows Carbon as "Yakında".
param([string]$Output = "build\Pursuit-Lab-Launcher-v1.0.0.exe", [switch]$Carbon)
$ErrorActionPreference='Stop'
$root=$PSScriptRoot
Set-Location $root
. "$PSScriptRoot\Shared-MostWanted.ps1"
$outputDirectory=Split-Path -Parent $Output
if($outputDirectory){New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null}
$framework='C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$refs=@('/r:System.Numerics.dll','/r:System.Drawing.dll','/r:System.Web.Extensions.dll','/r:Accessibility.dll','/r:System.Windows.Forms.dll',"/r:$framework\System.IO.Compression.dll")
$resources=@('/resource:assets\pursuit-lab.ico,pursuit-lab.ico','/resource:assets\pursuit-lab-mark.png,pursuit-lab-mark.png',
    '/resource:assets\vehicles.tsv,vehicles.tsv','/resource:assets\visual-slots.tsv,visual-slots.tsv','/resource:assets\car-library.tsv,car-library.tsv','/resource:assets\performance.tsv,performance.tsv','/resource:assets\hackch-LICENSE.txt,hackch-LICENSE.txt','/resource:assets\nfsu2profilemaster-LICENSE.txt,nfsu2profilemaster-LICENSE.txt')
# Pictures taken from the games are not in the public source; the app runs without them.
foreach($cover in 'library-underground2-cover.jpg','library-mostwanted-cover.jpg'){
    if(Test-Path "assets\$cover"){$resources+="/resource:assets\$cover,$cover"}
}
$resources += Get-ChildItem assets\ug2-icons -Filter '*.png' -ErrorAction SilentlyContinue |
 ForEach-Object { "/resource:$($_.FullName),icon.$($_.Name)" }
$launcherSources=@('Launcher.cs','UndergroundScreens.cs','SavePackage.cs','UndergroundSave.cs','CarTemplate.cs','VisualCatalog.cs',
    'PartsBrowser.cs','PursuitUi.cs','CareerCatalog.cs','CareerBrowser.cs','SaveDialogs.cs','DynoParameters.cs','LocalSaveBrowser.cs',
    'TuningPreset.cs','SmsInbox.cs','InboxBrowser.cs','CareerAccess.cs','AppearancePreset.cs','PerformanceInventory.cs','WorkspaceShell.cs',
    'MostWantedWorkspace.cs','RecentSaves.cs','StockDyno.cs','SmsLanguage.cs','GameArt.cs','BrowserArt.cs','DynoRuntime.cs','DynoSimulation.cs') |
    ForEach-Object { Join-Path $root "src\$_" }
$compilerArguments=@('/nologo','/target:winexe','/main:Launcher','/optimize+',
    "/win32icon:$root\assets\pursuit-lab.ico","/out:$Output") + $refs +
    "/resource:$root\assets\dyno-engine.js,dyno-engine.js" + $resources + $sharedResources + $sharedSources + $launcherSources
if($Carbon){
    if(-not (Test-Path "$root\src\CarbonWorkspace.cs")){throw 'The Carbon editor is not in this source copy.'}
    $compilerArguments+=@("/define:CARBON","/resource:$root\shared\carbon\carbon-cars.tsv,carbon-cars.tsv",
        "$root\src\CarbonWorkspace.cs","$root\shared\carbon\CarbonSave.cs")
}
$responseFile=[IO.Path]::GetTempFileName()
[IO.File]::WriteAllLines($responseFile,($compilerArguments | ForEach-Object {'"' + ($_ -replace '"','\"') + '"'}))
try {
    & "$framework\csc.exe" "@$responseFile"
    if($LASTEXITCODE -ne 0){throw 'Launcher derlenemedi.'}
} finally {
    Remove-Item -LiteralPath $responseFile -Force -ErrorAction SilentlyContinue
}
