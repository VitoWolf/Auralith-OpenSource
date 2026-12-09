@echo off
setlocal EnableExtensions
set "REPO=VitoWolf/Auralith"
set "ZIP=%~dp0Auralith-10.7.zip"
set "DIR=%~dp0Auralith-Repository"
echo AURALITH - Importazione sorgenti nel repository %REPO%
if not exist "%ZIP%" (echo Archivio Auralith-10.7.zip mancante & pause & exit /b 1)
where git >nul 2>nul
if errorlevel 1 (echo Installare Git for Windows: https://git-scm.com/download/win & pause & exit /b 1)
where gh >nul 2>nul
if errorlevel 1 (echo Installare GitHub CLI: https://cli.github.com/ & pause & exit /b 1)
gh auth status >nul 2>nul
if errorlevel 1 (
  gh auth login
  if errorlevel 1 exit /b 1
)
if not exist "%DIR%\.git" (
  gh repo clone "%REPO%" "%DIR%"
  if errorlevel 1 exit /b 1
)
tar -xf "%ZIP%" -C "%DIR%"
if errorlevel 1 exit /b 1
if exist "%DIR%\setup\source.zip" del /q "%DIR%\setup\source.zip"
pushd "%DIR%"
git add Auralith tests setup/main.go
if errorlevel 1 goto failed
git diff --cached --quiet
if not errorlevel 1 goto done
for /f "delims=" %%G in ('gh api user --jq ".login"') do set "LOGIN=%%G"
for /f "delims=" %%G in ('gh api user --jq ".id"') do set "GHUID=%%G"
if not defined LOGIN goto failed
if not defined GHUID goto failed
git -c user.name="%LOGIN%" -c user.email="%GHUID%+%LOGIN%@users.noreply.github.com" commit -m "Import Auralith 10.7 application source and regression tests"
if errorlevel 1 goto failed
git push origin main
if errorlevel 1 goto failed
:done
echo Sorgenti caricati. Apri https://github.com/VitoWolf/Auralith/actions
popd
pause
exit /b 0
:failed
echo Importazione interrotta. Dati e installazione locale intatti.
popd
pause
exit /b 1
