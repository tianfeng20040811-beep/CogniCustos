@echo off
rem Design 34, 5.4: measure this computer with the built-in model. Results go to eval-kit\results.
set "APP=%~dp0..\CogniCustos.exe"
if not exist "%APP%" set "APP=%~dp0..\CogniCustos.Sample.exe"
if not exist "%APP%" (
  echo Put this eval-kit folder inside the unzipped CogniCustos folder, next to the program.
  exit /b 2
)
set /p LABEL=Label for this computer, letters and digits only (for example pc2-amd):
if "%LABEL%"=="" set LABEL=pc
start "" /wait "%APP%" --measure --model builtin --label "%LABEL%" --out "%~dp0results"
echo Done. Results are in %~dp0results
