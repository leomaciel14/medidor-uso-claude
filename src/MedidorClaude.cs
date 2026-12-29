// Medidor flutuante do uso do Claude (janela de 5 horas e semana).
// Os números vêm de `claude -p "/usage"`. Não lê credenciais e não precisa de administrador.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Medidor Claude")]
[assembly: AssemblyProduct("Medidor de uso para Claude")]
[assembly: AssemblyCopyright("© 2026 Leonardo Maciel. Licença MIT.")]
[assembly: AssemblyDescription("Medidor flutuante do uso do Claude")]
[assembly: AssemblyVersion("1.2.0.0")]

public class Janela
{
    public double Pct;
    public DateTime? Renova;
}

public class Leitura
{
    public Janela Sessao, Semana;
    public string Erro;
}

public static class Uso
{
    static readonly Regex Linha = new Regex(
        @"^Current (session|week \(all models\)):\s*([\d.]+)% used(.*)$",
        RegexOptions.Multiline | RegexOptions.IgnoreCase);
    static readonly Regex Reset = new Regex(
        @"resets (?:([a-z]{3}) (\d{1,2}),? (?:at )?)?(\d{1,2})(?::(\d{2}))?\s*([ap]m)",
        RegexOptions.IgnoreCase);
    public const string PrecisaLogin = "Botão direito: entrar na conta";
    const string Meses = "janfebmaraprmayjunjulaugsepoctnovdec";

    public static DateTime? LerReset(string texto, DateTime agora)
    {
        Match m = Reset.Match(texto);
        if (!m.Success) return null;
        int hora = int.Parse(m.Groups[3].Value) % 12;
        if (m.Groups[5].Value.ToLowerInvariant() == "pm") hora += 12;
        int minuto = m.Groups[4].Success ? int.Parse(m.Groups[4].Value) : 0;
        try
        {
            if (!m.Groups[1].Success)
            {
                DateTime hoje = agora.Date.AddHours(hora).AddMinutes(minuto);
                return hoje > agora ? hoje : hoje.AddDays(1);
            }
            int i = Meses.IndexOf(m.Groups[1].Value.ToLowerInvariant(), StringComparison.Ordinal);
            if (i < 0 || i % 3 != 0) return null;
            int mes = i / 3 + 1, ano = agora.Year;
            if (new DateTime(ano, mes, 1) < agora.AddDays(-180)) ano++; // virada de ano
            return new DateTime(ano, mes, int.Parse(m.Groups[2].Value), hora, minuto, 0);
        }
        catch (ArgumentOutOfRangeException) { return null; }
    }

    public static Leitura Interpretar(string texto, DateTime agora)
    {
        var r = new Leitura();
        foreach (Match m in Linha.Matches(texto))
        {
            double pct;
            if (!double.TryParse(m.Groups[2].Value, NumberStyles.Float,
                                 CultureInfo.InvariantCulture, out pct)) continue;
            var j = new Janela { Pct = pct, Renova = LerReset(m.Groups[3].Value, agora) };
            if (m.Groups[1].Value.ToLowerInvariant() == "session") r.Sessao = j; else r.Semana = j;
        }
        if (r.Sessao == null && r.Semana == null)
            r.Erro = Regex.IsMatch(texto, @"/login|log ?in|logged|^Estimated cost:",
                              RegexOptions.IgnoreCase | RegexOptions.Multiline)
                ? PrecisaLogin
                : "O Claude não informou o uso";
        return r;
    }

