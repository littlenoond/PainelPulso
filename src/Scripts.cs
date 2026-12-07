// Os 4 scripts do painel: onde ficam, como sao chamados e como o progresso de cada um e medido.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;

namespace PainelPulso
{
    // Le o que o script escreve e transforma em porcentagem + etapa atual.
    public abstract class Rastreador
    {
        public float Percentual;
        public string Etapa = "Iniciando...";
        public bool Cancelou;
        public bool Falhou;
        public string MotivoFalha;
        public string Resumo;
        // Servicos que o script desligou e ainda nao religou (para o painel religar se o script for parado no meio)
        public readonly List<string> ServicosParados = new List<string>();

        public virtual void Linha(string texto) { }
        public virtual void Progresso(int percentual, string status) { }
        public virtual void Pergunta(string texto) { }

        // So anda pra frente e nunca chega a 100 antes do script terminar de verdade.
        protected void Subir(float v)
        {
            if (v > 99f) v = 99f;
            if (v > Percentual) Percentual = v;
        }

        protected static string Limpar(string s)
        {
            s = s.Trim();
            while (s.EndsWith(".")) s = s.Substring(0, s.Length - 1);
            return s.Trim();
        }
    }

    public sealed class RastreadorShaders : Rastreador
    {
        int fase, steamListados, fechados, limpos, linhasFiveM;
        int esperado = 13;
        static readonly Regex servicoParado = new Regex(@"^\[OK\] Servi.o parado: (.+)$");
        static readonly Regex servicoReligado = new Regex(@"^\[OK\] Servi.o religado: (.+)$");

        public override void Linha(string texto)
        {
            string s = texto.Trim();
            if (s.Length == 0) return;

            Match ms = servicoParado.Match(s);
            if (ms.Success && !ServicosParados.Contains(ms.Groups[1].Value.Trim())) ServicosParados.Add(ms.Groups[1].Value.Trim());
            ms = servicoReligado.Match(s);
            if (ms.Success) ServicosParados.Remove(ms.Groups[1].Value.Trim());

            if (s.StartsWith("Pastas de cache encontradas")) { fase = 1; Subir(6); Etapa = "Procurando as pastas de cache"; }
            else if (fase == 1 && s.StartsWith("- Steam - Shader Cache")) steamListados++;
            else if (s.StartsWith("Programas abertos agora")) { fase = 2; Subir(10); Etapa = "Conferindo os programas abertos"; }
            else if (s.StartsWith("Criando ponto de restaura")) { Subir(11); Etapa = "Criando ponto de restauração (pode levar 1 minuto)"; }
            else if (s.StartsWith("Fechando launchers")) { fase = 3; Subir(14); Etapa = "Fechando launchers e painéis de driver"; }
            else if (fase == 3 && s.StartsWith("["))
            {
                fechados++;
                Subir(Math.Min(28f, 14f + fechados * 1.5f));
                Etapa = "Fechando programas: " + s;
            }
            else if (s.StartsWith("Iniciando limpeza dos caches"))
            {
                fase = 4;
                esperado = 12 + Math.Max(1, steamListados);
                Subir(30); Etapa = "Limpando os caches";
            }
            else if (fase == 4 && s.StartsWith("["))
            {
                limpos++;
                int total = Math.Max(esperado, limpos);
                Subir(30f + 55f * limpos / Math.Max(total, limpos + 1));
                Etapa = "Limpando os caches (" + limpos + " de " + total + ")";
            }
            else if (s.StartsWith("Cache do FiveM encontrado")) { fase = 5; Subir(86); Etapa = "Cache do FiveM"; }
            else if (fase == 5 && s.StartsWith("["))
            {
                linhasFiveM++;
                Subir(86f + Math.Min(4, linhasFiveM));
            }
            else if (s.StartsWith("Limpeza conclu"))
            {
                fase = 6; Subir(92); Etapa = "Finalizando";
                int i = s.IndexOf("Total liberado agora:");
                if (i >= 0)
                {
                    string liberado = s.Substring(i + "Total liberado agora:".Length).Trim();
                    Resumo = Regex.IsMatch(liberado, @"^0([,.]0+)?\s") ? "Já estava limpo (nada para apagar)" : "Liberado: " + liberado;
                }
            }
            else if (s.StartsWith("Simula") && s.Contains("conclu")) { fase = 6; Subir(92); Etapa = "Finalizando"; Resumo = "Simulação: nada foi apagado"; }
            else if (s.StartsWith("Log salvo em")) Subir(95);
            else if (s.StartsWith("Religando os servi")) Etapa = "Religando os serviços parados";
            else if (s.StartsWith("Opera") && s.Contains("cancelada pelo usu")) Cancelou = true;
            else if (s.StartsWith("ERRO inesperado")) { Falhou = true; MotivoFalha = s; }
        }

