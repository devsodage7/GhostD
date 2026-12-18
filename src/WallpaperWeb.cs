using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace GhostD
{
    internal static class WallpaperWebFiles
    {
        private const string Version = "1.0.4402.50";
        private static readonly Dictionary<string, Assembly> Loaded = new Dictionary<string, Assembly>(StringComparer.Ordinal);
        internal static readonly string Folder = Path.Combine(Files.Folder, "WallpaperWeb");

        internal static void Register()
        {
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs args)
            {
                string name = new AssemblyName(args.Name).Name;
                if (name != "Microsoft.Web.WebView2.Core" && name != "Microsoft.Web.WebView2.Wpf") return null;
                lock (Loaded)
                {
                    Assembly result;
                    if (!Loaded.TryGetValue(name, out result))
                    {
                        result = Assembly.Load(Resource(name + ".dll"));
                        Loaded.Add(name, result);
                    }
                    return result;
                }
            };
        }

        private static byte[] Resource(string name)
        {
            using (var source = typeof(WallpaperWebFiles).Assembly.GetManifestResourceStream("GhostD.web." + name))
            using (var bytes = new MemoryStream())
            {
                if (source == null) throw new FileNotFoundException("GhostD is missing " + name);
                source.CopyTo(bytes);
                return bytes.ToArray();
            }
        }

        internal static string LoaderFolder()
        {
            var folder = Path.Combine(Folder, Version);
            Directory.CreateDirectory(folder);
            const string name = "WebView2Loader.dll";
            string path = Path.Combine(folder, name);
            var resource = Resource(name);
            if (File.Exists(path) && new FileInfo(path).Length == resource.Length)
            {
                using (var hash = SHA256.Create())
                using (var input = File.OpenRead(path))
                {
                    if (Convert.ToBase64String(hash.ComputeHash(input)) == Convert.ToBase64String(hash.ComputeHash(resource)))
                        return folder;
                }
            }
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temp, resource);
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            return folder;
        }
    }

    internal sealed class WallpaperWeb : IDisposable
    {
        private const string PlayerPath = "/.ghostd-player";
        internal readonly Grid Control = new Grid();
        private static Task<CoreWebView2Environment> environment;
        private readonly WebView2 browser = new WebView2();
        private readonly Image still = new Image { Stretch = Stretch.Fill };
        private readonly WallpaperItem item;
        private readonly Action ready;
        private readonly Action<string> failed;
        private readonly bool local, video, keepVideoVisibleWhenPaused;
        private readonly string host, playerHost, playerUrl;
        private bool loaded, disposed, paused = true, playbackSet;
        private int level, playbackChange;
        private Stretch stretch = Stretch.UniformToFill;
        private byte[] stoppedFrame;
        private byte[] playerPage;
        private Uri target;

        internal WallpaperWeb(WallpaperItem item, Action ready, Action<string> failed, bool keepVideoVisibleWhenPaused)
        {
            this.item = item;
            this.ready = ready;
            this.failed = failed;
            this.keepVideoVisibleWhenPaused = keepVideoVisibleWhenPaused;
            local = item.Kind != WallpaperKind.Link;
            Uri url;
            video = item.Kind == WallpaperKind.Video ||
                (item.Kind == WallpaperKind.Link && WallpaperLibrary.ValidLink(item.Source, out url) && IsVideoLink(url));
            host = "wall-" + item.Id + ".ghostd.invalid";
            playerHost = "player-" + item.Id + ".ghostd.invalid";
            playerUrl = "https://" + playerHost + PlayerPath;
            Control.Children.Add(still);
            Control.Children.Add(browser);
        }

        private static bool IsVideoLink(Uri url)
        {
            string extension = Path.GetExtension(url.AbsolutePath).ToLowerInvariant();
            return extension == ".mp4" || extension == ".webm" || extension == ".m4v" || extension == ".mov";
        }

        private static async Task<CoreWebView2Environment> CreateEnvironment()
        {
            CoreWebView2Environment.SetLoaderDllFolderPath(WallpaperWebFiles.LoaderFolder());
            var options = new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required --disk-cache-size=33554432");
            return await CoreWebView2Environment.CreateAsync(null, Path.Combine(WallpaperWebFiles.Folder, "Browser"), options);
        }

        internal async void Open()
        {
            try
            {
                if (environment == null || environment.IsFaulted || environment.IsCanceled) environment = CreateEnvironment();
                var webEnvironment = await environment;
                if (disposed) return;
                await browser.EnsureCoreWebView2Async(webEnvironment);
                if (disposed) return;
                var core = browser.CoreWebView2;
                core.IsMuted = true;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.AreDefaultScriptDialogsEnabled = false;
                core.Settings.AreHostObjectsAllowed = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.IsZoomControlEnabled = false;
                core.Settings.IsGeneralAutofillEnabled = false;
                core.Settings.IsPasswordAutosaveEnabled = false;
                core.Settings.AreBrowserAcceleratorKeysEnabled = false;
                core.NewWindowRequested += delegate(object sender, CoreWebView2NewWindowRequestedEventArgs args) { args.Handled = true; };
                core.PermissionRequested += delegate(object sender, CoreWebView2PermissionRequestedEventArgs args)
                {
                    args.State = CoreWebView2PermissionState.Deny;
                    args.SavesInProfile = false;
                };
                core.DownloadStarting += delegate(object sender, CoreWebView2DownloadStartingEventArgs args)
                {
                    args.Handled = true;
                    args.Cancel = true;
                };
                core.LaunchingExternalUriScheme += delegate(object sender, CoreWebView2LaunchingExternalUriSchemeEventArgs args) { args.Cancel = true; };
                core.NavigationStarting += delegate(object sender, CoreWebView2NavigationStartingEventArgs args)
                {
                    Uri next;
                    if (!WallpaperLibrary.ValidLink(args.Uri, out next) || !Allowed(next)) args.Cancel = true;
                };
                core.ProcessFailed += delegate { if (!disposed) failed("The web wallpaper renderer stopped."); };
                core.NavigationCompleted += PageLoaded;
                if (video) core.WebMessageReceived += VideoMessage;
                await core.AddScriptToExecuteOnDocumentCreatedAsync(PlaybackScript);
                if (disposed) return;
                if (local)
                {
                    core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All,
                        CoreWebView2WebResourceRequestSourceKinds.All);
                    core.WebResourceRequested += LocalRequest;
                    if (item.Kind == WallpaperKind.Shader)
                    {
                        if (new FileInfo(item.Source).Length > 256 * 1024) throw new IOException("The shader is larger than 256 KB.");
                        string source = Convert.ToBase64String(Encoding.UTF8.GetBytes(File.ReadAllText(item.Source)));
                        using (var stream = typeof(WallpaperWeb).Assembly.GetManifestResourceStream("GhostD.WallpaperShader.html"))
                        using (var reader = new StreamReader(stream))
                            playerPage = Encoding.UTF8.GetBytes(reader.ReadToEnd().Replace("SHADER_PAYLOAD", source));
                        core.Navigate(playerUrl);
                        return;
                    }
                    core.SetVirtualHostNameToFolderMapping(host, Path.GetDirectoryName(item.Source),
                        video ? CoreWebView2HostResourceAccessKind.Allow : CoreWebView2HostResourceAccessKind.Deny);
                    target = new Uri("https://" + host + "/" + Uri.EscapeDataString(Path.GetFileName(item.Source)));
                }
                else
                {
                    Uri address;
                    if (!WallpaperLibrary.ValidLink(item.Source, out address)) throw new IOException("The wallpaper URL is invalid.");
                    target = address;
                }
                if (video)
                {
                    if (!local)
                    {
                        core.AddWebResourceRequestedFilter(playerUrl, CoreWebView2WebResourceContext.All,
                            CoreWebView2WebResourceRequestSourceKinds.All);
                        core.WebResourceRequested += LocalRequest;
                    }
                    playerPage = Encoding.UTF8.GetBytes("<!doctype html><meta charset=utf-8>" +
                        "<style>html,body,video{margin:0;width:100%;height:100%;background:#000}" +
                        "html,body{overflow:hidden}video{display:block}</style>" +
                        "<video muted loop playsinline autoplay style=\"object-fit:cover\" " +
                        "onloadeddata=\"chrome.webview.postMessage('video-ready')\" " +
                        "onerror=\"chrome.webview.postMessage('video-error')\" src=\"" +
                        HttpUtility.HtmlAttributeEncode(target.AbsoluteUri) + "\"></video>");
                    core.Navigate(playerUrl);
                }
                else core.Navigate(target.AbsoluteUri);
            }
            catch (WebView2RuntimeNotFoundException) { if (!disposed) failed("Microsoft Edge WebView2 Runtime is needed for this wallpaper."); }
            catch (Exception error) { if (!disposed) failed(error.GetBaseException().Message); }
        }

        private bool Allowed(Uri request)
        {
            if (request.AbsoluteUri == playerUrl) return playerPage != null;
            return local ? request.Host == host :
                target != null && String.Equals(request.Host, target.Host, StringComparison.OrdinalIgnoreCase);
        }

        private void LocalRequest(object sender, CoreWebView2WebResourceRequestedEventArgs args)
        {
            string address = args.Request.Uri;
            Uri uri;
            if (address.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || address.StartsWith("blob:", StringComparison.OrdinalIgnoreCase)) return;
            if (WallpaperLibrary.ValidLink(address, out uri))
            {
                if (uri.AbsoluteUri == playerUrl && playerPage != null)
                {
                    args.Response = browser.CoreWebView2.Environment.CreateWebResourceResponse(new MemoryStream(playerPage, false),
                        200, "OK", "Content-Type: text/html; charset=utf-8");
                    return;
                }
                if (uri.Host == host && local && (!video || target == uri) && AllowedLocalFile(uri)) return;
            }
            args.Response = browser.CoreWebView2.Environment.CreateWebResourceResponse(null, 403, "Not allowed", "Content-Type: text/plain");
        }

        private bool AllowedLocalFile(Uri uri)
        {
            string folder = Path.GetDirectoryName(item.Source);
            var names = Uri.UnescapeDataString(uri.AbsolutePath).Trim('/').Split('/');
            foreach (var name in names)
            {
                if (name.Length == 0 || name.StartsWith(".", StringComparison.Ordinal) ||
                    name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
                folder = Path.Combine(folder, name);
                if ((File.Exists(folder) || Directory.Exists(folder)) &&
                    (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) return false;
            }
            return true;
        }

        private async void PageLoaded(object sender, CoreWebView2NavigationCompletedEventArgs args)
        {
            if (disposed || loaded) return;
            if (!args.IsSuccess || args.HttpStatusCode >= 400)
            {
                if (args.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                    failed("The web wallpaper did not load: " + (args.HttpStatusCode >= 400 ? args.HttpStatusCode.ToString() : args.WebErrorStatus.ToString()));
                return;
            }
            try
            {
                string error = await browser.CoreWebView2.ExecuteScriptAsync("window.ghostShaderError || null");
                if (disposed || loaded) return;
                if (error != "null")
                {
                    failed("Shader: " + new JavaScriptSerializer().Deserialize<string>(error));
                    return;
                }
                if (!video) MarkReady();
            }
            catch (Exception failure) { if (!disposed) failed(failure.GetBaseException().Message); }
        }

        private void VideoMessage(object sender, CoreWebView2WebMessageReceivedEventArgs args)
        {
            if (disposed || args.Source != playerUrl) return;
            string value = args.WebMessageAsJson;
            if (value == "\"video-ready\"" && !loaded) MarkReady();
            if (value == "\"video-error\"") failed("The browser could not decode this video.");
        }

        private void MarkReady()
        {
            loaded = true;
            Fit(stretch);
            ready();
        }

        // Keep ordinary media elements in sync with the window's playback state.
        private const string PlaybackScript = @"
(() => {
 const stopped = new WeakSet();
 window.ghostPlayback = (pause, volume) => {
   for (const media of document.querySelectorAll('video,audio')) {
     media.volume = volume;
     if (pause && !media.paused) { stopped.add(media); media.pause(); }
     if (!pause && (stopped.has(media) || media.autoplay)) {
       stopped.delete(media); if (volume > 0) media.muted = false;
       media.play().catch(() => {});
     }
   }
   dispatchEvent(new CustomEvent('ghostd:playback', {detail:{paused:pause, volume}}));
 };
})();";

        internal async void Playback(bool pause, int volume)
        {
            bool changed = paused != pause || level != volume;
            paused = pause;
            level = volume;
            if (!loaded || disposed) return;
            if (playbackSet && !changed) return;
            playbackSet = true;
            int edit = ++playbackChange;
            try
            {
                var core = browser.CoreWebView2;
                core.IsMuted = pause || volume == 0;
                if (!pause)
                {
                    if (core.IsSuspended) core.Resume();
                    browser.Visibility = Visibility.Visible;
                }
                if (!core.IsSuspended)
                    await core.ExecuteScriptAsync("window.ghostPlayback && ghostPlayback(" + (pause ? "true" : "false") +
                        "," + (volume / 100d).ToString(CultureInfo.InvariantCulture) + ")");
                // Local videos that replace WPF still need to seek and change fit while paused.
                if (keepVideoVisibleWhenPaused || !pause || disposed || edit != playbackChange || core.IsSuspended) return;
                try
                {
                    using (var frame = new MemoryStream())
                    {
                        await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, frame);
                        if (disposed || edit != playbackChange) return;
                        stoppedFrame = frame.ToArray();
                        frame.Position = 0;
                        var image = new BitmapImage();
                        image.BeginInit();
                        image.CacheOption = BitmapCacheOption.OnLoad;
                        image.StreamSource = frame;
                        image.EndInit();
                        still.Source = image;
                    }
                }
                catch (COMException) { }
                if (disposed || edit != playbackChange) return;
                browser.Visibility = Visibility.Hidden;
                await Task.Yield();
                if (!disposed && edit == playbackChange)
                {
                    await core.TrySuspendAsync();
                    if (!disposed && !paused && core.IsSuspended) core.Resume();
                }
            }
            catch (Exception error) { if (!disposed && edit == playbackChange) failed(error.GetBaseException().Message); }
        }

        internal void Fit(Stretch value)
        {
            stretch = value;
            if (!video || !loaded) return;
            var sizing = value == Stretch.Uniform ? "contain" : value == Stretch.Fill ? "fill" : "cover";
            Script("document.querySelector('video').style.objectFit='" + sizing + "'");
        }

        internal void Seek(int percent)
        {
            Script("(()=>{const v=document.querySelector('video');if(v&&Number.isFinite(v.duration))v.currentTime=v.duration*" +
                (percent / 100d).ToString(CultureInfo.InvariantCulture) + ";})()");
        }

        internal void Readings(Readout data, float audio)
        {
            if (!local || !item.ShareReadings || paused) return;
            var json = new JavaScriptSerializer().Serialize(new
            {
                time = data.Time, cpu = data.Cpu, gpu = data.Gpu, ram = data.Ram, sound = audio
            });
            Script("dispatchEvent(new CustomEvent('ghostd:readings',{detail:" + json + "}))");
        }

        internal void Pointer(double x, double y, bool down)
        {
            if (!local || !item.Interactive || paused) return;
            string json = new JavaScriptSerializer().Serialize(new { x, y, down });
            Script("dispatchEvent(new CustomEvent('ghostd:pointer',{detail:" + json + "}))");
        }

        private async void Script(string script)
        {
            if (!loaded || disposed) return;
            try
            {
                var core = browser.CoreWebView2;
                if (!core.IsSuspended) await core.ExecuteScriptAsync(script);
            }
            catch (COMException) { }
            catch (InvalidOperationException) { }
        }

        internal async Task Capture(Stream output)
        {
            if (paused && stoppedFrame != null) output.Write(stoppedFrame, 0, stoppedFrame.Length);
            else await browser.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, output);
        }

        public void Dispose()
        {
            disposed = true;
            browser.Dispose();
            still.Source = null;
            stoppedFrame = null;
        }
    }
}
