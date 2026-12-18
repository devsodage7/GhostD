using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GhostD
{
    internal static class WorkspaceTests
    {
        private static void Check(bool condition, string requirement)
        {
            if (!condition) throw new InvalidOperationException(requirement);
            Console.WriteLine("PASS: " + requirement);
        }

        private sealed class FakeProcess : IWorkspaceProcess
        {
            internal readonly List<string> Probes = new List<string>();
            internal string Launched;
            internal WorkspaceProbeResult Names = Result("Default Linux\r\nDev Linux\r\n");
            internal WorkspaceProbeResult Details = Result(
                "  NAME               STATE          VERSION\r\n* Default Linux      Running        2\r\n  Dev Linux          Stopped        1\r\n");
            internal WorkspaceProbeResult Running = Result("");
            internal int Delay;
            internal int MaxActive;
            private int active;

            public async Task<WorkspaceProbeResult> ProbeAsync(string arguments, CancellationToken token)
            {
                int count = Interlocked.Increment(ref active);
                if (count > MaxActive) MaxActive = count;
                lock (Probes) Probes.Add(arguments);
                try
                {
                    if (Delay > 0) await Task.Delay(Delay, token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    if (arguments == "--list --quiet") return Names;
                    if (arguments == "--list --verbose") return Details;
                    if (arguments == "--list --running --quiet") return Running;
                    throw new InvalidOperationException("Unexpected probe argument.");
                }
                finally { Interlocked.Decrement(ref active); }
            }

            public void Launch(string arguments) { Launched = arguments; }
        }

        private static WorkspaceProbeResult Result(string output)
        { return new WorkspaceProbeResult(WorkspaceStatus.Ready, output); }

        private static WorkspaceSnapshot Refresh(WorkspaceService workspaces)
        { return workspaces.RefreshAsync(CancellationToken.None).GetAwaiter().GetResult(); }

        private static WorkspaceStatus LaunchStatus(WorkspaceService service, string name)
        {
            try { service.OpenTerminalAsync(name, CancellationToken.None).GetAwaiter().GetResult(); }
            catch (WorkspaceLaunchException e) { return e.Status; }
            return WorkspaceStatus.Ready;
        }

        private static void DiscoveryAndLaunch()
        {
            var fake = new FakeProcess();
            var service = new WorkspaceService(fake);
            var snapshot = Refresh(service);
            Check(snapshot.Status == WorkspaceStatus.Ready && snapshot.Distributions.Count == 2 &&
                snapshot.RefreshedUtc.Kind == DateTimeKind.Utc, "installed WSL list and refresh timestamp");
            Check(snapshot.Distributions[0].Name == "Default Linux" &&
                snapshot.Distributions[0].State == "Running" && snapshot.Distributions[0].Version == 2 &&
                snapshot.Distributions[0].IsDefault == true && snapshot.Distributions[1].State == "Stopped" &&
                snapshot.Distributions[1].Version == 1 && snapshot.Distributions[1].IsDefault == false,
                "running, stopped, generations and default marker");
            Check(fake.Launched == null && fake.Probes.Count == 2, "discovery never launches a guest");

            Check(LaunchStatus(service, "--shutdown") == WorkspaceStatus.Unsupported &&
                LaunchStatus(service, "bad\nname") == WorkspaceStatus.Unsupported &&
                LaunchStatus(service, "Invisible\u202E") == WorkspaceStatus.Unsupported &&
                fake.Probes.Count == 2 && fake.Launched == null, "reject malformed arguments before probing");
            Check(LaunchStatus(service, "default linux") == WorkspaceStatus.Missing &&
                fake.Launched == null, "require case-exact match to installed output");
            Check(LaunchStatus(service, "Dev Linux") == WorkspaceStatus.Ready &&
                fake.Launched == "--distribution \"Dev Linux\"" && fake.Probes[fake.Probes.Count - 1] == "--list --quiet",
                "fresh-list match followed by exactly --distribution and one name");
            fake.Names = Result("Default Linux\r\n");
            fake.Launched = null;
            Check(LaunchStatus(service, "Dev Linux") == WorkspaceStatus.Missing && fake.Launched == null,
                "removed pinned distro cannot launch stale entry");
            string quote = "\"";
            string slash = "\\";
            Check(WorkspaceService.Quote("a" + slash + quote + "z" + slash) ==
                quote + "a" + slash + slash + slash + quote + "z" + slash + slash + quote,
                "Windows argv escaping for embedded quotes and trailing backslashes");
        }

        private static void LocalizedAndBoundedNames()
        {
            string longName = new string('L', 240) + " नाम";
            string unicode = "Ubuntu 日本語 \U0001F680";
            var fake = new FakeProcess
            {
                Names = Result(unicode + "\r\n" + longName + "\r\n"),
                Details = Result("  NOMBRE ESTADO VERSIÓN\r\n* " + unicode + "      En ejecución         2\r\n  " +
                                 longName + "         Detenido         1\r\n"),
                Running = Result(unicode + "\r\n")
            };
            var snapshot = Refresh(new WorkspaceService(fake));
            Check(snapshot.Status == WorkspaceStatus.Partial && snapshot.Distributions[0].Name == unicode &&
                snapshot.Distributions[0].Version == 2 && snapshot.Distributions[0].IsDefault == true &&
                snapshot.Distributions[0].State == "Running" && snapshot.Distributions[1].Name == longName &&
                snapshot.Distributions[1].Version == 1 && snapshot.Distributions[1].State == "Unknown" &&
                fake.Probes[2] == "--list --running --quiet", "Unicode, long names and localized output without claiming Stopped");
            string raw = unicode + "\r\n";
            Check(WindowsWorkspaceProcess.Decode(Encoding.Unicode.GetBytes(raw)) == raw &&
                WindowsWorkspaceProcess.Decode(Encoding.UTF8.GetBytes(raw)) == raw &&
                WindowsWorkspaceProcess.Decode(new byte[] { 0xff, 0xfe, 0x41, 0 }) == "A" &&
                WindowsWorkspaceProcess.Decode(new byte[] { 0xef, 0xbb, 0xbf, 0x41 }) == "A",
                "UTF-16LE and UTF-8 redirected output with and without BOM");
            fake.Names = Result("Default Linux\nDefault Linux\n");
            Check(Refresh(new WorkspaceService(fake)).Status == WorkspaceStatus.Unsupported, "reject ambiguous list output");
            fake.Names = Result(new string('X', 257) + "\n");
            Check(Refresh(new WorkspaceService(fake)).Status == WorkspaceStatus.Unsupported, "bound malformed names");
            fake.Names = Result("Dev Linux\n");
            fake.Details = new WorkspaceProbeResult(WorkspaceStatus.Unsupported, null);
            int before = fake.Probes.Count;
            Check(Refresh(new WorkspaceService(fake)).Status == WorkspaceStatus.Partial &&
                fake.Probes.Count == before + 2, "older unavailable detail probe does not trigger further fallback");
        }

        private static void ErrorsAndCancellation()
        {
            foreach (var status in new[] { WorkspaceStatus.Unavailable, WorkspaceStatus.AccessDenied,
                WorkspaceStatus.TimedOut, WorkspaceStatus.Unsupported, WorkspaceStatus.Error })
            {
                var fake = new FakeProcess { Names = new WorkspaceProbeResult(status, null) };
                var service = new WorkspaceService(fake);
                Check(Refresh(service).Status == status && fake.Probes.Count == 1 &&
                    LaunchStatus(service, "Saved") == status && fake.Launched == null,
                    "propagate read-only probe state " + status);
            }
            var empty = new WorkspaceService(new FakeProcess { Names = Result("") });
            Check(Refresh(empty).Status == WorkspaceStatus.Empty &&
                LaunchStatus(empty, "Saved") == WorkspaceStatus.Missing, "empty installed list is not missing WSL");

            var delayed = new FakeProcess { Delay = 30 };
            var job = new WorkspaceService(delayed);
            using (var token = new CancellationTokenSource())
            {
                var slow = job.RefreshAsync(token.Token);
                var following = job.RefreshAsync(CancellationToken.None);
                token.Cancel();
                bool canceled = false;
                try { slow.GetAwaiter().GetResult(); }
                catch (OperationCanceledException) { canceled = true; }
                Check(canceled && following.GetAwaiter().GetResult().Status == WorkspaceStatus.Ready &&
                    delayed.MaxActive == 1 && delayed.Launched == null, "obsolete refresh cancels, queued refresh stays serialized");
            }
            var simultaneous = new FakeProcess { Delay = 10 };
            var serialize = new WorkspaceService(simultaneous);
            Task.WaitAll(serialize.RefreshAsync(CancellationToken.None), serialize.RefreshAsync(CancellationToken.None));
            Check(simultaneous.MaxActive == 1 && simultaneous.Probes.Count == 4,
                "double refresh never runs concurrent WSL probes");
        }

        private static void PinPersistence()
        {
            var folder = Path.Combine(Path.GetTempPath(), "ghostd-workspace-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string legacy = Path.Combine(folder, "desk.xml");
                string file = Path.Combine(folder, "workspaces.xml");
                File.WriteAllText(legacy, "<existing>untouched</existing>");
                var pins = new WorkspacePins(file);
                Check(pins.Load().Count == 0, "no favourites file means no favourites");
                pins.Save(new[] { "Ubuntu 日本語", "Dev Linux", "Dev Linux", "--shutdown" });
                var restarted = new WorkspacePins(file);
                var loaded = restarted.Load();
                Check(loaded.Count == 2 && loaded[0] == "Ubuntu 日本語" && loaded[1] == "Dev Linux",
                    "favourites survive a second instance in saved order");
                restarted.Save(new[] { "Dev Linux" });
                Check(new WorkspacePins(file).Load().Count == 1 &&
                    File.ReadAllText(legacy) == "<existing>untouched</existing>",
                    "unpin survives restart without changing existing settings");
                File.WriteAllText(file, "<malformed>");
                Check(new WorkspacePins(file).Load().Count == 0, "corrupt preferences fail closed");
                File.WriteAllText(file,
                    "<!DOCTYPE workspaces [<!ENTITY x SYSTEM \"file:///blocked\">]><workspaces version=\"1\"/>");
                Check(new WorkspacePins(file).Load().Count == 0, "DTD and external entities rejected");
            }
            finally { Directory.Delete(folder, true); }
        }

        private static int Main()
        {
            try
            {
                DiscoveryAndLaunch();
                LocalizedAndBoundedNames();
                ErrorsAndCancellation();
                PinPersistence();
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("FAIL: " + error);
                return 1;
            }
        }
    }
}
