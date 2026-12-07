<#
.SINOPSE
    Auditoria AVANCADA de persistencia e itens ocultos no Windows.

.DESCRICAO
    Versao ampliada: alem dos pontos classicos de inicializacao, este script
    tambem procura tecnicas usadas para ESCONDER algo do usuario comum:

      REGISTRO
        - Run / RunOnce / RunOnceEx (HKCU e HKLM, 32 e 64 bits)
        - Policies\Explorer\Run (instalado via politica, nao aparece no app Configuracoes)
        - Winlogon: Shell, Userinit, Notify (sequestro de logon)
        - Active Setup\Installed Components (StubPath - roda 1x por usuario novo)
        - Browser Helper Objects (BHO) - plugins antigos do IE/Explorer
        - ShellServiceObjectDelayLoad
        - AppCertDlls e AppInit_DLLs (injecao de DLL em TODOS os processos)
        - Image File Execution Options / GlobalFlags (debugger hijack)
        - LSA Authentication/Notification/Security Packages (persistencia profunda)
        - BootExecute (roda antes ate do login)
        - Print Monitors (persistencia via spooler)
        - StartupApproved: mostra o que foi DESATIVADO no Gerenciador de Tarefas e
          sinaliza se, mesmo desativado, o programa esta rodando agora

      EXECUCAO
        - Pastas de Startup de TODOS os usuarios do PC (atalhos .lnk sao resolvidos
          para o programa de verdade)
        - TODAS as Tarefas Agendadas, sinalizando as OCULTAS de terceiros e
          mostrando as que rodam como SYSTEM
        - Servicos do Windows (Automaticos), incluindo servicos hospedados dentro
          de svchost.exe (resolve o ServiceDll real)
        - Assinaturas WMI (__EventFilter / __EventConsumer / __FilterToConsumerBinding)
          -> tecnica de persistencia "sem arquivo", nao aparece no MSConfig nem
             na pasta Startup, um dos metodos favoritos de malware avancado
        - Linhas de comando perigosas: PowerShell codificado/escondido/baixando
          codigo, mshta/wscript com URL, rundll32/regsvr32 carregando DLL sem
          assinatura ou de pasta incomum, certutil/bitsadmin baixando arquivo

      EM TEMPO REAL
        - Processos rodando AGORA sem nenhuma janela visivel e que nao fazem
          parte da lista de processos de sistema conhecidos
        - Processos com nome IGUAL a um processo do Windows mas rodando de
          uma pasta ERRADA (ex: "svchost.exe" fora de System32) = mascaramento
        - Extensoes instaladas no Chrome / Edge / Brave, em TODOS os perfis
          (sinaliza as que nao vieram da loja oficial)
        - Arquivo Hosts (redirecionamentos escondidos de sites)
        - Configuracao de Proxy/WinHTTP (sequestro de trafego)

.OBSERVACAO
    Script SOMENTE LEITURA. Nao apaga, desativa nem altera nada.
    Rode como Administrador para cobertura completa.

.COMO USAR
    De dois cliques no "3 - Iniciar-Verificacao.bat" (ele pede Admin sozinho).
    O relatorio .txt e salvo na Area de Trabalho e aberto no Bloco de Notas no final.

.LISTA DE CONFIAVEIS (usada pelo Painel Pulso)
    -Confiaveis      arquivo com os itens que o usuario marcou como confiaveis
                     (linhas: SHA256 <tab> chave <tab> nome). Item confiavel nao conta
                     como SUSPEITO, a nao ser que o arquivo dele tenha MUDADO depois.
    -SaidaSuspeitos  arquivo onde o script grava os itens suspeitos/confiaveis desta
                     verificacao, para o painel mostrar na janela "Programas confiaveis".
#>
param(
    [string]$Confiaveis,
    [string]$SaidaSuspeitos
)

$ErrorActionPreference = "SilentlyContinue"
$dataHora   = Get-Date -Format "yyyy-MM-dd_HH-mm-ss"
$pastaSaida = [Environment]::GetFolderPath("Desktop")
if (-not $pastaSaida -or -not (Test-Path -LiteralPath $pastaSaida)) { $pastaSaida = $env:USERPROFILE }
$arquivoLog = Join-Path $pastaSaida "Relatorio-Inicializacao_$dataHora.txt"

$achados       = New-Object System.Collections.Generic.List[Object]
$totalSuspeito = 0
$cacheAssinatura = @{}

