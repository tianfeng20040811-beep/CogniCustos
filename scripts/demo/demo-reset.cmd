@echo off
rem Design 35, E2: rebuild the demo data in this folder (the program is unzipped into app\).
rem Takes under a minute. Close CogniCustos first; exit code 3 means it is still open.
rem Second computer (no Ollama or no graphics card): use the line with --model builtin instead.
start "" /wait "%~dp0app\CogniCustos.exe" --demo-data "%~dp0." --reset --lang en --model ollama:qwen2.5:3b --gpu
rem start "" /wait "%~dp0app\CogniCustos.exe" --demo-data "%~dp0." --reset --lang en --model builtin
type "%~dp0demo-data.log"
