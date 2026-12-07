param(
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$Pasta,
    [switch]$SemSubpastas,
    [switch]$Detalhado
)

# ============================================================
#  ANALISADOR DE ARQUIVOS/PASTAS - analise ESTATICA (nada e executado)
#  Le cada arquivo, procura sinais bons e ruins e gera relatorio.
#  Aceita uma ou varias pastas e/ou arquivos (arraste em cima do .bat).
#  Nao substitui antivirus. Serve como segunda opiniao.
# ============================================================

$ErrorActionPreference = 'SilentlyContinue'

# ---------- entrada: pastas e/ou arquivos ----------
$alvos = @($Pasta | Where-Object { $_ } | ForEach-Object { ($_ + '').Trim().Trim('"').Trim() } | Where-Object { $_ })
if ($alvos.Count -eq 0) {
    $entrada = Read-Host 'Arraste a pasta ou o arquivo aqui e tecle Enter'
    $alvos = @(($entrada + '').Trim().Trim('"').Trim() | Where-Object { $_ })
}

$lista = New-Object System.Collections.Generic.List[object]
foreach ($a in $alvos) {
    if (Test-Path -LiteralPath $a -PathType Container) {
        foreach ($x in @(Get-ChildItem -LiteralPath $a -File -Force -Recurse:(-not $SemSubpastas))) { $lista.Add($x) }
    } elseif (Test-Path -LiteralPath $a -PathType Leaf) {
        $lista.Add((Get-Item -LiteralPath $a -Force))
    } else {
        Write-Host ('Caminho invalido (ignorado): ' + $a) -ForegroundColor Red
    }
}
$arquivos = @($lista | Sort-Object FullName -Unique)
$total = $arquivos.Count
if ($total -eq 0) { Write-Host 'Nenhum arquivo encontrado.' -ForegroundColor Yellow; exit 1 }

# ---------- listas de extensoes ----------
$extExec    = 'exe','dll','sys','scr','com','msi','cpl','ocx','drv'
$extScript  = 'ps1','psm1','bat','cmd','vbs','vbe','js','jse','wsf','hta','reg','lnk','py','sh','url','php','pl','rb','html','htm'
$extLua     = 'lua'
$extOffice  = 'doc','xls','ppt','docm','xlsm','pptm','dotm','xlam'
$extMacro   = 'docm','xlsm','pptm','dotm','xlam'
$extArquivo = 'zip','rar','7z','iso','img','cab','tar','gz'
$extSeguro  = 'jpg','jpeg','png','gif','bmp','webp','ico','svg','mp3','wav','ogg','flac','mp4','mkv','avi','mov','webm',
              'ttf','otf','woff','woff2','txt','md','json','xml','ini','log','csv','docx','xlsx','pptx','yml','yaml','dds','bik'
$extAssinar = 'exe','dll','sys','scr','msi','cpl','ocx','drv','ps1','psm1','vbs','js'

# ---------- regras ----------
# grupos: script, pe (exe/dll), lua (lua/cfg), office, pdf
# Cada padrao aparece em UMA regra so por grupo, para nao somar pontos duas vezes pelo mesmo motivo.
# Obs.: a funcao NAO pode se chamar 'R' - 'r' e alias nativo do Invoke-History e tem prioridade
# sobre funcoes, o que deixava a lista de regras vazia sem nenhum aviso.
function Regra($g, $pat, $pts, $tipo, $desc) {
    [pscustomobject]@{ G = $g; Pat = $pat; Pts = $pts; Tipo = $tipo; Desc = $desc }
}

