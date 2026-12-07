// Janela principal do Painel Pulso.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;

namespace PainelPulso
{
    public enum TipoBotaoJanela { Minimizar, Fechar, Info }

    public sealed class BotaoJanela : ControleDesenhado
    {
        public TipoBotaoJanela Tipo;
        bool sobre;

        public BotaoJanela() { Cursor = Cursors.Hand; TabStop = false; }

        protected override void OnMouseEnter(EventArgs e) { sobre = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { sobre = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Tema.Qualidade(g);
            using (SolidBrush b = new SolidBrush(Tema.Fundo)) g.FillRectangle(b, ClientRectangle);
            if (sobre)
                using (GraphicsPath p = Tema.Arredondado(new RectangleF(Tema.Sf(2), Tema.Sf(2), Width - Tema.Sf(4), Height - Tema.Sf(4)), Tema.Sf(7)))
                using (SolidBrush b = new SolidBrush(Tipo == TipoBotaoJanela.Fechar ? Tema.ComAlfa(Tema.Erro, 200) : Tema.ComAlfa(Tema.Roxo, 60)))
                    g.FillPath(b, p);
            float cx = Width / 2f, cy = Height / 2f, t = Tema.Sf(5.5f);
            Color c = sobre ? Color.White : Tema.TextoSuave;
            using (Pen pen = new Pen(c, Tema.Sf(1.5f)))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                if (Tipo == TipoBotaoJanela.Fechar)
                {
                    g.DrawLine(pen, cx - t, cy - t, cx + t, cy + t);
                    g.DrawLine(pen, cx - t, cy + t, cx + t, cy - t);
                }
                else if (Tipo == TipoBotaoJanela.Info)
                {
                    float r = Tema.Sf(8);
                    g.DrawEllipse(pen, cx - r, cy - r, 2 * r, 2 * r);
                    g.DrawLine(pen, cx, cy - Tema.Sf(1), cx, cy + Tema.Sf(4));
                    using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, cx - Tema.Sf(1.1f), cy - Tema.Sf(4.6f), Tema.Sf(2.2f), Tema.Sf(2.2f));
                }
                else g.DrawLine(pen, cx - t, cy, cx + t, cy);
            }
        }
    }

    public sealed class Painel : Form
    {
        public const int LarguraBase = 1060;
        public const int AlturaBase = 842;
        const int AlturaCabecalho = 104;
        const int Margem = 22;
        const int Espaco = 16;

        public readonly List<Cartao> Cartoes = new List<Cartao>();
#if TESTE
        public bool SemConfirmarAoFechar; // so no teste automatico
#endif
        readonly RichTextBox registro = new RichTextBox();
        readonly BotaoNeon botaoCopiar = new BotaoNeon();
        readonly BotaoNeon botaoSalvar = new BotaoNeon();
        readonly BotaoJanela botaoMin = new BotaoJanela();
        readonly BotaoJanela botaoFechar = new BotaoJanela();
        readonly BotaoJanela botaoInfo = new BotaoJanela();
        readonly Timer timerTarefa = new Timer();
        readonly Timer timerLimparTarefa = new Timer();
        readonly Font fLogo, fSub, fChip, fRegistroTitulo, fVazio, fDica;
        readonly bool admin;
        Cartao cartaoDoRegistro;
        Rectangle areaRegistro;
        bool registroVazio;
        bool tarefaFinalPendente;

        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hWnd, string app, string idList);
        const int WM_NCLBUTTONDOWN = 0xA1, HTCAPTION = 2, WM_SETREDRAW = 0x0B;

        public Painel()
        {
            Text = "Painel Pulso";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Tema.Fundo;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = false;
            ClientSize = new Size(Tema.S(LarguraBase), Tema.S(AlturaBase));
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            fLogo = Tema.FonteLogo(27f);
            fSub = Tema.FonteSemi(7.5f);
            fChip = Tema.FonteSemi(7.5f);
            fRegistroTitulo = Tema.FonteSemi(8f);
            fVazio = Tema.Fonte(9f, FontStyle.Italic);
            fDica = Tema.Fonte(8f, FontStyle.Regular);

            try { admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); } catch { admin = false; }

            Dictionary<string, RegistroExecucao> historico = Historico.Ler();
            foreach (DefinicaoScript d in DefinicaoScript.Todos())
            {
                // null = usar o script que vai dentro do .exe
                Cartao c = new Cartao(d, null);
                c.Selecionado += delegate(object s, EventArgs e) { MostrarRegistro((Cartao)s); };
                c.RodandoMudou += Cartao_RodandoMudou;
                c.PerguntaAberta += delegate { AvisarUsuario(true, EstadoCartao.Rodando); };
                c.NovaLinha += delegate(Cartao origem, LinhaLog l) { if (origem == cartaoDoRegistro) AnexarLinha(l, true); };
                c.RegistroZerado += delegate(object s, EventArgs e) { if (s == cartaoDoRegistro) MostrarRegistro((Cartao)s); };
                RegistroExecucao h;
                if (historico.TryGetValue(d.Id, out h)) c.CarregarHistorico(h);
                Cartoes.Add(c);
                Controls.Add(c);
            }

            registro.ReadOnly = true;
            registro.BorderStyle = BorderStyle.None;
            registro.BackColor = Tema.Console;
            registro.ForeColor = Tema.Texto;
            registro.Font = Tema.FonteConsole(9f);
            registro.DetectUrls = false;
            registro.WordWrap = true;
            registro.ScrollBars = RichTextBoxScrollBars.Vertical;
            registro.HideSelection = false;
            registro.TabStop = false;
            Controls.Add(registro);
            try { SetWindowTheme(registro.Handle, "DarkMode_Explorer", null); } catch { } // barra de rolagem escura

            ConfigurarBotaoRegistro(botaoCopiar, "Copiar registro");
            botaoCopiar.Click += delegate { CopiarRegistro(); };
            ConfigurarBotaoRegistro(botaoSalvar, "Salvar...");
            botaoSalvar.Click += delegate { SalvarRegistro(); };

            botaoFechar.Tipo = TipoBotaoJanela.Fechar;
            botaoFechar.Click += delegate { Close(); };
            botaoMin.Tipo = TipoBotaoJanela.Minimizar;
            botaoMin.Click += delegate { WindowState = FormWindowState.Minimized; };
            botaoInfo.Tipo = TipoBotaoJanela.Info;
            botaoInfo.Click += delegate { MostrarSobre(); };
            Controls.Add(botaoInfo);

            // O Sobre (versao, driver e SHA256) abre sozinho toda vez que o painel abre.
            Shown += delegate
            {
#if TESTE
                if (SemConfirmarAoFechar) return;
#endif
                BeginInvoke((MethodInvoker)MostrarSobre);
            };
            Controls.Add(botaoMin);
            Controls.Add(botaoFechar);

            timerTarefa.Interval = 300;
            timerTarefa.Tick += delegate { AtualizarTarefaRodando(); };
            timerLimparTarefa.Interval = 5000;
            timerLimparTarefa.Tick += delegate
            {
                timerLimparTarefa.Stop();
                if (!AlgumRodando()) { BarraDeTarefas.Definir(Handle, EstadoTarefa.Nenhum, 0); tarefaFinalPendente = false; }
            };

            FazerLayout();
            MostrarRegistro(Cartoes[0]);
        }

        void ConfigurarBotaoRegistro(BotaoNeon b, string texto)
        {
            b.Text = texto;
            b.Preenchido = false;
            b.Cor = Tema.TextoSuave;
            b.BackColor = Tema.Console;
            b.Font = Tema.Fonte(8.5f, FontStyle.Regular);
            Controls.Add(b);
        }

        // Permite minimizar pela barra de tarefas e da sombra na janela sem borda.
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.Style |= 0x20000 | 0x80000; // WS_MINIMIZEBOX | WS_SYSMENU
                cp.ClassStyle |= 0x20000;      // CS_DROPSHADOW
                return cp;
            }
        }

        void FazerLayout()
        {
            int m = Tema.S(Margem);
            int esp = Tema.S(Espaco);
            int w = ClientSize.Width;
            int larguraCartao = (w - 2 * m - esp) / 2;
            int alturaCartao = Tema.S(Cartao.AlturaBase);
            int y0 = Tema.S(AlturaCabecalho);
            for (int i = 0; i < Cartoes.Count; i++)
            {
                int col = i % 2, lin = i / 2;
                Cartoes[i].SetBounds(m + col * (larguraCartao + esp), y0 + lin * (alturaCartao + esp), larguraCartao, alturaCartao);
            }
            int yReg = y0 + 2 * alturaCartao + esp + esp;
            areaRegistro = new Rectangle(m, yReg, w - 2 * m, ClientSize.Height - yReg - m);
            int topo = Tema.S(40);
            int pad = Tema.S(16);
            registro.SetBounds(areaRegistro.X + pad, areaRegistro.Y + topo, areaRegistro.Width - pad - Tema.S(6), areaRegistro.Height - topo - Tema.S(10));
            botaoCopiar.SetBounds(areaRegistro.Right - pad - Tema.S(128), areaRegistro.Y + Tema.S(7), Tema.S(128), Tema.S(28));
            botaoSalvar.SetBounds(botaoCopiar.Left - Tema.S(8) - Tema.S(92), areaRegistro.Y + Tema.S(7), Tema.S(92), Tema.S(28));
            int bw = Tema.S(38), bh = Tema.S(32);
            botaoFechar.SetBounds(w - Tema.S(12) - bw, Tema.S(12), bw, bh);
            botaoMin.SetBounds(botaoFechar.Left - Tema.S(4) - bw, Tema.S(12), bw, bh);
            botaoInfo.SetBounds(botaoMin.Left - Tema.S(4) - bw, Tema.S(12), bw, bh);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            Tema.Qualidade(g);
            int w = ClientSize.Width;
            int hCab = Tema.S(AlturaCabecalho);

            // brilho de "por do sol" no alto da janela
            using (GraphicsPath p = new GraphicsPath())
            {
                RectangleF el = new RectangleF(-Tema.Sf(160), -Tema.Sf(220), Tema.Sf(760), Tema.Sf(380));
                p.AddEllipse(el);
                using (PathGradientBrush b = new PathGradientBrush(p))
                {
                    b.CenterColor = Tema.ComAlfa(Tema.Rosa, 58);
                    b.SurroundColors = new Color[] { Tema.ComAlfa(Tema.Rosa, 0) };
                    g.FillPath(b, p);
                }
            }
            using (GraphicsPath p = new GraphicsPath())
            {
                RectangleF el = new RectangleF(w - Tema.Sf(620), -Tema.Sf(240), Tema.Sf(820), Tema.Sf(380));
                p.AddEllipse(el);
                using (PathGradientBrush b = new PathGradientBrush(p))
                {
                    b.CenterColor = Tema.ComAlfa(Tema.Roxo, 46);
                    b.SurroundColors = new Color[] { Tema.ComAlfa(Tema.Roxo, 0) };
                    g.FillPath(b, p);
                }
            }

            // linha de pulso (a marca do painel) atras do cabecalho
            float yb = Tema.Sf(58);
            PointF[] pulso = new PointF[]
            {
                new PointF(Tema.Sf(250), yb), new PointF(Tema.Sf(470), yb), new PointF(Tema.Sf(488), yb - Tema.Sf(10)),
                new PointF(Tema.Sf(504), yb + Tema.Sf(8)), new PointF(Tema.Sf(522), yb - Tema.Sf(34)), new PointF(Tema.Sf(542), yb + Tema.Sf(26)),
                new PointF(Tema.Sf(560), yb - Tema.Sf(4)), new PointF(Tema.Sf(574), yb), new PointF(w - Tema.Sf(250), yb)
            };
            using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(Tema.Sf(250), 0, Math.Max(10, w - Tema.Sf(500)), 10),
                       Tema.ComAlfa(Tema.Rosa, 0), Tema.ComAlfa(Tema.Ciano, 0), LinearGradientMode.Horizontal))
            {
                ColorBlend cb = new ColorBlend();
                cb.Colors = new Color[] { Tema.ComAlfa(Tema.Rosa, 0), Tema.ComAlfa(Tema.Rosa, 120), Tema.ComAlfa(Tema.Roxo, 110), Tema.ComAlfa(Tema.Ciano, 0) };
                cb.Positions = new float[] { 0f, 0.35f, 0.6f, 1f };
                lb.InterpolationColors = cb;
                using (Pen glow = new Pen(lb, Tema.Sf(5f))) { glow.LineJoin = LineJoin.Round; g.DrawLines(glow, pulso); }
            }
            using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(Tema.Sf(250), 0, Math.Max(10, w - Tema.Sf(500)), 10),
                       Tema.Rosa, Tema.Ciano, LinearGradientMode.Horizontal))
            {
                ColorBlend cb = new ColorBlend();
                cb.Colors = new Color[] { Tema.ComAlfa(Tema.Rosa, 0), Tema.ComAlfa(Tema.Rosa, 230), Tema.ComAlfa(Tema.Roxo, 220), Tema.ComAlfa(Tema.Ciano, 0) };
                cb.Positions = new float[] { 0f, 0.35f, 0.6f, 1f };
                lb.InterpolationColors = cb;
                using (Pen pen = new Pen(lb, Tema.Sf(1.6f))) { pen.LineJoin = LineJoin.Round; g.DrawLines(pen, pulso); }
            }

            // logo + subtitulo + versao
            Tema.TextoNeon(g, "Pulso", fLogo, Tema.Rosa, new PointF(Tema.Sf(18), Tema.Sf(4)));
            string sub = "PAINEL DE MANUTENÇÃO DO PC";
            Tema.TextoEspacado(g, sub, fSub, Tema.ComAlfa(Tema.Rosa, 220), Tema.Sf(26), Tema.Sf(70), Tema.Sf(3.2f));
            float lSub = Tema.LarguraEspacado(g, sub, fSub, Tema.Sf(3.2f));
            Tema.TextoEspacado(g, "V" + Versao.Numero, fSub, Tema.TextoApagado, Tema.Sf(26) + lSub + Tema.Sf(14), Tema.Sf(70), Tema.Sf(2f));

            // selo de administrador
            string chip = admin ? "ADMINISTRADOR" : "SEM ADMINISTRADOR";
            Color corChip = admin ? Tema.Ciano : Tema.Erro;
            float lChip = Tema.LarguraEspacado(g, chip, fChip, Tema.Sf(1.6f)) + Tema.Sf(34);
            RectangleF rc = new RectangleF(botaoInfo.Left - Tema.Sf(10) - lChip, Tema.Sf(18), lChip, Tema.Sf(26));
            using (GraphicsPath p = Tema.Arredondado(rc, rc.Height / 2))
            {
                using (SolidBrush b = new SolidBrush(Tema.ComAlfa(corChip, 22))) g.FillPath(b, p);
                using (Pen pen = new Pen(Tema.ComAlfa(corChip, 170), Tema.Sf(1.2f))) g.DrawPath(pen, p);
            }
            float d = Tema.Sf(7);
            using (SolidBrush b = new SolidBrush(corChip)) g.FillEllipse(b, rc.X + Tema.Sf(12), rc.Y + (rc.Height - d) / 2, d, d);
            float hTexto = g.MeasureString("A", fChip, PointF.Empty, StringFormat.GenericTypographic).Height;
            Tema.TextoEspacado(g, chip, fChip, corChip, rc.X + Tema.Sf(25), rc.Y + (rc.Height - hTexto) / 2, Tema.Sf(1.6f));

            // linha neon embaixo do cabecalho
            float yl = hCab - Tema.Sf(18);
            using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(0, yl, w, Tema.Sf(2)), Tema.Rosa, Tema.Ciano, LinearGradientMode.Horizontal))
            {
                ColorBlend cb = new ColorBlend();
                cb.Colors = new Color[] { Tema.ComAlfa(Tema.Rosa, 0), Tema.Rosa, Tema.Roxo, Tema.Ciano, Tema.ComAlfa(Tema.Ciano, 0) };
                cb.Positions = new float[] { 0f, 0.15f, 0.5f, 0.85f, 1f };
                lb.InterpolationColors = cb;
                g.FillRectangle(lb, Tema.Sf(Margem), yl, w - Tema.Sf(2 * Margem), Tema.Sf(1.5f));
            }

            // painel do registro
            if (areaRegistro.Width > 0)
            {
                Color cor = cartaoDoRegistro != null ? cartaoDoRegistro.Def.Cor : Tema.Roxo;
                using (GraphicsPath p = Tema.Arredondado(areaRegistro, Tema.Sf(14)))
                {
                    using (SolidBrush b = new SolidBrush(Tema.Console)) g.FillPath(b, p);
                    using (Pen pen = new Pen(Tema.ComAlfa(cor, 120), Tema.Sf(1.2f))) g.DrawPath(pen, p);
                }
                float xr = areaRegistro.X + Tema.Sf(16);
                float yr = areaRegistro.Y + Tema.Sf(15);
                Tema.TextoEspacado(g, "REGISTRO", fRegistroTitulo, Tema.TextoSuave, xr, yr, Tema.Sf(2.4f));
                float lr = Tema.LarguraEspacado(g, "REGISTRO", fRegistroTitulo, Tema.Sf(2.4f));
                float fimTitulo = xr + lr;
                if (cartaoDoRegistro != null)
                {
                    string t = "·  " + cartaoDoRegistro.Def.Titulo.ToUpperInvariant();
                    Tema.TextoEspacado(g, t, fRegistroTitulo, cor, xr + lr + Tema.Sf(10), yr, Tema.Sf(2.4f));
                    fimTitulo = xr + lr + Tema.Sf(10) + Tema.LarguraEspacado(g, t, fRegistroTitulo, Tema.Sf(2.4f));
                }
                // dica de atalhos
                Rectangle rDica = new Rectangle((int)(fimTitulo + Tema.Sf(16)), areaRegistro.Y + Tema.S(7), botaoSalvar.Left - Tema.S(14) - (int)(fimTitulo + Tema.Sf(16)), Tema.S(28));
                if (rDica.Width > Tema.S(60))
                    TextRenderer.DrawText(g, "Atalhos: 1 a 4 escolhe o cartão · Enter roda · Ctrl+S salva", fDica, rDica, Tema.TextoApagado,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                using (Pen pen = new Pen(Tema.ComAlfa(cor, 60), Tema.Sf(1f)))
                    g.DrawLine(pen, areaRegistro.X + Tema.Sf(16), areaRegistro.Y + Tema.Sf(38), areaRegistro.Right - Tema.Sf(16), areaRegistro.Y + Tema.Sf(38));
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && e.Y < Tema.S(AlturaCabecalho) - Tema.S(18))
            {
                ReleaseCapture();
                SendMessage(Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
            }
        }

        // ---------- atalhos ----------
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (Form.ActiveForm == this)
            {
                Keys tecla = keyData & Keys.KeyCode;
                bool semModificador = (keyData & Keys.Modifiers) == Keys.None;
                int indice = -1;
                if (semModificador && tecla >= Keys.D1 && tecla <= Keys.D4) indice = tecla - Keys.D1;
                else if (semModificador && tecla >= Keys.NumPad1 && tecla <= Keys.NumPad4) indice = tecla - Keys.NumPad1;
                if (indice >= 0 && indice < Cartoes.Count)
                {
                    Cartoes[indice].Selecionar();
                    return true;
                }
                if (semModificador && tecla == Keys.Enter && !(ActiveControl is BotaoNeon) && !(ActiveControl is CaixaNeon))
                {
                    if (cartaoDoRegistro != null) cartaoDoRegistro.Acionar();
                    return true;
                }
                if (keyData == (Keys.Control | Keys.S))
                {
                    SalvarRegistro();
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ---------- registro ----------
        void MostrarRegistro(Cartao c)
        {
            cartaoDoRegistro = c;
            foreach (Cartao x in Cartoes) x.EstaSelecionado = (x == c);
            SendMessage(registro.Handle, WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero);
            try
            {
                registro.Clear();
                registroVazio = c.Linhas.Count == 0;
                if (registroVazio)
                {
                    registro.SelectionColor = Tema.TextoApagado;
                    registro.SelectionFont = fVazio;
                    registro.AppendText("Nada por aqui ainda. Clique em " + c.Def.TextoBotao + " no cartão \"" + c.Def.Titulo + "\" para rodar o script.\nTudo o que ele fizer aparece aqui, linha por linha.");
                    registro.SelectionFont = registro.Font;
                }
                else
                {
                    foreach (LinhaLog l in c.Linhas) AnexarLinha(l, false);
                }
            }
            finally
            {
                SendMessage(registro.Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
                registro.Invalidate();
            }
            RolarParaFim();
            Invalidate(areaRegistro);
        }

        void AnexarLinha(LinhaLog l, bool rolar)
        {
            if (registroVazio)
            {
                registroVazio = false;
                registro.Clear();
            }
            registro.SelectionStart = registro.TextLength;
            registro.SelectionLength = 0;
            registro.SelectionColor = l.Cor;
            registro.AppendText((registro.TextLength > 0 ? "\n" : "") + l.Texto);
            if (rolar) RolarParaFim();
        }

        void RolarParaFim()
        {
            registro.SelectionStart = registro.TextLength;
            registro.SelectionLength = 0;
            registro.ScrollToCaret();
        }

        string TextoDoRegistro()
        {
            StringBuilder sb = new StringBuilder();
            foreach (LinhaLog l in cartaoDoRegistro.Linhas) sb.AppendLine(l.Texto);
            return sb.ToString();
        }

        void MostrarConfirmacao(BotaoNeon b, string texto, string original)
        {
            b.Text = texto;
            Timer t = new Timer();
            t.Interval = 1600;
            t.Tick += delegate { b.Text = original; t.Stop(); t.Dispose(); };
            t.Start();
        }

        void CopiarRegistro()
        {
            if (cartaoDoRegistro == null || cartaoDoRegistro.Linhas.Count == 0) return;
            try
            {
                Clipboard.SetText(TextoDoRegistro());
                MostrarConfirmacao(botaoCopiar, "Copiado ✔", "Copiar registro");
            }
            catch { }
        }

        void SalvarRegistro()
        {
            if (cartaoDoRegistro == null) return;
            if (cartaoDoRegistro.Linhas.Count == 0)
            {
                JanelaNeon.Avisar(this, cartaoDoRegistro.Def.Cor, "Registro vazio", "Rode o script \"" + cartaoDoRegistro.Def.Titulo + "\" primeiro. Depois o registro dele pode ser salvo.");
                return;
            }
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Title = "Salvar o registro";
                d.Filter = "Arquivo de texto (*.txt)|*.txt";
                d.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                string nome = "Registro - " + cartaoDoRegistro.Def.Titulo + " - " + DateTime.Now.ToString("yyyy-MM-dd HH-mm") + ".txt";
                foreach (char c in Path.GetInvalidFileNameChars()) nome = nome.Replace(c, '-');
                d.FileName = nome;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(d.FileName, TextoDoRegistro(), new UTF8Encoding(true));
                    MostrarConfirmacao(botaoSalvar, "Salvo ✔", "Salvar...");
                }
                catch (Exception ex)
                {
                    JanelaNeon.Avisar(this, Tema.Erro, "Não consegui salvar", ex.Message);
                }
            }
        }

        // ---------- sobre ----------
        void MostrarSobre()
        {
            string hash;
            string texto = TextoSobre(out hash);
            string[] botoes = hash == null
                ? new string[] { "Copiar diagnóstico", "Fechar" }
                : new string[] { "Copiar SHA256", "Copiar diagnóstico", "Fechar" };
            int r = JanelaNeon.MostrarComCodigo(this, Tema.Rosa, "Painel Pulso", texto, hash, hash == null ? null : ExplicacaoHash, botoes);
            if (r < 0 || botoes[r] == "Fechar") return;
            bool ehHash = botoes[r] == "Copiar SHA256";
            try
            {
                Clipboard.SetText(ehHash ? hash : Diagnostico.Gerar(this, hash));
                JanelaNeon.Avisar(this, Tema.Rosa, "Painel Pulso", ehHash
                    ? "SHA256 copiado:\n\n" + hash
                    : "Diagnóstico copiado. Cole (Ctrl+V) numa mensagem para mandar.\n\n" +
                      "Ele traz o Windows, as placas de vídeo, as pastas de cache encontradas e o SHA256. " +
                      "Também traz o nome da conta do Windows e caminhos de pastas deste PC.");
            }
            catch (Exception ex)
            {
                JanelaNeon.Avisar(this, Tema.Erro, "Painel Pulso", "Não consegui copiar:\n\n" + ex.Message);
            }
        }

        public string TextoSobre(out string hash)
        {
            StringBuilder sb = new StringBuilder();
            string outraConta = Contas.AvisoOutraConta();
            if (outraConta != null)
            {
                sb.AppendLine("⚠ ATENÇÃO: " + outraConta);
                sb.AppendLine();
            }
            DateTime compilado = Versao.Compilado;
            sb.AppendLine("Versão " + Versao.Numero + (compilado > DateTime.MinValue ? ", compilada em " + compilado.ToString("dd/MM/yyyy 'às' HH:mm") : ""));
            int faltando = 0;
            foreach (Cartao c in Cartoes)
            {
                try { ScriptsEmbutidos.Ler(c.Def.Recurso); }
                catch { faltando++; }
            }
            sb.AppendLine(faltando == 0
                ? "Os 4 scripts vão dentro do .exe e são dessa mesma data."
                : "ATENÇÃO: " + faltando + " script(s) não estão dentro do .exe. Compile de novo.");
            sb.AppendLine("Pasta de trabalho: " + Historico.PastaDados);
            sb.AppendLine();

            List<PlacaVideo> placas = DriverVideo.Placas();
            sb.AppendLine(placas.Count == 1 ? "Placa de vídeo:" : "Placas de vídeo:");
            if (placas.Count == 0) sb.AppendLine("  • desconhecida (o Windows não informou nenhuma placa)");
            bool algumDriver = false;
            foreach (PlacaVideo p in placas)
            {
                if (p.Basica) sb.AppendLine("  • " + p.Nome + " (sem driver do fabricante instalado)");
                else { sb.AppendLine("  • " + p.Descricao); algumDriver = true; }
            }
            if (algumDriver)
            {
                string ultimo = DriverVideo.UltimaLimpezaAmigavel();
                if (string.IsNullOrEmpty(ultimo)) sb.AppendLine("Cache de shaders: driver ainda não anotado.");
                else if (DriverVideo.Atual() != null && string.Equals(DriverVideo.Atual(), DriverVideo.UltimaLimpeza(), StringComparison.OrdinalIgnoreCase))
                    sb.AppendLine("Cache de shaders: driver igual ao anotado (" + ultimo + "), nada a fazer.");
                else sb.AppendLine("Cache de shaders: driver mudou desde o anotado (" + ultimo + "). Recomendado limpar.");
            }
            sb.AppendLine();
            hash = HashDoPainel();
            if (hash != null) sb.AppendLine("Impressão digital deste .exe (SHA256):");
            return sb.ToString().TrimEnd();
        }

        public const string ExplicacaoHash =
            "Serve para conferir cópias do painel: em outro PC, abra este Sobre e compare os códigos.\n" +
            "• Código idêntico: é exatamente este arquivo, sem nenhuma alteração.\n" +
            "• Código diferente: é outra versão do painel ou o arquivo foi modificado.";

        // SHA256 do proprio PainelPulso.exe (em maiusculas, como o Windows e o VirusTotal mostram).
        static string HashDoPainel()
        {
            try
            {
                using (FileStream fs = new FileStream(Application.ExecutablePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                {
                    byte[] h = sha.ComputeHash(fs);
                    StringBuilder s = new StringBuilder(64);
                    foreach (byte b in h) s.Append(b.ToString("X2"));
                    return s.ToString();
                }
            }
            catch { return null; }
        }

        // ---------- barra de tarefas e avisos ----------
        void Cartao_RodandoMudou(object sender, EventArgs e)
        {
            AtualizarBloqueios();
            Cartao c = (Cartao)sender;
            if (c.Rodando)
            {
                timerLimparTarefa.Stop();
                tarefaFinalPendente = false;
                timerTarefa.Start();
                AtualizarTarefaRodando();
                return;
            }
            timerTarefa.Stop();
            EstadoTarefa final = EstadoTarefa.Normal;
            if (c.Estado == EstadoCartao.Erro) final = EstadoTarefa.Erro;
            else if (c.Estado == EstadoCartao.Cancelado) final = EstadoTarefa.Pausado;
            BarraDeTarefas.Definir(Handle, final, 100);
            tarefaFinalPendente = true;
            if (Form.ActiveForm == this) timerLimparTarefa.Start();
            AvisarUsuario(false, c.Estado);
        }

        void AtualizarTarefaRodando()
        {
            foreach (Cartao c in Cartoes)
            {
                if (!c.Rodando) continue;
                BarraDeTarefas.Definir(Handle, c.EsperandoResposta ? EstadoTarefa.Pausado : EstadoTarefa.Normal, c.Percentual);
                return;
            }
        }

        void AvisarUsuario(bool pergunta, EstadoCartao estado)
        {
#if TESTE
            if (SemConfirmarAoFechar) return; // sem som no teste automatico
#endif
            if (pergunta) Aviso.SomPergunta();
            else Aviso.SomFim(estado);
            Aviso.Piscar(this);
        }

        protected override void OnActivated(EventArgs e)
        {
            base.OnActivated(e);
            if (tarefaFinalPendente && !AlgumRodando()) timerLimparTarefa.Start();
        }

        // ---------- um script por vez ----------
        bool AlgumRodando()
        {
            foreach (Cartao c in Cartoes) if (c.Rodando) return true;
            return false;
        }

        void AtualizarBloqueios()
        {
            bool rodando = AlgumRodando();
            foreach (Cartao c in Cartoes) c.DefinirBloqueado(rodando && !c.Rodando);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            bool perguntar = AlgumRodando() && e.CloseReason == CloseReason.UserClosing;
#if TESTE
            if (SemConfirmarAoFechar) perguntar = false;
#endif
            if (perguntar)
            {
                bool fechar = JanelaNeon.Perguntar(this, Tema.Erro, "Um script ainda está rodando",
                    "Se fechar o painel agora, o script é interrompido no meio do que estiver fazendo. Serviços que ele tinha desligado são ligados de novo antes de fechar.\n\nFechar mesmo assim?",
                    "Fechar e parar", "Voltar");
                if (!fechar) { e.Cancel = true; return; }
                Cursor = Cursors.WaitCursor;
                foreach (Cartao c in Cartoes) if (c.Rodando) c.PararAoFechar();
            }
            BarraDeTarefas.Definir(Handle, EstadoTarefa.Nenhum, 0);
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timerTarefa.Dispose(); timerLimparTarefa.Dispose();
                fLogo.Dispose(); fSub.Dispose(); fChip.Dispose(); fRegistroTitulo.Dispose(); fVazio.Dispose(); fDica.Dispose();
            }
            base.Dispose(disposing);
        }

        public Cartao CartaoPorId(string id)
        {
            foreach (Cartao c in Cartoes) if (c.Def.Id == id) return c;
            return null;
        }

#if TESTE
        public void Capturar(string arquivo)
        {
            foreach (Cartao c in Cartoes) c.SaltarAnimacao();
            using (Bitmap bmp = new Bitmap(Width, Height))
            {
                DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
                bmp.Save(arquivo, ImageFormat.Png);
            }
        }
#endif
    }

    static class Programa
    {
        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Tema.IniciarEscala(Painel.LarguraBase, Painel.AlturaBase);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

#if TESTE
            if (args.Length >= 2 && (args[0] == "--captura" || args[0] == "--rodar"))
                return Teste.Executar(args);
#endif

            Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e)
            {
                MessageBox.Show("Algo deu errado no painel:\n\n" + e.Exception.Message, "Painel Pulso", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                Exception ex = e.ExceptionObject as Exception;
                MessageBox.Show("O painel encontrou um erro e precisa fechar:\n\n" + (ex != null ? ex.Message : "erro desconhecido"), "Painel Pulso", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };

            Painel f = new Painel();
            // Arquivos soltos em cima do .exe vao para a Analise de Virus.
            List<string> itens = new List<string>();
            foreach (string a in args) if (File.Exists(a) || Directory.Exists(a)) itens.Add(a);
            if (itens.Count > 0)
            {
                Cartao v = f.CartaoPorId("virus");
                if (v != null) { v.DefinirArquivos(itens); v.Selecionar(); }
            }
            Application.Run(f);
            return 0;
        }
    }

#if TESTE
    // Modos de teste usados so durante o desenvolvimento. Ficam FORA do .exe final
    // (o compilar.bat nao define TESTE).
    static class Teste
    {
        public static int Executar(string[] args)
        {
            // Erro vai para arquivo e o programa fecha, sem janela na tela.
            string arqErro = Path.Combine(Path.GetTempPath(), "PainelPulso-teste-erro.txt");
            Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e)
            {
                File.AppendAllText(arqErro, e.Exception.ToString() + Environment.NewLine);
                Environment.Exit(3);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                File.AppendAllText(arqErro, e.ExceptionObject.ToString() + Environment.NewLine);
                Environment.Exit(4);
            };
            if (args[0] == "--captura") return Captura(args[1]);
            if (args.Length >= 4) return Rodar(args);
            return 2;
        }

        static Painel NovoInvisivel()
        {
            Painel f = new Painel();
            f.StartPosition = FormStartPosition.Manual;
            Rectangle tela = SystemInformation.VirtualScreen;
            f.Location = new Point(tela.Left - f.Width - 200, tela.Top);
            f.ShowInTaskbar = false;
            f.SemConfirmarAoFechar = true;
            return f;
        }

        static int Captura(string arquivo)
        {
            Painel f = NovoInvisivel();
            f.Shown += delegate
            {
                Application.DoEvents();
                f.Capturar(Path.ChangeExtension(arquivo, null) + "-inicial.png");
                string hashSobre;
                string textoSobre = f.TextoSobre(out hashSobre);
                JanelaNeon.CapturarDemo(Path.ChangeExtension(arquivo, null) + "-sobre.png", "Painel Pulso", textoSobre,
                    new string[] { "Copiar SHA256", "Copiar diagnóstico", "Fechar" }, hashSobre, Painel.ExplicacaoHash);
                File.WriteAllText(Path.ChangeExtension(arquivo, null) + "-diagnostico.txt", Diagnostico.Gerar(f, hashSobre), new UTF8Encoding(true));
                f.Cartoes[0].EstadoDemo(EstadoCartao.Rodando, 63, "Rodando · 00:14 · Limpando os caches (8 de 14)");
                f.Cartoes[1].EstadoDemo(EstadoCartao.Concluido, 100, "Concluído em 00:13 · 7 itens suspeitos para revisar (relatório aberto no Bloco de Notas)");
                f.Cartoes[1].ArquivoDemo(Application.ExecutablePath);
                f.Cartoes[2].DefinirArquivos(new string[] { @"C:\Users\Exemplo\Downloads\instalador.exe", @"C:\Users\Exemplo\Downloads\mods" });
                f.Cartoes[3].EstadoDemo(EstadoCartao.Erro, 40, "Terminou com problema: O FiveM continuou aberto, nada foi apagado");
                foreach (Cartao c in f.Cartoes) if (c != f.Cartoes[0]) c.DefinirBloqueado(true);
                JanelaNeon.CapturarDemo(Path.ChangeExtension(arquivo, null) + "-pergunta.png");
                JanelaConfiaveis.CapturarDemo(Path.ChangeExtension(arquivo, null) + "-confiaveis.png");
                Timer t = new Timer();
                t.Interval = 500;
                t.Tick += delegate { t.Stop(); f.Capturar(arquivo); f.Close(); };
                t.Start();
            };
            Application.Run(f);
            return 0;
        }

        // --rodar <id> <script.ps1 ou -> <saida.png> [respostas separadas por |] [itens separados por ;] [simular] [parar]
        static int Rodar(string[] a)
        {
            Painel f = NovoInvisivel();
            Cartao c = f.CartaoPorId(a[1]);
            if (c == null) return 2;
            if (a[2] != "-") c.Caminho = a[2];
            c.VerificarScript();
            c.RespostasAutomaticas = new Queue<string>();
            if (a.Length > 4 && a[4].Length > 0) foreach (string r in a[4].Split('|')) c.RespostasAutomaticas.Enqueue(r == "-" ? "" : r);
            if (a.Length > 5 && a[5].Length > 0 && a[5] != "-") c.DefinirArquivos(a[5].Split(';'));
            bool parar = false;
            for (int i = 6; i < a.Length; i++)
            {
                if (a[i] == "simular") c.MarcarSimular(true);
                if (a[i] == "restauro") c.MarcarRestauro(true);
                if (a[i] == "parar") parar = true;
            }
            string saida = a[3];
            bool comecou = false;
            string statusAntes = c.StatusTeste;
            c.RodandoMudou += delegate
            {
                if (c.Rodando) { comecou = true; return; }
                if (!comecou) return;
                Timer t = new Timer();
                t.Interval = 700;
                t.Tick += delegate
                {
                    t.Stop();
                    f.Capturar(saida);
                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine("ESTADO=" + c.Estado);
                    sb.AppendLine("STATUS_ANTES=" + statusAntes);
                    sb.AppendLine("AVISO_DEPOIS=" + (c.AvisoDriverTeste ?? "(nenhum)"));
                    string hashSobre;
                    sb.AppendLine("SOBRE_INICIO");
                    sb.AppendLine(f.TextoSobre(out hashSobre));
                    sb.AppendLine("SOBRE_FIM");
                    foreach (LinhaLog l in c.Linhas) sb.AppendLine(l.Texto);
                    File.WriteAllText(Path.ChangeExtension(saida, ".txt"), sb.ToString(), new UTF8Encoding(true));
                    f.Close();
                };
                t.Start();
            };
            f.Shown += delegate
            {
                c.Selecionar();
                c.Iniciar();
                if (parar)
                {
                    Timer tp = new Timer();
                    tp.Interval = 3000;
                    tp.Tick += delegate { tp.Stop(); c.PararTeste(); };
                    tp.Start();
                }
            };
            Application.Run(f);
            return 0;
        }
    }
#endif
}
