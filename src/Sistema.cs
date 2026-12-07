// Integracao com o Windows: progresso no icone da barra de tarefas, piscar/som de aviso,
// historico da ultima execucao, versao do painel e religar servicos.
using System;
using System.Collections.Generic;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text;
using System.Windows.Forms;

namespace PainelPulso
{
    public enum EstadoTarefa { Nenhum = 0, Indeterminado = 1, Normal = 2, Erro = 4, Pausado = 8 }

    // Barra de progresso dentro do icone do painel na barra de tarefas (verde/vermelho/amarelo).
    public static class BarraDeTarefas
    {
        [ComImport, Guid("ea1afb91-9e28-4b86-90e9-9e9f8a5eefaf"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ITaskbarList3
        {
            [PreserveSig] int HrInit();
            [PreserveSig] int AddTab(IntPtr hwnd);
            [PreserveSig] int DeleteTab(IntPtr hwnd);
            [PreserveSig] int ActivateTab(IntPtr hwnd);
            [PreserveSig] int SetActiveAlt(IntPtr hwnd);
            [PreserveSig] int MarkFullscreenWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool fullscreen);
            [PreserveSig] int SetProgressValue(IntPtr hwnd, ulong completed, ulong total);
            [PreserveSig] int SetProgressState(IntPtr hwnd, int flags);
        }

        [ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090"), ClassInterface(ClassInterfaceType.None)]
        class TaskbarList { }

        static ITaskbarList3 lista;
        static bool indisponivel;

        static ITaskbarList3 Obter()
        {
            if (lista == null && !indisponivel)
            {
                try
                {
                    lista = (ITaskbarList3)new TaskbarList();
                    lista.HrInit();
                }
                catch { indisponivel = true; lista = null; }
            }
            return lista;
        }

        public static void Definir(IntPtr janela, EstadoTarefa estado, float percentual)
        {
            if (janela == IntPtr.Zero) return;
            ITaskbarList3 l = Obter();
            if (l == null) return;
            try
            {
                l.SetProgressState(janela, (int)estado);
                if (estado == EstadoTarefa.Normal || estado == EstadoTarefa.Erro || estado == EstadoTarefa.Pausado)
                {
                    if (percentual < 1) percentual = 1;
                    if (percentual > 100) percentual = 100;
                    l.SetProgressValue(janela, (ulong)(percentual * 10), 1000);
                }
            }
            catch { }
        }
    }

    public static class Aviso
    {
        [StructLayout(LayoutKind.Sequential)]
        struct FLASHWINFO
        {
            public uint cbSize;
            public IntPtr hwnd;
            public uint dwFlags;
            public uint uCount;
            public uint dwTimeout;
        }

        [DllImport("user32.dll")] static extern bool FlashWindowEx(ref FLASHWINFO pwfi);
        const uint FLASHW_ALL = 3, FLASHW_TIMERNOFG = 12;

        // Pisca o icone na barra de tarefas ate o usuario voltar para o painel.
        public static void Piscar(Form f)
        {
            if (f == null || !f.IsHandleCreated) return;
            if (Form.ActiveForm != null && (Form.ActiveForm == f || Form.ActiveForm.Owner == f)) return;
            try
            {
                FLASHWINFO i = new FLASHWINFO();
                i.cbSize = (uint)Marshal.SizeOf(typeof(FLASHWINFO));
                i.hwnd = f.Handle;
                i.dwFlags = FLASHW_ALL | FLASHW_TIMERNOFG;
                i.uCount = 0;
                i.dwTimeout = 0;
                FlashWindowEx(ref i);
            }
            catch { }
        }

        public static void SomFim(EstadoCartao e)
        {
            try
            {
                if (e == EstadoCartao.Concluido) SystemSounds.Asterisk.Play();
                else if (e == EstadoCartao.Erro) SystemSounds.Hand.Play();
            }
            catch { }
        }

        public static void SomPergunta()
        {
            try { SystemSounds.Exclamation.Play(); } catch { }
        }
    }

    public sealed class RegistroExecucao
    {
        public DateTime Quando;
        public EstadoCartao Estado;
        public string Mensagem;
        public string Arquivo; // relatorio ou log gerado (pode ser null)
    }

    // Guarda a ultima execucao de cada cartao em %LOCALAPPDATA%\PainelPulso\historico.txt
    public static class Historico
    {
        public static string PastaDados
        {
            get
            {
#if TESTE
                string teste = Environment.GetEnvironmentVariable("PAINELPULSO_DADOS");
                if (!string.IsNullOrEmpty(teste)) return teste;
#endif
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PainelPulso");
            }
        }

        static string Arquivo { get { return Path.Combine(PastaDados, "historico.txt"); } }

        static string Limpo(string s)
        {
            if (s == null) return "";
            return s.Replace("\t", " ").Replace("\r", " ").Replace("\n", " ");
        }

        public static Dictionary<string, RegistroExecucao> Ler()
        {
            Dictionary<string, RegistroExecucao> r = new Dictionary<string, RegistroExecucao>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(Arquivo)) return r;
                foreach (string linha in File.ReadAllLines(Arquivo, Encoding.UTF8))
                {
                    string[] p = linha.Split('\t');
                    if (p.Length < 5) continue;
                    long ticks;
                    EstadoCartao estado;
                    if (!long.TryParse(p[1], out ticks)) continue;
                    if (!Enum.TryParse(p[2], out estado)) continue;
                    RegistroExecucao e = new RegistroExecucao();
                    e.Quando = new DateTime(ticks, DateTimeKind.Local);
                    e.Estado = estado;
                    e.Arquivo = p[3].Length > 0 ? p[3] : null;
                    e.Mensagem = p[4];
                    r[p[0]] = e;
                }
            }
            catch { }
            return r;
        }