$regras = @(
    # --- scripts ---
    Regra 'script' 'Invoke-Expression|\biex\s*[\(\$]' 8 'Atencao' 'Executa texto como codigo (Invoke-Expression)'
    Regra 'script' '-e(nc|ncodedcommand)?\s+[A-Za-z0-9+/=]{30,}' 12 'Ruim' 'Comando PowerShell codificado em base64 (esconde o que faz)'
    Regra 'script' 'FromBase64String|certutil.{0,20}-decode' 6 'Atencao' 'Decodifica base64 (pode esconder codigo)'
    Regra 'script' 'DownloadString|DownloadFile|Invoke-WebRequest|Invoke-RestMethod|Start-BitsTransfer|bitsadmin|certutil.{0,30}urlcache|curl\s+-|wget\s' 5 'Atencao' 'Baixa arquivos/dados da internet'
    Regra 'script' 'reg(\.exe)?\s+(add|delete|import)|Set-ItemProperty.{0,60}HK|New-ItemProperty.{0,60}HK' 3 'Atencao' 'Altera o registro do Windows'
    Regra 'script' 'bcdedit|diskpart|format\s+[a-z]:|cipher\s+/w' 8 'Atencao' 'Mexe em boot/discos (bcdedit, diskpart, format)'
    Regra 'script' 'Remove-Item.{0,60}-Recurse|rmdir\s+/s|rd\s+/s|del\s+/[fsq]|erase\s+/' 4 'Atencao' 'Apaga arquivos/pastas'
    Regra 'script' 'taskkill|Stop-Process|net\s+stop|sc(\.exe)?\s+(stop|delete|config)|Stop-Service' 3 'Atencao' 'Encerra processos/servicos'
    Regra 'script' '-w(indowstyle)?\s+hidden|WindowStyle\s+Hidden|vbHide' 8 'Atencao' 'Roda de forma escondida (sem janela)'
    Regra 'script' 'RunAs|requireAdministrator' 3 'Info' 'Pede permissao de administrador'
    Regra 'script' 'cmd(\.exe)?\s+/c|Start-Process|WScript\.Shell|Shell\.Application|ShellExecute' 0 'Info' 'Abre outros programas/comandos'
    Regra 'script' 'eval\(|unescape\(|atob\(|fromCharCode|document\.write\(' 4 'Atencao' 'Codigo dinamico/ofuscado (JavaScript)'
    Regra 'script' 'ActiveXObject|XMLHTTP|ADODB\.Stream' 5 'Atencao' 'Usa ActiveX (baixar/gravar arquivos via script)'
    Regra 'script' 'Get-Clipboard|Add-Type.{0,60}DllImport' 5 'Atencao' 'Usa APIs do Windows direto / area de transferencia'
    Regra 'script' '/dev/tcp/|nc(\.exe)?\s+.{0,30}-e\s|bash\s+-i|mkfifo.{0,40}nc|socket\.socket.{0,200}(subprocess|os\.dup2)' 25 'Ruim' 'Shell reversa (da acesso remoto ao seu PC para outra pessoa)'
    Regra 'script' '(curl|wget).{0,120}\|\s*(ba|z)?sh|IEX\s*\(New-Object|iex.{0,40}(DownloadString|Invoke-WebRequest)' 15 'Ruim' 'Baixa e executa codigo direto da internet'
    Regra 'script' 'eval\s*\(\s*(base64_decode|gzinflate|str_rot13)|shell_exec|passthru|system\s*\(\s*\$_(GET|POST|REQUEST)' 20 'Ruim' 'Web shell / execucao remota de comandos (PHP)'
    Regra 'script' 'crontab|/etc/rc\.local|systemctl\s+enable|LD_PRELOAD' 5 'Atencao' 'Persistencia/alteracao de sistema (Linux)'
    Regra 'script' 'authorized_keys|ssh-rsa' 8 'Atencao' 'Mexe em chaves SSH (acesso remoto)'
    Regra 'script' 'subprocess|os\.system|__import__|exec\s*\(|pickle\.loads' 3 'Atencao' 'Executa comandos/codigo dinamico (Python)'
    Regra 'script' 'attrib\s+\+[hs]' 3 'Atencao' 'Esconde arquivos'
    Regra 'script' 'pynput|keyboard\.on_press|SetWindowsHookEx' 10 'Atencao' 'Captura teclado'
    Regra 'script,pe' 'ImageGrab|screencapture|CopyFromScreen' 6 'Atencao' 'Captura a tela'
    Regra 'script,pe' 'Start Menu\\Programs\\Startup' 6 'Atencao' 'Copia algo para a pasta de inicializacao'
    Regra 'script,pe' 'fodhelper|eventvwr\.exe|ms-settings\\shell' 15 'Ruim' 'Tentativa de burlar o UAC (ganhar admin sem avisar)'
    Regra 'script,pe' 'AmsiScanBuffer|amsiInitFailed' 20 'Ruim' 'Tenta desligar o AMSI (protecao anti-malware)'
    Regra 'script,pe' 'your files (have been|are) encrypted|decrypt.{0,30}(bitcoin|btc)|\.onion' 20 'Ruim' 'Textos tipicos de ransomware / rede Tor'
    Regra 'script,pe' 'VBoxService|VMwareService|vboxguest|SbieDll' 5 'Atencao' 'Detecta maquina virtual/sandbox (anti-analise)'
    Regra 'pe' 'UPX0|UPX1|\.themida|VMProtect|\.vmp0' 5 'Atencao' 'Empacotador/protetor de codigo conhecido'

    # --- script + exe + lua ---
    Regra 'script,pe,lua' 'discord(app)?\.com/api/webhooks|api\.telegram\.org/bot' 20 'Ruim' 'Envia dados para Discord/Telegram (tipico de stealer)'

    # --- script + exe ---
    Regra 'script,pe' 'Set-MpPreference|Add-MpPreference|DisableRealtimeMonitoring|DisableAntiSpyware|Exclusion(Path|Process)' 15 'Ruim' 'Mexe no Windows Defender (exclusoes/desligar)'
    Regra 'script,pe' 'vssadmin.{0,30}delete|wbadmin.{0,30}delete|recoveryenabled.{0,10}no|wevtutil.{0,10}\scl\b' 25 'Ruim' 'Apaga backups/pontos de restauracao/logs (tipico de ransomware)'
    Regra 'script,pe' 'CurrentVersion\\Run|Winlogon\\(Shell|Userinit)|Image File Execution Options' 6 'Atencao' 'Se registra para iniciar junto com o Windows'
    Regra 'script,pe' 'schtasks.{0,15}/create|Register-ScheduledTask' 6 'Atencao' 'Cria tarefa agendada'
    Regra 'script,pe' 'netsh.{0,30}(firewall|advfirewall)' 6 'Atencao' 'Altera regras do firewall'
    Regra 'script,pe' 'xmrig|stratum\+tcp|monero|cryptonight' 25 'Ruim' 'Mineracao de criptomoeda'
    Regra 'script,pe' 'mimikatz|sekurlsa|lsass\.exe' 25 'Ruim' 'Roubo de credenciais do Windows'
    Regra 'script,pe' 'Login Data|logins\.json|wallet\.dat|leveldb|key4\.db' 12 'Ruim' 'Mexe em senhas/carteiras de navegador ou apps'

    # --- executaveis (PE) ---
    Regra 'pe' 'WriteProcessMemory|CreateRemoteThread|VirtualAllocEx|NtUnmapViewOfSection|QueueUserAPC|SetThreadContext' 20 'Ruim' 'Injeta codigo em outros processos'
    Regra 'pe' 'SetWindowsHookEx|GetAsyncKeyState|GetKeyboardState|GetRawInputData' 8 'Atencao' 'Le teclado globalmente (jogos usam, keylogger tambem)'
    Regra 'pe' 'IsDebuggerPresent|CheckRemoteDebuggerPresent|NtQueryInformationProcess' 3 'Atencao' 'Detecta debugger (anti-analise)'
    Regra 'pe' 'AdjustTokenPrivileges|SeDebugPrivilege|SeLoadDriverPrivilege' 6 'Atencao' 'Pede privilegios altos do sistema'
    Regra 'pe' 'CreateService|StartService|NtLoadDriver' 5 'Atencao' 'Instala/inicia servicos ou drivers'
    Regra 'pe' 'ReadProcessMemory|OpenProcess' 3 'Atencao' 'Le memoria de outros processos (trainer, anticheat ou espiao)'
    Regra 'pe' 'GetClipboardData|SetClipboardData' 3 'Atencao' 'Le/altera a area de transferencia'
    Regra 'pe' 'URLDownloadToFile|InternetReadFile' 4 'Atencao' 'Baixa arquivos da internet'
    Regra 'pe' 'DeviceIoControl' 0 'Info' 'Fala direto com drivers/hardware'
    Regra 'pe' 'InternetOpen|WinHttpOpen|WSAStartup|HttpSendRequest|https?://' 0 'Info' 'Acessa a internet'
    Regra 'pe' 'RegSetValue|RegCreateKey' 0 'Info' 'Escreve no registro'
    Regra 'pe' 'CreateProcess|ShellExecute|WinExec' 0 'Info' 'Abre outros programas'
    Regra 'pe' 'CryptEncrypt|BCryptEncrypt|CryptoStream' 0 'Info' 'Usa criptografia'
    Regra 'pe' 'FindFirstFile|FindNextFile' 0 'Info' 'Percorre/le arquivos do disco'

    # --- lua ---
    Regra 'lua' 'assert\s*\(\s*load|loadstring' 12 'Ruim' 'Executa codigo montado em tempo real'
    Regra 'lua' 'os\.execute|io\.popen' 12 'Ruim' 'Executa comandos no sistema'
    Regra 'lua' 'PerformHttpRequest|socket\.http|http\.request' 3 'Atencao' 'Faz requisicao HTTP (pode baixar/enviar dados)'
    Regra 'lua' 'string\.char\s*\(\s*\d+\s*,\s*\d+\s*,' 6 'Atencao' 'Texto ofuscado com string.char'
    Regra 'lua' '(\\x[0-9a-fA-F]{2}){12,}|(\\\d{2,3}){12,}' 8 'Atencao' 'Codigo ofuscado (sequencia longa de bytes)'

    # --- office ---
    Regra 'office' 'AutoOpen|Auto_Open|Document_Open|Workbook_Open' 8 'Atencao' 'Macro que roda ao abrir o arquivo'
    Regra 'office' 'powershell|cmd\.exe|WScript\.Shell|URLDownloadToFile' 12 'Ruim' 'Macro chama PowerShell/CMD/download'

    # --- pdf ---
    Regra 'pdf' '/JavaScript|/JS\b' 6 'Atencao' 'PDF com JavaScript'
    Regra 'pdf' '/Launch' 12 'Ruim' 'PDF tenta abrir programa'
    Regra 'pdf' '/EmbeddedFile' 4 'Atencao' 'PDF com arquivo embutido'
    Regra 'pdf' '/OpenAction' 0 'Info' 'PDF executa acao ao abrir'
)

