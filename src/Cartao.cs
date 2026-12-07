// Um cartao por script: botao proprio, barra de progresso propria e registro proprio.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace PainelPulso
{
    public struct LinhaLog
    {
        public string Texto;
        public Color Cor;
        public LinhaLog(string texto, Color cor) { Texto = texto; Cor = cor; }
    }

    public enum EstadoCartao { Pronto, Rodando, Concluido, Erro, Cancelado, SemScript }

    public sealed class Cartao : ControleDesenhado, IScriptSink
    {
        public readonly DefinicaoScript Def;
        public string Caminho; // null = script embutido no .exe
        public readonly List<LinhaLog> Linhas = new List<LinhaLog>();
        public readonly List<string> Arquivos = new List<string>();
#if TESTE
        public Queue<string> RespostasAutomaticas; // so para teste automatico
#endif

        public event EventHandler Selecionado;
        public event EventHandler RodandoMudou;
        public event EventHandler PerguntaAberta;
        public event Action<Cartao, LinhaLog> NovaLinha;
        public event EventHandler RegistroZerado;

        readonly BarraNeon barra = new BarraNeon();
        readonly BotaoNeon botao = new BotaoNeon();
        readonly BotaoNeon botaoParar = new BotaoNeon();
        readonly BotaoNeon botaoRegistro = new BotaoNeon();
        readonly BotaoNeon botaoAbrir = new BotaoNeon();
        CaixaNeon caixaSimular;
        CaixaNeon caixaRestauro;
        BotaoNeon botaoArquivo, botaoPasta, botaoLimparSelecao;
        BotaoNeon botaoConfiaveis;
        readonly System.Windows.Forms.Timer relogio = new System.Windows.Forms.Timer();
        readonly List<string> contexto = new List<string>();
        static readonly Regex caminhoArquivo = new Regex(@"[A-Za-z]:\\[^""<>|?*\r\n]*?\.(txt|log)\b", RegexOptions.IgnoreCase);

        EstadoCartao estado = EstadoCartao.Pronto;
        bool selecionado, sobre, arrastandoArquivo, esperandoResposta;
        Rastreador rastreador;
        ScriptRun execucao;
        DateTime inicio;
        TimeSpan duracao;
        string textoStatus = "Pronto para usar";
        string textoStatusBloqueio;
        string ultimoErro;
        string arquivoGerado;
        RegistroExecucao ultimaExecucao;
        string avisoDriver;   // so no cartao de shaders: driver de video mudou desde a ultima limpeza
        bool simulando;

        readonly Font fCategoria, fTitulo, fDescricao, fStatus, fPercentual, fIcone, fNumero, fPequena;
        readonly bool temIcone;

        public Cartao(DefinicaoScript def, string caminho)
        {
            Def = def;
            Caminho = caminho;
            BackColor = Tema.Cartao;
            AllowDrop = def.Extra == ExtraCartao.EscolherArquivos;

            fCategoria = Tema.FonteSemi(7.5f);
            fTitulo = Tema.FonteSemi(13.5f);
            fDescricao = Tema.Fonte(9f, FontStyle.Regular);
            fStatus = Tema.Fonte(9f, FontStyle.Regular);
            fPercentual = Tema.FonteSemi(13f);
            fIcone = Tema.FonteIcone(15f);
            fNumero = Tema.FonteSemi(30f);
            fPequena = Tema.Fonte(8.5f, FontStyle.Regular);
            temIcone = Tema.TemFonteIcone();

            barra.Cor = def.Cor;
            barra.BackColor = Tema.Cartao;
            Controls.Add(barra);

            botao.Text = def.TextoBotao;
            botao.Cor = def.Cor;
            botao.BackColor = Tema.Cartao;
            botao.Click += delegate { BotaoPrincipal(); };
            Controls.Add(botao);

            botaoParar.Text = "PARAR";
            botaoParar.Cor = Tema.Erro;
            botaoParar.Preenchido = false;
            botaoParar.BackColor = Tema.Cartao;
            botaoParar.Visible = false;
            botaoParar.Click += delegate { PedirParada(); };
            Controls.Add(botaoParar);

            botaoRegistro.Text = "Ver registro";
            botaoRegistro.Cor = Tema.TextoSuave;
            botaoRegistro.Preenchido = false;
            botaoRegistro.BackColor = Tema.Cartao;
            botaoRegistro.Font = Tema.Fonte(9f, FontStyle.Regular);
            botaoRegistro.Click += delegate { Selecionar(); };
            Controls.Add(botaoRegistro);

            botaoAbrir.Text = def.TextoAbrir ?? "Abrir";
            botaoAbrir.Cor = def.Cor;
            botaoAbrir.Preenchido = false;
            botaoAbrir.BackColor = Tema.Cartao;
            botaoAbrir.Font = Tema.Fonte(9f, FontStyle.Regular);
            botaoAbrir.Visible = false;
            botaoAbrir.Click += delegate { AbrirArquivoGerado(); };
            Controls.Add(botaoAbrir);

            if (def.Extra == ExtraCartao.Simular)
            {
                caixaSimular = new CaixaNeon();
                caixaSimular.Text = "Só simular (não apaga nada)";
                caixaSimular.Cor = def.Cor;
                caixaSimular.BackColor = Tema.Cartao;
                Controls.Add(caixaSimular);

                caixaRestauro = new CaixaNeon();
                caixaRestauro.Text = "Criar ponto de restauração antes";
                caixaRestauro.Cor = def.Cor;
                caixaRestauro.BackColor = Tema.Cartao;
                Controls.Add(caixaRestauro);
            }
            else if (def.Extra == ExtraCartao.Confiaveis)
            {
                botaoConfiaveis = NovoBotaoPequeno("Programas confiáveis...");
                botaoConfiaveis.Click += delegate { AbrirConfiaveis(); };
                AtualizarBotaoConfiaveis();
            }
            else if (def.Extra == ExtraCartao.EscolherArquivos)
            {
                botaoArquivo = NovoBotaoPequeno("Arquivos...");
                botaoArquivo.Click += delegate { EscolherArquivos(); };
                botaoPasta = NovoBotaoPequeno("Pasta...");
                botaoPasta.Click += delegate { EscolherPasta(); };
                botaoLimparSelecao = NovoBotaoPequeno("✕");
                botaoLimparSelecao.Visible = false;
                botaoLimparSelecao.Click += delegate { DefinirArquivos(new string[0]); };
            }

            relogio.Interval = 120;
            relogio.Tick += delegate { AtualizarStatusRodando(); };

            if (def.Id == "shaders") ConferirDriver();

            Cursor = Cursors.Default;
            VerificarScript();
        }

        void AtualizarBotaoConfiaveis()
        {
            if (botaoConfiaveis == null) return;
            int n = ListaConfiaveis.Quantidade;
            botaoConfiaveis.Text = n == 0 ? "Programas confiáveis..." : "Programas confiáveis (" + n + ")...";
            PerformLayout();
            Invalidate();
        }

        void AbrirConfiaveis()
        {
            if (estado == EstadoCartao.Rodando) return;
            if (JanelaConfiaveis.Mostrar(FindForm(), Def.Cor))
            {
                AtualizarBotaoConfiaveis();
                AdicionarLinha("Lista de programas confiáveis salva (" + ListaConfiaveis.Quantidade + " item(ns)). Vale a partir da próxima verificação.", Def.Cor);
            }
        }

        BotaoNeon NovoBotaoPequeno(string texto)
        {
            BotaoNeon b = new BotaoNeon();
            b.Text = texto;
            b.Cor = Def.Cor;
            b.Preenchido = false;
            b.BackColor = Tema.Cartao;
            b.Font = Tema.FonteSemi(8.5f);
            Controls.Add(b);
            return b;
        }

        public EstadoCartao Estado { get { return estado; } }
        public bool Rodando { get { return estado == EstadoCartao.Rodando; } }
        public bool EsperandoResposta { get { return esperandoResposta; } }
        public float Percentual { get { return barra.Valor; } }
        public bool EstaSelecionado { get { return selecionado; } set { selecionado = value; Invalidate(); } }

        // ---------- layout ----------
        public static int AlturaBase { get { return 254; } }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int m = Tema.S(22);
            int w = Width;
            int yExtra = Tema.S(116);
            if (caixaSimular != null)
            {
                int metade = (w - 2 * m) / 2;
                caixaSimular.SetBounds(m, yExtra, metade - Tema.S(8), Tema.S(24));
                if (caixaRestauro != null) caixaRestauro.SetBounds(m + metade, yExtra, w - 2 * m - metade, Tema.S(24));
            }
            if (botaoConfiaveis != null)
            {
                int lc = TextRenderer.MeasureText(botaoConfiaveis.Text, botaoConfiaveis.Font).Width + Tema.S(30);
                botaoConfiaveis.SetBounds(m, yExtra - Tema.S(2), lc, Tema.S(28));
            }
            if (botaoArquivo != null && botaoPasta != null && botaoLimparSelecao != null)
            {
                botaoArquivo.SetBounds(m, yExtra - Tema.S(2), Tema.S(96), Tema.S(28));
                botaoPasta.SetBounds(botaoArquivo.Right + Tema.S(8), yExtra - Tema.S(2), Tema.S(80), Tema.S(28));
                botaoLimparSelecao.SetBounds(w - m - Tema.S(28), yExtra - Tema.S(2), Tema.S(28), Tema.S(28));
            }
            barra.SetBounds(m - Tema.S(4), Tema.S(146), w - 2 * m - Tema.S(52), Tema.S(22));
            int hb = Tema.S(36);
            int yb = Height - Tema.S(20) - hb;
            botao.SetBounds(w - m - Tema.S(132), yb, Tema.S(132), hb);
            botaoParar.SetBounds(botao.Left - Tema.S(10) - Tema.S(96), yb, Tema.S(96), hb);
            botaoRegistro.SetBounds(m - Tema.S(4), yb, Tema.S(112), hb);
            botaoAbrir.SetBounds(botaoRegistro.Right + Tema.S(8), yb, Tema.S(132), hb);
        }

        // ---------- desenho ----------
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Tema.Qualidade(g);
            Control pai = Parent;
            using (SolidBrush b = new SolidBrush(pai != null ? pai.BackColor : Tema.Fundo)) g.FillRectangle(b, ClientRectangle);

            float raio = Tema.Sf(16);
            RectangleF r = new RectangleF(Tema.Sf(1), Tema.Sf(1), Width - Tema.Sf(2), Height - Tema.Sf(2));
            Color cor = Def.Cor;

            using (GraphicsPath p = Tema.Arredondado(r, raio))
            {
                using (LinearGradientBrush b = new LinearGradientBrush(r, Tema.Misturar(Tema.Cartao, cor, 0.07f), Tema.Cartao, LinearGradientMode.ForwardDiagonal))
                    g.FillPath(b, p);

                Color borda = Tema.CartaoBorda;
                float esp = Tema.Sf(1.2f);
                if (estado == EstadoCartao.Rodando || selecionado || arrastandoArquivo) { borda = Tema.ComAlfa(cor, 210); esp = Tema.Sf(1.6f); }
                else if (sobre) borda = Tema.ComAlfa(cor, 120);
                using (Pen pen = new Pen(borda, esp)) g.DrawPath(pen, p);
            }

            // faixa de cor no topo
            Region clipAntigo = g.Clip;
            using (GraphicsPath p = Tema.Arredondado(r, raio))
            {
                g.SetClip(p, CombineMode.Intersect);
                using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(0, 0, Width, Tema.Sf(4)), cor, Tema.ComAlfa(cor, 0), LinearGradientMode.Horizontal))
                    g.FillRectangle(b, 0, 0, Width, Tema.Sf(4));
            }
            g.Clip = clipAntigo;

            float m = Tema.Sf(22);

            // numero grande e apagado no canto
            TextRenderer.DrawText(g, Def.Numero, fNumero, new Rectangle(0, Tema.S(8), Width - Tema.S(18), Tema.S(50)),
                Tema.ComAlfa(Tema.Misturar(Tema.Cartao, cor, 0.22f), 255), TextFormatFlags.Right | TextFormatFlags.Top | TextFormatFlags.NoPadding);

            // icone com brilho
            float lado = Tema.Sf(44);
            RectangleF ri = new RectangleF(m, Tema.Sf(22), lado, lado);
            Tema.Brilho(g, ri, Tema.Sf(12), cor, 3, 140);
            using (GraphicsPath p = Tema.Arredondado(ri, Tema.Sf(12)))
            {
                using (SolidBrush b = new SolidBrush(Tema.ComAlfa(cor, 38))) g.FillPath(b, p);
                using (Pen pen = new Pen(Tema.ComAlfa(cor, 200), Tema.Sf(1.3f))) g.DrawPath(pen, p);
            }
            TextRenderer.DrawText(g, temIcone ? Def.Icone : Def.IconeReserva, temIcone ? fIcone : fTitulo, Rectangle.Round(ri), cor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

            // categoria + titulo
            float xt = ri.Right + Tema.Sf(14);
            Tema.TextoEspacado(g, Def.Numero + "  ·  " + Def.Categoria, fCategoria, cor, xt, Tema.Sf(23), Tema.Sf(1.6f));
            TextRenderer.DrawText(g, Def.Titulo, fTitulo, new Point((int)xt - Tema.S(2), Tema.S(38)), Tema.Texto, TextFormatFlags.NoPrefix);

            // descricao (2 linhas)
            Rectangle rd = new Rectangle((int)m, Tema.S(74), Width - (int)(2 * m), Tema.S(40));
            TextRenderer.DrawText(g, Def.Descricao, fDescricao, rd, Tema.TextoSuave,
                TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

            // selecao de arquivos do cartao de virus
            if (botaoArquivo != null)
            {
                int x0 = botaoPasta.Right + Tema.S(12);
                int x1 = botaoLimparSelecao.Visible ? botaoLimparSelecao.Left - Tema.S(8) : Width - (int)m;
                Rectangle ra = new Rectangle(x0, botaoArquivo.Top, Math.Max(10, x1 - x0), botaoArquivo.Height);
                string txt;
                Color c;
                if (Arquivos.Count == 0) { txt = "ou arraste arquivos/pastas para este cartão"; c = Tema.TextoApagado; }
                else if (Arquivos.Count == 1) { txt = NomeCurto(Arquivos[0]); c = Tema.Texto; }
                else { txt = Arquivos.Count + " itens: " + NomeCurto(Arquivos[0]) + ", " + NomeCurto(Arquivos[1]) + (Arquivos.Count > 2 ? "..." : ""); c = Tema.Texto; }
                TextRenderer.DrawText(g, txt, fPequena, ra, c, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }

            // porcentagem ao lado da barra
            string pct = ((int)Math.Floor(barra.Valor)).ToString() + "%";
            Color corPct = Def.Cor;
            if (estado == EstadoCartao.Concluido) corPct = Tema.Ciano;
            else if (estado == EstadoCartao.Erro) corPct = Tema.Erro;
            else if (estado == EstadoCartao.Cancelado) corPct = Tema.Pessego;
            else if (estado == EstadoCartao.Pronto || estado == EstadoCartao.SemScript) corPct = Tema.TextoApagado;
            Rectangle rp = new Rectangle(barra.Right, barra.Top - Tema.S(4), Width - (int)m - barra.Right, barra.Height + Tema.S(8));
            TextRenderer.DrawText(g, pct, fPercentual, rp, corPct, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            // linha de status: bolinha + texto
            float yS = barra.Bottom + Tema.Sf(6);
            Color corPonto = CorDoEstado();
            if (estado == EstadoCartao.Pronto && textoStatusBloqueio == null && ultimaExecucao != null) corPonto = Tema.ComAlfa(CorDe(ultimaExecucao.Estado), 150);
            bool destacarAviso = estado == EstadoCartao.Pronto && textoStatusBloqueio == null && avisoDriver != null;
            if (destacarAviso) corPonto = Tema.Pessego;
            float d = Tema.Sf(8);
            RectangleF rb = new RectangleF(m, yS + Tema.Sf(5), d, d);
            if (estado == EstadoCartao.Rodando)
            {
                float pulso = (float)((Math.Sin(DateTime.Now.TimeOfDay.TotalMilliseconds / 180.0) + 1) / 2);
                Color cp = esperandoResposta ? Tema.Pessego : corPonto;
                using (SolidBrush b = new SolidBrush(Tema.ComAlfa(cp, (int)(50 + 70 * pulso))))
                    g.FillEllipse(b, RectangleF.Inflate(rb, Tema.Sf(3), Tema.Sf(3)));
            }
            using (SolidBrush b = new SolidBrush(corPonto)) g.FillEllipse(b, rb);
            Rectangle rs = new Rectangle((int)(rb.Right + Tema.Sf(8)), (int)yS, Width - (int)(rb.Right + Tema.Sf(8) + m), Tema.S(20));
            string st = textoStatusBloqueio ?? textoStatus;
            TextRenderer.DrawText(g, st, fStatus, rs, destacarAviso ? Tema.Pessego : ((estado == EstadoCartao.Pronto || textoStatusBloqueio != null) ? Tema.TextoSuave : Tema.Misturar(corPonto, Tema.Texto, 0.35f)),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }

        static Color CorDe(EstadoCartao e)
        {
            switch (e)
            {
                case EstadoCartao.Concluido: return Tema.Ciano;
                case EstadoCartao.Erro: return Tema.Erro;
                case EstadoCartao.SemScript: return Tema.Erro;
                case EstadoCartao.Cancelado: return Tema.Pessego;
                default: return Tema.TextoApagado;
            }
        }

        Color CorDoEstado()
        {
            return estado == EstadoCartao.Rodando ? Def.Cor : CorDe(estado);
        }

        static string NomeCurto(string caminho)
        {
            string n = Path.GetFileName(caminho.TrimEnd('\\'));
            return string.IsNullOrEmpty(n) ? caminho : n;
        }

        // ---------- interacao ----------
        protected override void OnMouseEnter(EventArgs e) { sobre = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { sobre = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { Selecionar(); base.OnMouseDown(e); }

        public void Selecionar()
        {
            if (Selecionado != null) Selecionado(this, EventArgs.Empty);
        }

        // Atalho Enter: faz o mesmo que clicar no botao principal (se ele estiver liberado).
        public void Acionar()
        {
            if (botao.Enabled && botao.Visible) BotaoPrincipal();
        }

        protected override void OnDragEnter(DragEventArgs e)
        {
            base.OnDragEnter(e);
            if (estado != EstadoCartao.Rodando && e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Copy;
                arrastandoArquivo = true;
                Invalidate();
            }
            else e.Effect = DragDropEffects.None;
        }

        protected override void OnDragLeave(EventArgs e)
        {
            base.OnDragLeave(e);
            arrastandoArquivo = false;
            Invalidate();
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            arrastandoArquivo = false;
            string[] itens = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (itens != null && estado != EstadoCartao.Rodando) DefinirArquivos(itens);
            Invalidate();
        }

        public void DefinirArquivos(IEnumerable<string> itens)
        {
            Arquivos.Clear();
            foreach (string i in itens)
                if (!string.IsNullOrEmpty(i) && !Arquivos.Contains(i)) Arquivos.Add(i);
            if (botaoLimparSelecao != null) botaoLimparSelecao.Visible = Arquivos.Count > 0;
            if (estado == EstadoCartao.Pronto) textoStatus = TextoPronto();
            Invalidate();
        }

        void EscolherArquivos()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "Escolha os arquivos para analisar";
                d.Multiselect = true;
                d.Filter = "Todos os arquivos (*.*)|*.*";
                d.CheckFileExists = true;
                if (d.ShowDialog(FindForm()) == DialogResult.OK) DefinirArquivos(d.FileNames);
            }
        }

        void EscolherPasta()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = "Escolha a pasta para analisar (as subpastas entram junto)";
                d.ShowNewFolderButton = false;
                if (d.ShowDialog(FindForm()) == DialogResult.OK) DefinirArquivos(new string[] { d.SelectedPath });
            }
        }

        // ---------- relatorio / log gerado ----------
        void AtualizarBotaoAbrir()
        {
            bool mostrar = Def.TextoAbrir != null && estado != EstadoCartao.Rodando && arquivoGerado != null && File.Exists(arquivoGerado);
            botaoAbrir.Visible = mostrar;
        }

        void AbrirArquivoGerado()
        {
            if (arquivoGerado == null || !File.Exists(arquivoGerado))
            {
                JanelaNeon.Avisar(FindForm(), Def.Cor, Def.Titulo, "O arquivo não existe mais:\n\n" + (arquivoGerado ?? "(nenhum)"));
                arquivoGerado = null;
                AtualizarBotaoAbrir();
                return;
            }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("notepad.exe", "\"" + arquivoGerado + "\"");
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                JanelaNeon.Avisar(FindForm(), Tema.Erro, Def.Titulo, "Não consegui abrir o arquivo:\n\n" + ex.Message);
            }
        }

        // ---------- ultima execucao ----------
        public void CarregarHistorico(RegistroExecucao r)
        {
            ultimaExecucao = r;
            if (r != null && r.Arquivo != null && File.Exists(r.Arquivo)) arquivoGerado = r.Arquivo;
            if (estado == EstadoCartao.Pronto) textoStatus = TextoPronto();
            AtualizarBotaoAbrir();
            Invalidate();
        }

        // Compara o driver de video de agora com o da ultima limpeza de cache.
        // Na primeira vez so anota o driver atual (nao ha com o que comparar).
        void ConferirDriver()
        {
            string atual = DriverVideo.Atual();
            if (atual == null) return;
            string ultimo = DriverVideo.UltimaLimpeza();
            if (string.IsNullOrEmpty(ultimo)) { DriverVideo.RegistrarLimpeza(atual); return; }
            if (!string.Equals(ultimo, atual, StringComparison.OrdinalIgnoreCase))
            {
                string novas = DriverVideo.VersoesNovas(ultimo);
                avisoDriver = novas != null
                    ? "Driver de vídeo novo (" + novas + "): recomendado limpar o cache"
                    : "Driver de vídeo mudou desde a última limpeza: recomendado limpar o cache";
            }
        }

        string TextoPronto()
        {
            if (avisoDriver != null) return avisoDriver;
            if (Def.Extra == ExtraCartao.EscolherArquivos && Arquivos.Count > 0) return "Pronto para analisar";
            string baseTexto = (Def.Extra == ExtraCartao.EscolherArquivos) ? "Escolha arquivos ou uma pasta" : "Pronto para usar";
            if (ultimaExecucao == null) return Def.Extra == ExtraCartao.EscolherArquivos ? "Escolha arquivos ou uma pasta para analisar" : baseTexto;
            return "Última vez: " + Historico.Quando(ultimaExecucao.Quando) + " · " + ultimaExecucao.Mensagem;
        }

        // Confere se o script esta dentro do .exe (ou, no teste, se o arquivo indicado existe).
        bool ScriptDisponivel()
        {
            if (Caminho != null) return File.Exists(Caminho);
            try { ScriptsEmbutidos.Ler(Def.Recurso); return true; }
            catch { return false; }
        }

        public void VerificarScript()
        {
            if (estado == EstadoCartao.Rodando) return;
            if (!ScriptDisponivel())
            {
                estado = EstadoCartao.SemScript;
                textoStatus = "Este script não está dentro do .exe. Compile de novo com o compilar.bat";
                botao.Enabled = false;
            }
            else
            {
                if (estado == EstadoCartao.SemScript) estado = EstadoCartao.Pronto;
                botao.Text = Def.TextoBotao;
                if (estado == EstadoCartao.Pronto) textoStatus = TextoPronto();
            }
            AtualizarBotaoAbrir();
            Invalidate();
        }

        void BotaoPrincipal()
        {
            Selecionar();
            if (estado == EstadoCartao.Rodando || estado == EstadoCartao.SemScript) return;
            if (Def.Extra == ExtraCartao.EscolherArquivos && Arquivos.Count == 0)
            {
                JanelaNeon.Avisar(FindForm(), Def.Cor, Def.Titulo, "Escolha primeiro o que analisar: clique em \"Arquivos...\" ou \"Pasta...\", ou arraste os itens para o cartão.");
                return;
            }
            Iniciar();
        }

        void PedirParada()
        {
            if (estado != EstadoCartao.Rodando || execucao == null) return;
            bool parar = JanelaNeon.Perguntar(FindForm(), Tema.Erro, "Parar \"" + Def.Titulo + "\"?",
                "O script vai ser interrompido no meio do que estiver fazendo. O que já foi feito não é desfeito.\n\nSe ele já tinha desligado serviços de driver ou da Steam, o painel liga eles de novo na hora. Programas que ele fechou (Steam, launchers) não são reabertos.",
                "Parar agora", "Continuar");
            if (parar && estado == EstadoCartao.Rodando && execucao != null)
            {
                textoStatus = "Parando...";
                botaoParar.Enabled = false;
                execucao.Stop();
                Invalidate();
            }
        }

        // Usado ao fechar o painel com o script rodando: para e religa os servicos na hora.
        public void PararAoFechar()
        {
            if (execucao != null) execucao.Stop();
            if (rastreador != null)
            {
                foreach (string s in rastreador.ServicosParados.ToArray()) Servicos.Religar(s);
                rastreador.ServicosParados.Clear();
            }
        }

        // Enquanto um script roda, os outros cartoes ficam travados (um script por vez).
        public void DefinirBloqueado(bool bloqueado)
        {
            bool livre = !bloqueado && estado != EstadoCartao.Rodando && estado != EstadoCartao.SemScript;
            botao.Enabled = livre;
            if (botaoArquivo != null) { botaoArquivo.Enabled = livre; botaoPasta.Enabled = livre; botaoLimparSelecao.Enabled = livre; }
            if (caixaSimular != null) caixaSimular.Enabled = livre;
            if (caixaRestauro != null) caixaRestauro.Enabled = livre;
            if (botaoConfiaveis != null) botaoConfiaveis.Enabled = livre;
            if (bloqueado && estado != EstadoCartao.Rodando && estado != EstadoCartao.SemScript)
                textoStatusBloqueio = "Aguarde: outro script está rodando";
            else textoStatusBloqueio = null;
            Invalidate();
        }

        // ---------- execucao ----------
        public void Iniciar()
        {
            if (estado == EstadoCartao.Rodando || estado == EstadoCartao.SemScript) return;

            string caminho = Caminho;
            if (caminho == null)
            {
                try { caminho = ScriptsEmbutidos.Extrair(Def.Recurso); }
                catch (Exception ex)
                {
                    JanelaNeon.Avisar(FindForm(), Tema.Erro, Def.Titulo, "Não consegui preparar o script para rodar:\n\n" + ex.Message);
                    return;
                }
            }

            Dictionary<string, object> parametros = new Dictionary<string, object>();
            if (Def.Id == "shaders")
            {
                // O painel ja roda como Administrador: -Relancado evita que o script abra outra janela.
                parametros["Relancado"] = true;
                if (caixaSimular != null && caixaSimular.Marcado) parametros["DryRun"] = true;
                if (caixaRestauro != null && caixaRestauro.Marcado) parametros["PontoRestauracao"] = true;
            }
            else if (Def.Extra == ExtraCartao.Confiaveis)
            {
                parametros["Confiaveis"] = ListaConfiaveis.ArquivoLista;
                parametros["SaidaSuspeitos"] = ListaConfiaveis.ArquivoUltima;
            }
            else if (Def.Extra == ExtraCartao.EscolherArquivos)
            {
                parametros["Pasta"] = Arquivos.ToArray();
            }

            simulando = parametros.ContainsKey("DryRun");
            Linhas.Clear();
            contexto.Clear();
            ultimoErro = null;
            arquivoGerado = null;
            esperandoResposta = false;
            if (RegistroZerado != null) RegistroZerado(this, EventArgs.Empty);

            rastreador = Def.NovoRastreador();
            estado = EstadoCartao.Rodando;
            inicio = DateTime.Now;
            barra.Zerar();
            barra.MudarEstado(EstadoBarra.Rodando);
            barra.Definir(1);
            botao.Text = "RODANDO...";
            botao.Enabled = false;
            botaoAbrir.Visible = false;
            botaoParar.Visible = true;
            botaoParar.Enabled = true;
            if (caixaSimular != null) caixaSimular.Enabled = false;
            if (caixaRestauro != null) caixaRestauro.Enabled = false;
            if (botaoConfiaveis != null) botaoConfiaveis.Enabled = false;
            if (botaoArquivo != null) { botaoArquivo.Enabled = false; botaoPasta.Enabled = false; botaoLimparSelecao.Enabled = false; }
            AdicionarLinha("▶ " + Def.Titulo + (parametros.ContainsKey("DryRun") ? " (simulação)" : "") + " — iniciado às " + inicio.ToString("HH:mm:ss"), Def.Cor);
            AdicionarLinha("  Script: " + caminho, Tema.TextoApagado);
            if (Def.Extra == ExtraCartao.EscolherArquivos)
                foreach (string a in Arquivos) AdicionarLinha("  Item: " + a, Tema.TextoApagado);
            AdicionarLinha("", Tema.Texto);
            AtualizarStatusRodando();
            relogio.Start();
            if (RodandoMudou != null) RodandoMudou(this, EventArgs.Empty);

            execucao = new ScriptRun();
            ScriptRun run = execucao;
            Thread t = new Thread(delegate()
            {
                ScriptResult r;
                try { r = run.Run(caminho, parametros, this); }
                catch (Exception ex) { r = new ScriptResult(); r.FatalError = ex.Message; }
                try { BeginInvoke(new Action<ScriptResult>(Finalizar), r); } catch { }
            });
            t.IsBackground = true;
            t.Name = "Script " + Def.Id;
            t.Start();
        }

        void AtualizarStatusRodando()
        {
            if (estado != EstadoCartao.Rodando) return;
            TimeSpan dt = DateTime.Now - inicio;
            string etapa = rastreador != null ? rastreador.Etapa : "";
            if (textoStatus != "Parando..." && !textoStatus.StartsWith("Religando"))
                textoStatus = "Rodando · " + Tempo(dt) + " · " + etapa;
            Invalidate();
        }

        static string Tempo(TimeSpan t)
        {
            if (t.TotalHours >= 1) return ((int)t.TotalHours).ToString("00") + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00");
            return t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00");
        }

        // Chamado quando o script termina (na thread da interface).
        void Finalizar(ScriptResult r)
        {
            botaoParar.Visible = false;
            execucao = null;
            esperandoResposta = false;

            // Script parado no meio: liga de novo os servicos que ele tinha desligado.
            bool interrompido = r.Stopped || r.FatalError != null;
            if (interrompido && rastreador != null && rastreador.ServicosParados.Count > 0)
            {
                string[] servicos = rastreador.ServicosParados.ToArray();
                rastreador.ServicosParados.Clear();
                textoStatus = "Religando os serviços que o script desligou...";
                AdicionarLinha("", Tema.Texto);
                AdicionarLinha("Religando os serviços que o script tinha desligado...", Tema.Roxo);
                Invalidate();
                Thread t = new Thread(delegate()
                {
                    foreach (string s in servicos)
                    {
                        string res = Servicos.Religar(s);
                        string linha = "  " + s + ": " + res;
                        Color cor = res == "religado" || res == "já estava ligado" ? Tema.Ciano : Tema.Pessego;
                        try { BeginInvoke(new Action<string, Color>(AdicionarLinha), linha, cor); } catch { }
                    }
                    try { BeginInvoke(new Action<ScriptResult>(ConcluirFinalizacao), r); } catch { }
                });
                t.IsBackground = true;
                t.Start();
                return;
            }
            ConcluirFinalizacao(r);
        }

        void ConcluirFinalizacao(ScriptResult r)
        {
            relogio.Stop();
            duracao = DateTime.Now - inicio;

            string mensagem;
            if (r.Stopped)
            {
                estado = EstadoCartao.Cancelado;
                mensagem = "Parado por você após " + Tempo(duracao);
            }
            else if (r.FatalError != null)
            {
                estado = EstadoCartao.Erro;
                mensagem = "Erro: " + r.FatalError;
            }
            else if (rastreador.Cancelou)
            {
                estado = EstadoCartao.Cancelado;
                mensagem = "Cancelado: você respondeu Não, nada foi feito";
            }
            else if (rastreador.Falhou || r.ExitCode != 0)
            {
                estado = EstadoCartao.Erro;
                string motivo = rastreador.MotivoFalha ?? ultimoErro;
                mensagem = "Terminou com problema" + (motivo != null ? ": " + motivo : " (código " + r.ExitCode + ")");
            }
            else
            {
                estado = EstadoCartao.Concluido;
                mensagem = "Concluído em " + Tempo(duracao) + (rastreador.Resumo != null ? " · " + rastreador.Resumo : "");
            }

            if (estado == EstadoCartao.Concluido)
            {
                barra.Definir(100);
                barra.MudarEstado(EstadoBarra.Concluida);
            }
            else barra.MudarEstado(estado == EstadoCartao.Erro ? EstadoBarra.Erro : EstadoBarra.Cancelada);

            textoStatus = mensagem;
            botao.Text = Def.TextoBotao;
            botao.Enabled = true;
            AdicionarLinha("", Tema.Texto);
            string marca = estado == EstadoCartao.Concluido ? "✔ " : (estado == EstadoCartao.Erro ? "✖ " : "■ ");
            AdicionarLinha(marca + mensagem, CorDoEstado());

            RegistroExecucao reg = new RegistroExecucao();
            reg.Quando = inicio;
            reg.Estado = estado;
            reg.Mensagem = marca + mensagem;
            reg.Arquivo = arquivoGerado;
            ultimaExecucao = reg;
            Historico.Salvar(Def.Id, reg);

            // Limpeza de verdade (nao simulacao) concluida: o cache agora e do driver atual.
            if (Def.Id == "shaders" && estado == EstadoCartao.Concluido && !simulando)
            {
                DriverVideo.RegistrarLimpeza(DriverVideo.Atual());
                avisoDriver = null;
            }

            VerificarScript();
            Invalidate();
            if (RodandoMudou != null) RodandoMudou(this, EventArgs.Empty);
        }

        void AdicionarLinha(string texto, Color cor)
        {
            LinhaLog l = new LinhaLog(texto, cor);
            Linhas.Add(l);
            if (Linhas.Count > 30000) Linhas.RemoveRange(0, 5000);
            if (NovaLinha != null) NovaLinha(this, l);
        }

        static Color CorDoConsole(ConsoleColor c)
        {
            switch (c)
            {
                case ConsoleColor.Green:
                case ConsoleColor.DarkGreen: return Tema.Ciano;
                case ConsoleColor.Cyan:
                case ConsoleColor.DarkCyan:
                case ConsoleColor.Blue:
                case ConsoleColor.DarkBlue: return Tema.Roxo;
                case ConsoleColor.Yellow:
                case ConsoleColor.DarkYellow: return Tema.Pessego;
                case ConsoleColor.Red:
                case ConsoleColor.DarkRed: return Tema.Erro;
                case ConsoleColor.Magenta:
                case ConsoleColor.DarkMagenta: return Tema.Rosa;
                case ConsoleColor.DarkGray: return Tema.TextoApagado;
                default: return Tema.Texto;
            }
        }

        // ---------- IScriptSink (chamado pela thread do script) ----------
        void IScriptSink.OnLine(string text, ConsoleColor color)
        {
            try { BeginInvoke(new Action<string, ConsoleColor>(ReceberLinha), text, color); } catch { }
        }

        void ReceberLinha(string text, ConsoleColor color)
        {
            if (rastreador != null) rastreador.Linha(text);
            if (color == ConsoleColor.Red || color == ConsoleColor.DarkRed)
            {
                string t = text.Trim();
                if (t.Length > 0) ultimoErro = t.StartsWith("ERRO: ") ? t.Substring(6) : t;
            }
            // Relatorio/log que o script avisou que salvou
            if (Def.TextoAbrir != null)
            {
                foreach (Match mm in caminhoArquivo.Matches(text))
                {
                    try { if (File.Exists(mm.Value)) arquivoGerado = mm.Value; } catch { }
                }
            }
            if (text.Trim().Length == 0) contexto.Clear();
            else { contexto.Add(text.TrimEnd()); if (contexto.Count > 12) contexto.RemoveAt(0); }
            AdicionarLinha(text, CorDoConsole(color));
            AtualizarProgresso();
        }

        void IScriptSink.OnProgress(int percent, string status)
        {
            try { BeginInvoke(new Action<int, string>(ReceberProgresso), percent, status); } catch { }
        }

        void ReceberProgresso(int percent, string status)
        {
            if (rastreador != null) rastreador.Progresso(percent, status);
            AtualizarProgresso();
        }

        void AtualizarProgresso()
        {
            if (estado != EstadoCartao.Rodando || rastreador == null) return;
            if (rastreador.Percentual > barra.Valor) barra.Definir(rastreador.Percentual);
            AtualizarStatusRodando();
        }

        string IScriptSink.OnPrompt(string prompt)
        {
            string p = prompt ?? "";
            // Fim do script: "Pressione ENTER para fechar" e respondido sozinho.
            if (p.IndexOf("ENTER para fechar", StringComparison.OrdinalIgnoreCase) >= 0) return "";
            try
            {
                object r = Invoke(new Func<string, string>(Perguntar), p);
                return (r as string) ?? "";
            }
            catch { return ""; }
        }

        string Perguntar(string pergunta)
        {
            if (rastreador != null) { rastreador.Pergunta(pergunta); AtualizarProgresso(); }
            bool simNao = pergunta.IndexOf("(S/N)", StringComparison.OrdinalIgnoreCase) >= 0;
            string resposta = null;

#if TESTE
            if (RespostasAutomaticas != null)
                resposta = RespostasAutomaticas.Count > 0 ? RespostasAutomaticas.Dequeue() : "";
#endif
            if (resposta == null)
            {
                esperandoResposta = true;
                Invalidate();
                if (PerguntaAberta != null) PerguntaAberta(this, EventArgs.Empty);

                Form f = FindForm();
                if (f != null)
                {
                    if (f.WindowState == FormWindowState.Minimized) f.WindowState = FormWindowState.Normal;
                    f.Activate();
                }
                string textoPergunta = pergunta.Replace("(S/N)", "").Trim();
                if (textoPergunta.EndsWith(":")) textoPergunta = textoPergunta.Substring(0, textoPergunta.Length - 1).Trim();
                StringBuilder msg = new StringBuilder();
                foreach (string c in contexto) msg.AppendLine(c.Trim());
                if (msg.Length > 0) msg.AppendLine();
                msg.Append(textoPergunta);

                try
                {
                    if (simNao)
                    {
                        bool sim = JanelaNeon.Perguntar(f, Def.Cor, Def.Titulo + " pergunta:", msg.ToString(), "Sim", "Não");
                        resposta = sim ? "S" : "N";
                    }
                    else
                    {
                        bool pasta = pergunta.IndexOf("caminho", StringComparison.OrdinalIgnoreCase) >= 0 || pergunta.IndexOf("pasta", StringComparison.OrdinalIgnoreCase) >= 0;
                        resposta = JanelaNeon.PedirTexto(f, Def.Cor, Def.Titulo + " pergunta:", msg.ToString(), pasta) ?? "";
                    }
                }
                finally
                {
                    esperandoResposta = false;
                }
            }

            string mostrada = simNao ? (resposta.StartsWith("S", StringComparison.OrdinalIgnoreCase) ? "Sim" : "Não") : (resposta.Length == 0 ? "(vazio)" : resposta);
            AdicionarLinha("? " + pergunta.Trim() + "  →  " + mostrada, Def.Cor);
            contexto.Clear();
            if (rastreador != null && estado == EstadoCartao.Rodando && rastreador.Etapa.StartsWith("Esperando")) rastreador.Etapa = "Continuando...";
            AtualizarStatusRodando();
            return resposta;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                relogio.Dispose();
                fCategoria.Dispose(); fTitulo.Dispose(); fDescricao.Dispose(); fStatus.Dispose();
                fPercentual.Dispose(); fIcone.Dispose(); fNumero.Dispose(); fPequena.Dispose();
            }
            base.Dispose(disposing);
        }

        public void SaltarAnimacao() { barra.Pular(); }