        public static void Salvar(string id, RegistroExecucao e)
        {
            try
            {
                Dictionary<string, RegistroExecucao> todos = Ler();
                todos[id] = e;
                Directory.CreateDirectory(PastaDados);
                List<string> linhas = new List<string>();
                foreach (KeyValuePair<string, RegistroExecucao> kv in todos)
                    linhas.Add(kv.Key + "\t" + kv.Value.Quando.Ticks + "\t" + kv.Value.Estado + "\t" + Limpo(kv.Value.Arquivo) + "\t" + Limpo(kv.Value.Mensagem));
                File.WriteAllLines(Arquivo, linhas.ToArray(), new UTF8Encoding(true));
            }
            catch { }
        }

        // "hoje 22:10", "ontem 09:03" ou "03/12 18:40"
        public static string Quando(DateTime d)
        {
            DateTime hoje = DateTime.Today;
            if (d.Date == hoje) return "hoje " + d.ToString("HH:mm");
            if (d.Date == hoje.AddDays(-1)) return "ontem " + d.ToString("HH:mm");
            if (d.Year == hoje.Year) return d.ToString("dd/MM HH:mm");
            return d.ToString("dd/MM/yyyy HH:mm");
        }
    }

    public static class Versao
    {
        public const string Numero = "1.5.1";

