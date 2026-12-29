namespace WinSudo
{
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

internal static class ProcessLauncher
{
  private sealed class Cand
  {
    public string Path;
    public int Kind; // 0 = wt, 1 = powershell, 2 = cmd
  }

  private static string FindOnPath(string exe)
  {
    string path = Environment.GetEnvironmentVariable("PATH");
    if (string.IsNullOrEmpty(path)) return null;
    string[] dirs = path.Split(';');
    for (int i = 0; i < dirs.Length; i++)
    {
      string d = dirs[i].Trim().Trim('"');
      if (d.Length == 0) continue;
      try
      {
        string p = Path.Combine(d, exe);
        if (File.Exists(p)) return p;
      }
      catch { }
    }
    return null;
  }

  private static string SystemRoot()
  {
    string root = Environment.GetEnvironmentVariable("SystemRoot");
    if (string.IsNullOrEmpty(root)) root = "C:\\Windows";
    return root;
  }

  private static string FindWt()
  {
    string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    if (!string.IsNullOrEmpty(local))
    {
      string p = Path.Combine(local, "Microsoft", "WindowsApps", "wt.exe");
      if (File.Exists(p)) return p;
    }
    return FindOnPath("wt.exe");
  }

  private static string FindPowerShell()
  {
    string p = Path.Combine(SystemRoot(), "System32", "WindowsPowerShell", "v1.0", "powershell.exe");
    if (File.Exists(p)) return p;
    return FindOnPath("powershell.exe");
  }

  private static string FindPwsh()
  {
    string pf = Environment.GetEnvironmentVariable("ProgramFiles");
    if (!string.IsNullOrEmpty(pf))
    {
      string p = Path.Combine(pf, "PowerShell", "7", "pwsh.exe");
      if (File.Exists(p)) return p;
    }
    return FindOnPath("pwsh.exe");
  }

  private static string FindCmd()
  {
    string c = Environment.GetEnvironmentVariable("ComSpec");
    if (!string.IsNullOrEmpty(c) && File.Exists(c)) return c;
    return Path.Combine(SystemRoot(), "System32", "cmd.exe");
  }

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

  private static string BuildPowerShellLine(string ps, string command)
  {
    if (command.Length == 0) return QuoteArg(ps) + " -NoLogo -NoProfile";
    return QuoteArg(ps) + " -NoLogo -NoProfile -NoExit -Command " + QuoteArg(command);
  }

  private static string BuildCmdLine(string cmd, string command)
  {
    if (command.Length == 0) return QuoteArg(cmd) + " /d /k";
    return QuoteArg(cmd) + " /d /k " + command;
  }

  private static string NormalizeShell(string s)
  {
    if (string.IsNullOrEmpty(s)) return "";
    s = s.Trim().ToLowerInvariant();
    if (s == "auto") return "";
    if (s == "ps" || s == "powershell") return "powershell";
    if (s == "pwsh") return "pwsh";
    if (s == "windowsterminal") return "wt";
    if (s == "wt" || s == "cmd") return s;
    return "";
  }

  private static List<Cand> GetCandidates(string command, string shellPref)
  {
    List<Cand> list = new List<Cand>();
    if (command.Length > 0)
    {
      string legacy = FindCmd();
      if (!string.IsNullOrEmpty(legacy))
      {
        Cand lc = new Cand(); lc.Path = legacy; lc.Kind = 2; list.Add(lc);
      }
      return list;
    }
    string pref = NormalizeShell(shellPref);
    if (pref.Length == 0) pref = NormalizeShell(Environment.GetEnvironmentVariable("WINSUDO_SHELL"));
    bool auto = pref.Length == 0;
    bool wantWt = auto || pref == "wt";
    bool wantPs = auto || pref == "powershell";
    bool wantPwsh = auto || pref == "pwsh";
    bool wantCmd = auto || pref == "cmd";
    string wt = FindWt();
    string ps = FindPowerShell();
    string pwsh = FindPwsh();
    string cmd = FindCmd();
    // Default: Windows Terminal -> Windows PowerShell -> pwsh -> cmd.
    if (wantWt && !string.IsNullOrEmpty(wt))
    {
      Cand c = new Cand(); c.Path = wt; c.Kind = 0; list.Add(c);
    }
    if (wantPs && !string.IsNullOrEmpty(ps))
    {
      Cand c = new Cand(); c.Path = ps; c.Kind = 1; list.Add(c);
    }
    if (wantPwsh && !string.IsNullOrEmpty(pwsh))
    {
      Cand c = new Cand(); c.Path = pwsh; c.Kind = 1; list.Add(c);
    }
    if (wantCmd && !string.IsNullOrEmpty(cmd))
    {
      Cand c = new Cand(); c.Path = cmd; c.Kind = 2; list.Add(c);
    }
    if (auto && list.Count == 0 && !string.IsNullOrEmpty(cmd))
    {
      Cand c = new Cand(); c.Path = cmd; c.Kind = 2; list.Add(c);
    }
    return list;
  }

  internal static int Spawn(string command, string cwd, IntPtr primaryToken, bool exec, string shellPref, out int stage)
  {
    stage = 6;
    if (exec)
    {
      stage = 0;
      string pref = NormalizeShell(shellPref);
      if (pref.Length == 0) pref = NormalizeShell(Environment.GetEnvironmentVariable("WINSUDO_SHELL"));
      if (pref == "wt" && command.Length > 0) { stage = 8; return 125; }
      string app;
      string line;
      bool attach = (command.Length == 0);
      if (attach)
      {
        app = FindPowerShell();
        if (string.IsNullOrEmpty(app)) { stage = 6; return 125; }
        line = QuoteArg(app) + " -NoLogo -NoProfile -NoExit -Command \"Write-Host 'winsudo: SYSTEM all-access token'\"";
      }
      else if (pref == "powershell" || pref == "pwsh")
      {
        app = pref == "pwsh" ? FindPwsh() : FindPowerShell();
        if (string.IsNullOrEmpty(app)) { stage = 6; return 125; }
        string wrapped = command + "; $__wsOk=$?; $__wsEc=$LASTEXITCODE; if ($null -ne $__wsEc) { exit $__wsEc }; if (-not $__wsOk) { exit 1 }";
        line = QuoteArg(app) + " -NoLogo -NoProfile -Command " + QuoteArg(wrapped);
      }
      else
      {
        app = FindCmd();
        if (string.IsNullOrEmpty(app)) { stage = 6; return 125; }
        line = QuoteArg(app) + " /d /s /c \"" + command + "\"";
      }
      StringBuilder ec = new StringBuilder(line);
      STARTUPINFO esi = new STARTUPINFO();
      esi.cb = Marshal.SizeOf(typeof(STARTUPINFO));
      IntPtr dupIn = IntPtr.Zero, dupOut = IntPtr.Zero, dupErr = IntPtr.Zero;
      IntPtr me = Native.GetCurrentProcess();
      if (attach)
      {
        Native.DuplicateHandle(me, Native.GetStdHandle(-10), me, out dupIn, 0, true, 2);
        Native.DuplicateHandle(me, Native.GetStdHandle(-11), me, out dupOut, 0, true, 2);
        Native.DuplicateHandle(me, Native.GetStdHandle(-12), me, out dupErr, 0, true, 2);
        esi.dwFlags = 0x100;
        esi.hStdInput = dupIn;
        esi.hStdOutput = dupOut;
        esi.hStdError = dupErr;
      }
      else
      {
        esi.dwFlags = 1;
        esi.wShowWindow = 0;
      }
      IntPtr deskPtr = IntPtr.Zero;
      string deskName = Environment.GetEnvironmentVariable("WINSUDO_DESKTOP");
      if (!string.IsNullOrEmpty(deskName)) { deskPtr = Marshal.StringToHGlobalUni(deskName); esi.lpDesktop = deskPtr; }
      PROCESS_INFORMATION epi;
      bool created = Native.CreateProcessW(app, ec, IntPtr.Zero, IntPtr.Zero, true, 0x00000004, IntPtr.Zero, cwd, ref esi, out epi);
      if (deskPtr != IntPtr.Zero) Marshal.FreeHGlobal(deskPtr);
      if (dupIn != IntPtr.Zero) Native.CloseHandle(dupIn);
      if (dupOut != IntPtr.Zero) Native.CloseHandle(dupOut);
      if (dupErr != IntPtr.Zero) Native.CloseHandle(dupErr);
      if (!created)
      {
        stage = 6; return 125;
      }
      try
      {
        if (primaryToken != IntPtr.Zero)
        {
          PROCESS_ACCESS_TOKEN pat = new PROCESS_ACCESS_TOKEN();
          pat.Token = primaryToken;
          pat.Thread = IntPtr.Zero;
          TokenService.BeginAssign();
          int st;
          try { st = Native.NtSetInformationProcess(epi.hProcess, 9, ref pat, (uint)Marshal.SizeOf(typeof(PROCESS_ACCESS_TOKEN))); }
          finally { TokenService.EndAssign(); }
          if (st != 0)
          {
            Native.TerminateProcess(epi.hProcess, 0xFFFFFFFF);
            stage = 7; return 125;
          }
        }
        Native.ResumeThread(epi.hThread);
        Native.WaitForSingleObject(epi.hProcess, 0xFFFFFFFF);
        uint code;
        if (!Native.GetExitCodeProcess(epi.hProcess, out code)) { stage = 6; return 125; }
        return (int)code;
      }
      finally
      {
        Native.CloseHandle(epi.hThread);
        Native.CloseHandle(epi.hProcess);
      }
    }
    List<Cand> candidates = GetCandidates(command, shellPref);
    for (int ci = 0; ci < candidates.Count; ci++)
    {
      Cand cand = candidates[ci];
      string cmdline;
      uint flags = 0x00000004; // CREATE_SUSPENDED
      if (cand.Kind == 0)
      {
        cmdline = QuoteArg(cand.Path);
      }
      else if (cand.Kind == 1)
      {
        cmdline = BuildPowerShellLine(cand.Path, command);
        flags |= 0x00000010; // CREATE_NEW_CONSOLE
      }
      else
      {
        cmdline = BuildCmdLine(cand.Path, command);
        flags |= 0x00000010; // CREATE_NEW_CONSOLE
      }
      StringBuilder cmd = new StringBuilder(cmdline);
      STARTUPINFO si = new STARTUPINFO();
      si.cb = Marshal.SizeOf(typeof(STARTUPINFO));
      si.dwFlags = 1;
      si.wShowWindow = 1;
      IntPtr deskPtr = IntPtr.Zero;
      string deskName = Environment.GetEnvironmentVariable("WINSUDO_DESKTOP");
      if (!string.IsNullOrEmpty(deskName)) { deskPtr = Marshal.StringToHGlobalUni(deskName); si.lpDesktop = deskPtr; }
      PROCESS_INFORMATION pi;
      bool cok = Native.CreateProcessW(cand.Path, cmd, IntPtr.Zero, IntPtr.Zero, false, flags, IntPtr.Zero, cwd, ref si, out pi);
      if (deskPtr != IntPtr.Zero) Marshal.FreeHGlobal(deskPtr);
      if (!cok)
      {
        continue;
      }
      bool ok = true;
      try
      {
        if (primaryToken != IntPtr.Zero)
        {
          PROCESS_ACCESS_TOKEN pat = new PROCESS_ACCESS_TOKEN();
          pat.Token = primaryToken;
          pat.Thread = IntPtr.Zero;
          TokenService.BeginAssign();
          int st;
          try { st = Native.NtSetInformationProcess(pi.hProcess, 9, ref pat, (uint)Marshal.SizeOf(typeof(PROCESS_ACCESS_TOKEN))); }
          finally { TokenService.EndAssign(); }
          if (st != 0)
          {
            Native.TerminateProcess(pi.hProcess, 0xFFFFFFFF);
            ok = false;
            stage = 7;
          }
        }
        if (ok)
        {
          Native.ResumeThread(pi.hThread);
          stage = 0;
          return 0;
        }
      }
      finally
      {
        Native.CloseHandle(pi.hThread);
        Native.CloseHandle(pi.hProcess);
      }
    }
    stage = 6;
    return 6;
  }
}
}