    public static string AcharClaude()
    {
        // o PATH do registro cobre instalações feitas depois de o Windows Explorer abrir
        return AcharClaude(Var("PATH") + ";"
            + Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User) + ";"
            + Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine));
    }

    public static string AcharClaude(string path)
    {
        string usuario = Var("USERPROFILE"), local = Var("LOCALAPPDATA"), roaming = Var("APPDATA");
        // 1. comando instalado (instalador oficial, PATH, npm)
        var pastas = new List<string>();
        pastas.Add(Path.Combine(usuario, @".local\bin"));
        pastas.AddRange(path.Split(';'));
        pastas.Add(Path.Combine(roaming, "npm"));
        foreach (string p in pastas)
            foreach (string nome in new[] { "claude.exe", "claude.cmd" })
            {
                try
                {
                    string dir = Environment.ExpandEnvironmentVariables(p.Trim().Trim('"'));
                    // em WindowsApps ficam atalhos do aplicativo, não o comando
                    if (!Path.IsPathRooted(dir) || dir.IndexOf(@"\WindowsApps",
                            StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    string f = Path.Combine(dir, nome);
                    if (File.Exists(f)) return f;
                }
                catch (ArgumentException) { }
            }
        // 2. o que vem dentro do aplicativo do Claude
        var achados = new List<string>();
        foreach (string raiz in Pastas(Path.Combine(local, "Claude-Data"), "*"))
            Juntar(achados, Path.Combine(raiz, "claude-code"), 2);
        Juntar(achados, Path.Combine(roaming, @"Claude\claude-code"), 2);
        foreach (string pacote in Pastas(Path.Combine(local, "Packages"), "Claude_*"))
            Juntar(achados, Path.Combine(pacote, @"LocalCache\Roaming\Claude\claude-code"), 2);
        // 3. o que vem na extensão do VS Code e editores parecidos
        if (achados.Count == 0)
            foreach (string editor in new[] { ".vscode", ".vscode-insiders", ".cursor", ".windsurf" })
                foreach (string ext in Pastas(Path.Combine(usuario, editor, "extensions"),
                                              "anthropic.claude-code-*"))
                    Juntar(achados, Path.Combine(ext, @"resources\native-binary"), 0);
        return achados.OrderByDescending(f => File.GetLastWriteTimeUtc(f)).FirstOrDefault();
    }

    static string[] Pastas(string raiz, string filtro)
    {
        try { return Directory.Exists(raiz) ? Directory.GetDirectories(raiz, filtro) : new string[0]; }
        catch (Exception) { return new string[0]; }
    }

    static void Juntar(List<string> achados, string dir, int niveis)
    {
        string f = Path.Combine(dir, "claude.exe");
        if (File.Exists(f)) achados.Add(f);
        if (niveis > 0)
            foreach (string sub in Pastas(dir, "*")) Juntar(achados, sub, niveis - 1);
    }

    static string Var(string nome) { return Environment.GetEnvironmentVariable(nome) ?? ""; }

    public static Leitura Consultar(string pasta, int limiteMs)
    {
        string exe = AcharClaude();
        if (exe == null) return new Leitura { Erro = "Claude Code não encontrado" };
        string args = "-p /usage --no-session-persistence --strict-mcp-config";
        var info = new ProcessStartInfo(exe, args);
        if (exe.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase))
            info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                                        "/d /s /c \"\"" + exe + "\" " + args + "\"");
        info.UseShellExecute = false;
        info.CreateNoWindow = true;
        info.RedirectStandardInput = info.RedirectStandardOutput = info.RedirectStandardError = true;
        info.StandardOutputEncoding = info.StandardErrorEncoding = Encoding.UTF8;
        info.WorkingDirectory = pasta;
        try
        {
            using (Process p = Process.Start(info))
            {
                var saida = p.StandardOutput.ReadToEndAsync();
                var erros = p.StandardError.ReadToEndAsync();
                p.StandardInput.Close();
                if (!p.WaitForExit(limiteMs))
                {
                    Encerrar(p.Id);
                    return new Leitura { Erro = "O Claude demorou a responder" };
                }
                if (!saida.Wait(5000) || !erros.Wait(5000))
                    return new Leitura { Erro = "O Claude demorou a responder" };
                return Interpretar(saida.Result.Replace("\r", "") + "\n" + erros.Result, DateTime.Now);
            }
        }
        catch (Exception) { return new Leitura { Erro = "Falha ao abrir o Claude Code" }; }
    }

    // encerra só a consulta que este programa abriu (e os filhos dela)
    static void Encerrar(int id)
    {
        var k = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "taskkill.exe"),
                                     "/PID " + id + " /T /F");
        k.UseShellExecute = false;
        k.CreateNoWindow = true;
        using (Process p = Process.Start(k)) p.WaitForExit(5000);
    }

    public static string Falta(DateTime? alvo, DateTime agora)
    {
        if (alvo == null) return "";
        int min = (int)Math.Floor((alvo.Value - agora).TotalMinutes);
        if (min < 0) return "renovando…";
        int d = min / 1440, h = min % 1440 / 60, m = min % 60;
        if (d > 0) return "renova em " + d + "d " + h + "h";
        return h > 0 ? "renova em " + h + "h " + m.ToString("00") + "min" : "renova em " + m + "min";
    }
}