        public override void Pergunta(string texto)
        {
            if (texto.IndexOf("Reiniciar", StringComparison.OrdinalIgnoreCase) >= 0) { Subir(97); Etapa = "Esperando sua resposta sobre reiniciar"; }
            else Etapa = "Esperando sua resposta";
        }
    }

    public sealed class RastreadorVerificacao : Rastreador
    {
        static readonly Regex etapa = new Regex(@"^>>>\s*\[(\d+)/(\d+)\]\s*(.*)$");
        static readonly Regex suspeitos = new Regex(@"Itens marcados como SUSPEITOS\s*:\s*(\d+)");
        static readonly Regex confiaveis = new Regex(@"marcou como CONFIAVEIS\s*:\s*(\d+)");

        public override void Linha(string texto)
        {
            string s = texto.Trim();
            Match m = etapa.Match(s);
            if (m.Success)
            {
                int n = int.Parse(m.Groups[1].Value);
                int t = Math.Max(1, int.Parse(m.Groups[2].Value));
                Subir(2f + 95f * (n - 1) / t);
                Etapa = "Etapa " + n + " de " + t + ": " + Limpar(m.Groups[3].Value);
                return;
            }
            m = confiaveis.Match(s);
            if (m.Success)
            {
                int c = int.Parse(m.Groups[1].Value);
                if (Resumo != null)
                    Resumo = Resumo.Replace(" (relatório aberto", " · " + c + (c == 1 ? " confiável ignorado" : " confiáveis ignorados") + " (relatório aberto");
                return;
            }
            m = suspeitos.Match(s);
            if (m.Success)
            {
                int q = int.Parse(m.Groups[1].Value);
                Resumo = q == 0 ? "Nenhum item suspeito" : (q == 1 ? "1 item suspeito para revisar" : q + " itens suspeitos para revisar");
                Resumo += " (relatório aberto no Bloco de Notas)";
                Subir(97);
            }
        }
    }

    public sealed class RastreadorVirus : Rastreador
    {
        public override void Progresso(int percentual, string status)
        {
            if (percentual >= 0) Subir(percentual * 0.96f);
            if (!string.IsNullOrEmpty(status)) Etapa = "Analisando " + status;
        }

        public override void Linha(string texto)
        {
            string s = texto.Trim();
            if (s.StartsWith("Total:") && s.Contains("ALTO:"))
            {
                Resumo = ResumoAmigavel(s);
                Subir(98);
                Etapa = "Gerando o relatório";
            }
            else if (s.StartsWith("Verificando tambem com o Windows Defender")) { Subir(96); Etapa = "Verificando com o Windows Defender"; }
            else if (s.StartsWith("Nenhum arquivo encontrado")) { Falhou = true; MotivoFalha = "Nenhum arquivo encontrado no que foi escolhido"; }
        }

        static readonly Regex totais = new Regex(@"^Total:\s*(\d+)\s*\|\s*ALTO:\s*(\d+)\s*\|\s*MEDIO:\s*(\d+)");
        static readonly Regex defender = new Regex(@"\|\s*Defender:\s*(.+)$");

        // "Total: 3 | ALTO: 1 | MEDIO: 0 | BAIXO: 2 | Defender: nada encontrado"
        //   -> "3 arquivos · 1 suspeito · Defender: nada encontrado"
        static string ResumoAmigavel(string s)
        {
            Match t = totais.Match(s);
            if (!t.Success) return s;
            int total = int.Parse(t.Groups[1].Value);
            int suspeitos = int.Parse(t.Groups[2].Value) + int.Parse(t.Groups[3].Value);
            string r = total + (total == 1 ? " arquivo" : " arquivos") + " · " +
                (suspeitos == 0 ? "nada suspeito" : suspeitos + (suspeitos == 1 ? " suspeito" : " suspeitos"));
            Match d = defender.Match(s);
            if (d.Success)
            {
                string v = d.Groups[1].Value.Trim();
                if (v.Contains("AMEACA")) v = v.Replace("AMEACA(S)", "ameaça(s)!");
                else if (v.StartsWith("indisponivel")) v = "indisponível";
                else if (v.Contains("parte nao verificada")) v = "nada encontrado (parte não verificada)";
                r += " · Defender: " + v;
            }
            return r;
        }
    }

