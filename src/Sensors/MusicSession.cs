using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

internal sealed class MusicState
{
    public static readonly MusicState Empty = new MusicState("Nothing playing", "Open a music app", "Idle", false, false, false, false);
    public static readonly MusicState Unavailable = new MusicState("Music unavailable", "Windows media controls are unavailable", "Unavailable", false, false, false, false);

    public readonly string Title, Artist, Playback;
    public string Album = "";
    public double Position, Duration;
    public readonly bool HasSession, CanPrevious, CanToggle, CanNext;

    public MusicState(string title, string artist, string playback, bool hasSession, bool previous, bool toggle, bool next)
    {
        Title = title;
        Artist = artist;
        Playback = playback;
        HasSession = hasSession;
        CanPrevious = previous;
        CanToggle = toggle;
        CanNext = next;
    }
}

internal sealed class MusicSession : IDisposable
{
    private readonly object sync = new object();
    private readonly CancellationTokenSource stop = new CancellationTokenSource();
    private readonly List<Task> jobs = new List<Task>();
    private MusicState current = MusicState.Empty;
    private MediaBridge bridge;
    private object manager;
    private bool enabled, disposed;
    private int generation;

    public MusicState Current
    {
        get { lock (sync) return current; }
    }

    public bool Enabled
    {
        set
        {
            lock (sync)
            {
                if (disposed || enabled == value)
                    return;
                enabled = value;
                generation++;
                current = MusicState.Empty;
                if (enabled)
                {
                    int version = generation;
                    jobs.RemoveAll(job => job.IsCompleted);
                    jobs.Add(Task.Run(() => Poll(version)));
                }
            }
        }
    }

    private bool Active(int version)
    {
        lock (sync) return !disposed && enabled && generation == version;
    }

