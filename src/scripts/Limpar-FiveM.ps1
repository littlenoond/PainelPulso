param(
    [switch]$ManterGame,
    [switch]$SemConfirmacao
)

$ErrorActionPreference = 'Stop'

function Testar-PastaFiveM($Caminho) {
    if (-not $Caminho) { return $false }

    try {
        $item = Get-Item -LiteralPath $Caminho -Force -ErrorAction Stop
        return (
            $item.PSIsContainer -and
            $item.Name -ieq 'FiveM.app' -and
            -not ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)
        )
    } catch {
        return $false
    }
}

function Adicionar-Instalacao($Lista, $Caminho) {
    if (-not (Testar-PastaFiveM $Caminho)) { return }

    $completo = (Get-Item -LiteralPath $Caminho -Force).FullName.TrimEnd('\')

    if (-not ($Lista | Where-Object { $_ -ieq $completo })) {
        [void]$Lista.Add($completo)
    }
}

function Localizar-FiveM {
    $lista = New-Object System.Collections.ArrayList

    # 1) Processos abertos (sobe e desce uma pasta em cada nivel)
    foreach ($processo in @(Get-Process -Name 'FiveM*', 'CitizenFX*' -ErrorAction SilentlyContinue)) {
        try {
            $dir = [IO.Path]::GetDirectoryName($processo.Path)

            while ($dir) {
                Adicionar-Instalacao $lista $dir
                Adicionar-Instalacao $lista (Join-Path $dir 'FiveM.app')

                $pai = [IO.Path]::GetDirectoryName($dir)
                if (-not $pai -or $pai -eq $dir) { break }
                $dir = $pai
            }
        } catch { }
    }

    # 2) Caminho padrao
    Adicionar-Instalacao $lista (Join-Path $env:LOCALAPPDATA 'FiveM\FiveM.app')

    # 3) Atalhos
    try {
        $shell = New-Object -ComObject WScript.Shell
        $pastas = @(
            [Environment]::GetFolderPath('Desktop'),
            [Environment]::GetFolderPath('CommonDesktopDirectory'),
            [Environment]::GetFolderPath('Programs'),
            [Environment]::GetFolderPath('CommonPrograms')
        )

        foreach ($pasta in $pastas) {
            if (-not $pasta -or -not (Test-Path -LiteralPath $pasta)) {
                continue
            }

            $atalhos = Get-ChildItem -LiteralPath $pasta -Filter 'FiveM*.lnk' `
                -File -Recurse -ErrorAction SilentlyContinue

            foreach ($atalho in @($atalhos)) {
                try {
                    $destino = $shell.CreateShortcut($atalho.FullName).TargetPath
                    if (-not $destino) { continue }

                    $dir = Split-Path -Path $destino -Parent
                    Adicionar-Instalacao $lista $dir
                    Adicionar-Instalacao $lista (Join-Path $dir 'FiveM.app')
                } catch { }
            }
        }
    } catch { }

    # 4) Busca em todos os discos (ate 5 niveis a partir da raiz)
    $discos = @(
        [IO.DriveInfo]::GetDrives() |
            Where-Object {
                $_.IsReady -and
                ($_.DriveType -eq 'Fixed' -or $_.DriveType -eq 'Removable')
            }
    )

    foreach ($disco in $discos) {
        $raiz = $disco.RootDirectory.FullName
        Write-Host ("Procurando FiveM.app em {0} ..." -f $raiz)

        $achados = Get-ChildItem -LiteralPath $raiz -Directory -Filter 'FiveM.app' `
            -Recurse -Depth 4 -Force -ErrorAction SilentlyContinue

        foreach ($achado in @($achados)) {
            Adicionar-Instalacao $lista $achado.FullName
        }
    }

    # 5) Manual
    if ($lista.Count -eq 0) {
        $manual = (Read-Host 'Cole o caminho completo da pasta FiveM.app').Trim().Trim('"')
        Adicionar-Instalacao $lista $manual
    }

    return @($lista)
}

$instalacoes = @(Localizar-FiveM)

if ($instalacoes.Count -eq 0) {
    Write-Host 'Pasta FiveM.app nao encontrada ou invalida. Nenhum arquivo foi apagado.' -ForegroundColor Red
    exit 1
}

$subpastas = @(
    'cache',
    'data\cache',
    'data\server-cache',
    'data\server-cache-priv',
    'logs',
    'crashes'
)

$alvos = New-Object System.Collections.ArrayList

foreach ($app in $instalacoes) {
    foreach ($sub in $subpastas) {
        [void]$alvos.Add(@{
            Nome       = (Join-Path $app $sub)
            Caminho    = (Join-Path $app $sub)
            ManterGame = ($ManterGame -and $sub -eq 'data\cache')
        })
    }
}

Write-Host ''
Write-Host 'Instalacoes encontradas:' -ForegroundColor Cyan
foreach ($app in $instalacoes) { Write-Host (" * {0}" -f $app) }

Write-Host 'Pastas que serao limpas:' -ForegroundColor Yellow
foreach ($alvo in $alvos) {
    Write-Host (" - {0}" -f $alvo.Caminho)
}

if ($ManterGame) {
    Write-Host 'data\cache\game sera preservado.'
}

if (-not $SemConfirmacao) {
    $resposta = Read-Host 'Fechar o FiveM e limpar essas pastas? (S/N)'

    if ($resposta -notmatch '^\s*[sS]\s*$') {
        Write-Host 'Cancelado.'
        exit 0
    }
}

$processos = @(
    Get-Process -ErrorAction Stop |
        Where-Object {
            $_.Name -like 'FiveM*' -or $_.Name -like 'CitizenFX*'
        }
)

foreach ($processo in $processos) {
    try {
        Stop-Process -Id $processo.Id -Force -ErrorAction Stop
    } catch {
        Write-Host ("Nao foi possivel fechar {0}: {1}" -f $processo.Name, $_.Exception.Message) -ForegroundColor Red
        Write-Host 'Feche o FiveM e tente novamente. Nenhum arquivo foi apagado.'
        exit 1
    }
}

if ($processos.Count -gt 0) {
    Start-Sleep -Seconds 2
}

$aindaAberto = @(
    Get-Process -ErrorAction Stop |
        Where-Object {
            $_.Name -like 'FiveM*' -or $_.Name -like 'CitizenFX*'
        }
)

if ($aindaAberto.Count -gt 0) {
    Write-Host 'O FiveM ainda esta aberto. Nenhum arquivo foi apagado.' -ForegroundColor Red
    exit 1
}

$spin = @('|', '/', '-', '\')
$animar = $true

try {
    $null = [Console]::CursorTop
    $null = [Console]::BufferWidth
} catch {
    $animar = $false
}

function Cortar-Texto($Texto) {
    try { $largura = [Console]::BufferWidth - 1 } catch { return $Texto }
    if ($Texto.Length -gt $largura) {
        return $Texto.Substring(0, $largura - 3) + '...'
    }
    return $Texto
}

function Mostrar-Status($Linha, $Texto, $Cor, $Final) {
    if ($script:animar) {
        try {
            $largura = [Console]::BufferWidth - 1
            $Texto = (Cortar-Texto $Texto).PadRight($largura)
            $atual = [Console]::CursorTop

            [Console]::SetCursorPosition(0, $Linha)
            Write-Host $Texto -ForegroundColor $Cor -NoNewline
            [Console]::SetCursorPosition(0, $atual)
            return
        } catch {
            $script:animar = $false
        }
    }

    if ($Final) { Write-Host $Texto -ForegroundColor $Cor }
}

$trabalho = @'
param($Caminho, $ManterGame)

# Apaga um item. Se for atalho de pasta (juncao/link), apaga SO o atalho, nunca o destino.
function Remover-ItemSeguro([string]$Alvo) {
    $i = Get-Item -LiteralPath $Alvo -Force -ErrorAction Stop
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
        try { Remover-ItemSeguro $filho.FullName } catch { if (-not $primeiroErro) { $primeiroErro = $_ } }
    }
    if ($primeiroErro) { throw $primeiroErro }
    if ($i.Attributes -band [IO.FileAttributes]::ReadOnly) { $i.Attributes = $i.Attributes -band (-bnot [IO.FileAttributes]::ReadOnly) }
    [IO.Directory]::Delete($i.FullName, $false)
}

try {
    $itens = @(Get-ChildItem -LiteralPath $Caminho -Force -ErrorAction Stop)

    foreach ($item in $itens) {
        if ($ManterGame -and $item.Name -ieq 'game') { continue }
        Remover-ItemSeguro $item.FullName
    }

    return 'OK'
} catch {
    return $_.Exception.Message
}
'@

Write-Host ''
Write-Host 'Limpando:' -ForegroundColor Cyan

$linhaInicial = 0

if ($animar) {
    foreach ($alvo in $alvos) {
        Write-Host (Cortar-Texto (" [ ESPERA ] {0}" -f $alvo.Nome)) -ForegroundColor DarkGray
    }
    $linhaInicial = [Console]::CursorTop - $alvos.Count
}

$falhou = $false
$ausentes = 0
$erros = New-Object System.Collections.ArrayList

for ($i = 0; $i -lt $alvos.Count; $i++) {
    $alvo = $alvos[$i]
    $linha = $linhaInicial + $i
    $ps = $null

    try {
        if (-not (Test-Path -LiteralPath $alvo.Caminho)) {
            Mostrar-Status $linha (" [AUSENTE ] {0}" -f $alvo.Nome) 'Gray' $true
            $ausentes++
            continue
        }

        $pasta = Get-Item -LiteralPath $alvo.Caminho -Force

        if (
            -not $pasta.PSIsContainer -or
            ($pasta.Attributes -band [IO.FileAttributes]::ReparsePoint)
        ) {
            throw 'O alvo nao e uma pasta comum; limpeza ignorada.'
        }

        # Trava: nenhuma pasta do caminho (ex.: "data") pode ser atalho para outro lugar,
        # e o alvo tem que estar dentro de uma pasta FiveM.app.
        $passo = [IO.Path]::GetDirectoryName($pasta.FullName)
        $dentroDoFiveM = $false
        while ($passo) {
            $p = Get-Item -LiteralPath $passo -Force
            if ($p.Name -ieq 'FiveM.app') { $dentroDoFiveM = $true; break }
            if ($p.Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw 'Uma pasta do caminho aponta para outro lugar; limpeza ignorada.'
            }
            $pai = [IO.Path]::GetDirectoryName($passo)
            if (-not $pai -or $pai -eq $passo) { break }
            $passo = $pai
        }
        if (-not $dentroDoFiveM) { throw 'O alvo nao esta dentro de uma pasta FiveM.app; limpeza ignorada.' }

        $ps = [powershell]::Create()
        [void]$ps.AddScript($trabalho).AddArgument($alvo.Caminho).AddArgument([bool]$alvo.ManterGame)
        $handle = $ps.BeginInvoke()

        $quadro = 0
        while (-not $handle.IsCompleted) {
            $giro = $spin[$quadro % $spin.Count]
            Mostrar-Status $linha (" [   {0}    ] {1}" -f $giro, $alvo.Nome) 'Yellow' $false
            $quadro++
            Start-Sleep -Milliseconds 100
        }

        $saida = @($ps.EndInvoke($handle))
        $resultado = [string]($saida | Select-Object -First 1)

        if ($resultado -ne 'OK') { throw $resultado }

        Mostrar-Status $linha (" [   OK   ] {0}" -f $alvo.Nome) 'Green' $true
    } catch {
        $falhou = $true
        [void]$erros.Add(("{0}: {1}" -f $alvo.Nome, $_.Exception.Message))
        Mostrar-Status $linha (" [  ERRO  ] {0}" -f $alvo.Nome) 'Red' $true
    } finally {
        if ($ps) { $ps.Dispose() }
    }
}

if ($falhou) {
    Write-Host ''
    foreach ($erro in $erros) {
        Write-Host ("[ERRO] {0}" -f $erro) -ForegroundColor Red
    }
    Write-Host 'Limpeza incompleta. Confira os erros acima e tente novamente.' -ForegroundColor Yellow
    exit 1
}

Write-Host ''
if ($ausentes -eq $alvos.Count) {
    Write-Host 'Nada para limpar: as pastas de cache do FiveM ja nao existiam.' -ForegroundColor Cyan
} else {
    Write-Host 'Limpeza concluida.' -ForegroundColor Cyan
}
exit 0