# Pasta do Windows deste PC (nem sempre e C:\Windows: pode estar em outro disco)
$winDir = [Environment]::GetFolderPath("Windows")
if (-not $winDir) { $winDir = $env:windir }
if (-not $winDir) { $winDir = "C:\Windows" }
$winDir = $winDir.TrimEnd('\')

$pastasSuspeitas = @(
    "$env:TEMP", "$env:TMP", "$winDir\Temp",
    "$env:USERPROFILE\Downloads", "$env:PUBLIC"
) | Where-Object { $_ } | ForEach-Object { $_.TrimEnd('\') } | Select-Object -Unique

$nomesFalsificados = @(
    "scvhost", "svch0st", "svhost", "explorer1", "chr0me",
    "lsas.exe", "csrs.exe", "runtimebroker.exe.exe", "winlogin.exe"
)

# Programas nativos do Windows muito usados por malware para rodar codigo "por tabela"
$lolbins = @("powershell","pwsh","cmd","mshta","wscript","cscript","rundll32","regsvr32","certutil","bitsadmin")

# Processos sem janela que sao NORMAIS (background legitimo do Windows/drivers)
$processosSemJanelaConhecidos = @(
    "svchost","System","Idle","Registry","smss","csrss","wininit","services",
    "lsass","winlogon","dwm","fontdrvhost","spoolsv","conhost","dllhost",
    "WmiPrvSE","SearchIndexer","SearchProtocolHost","SearchFilterHost",
    "backgroundTaskHost","RuntimeBroker","sihost","ctfmon","taskhostw",
    "SgrmBroker","MoUsoCoreWorker","MsMpEng","NisSrv","SecurityHealthService",
    "SecurityHealthSystray","AggregatorHost","unsecapp","WUDFHost","audiodg",
    "TrustedInstaller","TiWorker","dasHost","LsaIso","Memory Compression",
    "MpDefenderCoreService","CompPkgSrv","Widgets","WidgetService"
)

# Processos do sistema cuja pasta esperada SEMPRE deve ser System32/SysWOW64
$processosProtegidos = @{
    "svchost.exe"        = @("$winDir\System32","$winDir\SysWOW64")
    "explorer.exe"       = @("$winDir")
    "csrss.exe"          = @("$winDir\System32")
    "wininit.exe"        = @("$winDir\System32")
    "winlogon.exe"       = @("$winDir\System32")
    "services.exe"       = @("$winDir\System32")
    "lsass.exe"          = @("$winDir\System32")
    "smss.exe"           = @("$winDir\System32")
    "spoolsv.exe"        = @("$winDir\System32")
    "taskhostw.exe"      = @("$winDir\System32")
    "dwm.exe"            = @("$winDir\System32")
}

# Assinaturas WMI que o proprio Windows cria (nao sao suspeitas)
$wmiPadraoWindows = @("SCM Event Log Filter","SCM Event Log Consumer","BVTFilter","BVTConsumer")

# Arquivo aberto uma vez so (antes reabria o arquivo a cada linha)
$writer = New-Object System.IO.StreamWriter($arquivoLog, $false, (New-Object System.Text.UTF8Encoding($true)))

function Escrever {
    param([string]$Texto, [switch]$SemConsole, [string]$Cor)
    $script:writer.WriteLine($Texto)
    if (-not $SemConsole) {
        if ($Cor) { Write-Host $Texto -ForegroundColor $Cor } else { Write-Host $Texto }
    }
}

function Get-InfoAssinatura {
    param([string]$CaminhoExe)
    if (-not $CaminhoExe -or -not (Test-Path -LiteralPath $CaminhoExe -PathType Leaf -ErrorAction SilentlyContinue)) {
        return @{ Assinado = $false; Motivo = "Arquivo nao encontrado no disco"; Editor = "N/A" }
    }
    $chave = $CaminhoExe.ToLower()
    if ($script:cacheAssinatura.ContainsKey($chave)) { return $script:cacheAssinatura[$chave] }
    try {
        $assinatura = Get-AuthenticodeSignature -LiteralPath $CaminhoExe
        if ($assinatura.Status -eq "Valid") {
            $r = @{ Assinado = $true; Motivo = "Assinatura valida"; Editor = $assinatura.SignerCertificate.Subject }
        } else {
            $r = @{ Assinado = $false; Motivo = "Assinatura invalida/ausente ($($assinatura.Status))"; Editor = "Desconhecido" }
        }
    } catch {
        $r = @{ Assinado = $false; Motivo = "Nao foi possivel verificar"; Editor = "N/A" }
    }
    $script:cacheAssinatura[$chave] = $r
    return $r
}

function Extrair-CaminhoExe {
    param([string]$ComandoCompleto)
    if (-not $ComandoCompleto -or $ComandoCompleto.Trim() -eq "") { return $null }
    $c = [Environment]::ExpandEnvironmentVariables($ComandoCompleto).Trim()
    # Formatos de caminho que servicos/drivers usam
    $c = $c -replace '^\\\?\?\\', ''
    $c = $c -replace '^(?i)\\SystemRoot\\', ($env:windir + '\')
    $c = $c -replace '^(?i)(system32|SysWOW64)\\', ($env:windir + '\$1\')

    if ($c -match '^"([^"]+)"') {
        $c = $matches[1]
    } elseif ($c -match '^(?i)(.+?\.(exe|dll|sys|com|bat|cmd|ps1|vbs|js|lnk|scr|cpl))(\s|,|$)') {
        # Caminho SEM aspas e com espaco (ex: C:\Program Files\App\app.exe -arg).
        # Antes cortava no primeiro espaco ("C:\Program") e acusava "arquivo nao encontrado".
        $curto = $matches[1]
        if (-not (Test-Path -LiteralPath $curto) -and $c -match '^(?i)(.+\.(exe|dll|sys|com|bat|cmd|ps1|vbs|js|lnk|scr|cpl))(\s|,|$)') {
            $curto = $matches[1]
        }
        $c = $curto
    } else {
        $c = ($c -split '\s+')[0]
    }
    if ($c -and $c -notmatch '^[A-Za-z]:\\') {
        $resolvido = Get-Command -Name $c -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($resolvido) { return $resolvido.Source }
    }
    return $c
}

function Esta-EmPastaSuspeita {
    param([string]$Caminho)
    if (-not $Caminho) { return $null }
    foreach ($pasta in $script:pastasSuspeitas) {
        if ($Caminho.ToLower().StartsWith($pasta.ToLower() + '\')) { return $pasta }
    }
    return $null
}

# Olha os ARGUMENTOS do comando, nao so o .exe: um powershell.exe assinado pela
# Microsoft pode estar rodando um comando malicioso escondido.
function Analisar-LinhaComando {
    param([string]$Comando, [string]$CaminhoExe)
    $m = New-Object System.Collections.Generic.List[string]
    if (-not $Comando -or -not $CaminhoExe) { return $m }
    $cmd = [Environment]::ExpandEnvironmentVariables($Comando)
    $exeNome = [IO.Path]::GetFileNameWithoutExtension($CaminhoExe).ToLower()
    if ($lolbins -notcontains $exeNome) { return $m }

    if ($exeNome -in @("powershell","pwsh")) {
        if ($cmd -match '(?i)\s-e(nc|ncodedcommand)?\s+[A-Za-z0-9+/=]{20,}') { $m.Add("PowerShell com comando codificado em base64 (esconde o que faz)") }
        if ($cmd -match '(?i)-w(indowstyle)?\s+h(idden)?\b') { $m.Add("PowerShell rodando escondido (sem janela)") }
        if ($cmd -match '(?i)\biex\b|Invoke-Expression|DownloadString|DownloadFile|Invoke-WebRequest|\biwr\b|Net\.WebClient') { $m.Add("PowerShell baixando/executando codigo") }
    }
    if ($exeNome -in @("mshta","wscript","cscript") -and $cmd -match '(?i)https?://|javascript:|vbscript:') {
        $m.Add("$exeNome executando script da internet/embutido no comando")
    }
    if ($exeNome -eq "regsvr32" -and $cmd -match '(?i)/i:\s*https?://|scrobj\.dll') {
        $m.Add("regsvr32 carregando script remoto (tecnica Squiblydoo)")
    }
    if ($exeNome -in @("certutil","bitsadmin") -and $cmd -match '(?i)urlcache|/transfer|-decode') {
        $m.Add("$exeNome usado para baixar/decodificar arquivo")
    }
    if ($exeNome -in @("rundll32","regsvr32")) {
        $dll = [regex]::Match($cmd, '(?i)([A-Za-z]:\\[^,"]+?\.(dll|ocx|cpl|dat|tmp|bin))').Groups[1].Value
        if ($dll -and (Test-Path -LiteralPath $dll)) {
            $s = Get-InfoAssinatura -CaminhoExe $dll
            if (-not $s.Assinado) { $m.Add("DLL carregada pelo $exeNome nao tem assinatura valida: $dll") }
        }
    }
    foreach ($pasta in $pastasSuspeitas) {
        if ($cmd.ToLower().Contains($pasta.ToLower() + '\')) { $m.Add("Comando usa arquivo de pasta incomum: $pasta"); break }
    }
    return $m
}

# ---------- Lista de confiaveis (itens que o proprio usuario ja revisou) ----------
$listaConfiaveis = @{}   # chave -> SHA256 do arquivo quando foi marcado
$totalConfiavel = 0
if ($Confiaveis -and (Test-Path -LiteralPath $Confiaveis -PathType Leaf)) {
    foreach ($l in @(Get-Content -LiteralPath $Confiaveis -Encoding UTF8)) {
        $p = $l -split "`t"
        if ($p.Count -ge 2 -and $p[1]) { $listaConfiaveis[$p[1]] = $p[0] }
    }
}
$cacheHash = @{}

# Identifica o item sempre do mesmo jeito entre uma verificacao e outra
# (categoria + nome + comando; o PID do processo fica de fora porque muda).
function Get-ChaveItem {
    param($Categoria, $Nome, $Comando)
    return (("" + $Categoria + "|" + $Nome + "|" + $Comando).ToLower() -replace "[`t`r`n]", " ")
}

# SHA256 do programa do item ("-" se nao ha arquivo). Se o arquivo mudar, o item volta a ser suspeito.
function Get-HashItem {
    param($Comando)
    $exe = $null
    try { $exe = Extrair-CaminhoExe ("" + $Comando) } catch { }
    if (-not $exe -or -not (Test-Path -LiteralPath $exe -PathType Leaf -ErrorAction SilentlyContinue)) { return "-" }
    $k = $exe.ToLower()
    if (-not $script:cacheHash.ContainsKey($k)) {
        $h = "-"
        try { $h = (Get-FileHash -LiteralPath $exe -Algorithm SHA256 -ErrorAction Stop).Hash } catch { }
        $script:cacheHash[$k] = $h
    }
    return $script:cacheHash[$k]
}

function Novo-Achado {
    param($Categoria,$Nivel,$Origem,$Nome,$Comando,$Editor,$Motivos)
    $chave = $null; $hash = $null
    if ($Nivel -eq "SUSPEITO") {
        $chave = Get-ChaveItem $Categoria $Nome $Comando
        $hash = Get-HashItem $Comando
        if ($script:listaConfiaveis.ContainsKey($chave)) {
            if ($script:listaConfiaveis[$chave] -eq $hash) {
                $Nivel = "CONFIAVEL"
            } else {
                $Motivos = "O PROGRAMA MUDOU desde que voce marcou como confiavel (pode ser so uma atualizacao - confira) | " + $Motivos
            }
        }
    }
    $script:achados.Add([PSCustomObject]@{
        Categoria = $Categoria; Nivel = $Nivel; Origem = $Origem; Nome = $Nome
        Comando = $Comando; Editor = $Editor; Motivos = $Motivos; Chave = $chave; Hash = $hash
    })
    if ($Nivel -eq "SUSPEITO") { $script:totalSuspeito++ }
    if ($Nivel -eq "CONFIAVEL") { $script:totalConfiavel++ }
}

function Analisar-Item {
    param([string]$Categoria,[string]$Origem,[string]$Nome,[string]$Comando,[string[]]$MotivoExtra = @())

    if (-not $Comando -or $Comando.Trim() -eq "") {
        Novo-Achado $Categoria "OK" $Origem $Nome "(sem exe direto - handler interno do Windows/COM)" "N/A" ""
        return
    }

    $caminhoExe = Extrair-CaminhoExe $Comando
    $sig        = Get-InfoAssinatura -CaminhoExe $caminhoExe
    $motivos    = New-Object System.Collections.Generic.List[string]

    if (-not $sig.Assinado) { $motivos.Add("Sem assinatura digital valida ($($sig.Motivo))") }

    $pastaRuim = Esta-EmPastaSuspeita $caminhoExe
    if ($pastaRuim) { $motivos.Add("Executando a partir de pasta incomum: $pastaRuim") }

    foreach ($falso in $nomesFalsificados) {
        if ($Nome -and $Nome.ToLower().Contains($falso.ToLower())) {
            $motivos.Add("Nome parecido com processo do sistema (possivel disfarce): '$Nome'")
        }
    }
    if ($caminhoExe -and (Test-Path -LiteralPath $caminhoExe -ErrorAction SilentlyContinue)) {
        $attrs = (Get-Item -LiteralPath $caminhoExe -Force).Attributes
        if ($attrs -match "Hidden" -or $attrs -match "System") {
            $motivos.Add("Arquivo marcado como Oculto/Sistema no disco")
        }
    }
    foreach ($x in @(Analisar-LinhaComando -Comando $Comando -CaminhoExe $caminhoExe)) { $motivos.Add($x) }
    foreach ($x in $MotivoExtra) { if ($x) { $motivos.Add($x) } }

    $nivel = if ($motivos.Count -gt 0) { "SUSPEITO" } else { "OK" }
    Novo-Achado $Categoria $nivel $Origem $Nome $Comando $sig.Editor ($motivos -join " | ")
}

# ============================================================
try {

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

# Caminhos de tudo que esta rodando agora (usado no passo 2 e no passo 7)
$processosAtivos = @(Get-Process)
$caminhosRodando = @{}
foreach ($p in $processosAtivos) { try { if ($p.Path) { $caminhosRodando[$p.Path.ToLower()] = $true } } catch {} }

Escrever "================================================================" -Cor Cyan
Escrever "  AUDITORIA AVANCADA DE PERSISTENCIA E ITENS OCULTOS - WINDOWS" -Cor Cyan
Escrever "  Gerado em: $(Get-Date -Format 'dd/MM/yyyy HH:mm:ss')" -Cor Cyan
Escrever "  Executando como Administrador: $isAdmin" -Cor Cyan
Escrever "================================================================" -Cor Cyan
if (-not $isAdmin) {
    Escrever ""
    Escrever "[AVISO] Rode como Administrador para cobertura completa" -Cor Yellow
    Escrever "        (servicos, HKLM, WMI e alguns processos exigem elevacao)." -Cor Yellow
}
Escrever ""

# ---------- 1. Registro (lista ampliada) ----------
Escrever ">>> [1/10] Registro - locais classicos e avancados de persistencia..."
$chavesRegistro = @(
    "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run",
    "HKCU:\Software\Microsoft\Windows\CurrentVersion\RunOnce",
    "HKCU:\Software\Microsoft\Windows\CurrentVersion\RunOnceEx",
    "HKLM:\Software\Microsoft\Windows\CurrentVersion\Run",
    "HKLM:\Software\Microsoft\Windows\CurrentVersion\RunOnce",
    "HKLM:\Software\Microsoft\Windows\CurrentVersion\RunOnceEx",
    "HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run",
    "HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\RunOnce",
    "HKCU:\Software\Microsoft\Windows\CurrentVersion\RunServices",
    "HKLM:\Software\Microsoft\Windows\CurrentVersion\RunServices",
    "HKCU:\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer\Run",
    "HKLM:\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer\Run",
    "HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\ShellServiceObjectDelayLoad",
    "HKLM:\Software\Microsoft\Windows\CurrentVersion\Explorer\ShellServiceObjectDelayLoad"
)
$itensRun = @{}   # nome -> comando (para cruzar com o StartupApproved no passo 2)
foreach ($chave in $chavesRegistro) {
    if (Test-Path $chave) {
        (Get-ItemProperty -Path $chave).PSObject.Properties |
            Where-Object { $_.Name -notin @('PSPath','PSParentPath','PSChildName','PSDrive','PSProvider') } |
            ForEach-Object {
                if ($chave -match '\\Run$') { $itensRun[$_.Name] = [string]$_.Value }
                Analisar-Item -Categoria "Registro" -Origem "Registro: $chave" -Nome $_.Name -Comando $_.Value
            }
    }
}

# Winlogon (Shell / Userinit / Notify)
$winlogonPath = "HKLM:\Software\Microsoft\Windows NT\CurrentVersion\Winlogon"
if (Test-Path $winlogonPath) {
    $wl = Get-ItemProperty -Path $winlogonPath
    Analisar-Item -Categoria "Registro" -Origem "Winlogon" -Nome "Shell" -Comando $wl.Shell
    Analisar-Item -Categoria "Registro" -Origem "Winlogon" -Nome "Userinit" -Comando $wl.Userinit
    if ($wl.Shell -and (Split-Path $wl.Shell -Leaf) -ne "explorer.exe") {
        Escrever "    [ALERTA GRAVE] Shell do Winlogon NAO e explorer.exe: $($wl.Shell)" -Cor Red
    }
}
$notifyPath = "HKLM:\Software\Microsoft\Windows NT\CurrentVersion\Winlogon\Notify"
if (Test-Path $notifyPath) {
    Get-ChildItem $notifyPath | ForEach-Object {
        $dll = (Get-ItemProperty $_.PSPath).DllName
        if ($dll) { Analisar-Item -Categoria "Registro" -Origem "Winlogon Notify (evento de logon)" -Nome $_.PSChildName -Comando $dll }
    }
}

# Active Setup (StubPath - roda automaticamente 1x por usuario novo, sem aviso)
$activeSetupPath = "HKLM:\Software\Microsoft\Active Setup\Installed Components"
if (Test-Path $activeSetupPath) {
    Get-ChildItem $activeSetupPath | ForEach-Object {
        $stub = (Get-ItemProperty $_.PSPath).StubPath
        if ($stub -and $stub -notmatch '\\|\.(exe|dll|cmd|bat|vbs|js|ps1)\b') {
            # Ex.: "U" ou "/UserInstall": so argumento interno do Windows, nao aponta para nenhum programa
            Novo-Achado "Registro" "OK" "Active Setup (executa por usuario novo)" $_.PSChildName "$stub (argumento interno, sem programa)" "N/A" ""
        } elseif ($stub) { Analisar-Item -Categoria "Registro" -Origem "Active Setup (executa por usuario novo)" -Nome $_.PSChildName -Comando $stub }
    }
}

# Browser Helper Objects (BHO)
$bhoPath = "HKLM:\Software\Microsoft\Windows\CurrentVersion\Explorer\Browser Helper Objects"
if (Test-Path $bhoPath) {
    Get-ChildItem $bhoPath | ForEach-Object {
        Novo-Achado "Registro" "SUSPEITO" "Browser Helper Object (BHO)" $_.PSChildName "(plugin do Internet Explorer/Explorer)" "N/A" "BHO presente - confira se e um plugin de navegador reconhecido"
    }
}

# AppCertDlls e AppInit_DLLs - DLL injetada em TODO processo que carrega user32/advapi32
$appCertPath = "HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\AppCertDlls"
if (Test-Path $appCertPath) {
    (Get-ItemProperty $appCertPath).PSObject.Properties |
        Where-Object { $_.Name -notin @('PSPath','PSParentPath','PSChildName','PSDrive','PSProvider') } |
        ForEach-Object { Analisar-Item -Categoria "Registro" -Origem "AppCertDlls (injecao global)" -Nome $_.Name -Comando $_.Value -MotivoExtra "AppCertDlls e raramente usado por software legitimo" }
}
$appInitPath = "HKLM:\Software\Microsoft\Windows NT\CurrentVersion\Windows"
if (Test-Path $appInitPath) {
    $ai = Get-ItemProperty -Path $appInitPath
    if ($ai.AppInit_DLLs) { Analisar-Item -Categoria "Registro" -Origem "AppInit_DLLs (injecao global)" -Nome "AppInit_DLLs" -Comando $ai.AppInit_DLLs }
}

# Image File Execution Options (debugger hijack)
$ifeoPath = "HKLM:\Software\Microsoft\Windows NT\CurrentVersion\Image File Execution Options"
if (Test-Path $ifeoPath) {
    Get-ChildItem $ifeoPath | ForEach-Object {
        $debugger = (Get-ItemProperty -Path $_.PSPath -Name "Debugger" -ErrorAction SilentlyContinue).Debugger
        if ($debugger) { Analisar-Item -Categoria "Registro" -Origem "IFEO Debugger (hijack de $($_.PSChildName))" -Nome $_.PSChildName -Comando $debugger -MotivoExtra "IFEO Debugger substitui o programa real ao abrir $($_.PSChildName)" }
    }
}

# LSA Packages (persistencia profunda a nivel de autenticacao)
$lsaPath = "HKLM:\SYSTEM\CurrentControlSet\Control\Lsa"
if (Test-Path $lsaPath) {
    $lsa = Get-ItemProperty $lsaPath
    foreach ($campo in @("Authentication Packages","Notification Packages","Security Packages")) {
        if ($lsa.$campo) {
            Novo-Achado "Registro" "OK" "LSA $campo" $campo ($lsa.$campo -join ", ") "N/A" "Revise manualmente se todos os nomes sao reconhecidos (padrao: msv1_0, kerberos, etc.)"
        }
    }
}

# BootExecute - roda antes do login, nivel kernel
$smPath = "HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager"
if (Test-Path $smPath) {
    $be = (Get-ItemProperty $smPath).BootExecute
    if ($be -and ($be -join " ") -notmatch "^autocheck autochk") {
        Novo-Achado "Registro" "SUSPEITO" "BootExecute (roda antes do login)" "BootExecute" ($be -join " | ") "N/A" "Valor diferente do padrao 'autocheck autochk *' - revise"
    }
}

# Print Monitors
$pmPath = "HKLM:\SYSTEM\CurrentControlSet\Control\Print\Monitors"
if (Test-Path $pmPath) {
    Get-ChildItem $pmPath | ForEach-Object {
        $driver = (Get-ItemProperty $_.PSPath -Name "Driver" -ErrorAction SilentlyContinue).Driver
        if ($driver -and $driver -notmatch "^(localspl|tcpmon|usbmon|WSDMon|APMon|AppMon)\.dll$") {
            Novo-Achado "Registro" "SUSPEITO" "Print Monitor" $_.PSChildName $driver "N/A" "Print Monitor fora da lista padrao do Windows"
        }
    }
}

# ---------- 2. StartupApproved ----------
# Desativar no Gerenciador de Tarefas e uma acao do PROPRIO usuario, entao isso sozinho
# nao e suspeito. Suspeito e o item estar desativado e mesmo assim o programa estar rodando.
Escrever ">>> [2/10] Comparando com o Gerenciador de Tarefas (itens desativados manualmente)..."
$startupApprovedKeys = @(
    "HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run",
    "HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32",
    "HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder",
    "HKLM:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run",
    "HKLM:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32",
    "HKLM:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder"
)
foreach ($chave in $startupApprovedKeys) {
    if (Test-Path $chave) {
        (Get-ItemProperty -Path $chave).PSObject.Properties |
            Where-Object { $_.Name -notin @('PSPath','PSParentPath','PSChildName','PSDrive','PSProvider') } |
            ForEach-Object {
                $bytes = $_.Value
                if ($bytes -and $bytes.Count -gt 0 -and ($bytes[0] -band 0x01) -eq 0) {
                    $cmdRun = $itensRun[$_.Name]
                    $exeRun = if ($cmdRun) { Extrair-CaminhoExe $cmdRun } else { $null }
                    if ($exeRun -and $caminhosRodando.ContainsKey($exeRun.ToLower())) {
                        Novo-Achado "Registro" "SUSPEITO" "StartupApproved (desativado mas rodando)" $_.Name $exeRun "N/A" "Esta DESATIVADO no Gerenciador de Tarefas, mas o programa esta rodando agora. Se voce nao abriu ele na mao, ele tem outro jeito de iniciar sozinho (confira Tarefas Agendadas e Servicos)."
                    } else {
                        Novo-Achado "Registro" "OK" "StartupApproved" $_.Name "(desativado por voce no Gerenciador de Tarefas)" "N/A" ""
                    }
                }
            }
    }
}

# ---------- 3. Pastas de Startup (todos os usuarios) ----------
Escrever ">>> [3/10] Pastas de Inicializacao (Startup) de TODOS os usuarios..."
$wsh = New-Object -ComObject WScript.Shell
$startupComum = [Environment]::GetFolderPath("CommonStartup")
if (-not $startupComum) { $startupComum = Join-Path $env:ProgramData "Microsoft\Windows\Start Menu\Programs\StartUp" }
$pastasStartup = @($startupComum, [Environment]::GetFolderPath("Startup")) | Where-Object { $_ }
# Perfis de usuario: o Windows anota onde fica cada um (nem sempre em C:\Users)
$perfis = @()
Get-ChildItem "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList" -ErrorAction SilentlyContinue | ForEach-Object {
    $img = (Get-ItemProperty -LiteralPath $_.PSPath -ErrorAction SilentlyContinue).ProfileImagePath
    if ($img) { $perfis += [Environment]::ExpandEnvironmentVariables($img) }
}
$raizPerfis = Split-Path $env:USERPROFILE -Parent
if ($raizPerfis) { Get-ChildItem -LiteralPath $raizPerfis -Directory -ErrorAction SilentlyContinue | ForEach-Object { $perfis += $_.FullName } }
foreach ($perfil in ($perfis | ForEach-Object { $_.TrimEnd('\') } | Sort-Object -Unique)) {
    $p = Join-Path $perfil "AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup"
    if (Test-Path -LiteralPath $p -ErrorAction SilentlyContinue) { $pastasStartup += $p }
}
foreach ($pasta in ($pastasStartup | ForEach-Object { $_.TrimEnd('\') } | Sort-Object -Unique)) {
    Get-ChildItem -LiteralPath $pasta -Force -File -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -ne "desktop.ini" } | ForEach-Object {
            $cmd = $_.FullName
            if ($_.Extension -eq ".lnk") {
                # Atalho: analisa o programa que ele abre (antes analisava o .lnk e acusava "sem assinatura")
                try {
                    $atalho = $wsh.CreateShortcut($_.FullName)
                    $cmd = if ($atalho.TargetPath) { ('"' + $atalho.TargetPath + '" ' + $atalho.Arguments).Trim() } else { "" }
                } catch {}
            }
            Analisar-Item -Categoria "Startup" -Origem "Pasta Startup: $pasta" -Nome $_.Name -Comando $cmd
        }
}

# ---------- 4. Tarefas Agendadas (TODAS, sinalizando ocultas de terceiros) ----------
Escrever ">>> [4/10] TODAS as Tarefas Agendadas (sinalizando ocultas)..."
try {
    Get-ScheduledTask | ForEach-Object {
        $acao = $_.Actions | Select-Object -First 1
        $cmd  = if ($acao -and $acao.Execute) { ("`"$($acao.Execute.Trim('"'))`" $($acao.Arguments)").Trim() } else { "" }
        $daMicrosoft = $_.TaskPath -like "\Microsoft\*"
        $extra = @()
        # O Windows esconde muitas tarefas proprias; so tarefa OCULTA de terceiro chama atencao
        if ($_.Settings.Hidden -eq $true -and -not $daMicrosoft) { $extra += "Tarefa de terceiro marcada como OCULTA (nao aparece na interface grafica do Agendador de Tarefas)" }
        $comoSystem = $_.Principal.UserId -in @("SYSTEM","S-1-5-18","NT AUTHORITY\SYSTEM")
        $origem = "Tarefa Agendada [$($_.State)]" + $(if ($comoSystem) { " [roda como SYSTEM]" } else { "" }) + " $($_.TaskPath)"
        Analisar-Item -Categoria "Tarefa Agendada" -Origem $origem -Nome $_.TaskName -Comando $cmd -MotivoExtra $extra
    }
} catch { Escrever "    (nao foi possivel ler o agendador de tarefas)" }

# ---------- 5. Servicos (incluindo DLLs dentro de svchost) ----------
Escrever ">>> [5/10] Servicos do Windows (Automaticos), incluindo DLLs hospedadas..."
try {
    Get-CimInstance Win32_Service -Filter "StartMode='Auto'" | ForEach-Object {
        Analisar-Item -Categoria "Servico" -Origem "Servico (Automatico)" -Nome $_.Name -Comando $_.PathName
        if ($_.PathName -match "svchost\.exe" ) {
            $paramPath = "HKLM:\SYSTEM\CurrentControlSet\Services\$($_.Name)\Parameters"
            $dll = (Get-ItemProperty -Path $paramPath -Name "ServiceDll" -ErrorAction SilentlyContinue).ServiceDll
            if ($dll) { Analisar-Item -Categoria "Servico" -Origem "DLL hospedada em svchost (Servico: $($_.Name))" -Nome "$($_.Name).ServiceDll" -Comando $dll }
        }
    }
} catch { Escrever "    (nao foi possivel listar servicos - rode como Administrador)" }

# ---------- 6. Assinaturas WMI (persistencia "sem arquivo") ----------
Escrever ">>> [6/10] Assinaturas de eventos WMI (persistencia sem arquivo, avancada)..."
try {
    $filtros    = Get-CimInstance -Namespace root/subscription -ClassName __EventFilter -ErrorAction SilentlyContinue
    $consumidores = @()
    foreach ($classe in @("CommandLineEventConsumer","ActiveScriptEventConsumer","NTEventLogEventConsumer","LogFileEventConsumer","SMTPEventConsumer")) {
        $consumidores += Get-CimInstance -Namespace root/subscription -ClassName $classe -ErrorAction SilentlyContinue
    }

    $personalizados = 0
    foreach ($f in @($filtros)) {
        if (-not $f) { continue }
        if ($wmiPadraoWindows -contains $f.Name) {
            Novo-Achado "WMI" "OK" "WMI __EventFilter (padrao do Windows)" $f.Name $f.Query "N/A" ""
        } else {
            $personalizados++
            Novo-Achado "WMI" "SUSPEITO" "WMI __EventFilter" $f.Name $f.Query "N/A" "Filtro de evento WMI encontrado - tecnica classica de persistencia sem arquivo. Softwares de seguranca corporativa podem criar alguns legitimos, mas VALE A PENA revisar cada um."
        }
    }
    foreach ($c in @($consumidores)) {
        if (-not $c) { continue }
        $comandoWmi = if ($c.CommandLineTemplate) { $c.CommandLineTemplate } elseif ($c.ScriptText) { "[Script inline] " + ($c.ScriptText -replace '\s+', ' ') } else { "" }
        if ($wmiPadraoWindows -contains $c.Name) {
            Novo-Achado "WMI" "OK" "WMI EventConsumer (padrao do Windows)" $c.Name $comandoWmi "N/A" ""
        } else {
            $personalizados++
            Novo-Achado "WMI" "SUSPEITO" "WMI EventConsumer ($($c.CimClass.CimClassName))" $c.Name $comandoWmi "N/A" "Consumidor de evento WMI encontrado - executa comando/script quando o filtro dispara, sem deixar rastro em pastas de Startup"
        }
    }
    if ($personalizados -eq 0) {
        Novo-Achado "WMI" "OK" "WMI" "Assinaturas WMI" "Nenhuma assinatura de evento WMI personalizada encontrada" "N/A" ""
    }
} catch { Escrever "    (nao foi possivel consultar WMI - rode como Administrador)" }

# ---------- 7. Processos rodando AGORA (ocultos e mascarados) ----------
Escrever ">>> [7/10] Processos em execucao agora: janelas ocultas e mascaramento de nome..."
try {
    foreach ($proc in $processosAtivos) {
        $caminho = $null
        try { $caminho = $proc.Path } catch {}

        # 7a. Mascaramento: nome de processo protegido rodando de pasta errada
        if ($caminho -and $processosProtegidos.ContainsKey($proc.ProcessName.ToLower() + ".exe")) {
            $pastasValidas = $processosProtegidos[$proc.ProcessName.ToLower() + ".exe"]
            $pastaAtual = Split-Path $caminho -Parent
            $valido = $false
            foreach ($pv in $pastasValidas) { if ($pastaAtual -ieq $pv) { $valido = $true } }
            if (-not $valido) {
                Novo-Achado "Processo em execucao" "SUSPEITO" "Processo ativo (mascaramento)" $proc.ProcessName $caminho "N/A" "ALERTA GRAVE: processo tem o mesmo nome de um processo critico do Windows mas esta rodando de uma pasta diferente da esperada ($($pastasValidas -join ' ou ')). Isso e uma tecnica comum de disfarce de malware."
            }
        }

        # 7b. Processo sem nenhuma janela visivel e fora da lista de conhecidos
        if ($proc.MainWindowHandle -eq 0 -and $proc.ProcessName -notin $processosSemJanelaConhecidos -and $caminho) {
            $sig = Get-InfoAssinatura -CaminhoExe $caminho
            if (-not $sig.Assinado) {
                $motivo = "Roda em segundo plano sem interface visivel, nao e um processo de sistema reconhecido, e NAO possui assinatura digital valida ($($sig.Motivo))"
                $pastaRuim = Esta-EmPastaSuspeita $caminho
                if ($pastaRuim) { $motivo += " | Executando a partir de pasta incomum: $pastaRuim" }
                Novo-Achado "Processo em execucao" "SUSPEITO" "Processo sem janela visivel (PID $($proc.Id))" $proc.ProcessName $caminho $sig.Editor $motivo
            }
        }
    }
} catch { Escrever "    (erro ao listar processos)" }

# ---------- 8. Extensoes de navegador (todos os perfis) ----------
Escrever ">>> [8/10] Extensoes instaladas em navegadores (Chrome / Edge / Brave)..."
$perfisNavegador = @(
    @{ Nome = "Chrome"; Base = "$env:LOCALAPPDATA\Google\Chrome\User Data" }
    @{ Nome = "Edge";   Base = "$env:LOCALAPPDATA\Microsoft\Edge\User Data" }
    @{ Nome = "Brave";  Base = "$env:LOCALAPPDATA\BraveSoftware\Brave-Browser\User Data" }
)
foreach ($nav in $perfisNavegador) {
    if (-not (Test-Path -LiteralPath $nav.Base)) { continue }
    $perfis = Get-ChildItem -LiteralPath $nav.Base -Directory -ErrorAction SilentlyContinue |
              Where-Object { $_.Name -eq "Default" -or $_.Name -like "Profile *" }
    foreach ($perfil in $perfis) {
        $extPath = Join-Path $perfil.FullName "Extensions"
        if (-not (Test-Path -LiteralPath $extPath)) { continue }
        Get-ChildItem -LiteralPath $extPath -Directory -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -match '^[a-p]{32}$' } | ForEach-Object {
                $idExtensao = $_.Name
                $pastaVersao = Get-ChildItem -LiteralPath $_.FullName -Directory -ErrorAction SilentlyContinue |
                               Sort-Object LastWriteTime -Descending | Select-Object -First 1
                $nomeExt = $idExtensao
                $manifest = $null
                if ($pastaVersao) {
                    $manifestPath = Join-Path $pastaVersao.FullName "manifest.json"
                    if (Test-Path -LiteralPath $manifestPath) {
                        try {
                            $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
                            if ($manifest.name -and $manifest.name -notmatch '^__MSG_') { $nomeExt = $manifest.name }
                        } catch {}
                    }
                }
                $origem = "$($nav.Nome) [$($perfil.Name)] - Extensao instalada"
                $daLoja = $manifest -and $manifest.update_url -match 'clients2\.google\.com|edge\.microsoft\.com'
                if ($manifest -and -not $daLoja) {
                    Novo-Achado "Extensao de Navegador" "SUSPEITO" $origem $nomeExt "ID: $idExtensao | update_url: $($manifest.update_url)" "N/A" "NAO veio da loja oficial (instalada manualmente ou por algum programa). Confira se foi voce que instalou."
                } else {
                    Novo-Achado "Extensao de Navegador" "OK" $origem $nomeExt "ID: $idExtensao" "N/A" "Confira se voce reconhece e instalou esta extensao propositalmente"
                }
            }
    }
}

# ---------- 9. Arquivo Hosts (redirecionamentos escondidos) ----------
Escrever ">>> [9/10] Arquivo Hosts e proxy (redirecionamentos de sites)..."
$hostsPath = "$env:WINDIR\System32\drivers\etc\hosts"
if (Test-Path $hostsPath) {
    $linhasHosts = Get-Content $hostsPath | Where-Object {
        $l = $_.Trim()
        $l -and -not $l.StartsWith("#")
    }
    if ($linhasHosts) {
        foreach ($linha in $linhasHosts) {
            Novo-Achado "Hosts / Rede" "SUSPEITO" "Arquivo Hosts - redirecionamento manual" $linha $hostsPath "N/A" "Entrada customizada no arquivo Hosts - redireciona um dominio para outro IP manualmente. Confira se foi voce (ou um programa confiavel, tipo bloqueador de anuncios) quem adicionou."
        }
    } else {
        Novo-Achado "Hosts / Rede" "OK" "Arquivo Hosts" "hosts" "Nenhuma entrada customizada" "N/A" ""
    }
}

# Proxy / WinHTTP (sequestro de trafego)
$inetPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Internet Settings"
if (Test-Path $inetPath) {
    $inet = Get-ItemProperty $inetPath
    if ($inet.ProxyEnable -eq 1 -or $inet.AutoConfigURL) {
        Novo-Achado "Hosts / Rede" "SUSPEITO" "Configuracao de Proxy do sistema" "ProxyEnable/AutoConfigURL" "ProxyServer=$($inet.ProxyServer) | AutoConfigURL=$($inet.AutoConfigURL)" "N/A" "Ha um proxy ou script de auto-configuracao ativo - isso pode ser uma VPN/proxy legitimo que voce configurou, ou trafego sendo redirecionado sem seu conhecimento. Confirme se reconhece essa configuracao."
    }
}
$winhttp = (& netsh.exe winhttp show proxy) -join " "
if ($winhttp -match '(?i)Proxy Server\(s\)\s*:\s*(\S+)' -or $winhttp -match '(?i)Servidor\(es\) proxy\s*:\s*(\S+)') {
    Novo-Achado "Hosts / Rede" "SUSPEITO" "Proxy WinHTTP (usado por servicos do Windows)" "WinHTTP" $matches[1] "N/A" "Ha um proxy WinHTTP configurado - servicos do sistema passam por ele. Confirme se reconhece."
}

# ============================================================
Escrever ">>> [10/10] Gerando relatorio final..."
Escrever ""
Escrever "================================================================" -Cor Cyan
Escrever "  RESUMO" -Cor Cyan
Escrever "================================================================" -Cor Cyan
Escrever "  Total de itens analisados : $($achados.Count)"
Escrever "  Itens marcados como SUSPEITOS : $totalSuspeito" -Cor $(if ($totalSuspeito -gt 0) { "Yellow" } else { "Green" })
if ($totalConfiavel -gt 0) { Escrever "  Itens que voce marcou como CONFIAVEIS : $totalConfiavel (nao contam como suspeitos)" -Cor Green }
Escrever "================================================================" -Cor Cyan
Escrever ""

if ($totalSuspeito -gt 0) {
    Escrever "########## ITENS SUSPEITOS (revise com atencao, por categoria) ##########" -Cor Yellow
    Escrever ""
    $achados | Where-Object { $_.Nivel -eq "SUSPEITO" } | Group-Object Categoria | ForEach-Object {
        Escrever "==== $($_.Name) ====" -Cor Yellow
        foreach ($item in $_.Group) {
            Escrever "-> [$($item.Origem)]"
            Escrever "   Nome    : $($item.Nome)"
            Escrever "   Comando : $($item.Comando)"
            Escrever "   Editor  : $($item.Editor)"
            Escrever "   Motivo  : $($item.Motivos)" -Cor Red
            Escrever ""
        }
    }
} else {
    Escrever "Nenhum item suspeito encontrado em nenhuma das 10 categorias verificadas." -Cor Green
}

if ($totalConfiavel -gt 0) {
    Escrever ""
    Escrever "---------------- ITENS QUE VOCE MARCOU COMO CONFIAVEIS ----------------" -Cor Green
    $achados | Where-Object { $_.Nivel -eq "CONFIAVEL" } | ForEach-Object {
        Escrever "[$($_.Categoria)] $($_.Nome) -> $($_.Comando)" -Cor DarkGray
    }
    Escrever "(o arquivo de cada um nao mudou desde que voce marcou - se mudar, ele volta a aparecer como suspeito)" -Cor DarkGray
}

# Itens desta verificacao para a janela "Programas confiaveis" do painel
if ($SaidaSuspeitos) {
    try {
        $saida = New-Object System.Collections.Generic.List[string]
        $achados | Where-Object { $_.Chave } | ForEach-Object {
            $campos = @($_.Nivel, $_.Chave, $_.Hash, $_.Categoria, $_.Nome, $_.Comando, $_.Motivos) |
                ForEach-Object { ("" + $_) -replace "[`t`r`n]", " " }
            $saida.Add($campos -join "`t")
        }
        $pastaSaidaSusp = Split-Path -Path $SaidaSuspeitos -Parent
        if ($pastaSaidaSusp -and -not (Test-Path -LiteralPath $pastaSaidaSusp)) { New-Item -ItemType Directory -Path $pastaSaidaSusp -Force | Out-Null }
        [IO.File]::WriteAllLines($SaidaSuspeitos, $saida.ToArray(), (New-Object System.Text.UTF8Encoding($true)))
    } catch { }
}

Escrever ""
Escrever "---------------- ITENS CONSIDERADOS NORMAIS (OK) ----------------"
$achados | Where-Object { $_.Nivel -eq "OK" } | ForEach-Object {
    Escrever "[$($_.Categoria) | $($_.Origem)] $($_.Nome) -> $($_.Comando)" -SemConsole
}
Escrever "(lista completa de itens OK salva apenas no arquivo, para nao poluir a tela)"

Escrever ""
Escrever "================================================================" -Cor Cyan
Escrever "  Relatorio completo salvo em:" -Cor Cyan
Escrever "  $arquivoLog" -Cor Cyan
Escrever "================================================================" -Cor Cyan
Escrever ""
Escrever "PROXIMOS PASSOS RECOMENDADOS:"
Escrever "  1. Para qualquer item SUSPEITO, pesquise o nome do arquivo/extensao/tarefa no Google."
Escrever "  2. Preste atencao especial em: WMI, Processo sem janela, Mascaramento e"
Escrever "     linhas de comando de PowerShell/rundll32 - sao as categorias mais"
Escrever "     associadas a malware real."
Escrever "  3. Nao apague nada as cegas - confirme antes que realmente e malicioso."
Escrever "  4. Complementos gratuitos recomendados (Sysinternals/Microsoft):"
Escrever "       - Autoruns   -> visao grafica ainda mais completa de persistencia"
Escrever "       - Process Explorer -> ver arvore de processos e handles em tempo real"
Escrever "       - Microsoft Safety Scanner / Windows Defender Offline -> scan profundo"

} finally {
    $writer.Close()
}

Start-Process notepad.exe -ArgumentList ('"' + $arquivoLog + '"')
