@echo off
cd /d "%~dp0"
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:winexe /win32icon:UpgradedFolders.ico /out:UpgradedFolders.exe UpgradedFolders.cs
if exist UpgradedFolders.exe (
    echo.
    echo UpgradedFolders.exe creado correctamente con su icono.
) else (
    echo.
    echo Hubo un error al compilar.
)
pause
