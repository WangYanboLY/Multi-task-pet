@echo off
setlocal
"%~dp0python\python.exe" "%~dp0skins\nai\setup.py"
if errorlevel 1 (
  echo Could not verify the images. Check your connection and the files in skins\nai.
  pause
  exit /b 1
)
pause
