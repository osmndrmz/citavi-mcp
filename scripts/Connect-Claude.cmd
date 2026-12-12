@echo off
rem Connect citavi-mcp to Claude (option B, after IT has installed it). Only changes your own Claude configuration.
chcp 65001 >nul
set "PY="
where py >nul 2>nul && set "PY=py -3.12"
if not defined PY (
  echo Python 3.12 was not found. Please contact your IT department.
  pause
  exit /b 1
)
%PY% "%~dp0setup.py" --mode user
echo.
pause
