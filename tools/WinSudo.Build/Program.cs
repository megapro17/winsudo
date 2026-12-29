using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace WinSudo.Build
{
    internal static class Program
    {
        private static string FindRoot()
        {
            string dir = AppContext.BaseDirectory;
            while (!string.IsNullOrEmpty(dir))
            {
                if (File.Exists(Path.Combine(dir, "winsudo.csproj")) &&
                    Directory.Exists(Path.Combine(dir, "template")) &&
                    Directory.Exists(Path.Combine(dir, "src", "Core")))
                    return dir;
                DirectoryInfo parent = Directory.GetParent(dir);
                dir = parent == null ? null : parent.FullName;
            }
            dir = Directory.GetCurrentDirectory();
            while (!string.IsNullOrEmpty(dir))
            {
                if (File.Exists(Path.Combine(dir, "winsudo.csproj")) &&
                    Directory.Exists(Path.Combine(dir, "template")))
                    return dir;
                DirectoryInfo parent = Directory.GetParent(dir);
                dir = parent == null ? null : parent.FullName;
            }
            throw new InvalidOperationException("Cannot find repository root (winsudo.csproj)");
        }

        private static string BuildCoreSource(string root)
        {
            var lines = new List<string>();
            string coreDir = Path.Combine(root, "src", "Core");
            foreach (string path in Directory.GetFiles(coreDir, "*.cs").OrderBy(p => p, StringComparer.Ordinal))
            {
                foreach (string raw in File.ReadAllLines(path))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal)) continue;
                    if (line.StartsWith("'@", StringComparison.Ordinal))
                        throw new InvalidOperationException(path + ": line starts with PowerShell here-string terminator: " + line);
                    lines.Add(line);
                }
            }
            return string.Join("\n", lines);
        }

        private static int Bundle(string root)
        {
            string templatePath = Path.Combine(root, "template", "winsudo.template.ps1");
            string template = File.ReadAllText(templatePath);
            const string marker = "//__CSHARP_SOURCE__";
            int count = 0, pos = 0;
            while ((pos = template.IndexOf(marker, pos, StringComparison.Ordinal)) >= 0) { count++; pos += marker.Length; }
            if (count != 1) throw new InvalidOperationException("template must contain exactly one " + marker + " marker");

            string output = template.Replace(marker, BuildCoreSource(root));
            foreach (char c in output)
            {
                if (c > 127)
                    throw new InvalidOperationException("bundled winsudo.ps1 must stay ASCII (Windows PowerShell 5.1 reads BOM-less files as ANSI)");
            }
            string target = Path.Combine(root, "winsudo.ps1");
            File.WriteAllText(target, output, new ASCIIEncoding());

            Console.WriteLine("wrote {0} ({1} chars)", target, output.Length);
            return 0;
        }

        private static int BuildExe(string root, string configuration)
        {
            string project = Path.Combine(root, "winsudo.csproj");
            var psi = new System.Diagnostics.ProcessStartInfo("dotnet", "build \"" + project + "\" -c " + configuration);
            psi.UseShellExecute = false;
            Console.WriteLine("+ dotnet build \"{0}\" -c {1}", project, configuration);
            using (var p = System.Diagnostics.Process.Start(psi))
            {
                p.WaitForExit();
                if (p.ExitCode == 0)
                {
                    Console.WriteLine("net48: {0}", Path.Combine(root, "bin", configuration, "net48", "winsudo.exe"));
                    Console.WriteLine("net10: {0}", Path.Combine(root, "bin", configuration, "net10.0", "winsudo.exe"));
                }
                return p.ExitCode;
            }
        }

        private static int Main(string[] args)
        {
            string configuration = "Release";
            bool bundleOnly = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--bundle-only") bundleOnly = true;
                else if (args[i] == "-c" && i + 1 < args.Length) configuration = args[++i];
                else if (args[i] == "--configuration" && i + 1 < args.Length) configuration = args[++i];
                else { Console.Error.WriteLine("usage: WinSudo.Build [--bundle-only] [-c Release|Debug]"); return 2; }
            }
            try
            {
                string root = FindRoot();
                int rc = Bundle(root);
                if (rc != 0 || bundleOnly) return rc;
                return BuildExe(root, configuration);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("build failed: " + ex.Message);
                return 1;
            }
        }
    }
}