// Só avisa que há versão nova: não baixa nem instala nada.
public static class Atualizacao
{
    // Preencha com "usuario/repositorio" do GitHub. Vazio = aviso desligado.
    public const string Repo = "leomaciel14/medidor-uso-claude";
    public static bool Ligada { get { return Repo.Length > 0; } }
    // endereço fixo: nunca abre um link vindo da resposta do servidor
    public static string Pagina { get { return "https://github.com/" + Repo + "/releases/latest"; } }

    // O GitHub redireciona /releases/latest para /releases/tag/vX.Y.
    // Devolve a versão publicada, ou null se não há nenhuma. Lança exceção se não houver rede.
    public static Version Publicada(string url)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var q = (HttpWebRequest)WebRequest.Create(url);
        q.Method = "HEAD";
        q.AllowAutoRedirect = false;
        q.UserAgent = "medidor-uso-claude";
        q.Timeout = 15000;
        if (q.Proxy != null) q.Proxy.Credentials = CredentialCache.DefaultCredentials;
        using (var resp = (HttpWebResponse)q.GetResponse())
        {
            Match m = Regex.Match(resp.Headers["Location"] ?? "",
                                  @"/releases/tag/v?(\d{1,5}\.\d{1,5}(?:\.\d{1,5})?)$");
            return m.Success ? Completa(new Version(m.Groups[1].Value)) : null;
        }
    }

    public static bool MaisNova(Version publicada, Version atual)
    {
        return publicada != null && publicada > Completa(atual);
    }

    static Version Completa(Version v) { return new Version(v.Major, v.Minor, Math.Max(0, v.Build)); }

    public static string Curta(Version v)
    {
        return v.Major + "." + v.Minor + (v.Build > 0 ? "." + v.Build : "");
    }
}

public class Sobre : Form
{
    public const string Autor = "Leonardo Maciel";
    // Cole aqui o endereço completo (https://...). Vazio = o link não aparece.
    public const string LinkedIn = "https://www.linkedin.com/in/leonardo-boeira-maciel/";

    public Sobre()
    {
        Text = "Sobre";
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.White;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        var pilha = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(18, 16, 18, 14)
        };
        Version v = Assembly.GetExecutingAssembly().GetName().Version;
        pilha.Controls.Add(Rotulo("Medidor de uso para Claude", new Font("Segoe UI", 12, FontStyle.Bold)));
        pilha.Controls.Add(Rotulo("Versão " + Atualizacao.Curta(v), null));
        pilha.Controls.Add(Rotulo("Feito por " + Autor, null));
        if (LinkedIn.StartsWith("https://", StringComparison.Ordinal))
        {
            var link = new LinkLabel { Text = "LinkedIn", AutoSize = true, Margin = new Padding(0, 0, 0, 6) };
            link.LinkClicked += delegate { try { Process.Start(LinkedIn); } catch (Exception) { } };
            pilha.Controls.Add(link);
        }
        Label aviso = Rotulo("Projeto pessoal e gratuito, sem vínculo com a Anthropic.", null);
        aviso.ForeColor = Color.DimGray;
        pilha.Controls.Add(aviso);
        var ok = new Button { Text = "Fechar", DialogResult = DialogResult.OK, AutoSize = true, Margin = new Padding(0, 8, 0, 0) };
        pilha.Controls.Add(ok);
        AcceptButton = CancelButton = ok;
        Controls.Add(pilha);
    }

    static Label Rotulo(string t, Font f)
    {
        var l = new Label { Text = t, AutoSize = true, Margin = new Padding(0, 0, 0, 6) };
        if (f != null) l.Font = f;
        return l;
    }
}

public class Medidor : Form
{
    const int Intervalo = 180, Velho = 600, EsperaMax = 1800; // segundos
    const double ZoomMin = 0.6, ZoomMax = 2.0, OpacoMin = 0.3;
    const string ChaveRun = @"Software\Microsoft\Windows\CurrentVersion\Run", NomeRun = "MedidorClaude";

    static readonly Color Fundo = Color.FromArgb(0x1f, 0x1e, 0x1d), Trilho = Color.FromArgb(0x3a, 0x38, 0x36),
        Texto = Color.FromArgb(0xf5, 0xf4, 0xef), Fraco = Color.FromArgb(0xa8, 0xa4, 0x9c),
        Verde = Color.FromArgb(0x6f, 0xbf, 0x8b), Amarelo = Color.FromArgb(0xe5, 0xb4, 0x54),
        Vermelho = Color.FromArgb(0xe8, 0x70, 0x5f);

