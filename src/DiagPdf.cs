// A document of the web Advisor as a PDF: the browser of Windows (Edge, else Chrome) prints our own page /print/<id> without a
// window. Nothing is installed for it and no text of a document becomes a command. SPDX-License-Identifier: MIT
using System.Diagnostics;

namespace TcAgent;

public static class DiagPdf
{
    static string Browser()
    {
        var roots = new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.LocalApplicationData }.Select(Environment.GetFolderPath).Where(r => r.Length > 0);
        return roots.SelectMany(r => new[] { Path.Combine(r, "Microsoft", "Edge", "Application", "msedge.exe"), Path.Combine(r, "Google", "Chrome", "Application", "chrome.exe") })
                    .Append("/usr/bin/google-chrome").FirstOrDefault(File.Exists)
               ?? throw new ArgumentException("no Microsoft Edge or Google Chrome on this PC, it makes the PDF");
    }

    static readonly SemaphoreSlim one = new(1, 1);

    /// <summary>address: a page of this server.</summary>
    public static byte[] Print(string address)
    {
        var browser = Browser();
        if (!one.Wait(TimeSpan.FromSeconds(40))) throw new ArgumentException("another PDF is still being made");
        var dir = Path.Combine(Path.GetTempPath(), "tcagent-pdf-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            var pdf = Path.Combine(dir, "document.pdf");
            var psi = new ProcessStartInfo(browser) { UseShellExecute = false, CreateNoWindow = true };
            foreach (var a in new[] { "--headless=new", "--disable-gpu", "--no-first-run", "--no-default-browser-check", "--disable-extensions", "--disable-background-networking", "--disable-component-update", "--disable-sync", "--user-data-dir=" + Path.Combine(dir, "profile"),
                                      "--no-pdf-header-footer", "--virtual-time-budget=10000", "--print-to-pdf=" + pdf }) psi.ArgumentList.Add(a);
            if (!OperatingSystem.IsWindows()) psi.ArgumentList.Add("--no-sandbox");
            psi.ArgumentList.Add(address);
            using var p = Process.Start(psi)!;
            if (!p.WaitForExit(30_000)) { try { p.Kill(true); } catch (InvalidOperationException) { } throw new ArgumentException("the PDF was not ready after 30 s"); }
            // the process of Edge may end before the one that writes the file
            for (int i = 0; i < 50 && !File.Exists(pdf); i++) Thread.Sleep(100);
            for (int i = 0; ; i++)
                try { return File.ReadAllBytes(pdf); }
                catch (FileNotFoundException) { throw new ArgumentException("the browser made no PDF"); }
                catch (IOException) when (i < 30) { Thread.Sleep(100); }
        }
        finally
        {
            one.Release();
            for (int i = 0; i < 5; i++) try { Directory.Delete(dir, true); break; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Thread.Sleep(200); }
        }
    }
}
