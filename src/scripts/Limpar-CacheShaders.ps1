<#
.SYNOPSIS
    Limpeza completa de caches de shaders (NVIDIA, AMD, Intel, DirectX, Steam) para
    evitar conflitos de shaders após updates de driver, Windows Update ou jogos.

.DESCRIPTION
    Este script NÃO mexe em saves, configs, mods ou arquivos de instalação dos jogos.
    Ele limpa exclusivamente pastas de cache de compilação de shaders/GPU, que são
    recriadas automaticamente pelos drivers/jogos na próxima execução (só vai custar
    um pequeno "stutter" de recompilação na primeira vez que abrir cada jogo depois).

    Para garantir uma limpeza 100% completa (sem arquivos "presos" em uso), o script:
      1. Verifica se está rodando como Administrador (e se relança como admin se não estiver).
      2. Fecha launchers, painéis de driver e overlays que costumam travar os arquivos de cache.
      3. Limpa as pastas de cache.
      4. Oferece para reiniciar o Windows no final. Se não reiniciar, religa os serviços
         de driver/launcher que ele mesmo parou.

    Alvos de cache cobertos:
      - NVIDIA: DXCache, GLCache (Local e LocalLow\PerDriverVersion), cache global (NV_Cache)
      - AMD: DxCache, DxcCache, Dx9Cache, GLCache, VkCache
      - Intel: ShaderCache
      - Windows: D3DSCache (cache de shaders DirectX do próprio SO)
      - Steam: steamapps\shadercache de TODAS as bibliotecas (lidas do libraryfolders.vdf)
      (O cache do FiveM NAO e limpo aqui: isso e trabalho do script "Limpar-FiveM.ps1")

    Processos fechados antes da limpeza (se estiverem rodando):
      - Painéis/serviços de driver: NVIDIA (GeForce Experience, container, share, overlay),
        AMD (Radeon Software / Adrenalin), Intel (Graphics Command Center)
      - Steam e launchers: Steam, Epic Games Launcher, Battle.net, EA App/Origin,
        Riot Client, GOG Galaxy, Ubisoft Connect

.PARAMETER DryRun
    Só mostra o que seria fechado/apagado e o tamanho, sem fechar processos nem apagar nada.

.PARAMETER Force
    Pula a confirmação manual antes de fechar processos e apagar os caches.

.EXAMPLE
    .\Limpar-CacheShaders.ps1 -DryRun
    .\Limpar-CacheShaders.ps1
    .\Limpar-CacheShaders.ps1 -Force
#>

[CmdletBinding()]
param(
    [switch]$DryRun,
    [switch]$Force,
    # Cria um ponto de restauração do Windows antes de fechar programas e limpar
    [switch]$PontoRestauracao,
    # Uso interno: marca a cópia já relançada como Admin (não passe manualmente)
    [switch]$Relancado
)