    readonly string pasta = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MedidorClaude");
    readonly System.Windows.Forms.Timer relogio = new System.Windows.Forms.Timer { Interval = 1000 };
    double zoom = 0.8, opaco = 1.0, escala = 1.0;
    Leitura dados = new Leitura();
    volatile Leitura chegou;
    volatile bool repetir;
    volatile Version nova;
    volatile bool checando, checouMal;
    DateTime proximaChecagem = DateTime.MinValue;
    string erro;
    DateTime? quando;
    DateTime proxima = DateTime.MinValue;
    int falhas;
    bool ocupado;
    Point pegou;
    Sobre sobre;

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int valor, int tam);

    public Medidor()
    {
        Text = "Medidor Claude";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Fundo;
        DoubleBuffered = true;
        using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) escala = g.DpiX / 96.0;
        try { Directory.CreateDirectory(pasta); } catch (Exception) { }
        Carregar();
        AtualizarCaminhoInicio();
        MontarMenu();
        relogio.Tick += delegate { Ciclo(); };
        relogio.Start();
        Ciclo();
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams p = base.CreateParams;
            p.ExStyle |= 0x80; // fora do Alt+Tab
            return p;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int redondo = 2; // cantos arredondados no Windows 11; o 10 ignora
        try { DwmSetWindowAttribute(Handle, 33, ref redondo, 4); } catch (Exception) { }
    }

    int Px(double n) { return (int)Math.Round(n * escala * zoom); }

    // ---------- configuração ----------
    string Arquivo { get { return Path.Combine(pasta, "config.txt"); } }

    void Carregar()
    {
        var c = new Dictionary<string, double>();
        try
        {
            foreach (string l in File.ReadAllLines(Arquivo))
            {
                string[] kv = l.Split('=');
                double v;
                if (kv.Length == 2 && double.TryParse(kv[1], NumberStyles.Float,
                                                      CultureInfo.InvariantCulture, out v)) c[kv[0]] = v;
            }
        }
        catch (Exception) { }
        if (c.ContainsKey("zoom")) zoom = Limitar(c["zoom"], ZoomMin, ZoomMax);
        if (c.ContainsKey("opaco")) opaco = Limitar(c["opaco"], OpacoMin, 1);
        Opacity = opaco;
        Size = new Size(Px(248), Px(104));
        Rectangle a = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(a.Right - Width - 16, a.Bottom - Height - 16);
        if (c.ContainsKey("x") && c.ContainsKey("y"))
        {
            var p = new Point((int)c["x"], (int)c["y"]);
            var meio = new Point(p.X + Width / 2, p.Y + Height / 2);
            // só usa a posição salva se ainda houver um monitor ali
            if (Screen.AllScreens.Any(s => s.Bounds.Contains(meio))) Location = p;
        }
    }

    void Salvar()
    {
        try
        {
            File.WriteAllText(Arquivo, string.Format(CultureInfo.InvariantCulture,
                "x={0}\r\ny={1}\r\nzoom={2}\r\nopaco={3}\r\n", Left, Top, zoom, opaco));
        }
        catch (Exception) { }
    }

    static double Limitar(double v, double min, double max)
    {
        return Math.Round(Math.Min(max, Math.Max(min, v)), 2);
    }

    void MudarZoom(double z)
    {
        z = Limitar(z, ZoomMin, ZoomMax);
        if (z == zoom) return;
        Rectangle b = Bounds, tela = Screen.FromControl(this).Bounds;
        zoom = z;
        int w = Px(248), h = Px(104);
        // mantém parado o canto mais próximo da borda da tela
        int x = b.X + b.Width / 2 > tela.X + tela.Width / 2 ? b.Right - w : b.X;
        int y = b.Y + b.Height / 2 > tela.Y + tela.Height / 2 ? b.Bottom - h : b.Y;
        SetBounds(x, y, w, h);
        Invalidate();
        Salvar();
    }

    void MudarOpaco(double v)
    {
        opaco = Limitar(v, OpacoMin, 1);
        Opacity = opaco;
        Salvar();
    }

    // ---------- iniciar com o Windows (só para este usuário) ----------
    static bool Inicia()
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(ChaveRun))
                return k != null && k.GetValue(NomeRun) != null;
        }
        catch (Exception) { return false; }
    }

    static void DefinirInicio(bool liga)
    {
        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(ChaveRun))
            if (liga) k.SetValue(NomeRun, "\"" + Application.ExecutablePath + "\"");
            else k.DeleteValue(NomeRun, false);
    }

    // se o .exe mudou de pasta, conserta o caminho gravado
    static void AtualizarCaminhoInicio()
    {
        try { if (Inicia()) DefinirInicio(true); } catch (Exception) { }
    }

    // ---------- menu e mouse ----------
    void MontarMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("Atualizar agora", null, delegate { Atualizar(); });
        var baixar = new ToolStripMenuItem("", null, delegate
        {
            try { Process.Start(Atualizacao.Pagina); } catch (Exception) { }
        });
        menu.Items.Insert(0, baixar);
        var entrar = new ToolStripMenuItem("Entrar na conta do Claude…", null, delegate { Entrar(); });
        menu.Items.Add(entrar);
        var tamanho = new ToolStripMenuItem("Tamanho");
        foreach (int z in new[] { 60, 70, 80, 90, 100, 125, 150, 200 })
        {
            int v = z;
            tamanho.DropDownItems.Add(new ToolStripMenuItem(v + "%", null,
                delegate { MudarZoom(v / 100.0); }) { Tag = v });
        }
        var transp = new ToolStripMenuItem("Transparência");
        for (int t = 0; t <= 70; t += 10)
        {
            int v = t;
            transp.DropDownItems.Add(new ToolStripMenuItem(v == 0 ? "Nenhuma" : v + "%", null,
                delegate { MudarOpaco(1 - v / 100.0); }) { Tag = v });
        }
        var inicio = new ToolStripMenuItem("Iniciar com o Windows");
        inicio.Click += delegate
        {
            try { DefinirInicio(!Inicia()); }
            catch (Exception)
            {
                MessageBox.Show("Não consegui mudar o início automático.", "Medidor Claude");
            }
        };
        menu.Items.Add(tamanho);
        menu.Items.Add(transp);
        menu.Items.Add(inicio);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Sobre", null, delegate
        {
            if (sobre != null) { sobre.Activate(); return; }
            using (sobre = new Sobre()) sobre.ShowDialog();
            sobre = null;
        });
        menu.Items.Add("Fechar", null, delegate { Close(); });
        menu.Opening += delegate
        {
            foreach (ToolStripMenuItem i in tamanho.DropDownItems)
                i.Checked = (int)i.Tag == (int)Math.Round(zoom * 100);
            foreach (ToolStripMenuItem i in transp.DropDownItems)
                i.Checked = (int)i.Tag == (int)Math.Round(100 - opaco * 100);
            inicio.Checked = Inicia();
            Version n = nova;
            baixar.Visible = n != null;
            if (n != null) baixar.Text = "Baixar a versão " + Atualizacao.Curta(n) + "…";
            entrar.Visible = erro == Uso.PrecisaLogin;
        };
        ContextMenuStrip = menu;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        pegou = e.Location;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (e.Button == MouseButtons.Left)
            Location = new Point(Left + e.X - pegou.X, Top + e.Y - pegou.Y);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left) Salvar();
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button == MouseButtons.Left) Atualizar();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        int s = Math.Sign(e.Delta);
        if ((ModifierKeys & Keys.Control) != 0) MudarOpaco(opaco + 0.1 * s);
        else MudarZoom(zoom + 0.05 * s);
    }

    // ---------- dados ----------
    void Atualizar()
    {
        if (ocupado) return;
        ocupado = true;
        ThreadPool.QueueUserWorkItem(delegate { chegou = Uso.Consultar(pasta, 90000); });
        Invalidate();
    }

    // abre o login oficial do Claude Code; a senha é digitada no navegador, nunca aqui
    void Entrar()
    {
        string exe = Uso.AcharClaude();
        if (exe == null) return;
        try
        {
            Process p = Process.Start(new ProcessStartInfo(exe, "auth login")
                { UseShellExecute = true, WorkingDirectory = pasta });
            if (p == null) return;
            p.EnableRaisingEvents = true;
            p.Exited += delegate { repetir = true; };
        }
        catch (Exception)
        {
            MessageBox.Show("Não consegui abrir o login do Claude.", "Medidor Claude");
        }
    }

    // uma vez por dia; se falhar, tenta de novo em 6 horas
    void ChecarVersao()
    {
        if (!Atualizacao.Ligada || checando) return;
        if (checouMal) { checouMal = false; proximaChecagem = DateTime.Now.AddHours(6); }
        if (DateTime.Now < proximaChecagem) return;
        proximaChecagem = DateTime.Now.AddDays(1);
        checando = true;
        ThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                Version v = Atualizacao.Publicada(Atualizacao.Pagina);
                nova = Atualizacao.MaisNova(v, Assembly.GetExecutingAssembly().GetName().Version) ? v : null;
            }
            catch (Exception) { checouMal = true; }
            checando = false;
        });
    }

    void Ciclo()
    {
        ChecarVersao();
        Leitura l = chegou;
        if (l != null)
        {
            chegou = null;
            ocupado = false;
            erro = l.Erro;
            if (erro == null) { dados = l; quando = DateTime.Now; falhas = 0; }
            else falhas++;
            // em caso de falha, espera cada vez mais: 3, 6, 12, 24, 30 min
            int espera = Math.Min(EsperaMax, Intervalo << Math.Min(4, Math.Max(0, falhas - 1)));
            proxima = DateTime.Now.AddSeconds(espera);
        }
        if (repetir) { repetir = false; proxima = DateTime.MinValue; }
        if (DateTime.Now >= proxima) Atualizar();
        if (IsHandleCreated && !ContextMenuStrip.Visible) { TopMost = false; TopMost = true; }
        Invalidate();
    }

    // ---------- desenho ----------
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        DateTime agora = DateTime.Now;
        Barra(g, 10, "5 horas", dados.Sessao, agora);
        Barra(g, 47, "Semana", dados.Semana, agora);
        string nota;
        Color cor = Fraco;
        if (quando == null)
        {
            nota = erro ?? "Consultando…";
            if (erro != null) cor = Amarelo;
        }
        else if (erro != null || (agora - quando.Value).TotalSeconds > Velho)
        {
            nota = "Desatualizado há " + Math.Max(1, (int)(agora - quando.Value).TotalMinutes) + " min";
            cor = Amarelo;
        }
        else nota = ocupado ? "Atualizando…" : "Atualizado às " + quando.Value.ToString("HH:mm");
        Escrever(g, 12, 92, nota, 11, cor, false, false);
        Version n = nova;
        // sem espaço para os dois textos: um erro de leitura tem prioridade
        if (n != null && (quando != null || erro == null))
            Escrever(g, 236, 92, "nova versão " + Atualizacao.Curta(n), 11, Verde, true, false);
    }

    void Escrever(Graphics g, double x, double y, string t, double tam, Color cor, bool direita, bool negrito)
    {
        using (var f = new Font("Segoe UI", Math.Max(1, Px(tam)),
                                negrito ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
        {
            const TextFormatFlags op = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
            Size s = TextRenderer.MeasureText(g, t, f, Size.Empty, op);
            TextRenderer.DrawText(g, t, f,
                new Point(Px(x) - (direita ? s.Width : 0), Px(y) - s.Height / 2), cor, op);
        }
    }

    void Barra(Graphics g, double y, string nome, Janela j, DateTime agora)
    {
        Escrever(g, 12, y + 8, nome, 13, Texto, false, true);
        if (j != null) Escrever(g, 192, y + 8, Uso.Falta(j.Renova, agora), 11, Fraco, true, false);
        Escrever(g, 236, y + 8, j == null ? "–" : Math.Round(j.Pct) + "%", 13, Texto, true, true);
        Traco(g, y + 24, 236, Trilho);
        if (j != null && j.Pct > 0)
            Traco(g, y + 24, 12 + 224 * Math.Min(j.Pct, 100) / 100,
                  j.Pct >= 85 ? Vermelho : j.Pct >= 60 ? Amarelo : Verde);
    }

    void Traco(Graphics g, double y, double fim, Color cor)
    {
        using (var p = new Pen(cor, Math.Max(2, Px(6))))
        {
            p.StartCap = p.EndCap = LineCap.Round;
            float k = (float)(escala * zoom);
            g.DrawLine(p, 15 * k, (float)y * k, (float)Math.Max(15.1, fim - 3) * k, (float)y * k);
        }
    }

    [STAThread]
    static void Main()
    {
        bool novo;
        using (new Mutex(false, "MedidorClaudeUso", out novo))
        {
            if (!novo) return; // já está aberto
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Medidor());
        }
    }
}