    private async Task Poll(int version)
    {
        try
        {
            while (Active(version))
            {
                MusicState next;
                try
                {
                    MediaBridge api;
                    object activeManager;
                    lock (sync) { api = bridge; activeManager = manager; }
                    if (api == null)
                        api = new MediaBridge();
                    if (activeManager == null)
                        activeManager = await AwaitWithDeadline(api, api.Request, null).ConfigureAwait(false);
                    if (!Active(version))
                        return;
                    lock (sync) { bridge = api; manager = activeManager; }

                    object session = api.CurrentSession.Invoke(activeManager, null);
                    if (session == null)
                        next = MusicState.Empty;
                    else
                    {
                        object info = api.PlaybackInfo.Invoke(session, null);
                        object properties = await AwaitWithDeadline(api, api.MediaProperties, session).ConfigureAwait(false);
                        if (!Active(version))
                            return;
                        next = api.State(info, properties);
                        api.ReadTimeline(session, properties, next);
                    }
                }
                catch (OperationCanceledException)
                {
                    if (stop.IsCancellationRequested || !Active(version))
                        return;
                    next = MusicState.Unavailable;
                }
                catch (Exception)
                {
                    lock (sync)
                        if (generation == version)
                            manager = null;
                    next = MusicState.Unavailable;
                }
                lock (sync)
                    if (!disposed && enabled && generation == version)
                        current = next;
                await Task.Delay(next == MusicState.Unavailable ? 5000 : 1200, stop.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task<object> AwaitWithDeadline(MediaBridge api, MethodInfo method, object target)
    {
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token))
        {
            timeout.CancelAfter(3000);
            return await api.Await(method, target, timeout.Token).ConfigureAwait(false);
        }
    }

    public void Send(string action)
    {
        lock (sync)
        {
            if (disposed || !enabled || manager == null || bridge == null)
                return;
            int version = generation;
            jobs.RemoveAll(job => job.IsCompleted);
            jobs.Add(Task.Run(() => SendAsync(action, version)));
        }
    }

    private async Task SendAsync(string action, int version)
    {
        try
        {
            MediaBridge api;
            object activeManager;
            lock (sync) { api = bridge; activeManager = manager; }
            if (api == null || activeManager == null || !Active(version))
                return;
            object session = api.CurrentSession.Invoke(activeManager, null);
            if (session == null)
                return;
            object info = api.PlaybackInfo.Invoke(session, null);
            string command = api.Command(info, action);
            if (command == null || !Active(version))
                return;
            await AwaitWithDeadline(api, api.SessionType.GetMethod(command), session).ConfigureAwait(false);
        }
        catch (Exception) { }
    }

    public void Dispose()
    {
        Task[] pending;
        lock (sync)
        {
            if (disposed)
                return;
            disposed = true;
            enabled = false;
            generation++;
            current = MusicState.Empty;
            pending = jobs.ToArray();
        }
        stop.Cancel();
        Task.WhenAll(pending).ContinueWith(delegate { stop.Dispose(); }, TaskScheduler.Default);
    }
}

// Resolve WinRT at runtime so the portable build does not need an installed Windows SDK.
internal sealed class MediaBridge
{
    public readonly Type SessionType;
    public readonly MethodInfo Request, CurrentSession, PlaybackInfo, MediaProperties;
    private readonly Type propertiesType, playbackType, controlsType;
    private readonly MethodInfo asTask;

    public MediaBridge()
    {
        Type managerType = Type.GetType("Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager, Windows.Media.Control, ContentType=WindowsRuntime", true);
        SessionType = managerType.GetMethod("GetCurrentSession").ReturnType;
        Request = managerType.GetMethod("RequestAsync");
        CurrentSession = managerType.GetMethod("GetCurrentSession");
        PlaybackInfo = SessionType.GetMethod("GetPlaybackInfo");
        MediaProperties = SessionType.GetMethod("TryGetMediaPropertiesAsync");
        propertiesType = MediaProperties.ReturnType.GetGenericArguments()[0];
        playbackType = PlaybackInfo.ReturnType;
        controlsType = playbackType.GetProperty("Controls").PropertyType;

        Assembly runtime = Assembly.Load("System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089");
        Type extensions = runtime.GetType("System.WindowsRuntimeSystemExtensions", true);
        foreach (MethodInfo method in extensions.GetMethods())
        {
            ParameterInfo[] parameters = method.GetParameters();
            if (method.Name == "AsTask" && method.IsGenericMethodDefinition && parameters.Length == 2 &&
                parameters[1].ParameterType == typeof(CancellationToken) && parameters[0].ParameterType.IsGenericType &&
                parameters[0].ParameterType.GetGenericTypeDefinition().FullName == "Windows.Foundation.IAsyncOperation`1")
            {
                asTask = method;
                break;
            }
        }
        if (asTask == null)
            throw new InvalidOperationException("Windows media bridge is unavailable.");
    }

    public async Task<object> Await(MethodInfo method, object target, CancellationToken cancel)
    {
        object operation = method.Invoke(target, null);
        Type resultType = method.ReturnType.GetGenericArguments()[0];
        var task = (Task)asTask.MakeGenericMethod(resultType).Invoke(null, new object[] { operation, cancel });
        await task.ConfigureAwait(false);
        return task.GetType().GetProperty("Result").GetValue(task, null);
    }

    private object Controls(object info)
    {
        return info == null ? null : playbackType.GetProperty("Controls").GetValue(info, null);
    }

    private bool Supports(object controls, string name)
    {
        return controls != null && (bool)controlsType.GetProperty(name).GetValue(controls, null);
    }

    private string Playback(object info)
    {
        if (info == null)
            return "Ready";
        string status = Convert.ToString(playbackType.GetProperty("PlaybackStatus").GetValue(info, null));
        return status == "Playing" || status == "Paused" || status == "Stopped" ? status : "Ready";
    }

    private static string Clean(string text, string fallback)
    {
        if (string.IsNullOrWhiteSpace(text))
            return fallback;
        text = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (text.Length <= 512)
            return text;
        int length = char.IsHighSurrogate(text[511]) ? 511 : 512;
        return text.Substring(0, length);
    }

    public MusicState State(object info, object properties)
    {
        string title = properties == null ? null : propertiesType.GetProperty("Title").GetValue(properties, null) as string;
        string artist = properties == null ? null : propertiesType.GetProperty("Artist").GetValue(properties, null) as string;
        object controls = Controls(info);
        string status = Playback(info);
        bool toggle = Supports(controls, "IsPlayPauseToggleEnabled") ||
            Supports(controls, status == "Playing" ? "IsPauseEnabled" : "IsPlayEnabled");
        return new MusicState(Clean(title, "Unknown track"), Clean(artist, "Unknown artist"), status, true,
            Supports(controls, "IsPreviousEnabled"), toggle, Supports(controls, "IsNextEnabled"));
    }

    public void ReadTimeline(object session, object properties, MusicState state)
    {
        try
        {
            var album = propertiesType.GetProperty("AlbumTitle");
            if (properties != null && album != null) state.Album = Clean(album.GetValue(properties, null) as string, "");
            var method = SessionType.GetMethod("GetTimelineProperties");
            if (method == null) return;
            var timeline = method.Invoke(session, null);
            if (timeline == null) return;
            var type = method.ReturnType;
            var start = (TimeSpan)type.GetProperty("StartTime").GetValue(timeline, null);
            var end = (TimeSpan)type.GetProperty("EndTime").GetValue(timeline, null);
            var position = (TimeSpan)type.GetProperty("Position").GetValue(timeline, null);
            state.Duration = Math.Max(0, (end - start).TotalSeconds);
            state.Position = Math.Max(0, Math.Min(state.Duration, (position - start).TotalSeconds));
        }
        catch (TargetInvocationException) { } // Live streams can omit the timeline.
        catch (OverflowException) { }
    }

    public string Command(object info, string action)
    {
        object controls = Controls(info);
        if (action == "previous" && Supports(controls, "IsPreviousEnabled"))
            return "TrySkipPreviousAsync";
        if (action == "next" && Supports(controls, "IsNextEnabled"))
            return "TrySkipNextAsync";
        if (action != "toggle")
            return null;
        if (Supports(controls, "IsPlayPauseToggleEnabled"))
            return "TryTogglePlayPauseAsync";
        if (Playback(info) == "Playing" && Supports(controls, "IsPauseEnabled"))
            return "TryPauseAsync";
        if (Playback(info) != "Playing" && Supports(controls, "IsPlayEnabled"))
            return "TryPlayAsync";
        return null;
    }
}