# ===== Auto-relançamento: garante ExecutionPolicy liberada e privilégio de Admin =====
# Fechar processos de driver/launchers e limpar D3DSCache com segurança exige elevação.
# O relançamento acontece só uma vez (marcado por -Relancado), e a janela nova fica
# aberta até o ENTER final - inclusive se der erro no meio.
if (-not $Relancado) {
    $psArgs = @("-ExecutionPolicy", "Bypass", "-NoProfile", "-File", "`"$PSCommandPath`"", "-Relancado")
    if ($DryRun) { $psArgs += "-DryRun" }
    if ($Force)  { $psArgs += "-Force" }

    $principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
    $ehAdmin = $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

    try {
        if ($ehAdmin) {
            Start-Process -FilePath "powershell.exe" -ArgumentList $psArgs -ErrorAction Stop
        } else {
            Start-Process -FilePath "powershell.exe" -ArgumentList $psArgs -Verb RunAs -ErrorAction Stop
        }
    } catch {
        Write-Host "Permissão de Administrador negada (UAC cancelado). Nada foi feito." -ForegroundColor Red
        Read-Host "Pressione ENTER para fechar"
    }
    exit
}

$ErrorActionPreference = 'Continue'
$totalFreedBytes = 0
$totalAgendadoBytes = 0
$temItensAgendados = $false
$servicosParados = New-Object System.Collections.Generic.List[string]
$logEntries = New-Object System.Collections.Generic.List[string]
$timestamp = Get-Date -Format "yyyy-MM-dd_HH-mm-ss"
$pastaLogs = Join-Path $PSScriptRoot "logs"
$logPath = Join-Path $pastaLogs "log-limpeza-shaders_$timestamp.txt"

function Write-Status {
    param(
        [string]$Message,
        [ValidateSet("Info", "Ok", "Warn", "Erro", "Titulo")]
        [string]$Tipo = "Info"
    )
    $cores = @{ Info = "Gray"; Ok = "Green"; Warn = "Yellow"; Erro = "Red"; Titulo = "Cyan" }
    Write-Host $Message -ForegroundColor $cores[$Tipo]
    $logEntries.Add("[$Tipo] $Message")
}

function Get-TamanhoPasta {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { return 0 }
    try {
        $bytes = (Get-ChildItem -LiteralPath $Path -Recurse -Force -File -ErrorAction SilentlyContinue |
                  Measure-Object -Property Length -Sum).Sum
        if ($null -eq $bytes) { return 0 }
        return $bytes
    } catch { return 0 }
}

function Format-Tamanho {
    param([double]$Bytes)
    if ($Bytes -ge 1GB) { return "{0:N2} GB" -f ($Bytes / 1GB) }
    if ($Bytes -ge 1MB) { return "{0:N2} MB" -f ($Bytes / 1MB) }
    if ($Bytes -ge 1KB) { return "{0:N2} KB" -f ($Bytes / 1KB) }
    return "$Bytes bytes"
}

# ===== Suporte a "excluir no próximo reboot" para itens travados (ex: cache em uso pelo DWM/driver) =====
# MoveFileEx com DELAY_UNTIL_REBOOT só precisa de Admin (grava em PendingFileRenameOperations).
Add-Type -Namespace Win32 -Name NativeMethods -MemberDefinition @"
[DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
public static extern bool MoveFileEx(string lpExistingFileName, string lpNewFileName, int dwFlags);
"@

$MOVEFILE_DELAY_UNTIL_REBOOT = 0x4

# ---------- TRAVAS DE SEGURANÇA ----------
# Só estes nomes de pasta podem ser esvaziados. Qualquer outro caminho é recusado,
# mesmo que alguma variável venha vazia ou o registro do Steam esteja errado.
$nomesDeCachePermitidos = @('DXCache', 'GLCache', 'NV_Cache', 'DxcCache', 'Dx9Cache', 'VkCache', 'ShaderCache', 'D3DSCache')

function Testar-AlvoSeguro {
    param([string]$Path)
    if ([string]::IsNullOrWhiteSpace($Path)) { return $false }
    if ($Path -notmatch '^[A-Za-z]:\\') { return $false }           # tem que ser caminho completo (C:\...)
    try { $completo = [IO.Path]::GetFullPath($Path).TrimEnd('\') } catch { return $false }
    $partes = @($completo.Split('\') | Where-Object { $_ })
    if ($partes.Count -lt 3) { return $false }                       # nunca a raiz do disco nem pasta de 1º nível
    if ($nomesDeCachePermitidos -notcontains $partes[-1]) { return $false }
    try {
        $item = Get-Item -LiteralPath $completo -Force -ErrorAction Stop
        if (-not $item.PSIsContainer) { return $false }
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { return $false }  # atalho de pasta (junção): recusa
    } catch { return $false }
    return $true
}

# Lista tudo dentro da pasta, mas NUNCA entra em atalhos de pasta (junções/links),
# para não alcançar arquivos fora do cache.
function Listar-SemAtalhos {
    param([string]$Path)
    foreach ($i in @(Get-ChildItem -LiteralPath $Path -Force -ErrorAction SilentlyContinue)) {
        $i
        if ($i.PSIsContainer -and -not ($i.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            Listar-SemAtalhos -Path $i.FullName
        }
    }
}

# Apaga um item. Se for atalho de pasta (junção/link), apaga SÓ o atalho, nunca o destino.
function Remover-ItemSeguro {
    param([string]$Caminho)
    $i = Get-Item -LiteralPath $Caminho -Force -ErrorAction Stop
    if ($i.Attributes -band [IO.FileAttributes]::ReparsePoint) {
        if ($i.PSIsContainer) { [IO.Directory]::Delete($i.FullName, $false) } else { [IO.File]::Delete($i.FullName) }
        return
    }
    if (-not $i.PSIsContainer) {
        Remove-Item -LiteralPath $i.FullName -Force -ErrorAction Stop
        return
    }
    $primeiroErro = $null
    foreach ($filho in @(Get-ChildItem -LiteralPath $i.FullName -Force -ErrorAction Stop)) {
        try { Remover-ItemSeguro -Caminho $filho.FullName } catch { if (-not $primeiroErro) { $primeiroErro = $_ } }
    }
    if ($primeiroErro) { throw $primeiroErro }
    if ($i.Attributes -band [IO.FileAttributes]::ReadOnly) { $i.Attributes = $i.Attributes -band (-bnot [IO.FileAttributes]::ReadOnly) }
    [IO.Directory]::Delete($i.FullName, $false)   # só apaga se já estiver vazia
}

function Agendar-ItemParaReboot {
    param([string]$Path)
    if (-not (Test-Path -LiteralPath $Path)) { return }

    if ((Get-Item -LiteralPath $Path -Force).PSIsContainer) {
        # Pasta: agenda primeiro os arquivos mais profundos, depois as subpastas de baixo pra cima,
        # e por último a própria pasta (ordem importa para o Windows conseguir esvaziar tudo no boot)
        $todosItens = @(Listar-SemAtalhos -Path $Path)
        $arquivos = $todosItens | Where-Object { -not $_.PSIsContainer }
        $pastas = $todosItens | Where-Object { $_.PSIsContainer } | Sort-Object { $_.FullName.Length } -Descending

        foreach ($f in $arquivos) {
            [Win32.NativeMethods]::MoveFileEx($f.FullName, $null, $MOVEFILE_DELAY_UNTIL_REBOOT) | Out-Null
        }
        foreach ($d in $pastas) {
            [Win32.NativeMethods]::MoveFileEx($d.FullName, $null, $MOVEFILE_DELAY_UNTIL_REBOOT) | Out-Null
        }
        [Win32.NativeMethods]::MoveFileEx($Path, $null, $MOVEFILE_DELAY_UNTIL_REBOOT) | Out-Null
    } else {
        [Win32.NativeMethods]::MoveFileEx($Path, $null, $MOVEFILE_DELAY_UNTIL_REBOOT) | Out-Null
    }
}

function Get-CaminhoSteam {
    try {
        $reg = Get-ItemProperty -Path "HKCU:\Software\Valve\Steam" -ErrorAction Stop
        if ($reg.SteamPath) { return $reg.SteamPath -replace '/', '\' }
    } catch {}
    return $null
}

function Get-BibliotecasSteam {
    param([string]$SteamPath)
    $libs = New-Object System.Collections.Generic.List[string]
    if (-not $SteamPath) { return $libs }
    $libs.Add($SteamPath)
    $vdf = Join-Path $SteamPath "steamapps\libraryfolders.vdf"
    if (Test-Path -LiteralPath $vdf) {
        $conteudo = Get-Content -LiteralPath $vdf -Raw -ErrorAction SilentlyContinue
        foreach ($m in [regex]::Matches($conteudo, '"path"\s+"([^"]+)"')) {
            $p = $m.Groups[1].Value -replace '\\\\', '\'
            if ($libs -notcontains $p) { $libs.Add($p) }
        }
    }
    return $libs
}

# Apaga o conteúdo da pasta e devolve @(bytesLiberados, bytesAgendados, qtdTravados)
function Remover-Conteudo {
    param($Itens)
    $liberado = 0; $agendado = 0; $travados = 0
    foreach ($item in $Itens) {
        $tam = if ($item.PSIsContainer) { Get-TamanhoPasta -Path $item.FullName } else { $item.Length }
        try {
            Remover-ItemSeguro -Caminho $item.FullName
            $liberado += $tam
        } catch {
            # Pode ter apagado parte antes de travar: conta o que realmente saiu
            $resto = if (Test-Path -LiteralPath $item.FullName) { if ($item.PSIsContainer) { Get-TamanhoPasta -Path $item.FullName } else { $tam } } else { 0 }
            $liberado += ($tam - $resto)
            # Item travado (normalmente pelo DWM/driver ainda usando o cache em memória).
            # Agenda a exclusão para o próximo reboot em vez de deixar como "erro".
            Agendar-ItemParaReboot -Path $item.FullName
            $agendado += $resto
            $travados++
            $script:temItensAgendados = $true
        }
    }
    return @($liberado, $agendado, $travados)
}

function Escrever-Resultado {
    param([string]$Nome, $Resultado, [string]$Extra = "")
    $liberado = $Resultado[0]; $agendado = $Resultado[1]; $travados = $Resultado[2]
    $script:totalFreedBytes += $liberado
    $script:totalAgendadoBytes += $agendado
    if ($travados -eq 0) {
        Write-Status "  [OK] $Nome : $(Format-Tamanho $liberado) liberados$Extra" "Ok"
    } else {
        Write-Status "  [OK] $Nome : $(Format-Tamanho $liberado) liberados agora + $(Format-Tamanho $agendado) em $travados item(ns) agendados p/ o próximo reboot$Extra" "Ok"
    }
}

function Limpar-Pasta {
    param(
        [string]$Nome,
        [string]$Path
    )

    if (-not $Path -or -not (Test-Path -LiteralPath $Path)) {
        Write-Status "  [-] $Nome : pasta não encontrada (ignorado)" "Info"
        return
    }

    if (-not (Testar-AlvoSeguro -Path $Path)) {
        Write-Status "  [!] $Nome : caminho recusado pela trava de segurança, nada foi apagado ($Path)" "Warn"
        return
    }

    $tamanho = Get-TamanhoPasta -Path $Path
    if ($tamanho -eq 0) {
        Write-Status "  [-] $Nome : já está vazia" "Info"
        return
    }

    if ($DryRun) {
        Write-Status "  [DRY-RUN] $Nome : $(Format-Tamanho $tamanho) seriam liberados ($Path)" "Warn"
        return
    }

    $itens = @(Get-ChildItem -LiteralPath $Path -Force -ErrorAction SilentlyContinue)
    Escrever-Resultado -Nome $Nome -Resultado (Remover-Conteudo -Itens $itens)
}

# Lista de processos que costumam travar os caches (launchers, painéis de driver, overlays).
# Nomes sem ".exe" (Get-Process não usa extensão).
$processosParaFechar = [ordered]@{
    "NVIDIA"  = @("nvcontainer", "NVDisplay.Container", "nvsphelper64", "NVIDIA Share",
                  "NvBackend", "GfeCon", "NVIDIA GeForce Experience", "nvidia_dlss_indicator", "NVIDIA app")
    "AMD"     = @("RadeonSoftware", "AMDRSServ", "AMDRSSrcExt", "CNext", "CNext.Streaming", "amdow")
    "Intel"   = @("igfxEM", "igfxHK", "igfxTray", "IGCC", "IntelGraphicsCommandCenter",
                  "IntelGraphicsControlPanel")
    "Steam"   = @("steam", "steamwebhelper", "steamservice", "GameOverlayUI")
    "Epic Games"       = @("EpicGamesLauncher", "EpicWebHelper")
    "Battle.net"       = @("Battle.net")
    "EA / Origin"      = @("EADesktop", "EABackgroundService", "Origin", "OriginWebHelperService")
    "Riot Client"      = @("RiotClientServices", "RiotClientUx", "RiotClientUxRender")
    "GOG Galaxy"       = @("GalaxyClient", "GalaxyCommunication", "GalaxyClientService")
    "Ubisoft Connect"  = @("upc", "UbisoftGameLauncher")
}

# Serviços (de driver/launcher, não do Windows) que ficam "vigiando" e reabrem os processos
# sozinhos se só o processo for morto sem parar o serviço por trás.
$servicosParaParar = @(
    "NVDisplay.ContainerLocalSystem",
    "NvContainerLocalSystem",
    "AMD External Events Utility",
    "AMD Crash Defender Service",
    "Steam Client Service",
    "GalaxyClientService"
)

function Parar-ServicosVigilantes {
    foreach ($svc in $servicosParaParar) {
        $s = Get-Service -Name $svc -ErrorAction SilentlyContinue
        if ($s -and $s.Status -eq 'Running') {
            if ($DryRun) {
                Write-Status "  [DRY-RUN] Pararia o serviço: $svc" "Warn"
                continue
            }
            try {
                Stop-Service -Name $svc -Force -ErrorAction Stop
                $servicosParados.Add($svc)
                Write-Status "  [OK] Serviço parado: $svc" "Ok"
            } catch {
                Write-Status "  [!] Não foi possível parar o serviço $svc - $($_.Exception.Message)" "Warn"
            }
        }
    }
}

function Religar-Servicos {
    if ($servicosParados.Count -eq 0) { return }
    Write-Status "Religando os serviços que foram parados..." "Titulo"
    foreach ($svc in $servicosParados) {
        try {
            Start-Service -Name $svc -ErrorAction Stop
            Write-Status "  [OK] Serviço religado: $svc" "Ok"
        } catch {
            Write-Status "  [!] Não foi possível religar $svc (volta sozinho no próximo boot)" "Warn"
        }
    }
}

function Fechar-Processos {
    $totalFechados = 0
    foreach ($grupo in $processosParaFechar.Keys) {
        foreach ($nomeProcesso in $processosParaFechar[$grupo]) {
            $procs = Get-Process -Name $nomeProcesso -ErrorAction SilentlyContinue
            if (-not $procs) { continue }

            if ($DryRun) {
                Write-Status "  [DRY-RUN] Fecharia: $nomeProcesso ($grupo)" "Warn"
                continue
            }

            # Mata com força, a árvore inteira de cada processo, e insiste até 4x - já que
            # o pc vai reiniciar de qualquer forma, aqui é pra garantir sem se preocupar
            # em ser "gentil" com o processo.
            $tentativas = 0
            $aindaAberto = $procs
            do {
                $tentativas++
                foreach ($p in $aindaAberto) {
                    try { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue } catch {}
                }
                & taskkill.exe /F /T /IM "$nomeProcesso.exe" *> $null
                Start-Sleep -Milliseconds 400
                $aindaAberto = Get-Process -Name $nomeProcesso -ErrorAction SilentlyContinue
            } while ($aindaAberto -and $tentativas -lt 4)

            if (-not $aindaAberto) {
                Write-Status "  [OK] Fechado: $nomeProcesso ($grupo)" "Ok"
                $totalFechados++
            } else {
                Write-Status "  [!] $nomeProcesso ($grupo) resistiu a $tentativas tentativas - vai ser finalizado no reboot" "Warn"
            }
        }
    }
    Parar-ServicosVigilantes
    if (-not $DryRun) {
        Start-Sleep -Seconds 1
        Write-Status "  Total de processos fechados: $totalFechados" "Info"
    }
}

function Salvar-Log {
    try {
        if (-not (Test-Path -LiteralPath $pastaLogs)) { New-Item -ItemType Directory -Path $pastaLogs -Force | Out-Null }
        $logEntries | Out-File -LiteralPath $logPath -Encoding UTF8
        # Mantém só os 10 logs mais recentes
        Get-ChildItem -LiteralPath $pastaLogs -Filter "log-limpeza-shaders_*.txt" -File |
            Sort-Object LastWriteTime -Descending | Select-Object -Skip 10 |
            ForEach-Object { Remove-Item -LiteralPath $_.FullName -Force -ErrorAction SilentlyContinue }
        Write-Status ""
        Write-Status "Log salvo em: $logPath" "Info"
    } catch {
        Write-Status "Não foi possível salvar o log: $($_.Exception.Message)" "Warn"
    }
}

# ==================== INÍCIO ====================
try {

Write-Status "==============================================" "Titulo"
Write-Status "  LIMPEZA COMPLETA DE CACHE DE SHADERS / GPU" "Titulo"
Write-Status "==============================================" "Titulo"
Write-Status ""

if ($DryRun) {
    Write-Status "Modo DRY-RUN ativado: nada será fechado ou apagado, só simulado." "Warn"
    Write-Status ""
}

$localLow = Join-Path (Split-Path $env:LOCALAPPDATA -Parent) "LocalLow"

$alvos = [ordered]@{
    "NVIDIA - DirectX Shader Cache"            = "$env:LOCALAPPDATA\NVIDIA\DXCache"
    "NVIDIA - OpenGL Shader Cache"             = "$env:LOCALAPPDATA\NVIDIA\GLCache"
    "NVIDIA - DirectX Cache (por driver)"      = "$localLow\NVIDIA\PerDriverVersion\DXCache"
    "NVIDIA - OpenGL Cache (por driver)"       = "$localLow\NVIDIA\PerDriverVersion\GLCache"
    "NVIDIA - Cache Global (NV_Cache)"         = "$env:ProgramData\NVIDIA Corporation\NV_Cache"
    "AMD - DirectX Cache"                      = "$env:LOCALAPPDATA\AMD\DxCache"
    "AMD - DXC Cache"                          = "$env:LOCALAPPDATA\AMD\DxcCache"
    "AMD - DirectX 9 Cache"                    = "$env:LOCALAPPDATA\AMD\Dx9Cache"
    "AMD - OpenGL Cache"                       = "$env:LOCALAPPDATA\AMD\GLCache"
    "AMD - Vulkan Cache"                       = "$env:LOCALAPPDATA\AMD\VkCache"
    "Intel - Shader Cache"                     = "$env:LOCALAPPDATA\Intel\ShaderCache"
    "Windows - D3DSCache (DirectX)"            = "$env:LOCALAPPDATA\D3DSCache"
}

$steamPath = Get-CaminhoSteam
foreach ($lib in (Get-BibliotecasSteam -SteamPath $steamPath)) {
    $alvos["Steam - Shader Cache ($lib)"] = Join-Path $lib "steamapps\shadercache"
}

# Só lista o que existe nesta máquina (antes listava tudo, inclusive pastas de outras marcas de GPU)
$existentes = @($alvos.Keys | Where-Object { Test-Path -LiteralPath $alvos[$_] })
Write-Status "Pastas de cache encontradas nesta máquina:" "Info"
if ($existentes.Count -eq 0) { Write-Status "  (nenhuma)" "Info" }
foreach ($k in $existentes) { Write-Status "  - $k  [$(Format-Tamanho (Get-TamanhoPasta $alvos[$k]))]" "Info" }
Write-Status ""
$abertos = @($processosParaFechar.Keys | Where-Object {
    $g = $_; @($processosParaFechar[$g] | Where-Object { Get-Process -Name $_ -ErrorAction SilentlyContinue }).Count -gt 0
})
Write-Status "Programas abertos agora que serão fechados antes da limpeza:" "Info"
if ($abertos.Count -eq 0) { Write-Status "  (nenhum)" "Info" }
foreach ($grupo in $abertos) { Write-Status "  - $grupo" "Info" }
Write-Status ""

if (-not $DryRun -and -not $Force) {
    Write-Status "Salve seu progresso em qualquer jogo aberto." "Warn"
    Write-Status "O script vai FECHAR sozinho o Steam, launchers e os painéis de driver" "Warn"
    Write-Status "listados acima para garantir que nenhum cache fique bloqueado." "Warn"
    $resp = Read-Host "Deseja continuar? (S/N)"
    if ($resp -notmatch '^[SsYy]') {
        Write-Status "Operação cancelada pelo usuário." "Erro"
        Read-Host "Pressione ENTER para fechar"
        exit 0
    }
    Write-Status ""
}

if ($PontoRestauracao) {
    if ($DryRun) {
        Write-Status "  [DRY-RUN] Criaria um ponto de restauração do Windows antes de limpar" "Warn"
        Write-Status ""
    } else {
        Write-Status "Criando ponto de restauração do Windows (pode levar 1 minuto)..." "Titulo"
        $pontoOk = $false
        $motivoPonto = ""
        try {
            $inicioPonto = Get-Date
            Checkpoint-Computer -Description "Painel Pulso - antes da limpeza de cache" -RestorePointType MODIFY_SETTINGS -ErrorAction Stop -WarningAction SilentlyContinue
            $ultimoPonto = @(Get-ComputerRestorePoint -ErrorAction Stop | Sort-Object SequenceNumber) | Select-Object -Last 1
            if ($ultimoPonto) {
                $quando = [Management.ManagementDateTimeConverter]::ToDateTime($ultimoPonto.CreationTime)
                if ($quando -ge $inicioPonto.AddMinutes(-2)) {
                    Write-Status "  [OK] Ponto de restauração criado" "Ok"
                    $pontoOk = $true
                } elseif ($quando -ge (Get-Date).AddHours(-24)) {
                    # O Windows só deixa criar 1 ponto a cada 24 h; o de hoje já serve de seguro
                    Write-Status "  [OK] Já existe um ponto de restauração recente ($($quando.ToString('dd/MM HH:mm'))). O Windows só cria 1 por dia, então ele vale como seguro" "Ok"
                    $pontoOk = $true
                }
            }
        } catch {
            $motivoPonto = $_.Exception.Message
        }
        if (-not $pontoOk) {
            Write-Status "  [!] Não foi possível criar o ponto de restauração. A Proteção do Sistema pode estar desligada no disco C:." "Warn"
            if ($motivoPonto) { Write-Status "      Motivo: $motivoPonto" "Warn" }
            $respPonto = Read-Host "Continuar a limpeza mesmo sem ponto de restauração? (S/N)"
            if ($respPonto -notmatch '^\s*[SsYy]') {
                Write-Status "Operação cancelada pelo usuário." "Erro"
                exit 0
            }
        }
        Write-Status ""
    }
}

Write-Status "Fechando launchers e painéis de driver..." "Titulo"
Fechar-Processos
Write-Status ""

Write-Status "Iniciando limpeza dos caches..." "Titulo"
foreach ($nome in $alvos.Keys) {
    Limpar-Pasta -Nome $nome -Path $alvos[$nome]
}

Write-Status ""
Write-Status "==============================================" "Titulo"
if ($DryRun) {
    Write-Status "Simulação concluída. Rode sem -DryRun para fechar e apagar de verdade." "Titulo"
} else {
    Write-Status "Limpeza concluída. Total liberado agora: $(Format-Tamanho $totalFreedBytes)" "Ok"
    if ($totalAgendadoBytes -gt 0) {
        Write-Status "Mais $(Format-Tamanho $totalAgendadoBytes) serão apagados no próximo reboot." "Ok"
    }
    Write-Status "Na próxima vez que abrir cada jogo, os shaders serão recompilados" "Info"
    Write-Status "automaticamente (pode dar uma leve engasgada só na primeira vez)." "Info"
}
Write-Status "==============================================" "Titulo"

Salvar-Log
Write-Status ""

if (-not $DryRun) {
    if ($temItensAgendados) {
        Write-Status "Alguns arquivos de cache estavam em uso (normal - é o DWM/driver da GPU" "Warn"
        Write-Status "renderizando a tela) e foram AGENDADOS para excluir no próximo boot." "Warn"
        Write-Status "Reiniciar agora é necessário para essa exclusão acontecer de fato." "Warn"
    } else {
        Write-Status "Para garantir 100% que nenhum resquício de cache ou serviço de GPU" "Warn"
        Write-Status "fique pendente em memória, o ideal é reiniciar o Windows agora." "Warn"
    }
    $respReiniciar = Read-Host "Reiniciar o computador agora? (S/N)"
    if ($respReiniciar -match '^[SsYy]') {
        Write-Status "Reiniciando..." "Erro"
        Add-Type -AssemblyName System.Windows.Forms | Out-Null
        [void][System.Windows.Forms.MessageBox]::Show(
            "BYE BYE",
            "Limpeza de Cache de Shaders",
            [System.Windows.Forms.MessageBoxButtons]::OK,
            [System.Windows.Forms.MessageBoxIcon]::Information
        )
        Restart-Computer -Force
        exit 0
    } else {
        # Sem reboot: devolve os serviços de driver/launcher ao estado em que estavam
        Religar-Servicos
        Write-Status "OK, reinicie manualmente quando puder para finalizar o processo." "Info"
    }
}

} catch {
    Write-Status "" "Erro"
    Write-Status "ERRO inesperado: $($_.Exception.Message)" "Erro"
    Write-Status "Linha: $($_.InvocationInfo.ScriptLineNumber)" "Erro"
    Religar-Servicos
    Salvar-Log
}

Read-Host "Pressione ENTER para fechar"