    public sealed class RastreadorFiveM : Rastreador
    {
        readonly int discos;
        int discoAtual, fase, alvos, feitos;

        public RastreadorFiveM()
        {
            // Mesmo filtro do script: discos fixos e removiveis prontos
            int n = 0;
            try
            {
                foreach (DriveInfo d in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (d.IsReady && (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable)) n++;
                    }
                    catch { }
                }
            }
            catch { }
            discos = Math.Max(1, n);
        }

        public override void Linha(string texto)
        {
            string s = texto.Trim();
            if (s.Length == 0) return;

            if (s.StartsWith("Procurando FiveM.app em"))
            {
                discoAtual++;
                Subir(2f + 33f * (discoAtual - 1) / Math.Max(discos, discoAtual));
                string disco = s.Substring("Procurando FiveM.app em".Length).Replace("...", "").Trim();
                Etapa = "Procurando o FiveM no disco " + disco;
            }
            else if (s.StartsWith("Instalacoes encontradas")) { fase = 1; Subir(36); Etapa = "FiveM encontrado"; }
            else if (s.StartsWith("Pastas que serao limpas")) fase = 2;
            else if (fase == 2 && s.StartsWith("- ")) alvos++;
            else if (s.StartsWith("Limpando:")) { fase = 3; Subir(45); Etapa = "Limpando as pastas"; }
            else if (fase == 3 && s.StartsWith("["))
            {
                feitos++;
                int total = Math.Max(alvos, feitos);
                Subir(45f + 53f * feitos / total);
                Etapa = "Limpando as pastas (" + feitos + " de " + total + ")";
            }
            else if (s.StartsWith("Limpeza concluida")) { Subir(99); Resumo = "Cache do FiveM limpo"; }
            else if (s.StartsWith("Nada para limpar")) { Subir(99); Resumo = "Já estava limpo (as pastas de cache não existiam)"; }
            else if (s == "Cancelado.") Cancelou = true;
            else if (s.StartsWith("Limpeza incompleta")) { Falhou = true; if (MotivoFalha == null) MotivoFalha = "Algumas pastas não foram limpas (veja o registro)"; }
            else if (s.StartsWith("O FiveM ainda esta aberto")) { Falhou = true; MotivoFalha = "O FiveM continuou aberto, nada foi apagado"; }
            else if (s.StartsWith("Nao foi possivel fechar")) { Falhou = true; MotivoFalha = "Não consegui fechar o FiveM, nada foi apagado"; }
            else if (s.StartsWith("Pasta FiveM.app nao encontrada")) { Falhou = true; MotivoFalha = "Pasta do FiveM não encontrada, nada foi apagado"; }
        }

