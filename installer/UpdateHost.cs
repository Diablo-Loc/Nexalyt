// Windows .NET Framework host. It cannot share a runtime or lock a file replaced by Setup.
using System;
using System.IO;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Nexalyt.Desktop;

internal static class UpdateHost
{
#if OWNED
    const string Product = "Nexalyt Installer Trial";
#else
    const string Product = "Nexalyt";
#endif
    static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Product);
    static readonly string Ui = Path.Combine(Root, "ui", "Nexalyt.exe");
    static readonly string Here = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
    static readonly string Self = Path.Combine(Here, "Nexalyt.Update.exe");
    static readonly string Recovery = Path.Combine(Here, "restore.exe");
    static readonly string Manifest = Path.Combine(Root, "package-manifest.json");
    static readonly string Cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nexalyt.Updates");
    const string Active = @"Global\Nexalyt.Install.Active";
    const int Restored = 10, Skipped = 11, Unsafe = 12;
    static string Hash(string path)
    {
        using (var file = File.OpenRead(path))
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
    }
    static void Require(bool ok)
    {
        if (!ok) throw new InvalidDataException("Update verification failed.");
    }
    static void CheckPath(string path)
    {
        for (var p = path; p != null; p = Path.GetDirectoryName(p))
            Require((File.GetAttributes(p) & FileAttributes.ReparsePoint) == 0);
    }
    static bool Trusted(SecurityIdentifier sid)
    {
        return sid != null && (sid.IsWellKnown(WellKnownSidType.LocalSystemSid) ||
            sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) ||
            sid.Value == "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464");
    }

    // The elevated process must make its own authorization decision. Never treat
    // a self-consistent digest in a writable backup directory as trusted code.
    static void Protected(string path, bool directory)
    {
        CheckPath(path);
        FileSystemSecurity acl = directory ? (FileSystemSecurity)Directory.GetAccessControl(path) : File.GetAccessControl(path);
        var descriptor = new RawSecurityDescriptor(acl.GetSecurityDescriptorBinaryForm(), 0);
        Require(Trusted(descriptor.Owner) && descriptor.DiscretionaryAcl != null);
        foreach (GenericAce entry in descriptor.DiscretionaryAcl)
        {
            var ace = entry as CommonAce;
            Require(ace != null && !ace.IsCallback);
            if ((ace.AceFlags & AceFlags.InheritOnly) != 0) continue;
            if (ace.AceQualifier == AceQualifier.AccessAllowed &&
                (unchecked((uint)ace.AccessMask) & 0x500D0156u) != 0) Require(Trusted(ace.SecurityIdentifier));
        }
    }

    static void VerifyBackup(string backup, string expected)
    {
        Protected(Path.GetDirectoryName(backup), true);
        Protected(backup, false);
        Protected(backup + ".sha256", false);
        Require(new FileInfo(backup + ".sha256").Length == 64 && new FileInfo(backup).Length <= 268435456L);
        var stored = File.ReadAllText(backup + ".sha256").ToUpperInvariant();
        Require((expected == null || stored == expected) && Hash(backup) == stored);
    }

    static bool ActiveApp()
    {
        Mutex other;
        if (!Mutex.TryOpenExisting(Active, out other)) return false;
        other.Dispose();
        return true;
    }
    static bool Elevated()
    {
        using (var user = WindowsIdentity.GetCurrent())
            return new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator);
    }
    static int Main(string[] args)
    {
        try
        {
            Guid id;
            Require(args.Length == 4 && Guid.TryParseExact(args[1], "N", out id));
            var ticket = UpdateTicket.Verify(args[2]);
            var version = FileVersionInfo.GetVersionInfo(Ui);
            Require(Here.Equals(Path.Combine(Root, "updates", version.FileVersion), StringComparison.OrdinalIgnoreCase));
            Protected(Root, true);
            Protected(Path.GetDirectoryName(Here), true);
            Protected(Here, true);
            Protected(Self, false);
            Protected(Path.GetDirectoryName(Ui), true);
            Protected(Ui, false);
            Protected(Recovery, false);
            var current = version.ProductVersion.Split('+')[0];
            var core = new Version(current.Split('-')[0]);
            Require(new Version(ticket.VersionText) > core || (current.Contains("-rc.") && ticket.VersionText == core.ToString()));
            var file = Path.Combine(Cache, args[1] + ".bin");
            if (args[0] == "handoff")
            {
                Require(!Elevated());
                int pid;
                Require(int.TryParse(args[3], out pid));
                using (var parent = Process.GetProcessById(pid))
                {
                    // Keep the kernel process object alive across the parent's exit.
                    // Looking up an exited PID again loses the exit status on .NET Framework.
                    Require(parent.Handle != IntPtr.Zero);
                    Require(String.Equals(parent.MainModule.FileName, Ui, StringComparison.OrdinalIgnoreCase));
                    using (var ready = EventWaitHandle.OpenExisting("Nexalyt.Ready." + args[1]))
                    using (var go = EventWaitHandle.OpenExisting("Nexalyt.Go." + args[1]))
                    {
                        ready.Set();
                        if (!go.WaitOne(15000)) return Skipped;
                        if (!parent.WaitForExit(30000) || parent.ExitCode != 0)
                        {
                            try { CheckPath(file); File.Delete(file); } catch (Exception) { }
                            return Skipped;
                        }
                    }
                }
                return Supervise(ticket, file, args[1]);
            }
            using (var account = WindowsIdentity.GetCurrent())
                Require(args[0] == "apply" && Elevated() && account.User.Value == args[3]);
            using (var lease = new Mutex(false, @"Global\Nexalyt.Update.Apply"))
            {
                if (!lease.WaitOne(0)) return Skipped;
                try { return Install(ticket, file, args[1], current); }
                finally { lease.ReleaseMutex(); }
            }
        }
        catch (Exception) { return Skipped; }
    }

    static int Supervise(UpdateTicket ticket, string file, string id)
    {
        int result = Skipped;
        try
        {
            Require(!ActiveApp());
            using (var probe = new EventWaitHandle(false, EventResetMode.AutoReset, "Nexalyt.Probe." + id))
            using (var healthy = new EventWaitHandle(false, EventResetMode.AutoReset, "Nexalyt.Healthy." + id))
            using (var failed = new EventWaitHandle(false, EventResetMode.AutoReset, "Nexalyt.Failed." + id))
            using (var account = WindowsIdentity.GetCurrent())
            using (var admin = Process.Start(new ProcessStartInfo(Self, "apply " + id + " " + ticket.Encoded + " " + account.User.Value)
                { UseShellExecute = true, Verb = "runas", WorkingDirectory = Here }))
            {
                result = Unsafe;
                while (!admin.WaitForExit(250))
                {
                    if (!probe.WaitOne(0)) continue;
                    try
                    {
                        using (var ui = Process.Start(new ProcessStartInfo(Ui, "--update-health")
                            { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(Ui) }))
                            Require(ui.WaitForExit(30000) && ui.ExitCode == 0);
                        healthy.Set();
                    }
                    catch (Exception) { failed.Set(); }
                }
                result = admin.ExitCode;
            }
        }
        catch (Exception) { /* UAC declined, busy session or cancelled handoff. */ }
        finally
        {
            try { CheckPath(file); File.Delete(file); } catch (Exception) { }
        }
        try
        {
            CheckPath(Cache);
            var receipt = Path.Combine(Cache, "result.txt");
            var temp = Path.Combine(Cache, id + ".result");
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream))
                writer.Write(ticket.VersionText + "|" + result);
            if (File.Exists(receipt)) { CheckPath(receipt); File.Replace(temp, receipt, null); }
            else File.Move(temp, receipt);
        }
        catch (Exception) { }
        if (result != 0 && result != Restored && result != Skipped)
        {
            MessageBox.Show("Không thể xác minh bản cài. Hãy chạy lại bộ cài Nexalyt chính thức. / Please run Nexalyt Setup again.", "Nexalyt");
            return Unsafe;
        }
        if (!ActiveApp())
        {
            using (Process.Start(new ProcessStartInfo(Ui) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(Ui) })) { }
        }
        return result;
    }

    public sealed class Package
    {
        public string Version { get; set; }
        public bool OwnedTrial { get; set; }
        public Entry[] Files { get; set; }
    }
    public sealed class Entry
    {
        public string Path { get; set; }
        public long Bytes { get; set; }
        public string SHA256 { get; set; }
    }
    static void VerifyPackage(string version, string digest)
    {
        Protected(Manifest, false);
        Require(new FileInfo(Manifest).Length < 1048576 && Hash(Manifest) == digest);
        var data = new JavaScriptSerializer().Deserialize<Package>(File.ReadAllText(Manifest));
#if OWNED
        Require(data.OwnedTrial);
#else
        Require(!data.OwnedTrial);
#endif
        Require(data.Version == version && data.Files.Length > 0);
        bool ui = false, host = false;
        var build = FileVersionInfo.GetVersionInfo(Ui);
        Require(build.ProductVersion.Split('+')[0] == version);
        foreach (var item in data.Files)
        {
            var path = Path.GetFullPath(Path.Combine(Root, item.Path));
            Require(path.StartsWith(Root + "\\", StringComparison.OrdinalIgnoreCase));
            CheckPath(path);
            Require(new FileInfo(path).Length == item.Bytes && Hash(path) == item.SHA256);
            if (path == Ui) ui = true;
            if (path == Path.Combine(Root, "updates", build.FileVersion, "Nexalyt.Update.exe")) host = true;
        }
        Require(ui && host);
        var backup = Path.Combine(Root, "updates", build.FileVersion, "restore.exe");
        VerifyBackup(backup, null);
    }
    static int Setup(string path, bool restoring)
    {
        Require(!ActiveApp());
        var args = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /NOCLOSEAPPLICATIONS /NORESTARTAPPLICATIONS /MERGETASKS=\"!sensors\" /DIR=\"" + Root + "\"";
        if (restoring) args += " /NXRECOVER";
        using (var installer = Process.Start(new ProcessStartInfo(path, args)
            { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(path) }))
        {
            installer.WaitForExit();
            return installer.ExitCode;
        }
    }

    static int Install(UpdateTicket ticket, string file, string id, string previous)
    {
        Require(!ActiveApp() && new DriveInfo(Path.GetPathRoot(Root)).AvailableFreeSpace > 2147483648L);
        Protected(Manifest, false);
        var oldDigest = Hash(Manifest);
        var recoveryDigest = Hash(Recovery);
        VerifyPackage(previous, oldDigest);
        var staged = Path.Combine(Here, id + ".exe");
        CheckPath(file);
        bool created = false;
        try
        {
            using (var input = File.OpenRead(file))
            using (var output = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                Require(input.Length == ticket.Length);
                input.CopyTo(output);
                output.Flush(true);
            }
            Protected(staged, false);
            Require(Hash(staged) == ticket.Digest);
            using (var probe = EventWaitHandle.OpenExisting("Nexalyt.Probe." + id))
            using (var healthy = EventWaitHandle.OpenExisting("Nexalyt.Healthy." + id))
            using (var failed = EventWaitHandle.OpenExisting("Nexalyt.Failed." + id))
            {
                try
                {
                    Require(Setup(staged, false) == 0);
                    VerifyPackage(ticket.VersionText, ticket.ManifestDigest);
                    Require(Hash(Path.Combine(Root, "updates", FileVersionInfo.GetVersionInfo(Ui).FileVersion, "restore.exe")) == ticket.Digest);
                    probe.Set();
                    Require(WaitHandle.WaitAny(new WaitHandle[] { healthy, failed }, 45000) == 0);
                }
                catch (Exception)
                {
                    try
                    {
                        if (ActiveApp()) return Unsafe;
                        VerifyBackup(Recovery, recoveryDigest);
                        var marker = Path.Combine(Here, "recover.once");
                        using (var permission = new FileStream(marker, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                        { permission.WriteByte(1); }
                        try { Require(Setup(Recovery, true) == 0); }
                        finally { File.Delete(marker); }
                        VerifyPackage(previous, oldDigest);
                        probe.Set();
                        Require(WaitHandle.WaitAny(new WaitHandle[] { healthy, failed }, 45000) == 0);
                        return Restored;
                    }
                    catch (Exception) { return Unsafe; }
                }
            }
            try { File.Delete(Recovery); File.Delete(Recovery + ".sha256"); } catch (Exception) { }
            return 0;
        }
        finally { try { if (created) File.Delete(staged); } catch (Exception) { } }
    }
}