# Regex pre-compilados uma vez (antes eram recompilados para cada arquivo)
foreach ($r in $regras) {
    $r | Add-Member -NotePropertyName Rx -NotePropertyValue ([regex]::new($r.Pat, 'IgnoreCase', [TimeSpan]::FromSeconds(5)))
    $r | Add-Member -NotePropertyName Grupos -NotePropertyValue ($r.G -split ',')
}

# ---------- funcoes ----------
function Ler-Bytes($path, $max) {
    $fs = [IO.File]::Open($path, 'Open', 'Read', 'ReadWrite')
    try {
        $n = [int][Math]::Min($fs.Length, $max)
        $b = New-Object byte[] $n
        $lido = 0
        while ($lido -lt $n) {
            $r = $fs.Read($b, $lido, $n - $lido)
            if ($r -le 0) { break }
            $lido += $r
        }
        return ,$b
    } finally { $fs.Close() }
}

function Get-Entropia($b) {
    $lim = [Math]::Min($b.Length, 524288)
    if ($lim -eq 0) { return 0 }
    $c = New-Object 'int[]' 256
    for ($i = 0; $i -lt $lim; $i++) { $c[$b[$i]]++ }
    $e = 0.0
    foreach ($k in $c) {
        if ($k -gt 0) { $p = $k / $lim; $e -= $p * [Math]::Log($p, 2) }
    }
    return $e
}

