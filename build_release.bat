@echo off
setlocal
cd /d "%~dp0"

set "VERSION=1.0.0"
set "RID=win-x64"
set "OUT_DIR=%~dp0release_out"
set "MAIN_PROJECT=%~dp0WinTweakerNet.csproj"
set "TEST_PROJECT=%~dp0WinTweakerNet.Tests\WinTweakerNet.Tests.csproj"
set "STAGE_STANDALONE=%OUT_DIR%\stage-standalone"
set "STAGE_LITE=%OUT_DIR%\stage-lite"

echo [1/3] Running tests...
dotnet test "%TEST_PROJECT%" -c Release --nologo
if errorlevel 1 (
    echo Tests failed. Release build aborted.
    exit /b 1
)

if not exist "%OUT_DIR%" mkdir "%OUT_DIR%"
if exist "%STAGE_STANDALONE%" rmdir /s /q "%STAGE_STANDALONE%"
if exist "%STAGE_LITE%" rmdir /s /q "%STAGE_LITE%"

echo [2/3] Publishing standalone build...
dotnet publish "%MAIN_PROJECT%" -c Release -r %RID% --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:PublishTrimmed=true -p:TrimMode=partial -p:_SuppressWinFormsTrimError=true -p:InvariantGlobalization=true -p:DebugType=none -p:DebugSymbols=false -o "%STAGE_STANDALONE%"
if errorlevel 1 goto :fail
move /y "%STAGE_STANDALONE%\WinTweakerNet.exe" "%OUT_DIR%\WinTweaker-%VERSION%-standalone-x64.exe" >nul
if errorlevel 1 goto :fail
rmdir /s /q "%STAGE_STANDALONE%"

echo [3/3] Publishing lite build...
dotnet publish "%MAIN_PROJECT%" -c Release -r %RID% --self-contained false -p:PublishSingleFile=true -p:DebugType=none -p:DebugSymbols=false -o "%STAGE_LITE%"
if errorlevel 1 goto :fail
move /y "%STAGE_LITE%\WinTweakerNet.exe" "%OUT_DIR%\WinTweaker-%VERSION%-lite-x64.exe" >nul
if errorlevel 1 goto :fail
rmdir /s /q "%STAGE_LITE%"

echo.
echo Release build complete:
for %%F in ("%OUT_DIR%\WinTweaker-%VERSION%-standalone-x64.exe" "%OUT_DIR%\WinTweaker-%VERSION%-lite-x64.exe") do echo   %%~nxF  %%~zF bytes
exit /b 0

:fail
echo Publish failed. Release build aborted.
exit /b 1
