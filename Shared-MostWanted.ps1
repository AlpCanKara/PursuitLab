$mw=Join-Path $PSScriptRoot 'shared\most-wanted'
$sharedSources=@('PursuitTheme.cs','PursuitRelease.cs','PursuitSaveSource.cs','PursuitLanguage.cs','PursuitLayout.cs',
    'PursuitMotion.cs','PursuitIntro.cs','PursuitChrome2.cs','PursuitProfileEdit.cs','PursuitCarGallery.cs','PursuitEventBoard.cs',
    'PursuitCareerHero.cs','PursuitMotionTest.cs','PursuitPoliceCards.cs','PursuitSettings.cs','PursuitHeader.cs','PursuitFields.cs',
    'PursuitPageShots.cs','PursuitDarkChrome.cs','NfsmwoDashboard.cs','NfsmwoGuidedUi.cs','PursuitStudio.cs','PursuitLabTools.cs',
    'PursuitRedesign.cs','BlacklistProgress.cs','BlacklistPage.cs','NfsmwoChrome.cs','NfsmwoRivalArt.cs','NfsmwoDesktop.cs',
    'NfsmwoLevelDb.cs','NfsmwoMoney.cs','SaveProfile.cs','NfsmwoCareer.cs','NfsmwoGarage.cs') |
    ForEach-Object { Join-Path $mw $_ }
$sharedResources=@(Get-ChildItem "$mw\rival-runtime","$mw\nav-art","$mw\reward-art","$mw\career-art" -Filter '*.png' -ErrorAction SilentlyContinue |
    ForEach-Object { "/resource:$($_.FullName),$($_.Name)" })
$sharedResources+=Get-ChildItem "$mw\bonus-art" -Filter '*.json' |
    ForEach-Object { "/resource:$($_.FullName),bonus.$($_.Name)" }
$sharedResources+=Get-ChildItem "$mw\rival-signatures" -Filter '*_graf.png' -ErrorAction SilentlyContinue |
    ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
$sharedResources+=Get-ChildItem "$mw\career-stages" -Filter '*.json' |
    ForEach-Object { "/resource:$($_.FullName),stage.$($_.Name)" }
$sharedResources+="/resource:$mw\career-races.tsv,career-races.tsv","/resource:$mw\pursuit-languages.txt,pursuit-languages.txt",
    "/resource:$mw\brand-art\pursuit-lab-intro.png,pursuit-lab-intro.png"
