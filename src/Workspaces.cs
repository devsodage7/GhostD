using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;

namespace GhostD
{
    internal enum WorkspaceStatus
    {
        Ready, Partial, Unavailable, Empty, Missing, AccessDenied, TimedOut, Unsupported, Error
    }

    internal sealed class WorkspaceDistribution
    {
        internal string Name { get; private set; }
        internal string State { get; set; }
        internal int? Version { get; set; }
        internal bool? IsDefault { get; set; }

        internal WorkspaceDistribution(string name) { Name = name; State = "Unknown"; }
    }

    internal sealed class WorkspaceSnapshot
    {
        internal WorkspaceStatus Status { get; private set; }
        internal IList<WorkspaceDistribution> Distributions { get; private set; }
        internal DateTime RefreshedUtc { get; private set; }

        internal WorkspaceSnapshot(WorkspaceStatus status, List<WorkspaceDistribution> rows)
        {
            Status = status;
            Distributions = rows.AsReadOnly();
            RefreshedUtc = DateTime.UtcNow;
        }
    }

    internal sealed class WorkspaceLaunchException : Exception
    {
        internal WorkspaceStatus Status { get; private set; }

        internal WorkspaceLaunchException(WorkspaceStatus status)
            : base("The WSL terminal could not be started.") { Status = status; }
    }

    internal sealed class WorkspaceProbeResult
    {
        internal readonly WorkspaceStatus Status;
        internal readonly string Output;

        internal WorkspaceProbeResult(WorkspaceStatus status, string output)
        { Status = status; Output = output; }
    }

    internal interface IWorkspaceProcess
    {
        Task<WorkspaceProbeResult> ProbeAsync(string arguments, CancellationToken token);
        void Launch(string arguments);
    }

    internal sealed class WorkspaceService
    {
        private const string ListNames = "--list --quiet";
        private const string ListDetails = "--list --verbose";
        private const string ListRunning = "--list --running --quiet";
        private readonly IWorkspaceProcess process;
        private readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);
        private static readonly Regex EndColumns = new Regex(
            @"^\s+(?<state>\S.*?)\s+(?<version>[12])\s*$", RegexOptions.CultureInvariant,
            TimeSpan.FromMilliseconds(100));

        internal WorkspaceService() : this(new WindowsWorkspaceProcess()) { }

        internal WorkspaceService(IWorkspaceProcess process) { this.process = process; }

