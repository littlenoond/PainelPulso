// Host do PowerShell embutido no painel.
// Os scripts rodam aqui dentro (sem janela preta): Write-Host vira linha no log do painel,
// Write-Progress vira a barra de progresso e Read-Host vira uma janela de pergunta do painel.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Management.Automation;
using System.Management.Automation.Host;
using System.Management.Automation.Runspaces;
using System.Security;
using System.Text;
using System.Threading;

namespace PainelPulso
{
    // Quem recebe o que o script faz (o cartao do painel ou o teste).
    public interface IScriptSink
    {
        void OnLine(string text, ConsoleColor color);
        void OnProgress(int percent, string status);
        // Bloqueia ate o usuario responder. Nunca devolve null.
        string OnPrompt(string prompt);
    }

    public sealed class PulsoRawUI : PSHostRawUserInterface
    {
        ConsoleColor fg = ConsoleColor.Gray;
        ConsoleColor bg = ConsoleColor.Black;
        Size buffer = new Size(160, 9999);
        Coordinates cursor = new Coordinates(0, 0);
        string title = "Painel Pulso";

        public override ConsoleColor ForegroundColor { get { return fg; } set { fg = value; } }
        public override ConsoleColor BackgroundColor { get { return bg; } set { bg = value; } }
        public override Size BufferSize { get { return buffer; } set { buffer = value; } }
        public override Coordinates CursorPosition { get { return cursor; } set { cursor = value; } }
        public override int CursorSize { get { return 25; } set { } }
        public override bool KeyAvailable { get { return false; } }
        public override Size MaxPhysicalWindowSize { get { return new Size(160, 50); } }
        public override Size MaxWindowSize { get { return new Size(160, 50); } }
        public override Coordinates WindowPosition { get { return new Coordinates(0, 0); } set { } }
        public override Size WindowSize { get { return new Size(160, 50); } set { } }
        public override string WindowTitle { get { return title; } set { title = value; } }
        public override void FlushInputBuffer() { }
        public override BufferCell[,] GetBufferContents(Rectangle rectangle) { return new BufferCell[0, 0]; }
        public override KeyInfo ReadKey(ReadKeyOptions options) { throw new NotSupportedException("ReadKey nao e suportado no painel."); }
        public override void ScrollBufferContents(Rectangle source, Coordinates destination, Rectangle clip, BufferCell fill) { }
        public override void SetBufferContents(Coordinates origin, BufferCell[,] contents) { }
        public override void SetBufferContents(Rectangle rectangle, BufferCell fill) { }
    }

    public sealed class PulsoUI : PSHostUserInterface
    {
        readonly IScriptSink sink;
        readonly PulsoRawUI raw = new PulsoRawUI();
        readonly StringBuilder pending = new StringBuilder();
        ConsoleColor pendingColor = ConsoleColor.Gray;
        readonly object gate = new object();

        public PulsoUI(IScriptSink sink) { this.sink = sink; }

        public override PSHostRawUserInterface RawUI { get { return raw; } }

        // Recebe texto (com ou sem quebra de linha) e entrega linhas completas.
        void Emit(ConsoleColor color, string value)
        {
            if (value == null) return;
            List<KeyValuePair<string, ConsoleColor>> prontas = new List<KeyValuePair<string, ConsoleColor>>();
            lock (gate)
            {
                foreach (char c in value)
                {
                    if (c == '\r') continue;
                    if (c == '\n')
                    {
                        prontas.Add(new KeyValuePair<string, ConsoleColor>(pending.ToString(), pendingColor));
                        pending.Length = 0;
                        pendingColor = ConsoleColor.Gray;
                        continue;
                    }
                    if (pending.Length == 0) pendingColor = color;
                    pending.Append(c);
                }
            }
            foreach (KeyValuePair<string, ConsoleColor> l in prontas) sink.OnLine(l.Key, l.Value);
        }

        // Texto escrito sem quebra de linha antes de uma pergunta vira parte da pergunta.
        string TakePending()
        {
            lock (gate)
            {
                string s = pending.ToString();
                pending.Length = 0;
                pendingColor = ConsoleColor.Gray;
                return s;
            }
        }

