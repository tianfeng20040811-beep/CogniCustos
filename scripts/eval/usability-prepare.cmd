@echo off
rem Design 34, 5.4: prepare one usability session on a separate data folder (ut-home), made-up data only.
rem The three files for the tasks go to a folder on the desktop (CogniCustos-test), never loose on the desktop.
set "APP=%~dp0..\CogniCustos.exe"
if not exist "%APP%" set "APP=%~dp0..\CogniCustos.Sample.exe"
if not exist "%APP%" (
  echo Put this eval-kit folder inside the unzipped CogniCustos folder, next to the program.
  exit /b 2
)
set "COGNICUSTOS_HOME=%~dp0ut-home"
start "" /wait "%APP%" --mail-demo "%~dp0ut-mail" --fresh --important
start "" /wait "%APP%" --mail-folder "%~dp0ut-mail"
start "" /wait "%APP%" --mail-important add @abc-uni.example
start "" /wait "%APP%" --kb-import "%~dp0eval\usability\ABC123_L3.pdf"
for /f "usebackq delims=" %%d in (`powershell -NoProfile -Command "[Environment]::GetFolderPath('Desktop')"`) do set "DESK=%%d"
if not exist "%DESK%\CogniCustos-test" mkdir "%DESK%\CogniCustos-test"
copy /y "%~dp0eval\usability\notice.png" "%DESK%\CogniCustos-test\" >nul
copy /y "%~dp0eval\usability\notice.txt" "%DESK%\CogniCustos-test\" >nul
copy /y "%~dp0eval\usability\ABC123_L3.pdf" "%DESK%\CogniCustos-test\" >nul
echo Ready. Start the session with usability-start.cmd.
