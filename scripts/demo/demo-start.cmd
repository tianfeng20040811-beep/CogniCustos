@echo off
rem Design 35, E2: open CogniCustos on the demo data folder (not the student's own data).
set COGNICUSTOS_HOME=%~dp0home
start "" "%~dp0app\CogniCustos.exe"