        public override void Write(string value) { Emit(raw.ForegroundColor, value); }
        public override void Write(ConsoleColor foregroundColor, ConsoleColor backgroundColor, string value) { Emit(foregroundColor, value); }
        public override void WriteLine(string value) { Emit(raw.ForegroundColor, value + "\n"); }
        public override void WriteLine(ConsoleColor foregroundColor, ConsoleColor backgroundColor, string value) { Emit(foregroundColor, value + "\n"); }
        public override void WriteLine() { Emit(raw.ForegroundColor, "\n"); }
        public override void WriteErrorLine(string value) { Emit(ConsoleColor.Red, value + "\n"); }
        public override void WriteWarningLine(string value) { Emit(ConsoleColor.Yellow, "AVISO: " + value + "\n"); }
        public override void WriteDebugLine(string message) { }
        public override void WriteVerboseLine(string message) { }

        public override void WriteProgress(long sourceId, ProgressRecord record)
        {
            if (record == null || record.RecordType == ProgressRecordType.Completed) return;
            sink.OnProgress(record.PercentComplete, record.StatusDescription ?? "");
        }

        public override string ReadLine()
        {
            string antes = TakePending().Trim();
            return sink.OnPrompt(antes);
        }

        public override SecureString ReadLineAsSecureString()
        {
            throw new NotSupportedException("O painel nao pede senhas.");
        }

        public override Dictionary<string, PSObject> Prompt(string caption, string message, Collection<FieldDescription> descriptions)
        {
            string antes = TakePending().Trim();
            Dictionary<string, PSObject> r = new Dictionary<string, PSObject>();
            if (descriptions == null) return r;
            foreach (FieldDescription fd in descriptions)
            {
                string texto = !string.IsNullOrEmpty(fd.Label) ? fd.Label : fd.Name;
                if (string.IsNullOrEmpty(texto)) texto = message;
                if (!string.IsNullOrEmpty(antes)) texto = antes + " " + texto;
                string resposta = sink.OnPrompt((texto ?? "").Trim());
                r[fd.Name] = new PSObject(resposta ?? "");
            }
            return r;
        }

        public override int PromptForChoice(string caption, string message, Collection<ChoiceDescription> choices, int defaultChoice)
        {
            // Os scripts do painel nao usam confirmacoes do PowerShell; se aparecer uma, segue o padrao dela.
            string escolha = (choices != null && defaultChoice >= 0 && defaultChoice < choices.Count) ? choices[defaultChoice].Label.Replace("&", "") : "?";
            Emit(ConsoleColor.Yellow, "[painel] Confirmacao automatica: " + (message ?? caption ?? "") + " -> " + escolha + "\n");
            return defaultChoice < 0 ? 0 : defaultChoice;
        }

        public override PSCredential PromptForCredential(string caption, string message, string userName, string targetName)
        {
            throw new NotSupportedException("O painel nao pede senhas.");
        }

        public override PSCredential PromptForCredential(string caption, string message, string userName, string targetName, PSCredentialTypes allowedCredentialTypes, PSCredentialUIOptions options)
        {
            throw new NotSupportedException("O painel nao pede senhas.");
        }

        public void FlushPending()
        {
            string s = TakePending();
            if (s.Length > 0) sink.OnLine(s, ConsoleColor.Gray);
        }
    }

    public sealed class PulsoHost : PSHost
    {
        readonly Guid id = Guid.NewGuid();
        readonly PulsoUI ui;
        readonly CultureInfo culture = Thread.CurrentThread.CurrentCulture;
        readonly CultureInfo uiCulture = Thread.CurrentThread.CurrentUICulture;
        public int? ExitCode;

        public PulsoHost(IScriptSink sink) { ui = new PulsoUI(sink); }

