// Identidade visual do Painel Pulso: cores da paleta, fontes e funcoes de desenho.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace PainelPulso
{
    public static class Tema
    {
        // Paleta
        public static readonly Color Rosa = ColorTranslator.FromHtml("#FF5CA8");    // Sunset Pink
        public static readonly Color Ciano = ColorTranslator.FromHtml("#00F0FF");   // Vice Cyan
        public static readonly Color Roxo = ColorTranslator.FromHtml("#BC6CFF");    // Neon Purple
        public static readonly Color Pessego = ColorTranslator.FromHtml("#FFB86B"); // Miami Peach
        public static readonly Color Noite = ColorTranslator.FromHtml("#0B0F2B");   // Ocean Night

        // Derivadas da paleta (tons do fundo e do texto)
        public static readonly Color Fundo = Noite;
        public static readonly Color Cartao = ColorTranslator.FromHtml("#131942");
        public static readonly Color CartaoBorda = ColorTranslator.FromHtml("#262E66");
        public static readonly Color Trilho = ColorTranslator.FromHtml("#1D2453");
        public static readonly Color Console = ColorTranslator.FromHtml("#070A1F");
        public static readonly Color Texto = ColorTranslator.FromHtml("#EEF0FF");
        public static readonly Color TextoSuave = ColorTranslator.FromHtml("#9AA0D6");
        public static readonly Color TextoApagado = ColorTranslator.FromHtml("#5C6399");
        public static readonly Color Erro = ColorTranslator.FromHtml("#FF4D6D");

        public static float Escala = 1f;

        public static int S(int px) { return (int)Math.Round(px * Escala); }
        public static float Sf(float px) { return px * Escala; }

        // Escala = DPI do monitor, reduzida se a janela nao couber na tela.
        // Tudo (inclusive as fontes, em pixels) usa a mesma escala, entao nada se desalinha.
        public static void IniciarEscala(int larguraBase, int alturaBase)
        {
            float dpi = 1f;
            using (Bitmap b = new Bitmap(1, 1))
            using (Graphics g = Graphics.FromImage(b))
            {
                dpi = g.DpiX / 96f;
            }
            if (dpi < 1f) dpi = 1f;
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            float cabeL = area.Width * 0.96f / larguraBase;
            float cabeA = area.Height * 0.94f / alturaBase;
            Escala = Math.Min(dpi, Math.Min(cabeL, cabeA));
            if (Escala < 0.6f) Escala = 0.6f;
        }

        static Font Criar(string nome, float pt, FontStyle estilo, string reserva, FontStyle estiloReserva)
        {
            float px = pt * 96f / 72f * Escala;
            try
            {
                Font f = new Font(nome, px, estilo, GraphicsUnit.Pixel);
                if (string.Equals(f.Name, nome, StringComparison.OrdinalIgnoreCase)) return f;
                f.Dispose();
            }
            catch { }
            return new Font(reserva, px, estiloReserva, GraphicsUnit.Pixel);
        }

        public static Font Fonte(float pt, FontStyle estilo) { return Criar("Segoe UI", pt, estilo, "Microsoft Sans Serif", estilo); }
        public static Font FonteSemi(float pt) { return Criar("Segoe UI Semibold", pt, FontStyle.Regular, "Segoe UI", FontStyle.Bold); }
        public static Font FonteLogo(float pt) { return Criar("Segoe Script", pt, FontStyle.Bold, "Segoe UI", FontStyle.Bold | FontStyle.Italic); }
        public static Font FonteConsole(float pt) { return Criar("Cascadia Mono", pt, FontStyle.Regular, "Consolas", FontStyle.Regular); }
        public static Font FonteIcone(float pt) { return Criar("Segoe MDL2 Assets", pt, FontStyle.Regular, "Segoe UI Symbol", FontStyle.Regular); }
        public static bool TemFonteIcone()
        {
            using (Font f = new Font("Segoe MDL2 Assets", 10f)) return string.Equals(f.Name, "Segoe MDL2 Assets", StringComparison.OrdinalIgnoreCase);
        }

        public static GraphicsPath Arredondado(RectangleF r, float raio)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Min(raio * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f)
            {
                p.AddRectangle(r);
                return p;
            }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static Color ComAlfa(Color c, int alfa)
        {
            if (alfa < 0) alfa = 0;
            if (alfa > 255) alfa = 255;
            return Color.FromArgb(alfa, c.R, c.G, c.B);
        }

        public static Color Misturar(Color a, Color b, float t)
        {
            if (t < 0) t = 0;
            if (t > 1) t = 1;
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        // Brilho neon em volta de um retangulo arredondado.
        public static void Brilho(Graphics g, RectangleF r, float raio, Color cor, int camadas, int alfaMax)
        {
            for (int i = camadas; i >= 1; i--)
            {
                float exp = Sf(i * 1.6f);
                RectangleF rr = RectangleF.Inflate(r, exp, exp);
                using (GraphicsPath p = Arredondado(rr, raio + exp))
                using (Pen pen = new Pen(ComAlfa(cor, alfaMax * (camadas - i + 1) / (camadas * 3)), Sf(1.6f)))
                {
                    g.DrawPath(pen, p);
                }
            }
        }

        // Texto com brilho neon (usado no logo).
        public static void TextoNeon(Graphics g, string texto, Font f, Color cor, PointF pos)
        {
            for (int i = 6; i >= 1; i--)
            {
                using (Brush b = new SolidBrush(ComAlfa(cor, 14)))
                {
                    float o = Sf(i * 0.9f);
                    g.DrawString(texto, f, b, pos.X - o, pos.Y);
                    g.DrawString(texto, f, b, pos.X + o, pos.Y);
                    g.DrawString(texto, f, b, pos.X, pos.Y - o);
                    g.DrawString(texto, f, b, pos.X, pos.Y + o);
                }
            }
            using (Brush b = new SolidBrush(Misturar(cor, Color.White, 0.25f)))
            {
                g.DrawString(texto, f, b, pos);
            }
        }

        // Texto com letras espacadas (estilo "C O L O R  P A L E T T E").
        public static void TextoEspacado(Graphics g, string texto, Font f, Color cor, float x, float y, float espaco)
        {
            using (Brush b = new SolidBrush(cor))
            {
                foreach (char c in texto)
                {
                    string s = c.ToString();
                    g.DrawString(s, f, b, x, y, StringFormat.GenericTypographic);
                    SizeF sz = g.MeasureString(s == " " ? "n" : s, f, PointF.Empty, StringFormat.GenericTypographic);
                    x += sz.Width + espaco;
                }
            }
        }

        public static float LarguraEspacado(Graphics g, string texto, Font f, float espaco)
        {
            float x = 0;
            foreach (char c in texto)
            {
                string s = c.ToString();
                SizeF sz = g.MeasureString(s == " " ? "n" : s, f, PointF.Empty, StringFormat.GenericTypographic);
                x += sz.Width + espaco;
            }
            return x - espaco;
        }

        public static void Qualidade(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        }
    }

    // Base para controles desenhados a mao sem piscar.
    public class ControleDesenhado : Control
    {
        public ControleDesenhado()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }
    }
}
