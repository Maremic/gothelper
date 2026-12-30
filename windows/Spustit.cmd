@echo off
setlocal
cd /d "%~dp0"
set "fx=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%fx%\csc.exe" set "fx=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
rem Cteni textu ze snimku (ScreenOcr.cs) pouziva OCR z Windows: metadata WinRT ze systemu, nic se nestahuje.
set "wm=%WINDIR%\System32\WinMetadata"
rem Bezici Abyssu ukoncit cisto (signal Gothelper.Abyssa.Quit jako pri startu nove verze, Scene.cs TakeOver): vrati pripnuta
rem okna na misto. Abyssa.exe je za behu zamcene, csc by ho neprepsal. taskkill bez /F Abyssa zamerne ignoruje (zavreni = schovat).
rem Jen kdyz bezi Abyssa z TEHLE slozky: sestaveni v jine kopii (repo, worktree, GitHub) nainstalovanou Abyssu nevypne.
rem Natvrdo se konci az po 10 s, a jen po odeslanem signalu. Test: tests/spustit_check.py.
powershell -NoProfile -Command "try { $exe=Join-Path (Get-Location).ProviderPath 'Abyssa.exe'; $p=@(Get-Process -Name Abyssa -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }); if($p.Count) { $e=[Threading.EventWaitHandle]::OpenExisting('Gothelper.Abyssa.Quit'); [void]$e.Set(); $p | Wait-Process -Timeout 10 -ErrorAction SilentlyContinue; $p | Where-Object { -not $_.HasExited } | Stop-Process -Force; [void]$e.Reset() } } catch {}; exit 0"
rem Ikona exe: Abyssin oblicej jen v oficialnim sestaveni (premiova grafika, LICENSE-ART.md), jinak neutralni lucerna.
set "ico=gothelper.ico"
if exist abyssa.ico set "ico=abyssa.ico"
"%fx%\csc.exe" /nologo /codepage:65001 /target:winexe /win32icon:"%ico%" /out:Abyssa.exe /r:"%fx%\WPF\PresentationCore.dll" /r:"%fx%\WPF\PresentationFramework.dll" /r:"%fx%\WPF\WindowsBase.dll" /r:"%fx%\System.Xaml.dll" /r:"%fx%\WPF\UIAutomationClient.dll" /r:"%fx%\WPF\UIAutomationTypes.dll" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:Microsoft.CSharp.dll /r:"%fx%\System.Runtime.dll" /r:"%fx%\System.Runtime.WindowsRuntime.dll" /r:"%wm%\Windows.Foundation.winmd" /r:"%wm%\Windows.Media.winmd" /r:"%wm%\Windows.Graphics.winmd" /r:"%wm%\Windows.Storage.winmd" /r:"%wm%\Windows.Globalization.winmd" ClaudeBridge.cs ClaudeActivity.cs Sessions.cs Quests.cs Art.cs Terminals.cs Dance.cs Media.cs Scene.cs Picker.cs Haunt.cs Status.cs Vapor.cs Visit.cs Rhythm.cs Cabinet.cs Lantern.cs PeekHat.cs Channel.cs PinHandover.cs EdgeTentacles.cs BoneArm.cs DesktopTidy.cs Deliveries.cs Toolbox.cs Continue.cs Layouts.cs Tuck.cs Menu.cs SettingsHub.cs Help.cs Dotaznik.cs Asks.cs Tones.cs Shots.cs Team.cs Guide.cs Accounts.cs Pult.cs Velin.cs VelinLive.cs PultQuiet.cs PultDeck.cs PultRoute.cs WindowSpread.cs Focus.cs Health.cs Permissions.cs Skins.cs DayOverview.cs Tech.cs TechFocus.cs PultWorkers.cs PultLook.cs PultAlarm.cs PultTerminal.cs TerminalText.cs VelinDesk.cs VelinBoard.cs VelinQueue.cs VelinMessages.cs Projects.cs PultCompact.cs PultSent.cs PinGlow.cs TickSteps.cs PultChanges.cs PultNotes.cs PultSkeptik.cs SkinTint.cs Wallpaper.cs Names.cs ProdErrors.cs ProdWatch.cs ProdSsh.cs DesktopBridge.cs ScreenControl.cs ScreenOcr.cs ControlCue.cs Messages.cs Doctor.cs Profile.cs ClaudeDiscovery.cs SetupSteps.cs Lang.cs SessionClose.cs Restore.cs EmbeddedTerminal.cs TmuxEnd.cs Chains.cs TerminalMode.cs VelinPlaque.cs DeskTitle.cs LimitWake.cs StepPrice.cs AccountBadge.cs WebPult.cs WebPultAkce.cs Transit.cs Launch.cs WslSetup.cs HoverRest.cs Aktualizace.cs Vymena.cs Hlas.cs HlasMluvci.cs

if errorlevel 1 (
 pause
 exit /b 1
)
rem /build = jen sestavit (release v GitHub Actions), nespoustet
if /i "%~1"=="/build" exit /b 0
start "" "%~dp0Abyssa.exe"