        public PulsoUI PulsoUserInterface { get { return ui; } }
        public override CultureInfo CurrentCulture { get { return culture; } }
        public override CultureInfo CurrentUICulture { get { return uiCulture; } }
        public override Guid InstanceId { get { return id; } }
        public override string Name { get { return "PainelPulso"; } }
        public override Version Version { get { return new Version(1, 0); } }
        public override PSHostUserInterface UI { get { return ui; } }
        public override void EnterNestedPrompt() { throw new NotSupportedException(); }
        public override void ExitNestedPrompt() { throw new NotSupportedException(); }
        public override void NotifyBeginApplication() { }
        public override void NotifyEndApplication() { }
        public override void SetShouldExit(int exitCode) { ExitCode = exitCode; }
    }

    public sealed class ScriptResult
    {
        public int ExitCode;
        public bool Stopped;
        public string FatalError; // erro que derrubou o script (null = nenhum)
    }

    public sealed class ScriptRun
    {
        readonly object gate = new object();
        PowerShell current;
        bool stopRequested;

        // Pede para o script parar (o PowerShell roda os blocos finally do script).
        public void Stop()
        {
            PowerShell ps;
            lock (gate) { stopRequested = true; ps = current; }
            if (ps != null)
            {
                try { ps.BeginStop(null, null); } catch { }
            }
        }

        // Roda o .ps1 e so volta quando ele terminar. Chamar fora da thread da interface.
        public ScriptResult Run(string scriptPath, IDictionary<string, object> parameters, IScriptSink sink)
        {
            ScriptResult result = new ScriptResult();
            PulsoHost host = new PulsoHost(sink);
            InitialSessionState iss = InitialSessionState.CreateDefault();
            iss.ExecutionPolicy = Microsoft.PowerShell.ExecutionPolicy.Bypass;

            try
            {
                using (Runspace rs = RunspaceFactory.CreateRunspace(host, iss))
                {
                    rs.ApartmentState = ApartmentState.STA;
                    rs.ThreadOptions = PSThreadOptions.UseNewThread;
                    rs.Open();

                    using (PowerShell ps = PowerShell.Create())
                    {
                        ps.Runspace = rs;
                        ps.AddCommand("Set-Location").AddParameter("LiteralPath", System.IO.Path.GetDirectoryName(scriptPath));
                        ps.Invoke();
                        ps.Commands.Clear();

                        ps.AddCommand(scriptPath);
                        if (parameters != null)
                        {
                            foreach (KeyValuePair<string, object> p in parameters)
                            {
                                if (p.Value is bool)
                                {
                                    if ((bool)p.Value) ps.AddParameter(p.Key);
                                }
                                else ps.AddParameter(p.Key, p.Value);
                            }
                        }
                        ps.AddCommand("Out-Default");

                        ps.Streams.Error.DataAdded += delegate(object s, DataAddedEventArgs e)
                        {
                            ErrorRecord er = ((PSDataCollection<ErrorRecord>)s)[e.Index];
                            sink.OnLine("ERRO: " + er.ToString(), ConsoleColor.Red);
                        };

                        lock (gate)
                        {
                            if (stopRequested) { result.Stopped = true; return result; }
                            current = ps;
                        }
                        try
                        {
                            ps.Invoke();
                        }
                        catch (PipelineStoppedException)
                        {
                            result.Stopped = true;
                        }
                        catch (RuntimeException ex)
                        {
                            result.FatalError = ex.Message;
                        }
                        finally
                        {
                            lock (gate) { current = null; }
                            host.PulsoUserInterface.FlushPending();
                        }

                        if (ps.InvocationStateInfo.State == PSInvocationState.Stopped) result.Stopped = true;
                        else if (ps.InvocationStateInfo.State == PSInvocationState.Failed && result.FatalError == null && ps.InvocationStateInfo.Reason != null)
                            result.FatalError = ps.InvocationStateInfo.Reason.Message;
                    }

                    int code = 0;
                    if (host.ExitCode.HasValue) code = host.ExitCode.Value;
                    else
                    {
                        object v = rs.SessionStateProxy.GetVariable("LASTEXITCODE");
                        if (v is PSObject) v = ((PSObject)v).BaseObject;
                        if (v is int) code = (int)v;
                    }
                    result.ExitCode = code;
                }
            }
            catch (Exception ex)
            {
                if (result.FatalError == null) result.FatalError = ex.Message;
            }
            lock (gate) { if (stopRequested) result.Stopped = true; }
            return result;
        }
    }
}