function Nivel($score) {
    if ($score -ge 25) { return 'ALTO' }
    if ($score -ge 8)  { return 'MEDIO' }
    return 'BAIXO'
}

function Cor($n) {
    switch ($n) { 'ALTO' { 'Red' } 'MEDIO' { 'Yellow' } 'ERRO' { 'Magenta' } default { 'Green' } }
}

function Analisar-Zip($path, $ext) {
    $o = @{ Ruins = @(); Atencao = @(); Info = @(); Score = 0 }
    try {
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $zip = [IO.Compression.ZipFile]::OpenRead($path)
        try {
            $perigo = 'exe','scr','bat','cmd','com','vbs','vbe','js','jse','wsf','hta','lnk','ps1','msi','dll','cpl'
            $office = 'docx','xlsx','pptx','docm','xlsm','pptm','dotm','xlam'
            $macroExt = 'docm','xlsm','pptm','dotm','xlam'
            $achados = @(); $duplas = @(); $totalU = [int64]0; $trav = $false; $vba = $false
            foreach ($e in $zip.Entries) {
                $totalU += $e.Length
                $n = $e.FullName
                if ($n -match '(^|[\\/])\.\.([\\/]|$)') { $trav = $true }
                if ($n -match 'vbaProject\.bin$') { $vba = $true }
                if ($n -match '\.(pdf|jpe?g|png|gif|txt|docx?|xlsx?|mp3|mp4)\.(exe|scr|bat|cmd|com|vbs|js|ps1|lnk)$') { $duplas += $n }
                $x = [IO.Path]::GetExtension($n).TrimStart('.').ToLower()
                if ($perigo -contains $x) { $achados += $n }
            }
            $o.Info += ('Contem ' + $zip.Entries.Count + ' itens (so os nomes foram verificados)')
            if ($trav) { $o.Ruins += 'Caminhos com ../ dentro do arquivo (tecnica Zip Slip)'; $o.Score += 15 }
            if ($duplas.Count -gt 0) { $o.Ruins += ('Contem arquivo com dupla extensao enganosa: ' + $duplas[0]); $o.Score += 15 }
            $fl = (Get-Item -LiteralPath $path).Length
            if ($totalU -gt 104857600 -and ($totalU / [Math]::Max(1, $fl)) -gt 200) { $o.Ruins += 'Taxa de compressao absurda (possivel zip bomb)'; $o.Score += 10 }
            if ($office -contains $ext) {
                if ($vba -and ($macroExt -notcontains $ext)) { $o.Ruins += 'Macro VBA escondida em arquivo que nao deveria ter macro'; $o.Score += 15 }
                elseif ($vba) { $o.Atencao += 'Contem codigo de macro VBA'; $o.Score += 3 }
            } elseif ($ext -eq 'zip' -and $achados.Count -gt 0) {
                $lista = ($achados | Select-Object -First 5) -join ', '
                $o.Atencao += ('Contem ' + $achados.Count + ' executavel(is)/script(s): ' + $lista); $o.Score += 5
            }
        } finally { $zip.Dispose() }
    } catch { $o.Info += 'Nao foi possivel abrir como zip (corrompido ou com senha)' }
    return $o
}

