namespace WinSudo
{
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;

internal static class Program
{
  private static string QuoteArg(string a)
  {
    if (a.Length == 0) return "\"\"";
    if (a.IndexOfAny(new char[] { ' ', '\t', '"', '\n', '\v' }) < 0) return a;
    StringBuilder sb = new StringBuilder();
    sb.Append('"');
    int bs = 0;
    for (int i = 0; i < a.Length; i++)
    {
      char c = a[i];
      if (c == '\\') bs++;
      else if (c == '"')
      {
        sb.Append('\\', bs * 2 + 1);
        sb.Append('"');
        bs = 0;
      }
      else
      {
        if (bs > 0) { sb.Append('\\', bs); bs = 0; }
        sb.Append(c);
      }
    }
    sb.Append('\\', bs * 2);
    sb.Append('"');
    return sb.ToString();
  }

  private static string JoinQuoted(string[] parts)
  {
    StringBuilder sb = new StringBuilder();
    for (int i = 0; i < parts.Length; i++)
    {
      if (i > 0) sb.Append(' ');
      sb.Append(QuoteArg(parts[i]));
    }
    return sb.ToString();
  }

  private static void PrintHelp()
  {
    Console.WriteLine("winsudo - run cmd.exe with SYSTEM/TrustedInstaller/all-access token");
    Console.WriteLine("Usage: winsudo [options] [command]");
    Console.WriteLine("  -a, --admin             run as elevated Administrator");
    Console.WriteLine("  -t, --trustedinstaller  request TrustedInstaller");
    Console.WriteLine("  -k, --notoken           do not create all-access token");
    Console.WriteLine("  -p, --nopriv            do not enable all privileges");
    Console.WriteLine("  -e, --exec              run command non-interactively, inherit stdio, return exit code");
    Console.WriteLine("      --shell MODE        shell: auto|wt|powershell|pwsh|cmd (auto default)");
    Console.WriteLine("  -h, --help              this help");
    Console.WriteLine("Default: SYSTEM user with all documented privileges and well-known groups.");
  }

  private static string GetExePath()
  {
#if NET5_0_OR_GREATER
    return Environment.ProcessPath;
#else
    return Process.GetCurrentProcess().MainModule.FileName;
#endif
  }

  private static string NormalizeShell(string s)
  {
    if (string.IsNullOrEmpty(s)) return null;
    s = s.Trim().ToLowerInvariant();
    if (s == "auto") return "";
    if (s == "ps" || s == "powershell") return "powershell";
    if (s == "pwsh") return "pwsh";
    if (s == "windowsterminal") return "wt";
    if (s == "wt" || s == "cmd") return s;
    return null;
  }

  private static int Main(string[] args)
  {
    int access = Elevator.AccessSystem;
    bool useAllToken = true;
    bool enableAllPrivs = true;
    bool elevatedFlag = false;
    bool help = false;
    bool execMode = false;
    bool sawAdmin = false;
    bool sawTI = false;
    string shellPref = "";
    List<string> cmdParts = new List<string>();
    for (int i = 0; i < args.Length; i++)
    {
      string a = args[i];
      string l = a.ToLowerInvariant();
      if (l == "--elevated") { elevatedFlag = true; continue; }
      if (l == "-h" || l == "--help") { help = true; continue; }
      if (l == "-e" || l == "--exec") { execMode = true; continue; }
      if (l == "--shell" || l.StartsWith("--shell=", StringComparison.Ordinal))
      {
        string val;
        if (l == "--shell")
        {
          if (i + 1 >= args.Length) { Console.Error.WriteLine("winsudo: --shell requires a value"); return 2; }
          val = args[++i];
        }
        else val = a.Substring(8);
        string norm = NormalizeShell(val);
        if (norm == null) { Console.Error.WriteLine("winsudo: invalid --shell value '" + val + "'"); return 2; }
        shellPref = norm;
        continue;
      }
      if (l == "-a" || l == "--admin") { access = Elevator.AccessAdmin; sawAdmin = true; continue; }
      if (l == "-t" || l == "--trustedinstaller") { access = Elevator.AccessTrustedInstaller; sawTI = true; continue; }
      if (l == "-k" || l == "--notoken") { useAllToken = false; continue; }
      if (l == "-p" || l == "--nopriv") { enableAllPrivs = false; continue; }
      if (l == "--")
      {
        for (int j = i + 1; j < args.Length; j++) cmdParts.Add(args[j]);
        break;
      }
      if (a.StartsWith("-"))
      {
        Console.Error.WriteLine("winsudo: unknown option '" + a + "'");
        return 2;
      }
      cmdParts.Add(a);
    }
    if (help)
    {
      PrintHelp();
      return 0;
    }
    if (sawAdmin && sawTI)
    {
      Console.Error.WriteLine("winsudo: -a/--admin and -t/--trustedinstaller are mutually exclusive");
      return 2;
    }
    if (execMode)
    {
      string eff = shellPref;
      if (eff.Length == 0) eff = NormalizeShell(Environment.GetEnvironmentVariable("WINSUDO_SHELL"));
      if (eff == "wt") { Console.Error.WriteLine("winsudo: --shell wt cannot be used with --exec"); return 2; }
    }
    string command = "";
    if (cmdParts.Count == 1) command = cmdParts[0];
    else if (cmdParts.Count > 1) command = JoinQuoted(cmdParts.ToArray());

    if (!Elevator.IsCurrentAdmin())
    {
      if (elevatedFlag)
      {
        Console.Error.WriteLine("winsudo: elevation did not produce an Administrator token");
        return 1;
      }
      string exe = GetExePath();
      string prefix = "";
      if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
      {
        string entry = Assembly.GetEntryAssembly().Location;
        prefix = QuoteArg(entry) + " ";
      }
      string argLine = prefix + "--elevated " + JoinQuoted(args);
      ProcessStartInfo psi = new ProcessStartInfo(exe, argLine);
      psi.Verb = "runas";
      psi.UseShellExecute = true;
      psi.WindowStyle = ProcessWindowStyle.Hidden;
      try
      {
        Process p = Process.Start(psi);
        p.WaitForExit();
        return p.ExitCode;
      }
      catch (Exception ex)
      {
        Console.Error.WriteLine("winsudo: elevation failed: " + ex.Message);
        return 1;
      }
    }

    string cwd = Directory.GetCurrentDirectory();
    int rc = Elevator.Launch(access, useAllToken, enableAllPrivs, command, cwd, execMode, shellPref);
    if (execMode)
    {
      if (Elevator.LastStage != 0) Console.Error.WriteLine("winsudo: failed (stage " + Elevator.LastStage + ")");
      return rc;
    }
    if (rc != 0) Console.Error.WriteLine("winsudo: failed (stage " + rc + ")");
    return rc;
  }
}
}
