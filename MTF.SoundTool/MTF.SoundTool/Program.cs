/*
    This file is part of MTF Sound Tool.
    MTF Sound Tool is free software: you can redistribute it
    and/or modify it under the terms of the GNU General Public License
    as published by the Free Software Foundation, either version 3 of
    the License, or (at your option) any later version.
    MTF Sound Tool is distributed in the hope that it will
    be useful, but WITHOUT ANY WARRANTY; without even the implied
    warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.
    See the GNU General Public License for more details.
    You should have received a copy of the GNU General Public License
    along with MTF Sound Tool. If not, see <https://www.gnu.org/licenses/>6.
*/

using Microsoft.Win32;
using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows.Forms;

namespace MTF.SoundTool
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            AppDomain.CurrentDomain.UnhandledException += (sender, e) => ReportError(e.ExceptionObject as Exception);
            Application.ThreadException += (sender, e) => ReportError(e.Exception);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

            try
            {
                CosturaUtility.Initialize();
                Run();
            }
            catch (Exception Ex)
            {
                ReportError(Ex);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Run()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new App());
        }

        private static string ReadRegistry(string Key, string Name)
        {
            try
            {
                return Registry.GetValue(Key, Name, null)?.ToString() ?? "?";
            }
            catch (Exception)
            {
                return "?";
            }
        }

        private static string WriteErrorLog(Exception Ex)
        {
            const string WindowsKey = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            const string FrameworkKey = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full";

            string Report = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] MTF Sound Tool {typeof(Program).Assembly.GetName().Version}{Environment.NewLine}" +
                $"{ReadRegistry(WindowsKey, "ProductName")} {ReadRegistry(WindowsKey, "DisplayVersion")} build {ReadRegistry(WindowsKey, "CurrentBuild")} ({(Environment.Is64BitOperatingSystem ? "64" : "32")}-bit), .NET Framework release {ReadRegistry(FrameworkKey, "Release")}, folder: {AppDomain.CurrentDomain.BaseDirectory}{Environment.NewLine}" +
                $"{Ex}{Environment.NewLine}{Environment.NewLine}";

            foreach (string Folder in new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MTF.SoundTool"), Path.GetTempPath() })
            {
                try
                {
                    Directory.CreateDirectory(Folder);
                    string LogPath = Path.Combine(Folder, "error.log");
                    File.AppendAllText(LogPath, Report);

                    return LogPath;
                }
                catch (Exception)
                {
                }
            }

            return null;
        }

        private static void ReportError(Exception Ex)
        {
            if (Ex == null || Ex is ThreadAbortException)
                return;

            string LogPath = WriteErrorLog(Ex);
            string Details = LogPath == null ? "" : $"{Environment.NewLine}{Environment.NewLine}The details were saved to:{Environment.NewLine}{LogPath}{Environment.NewLine}{Environment.NewLine}Please send this file when reporting the problem.";

            try
            {
                MessageBox.Show($"MT Framework Sound Tool ran into an error:{Environment.NewLine}{Environment.NewLine}{Ex.GetType().Name}: {Ex.Message}{Details}", "MT Framework Sound Tool", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception)
            {
            }
        }
    }
}
