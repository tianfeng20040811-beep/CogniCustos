@echo off
rem Design 34, 5.4: open CogniCustos on the usability data folder (not the student's own data).
set "APP=%~dp0..\CogniCustos.exe"
if not exist "%APP%" set "APP=%~dp0..\CogniCustos.Sample.exe"
if not exist "%APP%" (
  echo Put this eval-kit folder inside the unzipped CogniCustos folder, next to the program.
  exit /b 2
)
set "COGNICUSTOS_HOME=%~dp0ut-home"
start "" "%APP%"