        public override void Pergunta(string texto)
        {
            if (texto.IndexOf("(S/N)", StringComparison.OrdinalIgnoreCase) >= 0) Subir(40);
            Etapa = "Esperando sua resposta";
        }
    }

    public enum ExtraCartao { Nenhum, Simular, EscolherArquivos, Confiaveis }

    public sealed class DefinicaoScript
    {
        public string Id;
        public string Numero;
        public string Categoria;
        public string Titulo;
        public string Descricao;
        public Color Cor;
        public string Icone;       // caractere da fonte Segoe MDL2 Assets
        public string IconeReserva; // se a fonte de icones nao existir
        public string Recurso;      // nome do script embutido no .exe (pasta src\scripts)
        public string TextoBotao;
        public string TextoAbrir;   // botao para abrir o arquivo gerado (null = script nao gera arquivo)
        public ExtraCartao Extra;
        public Func<Rastreador> NovoRastreador;

        public static List<DefinicaoScript> Todos()
        {
            List<DefinicaoScript> l = new List<DefinicaoScript>();

            DefinicaoScript a = new DefinicaoScript();
            a.Id = "shaders";
            a.Numero = "01";
            a.Categoria = "LIMPEZA";
            a.Titulo = "Limpar Cache do PC";
            a.Descricao = "Apaga o cache de shaders da placa de vídeo (NVIDIA, AMD, Intel), do DirectX e da Steam. Fecha os launchers e pede sua confirmação antes de começar.";
            a.Cor = Tema.Rosa;
            a.Icone = "\uE74D";
            a.IconeReserva = "L";
            a.Recurso = "Limpar-CacheShaders.ps1";
            a.TextoBotao = "LIMPAR";
            a.TextoAbrir = "Abrir log";
            a.Extra = ExtraCartao.Simular;
            a.NovoRastreador = delegate { return new RastreadorShaders(); };
            l.Add(a);

            DefinicaoScript b = new DefinicaoScript();
            b.Id = "verificacao";
            b.Numero = "02";
            b.Categoria = "SEGURANÇA";
            b.Titulo = "Verificar Processos";
            b.Descricao = "Procura itens suspeitos na inicialização, tarefas, serviços, WMI, processos e extensões do navegador. Só lê: não muda nada no sistema.";
            b.Cor = Tema.Ciano;
            b.Icone = "\uE9D9";
            b.IconeReserva = "V";
            b.Recurso = "Verificar-Inicializacao.ps1";
            b.TextoBotao = "VERIFICAR";
            b.TextoAbrir = "Abrir relatório";
            b.Extra = ExtraCartao.Confiaveis;
            b.NovoRastreador = delegate { return new RastreadorVerificacao(); };
            l.Add(b);

            DefinicaoScript c = new DefinicaoScript();
            c.Id = "virus";
            c.Numero = "03";
            c.Categoria = "SEGURANÇA";
            c.Titulo = "Análise de Vírus";
            c.Descricao = "Analisa o que você escolher sem executar nada, aponta sinais suspeitos e confere no Windows Defender. Relatório na Área de Trabalho.";
            c.Cor = Tema.Roxo;
            c.Icone = "\uEA18";
            c.IconeReserva = "A";
            c.Recurso = "Analise-Virus.ps1";
            c.TextoBotao = "ANALISAR";
            c.TextoAbrir = "Abrir relatório";
            c.Extra = ExtraCartao.EscolherArquivos;
            c.NovoRastreador = delegate { return new RastreadorVirus(); };
            l.Add(c);

            DefinicaoScript d = new DefinicaoScript();
            d.Id = "fivem";
            d.Numero = "04";
            d.Categoria = "JOGOS";
            d.Titulo = "Limpar Cache do FiveM";
            d.Descricao = "Acha o FiveM em qualquer disco, fecha o jogo e limpa cache, server-cache, logs e crashes. Mostra as pastas e pergunta antes de apagar.";
            d.Cor = Tema.Pessego;
            d.Icone = "\uE7FC";
            d.IconeReserva = "F";
            d.Recurso = "Limpar-FiveM.ps1";
            d.TextoBotao = "LIMPAR";
            d.Extra = ExtraCartao.Nenhum;
            d.NovoRastreador = delegate { return new RastreadorFiveM(); };
            l.Add(d);

            return l;
        }
    }

    // Os scripts vao dentro do .exe. Na hora de rodar, o painel grava uma copia em
    // %LOCALAPPDATA%\PainelPulso\scripts (fora da TEMP, que pode ser limpa no meio da execucao).
    public static class ScriptsEmbutidos
    {
        public static string Pasta
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PainelPulso", "scripts"); }
        }

        public static byte[] Ler(string recurso)
        {
            using (Stream s = typeof(ScriptsEmbutidos).Assembly.GetManifestResourceStream("PainelPulso.scripts." + recurso))
            {
                if (s == null) throw new InvalidOperationException("O script \"" + recurso + "\" não está dentro do .exe. Compile de novo com o compilar.bat.");
                using (MemoryStream ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    return ms.ToArray();
                }
            }
        }

        // Grava o script embutido e devolve o caminho. Sempre regrava, para bater com a versao do .exe.
        public static string Extrair(string recurso)
        {
            byte[] dados = Ler(recurso);
            Directory.CreateDirectory(Pasta);
            string destino = Path.Combine(Pasta, recurso);
            try
            {
                if (!File.Exists(destino) || !Iguais(File.ReadAllBytes(destino), dados))
                    File.WriteAllBytes(destino, dados);
            }
            catch (IOException)
            {
                // Arquivo preso por algum motivo: usa um nome novo
                destino = Path.Combine(Pasta, Path.GetFileNameWithoutExtension(recurso) + "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".ps1");
                File.WriteAllBytes(destino, dados);
            }
            return destino;
        }

        static bool Iguais(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}