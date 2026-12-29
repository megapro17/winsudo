namespace WinSudo
{
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

internal static class TokenService
{
  private static IntPtr savedAssignToken = IntPtr.Zero;

  internal static bool BeginAssign()
  {
    return savedAssignToken != IntPtr.Zero && Native.ImpersonateLoggedOnUser(savedAssignToken);
  }

  internal static void EndAssign()
  {
    Native.RevertToSelf();
  }

  internal static void CleanupAssign()
  {
    Native.RevertToSelf();
    if (savedAssignToken != IntPtr.Zero)
    {
      Native.CloseHandle(savedAssignToken);
      savedAssignToken = IntPtr.Zero;
    }
  }

  internal static IntPtr MakeSid(string s, List<IntPtr> alloc)
  {
    IntPtr p;
    if (!Native.ConvertStringSidToSidW(s, out p)) return IntPtr.Zero;
    alloc.Add(p);
    return p;
  }

  internal static bool SidExists(IntPtr sid)
  {
    uint cch = 260, cchD = 260;
    int use;
    StringBuilder n = new StringBuilder(260), d = new StringBuilder(260);
    return Native.LookupAccountSidW(null, sid, n, ref cch, d, ref cchD, out use);
  }

  internal static IntPtr GetTokenInfo(IntPtr token, int cls)
  {
    uint len = 0;
    Native.GetTokenInformation(token, cls, IntPtr.Zero, 0, out len);
    if (len == 0) return IntPtr.Zero;
    IntPtr buf = Marshal.AllocHGlobal((int)len);
    if (!Native.GetTokenInformation(token, cls, buf, len, out len))
    {
      Marshal.FreeHGlobal(buf);
      return IntPtr.Zero;
    }
    return buf;
  }

  internal static IntPtr BuildPrivileges(uint[] lows)
  {
    int stride = Marshal.SizeOf(typeof(LUID_AND_ATTRIBUTES));
    IntPtr buf = Marshal.AllocHGlobal(4 + lows.Length * stride);
    Marshal.WriteInt32(buf, 0, lows.Length);
    for (int i = 0; i < lows.Length; i++)
    {
      int off = 4 + i * stride;
      Marshal.WriteInt32(buf, off, (int)lows[i]);
      Marshal.WriteInt32(buf, off + 4, 0);
      Marshal.WriteInt32(buf, off + 8, 2);
    }
    return buf;
  }

  internal static bool AdjustPrivs(IntPtr token, uint[] lows)
  {
    IntPtr buf = BuildPrivileges(lows);
    uint len = (uint)(4 + lows.Length * Marshal.SizeOf(typeof(LUID_AND_ATTRIBUTES)));
    bool ok = Native.AdjustTokenPrivileges(token, false, buf, len, IntPtr.Zero, IntPtr.Zero);
    int err = Marshal.GetLastWin32Error();
    Marshal.FreeHGlobal(buf);
    if (!ok) return false;
    return err == 0 || err == 1300;
  }

  internal static bool EnableCurrentPrivs(uint[] lows)
  {
    IntPtr tok;
    if (!Native.OpenProcessToken(Native.GetCurrentProcess(), 0x0028, out tok)) return false;
    bool ok = AdjustPrivs(tok, lows);
    Native.CloseHandle(tok);
    return ok;
  }

  internal static uint FindPid(string name)
  {
    IntPtr snap = Native.CreateToolhelp32Snapshot(2, 0);
    if (snap == IntPtr.Zero || snap == (IntPtr)(-1)) return 0;
    try
    {
      PROCESSENTRY32W pe = new PROCESSENTRY32W();
      pe.dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32W));
      if (Native.Process32FirstW(snap, ref pe))
      {
        do
        {
          if (string.Equals(pe.szExeFile, name, StringComparison.OrdinalIgnoreCase)) return pe.th32ProcessID;
        } while (Native.Process32NextW(snap, ref pe));
      }
    }
    finally
    {
      Native.CloseHandle(snap);
    }
    return 0;
  }

  internal static bool GetProcessToken(uint pid, out IntPtr raw, out IntPtr dup)
  {
    raw = IntPtr.Zero;
    dup = IntPtr.Zero;
    IntPtr hp = Native.OpenProcess(0x0400, false, pid);
    if (hp == IntPtr.Zero) hp = Native.OpenProcess(0x1000, false, pid);
    if (hp == IntPtr.Zero) return false;
    try
    {
      IntPtr t;
      if (!Native.OpenProcessToken(hp, 0x0006, out t)) return false;
      IntPtr d;
      if (!Native.DuplicateTokenEx(t, Native.MAXIMUM_ALLOWED, IntPtr.Zero, 2, 2, out d))
      {
        Native.CloseHandle(t);
        return false;
      }
      raw = t;
      dup = d;
      return true;
    }
    finally
    {
      Native.CloseHandle(hp);
    }
  }

  internal static bool IsMember(IntPtr token, IntPtr sid)
  {
    bool m = false;
    if (!Native.CheckTokenMembership(token, sid, out m)) return false;
    return m;
  }

  internal static bool StartTiService()
  {
    IntPtr scm = Native.OpenSCManagerW(null, null, 0x0001);
    if (scm == IntPtr.Zero) return false;
    try
    {
      IntPtr svc = Native.OpenServiceW(scm, "TrustedInstaller", 0x0010);
      if (svc == IntPtr.Zero) return false;
      try { Native.StartServiceW(svc, 0, IntPtr.Zero); }
      finally { Native.CloseServiceHandle(svc); }
      return true;
    }
    finally
    {
      Native.CloseServiceHandle(scm);
    }
  }

  internal static uint[] RangePrivs(int from, int to)
  {
    uint[] a = new uint[to - from + 1];
    for (int i = 0; i < a.Length; i++) a[i] = (uint)(from + i);
    return a;
  }

  internal static bool IsCurrentAdmin()
  {
    List<IntPtr> alloc = new List<IntPtr>();
    try
    {
      IntPtr sid = MakeSid("S-1-5-32-544", alloc);
      if (sid == IntPtr.Zero) return false;
      return IsMember(IntPtr.Zero, sid);
    }
    finally
    {
      for (int i = 0; i < alloc.Count; i++) Native.LocalFree(alloc[i]);
    }
  }

  internal static IntPtr CreateAllAccess(IntPtr baseToken, int osMajor, out int stage)
  {
    stage = 0;
    List<IntPtr> alloc = new List<IntPtr>();
    IntPtr groupsBuf = IntPtr.Zero, pgBuf = IntPtr.Zero, daclBuf = IntPtr.Zero;
    IntPtr newGroups = IntPtr.Zero, userBuf = IntPtr.Zero, ownerBuf = IntPtr.Zero;
    IntPtr privBuf = IntPtr.Zero, sourceBuf = IntPtr.Zero, sqosBuf = IntPtr.Zero;
    try
    {
      string[] good = {
        "S-1-1-0", "S-1-2-0", "S-1-2-1", "S-1-5-4", "S-1-5-6", "S-1-5-11",
        "S-1-5-15", "S-1-5-113", "S-1-5-114", "S-1-5-32-544", "S-1-5-32-545",
        "S-1-5-64-10",
        "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464"
      };
      uint[] goodAttr = { 7, 15, 7, 7, 7, 7, 7, 7, 7, 15, 15, 7, 14 };
      string[] extra = {
        "S-1-5-32-547", "S-1-5-32-548", "S-1-5-32-549", "S-1-5-32-550",
        "S-1-5-32-551", "S-1-5-32-552", "S-1-5-32-554", "S-1-5-32-555",
        "S-1-5-32-556", "S-1-5-32-558", "S-1-5-32-559", "S-1-5-32-560",
        "S-1-5-32-561", "S-1-5-32-562", "S-1-5-32-568", "S-1-5-32-569",
        "S-1-5-32-573", "S-1-5-32-574", "S-1-5-32-575", "S-1-5-32-576",
        "S-1-5-32-577", "S-1-5-32-578", "S-1-5-32-579", "S-1-5-32-580",
        "S-1-5-32-581", "S-1-5-32-582", "S-1-5-32-583"
      };
      IntPtr sidSystem = MakeSid("S-1-5-18", alloc);
      if (sidSystem == IntPtr.Zero) { stage = 21; return IntPtr.Zero; }
      IntPtr[] goodSid = new IntPtr[good.Length];
      for (int i = 0; i < good.Length; i++)
      {
        goodSid[i] = MakeSid(good[i], alloc);
        if (goodSid[i] == IntPtr.Zero) { stage = 22; return IntPtr.Zero; }
      }
      List<IntPtr> extraSid = new List<IntPtr>();
      for (int i = 0; i < extra.Length; i++)
      {
        IntPtr s = MakeSid(extra[i], alloc);
        if (s != IntPtr.Zero && SidExists(s)) extraSid.Add(s);
      }
      groupsBuf = GetTokenInfo(baseToken, 2);
      pgBuf = GetTokenInfo(baseToken, 5);
      daclBuf = GetTokenInfo(baseToken, 6);
      if (groupsBuf == IntPtr.Zero || pgBuf == IntPtr.Zero || daclBuf == IntPtr.Zero)
      {
        stage = 23;
        return IntPtr.Zero;
      }
      int saSize = Marshal.SizeOf(typeof(SID_AND_ATTRIBUTES));
      int off = IntPtr.Size;
      int baseCount = Marshal.ReadInt32(groupsBuf, 0);
      List<IntPtr> preservedSid = new List<IntPtr>();
      List<uint> preservedAttr = new List<uint>();
      for (int i = 0; i < baseCount; i++)
      {
        int pos = off + i * saSize;
        IntPtr sid = Marshal.ReadIntPtr(groupsBuf, pos);
        uint attr = (uint)Marshal.ReadInt32(groupsBuf, pos + IntPtr.Size);
        bool skip = false;
        for (int j = 0; j < goodSid.Length; j++)
        {
          if (Native.EqualSid(sid, goodSid[j])) { skip = true; break; }
        }
        if (!skip)
        {
          for (int j = 0; j < extraSid.Count; j++)
          {
            if (Native.EqualSid(sid, extraSid[j])) { skip = true; break; }
          }
        }
        if (!skip)
        {
          attr &= ~0x10u;
          if (Marshal.ReadByte(sid, 7) <= 5) attr |= 0x4u;
          preservedSid.Add(sid);
          preservedAttr.Add(attr);
        }
      }
      int total = goodSid.Length + extraSid.Count + preservedSid.Count;
      newGroups = Marshal.AllocHGlobal(off + total * saSize);
      Marshal.WriteInt32(newGroups, 0, total);
      int idx = 0;
      for (int i = 0; i < goodSid.Length; i++)
      {
        int pos = off + idx * saSize;
        Marshal.WriteIntPtr(newGroups, pos, goodSid[i]);
        Marshal.WriteInt32(newGroups, pos + IntPtr.Size, (int)goodAttr[i]);
        idx++;
      }
      for (int i = 0; i < extraSid.Count; i++)
      {
        int pos = off + idx * saSize;
        Marshal.WriteIntPtr(newGroups, pos, extraSid[i]);
        Marshal.WriteInt32(newGroups, pos + IntPtr.Size, 15);
        idx++;
      }
      for (int i = 0; i < preservedSid.Count; i++)
      {
        int pos = off + idx * saSize;
        Marshal.WriteIntPtr(newGroups, pos, preservedSid[i]);
        Marshal.WriteInt32(newGroups, pos + IntPtr.Size, (int)preservedAttr[i]);
        idx++;
      }
      userBuf = Marshal.AllocHGlobal(saSize);
      Marshal.WriteIntPtr(userBuf, 0, sidSystem);
      Marshal.WriteInt32(userBuf, IntPtr.Size, 0);
      ownerBuf = Marshal.AllocHGlobal(IntPtr.Size);
      Marshal.WriteIntPtr(ownerBuf, 0, sidSystem);
      int privCount = (osMajor >= 10) ? 35 : 34;
      privBuf = BuildPrivileges(RangePrivs(2, 1 + privCount));
      sourceBuf = Marshal.AllocHGlobal(16);
      byte[] srcName = Encoding.ASCII.GetBytes("CredPro\0");
      for (int i = 0; i < 8; i++) Marshal.WriteByte(sourceBuf, i, srcName[i]);
      LUID luid;
      Native.AllocateLocallyUniqueId(out luid);
      Marshal.WriteInt32(sourceBuf, 8, (int)luid.LowPart);
      Marshal.WriteInt32(sourceBuf, 12, luid.HighPart);
      SECURITY_QUALITY_OF_SERVICE sqos = new SECURITY_QUALITY_OF_SERVICE();
      sqos.Length = (uint)Marshal.SizeOf(typeof(SECURITY_QUALITY_OF_SERVICE));
      sqos.ImpersonationLevel = 3;
      sqos.ContextTrackingMode = 0;
      sqos.EffectiveOnly = 0;
      sqosBuf = Marshal.AllocHGlobal((int)sqos.Length);
      Marshal.StructureToPtr(sqos, sqosBuf, false);
      OBJECT_ATTRIBUTES oa = new OBJECT_ATTRIBUTES();
      oa.Length = (uint)Marshal.SizeOf(typeof(OBJECT_ATTRIBUTES));
      oa.SecurityQualityOfService = sqosBuf;
      LUID authId;
      authId.LowPart = 0x3e7;
      authId.HighPart = 0;
      long expiration = -1;
      IntPtr tok;
      int st = Native.ZwCreateToken(out tok, Native.TOKEN_ALL_ACCESS, ref oa, 2, ref authId, ref expiration,
        userBuf, newGroups, privBuf, ownerBuf, pgBuf, daclBuf, sourceBuf);
      if (st != 0) { stage = 24; return IntPtr.Zero; }
      return tok;
    }
    finally
    {
      if (groupsBuf != IntPtr.Zero) Marshal.FreeHGlobal(groupsBuf);
      if (pgBuf != IntPtr.Zero) Marshal.FreeHGlobal(pgBuf);
      if (daclBuf != IntPtr.Zero) Marshal.FreeHGlobal(daclBuf);
      if (newGroups != IntPtr.Zero) Marshal.FreeHGlobal(newGroups);
      if (userBuf != IntPtr.Zero) Marshal.FreeHGlobal(userBuf);
      if (ownerBuf != IntPtr.Zero) Marshal.FreeHGlobal(ownerBuf);
      if (privBuf != IntPtr.Zero) Marshal.FreeHGlobal(privBuf);
      if (sourceBuf != IntPtr.Zero) Marshal.FreeHGlobal(sourceBuf);
      if (sqosBuf != IntPtr.Zero) Marshal.FreeHGlobal(sqosBuf);
      for (int i = 0; i < alloc.Count; i++) Native.LocalFree(alloc[i]);
    }
  }

  internal static bool AcquirePrimary(int access, bool useAllToken, out IntPtr primary, out int stage)
  {
    primary = IntPtr.Zero;
    stage = 0;
    if (!EnableCurrentPrivs(new uint[] { 20, 29 })) { stage = 1; return false; }
    List<IntPtr> alloc = new List<IntPtr>();
    IntPtr sidSystem = IntPtr.Zero, sidTI = IntPtr.Zero;
    IntPtr raw = IntPtr.Zero, dup = IntPtr.Zero, chosen = IntPtr.Zero;
    bool impersonating = false;
    bool success = false;
    try
    {
      sidSystem = MakeSid("S-1-5-18", alloc);
      sidTI = MakeSid("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", alloc);
      if (sidSystem == IntPtr.Zero || sidTI == IntPtr.Zero) { stage = 3; return false; }
      string[] procs = {
        "lsass.exe", "smss.exe", "csrss.exe", "lsm.exe", "wmiprvse.exe",
        "services.exe", "winlogon.exe", "wininit.exe", "trustedinstaller.exe", "logonui.exe"
      };
      for (int i = 0; i < procs.Length; i++)
      {
        uint pid = FindPid(procs[i]);
        if (pid == 0) continue;
        IntPtr rt, dt;
        if (!GetProcessToken(pid, out rt, out dt)) continue;
        if (IsMember(dt, sidSystem)) { raw = rt; dup = dt; break; }
        Native.CloseHandle(rt);
        Native.CloseHandle(dt);
      }
      if (dup == IntPtr.Zero) { stage = 2; return false; }
      AdjustPrivs(dup, new uint[] { 3, 2 });
      if (!Native.ImpersonateLoggedOnUser(dup)) { stage = 3; return false; }
      impersonating = true;
      if (useAllToken)
      {
        OSVERSIONINFOW ver = new OSVERSIONINFOW();
        ver.dwOSVersionInfoSize = (uint)Marshal.SizeOf(typeof(OSVERSIONINFOW));
        Native.RtlGetVersion(ref ver);
        int innerStage;
        chosen = CreateAllAccess(dup, (int)ver.dwMajorVersion, out innerStage);
      }
      if (access == 1)
      {
        if (chosen == IntPtr.Zero) { chosen = raw; raw = IntPtr.Zero; }
      }
      else
      {
        if (chosen == IntPtr.Zero)
        {
          uint tiPid = FindPid("trustedinstaller.exe");
          if (tiPid == 0)
          {
            StartTiService();
            for (int i = 0; i < 500 && tiPid == 0; i++)
            {
              Thread.Sleep(10);
              tiPid = FindPid("trustedinstaller.exe");
            }
          }
          if (tiPid != 0)
          {
            IntPtr rt, dt;
            if (GetProcessToken(tiPid, out rt, out dt))
            {
              if (IsMember(dt, sidTI)) { chosen = rt; rt = IntPtr.Zero; }
              if (rt != IntPtr.Zero) Native.CloseHandle(rt);
              Native.CloseHandle(dt);
            }
          }
        }
      }
      if (chosen == IntPtr.Zero) { stage = 4; return false; }
      if (raw != IntPtr.Zero) { Native.CloseHandle(raw); raw = IntPtr.Zero; }
      if (!Native.DuplicateTokenEx(chosen, Native.MAXIMUM_ALLOWED, IntPtr.Zero, 2, 1, out primary)) { stage = 5; return false; }
      Native.CloseHandle(chosen);
      chosen = IntPtr.Zero;
      savedAssignToken = dup;
      dup = IntPtr.Zero;
      Native.RevertToSelf();
      impersonating = false;
      success = true;
      return true;
    }
    finally
    {
      if (impersonating && !success) Native.RevertToSelf();
      if (chosen != IntPtr.Zero) Native.CloseHandle(chosen);
      if (raw != IntPtr.Zero) Native.CloseHandle(raw);
      if (dup != IntPtr.Zero) Native.CloseHandle(dup);
      for (int i = 0; i < alloc.Count; i++) Native.LocalFree(alloc[i]);
    }
  }
}
}
