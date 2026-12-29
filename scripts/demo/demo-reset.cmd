@echo off
rem Design 35, E2: rebuild the demo data in this folder (the program is unzipped into app\).
rem Takes under a minute. Close CogniCustos first; exit code 3 means it is still open.
rem The built-in model answers. Of two model files in app\models\builtin the bigger one is taken: put Qwen3.5-4B-Q4_K_M.gguf there on the main computer.
rem Second computer (no graphics card): use the line without --gpu instead.
start "" /wait "%~dp0app\CogniCustos.exe" --demo-data "%~dp0." --reset --lang en --model builtin --gpu
rem start "" /wait "%~dp0app\CogniCustos.exe" --demo-data "%~dp0." --reset --lang en --model builtin
type "%~dp0demo-data.log"