# ---------- varredura ----------
$latin1 = [Text.Encoding]::GetEncoding(28591)
$res = New-Object System.Collections.Generic.List[object]
$i = 0

foreach ($f in $arquivos) {
    $i++
    Write-Progress -Activity 'Analisando arquivos' -Status ("$i de $total - " + $f.Name) -PercentComplete ([int]($i * 100 / $total))

    $ext = $f.Extension.TrimStart('.').ToLower()
    $ruins = New-Object System.Collections.Generic.List[string]
    $atencao = New-Object System.Collections.Generic.List[string]
    $info = New-Object System.Collections.Generic.List[string]
    $bons = New-Object System.Collections.Generic.List[string]
    $score = 0
    $assinou = $false
    $tipo = 'Dados/outro'

    # Midia/texto/compactados: le so o comeco (64 KB basta p/ cabecalho). O resto: ate 8 MB.
    $leve = ($extSeguro -contains $ext) -or ($extArquivo -contains $ext)
    try {
        $bytes = Ler-Bytes $f.FullName $(if ($leve) { 64KB } else { 8MB })
    } catch {
        $res.Add([pscustomobject]@{
            Nome = $f.Name; Caminho = $f.FullName; Tipo = 'Nao lido'
            TamanhoKB = [Math]::Round($f.Length / 1KB, 1); Sha256 = ''
            Score = 0; Nivel = 'ERRO'
            Ruins = @(); Atencao = @('Nao foi possivel ler o arquivo (em uso ou sem permissao)'); Info = @(); Bons = @()
        })
        continue
    }
    $isPE = ($bytes.Length -ge 2 -and $bytes[0] -eq 0x4D -and $bytes[1] -eq 0x5A)
    $isELF = ($bytes.Length -ge 4 -and $bytes[0] -eq 0x7F -and $bytes[1] -eq 0x45 -and $bytes[2] -eq 0x4C -and $bytes[3] -eq 0x46)
    # Executavel disfarcado de midia/texto: rele completo para as regras de executavel
    if ($leve -and ($isPE -or $isELF)) { try { $bytes = Ler-Bytes $f.FullName 8MB } catch { } }

    # tipo
    if ($isPE) { $tipo = 'Executavel Windows (PE)' }
    elseif ($isELF) { $tipo = 'Executavel Linux (ELF)' }
    elseif ($extScript -contains $ext) { $tipo = 'Script/atalho' }
    elseif ($extLua -contains $ext) { $tipo = 'Script Lua' }
    elseif ($extOffice -contains $ext) { $tipo = 'Documento Office' }
    elseif ($ext -eq 'pdf') { $tipo = 'PDF' }
    elseif ($extArquivo -contains $ext) { $tipo = 'Arquivo compactado/imagem de disco' }
    elseif ($extSeguro -contains $ext) { $tipo = 'Dados (midia/texto)' }

    # disfarce: executavel com outra extensao
    if ($isPE -and ($extExec -notcontains $ext)) {
        $ruins.Add("E um executavel disfarcado de .$ext"); $score += 25
    }
    # dupla extensao
    if ($f.Name -match '\.(pdf|jpe?g|png|gif|txt|docx?|xlsx?|mp3|mp4|zip|rar)\.(exe|scr|bat|cmd|com|vbs|js|ps1|lnk)$') {
        $ruins.Add('Dupla extensao enganosa (ex.: foto.jpg.exe)'); $score += 20
    }
    # caractere invisivel que inverte o texto do nome (ex.: "fotoexe.jpg" que na verdade e .exe)
    if ($f.Name -match '[‮‭‎‏]') {
        $ruins.Add('Nome usa caractere invisivel que inverte o texto (disfarca a extensao real)'); $score += 25
    }
    # oculto
    if ($f.Attributes -band [IO.FileAttributes]::Hidden) {
        $atencao.Add('Arquivo oculto'); $score += 2
    }
    # fluxos alternativos (NTFS)
    $streams = @(Get-Item -LiteralPath $f.FullName -Stream * -Force)
    foreach ($s in $streams) {
        if ($s.Stream -eq 'Zone.Identifier') {
            $zona = (Get-Content -LiteralPath $f.FullName -Stream Zone.Identifier) -join "`n"
            $origem = [regex]::Match($zona, '(?m)^HostUrl=(.+)$').Groups[1].Value.Trim()
            if ($origem -and $origem -ne 'about:internet') { $info.Add('Baixado da internet. Origem: ' + $origem) }
            else { $info.Add('Marcado pelo Windows como baixado da internet') }
        }
        elseif ($s.Stream -ne ':$DATA') { $ruins.Add("Dados escondidos em fluxo alternativo ($($s.Stream))"); $score += 10 }
    }
    # extensoes especiais
    if ($extMacro -contains $ext) { $atencao.Add('Documento com macros habilitadas'); $score += 5 }
    if (($extArquivo -contains $ext) -and $ext -ne 'zip') { $info.Add('Arquivo compactado: conteudo NAO analisado (extraia numa pasta e rode de novo)') }
    if ($ext -eq 'jar') { $atencao.Add('Programa Java (roda codigo)'); $score += 2 }

    # conteudo de zip / office / jar (so nomes dos itens)
    if ($bytes.Length -ge 2 -and $bytes[0] -eq 0x50 -and $bytes[1] -eq 0x4B -and ('zip','docx','xlsx','pptx','docm','xlsm','pptm','dotm','xlam','jar' -contains $ext)) {
        $zr = Analisar-Zip $f.FullName $ext
        foreach ($x in $zr.Ruins)   { $ruins.Add($x) }
        foreach ($x in $zr.Atencao) { $atencao.Add($x) }
        foreach ($x in $zr.Info)    { $info.Add($x) }
        $score += $zr.Score
    }

    # assinatura digital
    if ($isPE -or ($extAssinar -contains $ext)) {
        $sig = Get-AuthenticodeSignature -LiteralPath $f.FullName
        switch ([string]$sig.Status) {
            'Valid'        { $assinou = $true; $bons.Add('Assinado digitalmente: ' + ($sig.SignerCertificate.Subject -replace ',.*', '')) }
            'NotSigned'    { $info.Add('Sem assinatura digital (comum em programas pequenos/caseiros)') }
            'HashMismatch' { $ruins.Add('Arquivo foi ALTERADO depois de assinado'); $score += 25 }
            'NotTrusted'   { $atencao.Add('Assinatura de fonte nao confiavel'); $score += 5 }
            default        { }
        }
    }

    # entropia (executaveis)
    if ($isPE) {
        $ent = Get-Entropia $bytes
        if ($ent -gt 7.3) { $atencao.Add('Muito compactado/criptografado (pode esconder codigo)'); $score += 8 }
    }

    # grupos de regras
    $grupos = @()
    if ($isPE) { $grupos += 'pe' }
    if ($isELF) { $grupos += 'pe'; $grupos += 'script' }
    if ($extScript -contains $ext) { $grupos += 'script' }
    if ($extLua -contains $ext) { $grupos += 'lua' }
    if ($extOffice -contains $ext) { $grupos += 'office' }
    if ($ext -eq 'pdf') { $grupos += 'pdf' }

    # extensao desconhecida: trata como possivel script/binario
    if ($grupos.Count -eq 0 -and ($extSeguro -notcontains $ext) -and ($extArquivo -notcontains $ext) -and ($ext -ne 'jar') -and ($extMacro -notcontains $ext)) {
        $grupos = @('script', 'pe')
        $info.Add('Extensao desconhecida: analisado como possivel script/programa')
    }

    if ($grupos.Count -gt 0 -and $bytes.Length -gt 0) {
        $txt = $latin1.GetString($bytes)
        $txt = $txt + "`n" + $txt.Replace([string][char]0, '')
        foreach ($r in $regras) {
            $aplica = $false
            foreach ($g in $r.Grupos) { if ($grupos -contains $g) { $aplica = $true; break } }
            if (-not $aplica) { continue }
            $achou = $false
            try { $achou = $r.Rx.IsMatch($txt) } catch { }
            if ($achou) {
                $score += $r.Pts
                switch ($r.Tipo) {
                    'Ruim'    { $ruins.Add($r.Desc) }
                    'Atencao' { $atencao.Add($r.Desc) }
                    default   { $info.Add($r.Desc) }
                }
            }
        }
        $txt = $null
    } elseif ($grupos.Count -eq 0 -and -not $isPE) {
        if ($extSeguro -contains $ext) {
            $cab = $latin1.GetString($bytes, 0, [Math]::Min(4096, $bytes.Length))
            if ($cab -match '(?i)<script|powershell|@echo off|^#!/|WScript\.Shell') {
                $atencao.Add('Tem cara de script/programa apesar da extensao de dados'); $score += 8
            } elseif ($score -eq 0 -and $ruins.Count -eq 0) {
                $bons.Add('Tipo de arquivo de dados (nao executa codigo por si so)')
            }
        }
    }
    $bytes = $null

    if ($assinou) { $score = [Math]::Max(0, $score - 15) }
    $nivel = Nivel $score

    # SHA256 (impressao digital do arquivo) para consultar no VirusTotal.
    # Calculado para todo arquivo suspeito e para qualquer arquivo de ate 200 MB
    # (acima disso so se for suspeito, para nao demorar demais em pastas enormes).
    $hash = ''
    if ($nivel -ne 'BAIXO' -or $f.Length -le 200MB) {
        try { $hash = (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256 -ErrorAction Stop).Hash } catch { $hash = '' }
    }

    $res.Add([pscustomobject]@{
        Nome = $f.Name; Caminho = $f.FullName; Tipo = $tipo
        TamanhoKB = [Math]::Round($f.Length / 1KB, 1); Sha256 = $hash
        Score = $score; Nivel = $nivel
        Ruins = $ruins; Atencao = $atencao; Info = $info; Bons = $bons
    })
}
Write-Progress -Activity 'Analisando arquivos' -Completed

