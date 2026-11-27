#!/bin/sh
# Compila o MonitorInternet.exe (.NET Framework 4.8) a partir do Linux, com Mono.
# No Windows, também dá para abrir o .csproj no Visual Studio ou rodar "dotnet build".
set -e
cd "$(dirname "$0")"
API=/usr/lib/mono/4.8-api
mkdir -p dist
x86_64-w64-mingw32-windres --preprocessor=cpp --preprocessor-arg=-P -O res app.rc -o dist/app.res
mcs -target:winexe -optimize+ -langversion:7.2 -codepage:utf8 \
  -nostdlib -noconfig \
  -r:$API/mscorlib.dll -r:$API/System.dll -r:$API/System.Core.dll \
  -r:$API/System.Drawing.dll -r:$API/System.Windows.Forms.dll \
  -win32res:dist/app.res \
  -out:dist/MonitorInternet.exe \
  Program.cs Settings.cs Startup.cs NetMonitor.cs PanelForm.cs TrayApp.cs
echo "OK: dist/MonitorInternet.exe"