        // Data em que o .exe foi compilado (gravada pelo compilador no cabecalho do arquivo).
        // Os scripts vao dentro do .exe na mesma hora, entao e tambem a data deles.
        public static DateTime Compilado
        {
            get
            {
                try
                {
                    byte[] b = new byte[2048];
                    using (FileStream fs = new FileStream(Application.ExecutablePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        fs.Read(b, 0, b.Length);
                    int pe = BitConverter.ToInt32(b, 0x3C);
                    if (pe > 0 && pe + 12 < b.Length && b[pe] == 'P' && b[pe + 1] == 'E')
                    {
                        uint segundos = BitConverter.ToUInt32(b, pe + 8);
                        return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(segundos).ToLocalTime();
                    }
                }
                catch { }
                try { return File.GetLastWriteTime(Application.ExecutablePath); } catch { return DateTime.MinValue; }
            }
        }
    }

    // Versao do driver de video (lida do registro, sem precisar de admin) e a versao
    // com que o cache de shaders foi limpo pela ultima vez. Se forem diferentes, o
    // cartao "Limpar Cache do PC" recomenda limpar (driver novo = cache velho).
    public sealed class PlacaVideo
    {
        public string Nome;           // "AMD Radeon RX 6650 XT"
        public string VersaoWindows;  // "32.0.21025.10016" (formato do Gerenciador de Dispositivos)
        public string VersaoAmigavel; // "Adrenalin 25.9.1", "566.36" (NVIDIA) ou a propria versao do Windows
        public string Fabricante;     // "AMD", "NVIDIA", "Intel" ou o nome do provedor
        public bool Basica;           // adaptador basico/remoto da Microsoft (sem driver do fabricante)
        public string Origem;         // de onde veio a informacao (para o diagnostico)

        public string Chave { get { return Nome + "|" + VersaoWindows; } }

        // "AMD Radeon RX 6650 XT · Adrenalin 25.9.1 (driver 32.0.21025.10016)"
        public string Descricao
        {
            get
            {
                if (string.IsNullOrEmpty(VersaoWindows)) return Nome + " · versão do driver desconhecida";
                if (VersaoAmigavel == VersaoWindows) return Nome + " · driver " + VersaoWindows;
                return Nome + " · " + VersaoAmigavel + " (driver " + VersaoWindows + ")";
            }
        }
    }

    // Placas de video instaladas e a versao do driver de cada uma (sem precisar de admin), e a
    // versao com que o cache de shaders foi limpo pela ultima vez. Se forem diferentes, o
    // cartao "Limpar Cache do PC" recomenda limpar (driver novo = cache velho).
    public static class DriverVideo
    {
        const string GuidVideo = "{4d36e968-e325-11ce-bfc1-08002be10318}";
        const string ClasseVideo = @"SYSTEM\CurrentControlSet\Control\Class\" + GuidVideo;

        static string Arquivo { get { return Path.Combine(Historico.PastaDados, "driver-video.txt"); } }

        static List<PlacaVideo> cache;
        static DateTime cacheQuando;

        // So as placas que estao no PC agora (pelo WMI). Entradas de placas que ja foram
        // removidas continuam no registro e por isso nao servem de lista.
        public static List<PlacaVideo> Placas()
        {
            if (cache != null && (DateTime.Now - cacheQuando).TotalSeconds < 15) return cache;
            List<PlacaVideo> r = new List<PlacaVideo>();
            try
            {
                using (System.Management.ManagementObjectSearcher s = new System.Management.ManagementObjectSearcher(
                    "SELECT Name, DriverVersion, PNPDeviceID, AdapterCompatibility FROM Win32_VideoController"))
                using (System.Management.ManagementObjectCollection itens = s.Get())
                {
                    foreach (System.Management.ManagementBaseObject o in itens)
                    {
                        PlacaVideo p = new PlacaVideo();
                        p.Nome = Texto(o["Name"]);
                        p.VersaoWindows = Texto(o["DriverVersion"]);
                        p.Fabricante = Texto(o["AdapterCompatibility"]);
                        p.Origem = "WMI";
                        CompletarPeloRegistro(p, Texto(o["PNPDeviceID"]));
                        Finalizar(p);
                        if (p.Nome.Length > 0) r.Add(p);
                    }
                }
            }
            catch { r.Clear(); }
            if (r.Count == 0) r = PlacasPeloRegistro(); // WMI quebrado: plano B
            r.Sort(delegate(PlacaVideo a, PlacaVideo b) { return string.Compare(a.Chave, b.Chave, StringComparison.OrdinalIgnoreCase); });
            cache = r;
            cacheQuando = DateTime.Now;
            return r;
        }

        static string Texto(object o) { return o == null ? "" : o.ToString().Trim(); }

        // Pela chave do dispositivo, acha a chave do driver (onde a AMD guarda a versao do Adrenalin).
        static void CompletarPeloRegistro(PlacaVideo p, string pnp)
        {
            if (string.IsNullOrEmpty(pnp)) return;
            try
            {
                string driver;
                using (Microsoft.Win32.RegistryKey e = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + pnp))
                    driver = e == null ? null : e.GetValue("Driver") as string;
                if (driver == null || !driver.StartsWith(GuidVideo, StringComparison.OrdinalIgnoreCase)) return;
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + driver))
                    LerChaveDriver(p, k);
                p.Origem = "WMI + registro";
            }
            catch { }
        }

        static void LerChaveDriver(PlacaVideo p, Microsoft.Win32.RegistryKey k)
        {
            if (k == null) return;
            string desc = k.GetValue("DriverDesc") as string;
            string versao = k.GetValue("DriverVersion") as string;
            string provedor = k.GetValue("ProviderName") as string;
            string radeon = k.GetValue("RadeonSoftwareVersion") as string;
            // o nome e a versao do registro sao os mesmos que ficaram gravados nas versoes antigas do painel
            if (!string.IsNullOrEmpty(desc)) p.Nome = desc.Trim();
            if (!string.IsNullOrEmpty(versao)) p.VersaoWindows = versao.Trim();
            if (!string.IsNullOrEmpty(provedor)) p.Fabricante = provedor.Trim();
            if (!string.IsNullOrEmpty(radeon)) p.VersaoAmigavel = "Adrenalin " + radeon.Trim();
        }

