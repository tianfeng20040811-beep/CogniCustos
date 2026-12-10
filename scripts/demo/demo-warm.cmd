@echo off
rem Design 35, E2: warm the models before the session, on a separate data folder (warm\), so the demo data stays clean.
rem On the main computer set OLLAMA_KEEP_ALIVE=3h once (user environment variable) and restart Ollama.
set COGNICUSTOS_HOME=%~dp0warm
start "" /wait "%~dp0app\CogniCustos.exe" --model-check --gpu
ollama run qwen2.5:3b "Say OK"
ollama run qwen3-vl:2b-instruct "Say OK"
ollama ps