#if TESTE
        // Para a captura de tela de teste.
        public void EstadoDemo(EstadoCartao e, float pct, string status)
        {
            estado = e;
            textoStatus = status;
            barra.Zerar();
            barra.Definir(pct);
            if (e == EstadoCartao.Rodando) { barra.MudarEstado(EstadoBarra.Rodando); botaoParar.Visible = true; botao.Text = "RODANDO..."; botao.Enabled = false; }
            else if (e == EstadoCartao.Concluido) barra.MudarEstado(EstadoBarra.Concluida);
            else if (e == EstadoCartao.Erro) barra.MudarEstado(EstadoBarra.Erro);
            Invalidate();
        }

        public void MarcarSimular(bool marcar) { if (caixaSimular != null) caixaSimular.Marcado = marcar; }
        public void MarcarRestauro(bool marcar) { if (caixaRestauro != null) caixaRestauro.Marcado = marcar; }

        public void ArquivoDemo(string caminho) { arquivoGerado = caminho; AtualizarBotaoAbrir(); }

        public string StatusTeste { get { return textoStatus; } }
        public string AvisoDriverTeste { get { return avisoDriver; } }
        public void PararTeste() { if (execucao != null) { textoStatus = "Parando..."; execucao.Stop(); } }
#endif
    }
}
