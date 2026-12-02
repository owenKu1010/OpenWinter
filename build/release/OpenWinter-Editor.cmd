@echo off
rem Opens the OpenWinter module editor on its own, without the game's main menu.
rem A module dropped on this file, or given as the first argument, opens at once.
if "%~1"=="" (
  start "" "%~dp0OpenWinter.exe" -- --toolset
) else (
  start "" "%~dp0OpenWinter.exe" -- --toolset "%~1"
)
