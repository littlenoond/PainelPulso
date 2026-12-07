@echo off
rem Compila o PainelPulso.exe com o compilador C# que ja vem no Windows (nada para instalar).
rem O codigo fica na pasta src e os 4 scripts em src\scripts: eles vao DENTRO do .exe,
rem entao o PainelPulso.exe funciona sozinho em qualquer PC com Windows 10/11.
rem Mudou algum script ou o codigo? Rode este arquivo de novo.
setlocal
cd /d "%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo ERRO: nao encontrei o compilador do .NET Framework em:
  echo   %CSC%
  if not "%~1"=="/semPausa" pause
  exit /b 1
)

set "S=%~dp0src\scripts"
for %%A in ("Limpar-CacheShaders.ps1" "Verificar-Inicializacao.ps1" "Analise-Virus.ps1" "Limpar-FiveM.ps1") do (
  if not exist "%S%\%%~A" (
    echo ERRO: falta o script src\scripts\%%~A
    if not "%~1"=="/semPausa" pause
    exit /b 1
  )
)

set "SMA="
for /d %%D in ("%WINDIR%\Microsoft.NET\assembly\GAC_MSIL\System.Management.Automation\v4.0*") do set "SMA=%%D\System.Management.Automation.dll"
if not defined SMA (
  echo ERRO: nao encontrei o System.Management.Automation.dll do PowerShell 5.1.
  if not "%~1"=="/semPausa" pause
  exit /b 1
)

if not exist "PainelPulso.ico" (
  powershell -NoProfile -ExecutionPolicy Bypass -File "src\gerar-icone.ps1" -Saida "%~dp0PainelPulso.ico"
)

echo Compilando o Painel Pulso...
"%CSC%" /nologo /codepage:65001 /target:winexe /platform:anycpu /optimize+ ^
  /out:"%~dp0PainelPulso.exe" /win32icon:"%~dp0PainelPulso.ico" /win32manifest:"%~dp0src\app.manifest" ^
  /resource:"%S%\Limpar-CacheShaders.ps1",PainelPulso.scripts.Limpar-CacheShaders.ps1 ^
  /resource:"%S%\Verificar-Inicializacao.ps1",PainelPulso.scripts.Verificar-Inicializacao.ps1 ^
  /resource:"%S%\Analise-Virus.ps1",PainelPulso.scripts.Analise-Virus.ps1 ^
  /resource:"%S%\Limpar-FiveM.ps1",PainelPulso.scripts.Limpar-FiveM.ps1 ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.ServiceProcess.dll /r:System.Management.dll /r:"%SMA%" "%~dp0src\*.cs"
if errorlevel 1 (
  echo.
  echo ERRO na compilacao. Se o painel estiver aberto, feche e rode de novo.
  echo Se nao for isso, copie as linhas acima e mande para o Claude.
  if not "%~1"=="/semPausa" pause
  exit /b 1
)
echo.
echo Pronto! Programa em PainelPulso.exe (nesta pasta).
if not "%~1"=="/semPausa" pause
