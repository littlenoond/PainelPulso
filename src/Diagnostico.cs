// "Copiar diagnostico" (botao no Sobre): um texto com o que o painel encontrou neste PC, para
// comparar com o Gerenciador de Dispositivos e achar diferencas entre maquinas.
// So le informacoes; nao muda nada. O que nao der para ler aparece como "desconhecido".
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PainelPulso
{
    public static class Diagnostico
    {
        public static string Gerar(Painel painel, string hash)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("=== DIAGNÓSTICO DO PAINEL PULSO ===");
            sb.AppendLine("Gerado em: " + DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss"));
            sb.AppendLine();

            sb.AppendLine("[Painel]");
            DateTime compilado = Versao.Compilado;
            sb.AppendLine("Versão: " + Versao.Numero + (compilado > DateTime.MinValue ? " (compilada em " + compilado.ToString("dd/MM/yyyy HH:mm") + ")" : ""));
            sb.AppendLine("SHA256: " + (hash ?? "desconhecido"));
            sb.AppendLine("Pasta de trabalho: " + Historico.PastaDados);
            sb.AppendLine();

            sb.AppendLine("[Windows]");
            sb.AppendLine("Edição: " + Reg(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductName"));
            string build = Reg(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuild");
            string ubr = Reg(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "UBR");
            // O ProductName de muitos Windows 11 ainda diz "Windows 10": o build 22000+ e que mostra que e 11.
            int nBuild;
            string familia = int.TryParse(build, out nBuild) ? (nBuild >= 22000 ? "Windows 11" : "Windows 10 ou anterior") : "desconhecido";
            sb.AppendLine("Versão: " + Reg(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion") +
                " · build " + build + (ubr != "desconhecido" ? "." + ubr : "") + " · " + familia);
            sb.AppendLine("Sistema 64 bits: " + (Environment.Is64BitOperatingSystem ? "sim" : "não") +
                " · processador: " + (Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432") ?? Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE") ?? "desconhecido"));
            sb.AppendLine("Idioma: " + System.Globalization.CultureInfo.InstalledUICulture.Name);
            sb.AppendLine(".NET Framework: release " + Reg(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full", "Release") + " · CLR " + Environment.Version);
            try
            {
                System.Diagnostics.FileVersionInfo fv = System.Diagnostics.FileVersionInfo.GetVersionInfo(typeof(System.Management.Automation.PowerShell).Assembly.Location);
                sb.AppendLine("PowerShell (motor usado pelo painel): " + fv.ProductVersion);
            }
            catch { sb.AppendLine("PowerShell (motor usado pelo painel): desconhecido"); }
            try
            {
                using (Graphics g = painel.CreateGraphics())
                    sb.AppendLine("Escala da tela: " + Math.Round(g.DpiX / 96f * 100) + "%");
            }
            catch { sb.AppendLine("Escala da tela: desconhecida"); }
            sb.AppendLine();

            sb.AppendLine("[Contas]");
            bool admin = false;
            try { admin = new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator); } catch { }
            sb.AppendLine("Rodando como administrador: " + (admin ? "sim" : "não"));
            sb.AppendLine("Conta do painel: " + Contas.UsuarioDoPainel());
            sb.AppendLine("Conta de quem está no PC: " + (Contas.UsuarioDaTela() ?? "desconhecida"));
            string aviso = Contas.AvisoOutraConta();
            if (aviso != null) sb.AppendLine("ATENÇÃO: " + aviso);
            sb.AppendLine();

            sb.AppendLine("[Placas de vídeo]");
            List<PlacaVideo> placas = DriverVideo.Placas();
            if (placas.Count == 0) sb.AppendLine("Nenhuma placa informada pelo Windows (desconhecido).");
            foreach (PlacaVideo p in placas)
            {
                sb.AppendLine("• " + p.Nome);
                sb.AppendLine("    fabricante: " + Vazio(p.Fabricante) + (p.Basica ? " (adaptador básico da Microsoft, sem driver do fabricante)" : ""));
                sb.AppendLine("    driver (Windows): " + Vazio(p.VersaoWindows));
                sb.AppendLine("    driver (como o fabricante mostra): " + Vazio(p.VersaoAmigavel));
                sb.AppendLine("    fonte: " + p.Origem);
            }
            sb.AppendLine("Driver anotado pelo painel: " + (DriverVideo.UltimaLimpeza() ?? "nenhum ainda") +
                (DriverVideo.UltimaLimpezaAmigavel() != null ? " (" + DriverVideo.UltimaLimpezaAmigavel() + ")" : ""));
            sb.AppendLine("Driver atual: " + (DriverVideo.Atual() ?? "desconhecido"));
            sb.AppendLine();

            sb.AppendLine("[Pastas de cache de shaders] (as mesmas que o script limpa)");
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string localLow = Path.Combine(Path.GetDirectoryName(local) ?? local, "LocalLow");
            string progData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            Pasta(sb, "NVIDIA DXCache", Path.Combine(local, @"NVIDIA\DXCache"));
            Pasta(sb, "NVIDIA GLCache", Path.Combine(local, @"NVIDIA\GLCache"));
            Pasta(sb, "NVIDIA DXCache (por driver)", Path.Combine(localLow, @"NVIDIA\PerDriverVersion\DXCache"));
            Pasta(sb, "NVIDIA GLCache (por driver)", Path.Combine(localLow, @"NVIDIA\PerDriverVersion\GLCache"));
            Pasta(sb, "NVIDIA NV_Cache", Path.Combine(progData, @"NVIDIA Corporation\NV_Cache"));
            Pasta(sb, "AMD DxCache", Path.Combine(local, @"AMD\DxCache"));
            Pasta(sb, "AMD DxcCache", Path.Combine(local, @"AMD\DxcCache"));
            Pasta(sb, "AMD Dx9Cache", Path.Combine(local, @"AMD\Dx9Cache"));
            Pasta(sb, "AMD GLCache", Path.Combine(local, @"AMD\GLCache"));
            Pasta(sb, "AMD VkCache", Path.Combine(local, @"AMD\VkCache"));
            Pasta(sb, "Intel ShaderCache", Path.Combine(local, @"Intel\ShaderCache"));
            Pasta(sb, "Windows D3DSCache", Path.Combine(local, "D3DSCache"));
            string steam = RegUsuario(@"Software\Valve\Steam", "SteamPath");
            if (steam == null) sb.AppendLine("  Steam: não instalado (ou não encontrado no registro)");
            else Pasta(sb, "Steam shadercache (biblioteca principal)", Path.Combine(steam.Replace('/', '\\'), @"steamapps\shadercache"));
            sb.AppendLine();

            sb.AppendLine("[FiveM]");
            string fivem = Path.Combine(local, @"FiveM\FiveM.app");
            sb.AppendLine(Directory.Exists(fivem)
                ? "  Encontrado no lugar padrão: " + fivem
                : "  Não está no lugar padrão (o script procura em todos os discos na hora de limpar).");
            sb.AppendLine();

            sb.AppendLine("[Windows Defender]");
            string mp = AcharMpCmdRun();
            sb.AppendLine("  MpCmdRun.exe: " + (mp ?? "não encontrado (a análise de vírus vai dizer \"Defender indisponível\")"));
            sb.AppendLine();

            sb.AppendLine("[Últimas execuções]");
            Dictionary<string, RegistroExecucao> hist = Historico.Ler();
            foreach (Cartao c in painel.Cartoes)
            {
                RegistroExecucao r;
                sb.AppendLine("  " + c.Def.Titulo + ": " + (hist.TryGetValue(c.Def.Id, out r)
                    ? r.Quando.ToString("dd/MM HH:mm") + " · " + r.Mensagem
                    : "nunca rodou neste PC"));
            }
            return sb.ToString();
        }

        static string Vazio(string s) { return string.IsNullOrEmpty(s) ? "desconhecido" : s; }

        static string Reg(string chave, string valor)
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(chave))
                {
                    object o = k == null ? null : k.GetValue(valor);
                    return o == null ? "desconhecido" : o.ToString();
                }
            }
            catch { return "desconhecido"; }
        }

        static string RegUsuario(string chave, string valor)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(chave))
                    return k == null ? null : k.GetValue(valor) as string;
            }
            catch { return null; }
        }

        static void Pasta(StringBuilder sb, string nome, string caminho)
        {
            string estado;
            try
            {
                if (!Directory.Exists(caminho)) estado = "não existe";
                else
                {
                    int n = 0;
                    foreach (string x in Directory.EnumerateFileSystemEntries(caminho)) { n++; if (n >= 1000) break; }
                    estado = n == 0 ? "existe, vazia" : "existe, " + (n >= 1000 ? "1000+" : n.ToString()) + " item(ns)";
                }
            }
            catch (Exception ex) { estado = "não deu para ler (" + ex.GetType().Name + ")"; }
            sb.AppendLine("  " + nome + ": " + estado);
        }

        static string AcharMpCmdRun()
        {
            try
            {
                string plat = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows Defender\Platform");
                if (Directory.Exists(plat))
                {
                    string melhor = null; Version mv = null;
                    foreach (string d in Directory.GetDirectories(plat))
                    {
                        string exe = Path.Combine(d, "MpCmdRun.exe");
                        if (!File.Exists(exe)) continue;
                        Version v;
                        string nome = Path.GetFileName(d);
                        int traco = nome.IndexOf('-');
                        if (!Version.TryParse(traco > 0 ? nome.Substring(0, traco) : nome, out v)) v = new Version(0, 0);
                        if (mv == null || v > mv) { mv = v; melhor = exe; }
                    }
                    if (melhor != null) return melhor;
                }
                string pf = Path.Combine(Environment.GetEnvironmentVariable("ProgramW6432") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Windows Defender\MpCmdRun.exe");
                return File.Exists(pf) ? pf : null;
            }
            catch { return null; }
        }
    }
}
