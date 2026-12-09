@echo off
rem Design 34, 5.4: remove what usability-prepare.cmd made: ut-home, ut-mail and the CogniCustos-test folder on the desktop.
rem Close CogniCustos first.
if exist "%~dp0ut-home" rmdir /s /q "%~dp0ut-home"
if exist "%~dp0ut-mail" rmdir /s /q "%~dp0ut-mail"
for /f "usebackq delims=" %%d in (`powershell -NoProfile -Command "[Environment]::GetFolderPath('Desktop')"`) do set "DESK=%%d"
if exist "%DESK%\CogniCustos-test" rmdir /s /q "%DESK%\CogniCustos-test"
if exist "%~dp0ut-home" (
  echo ut-home is still there: close CogniCustos and run this again.
  exit /b 1
)
echo Cleaned.
