<p align="center"><img src="docs/imagens/capa.png" alt="Painel Pulso: manutenção do PC" width="820"></p>

# Painel Pulso

Painel para Windows 10/11 com 4 ferramentas de manutenção, cada uma no seu card com barra de progresso. É um único `.exe`: os scripts vão dentro dele, então não há nada para instalar nem arquivos soltos.

**[Baixar a versão mais recente](../../releases/latest)** · Windows 10 e 11 · grátis e de código aberto

## Como é

Os 4 cards ficam na mesma tela, com o registro do que está acontecendo embaixo.

<p align="center"><img src="docs/imagens/painel.png" alt="Tela principal com os 4 cards" width="820"></p>

Enquanto um card trabalha, a barra mostra o andamento e o botão **Parar** fica à mão. Os outros esperam a vez.

<p align="center"><img src="docs/imagens/rodando.png" alt="Limpeza de cache em andamento" width="820"></p>

Antes de fechar programas ou apagar qualquer coisa, ele pergunta.

<p align="center"><img src="docs/imagens/pergunta.png" alt="Pergunta antes de limpar" width="500"></p>

<sub>Imagens de demonstração: o andamento mostrado é um exemplo.</sub>

## O que cada card faz

| Card | O que faz |
|---|---|
| **Limpar Cache do PC** | Apaga o cache de shaders da placa de vídeo (NVIDIA, AMD, Intel), do DirectX e da Steam. Fecha os launchers e pede confirmação antes de começar. Avisa quando o driver de vídeo mudou desde a última limpeza. Opções: **Só simular** (mostra o que seria apagado, sem apagar) e **Criar ponto de restauração antes**. |
| **Verificar Processos** | Procura itens suspeitos na inicialização, tarefas agendadas, serviços, WMI, processos e extensões do navegador. **Só lê: não muda nada no sistema.** Itens que você conhece podem ser marcados como **confiáveis**: deixam de ser apontados, a não ser que o arquivo deles mude depois. |
| **Análise de Vírus** | Analisa o que você escolher, sem executar nada, aponta sinais suspeitos e confere no Windows Defender. O relatório fica na Área de Trabalho. |
| **Limpar Cache do FiveM** | Acha o FiveM em qualquer disco, fecha o jogo e limpa cache, server-cache, logs e crashes. Mostra as pastas e pergunta antes de apagar. |

Cada card roda sozinho. Não existe um botão "aplicar tudo".

### Para que serve a limpeza de cache

É manutenção, não aumento de FPS:
- **Cache de shaders:** depois de trocar ou atualizar o driver de vídeo, o cache antigo pode causar travadinhas (stutter).
- **Cache do FiveM:** os servidores mudam de mapa e de arquivos, e o cache antigo pode dar problema.

Na primeira partida depois da limpeza é normal ter um pouco de stutter, porque o jogo monta o cache de novo. Isso some em seguida.

## Como usar

1. Baixe o `PainelPulso.exe` na página de [Releases](../../releases).
2. Abra o arquivo. O painel pede permissão de **administrador**, porque precisa fechar processos e ler pastas do sistema.
3. A janela **Sobre** abre sozinha e mostra o que o painel encontrou neste PC: a placa de vídeo e o driver, as pastas de trabalho e a impressão digital (SHA256) do `.exe`.

### "O Windows protegeu o seu computador"

O `.exe` não tem assinatura digital paga, por isso o Windows SmartScreen pode mostrar esse aviso. Clique em **Mais informações → Executar assim mesmo**.

Se preferir não confiar no `.exe` baixado, compile você mesmo a partir do código. As instruções estão abaixo.

### Alertas de antivírus (VirusTotal)

Alguns antivírus que usam análise automática por "inteligência artificial" podem marcar o `.exe` como suspeito. Isso é **falso positivo**: o painel faz coisas que, vistas de fora, parecem com as de um programa malicioso:
- pede administrador;
- roda PowerShell por dentro;
- fecha processos (launchers e o FiveM) e apaga pastas de cache;
- lê pontos de inicialização do Windows e pastas de extensões do navegador, para procurar itens suspeitos.

Todo o código está aqui para quem quiser conferir. Quem preferir pode compilar o próprio `.exe` (veja "Como compilar").

### Conferir se o arquivo é o original

SHA256 do `PainelPulso.exe` da versão atual (**1.5.1**):
```
5A289205BC5E6385A4A990350FB6712C0376251D338289456867CA43E8AD7ECB
```

Para conferir **sem abrir o painel**, rode no PowerShell, na pasta onde o arquivo foi baixado:
```powershell
Get-FileHash .\PainelPulso.exe
```

O mesmo código também aparece na janela **Sobre** do painel e no post de cada [Release](../../releases). Compare:
- **Idêntico:** é exatamente o arquivo publicado.
- **Diferente:** é outra versão do painel ou o arquivo foi modificado.

## Como compilar

Não precisa instalar nada: o compilador C# já vem com o Windows (.NET Framework 4).

1. Baixe o código (botão **Code → Download ZIP**) e extraia.
2. Dê dois cliques em `compilar.bat`.
3. O `PainelPulso.exe` aparece na mesma pasta.

Mudou algum script em `src\scripts` ou o código em `src`? Rode o `compilar.bat` de novo.

## Estrutura

```
src\            código do painel (C#, WinForms)
src\scripts\    os 4 scripts PowerShell que vão dentro do .exe
compilar.bat    gera o PainelPulso.exe
docs\imagens\   imagens deste README
```

## Problemas e diagnóstico

Na janela **Sobre**, o botão **Copiar diagnóstico** copia um texto com o que o painel encontrou no PC: Windows, placas de vídeo, pastas de cache e Defender.

Ao abrir uma [issue](../../issues), cole esse texto. Antes de colar, apague o que não quiser expor: o texto inclui o nome da conta do Windows e caminhos de pastas.

## Aviso

- Use por sua conta e risco (veja a licença). Os cards de limpeza apagam apenas as pastas descritas acima e pedem confirmação antes.
- Este projeto não tem ligação oficial com FiveM/Cfx.re, Rockstar Games, Valve, Microsoft, AMD, NVIDIA ou Intel.

## Licença

[MIT](LICENSE)
