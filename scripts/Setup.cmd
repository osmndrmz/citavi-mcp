@echo off
rem citavi-mcp setup (option C: Citavi macro). Runs setup.py with Python 3.12.
chcp 65001 >nul
set "PY="
where py >nul 2>nul && set "PY=py -3.12"
if not defined PY if exist "%LOCALAPPDATA%\Programs\Python\Python312\python.exe" set "PY="%LOCALAPPDATA%\Programs\Python\Python312\python.exe""
if not defined PY (
  echo Python 3.12 was not found. Please install it from python.org first.
  pause
  exit /b 1
)
%PY% "%~dp0setup.py" --mode macro
echo.
pause
