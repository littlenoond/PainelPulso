// Controles com a identidade do painel: botao neon, barra de progresso, caixa de marcar e janelas de pergunta.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PainelPulso
{
    public class BotaoNeon : ControleDesenhado
    {
        Color cor = Tema.Rosa;
        bool preenchido = true;
        bool sobre, apertado;

        public BotaoNeon()
        {
            Cursor = Cursors.Hand;
            Font = Tema.FonteSemi(9.5f);
            TabStop = true;
        }

        public Color Cor { get { return cor; } set { cor = value; Invalidate(); } }
        public bool Preenchido { get { return preenchido; } set { preenchido = value; Invalidate(); } }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { sobre = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { sobre = false; apertado = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { apertado = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { apertado = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Enter || keyData == Keys.Space) return true;
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; OnClick(EventArgs.Empty); }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Tema.Qualidade(g);
            using (SolidBrush fundo = new SolidBrush(Parent != null ? Parent.BackColor : Tema.Fundo))
                g.FillRectangle(fundo, ClientRectangle);

            RectangleF r = new RectangleF(Tema.Sf(1.5f), Tema.Sf(1.5f), Width - Tema.Sf(3f), Height - Tema.Sf(3f));
            float raio = Tema.Sf(8);
            Color c = Enabled ? cor : Tema.TextoApagado;
            Color textoCor;

            using (GraphicsPath p = Tema.Arredondado(r, raio))
            {
                if (preenchido)
                {
                    Color c1 = apertado ? Tema.Misturar(c, Color.Black, 0.15f) : (sobre ? Tema.Misturar(c, Color.White, 0.18f) : c);
                    Color c2 = Tema.Misturar(c1, Color.White, 0.22f);
                    if (!Enabled) { c1 = Tema.Trilho; c2 = Tema.Trilho; }
                    using (LinearGradientBrush b = new LinearGradientBrush(r, c2, c1, LinearGradientMode.Vertical))
                        g.FillPath(b, p);
                    textoCor = Enabled ? Tema.Noite : Tema.TextoApagado;
                }
                else
                {
                    if (Enabled && (sobre || apertado))
                        using (SolidBrush b = new SolidBrush(Tema.ComAlfa(c, apertado ? 60 : 32))) g.FillPath(b, p);
                    using (Pen pen = new Pen(Tema.ComAlfa(c, Enabled ? 230 : 120), Tema.Sf(1.4f))) g.DrawPath(pen, p);
                    textoCor = Enabled ? c : Tema.TextoApagado;
                }
                if (Focused && ShowFocusCues)
                    using (Pen pen = new Pen(Tema.ComAlfa(Color.White, 160), Tema.Sf(1f)) { DashStyle = DashStyle.Dot })
                    using (GraphicsPath p2 = Tema.Arredondado(RectangleF.Inflate(r, -Tema.Sf(3), -Tema.Sf(3)), raio - Tema.Sf(2)))
                        g.DrawPath(pen, p2);
            }
            TextRenderer.DrawText(g, Text, Font, Rectangle.Round(r), textoCor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
    }

    public enum EstadoBarra { Parada, Rodando, Concluida, Erro, Cancelada }

    public class BarraNeon : ControleDesenhado
    {
        Color cor = Tema.Rosa;
        float alvo, atual, fase;
        EstadoBarra estado = EstadoBarra.Parada;
        readonly Timer timer = new Timer();

        public BarraNeon()
        {
            timer.Interval = 30;
            timer.Tick += delegate { Animar(); };
        }

        public Color Cor { get { return cor; } set { cor = value; Invalidate(); } }
        public float Valor { get { return alvo; } }
        public EstadoBarra Estado { get { return estado; } }

        public void Definir(float valor)
        {
            if (valor < 0) valor = 0;
            if (valor > 100) valor = 100;
            alvo = valor;
            if (valor < atual && estado != EstadoBarra.Rodando) atual = valor;
            Ligar();
        }

        public void Pular()
        {
            atual = alvo;
            Invalidate();
        }

        public void Zerar()
        {
            alvo = 0; atual = 0;
            estado = EstadoBarra.Parada;
            timer.Stop();
            Invalidate();
        }

        public void MudarEstado(EstadoBarra e)
        {
            estado = e;
            Ligar();
            Invalidate();
        }

        void Ligar()
        {
            if (!timer.Enabled) timer.Start();
        }

        void Animar()
        {
            float dif = alvo - atual;
            if (Math.Abs(dif) < 0.15f) atual = alvo;
            else atual += dif * 0.16f;
            fase += 0.022f;
            if (fase > 1f) fase -= 1f;
            if (estado != EstadoBarra.Rodando && atual == alvo) timer.Stop();
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Tema.Qualidade(g);
            using (SolidBrush fundo = new SolidBrush(Parent != null ? Parent.BackColor : Tema.Cartao))
                g.FillRectangle(fundo, ClientRectangle);

            float m = Tema.Sf(4);
            RectangleF trilho = new RectangleF(m, m, Width - 2 * m, Height - 2 * m);
            float raio = trilho.Height / 2f;
            using (GraphicsPath p = Tema.Arredondado(trilho, raio))
            using (SolidBrush b = new SolidBrush(Tema.Trilho))
                g.FillPath(b, p);

            Color c = cor;
            if (estado == EstadoBarra.Concluida) c = Tema.Ciano;
            else if (estado == EstadoBarra.Erro) c = Tema.Erro;
            else if (estado == EstadoBarra.Cancelada) c = Tema.Pessego;

            float w = trilho.Width * atual / 100f;
            if (w > 0.5f)
            {
                if (w < trilho.Height) w = Math.Min(trilho.Height, trilho.Width);
                RectangleF cheio = new RectangleF(trilho.X, trilho.Y, w, trilho.Height);
                Tema.Brilho(g, cheio, raio, c, 3, 150);
                using (GraphicsPath p = Tema.Arredondado(cheio, raio))
                {
                    using (LinearGradientBrush b = new LinearGradientBrush(
                        new RectangleF(cheio.X - 1, cheio.Y, cheio.Width + 2, cheio.Height),
                        Tema.Misturar(c, Tema.Noite, 0.35f), Tema.Misturar(c, Color.White, 0.2f), LinearGradientMode.Horizontal))
                        g.FillPath(b, p);

                    // Faixa de luz andando dentro da barra enquanto o script roda
                    if (estado == EstadoBarra.Rodando)
                    {
                        Region antiga = g.Clip;
                        g.SetClip(p, CombineMode.Intersect);
                        float largura = Math.Max(Tema.Sf(40), cheio.Width * 0.25f);
                        float x = cheio.X - largura + (cheio.Width + largura) * fase;
                        RectangleF faixa = new RectangleF(x, cheio.Y, largura, cheio.Height);
                        using (LinearGradientBrush lb = new LinearGradientBrush(faixa, Color.Transparent, Color.Transparent, LinearGradientMode.Horizontal))
                        {
                            ColorBlend cb = new ColorBlend();
                            cb.Colors = new Color[] { Color.FromArgb(0, 255, 255, 255), Color.FromArgb(120, 255, 255, 255), Color.FromArgb(0, 255, 255, 255) };
                            cb.Positions = new float[] { 0f, 0.5f, 1f };
                            lb.InterpolationColors = cb;
                            g.FillRectangle(lb, faixa);
                        }
                        g.Clip = antiga;
                    }
                    // brilho no topo
                    using (Pen pen = new Pen(Tema.ComAlfa(Color.White, 70), Tema.Sf(1f)))
                        g.DrawLine(pen, cheio.X + raio, cheio.Y + Tema.Sf(1.5f), cheio.Right - raio, cheio.Y + Tema.Sf(1.5f));
                }
            }
            else if (estado == EstadoBarra.Rodando)
            {
                // Ainda em 0%: um pulso andando no trilho mostra que esta trabalhando
                float largura = trilho.Width * 0.18f;
                float x = trilho.X - largura + (trilho.Width + largura) * fase;
                RectangleF seg = RectangleF.Intersect(new RectangleF(x, trilho.Y, largura, trilho.Height), trilho);
                if (seg.Width > 1)
                    using (GraphicsPath p = Tema.Arredondado(seg, Math.Min(raio, seg.Width / 2f)))
                    using (SolidBrush b = new SolidBrush(Tema.ComAlfa(c, 170)))
                        g.FillPath(b, p);
            }
        }
    }

    public class CaixaNeon : ControleDesenhado
    {
        bool marcado;
        Color cor = Tema.Rosa;
        public event EventHandler MudouMarcado;

        public CaixaNeon()
        {
            Cursor = Cursors.Hand;
            Font = Tema.Fonte(9f, FontStyle.Regular);
            TabStop = true;
        }

        public Color Cor { get { return cor; } set { cor = value; Invalidate(); } }
        public bool Marcado
        {
            get { return marcado; }
            set { if (marcado == value) return; marcado = value; Invalidate(); if (MudouMarcado != null) MudouMarcado(this, EventArgs.Empty); }
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnClick(EventArgs e) { if (Enabled) Marcado = !Marcado; base.OnClick(e); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space && Enabled) Marcado = !Marcado; base.OnKeyDown(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Tema.Qualidade(g);
            using (SolidBrush fundo = new SolidBrush(Parent != null ? Parent.BackColor : Tema.Cartao))
                g.FillRectangle(fundo, ClientRectangle);
            float lado = Tema.Sf(16);
            RectangleF box = new RectangleF(Tema.Sf(1), (Height - lado) / 2f, lado, lado);
            Color c = Enabled ? cor : Tema.TextoApagado;
            using (GraphicsPath p = Tema.Arredondado(box, Tema.Sf(4)))
            {
                if (marcado)
                {
                    using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
                    using (Pen pen = new Pen(Tema.Noite, Tema.Sf(2.2f)))
                    {
                        pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                        g.DrawLines(pen, new PointF[] {
                            new PointF(box.X + lado * 0.24f, box.Y + lado * 0.52f),
                            new PointF(box.X + lado * 0.43f, box.Y + lado * 0.72f),
                            new PointF(box.X + lado * 0.78f, box.Y + lado * 0.30f) });
                    }
                }
                else
                {
                    using (Pen pen = new Pen(Tema.ComAlfa(c, 200), Tema.Sf(1.4f))) g.DrawPath(pen, p);
                }
            }
            Rectangle tr = new Rectangle((int)(box.Right + Tema.Sf(8)), 0, Width - (int)(box.Right + Tema.Sf(8)), Height);
            TextRenderer.DrawText(g, Text, Font, tr, Enabled ? Tema.TextoSuave : Tema.TextoApagado,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    // Janela de pergunta/aviso com o visual do painel.
    public class JanelaNeon : Form
    {
        readonly Color cor;
        Point arrasteInicio;
        bool arrastando;
        public TextBox Entrada;

        // codigo: texto mostrado numa caixa selecionavel (em uma linha so), com "depois" escrito embaixo.
        JanelaNeon(Color cor, string titulo, string mensagem, string[] botoes, int botaoPadrao, bool comEntrada, bool comPasta,
            string codigo = null, string depois = null)
        {
            this.cor = cor;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            KeyPreview = true;
            BackColor = Tema.Cartao;
            Font = Tema.Fonte(9.5f, FontStyle.Regular);
            Text = titulo;
            DoubleBuffered = true;

            int largura = Tema.S(500);
            int m = Tema.S(26);
            int y = Tema.S(24);
            Font fonteCodigo = null;
            if (codigo != null)
            {
                fonteCodigo = new Font("Consolas", 10f);
                int precisa = TextRenderer.MeasureText(codigo, fonteCodigo).Width + Tema.S(24) + 2 * m;
                if (precisa > largura) largura = precisa;
            }

            Label lTitulo = new Label();
            lTitulo.Text = titulo;
            lTitulo.Font = Tema.FonteSemi(13f);
            lTitulo.ForeColor = cor;
            lTitulo.BackColor = Tema.Cartao;
            lTitulo.AutoSize = false;
            lTitulo.UseMnemonic = false;
            Size st = TextRenderer.MeasureText(titulo, lTitulo.Font, new Size(largura - 2 * m, 1000), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
            lTitulo.SetBounds(m, y, largura - 2 * m, st.Height + Tema.S(2));
            lTitulo.MouseDown += Arrastar_Down; lTitulo.MouseMove += Arrastar_Move; lTitulo.MouseUp += Arrastar_Up;
            Controls.Add(lTitulo);
            y = lTitulo.Bottom + Tema.S(12);

            Label lMsg = new Label();
            lMsg.Text = mensagem;
            lMsg.Font = Font;
            lMsg.ForeColor = Tema.Texto;
            lMsg.BackColor = Tema.Cartao;
            lMsg.AutoSize = false;
            lMsg.UseMnemonic = false;
            Size sm = TextRenderer.MeasureText(mensagem, lMsg.Font, new Size(largura - 2 * m, 4000), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
            int hMsg = Math.Min(sm.Height + Tema.S(4), Tema.S(600));
            lMsg.SetBounds(m, y, largura - 2 * m, hMsg);
            Controls.Add(lMsg);
            y = lMsg.Bottom + Tema.S(16);

            if (codigo != null)
            {
                y -= Tema.S(8);
                TextBox caixa = new TextBox();
                caixa.ReadOnly = true;
                caixa.BorderStyle = BorderStyle.FixedSingle;
                caixa.BackColor = Tema.Console;
                caixa.ForeColor = cor;
                caixa.Font = fonteCodigo;
                caixa.TextAlign = HorizontalAlignment.Center;
                caixa.Text = codigo;
                caixa.TabStop = false;
                caixa.SetBounds(m, y, largura - 2 * m, caixa.PreferredHeight + Tema.S(6));
                // um clique ja seleciona o codigo inteiro (pronto para Ctrl+C)
                caixa.MouseUp += delegate { if (caixa.SelectionLength == 0) caixa.SelectAll(); };
                caixa.Enter += delegate { caixa.BeginInvoke((MethodInvoker)delegate { caixa.SelectAll(); }); };
                Controls.Add(caixa);
                y = caixa.Bottom + Tema.S(10);
                if (depois != null)
                {
                    Label lDepois = new Label();
                    lDepois.Text = depois;
                    lDepois.Font = Font;
                    lDepois.ForeColor = Tema.TextoSuave;
                    lDepois.BackColor = Tema.Cartao;
                    lDepois.AutoSize = false;
                    lDepois.UseMnemonic = false;
                    Size sd = TextRenderer.MeasureText(depois, Font, new Size(largura - 2 * m, 4000), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
                    lDepois.SetBounds(m, y, largura - 2 * m, sd.Height + Tema.S(4));
                    Controls.Add(lDepois);
                    y = lDepois.Bottom + Tema.S(16);
                }
                else y += Tema.S(6);
            }

            if (comEntrada)
            {
                Entrada = new TextBox();
                Entrada.BorderStyle = BorderStyle.FixedSingle;
                Entrada.BackColor = Tema.Console;
                Entrada.ForeColor = Tema.Texto;
                Entrada.Font = Tema.Fonte(10f, FontStyle.Regular);
                int lEntrada = largura - 2 * m - (comPasta ? Tema.S(118) : 0);
                Entrada.SetBounds(m, y, lEntrada, Tema.S(28));
                Controls.Add(Entrada);
                if (comPasta)
                {
                    BotaoNeon bp = new BotaoNeon();
                    bp.Text = "Procurar...";
                    bp.Preenchido = false;
                    bp.Cor = cor;
                    bp.Font = Tema.FonteSemi(9f);
                    bp.BackColor = Tema.Cartao;
                    bp.SetBounds(Entrada.Right + Tema.S(8), y - Tema.S(2), Tema.S(110), Entrada.Height + Tema.S(4));
                    bp.Click += delegate
                    {
                        using (FolderBrowserDialog fd = new FolderBrowserDialog())
                        {
                            fd.Description = "Escolha a pasta";
                            fd.ShowNewFolderButton = false;
                            if (fd.ShowDialog(this) == DialogResult.OK) Entrada.Text = fd.SelectedPath;
                        }
                    };
                    Controls.Add(bp);
                }
                y = Entrada.Bottom + Tema.S(18);
            }

            int hb = Tema.S(38);
            int x = largura - m;
            for (int i = botoes.Length - 1; i >= 0; i--)
            {
                BotaoNeon b = new BotaoNeon();
                b.Text = botoes[i];
                b.Cor = cor;
                b.BackColor = Tema.Cartao;
                b.Preenchido = (i == 0);
                Size tb = TextRenderer.MeasureText(botoes[i], b.Font);
                int lb = Math.Max(Tema.S(110), tb.Width + Tema.S(36));
                x -= lb;
                b.SetBounds(x, y, lb, hb);
                int indice = i;
                b.Click += delegate { Tag = indice; DialogResult = DialogResult.OK; Close(); };
                Controls.Add(b);
                if (i == botaoPadrao && !comEntrada) ActiveControl = b;
                x -= Tema.S(10);
            }
            if (comEntrada) ActiveControl = Entrada;
            y += hb + Tema.S(22);

            ClientSize = new Size(largura, y);
            Tag = -1;

            MouseDown += Arrastar_Down; MouseMove += Arrastar_Move; MouseUp += Arrastar_Up;
        }

        void Arrastar_Down(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) { arrastando = true; arrasteInicio = Cursor.Position; } }
        void Arrastar_Move(object s, MouseEventArgs e)
        {
            if (!arrastando) return;
            Point p = Cursor.Position;
            Location = new Point(Location.X + p.X - arrasteInicio.X, Location.Y + p.Y - arrasteInicio.Y);
            arrasteInicio = p;
        }
        void Arrastar_Up(object s, MouseEventArgs e) { arrastando = false; }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { Tag = -1; DialogResult = DialogResult.Cancel; Close(); e.Handled = true; return; }
            if (e.KeyCode == Keys.Enter && Entrada != null && Entrada.Focused) { Tag = 0; DialogResult = DialogResult.OK; Close(); e.Handled = true; return; }
            base.OnKeyDown(e);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            Tema.Qualidade(g);
            using (Pen pen = new Pen(Tema.ComAlfa(cor, 200), Tema.Sf(1.5f)))
                g.DrawRectangle(pen, Tema.Sf(0.75f), Tema.Sf(0.75f), Width - Tema.Sf(1.5f), Height - Tema.Sf(1.5f));
            using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(0, 0, Width, Tema.S(4)), cor, Tema.Misturar(cor, Tema.Roxo, 0.6f), LinearGradientMode.Horizontal))
                g.FillRectangle(b, 0, 0, Width, Tema.S(4));
        }

        static int Mostrar(IWin32Window dono, JanelaNeon j)
        {
            if (dono == null) j.StartPosition = FormStartPosition.CenterScreen;
            j.ShowDialog(dono);
            return (int)j.Tag;
        }

#if TESTE
        // So para o teste automatico: desenha uma pergunta de exemplo num arquivo.
        public static void CapturarDemo(string arquivo)
        {
            CapturarDemo(arquivo, "Limpar Cache do PC pergunta:",
                "Salve seu progresso em qualquer jogo aberto.\nO script vai FECHAR sozinho o Steam, launchers e os painéis de driver\nlistados acima para garantir que nenhum cache fique bloqueado.\n\nDeseja continuar?",
                "Sim", "Não");
        }

        public static void CapturarDemo(string arquivo, string titulo, string mensagem, string sim, string nao,
            string codigo = null, string depois = null)
        {
            CapturarDemo(arquivo, titulo, mensagem, new string[] { sim, nao }, codigo, depois);
        }

        public static void CapturarDemo(string arquivo, string titulo, string mensagem, string[] botoes,
            string codigo, string depois)
        {
            using (JanelaNeon j = new JanelaNeon(Tema.Rosa, titulo, mensagem,
                botoes, botoes.Length - 1, false, false, codigo, depois))
            {
                j.StartPosition = FormStartPosition.Manual;
                j.Location = new Point(SystemInformation.VirtualScreen.Left - j.Width - 300, SystemInformation.VirtualScreen.Top);
                j.ShowInTaskbar = false;
                j.Show();
                Application.DoEvents();
                using (Bitmap b = new Bitmap(j.Width, j.Height))
                {
                    j.DrawToBitmap(b, new Rectangle(0, 0, j.Width, j.Height));
                    b.Save(arquivo, System.Drawing.Imaging.ImageFormat.Png);
                }
                j.Close();
            }
        }
#endif

        // Devolve true se clicou no primeiro botao.
        public static bool Perguntar(IWin32Window dono, Color cor, string titulo, string mensagem, string sim, string nao)
        {
            using (JanelaNeon j = new JanelaNeon(cor, titulo, mensagem, new string[] { sim, nao }, 1, false, false))
                return Mostrar(dono, j) == 0;
        }

        // Janela com um codigo selecionavel (ex.: SHA256, pode ser null) e um texto embaixo dele.
        // Devolve o indice do botao clicado (-1 = fechou com Esc). O ultimo botao e o padrao.
        public static int MostrarComCodigo(IWin32Window dono, Color cor, string titulo, string mensagem,
            string codigo, string depois, string[] botoes)
        {
            using (JanelaNeon j = new JanelaNeon(cor, titulo, mensagem, botoes, botoes.Length - 1, false, false, codigo, depois))
                return Mostrar(dono, j);
        }

        public static void Avisar(IWin32Window dono, Color cor, string titulo, string mensagem)
        {
            using (JanelaNeon j = new JanelaNeon(cor, titulo, mensagem, new string[] { "OK" }, 0, false, false))
                Mostrar(dono, j);
        }

        // Devolve o texto digitado, ou null se cancelou.
        public static string PedirTexto(IWin32Window dono, Color cor, string titulo, string mensagem, bool comPasta)
        {
            using (JanelaNeon j = new JanelaNeon(cor, titulo, mensagem, new string[] { "Confirmar", "Cancelar" }, 0, true, comPasta))
            {
                int r = Mostrar(dono, j);
                if (r != 0) return null;
                return j.Entrada.Text;
            }
        }
    }
}
