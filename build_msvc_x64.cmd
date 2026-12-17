@echo off
setlocal

rem Reproducible local build of the v1 user-mode driver with the installed
rem Visual Studio Build Tools. The static CRT removes the MinGW runtime DLL
rem dependency present in the upstream prebuilt binaries.

set "ROOT=%~dp0"
set "VCVARS=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars64.bat"
if not exist "%VCVARS%" (
  echo Visual Studio 2022 Build Tools were not found.
  exit /b 1
)
call "%VCVARS%" >nul
if errorlevel 1 exit /b 1

cd /d "%ROOT%"
if not exist build\msvc mkdir build\msvc
if not exist bin mkdir bin

set "CXXFLAGS=/nologo /utf-8 /std:c++17 /EHsc /O2 /MT /D_CRT_SECURE_NO_WARNINGS /wd4996 /I src /I src\asiosdk /I include\asiosdk"

cl %CXXFLAGS% /c src\emu_usb.cpp /Fo:build\msvc\emu_usb.obj
if errorlevel 1 goto :fail
cl %CXXFLAGS% /c src\emu_stream.cpp /Fo:build\msvc\emu_stream.obj
if errorlevel 1 goto :fail
cl %CXXFLAGS% /c src\asiosdk\combase.cpp /Fo:build\msvc\combase.obj
if errorlevel 1 goto :fail
cl %CXXFLAGS% /c src\asiosdk\dllentry.cpp /Fo:build\msvc\dllentry.obj
if errorlevel 1 goto :fail
cl %CXXFLAGS% /c src\asiosdk\register.cpp /Fo:build\msvc\register.obj
if errorlevel 1 goto :fail
cl %CXXFLAGS% /c src\asiosdk\wxdebug.cpp /Fo:build\msvc\wxdebug.obj
if errorlevel 1 goto :fail
cl %CXXFLAGS% /c src\asiodrvr_base.cpp /Fo:build\msvc\asiodrvr_base.obj
if errorlevel 1 goto :fail
cl %CXXFLAGS% /c src\asio_emu.cpp /Fo:build\msvc\asio_emu.obj
if errorlevel 1 goto :fail

link /nologo /DLL /DEF:openEMUdriver.def /MACHINE:X64 /OUT:bin\openEMUdriver.asio ^
  build\msvc\emu_usb.obj build\msvc\emu_stream.obj ^
  build\msvc\asio_emu.obj build\msvc\asiodrvr_base.obj ^
  build\msvc\combase.obj build\msvc\dllentry.obj ^
  build\msvc\register.obj build\msvc\wxdebug.obj ^
  winusb.lib setupapi.lib ole32.lib oleaut32.lib uuid.lib winmm.lib advapi32.lib user32.lib shell32.lib
if errorlevel 1 goto :fail

cl %CXXFLAGS% tools\emu-dump.cpp build\msvc\emu_usb.obj ^
  /Fe:bin\emu-dump.exe /link winusb.lib setupapi.lib
if errorlevel 1 goto :fail

cl %CXXFLAGS% tools\asio-host-test.cpp ^
  /Fe:bin\asio-host-test.exe /link ole32.lib oleaut32.lib uuid.lib
if errorlevel 1 goto :fail

cl %CXXFLAGS% tools\wasapi-test.cpp ^
  /Fe:bin\wasapi-test.exe /link ole32.lib propsys.lib advapi32.lib user32.lib
if errorlevel 1 goto :fail

cl %CXXFLAGS% /LD panel\panel_core.cpp build\msvc\emu_usb.obj ^
  /Fe:bin\openEMUPanelCore.dll /link winusb.lib setupapi.lib
if errorlevel 1 goto :fail

set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
set "CSC=%FW%\csc.exe"
if not exist "%CSC%" (
  echo .NET Framework 4.x x64 C# compiler not found: %CSC%
  goto :fail
)
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /utf8output ^
  /out:bin\openEMUPanel.exe ^
  /reference:%FW%\System.dll ^
  /reference:%FW%\System.Core.dll ^
  /reference:%FW%\WPF\PresentationFramework.dll ^
  /reference:%FW%\WPF\PresentationCore.dll ^
  /reference:%FW%\WPF\WindowsBase.dll ^
  /reference:%FW%\System.Xaml.dll ^
  panel\openemupanel.cs
if errorlevel 1 goto :fail

echo OK: v1 MSVC x64 build completed.
exit /b 0

:fail
echo BUILD FAILED
exit /b 1