        static List<PlacaVideo> PlacasPeloRegistro()
        {
            List<PlacaVideo> r = new List<PlacaVideo>();
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(ClasseVideo))
                {
                    if (k == null) return r;
                    foreach (string sub in k.GetSubKeyNames())
                    {
                        if (sub.Length != 4) continue;
                        try
                        {
                            using (Microsoft.Win32.RegistryKey s = k.OpenSubKey(sub))
                            {
                                PlacaVideo p = new PlacaVideo();
                                p.Nome = ""; p.VersaoWindows = ""; p.Fabricante = "";
                                p.Origem = "registro (WMI indisponível; pode incluir placa já removida)";
                                LerChaveDriver(p, s);
                                Finalizar(p);
                                if (p.Nome.Length > 0) r.Add(p);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return r;
        }

        static void Finalizar(PlacaVideo p)
        {
            string tudo = (p.Nome + " " + p.Fabricante).ToUpperInvariant();
            if (tudo.Contains("NVIDIA")) p.Fabricante = "NVIDIA";
            else if (tudo.Contains("AMD") || tudo.Contains("ADVANCED MICRO") || tudo.Contains("RADEON") || tudo.Contains("ATI ")) p.Fabricante = "AMD";
            else if (tudo.Contains("INTEL")) p.Fabricante = "Intel";
            p.Basica = tudo.Contains("MICROSOFT");
            if (p.VersaoAmigavel == null)
            {
                string nv = p.Fabricante == "NVIDIA" ? VersaoNvidia(p.VersaoWindows) : null;
                p.VersaoAmigavel = nv ?? p.VersaoWindows;
            }
        }

        // NVIDIA: 32.0.15.6636 -> 566.36 (os 5 ultimos digitos dos dois ultimos grupos).
        public static string VersaoNvidia(string v)
        {
            if (string.IsNullOrEmpty(v)) return null;
            string[] g = v.Split('.');
            if (g.Length != 4) return null;
            foreach (string x in g) foreach (char c in x) if (c < '0' || c > '9') return null;
            string d = g[2] + g[3].PadLeft(4, '0');
            if (d.Length < 5) return null;
            d = d.Substring(d.Length - 5);
            return d.Substring(0, 3).TrimStart('0') + "." + d.Substring(3);
        }

        // "AMD Radeon RX 6650 XT|32.0.21025.10016" (placas separadas por ";"), ou null se nao der para ler.
        // So placas com driver do fabricante (o adaptador basico da Microsoft nao tem cache de shaders).
        public static string Atual()
        {
            List<string> chaves = new List<string>();
            foreach (PlacaVideo p in Placas())
                if (!p.Basica && !string.IsNullOrEmpty(p.VersaoWindows)) chaves.Add(p.Chave);
            if (chaves.Count == 0) return null;
            chaves.Sort(StringComparer.OrdinalIgnoreCase);
            return string.Join(";", chaves.ToArray());
        }

        // Versoes amigaveis das placas cujo driver nao e o mesmo da ultima limpeza.
        public static string VersoesNovas(string ultimo)
        {
            HashSet<string> antes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (ultimo != null) foreach (string c in ultimo.Split(';')) antes.Add(c.Trim());
            List<string> v = new List<string>();
            foreach (PlacaVideo p in Placas())
                if (!p.Basica && !string.IsNullOrEmpty(p.VersaoWindows) && !antes.Contains(p.Chave)) v.Add(p.VersaoAmigavel);
            return v.Count == 0 ? null : string.Join(" + ", v.ToArray());
        }

        // Primeira linha: as chaves (usadas na comparacao). Segunda: como mostrar na tela.
        public static string UltimaLimpeza()
        {
            string[] l = LerArquivo();
            return l.Length > 0 ? l[0].Trim() : null;
        }

        public static string UltimaLimpezaAmigavel()
        {
            string[] l = LerArquivo();
            if (l.Length > 1 && l[1].Trim().Length > 0) return l[1].Trim();
            return l.Length > 0 ? Versoes(l[0].Trim()) : null;
        }

        static string[] LerArquivo()
        {
            try { return File.Exists(Arquivo) ? File.ReadAllLines(Arquivo, Encoding.UTF8) : new string[0]; }
            catch { return new string[0]; }
        }

        public static void RegistrarLimpeza(string driver)
        {
            if (string.IsNullOrEmpty(driver)) return;
            try
            {
                List<string> amigaveis = new List<string>();
                foreach (PlacaVideo p in Placas())
                    if (!p.Basica && !string.IsNullOrEmpty(p.VersaoWindows)) amigaveis.Add(p.VersaoAmigavel);
                Directory.CreateDirectory(Historico.PastaDados);
                File.WriteAllText(Arquivo, driver + Environment.NewLine + string.Join(" + ", amigaveis.ToArray()), new UTF8Encoding(true));
            }
            catch { }
        }

        // So as versoes, para mostrar na tela: "32.0.21025.10016" (NVIDIA ja convertida: "566.36")
        public static string Versoes(string driver)
        {
            if (string.IsNullOrEmpty(driver)) return "?";
            List<string> v = new List<string>();
            foreach (string placa in driver.Split(';'))
            {
                int i = placa.IndexOf('|');
                string versao = i >= 0 ? placa.Substring(i + 1) : placa;
                string nv = placa.ToUpperInvariant().Contains("NVIDIA") ? VersaoNvidia(versao) : null;
                v.Add(nv ?? versao);
            }
            return string.Join(" + ", v.ToArray());
        }
    }

    // Quem esta usando o PC x com que conta o painel roda. Se alguem eleva o painel com a senha
    // de OUTRA conta de administrador, os caches limpos seriam os dessa outra conta.
    public static class Contas
    {
        [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool WTSQuerySessionInformation(IntPtr servidor, int sessao, int classe, out IntPtr buffer, out int bytes);
        [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr p);
        const int WTSUserName = 5, WTSDomainName = 7;

        static string Info(int classe)
        {
            IntPtr b; int n;
            int sessao = System.Diagnostics.Process.GetCurrentProcess().SessionId;
            if (!WTSQuerySessionInformation(IntPtr.Zero, sessao, classe, out b, out n)) return null;
            try { return Marshal.PtrToStringUni(b); }
            finally { WTSFreeMemory(b); }
        }

        // "PC\Fulano" de quem fez login na tela, ou null se nao der para saber
        public static string UsuarioDaTela()
        {
            try
            {
                string u = Info(WTSUserName);
                if (string.IsNullOrEmpty(u)) return null;
                string d = Info(WTSDomainName);
                return string.IsNullOrEmpty(d) ? u : d + "\\" + u;
            }
            catch { return null; }
        }

        public static string UsuarioDoPainel()
        {
            try { return System.Security.Principal.WindowsIdentity.GetCurrent().Name; }
            catch { return Environment.UserDomainName + "\\" + Environment.UserName; }
        }

        // Texto do aviso, ou null se for a mesma conta (ou se nao der para comparar)
        public static string AvisoOutraConta()
        {
            string tela = UsuarioDaTela();
            string painel = UsuarioDoPainel();
            if (tela == null || painel == null) return null;
            if (string.Equals(tela, painel, StringComparison.OrdinalIgnoreCase)) return null;
            return "O painel está rodando com a conta \"" + painel + "\", mas quem está usando o PC é \"" + tela +
                "\". Os caches limpos serão os da conta \"" + painel + "\", não os seus. Para limpar os seus, " +
                "entre no Windows com a sua conta e abra o painel por ela.";
        }
    }

    public static class Servicos
    {
        // Liga de novo um servico do Windows. Devolve o que aconteceu, em texto.
        public static string Religar(string nome)
        {
            try
            {
                using (ServiceController sc = new ServiceController(nome))
                {
                    sc.Refresh();
                    if (sc.Status == ServiceControllerStatus.Running) return "já estava ligado";
                    if (sc.Status != ServiceControllerStatus.StartPending) sc.Start();
                    sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(20));
                    return "religado";
                }
            }
            catch (System.ServiceProcess.TimeoutException)
            {
                return "demorou para responder (volta sozinho ao reiniciar o PC)";
            }
            catch (Exception ex)
            {
                return "não foi possível: " + ex.Message;
            }
        }
    }
}