        internal async Task<WorkspaceSnapshot> RefreshAsync(CancellationToken token)
        {
            await gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                var result = await process.ProbeAsync(ListNames, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                var rows = new List<WorkspaceDistribution>();
                if (result.Status != WorkspaceStatus.Ready) return new WorkspaceSnapshot(result.Status, rows);
                if (!TryNames(result.Output, rows))
                    return new WorkspaceSnapshot(WorkspaceStatus.Unsupported, new List<WorkspaceDistribution>());
                if (rows.Count == 0) return new WorkspaceSnapshot(WorkspaceStatus.Empty, rows);
                result = await process.ProbeAsync(ListDetails, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (result.Status != WorkspaceStatus.Ready)
                    return new WorkspaceSnapshot(WorkspaceStatus.Partial, rows);
                bool matched = ApplyDetails(result.Output, rows);
                if (rows.Exists(row => row.Version.HasValue && row.State == "Unknown"))
                {
                    // A recognized name in the separate list is reliable evidence of Running;
                    // absence does not prove Stopped on an older/localized or changing system.
                    result = await process.ProbeAsync(ListRunning, token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    var running = new List<WorkspaceDistribution>();
                    if (result.Status == WorkspaceStatus.Ready && TryNames(result.Output, running))
                    {
                        foreach (var row in rows)
                            if (row.State == "Unknown" && running.Exists(item => item.Name == row.Name))
                                row.State = "Running";
                    }
                }
                bool complete = matched && !rows.Exists(row => row.State == "Unknown");
                return new WorkspaceSnapshot(complete ? WorkspaceStatus.Ready : WorkspaceStatus.Partial, rows);
            }
            finally { gate.Release(); }
        }

        internal async Task OpenTerminalAsync(string name, CancellationToken token)
        {
            if (!ValidName(name)) throw new WorkspaceLaunchException(WorkspaceStatus.Unsupported);
            await gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                var fresh = await process.ProbeAsync(ListNames, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (fresh.Status == WorkspaceStatus.Empty) throw new WorkspaceLaunchException(WorkspaceStatus.Missing);
                if (fresh.Status != WorkspaceStatus.Ready) throw new WorkspaceLaunchException(fresh.Status);
                var rows = new List<WorkspaceDistribution>();
                if (!TryNames(fresh.Output, rows)) throw new WorkspaceLaunchException(WorkspaceStatus.Unsupported);
                if (!rows.Exists(row => String.Equals(row.Name, name, StringComparison.Ordinal)))
                    throw new WorkspaceLaunchException(WorkspaceStatus.Missing);
                token.ThrowIfCancellationRequested();
                process.Launch("--distribution " + Quote(name));
            }
            finally { gate.Release(); }
        }

        internal static bool ValidName(string value)
        {
            if (String.IsNullOrWhiteSpace(value) || value.Length > 256 || value != value.Trim() ||
                value[0] == '-' || value[0] == '*' || value.IndexOf('\uFFFD') >= 0) return false;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (char.IsControl(c) || c == '\u2028' || c == '\u2029') return false;
                if (char.IsHighSurrogate(c))
                {
                    if (i + 1 == value.Length || !char.IsLowSurrogate(value[i + 1])) return false;
                    i++;
                }
                else if (char.IsLowSurrogate(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format)
                    return false;
            }
            return true;
        }

        // Quote exactly one argv entry using the Windows CRT backslash/quote convention.
        internal static string Quote(string value)
        {
            var result = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in value)
            {
                if (c == '\\') { slashes++; continue; }
                result.Append('\\', c == '"' ? slashes * 2 + 1 : slashes);
                result.Append(c);
                slashes = 0;
            }
            return result.Append('\\', slashes * 2).Append('"').ToString();
        }

        private static bool TryNames(string output, List<WorkspaceDistribution> rows)
        {
            if (output == null) return false;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var reader = new StringReader(output))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length == 0) continue;
                    if (!ValidName(line) || !seen.Add(line) || rows.Count >= 512) return false;
                    rows.Add(new WorkspaceDistribution(line));
                }
            }
            return true;
        }

        private static bool ApplyDetails(string output, List<WorkspaceDistribution> rows)
        {
            if (output == null) return false;
            // Match the previously observed names, longest first so prefixes cannot claim a row.
            var sorted = new List<WorkspaceDistribution>(rows);
            sorted.Sort((a, b) => b.Name.Length.CompareTo(a.Name.Length));
            var matched = new HashSet<WorkspaceDistribution>();
            int defaults = 0;
            using (var reader = new StringReader(output))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length < 4 || line.Length > 1024 || (line[0] != '*' && !char.IsWhiteSpace(line[0]))) continue;
                    bool marked = line[0] == '*';
                    string details = line.Substring(1).TrimStart();
                    foreach (var row in sorted)
                    {
                        if (!details.StartsWith(row.Name, StringComparison.Ordinal)) continue;
                        var columns = EndColumns.Match(details.Substring(row.Name.Length));
                        if (!columns.Success) continue;
                        if (!matched.Add(row)) return false;
                        row.Version = columns.Groups["version"].Value[0] - '0';
                        row.IsDefault = marked;
                        if (marked) defaults++;
                        string state = columns.Groups["state"].Value.Trim();
                        if (String.Equals(state, "Running", StringComparison.OrdinalIgnoreCase)) row.State = "Running";
                        else if (String.Equals(state, "Stopped", StringComparison.OrdinalIgnoreCase)) row.State = "Stopped";
                        break;
                    }
                }
            }
            if (defaults > 1)
            {
                foreach (var row in rows) row.IsDefault = null;
                return false;
            }
            return matched.Count == rows.Count;
        }
    }

    internal sealed class WindowsWorkspaceProcess : IWorkspaceProcess
    {
        private const int MaxBytes = 128 * 1024;
        private const int TimeoutMilliseconds = 4000;

        private static string SystemWsl()
        {
            return Path.Combine(Environment.SystemDirectory, "wsl.exe");
        }

        public Task<WorkspaceProbeResult> ProbeAsync(string arguments, CancellationToken token)
        {
            return Task.Run(async delegate
            {
                token.ThrowIfCancellationRequested();
                using (var probe = new Process())
                {
                    probe.StartInfo = new ProcessStartInfo(SystemWsl(), arguments)
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardInput = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        WorkingDirectory = Environment.SystemDirectory
                    };
                    bool started = false;
                    Task<byte[]> stdout = null, stderr = null;
                    try
                    {
                        if (!probe.Start()) return Failed(WorkspaceStatus.Error);
                        started = true;
                        // No console and no input: a Windows inbox stub cannot solicit an install response.
                        probe.StandardInput.Close();
                        stdout = ReadBoundedAsync(probe.StandardOutput.BaseStream);
                        stderr = ReadBoundedAsync(probe.StandardError.BaseStream);
                        var elapsed = Stopwatch.StartNew();
                        while (!probe.HasExited || !stdout.IsCompleted || !stderr.IsCompleted)
                        {
                            token.ThrowIfCancellationRequested();
                            if (stdout.IsFaulted || stderr.IsFaulted) return Failed(WorkspaceStatus.Unsupported);
                            if (elapsed.ElapsedMilliseconds >= TimeoutMilliseconds) return Failed(WorkspaceStatus.TimedOut);
                            await Task.Delay(30, token).ConfigureAwait(false);
                        }
                        token.ThrowIfCancellationRequested();
                        var output = Decode(await stdout.ConfigureAwait(false));
                        var error = Decode(await stderr.ConfigureAwait(false));
                        if (probe.ExitCode == 0)
                        {
                            if (!String.IsNullOrWhiteSpace(error)) return Failed(WorkspaceStatus.Unsupported);
                            return new WorkspaceProbeResult(WorkspaceStatus.Ready, output);
                        }
                        string diagnostic = output + "\n" + error;
                        uint exitCode = unchecked((uint)probe.ExitCode);
                        if (exitCode == 0x80070005 || probe.ExitCode == 5 ||
                            Has(diagnostic, "E_ACCESSDENIED") || Has(diagnostic, "0x80070005") ||
                            Has(diagnostic, "access is denied"))
                            return Failed(WorkspaceStatus.AccessDenied);
                        if (exitCode == 0x8007019e || Has(diagnostic, "0x8007019e") ||
                            Has(diagnostic, "WSL_E_WSL_OPTIONAL_COMPONENT_REQUIRED") ||
                            Has(diagnostic, "press any key to install windows subsystem for linux") ||
                            Has(diagnostic, "windows subsystem for linux must be updated"))
                            return Failed(WorkspaceStatus.Unavailable);
                        if (Has(diagnostic, "WSL_E_DEFAULT_DISTRO_NOT_FOUND") ||
                            Has(diagnostic, "no installed distributions"))
                            return Failed(WorkspaceStatus.Empty);
                        return Failed(WorkspaceStatus.Unsupported);
                    }
                    catch (Win32Exception e) { return Failed(NativeFailure(e)); }
                    catch (UnauthorizedAccessException) { return Failed(WorkspaceStatus.AccessDenied); }
                    catch (DecoderFallbackException) { return Failed(WorkspaceStatus.Unsupported); }
                    catch (InvalidDataException) { return Failed(WorkspaceStatus.Unsupported); }
                    catch (IOException) { return Failed(WorkspaceStatus.Error); }
                    finally
                    {
                        if (started)
                        {
                            try { if (!probe.HasExited) probe.Kill(); }
                            catch (InvalidOperationException) { }
                            catch (Win32Exception) { }
                        }
                        ObserveFailure(stdout);
                        ObserveFailure(stderr);
                    }
                }
            }, token);
        }

        public void Launch(string arguments)
        {
            try
            {
                using (var terminal = Process.Start(new ProcessStartInfo(SystemWsl(), arguments)
                {
                    UseShellExecute = false,
                    CreateNoWindow = false,
                    WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
                }))
                {
                    if (terminal == null) throw new WorkspaceLaunchException(WorkspaceStatus.Error);
                    // Dispose only the process handle. The terminal is owned by the user.
                }
            }
            catch (Win32Exception e) { throw new WorkspaceLaunchException(NativeFailure(e)); }
            catch (UnauthorizedAccessException) { throw new WorkspaceLaunchException(WorkspaceStatus.AccessDenied); }
            catch (InvalidOperationException) { throw new WorkspaceLaunchException(WorkspaceStatus.Error); }
        }

        private static bool Has(string text, string marker)
        { return text.IndexOf(marker, StringComparison.OrdinalIgnoreCase) >= 0; }

        private static WorkspaceProbeResult Failed(WorkspaceStatus status)
        { return new WorkspaceProbeResult(status, null); }

        private static WorkspaceStatus NativeFailure(Win32Exception error)
        {
            if (error.NativeErrorCode == 2 || error.NativeErrorCode == 3) return WorkspaceStatus.Unavailable;
            if (error.NativeErrorCode == 5 || error.NativeErrorCode == 740) return WorkspaceStatus.AccessDenied;
            return WorkspaceStatus.Error;
        }

        private static void ObserveFailure(Task task)
        {
            if (task == null) return;
            task.ContinueWith(t => GC.KeepAlive(t.Exception), CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }

        private static async Task<byte[]> ReadBoundedAsync(Stream stream)
        {
            using (var data = new MemoryStream())
            {
                var buffer = new byte[4096];
                int count;
                while ((count = await stream.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) != 0)
                {
                    if (data.Length + count > MaxBytes) throw new InvalidDataException();
                    data.Write(buffer, 0, count);
                }
                return data.ToArray();
            }
        }

        internal static string Decode(byte[] bytes)
        {
            int n = bytes.Length;
            if (n >= 2 && bytes[0] == 0xff && bytes[1] == 0xfe)
                return new UnicodeEncoding(false, false, true).GetString(bytes, 2, n - 2);
            if (n >= 2 && bytes[0] == 0xfe && bytes[1] == 0xff)
                return new UnicodeEncoding(true, false, true).GetString(bytes, 2, n - 2);
            if (n >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf)
                return new UTF8Encoding(false, true).GetString(bytes, 3, n - 3);
            // Legacy redirected WSL can emit UTF-16LE without a BOM. Use null parity and UTF-16 newlines.
            if ((n & 1) == 0)
            {
                int odd = 0, even = 0;
                for (int i = 0; i < n; i += 2)
                {
                    if (bytes[i] == 0) even++;
                    if (bytes[i + 1] == 0) odd++;
                }
                if (odd > even && (odd > 1 || (n >= 2 && bytes[n - 2] == 10 && bytes[n - 1] == 0)))
                    return new UnicodeEncoding(false, false, true).GetString(bytes);
            }
            return new UTF8Encoding(false, true).GetString(bytes);
        }
    }

    internal sealed class WorkspacePins
    {
        private const int MaxPins = 32;
        private const int MaxXmlCharacters = 65536;
        private readonly string path;

        internal WorkspacePins(string settingsFile) { path = Path.GetFullPath(settingsFile); }

        internal IList<string> Load()
        {
            var items = new List<string>();
            try
            {
                var xml = new XmlDocument { XmlResolver = null };
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (stream.Length > MaxXmlCharacters * 4L) return items;
                    using (var reader = XmlReader.Create(stream, new XmlReaderSettings
                    {
                        DtdProcessing = DtdProcessing.Prohibit,
                        XmlResolver = null,
                        MaxCharactersInDocument = MaxXmlCharacters
                    })) xml.Load(reader);
                }
                var root = xml.DocumentElement;
                if (root == null || root.Name != "workspaces" || root.GetAttribute("version") != "1") return items;
                foreach (XmlNode node in root.ChildNodes)
                {
                    var element = node as XmlElement;
                    if (element == null || element.Name != "pin") continue;
                    string name = element.GetAttribute("name");
                    if (WorkspaceService.ValidName(name) && !items.Contains(name)) items.Add(name);
                    if (items.Count == MaxPins) break;
                }
            }
            catch (XmlException) { }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return items;
        }

        internal void Save(IEnumerable<string> pins)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            var seen = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = XmlWriter.Create(stream, new XmlWriterSettings
                { Indent = true, Encoding = new UTF8Encoding(false) }))
                {
                    writer.WriteStartElement("workspaces");
                    writer.WriteAttributeString("version", "1");
                    foreach (string name in pins)
                    {
                        if (seen.Count >= MaxPins) break;
                        if (!WorkspaceService.ValidName(name) || !seen.Add(name)) continue;
                        writer.WriteStartElement("pin");
                        writer.WriteAttributeString("name", name);
                        writer.WriteEndElement();
                    }
                    writer.WriteEndElement();
                }
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally
            {
                try { File.Delete(temp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
