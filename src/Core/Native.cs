#pragma warning disable 0649
namespace WinSudo
{
using System;
using System.Runtime.InteropServices;
using System.Text;

internal struct LUID { public uint LowPart; public int HighPart; }
internal struct LUID_AND_ATTRIBUTES { public LUID Luid; public uint Attributes; }
internal struct SID_AND_ATTRIBUTES { public IntPtr Sid; public uint Attributes; }
internal struct SECURITY_QUALITY_OF_SERVICE { public uint Length; public int ImpersonationLevel; public byte ContextTrackingMode; public byte EffectiveOnly; }
internal struct OBJECT_ATTRIBUTES { public uint Length; public IntPtr RootDirectory; public IntPtr ObjectName; public uint Attributes; public IntPtr SecurityDescriptor; public IntPtr SecurityQualityOfService; }
internal struct PROCESS_ACCESS_TOKEN { public IntPtr Token; public IntPtr Thread; }
[StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
internal struct OSVERSIONINFOW
{
  public uint dwOSVersionInfoSize;
  public uint dwMajorVersion;
  public uint dwMinorVersion;
  public uint dwBuildNumber;
  public uint dwPlatformId;
  [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string szCSDVersion;
}
[StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
internal struct STARTUPINFO
{
  public int cb;
  public IntPtr lpReserved;
  public IntPtr lpDesktop;
  public IntPtr lpTitle;
  public int dwX;
  public int dwY;
  public int dwXSize;
  public int dwYSize;
  public int dwXCountChars;
  public int dwYCountChars;
  public int dwFillAttribute;
  public int dwFlags;
  public short wShowWindow;
  public short cbReserved2;
  public IntPtr lpReserved2;
  public IntPtr hStdInput;
  public IntPtr hStdOutput;
  public IntPtr hStdError;
}
internal struct PROCESS_INFORMATION { public IntPtr hProcess; public IntPtr hThread; public int dwProcessId; public int dwThreadId; }
[StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
internal struct PROCESSENTRY32W
{
  public uint dwSize;
  public uint cntUsage;
  public uint th32ProcessID;
  public IntPtr th32DefaultHeapID;
  public uint th32ModuleID;
  public uint cntThreads;
  public uint th32ParentProcessID;
  public int pcPriClassBase;
  public uint dwFlags;
  [MarshalAs(UnmanagedType.ByValTStr, SizeConst=260)] public string szExeFile;
}

internal static class Native
{
  internal const uint MAXIMUM_ALLOWED = 0x02000000;
  internal const uint TOKEN_ALL_ACCESS = 0xF01FF;

  [DllImport("kernel32.dll", SetLastError=true)] internal static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
  [DllImport("kernel32.dll", SetLastError=true)] internal static extern bool CloseHandle(IntPtr h);
  [DllImport("kernel32.dll", SetLastError=true)] internal static extern IntPtr GetCurrentProcess();
  [DllImport("kernel32.dll", SetLastError=true)] internal static extern IntPtr GetStdHandle(int n);
  [DllImport("kernel32.dll", SetLastError=true)] internal static extern bool DuplicateHandle(IntPtr hSourceProcess, IntPtr hSource, IntPtr hTargetProcess, out IntPtr hTarget, uint access, bool inherit, uint options);
  [DllImport("kernel32.dll", SetLastError=true, EntryPoint="CreateProcessW", CharSet=CharSet.Unicode, ExactSpelling=true)] internal static extern bool CreateProcessW(string app, StringBuilder cmdline, IntPtr pa, IntPtr ta, bool inherit, uint flags, IntPtr env, string cwd, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
  [DllImport("kernel32.dll")] internal static extern uint ResumeThread(IntPtr h);
  [DllImport("kernel32.dll", SetLastError=true)] internal static extern bool TerminateProcess(IntPtr h, uint code);
  [DllImport("kernel32.dll", SetLastError=true)] internal static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
  [DllImport("kernel32.dll", SetLastError=true, EntryPoint="Process32FirstW", CharSet=CharSet.Unicode, ExactSpelling=true)] internal static extern bool Process32FirstW(IntPtr snap, ref PROCESSENTRY32W pe);
  [DllImport("kernel32.dll", SetLastError=true, EntryPoint="Process32NextW", CharSet=CharSet.Unicode, ExactSpelling=true)] internal static extern bool Process32NextW(IntPtr snap, ref PROCESSENTRY32W pe);
  [DllImport("kernel32.dll", SetLastError=true)] internal static extern IntPtr LocalFree(IntPtr h);
  [DllImport("kernel32.dll", SetLastError=true)] internal static extern uint WaitForSingleObject(IntPtr h, uint ms);
  [DllImport("kernel32.dll", SetLastError=true)] internal static extern bool GetExitCodeProcess(IntPtr h, out uint code);

  [DllImport("advapi32.dll", SetLastError=true)] internal static extern bool OpenProcessToken(IntPtr hProc, uint access, out IntPtr hToken);
  [DllImport("advapi32.dll", SetLastError=true)] internal static extern bool AdjustTokenPrivileges(IntPtr hToken, bool disableAll, IntPtr newState, uint bufLen, IntPtr prev, IntPtr retLen);
  [DllImport("advapi32.dll", SetLastError=true)] internal static extern bool DuplicateTokenEx(IntPtr hExisting, uint access, IntPtr attrs, int impLevel, int tokenType, out IntPtr hNew);
  [DllImport("advapi32.dll", SetLastError=true)] internal static extern bool ImpersonateLoggedOnUser(IntPtr hToken);
  [DllImport("advapi32.dll", SetLastError=true)] internal static extern bool RevertToSelf();
  [DllImport("advapi32.dll", SetLastError=true)] internal static extern bool CheckTokenMembership(IntPtr hToken, IntPtr sid, out bool isMember);
  [DllImport("advapi32.dll", SetLastError=true)] internal static extern bool GetTokenInformation(IntPtr hToken, int infoClass, IntPtr info, uint length, out uint returnLength);
  [DllImport("advapi32.dll", SetLastError=true)] internal static extern bool EqualSid(IntPtr sid1, IntPtr sid2);
  [DllImport("advapi32.dll", SetLastError=true)] internal static extern bool AllocateLocallyUniqueId(out LUID luid);
  [DllImport("advapi32.dll", SetLastError=true, EntryPoint="ConvertStringSidToSidW", CharSet=CharSet.Unicode, ExactSpelling=true)] internal static extern bool ConvertStringSidToSidW(string str, out IntPtr sid);
  [DllImport("advapi32.dll", SetLastError=true, EntryPoint="LookupAccountSidW", CharSet=CharSet.Unicode, ExactSpelling=true)] internal static extern bool LookupAccountSidW(string system, IntPtr sid, StringBuilder name, ref uint cchName, StringBuilder domain, ref uint cchDomain, out int use);
  [DllImport("advapi32.dll", SetLastError=true, EntryPoint="OpenSCManagerW", CharSet=CharSet.Unicode, ExactSpelling=true)] internal static extern IntPtr OpenSCManagerW(string machine, string db, uint access);
  [DllImport("advapi32.dll", SetLastError=true, EntryPoint="OpenServiceW", CharSet=CharSet.Unicode, ExactSpelling=true)] internal static extern IntPtr OpenServiceW(IntPtr scm, string name, uint access);
  [DllImport("advapi32.dll", SetLastError=true, EntryPoint="StartServiceW", CharSet=CharSet.Unicode, ExactSpelling=true)] internal static extern bool StartServiceW(IntPtr svc, uint argc, IntPtr argv);
  [DllImport("advapi32.dll", SetLastError=true)] internal static extern bool CloseServiceHandle(IntPtr h);

  [DllImport("ntdll.dll")] internal static extern int ZwCreateToken(out IntPtr token, uint access, ref OBJECT_ATTRIBUTES oa, int tokenType, ref LUID authId, ref long expiration, IntPtr user, IntPtr groups, IntPtr privileges, IntPtr owner, IntPtr primaryGroup, IntPtr defaultDacl, IntPtr source);
  [DllImport("ntdll.dll")] internal static extern int NtSetInformationProcess(IntPtr hProc, int infoClass, ref PROCESS_ACCESS_TOKEN tokenInfo, uint length);
  [DllImport("ntdll.dll")] internal static extern int RtlGetVersion(ref OSVERSIONINFOW ver);
}
}