# ---------- segunda opiniao: Windows Defender ----------
# So VERIFICA (-DisableRemediation): nao apaga nem coloca nada em quarentena.
function Achar-MpCmdRun {
    $plataforma = Join-Path $env:ProgramData 'Microsoft\Windows Defender\Platform'
    $c = @(Get-ChildItem -LiteralPath $plataforma -Directory -ErrorAction SilentlyContinue |
        Sort-Object { try { [version]($_.Name -replace '-.*$', '') } catch { [version]'0.0' } } -Descending |
        ForEach-Object { Join-Path $_.FullName 'MpCmdRun.exe' } |
        Where-Object { Test-Path -LiteralPath $_ })
    if ($c.Count -gt 0) { return $c[0] }
    $p = Join-Path $env:ProgramFiles 'Windows Defender\MpCmdRun.exe'
    if (Test-Path -LiteralPath $p) { return $p }
    return $null
}

$defAmeacas = New-Object System.Collections.Generic.List[string]
$defFalhas = 0
$defVerificados = 0
$mp = Achar-MpCmdRun
if ($mp) {
    Write-Host ''
    Write-Host 'Verificando tambem com o Windows Defender (so verifica, nao apaga nada)...' -ForegroundColor Cyan
    foreach ($a in $alvos) {
        if (-not (Test-Path -LiteralPath $a)) { continue }
        $alvoDef = $a
        if ($alvoDef.Length -gt 3) { $alvoDef = $alvoDef.TrimEnd('\') }
        Write-Progress -Activity 'Windows Defender' -Status ('com o Windows Defender: ' + (Split-Path -Path $alvoDef -Leaf)) -PercentComplete 99
        $saida = @(& $mp -Scan -ScanType 3 -File $alvoDef -DisableRemediation 2>&1 | ForEach-Object { '' + $_ })
        $codigo = $LASTEXITCODE
        if ($codigo -eq 0) { $defVerificados++ }
        elseif ($codigo -eq 2) {
            $defVerificados++
            $antes = $defAmeacas.Count
            foreach ($l in $saida) {
                if ($l -match '^\s*Threat\s*:\s*(.+)$') { $defAmeacas.Add($matches[1].Trim() + '  (em ' + $a + ')') }
            }
            if ($defAmeacas.Count -eq $antes) { $defAmeacas.Add('Ameaca encontrada em ' + $a) }
        }
        else { $defFalhas++ }
    }
    Write-Progress -Activity 'Windows Defender' -Completed
}

if (-not $mp) { $defResumo = 'indisponivel' }
elseif ($defAmeacas.Count -gt 0) { $defResumo = '' + $defAmeacas.Count + ' AMEACA(S)' }
elseif ($defVerificados -eq 0) { $defResumo = 'indisponivel' }
elseif ($defFalhas -gt 0) { $defResumo = 'nada encontrado (parte nao verificada)' }
else { $defResumo = 'nada encontrado' }

# ---------- relatorio ----------
$nAlto  = @($res | Where-Object { $_.Nivel -eq 'ALTO' }).Count
$nMedio = @($res | Where-Object { $_.Nivel -eq 'MEDIO' }).Count
$nBaixo = @($res | Where-Object { $_.Nivel -eq 'BAIXO' }).Count
$nErro  = @($res | Where-Object { $_.Nivel -eq 'ERRO' }).Count
$resumo = "Total: $total | ALTO: $nAlto | MEDIO: $nMedio | BAIXO: $nBaixo" + $(if ($nErro) { " | NAO LIDOS: $nErro" } else { '' }) + " | Defender: $defResumo"

$linhas = New-Object System.Collections.Generic.List[string]
$linhas.Add('RELATORIO DE ANALISE - ' + (Get-Date -Format 'dd/MM/yyyy HH:mm'))
foreach ($a in $alvos) { $linhas.Add('Analisado: ' + $a) }
$linhas.Add('Analise estatica: nada foi executado. Nao substitui antivirus.')
$linhas.Add($resumo)
$linhas.Add('')
$linhas.Add('WINDOWS DEFENDER (segunda opiniao, so verificou - nada foi apagado):')
if (-not $mp) { $linhas.Add('   Nao encontrado neste PC.') }
elseif ($defAmeacas.Count -gt 0) { foreach ($x in $defAmeacas) { $linhas.Add('   [AMEACA] ' + $x) } }
elseif ($defVerificados -eq 0) { $linhas.Add('   Nao conseguiu verificar (desligado ou outro antivirus em uso).') }
else {
    $linhas.Add('   Nada encontrado.')
    if ($defFalhas -gt 0) { $linhas.Add('   Obs.: ' + $defFalhas + ' item(ns) nao puderam ser verificados pelo Defender.') }
}
$linhas.Add('')

$ordenado = $res | Sort-Object Score -Descending
foreach ($r in $ordenado) {
    $linhas.Add('[' + $r.Nivel + '] ' + $r.Nome + '  (' + $r.Tipo + ', ' + $r.TamanhoKB + ' KB, pontos: ' + $r.Score + ')')
    $linhas.Add('   Caminho: ' + $r.Caminho)
    foreach ($x in $r.Ruins)   { $linhas.Add('   [RUIM]    ' + $x) }
    foreach ($x in $r.Atencao) { $linhas.Add('   [ATENCAO] ' + $x) }
    foreach ($x in $r.Info)    { $linhas.Add('   [INFO]    ' + $x) }
    foreach ($x in $r.Bons)    { $linhas.Add('   [BOM]     ' + $x) }
    if ($r.Sha256) {
        $linhas.Add('   SHA256: ' + $r.Sha256)
        $linhas.Add('   VirusTotal: https://www.virustotal.com/gui/file/' + $r.Sha256)
    }
    $linhas.Add('')
}

$desktop = [Environment]::GetFolderPath('Desktop')
if (-not $desktop -or -not (Test-Path $desktop)) { $desktop = $env:USERPROFILE }
$arq = Join-Path $desktop ('relatorio-analise-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.txt')
$linhas | Out-File -LiteralPath $arq -Encoding UTF8

# ---------- tela ----------
Write-Host ''
Write-Host '=============== RESULTADO ===============' -ForegroundColor Cyan
foreach ($r in $ordenado) {
    if (-not $Detalhado -and $r.Nivel -eq 'BAIXO' -and $total -gt 40) { continue }
    $cor = Cor $r.Nivel
    Write-Host ('[' + $r.Nivel + '] ' + $r.Nome + '  (' + $r.Tipo + ')') -ForegroundColor $cor
    if ($Detalhado -or $r.Nivel -ne 'BAIXO') {
        foreach ($x in $r.Ruins)   { Write-Host ('    RUIM    ' + $x) -ForegroundColor Red }
        foreach ($x in $r.Atencao) { Write-Host ('    ATENCAO ' + $x) -ForegroundColor Yellow }
        foreach ($x in $r.Info)    { Write-Host ('    INFO    ' + $x) -ForegroundColor Gray }
        foreach ($x in $r.Bons)    { Write-Host ('    BOM     ' + $x) -ForegroundColor Green }
    }
    if ($r.Sha256) { Write-Host ('    SHA256  ' + $r.Sha256) -ForegroundColor DarkGray }
}
if (-not $Detalhado -and $total -gt 40 -and $nBaixo -gt 0) {
    Write-Host ("($nBaixo arquivo(s) BAIXO omitidos da tela - estao no relatorio)") -ForegroundColor DarkGray
}
Write-Host ''
if ($defAmeacas.Count -gt 0) {
    Write-Host 'WINDOWS DEFENDER ENCONTROU:' -ForegroundColor Red
    foreach ($x in $defAmeacas) { Write-Host ('    ' + $x) -ForegroundColor Red }
    Write-Host '    (nada foi apagado: decida voce o que fazer com o arquivo)' -ForegroundColor DarkGray
    Write-Host ''
}
Write-Host $resumo -ForegroundColor Cyan
Write-Host ('Relatorio completo salvo em: ' + $arq) -ForegroundColor Cyan
$comHash = @($res | Where-Object { $_.Sha256 }).Count
if ($comHash -gt 0) {
    Write-Host 'Duvida em algum arquivo? Cole o SHA256 dele (mostrado acima e no relatorio) no virustotal.com - assim voce nao precisa enviar o arquivo.' -ForegroundColor DarkGray
}
if ($nAlto -gt 0 -or $nMedio -gt 0 -or $defAmeacas.Count -gt 0) { Start-Process notepad.exe -ArgumentList ('"' + $arq + '"') }
