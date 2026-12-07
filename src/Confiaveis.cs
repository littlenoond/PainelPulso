// Lista de programas confiaveis do cartao "Verificar Processos":
// itens que o usuario ja revisou deixam de aparecer como suspeitos,
// a nao ser que o arquivo do programa mude depois (o script compara o SHA256).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace PainelPulso
{
    public sealed class ItemVerificado
    {
        public string Status;    // SUSPEITO ou CONFIAVEL (como saiu na ultima verificacao)
        public string Chave;
        public string Hash;
        public string Categoria;
        public string Nome;
        public string Comando;
        public string Motivo;
        public bool SoNaLista;   // esta na lista, mas nao apareceu na ultima verificacao
    }

    public static class ListaConfiaveis
    {
        public static string ArquivoLista { get { return Path.Combine(Historico.PastaDados, "confiaveis.txt"); } }
        public static string ArquivoUltima { get { return Path.Combine(Historico.PastaDados, "ultima-verificacao.txt"); } }

        // chave -> { hash, nome }
        public static Dictionary<string, string[]> Ler()
        {
            Dictionary<string, string[]> r = new Dictionary<string, string[]>();
            try
            {
                if (!File.Exists(ArquivoLista)) return r;
                foreach (string linha in File.ReadAllLines(ArquivoLista, Encoding.UTF8))
                {
                    string[] p = linha.Split('\t');
                    if (p.Length < 2 || p[1].Length == 0) continue;
                    r[p[1]] = new string[] { p[0], p.Length > 2 ? p[2] : p[1] };
                }
            }
            catch { }
            return r;
        }

        public static int Quantidade { get { return Ler().Count; } }

        public static List<ItemVerificado> LerUltimaVerificacao()
        {
            List<ItemVerificado> r = new List<ItemVerificado>();
            try
            {
                if (!File.Exists(ArquivoUltima)) return r;
                foreach (string linha in File.ReadAllLines(ArquivoUltima, Encoding.UTF8))
                {
                    string[] p = linha.Split('\t');
                    if (p.Length < 7 || p[1].Length == 0) continue;
                    ItemVerificado i = new ItemVerificado();
                    i.Status = p[0]; i.Chave = p[1]; i.Hash = p[2]; i.Categoria = p[3];
                    i.Nome = p[4]; i.Comando = p[5]; i.Motivo = p[6];
                    r.Add(i);
                }
            }
            catch { }
            return r;
        }

        static string Limpo(string s) { return (s ?? "").Replace("\t", " ").Replace("\r", " ").Replace("\n", " "); }

        public static void Salvar(List<ItemVerificado> marcados)
        {
            Directory.CreateDirectory(Historico.PastaDados);
            List<string> linhas = new List<string>();
            HashSet<string> vistas = new HashSet<string>();
            foreach (ItemVerificado i in marcados)
            {
                if (!vistas.Add(i.Chave)) continue;
                linhas.Add(Limpo(i.Hash) + "\t" + Limpo(i.Chave) + "\t" + Limpo(i.Nome));
            }
            File.WriteAllLines(ArquivoLista, linhas.ToArray(), new UTF8Encoding(true));
        }
    }

    // Janela onde o usuario marca/desmarca os itens confiaveis.
    public class JanelaConfiaveis : Form
    {
        readonly Color cor;
        readonly List<KeyValuePair<CaixaNeon, ItemVerificado>> linhas = new List<KeyValuePair<CaixaNeon, ItemVerificado>>();
        Point arrasteInicio;
        bool arrastando;

        public JanelaConfiaveis(Color cor)
        {
            this.cor = cor;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            KeyPreview = true;
            BackColor = Tema.Cartao;
            Font = Tema.Fonte(9.5f, FontStyle.Regular);
            Text = "Programas confiáveis";
            DoubleBuffered = true;

            int largura = Tema.S(640);
            int m = Tema.S(26);
            int y = Tema.S(24);

            Label lTitulo = NovoRotulo("Programas confiáveis", Tema.FonteSemi(13f), cor);
            lTitulo.SetBounds(m, y, largura - 2 * m, Tema.S(28));
            lTitulo.MouseDown += Arrastar_Down; lTitulo.MouseMove += Arrastar_Move; lTitulo.MouseUp += Arrastar_Up;
            Controls.Add(lTitulo);
            y = lTitulo.Bottom + Tema.S(8);

            string explicacao =
                "Marque os itens que você reconhece. Na próxima verificação eles não contam mais como suspeitos.\n" +
                "Se o programa de um item marcado mudar (atualização ou troca do arquivo), ele volta a aparecer como suspeito para você conferir.";
            Label lMsg = NovoRotulo(explicacao, Font, Tema.Texto);
            Size sm = TextRenderer.MeasureText(explicacao, lMsg.Font, new Size(largura - 2 * m, 1000), TextFormatFlags.WordBreak);
            lMsg.SetBounds(m, y, largura - 2 * m, sm.Height + Tema.S(4));
            Controls.Add(lMsg);
            y = lMsg.Bottom + Tema.S(14);

            List<ItemVerificado> itens = MontarItens();

            Panel lista = new Panel();
            lista.BackColor = Tema.Console;
            lista.AutoScroll = true;
            int alturaLinha = Tema.S(48);
            int hLista = itens.Count == 0 ? Tema.S(70) : Math.Min(Tema.S(400), itens.Count * alturaLinha + Tema.S(12));
            lista.SetBounds(m, y, largura - 2 * m, hLista);
            Controls.Add(lista);

            if (itens.Count == 0)
            {
                Label vazio = NovoRotulo("Nenhum item suspeito na última verificação.\nRode \"Verificar Processos\" e volte aqui se aparecer algum.", Font, Tema.TextoSuave);
                vazio.BackColor = Tema.Console;
                vazio.SetBounds(Tema.S(14), Tema.S(12), lista.Width - Tema.S(28), hLista - Tema.S(20));
                lista.Controls.Add(vazio);
            }
            else
            {
                int ly = Tema.S(6);
                int larguraUtil = lista.Width - Tema.S(28) - SystemInformation.VerticalScrollBarWidth;
                foreach (ItemVerificado i in itens)
                {
                    CaixaNeon c = new CaixaNeon();
                    c.Cor = cor;
                    c.BackColor = Tema.Console;
                    c.Font = Tema.FonteSemi(9.5f);
                    c.Text = i.Nome + "   ·   " + NomeCategoria(i.Categoria);
                    c.Marcado = i.Status == "CONFIAVEL" || i.SoNaLista;
                    c.SetBounds(Tema.S(10), ly, larguraUtil, Tema.S(22));
                    lista.Controls.Add(c);

                    string detalhe = MotivoCurto(i.Motivo) + " · " + i.Comando;
                    Color corDetalhe = Tema.TextoApagado;
                    if (i.SoNaLista) detalhe = "Não apareceu na última verificação · " + i.Comando;
                    else if (i.Motivo != null && i.Motivo.StartsWith("O PROGRAMA MUDOU"))
                    {
                        detalhe = "O programa mudou desde que você marcou (pode ser só uma atualização) · " + i.Comando;
                        corDetalhe = Tema.Pessego;
                    }
                    Label d = NovoRotulo(detalhe, Tema.Fonte(8.5f, FontStyle.Regular), corDetalhe);
                    d.BackColor = Tema.Console;
                    d.AutoEllipsis = true;
                    d.SetBounds(Tema.S(36), ly + Tema.S(22), larguraUtil - Tema.S(26), Tema.S(18));
                    lista.Controls.Add(d);

                    linhas.Add(new KeyValuePair<CaixaNeon, ItemVerificado>(c, i));
                    ly += alturaLinha;
                }
                // margem no fim da rolagem
                Label fim = new Label();
                fim.SetBounds(0, ly, 1, Tema.S(6));
                fim.BackColor = Tema.Console;
                lista.Controls.Add(fim);
            }
            y = lista.Bottom + Tema.S(18);

            int hb = Tema.S(38);
            BotaoNeon cancelar = NovoBotao("Cancelar", false);
            BotaoNeon salvar = NovoBotao(itens.Count == 0 ? "OK" : "Salvar", true);
            int lb = Tema.S(120);
            salvar.SetBounds(largura - m - lb, y, lb, hb);
            cancelar.SetBounds(salvar.Left - Tema.S(10) - lb, y, lb, hb);
            cancelar.Visible = itens.Count > 0;
            salvar.Click += delegate { if (Salvar()) { DialogResult = DialogResult.OK; Close(); } };
            cancelar.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(salvar);
            Controls.Add(cancelar);
            ActiveControl = salvar;
            y += hb + Tema.S(22);

            ClientSize = new Size(largura, y);
            MouseDown += Arrastar_Down; MouseMove += Arrastar_Move; MouseUp += Arrastar_Up;
        }

        static string NomeCategoria(string c)
        {
            switch ((c ?? "").ToLowerInvariant())
            {
                case "registro": return "Registro";
                case "startup": return "Pasta de inicialização";
                case "tarefa agendada": return "Tarefa agendada";
                case "servico": return "Serviço";
                case "wmi": return "WMI";
                case "processo em execucao": return "Processo rodando agora";
                case "extensao de navegador": return "Extensão de navegador";
                case "hosts / rede": return "Hosts / rede";
                default: return c ?? "";
            }
        }

        // Resume o motivo do alerta para caber numa linha (o texto completo fica no relatório).
        static string MotivoCurto(string m)
        {
            m = m ?? "";
            if (m.Contains("DESATIVADO no Gerenciador")) return "Desativado no Gerenciador de Tarefas, mas rodando";
            if (m.Contains("segundo plano sem interface")) return "Roda em segundo plano, sem assinatura digital";
            if (m.Contains("Arquivo nao encontrado")) return "O programa não existe mais no disco";
            if (m.Contains("OCULTA")) return "Tarefa escondida do Agendador";
            if (m.Contains("Hosts")) return "Redirecionamento no arquivo Hosts";
            if (m.Contains("proxy") || m.Contains("Proxy")) return "Proxy configurado";
            if (m.Contains("loja oficial")) return "Extensão fora da loja oficial";
            if (m.Contains("WMI")) return "Gatilho WMI";
            if (m.Contains("pasta incomum")) return "Roda de uma pasta incomum";
            if (m.Contains("Sem assinatura")) return "Sem assinatura digital";
            int corte = m.IndexOf(" | ");
            return corte > 0 ? m.Substring(0, corte) : m;
        }

        // Itens da ultima verificacao + os da lista que nao apareceram nela (para poder desmarcar).
        static List<ItemVerificado> MontarItens()
        {
            List<ItemVerificado> itens = ListaConfiaveis.LerUltimaVerificacao();
            Dictionary<string, string[]> lista = ListaConfiaveis.Ler();
            HashSet<string> vistos = new HashSet<string>();
            foreach (ItemVerificado i in itens) vistos.Add(i.Chave);
            foreach (KeyValuePair<string, string[]> kv in lista)
            {
                if (vistos.Contains(kv.Key)) continue;
                ItemVerificado i = new ItemVerificado();
                i.Status = "CONFIAVEL"; i.Chave = kv.Key; i.Hash = kv.Value[0]; i.Nome = kv.Value[1];
                string[] partes = kv.Key.Split('|');
                i.Categoria = partes.Length > 0 ? partes[0] : "";
                i.Comando = partes.Length > 2 ? string.Join("|", partes, 2, partes.Length - 2) : "";
                i.Motivo = "";
                i.SoNaLista = true;
                itens.Add(i);
            }
            return itens;
        }

        bool Salvar()
        {
            if (linhas.Count == 0) return true;
            List<ItemVerificado> marcados = new List<ItemVerificado>();
            foreach (KeyValuePair<CaixaNeon, ItemVerificado> kv in linhas) if (kv.Key.Marcado) marcados.Add(kv.Value);
            try { ListaConfiaveis.Salvar(marcados); return true; }
            catch (Exception ex)
            {
                JanelaNeon.Avisar(this, Tema.Erro, "Programas confiáveis", "Não consegui salvar a lista:\n\n" + ex.Message);
                return false;
            }
        }

        Label NovoRotulo(string texto, Font fonte, Color corTexto)
        {
            Label l = new Label();
            l.Text = texto;
            l.Font = fonte;
            l.ForeColor = corTexto;
            l.BackColor = Tema.Cartao;
            l.AutoSize = false;
            l.UseMnemonic = false;
            return l;
        }

        BotaoNeon NovoBotao(string texto, bool preenchido)
        {
            BotaoNeon b = new BotaoNeon();
            b.Text = texto;
            b.Cor = cor;
            b.BackColor = Tema.Cartao;
            b.Preenchido = preenchido;
            return b;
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
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); e.Handled = true; return; }
            base.OnKeyDown(e);
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); Activate(); }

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

        // Abre a janela. Devolve true se salvou.
        public static bool Mostrar(IWin32Window dono, Color cor)
        {
            using (JanelaConfiaveis j = new JanelaConfiaveis(cor))
            {
                if (dono == null) j.StartPosition = FormStartPosition.CenterScreen;
                return j.ShowDialog(dono) == DialogResult.OK;
            }
        }

#if TESTE
        public static void CapturarDemo(string arquivo)
        {
            using (JanelaConfiaveis j = new JanelaConfiaveis(Tema.Ciano))
            {
                j.StartPosition = FormStartPosition.Manual;
                j.Location = new Point(SystemInformation.VirtualScreen.Left - j.Width - 300, SystemInformation.VirtualScreen.Top);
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
    }
}
