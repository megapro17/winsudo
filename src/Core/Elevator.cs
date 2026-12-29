namespace WinSudo
{
using System;

public static class Elevator
{
  public const int AccessAdmin = 0;
  public const int AccessSystem = 1;
  public const int AccessTrustedInstaller = 2;

  public static int LastStage { get; private set; }

  public static bool IsCurrentAdmin()
  {
    return TokenService.IsCurrentAdmin();
  }

  public static int Launch(int access, bool useAllToken, bool enableAllPrivs, string command, string cwd, bool exec, string shellPref)
  {
    LastStage = 0;
    IntPtr primary = IntPtr.Zero;
    int stage = 0;
    try
    {
      if (access == AccessAdmin)
      {
        if (enableAllPrivs) TokenService.EnableCurrentPrivs(TokenService.RangePrivs(2, 36));
      }
      else
      {
        if (!TokenService.AcquirePrimary(access, useAllToken, out primary, out stage))
        {
          int st = stage == 0 ? 20 : stage;
          LastStage = st;
          return exec ? 125 : st;
        }
        if (enableAllPrivs) TokenService.AdjustPrivs(primary, TokenService.RangePrivs(2, 36));
      }
      int rc = ProcessLauncher.Spawn(command, cwd, primary, exec, shellPref, out stage);
      if (exec)
      {
        if (stage != 0) { LastStage = stage; return 125; }
        return rc;
      }
      LastStage = rc;
      return rc;
    }
    finally
    {
      TokenService.CleanupAssign();
      if (primary != IntPtr.Zero) Native.CloseHandle(primary);
    }
  }
}
}
