@echo off
rem Builds the mod and packs it into dist\ServerwideWaypoints_<version>.zip
rem Set VINTAGE_STORY first if the game is not in its default folder.
setlocal
cd /d "%~dp0"

if not defined VINTAGE_STORY set "VINTAGE_STORY=%APPDATA%\Vintagestory"
if not exist "%VINTAGE_STORY%\VintagestoryAPI.dll" goto nogame

set "VERSION="
for /f "usebackq tokens=1,2 delims=:, " %%a in ("modinfo.json") do if "%%~a"=="version" set "VERSION=%%~b"
if not defined VERSION goto noversion

dotnet build -c Release -o bin\Release
if errorlevel 1 goto failed

set "ZIP=dist\ServerwideWaypoints_%VERSION%.zip"
if not exist dist mkdir dist
if exist "%ZIP%" del "%ZIP%"
"%SystemRoot%\System32\tar.exe" -a -c -f "%ZIP%" -C bin\Release modinfo.json ServerwideWaypoints.dll ServerwideWaypoints.pdb
if errorlevel 1 goto failed

echo.
echo Done: %ZIP%
pause
exit /b 0

:nogame
echo Vintage Story was not found in "%VINTAGE_STORY%".
echo Set VINTAGE_STORY to your game folder and try again.
goto failed

:noversion
echo Could not read the version from modinfo.json.

:failed
echo.
echo Build failed.
pause
exit /b 1
