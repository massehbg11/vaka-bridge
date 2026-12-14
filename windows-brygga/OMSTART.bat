@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0stoppa.ps1"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0starta.ps1"
