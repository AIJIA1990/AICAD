#region usings
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
#if NET8_0_OR_GREATER
using System.Text.Json;
using System.Text.Json.Nodes;
#else
using System.Web.Script.Serialization;
#endif

using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.Windows;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;
using Exception = System.Exception;
using Font = System.Drawing.Font;
using FlowDirection = System.Windows.Forms.FlowDirection;
#endregion

namespace AICAD
{
    // =====================================================================
    //  AutoCAD 插件入口
    // =====================================================================
    public class AicadPlugin : IExtensionApplication
    {
        internal static PaletteSet Palette;
        internal static ChatPane Pane;

        // 同一个 AutoCAD 进程里可能加载了多个 AICAD 程序集（例如调试版和正式版）。
        // 用进程级命名互斥量保证只有一个程序集能创建面板，避免重复弹出多个 AI 对话框。
        private static System.Threading.Mutex _paletteOwner;
        private static bool _autoShown;

        public void Initialize()
        {
            try
            {
                AcadApp.DocumentManager.DocumentActivated += DocActivated;
                AcadApp.DocumentManager.DocumentCreated += DocCreated;
                // ????????????? AI ??????? AICAD ???????????
                AcadApp.Idle += OnIdleShowOnce;
                try
                {
                    foreach (Document d in AcadApp.DocumentManager) AttachUnknownCommand(d);
                }
                catch { }
                try { EnsureMenu(); } catch (Exception ex) { Log("EnsureMenu: " + ex); }
                Log("AICAD plugin initialized");
            }
            catch (Exception ex) { Log("Initialize: " + ex); }
        }

        private static void EnsureMenu()
        {
            try
            {
                object app = typeof(AcadApp).GetProperty("AcadApplication").GetValue(null, null);
                if (app == null) return;
                object menubar = app.GetType().GetProperty("MenuBar").GetValue(app, null);
                if (menubar == null) return;
                Type tMenubar = menubar.GetType();
                int count = (int)tMenubar.GetProperty("Count").GetValue(menubar, null);
                for (int i = count; i >= 0; i--)
                {
                    try
                    {
                        object item = tMenubar.InvokeMember("Item", System.Reflection.BindingFlags.GetProperty, null, menubar, new object[] { i });
                        if (item == null) continue;
                        string name = item.GetType().GetProperty("Name").GetValue(item, null) as string;
                        if (string.Equals(name, "AICAD", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(name, "&AICAD", StringComparison.OrdinalIgnoreCase))
                        {
                            item.GetType().InvokeMember("RemoveFromMenuBar", System.Reflection.BindingFlags.InvokeMethod, null, item, null);
                        }
                    }
                    catch { }
                }
                object menuGroups = app.GetType().GetProperty("MenuGroups").GetValue(app, null);
                object mg = menuGroups.GetType().InvokeMember("Item", System.Reflection.BindingFlags.GetProperty, null, menuGroups, new object[] { 0 });
                object menus = mg.GetType().GetProperty("Menus").GetValue(mg, null);
                object popup = null;
                try
                {
                    int mcount = (int)menus.GetType().GetProperty("Count").GetValue(menus, null);
                    for (int i = 0; i < mcount; i++)
                    {
                        object mi = menus.GetType().InvokeMember("Item", System.Reflection.BindingFlags.GetProperty, null, menus, new object[] { i });
                        string n = mi.GetType().GetProperty("Name").GetValue(mi, null) as string;
                        if (string.Equals(n, "AICAD", StringComparison.OrdinalIgnoreCase)) { popup = mi; break; }
                    }
                }
                catch { }
                if (popup == null)
                {
                    popup = menus.GetType().InvokeMember("Add", System.Reflection.BindingFlags.InvokeMethod, null, menus, new object[] { "AICAD" });
                    popup.GetType().InvokeMember("AddMenuItem", System.Reflection.BindingFlags.InvokeMethod, null, popup, new object[] { 0, "\u6253\u5f00 AICAD", "_AICAD " });
                    popup.GetType().InvokeMember("AddMenuItem", System.Reflection.BindingFlags.InvokeMethod, null, popup, new object[] { 1, "AI \u8f93\u5165", "_AI " });
                    popup.GetType().InvokeMember("AddMenuItem", System.Reflection.BindingFlags.InvokeMethod, null, popup, new object[] { 2, "\u56fe\u7eb8\u5217\u8868", "_AICADDOCS " });
                }
                int before = (int)tMenubar.GetProperty("Count").GetValue(menubar, null);
                popup.GetType().InvokeMember("InsertInMenuBar", System.Reflection.BindingFlags.InvokeMethod, null, popup, new object[] { before });
            }
            catch (Exception ex) { Log("EnsureMenu inner: " + ex); }
        }


        private static void DocCreated(object sender, DocumentCollectionEventArgs e)
        {
            try { AttachUnknownCommand(e.Document); } catch { }
        }

        private static void AttachUnknownCommand(Document doc)
        {
            if (doc == null) return;
            try { doc.UnknownCommand -= OnUnknownCommand; } catch { }
            try { doc.UnknownCommand += OnUnknownCommand; } catch { }
        }

        private static string _lastAiCmd;
        private static DateTime _lastAiCmdAt;

        private static void OnUnknownCommand(object sender, UnknownCommandEventArgs e)
        {
            try
            {
                string cmd = "";
                try { var p = e.GetType().GetProperty("Command"); if (p != null) cmd = (p.GetValue(e, null) as string) ?? ""; } catch { }
                if (string.IsNullOrEmpty(cmd)) try { var p = e.GetType().GetProperty("GlobalCommandName"); if (p != null) cmd = (p.GetValue(e, null) as string) ?? ""; } catch { }
                if (string.IsNullOrEmpty(cmd)) try { var p = e.GetType().GetProperty("CommandName"); if (p != null) cmd = (p.GetValue(e, null) as string) ?? ""; } catch { }
                if (string.IsNullOrEmpty(cmd))
                {
                    try
                    {
                        foreach (var prop in e.GetType().GetProperties())
                        {
                            if (prop.PropertyType == typeof(string))
                            {
                                var v = prop.GetValue(e, null) as string;
                                if (!string.IsNullOrEmpty(v) && v.StartsWith("ai", StringComparison.OrdinalIgnoreCase)) { cmd = v; break; }
                            }
                        }
                    }
                    catch { }
                }
                cmd = (cmd ?? "").Trim();
                // debounce duplicate events
                if (string.Equals(cmd, _lastAiCmd, StringComparison.OrdinalIgnoreCase) && (DateTime.Now - _lastAiCmdAt).TotalSeconds < 2) return;
                if (cmd.Length < 3) return;
                                if (!cmd.StartsWith("ai", StringComparison.OrdinalIgnoreCase)) return;
                if (cmd.Length < 3) return;
                char third = cmd[2];
                bool boundary = char.IsWhiteSpace(third) || third == ':' || third == '\uFF1A' || third == ',' || third == '\uFF0C' || third == '.' || third == '\u3002' || third == '!' || third == '\uFF01' || third == '?' || third == '\uFF1F' || third > 127;
                if (!boundary) return; // avoid capturing AIDIM/AISLE etc.
                string text = cmd.Substring(2).Trim().TrimStart(':', '\uFF1A', ',', '\uFF0C', '.', '\u3002');
                if (text.Length == 0) return;
                _lastAiCmd = cmd;
                _lastAiCmdAt = DateTime.Now;
                Log("OnUnknownCommand AI: " + cmd);
                try { var doc = AcadApp.DocumentManager.MdiActiveDocument; if (doc != null) doc.Editor.WriteMessage("\n[AICAD] 已接收: " + text + "\n"); } catch { }
                if (Pane == null || Pane.IsDisposed || Palette == null) ShowPalette();
                if (Pane != null && !Pane.IsDisposed)
                {
                    Pane.BeginInvoke(new Action(async () =>
                    {
                        try { await Pane.SubmitPromptAsync(text); }
                        catch (Exception ex) { Log("AI unknown: " + ex.Message); }
                    }));
                }
            }
            catch (Exception ex) { Log("OnUnknownCommand: " + ex); }
        }

private static void OnIdleShowOnce(object sender, EventArgs e)
        {
            if (_autoShown) return;
            _autoShown = true;
            try { AcadApp.Idle -= OnIdleShowOnce; } catch { }
            try { ShowPalette(); } catch (Exception ex) { Log("AutoShow: " + ex); }
        }

        public void Terminate()
        {
            try
            {
                AcadApp.DocumentManager.DocumentActivated -= DocActivated;
                AcadApp.DocumentManager.DocumentCreated -= DocCreated;
                try { foreach (Document d in AcadApp.DocumentManager) d.UnknownCommand -= OnUnknownCommand; } catch { }
            }
            catch (Exception ex) { Log("Terminate: " + ex); }
        }

        private static void DocActivated(object sender, DocumentCollectionEventArgs e)
        {
            try
            {
                AttachUnknownCommand(e.Document);
                if (Pane != null && !Pane.IsDisposed)
                {
                    Pane.BeginInvoke(new Action(Pane.OnDocumentActivated));
                }
            }
            catch (Exception ex) { Log("DocActivated: " + ex); }
        }


#if DEV
        [CommandMethod("AICADDEV")]
#elif DEV2
        [CommandMethod("AICADDEV2")]
#elif DEV3
        [CommandMethod("AICADDEV3")]
#else
        [CommandMethod("AICAD")]
#endif
        public static void ShowPalette()
        {
            // 已经创建过：只显示/激活，绝不重复创建第二个面板。
            if (Palette != null && Pane != null && !Pane.IsDisposed)
            {
                try { Palette.Visible = true; } catch { }
                try { Palette.Dock = DockSides.Right; } catch { }
                try { Palette.Activate(0); } catch { }
                return;
            }

            // 同一进程只允许一个 AICAD 程序集拥有面板。
            if (_paletteOwner == null)
            {
                bool created;
                string name = "Local\\AICAD_Palette_" +
                              System.Diagnostics.Process.GetCurrentProcess().Id;
                _paletteOwner = new System.Threading.Mutex(false, name, out created);
                if (!created)
                {
                    _paletteOwner.Dispose();
                    _paletteOwner = null;
                    Log("ShowPalette: 本进程已有另一个 AICAD 程序集打开面板，忽略本次请求");
                    return;
                }
            }

            if (Pane == null || Pane.IsDisposed) Pane = new ChatPane();
            if (Palette == null)
            {
#if DEV
                Guid pid = new Guid("3F1C0B6E-8E2A-4B1E-9F4B-7A6C2D9E5A11");
#elif DEV2
                Guid pid = new Guid("3F1C0B6E-8E2A-4B1E-9F4B-7A6C2D9E5A12");
#elif DEV3
                Guid pid = new Guid("3F1C0B6E-8E2A-4B1E-9F4B-7A6C2D9E5A13");
#else
                Guid pid = new Guid("3F1C0B6E-8E2A-4B1E-9F4B-7A6C2D9E5A10");
#endif
                Palette = new PaletteSet("AICAD助手", pid);
                Palette.Style = PaletteSetStyles.ShowPropertiesMenu
                              | PaletteSetStyles.ShowAutoHideButton
                              | PaletteSetStyles.ShowCloseButton;
                Palette.Add("对话", Pane);
            }
            else
            {
                // Palette 还在但面板被释放：补一页，不新建窗口。
                try { Palette.Add("对话", Pane); } catch { }
            }
            Palette.Visible = true;
            try { Palette.Dock = DockSides.Right; } catch { }
            try
            {
                if (Palette.Size.Width < 400 || Palette.Size.Height < 500)
                    Palette.Size = new Size(440, 760);
            }
            catch { }
            try { Palette.Activate(0); } catch { }
        }

#if DEV
        [CommandMethod("AICADDEVCLOSE")]
#elif DEV2
        [CommandMethod("AICADDEV2CLOSE")]
#elif DEV3
        [CommandMethod("AICADDEV3CLOSE")]
#else
        [CommandMethod("AICADCLOSE")]
#endif
        public static void ClosePalette()
        {
            try { if (Palette != null) Palette.Visible = false; }
            catch (Exception ex) { Log("ClosePalette: " + ex); }
        }

        [CommandMethod("AI", CommandFlags.Transparent)]
        public static void AiPrompt()
        {
            try
            {
                if (Pane == null || Pane.IsDisposed || Palette == null)
                {
                    ShowPalette();
                }
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) return;
                Editor ed = doc.Editor;
                PromptStringOptions opt = new PromptStringOptions("\nAICAD> ");
                opt.AllowSpaces = true;
                PromptResult pr = ed.GetString(opt);
                if (pr.Status != PromptStatus.OK) return;
                string text = (pr.StringResult ?? "").Trim();
                if (text.Length == 0) return;
                if (Pane != null && !Pane.IsDisposed)
                {
                    Pane.BeginInvoke(new Action(async () =>
                    {
                        try { await Pane.SubmitPromptAsync(text); }
                        catch (Exception ex) { Log("AI submit: " + ex.Message); }
                    }));
                }
            }
            catch (Exception ex) { Log("AiPrompt: " + ex); }
        }

        [CommandMethod("AICADDOCS")]
        public static void ShowDocList()
        {
            try
            {
                DocListDialog dlg = new DocListDialog();
                AcadApp.ShowModalDialog(dlg);
            }
            catch (Exception ex) { Log("ShowDocList: " + ex); }
        }

        internal static void Log(string message)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AICAD");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "plugin.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine,
                    Encoding.UTF8);
            }
            catch { }
        }
    }

    // =====================================================================
    //  数据对象
    // =====================================================================
    internal class ModelItem
    {
        public string ProviderID;
        public string ModelID;
        public string Name;
        public bool Vision;
        public override string ToString()
        {
            return Name + "  (" + ProviderID + "/" + ModelID + ")" + (Vision ? "  👁" : "");
        }
    }

    internal class SessionItem
    {
        public string Id;
        public string Title;
        public string Dir;
        public long Updated;
        public override string ToString()
        {
            string t = string.IsNullOrEmpty(Title) ? "未命名会话" : Title;
            if (t.Length > 42) t = t.Substring(0, 42) + "…";
            return t;
        }
    }

    internal class SessionInfo
    {
        public string Id;
        public string Title;
        public string Outcome;
        public string ModelText;
        public long Idle;
        public long Busy;
        public long Updated;
    }

    internal class ChatItem
    {
        public string Role;
        public string Text;
        public Color Color;
        public bool Bold;
        public ChatItem(string role, string text, Color color, bool bold)
        {
            Role = role; Text = text; Color = color; Bold = bold;
        }
    }

    // =====================================================================
    //  OpenCode 本地服务客户端
    // =====================================================================

    //  本地模型客户端（LM Studio / Ollama OpenAI-compatible）

#if NET8_0_OR_GREATER
    internal class JavaScriptSerializer {
        public int MaxJsonLength { get; set; }
        public object DeserializeObject(string json) { return JsonShim.Parse(json); }
        public string Serialize(object obj) { return JsonShim.Serialize(obj); }
    }
    internal static class JsonShim {
        public static object Parse(string json) {
            try { var node = JsonNode.Parse(json); return ToObj(node); } catch { return null; }
        }
        public static object ToObj(JsonNode node) {
            if (node == null) return null;
            if (node is JsonObject jo) {
                var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                foreach (var kv in jo) d[kv.Key] = ToObj(kv.Value);
                return d;
            }
            if (node is JsonArray ja) {
                var list = new List<object>();
                foreach (var it in ja) list.Add(ToObj(it));
                return list.ToArray();
            }
            if (node is JsonValue jv) {
                if (jv.TryGetValue<bool>(out var b)) return b;
                if (jv.TryGetValue<long>(out var l)) return l;
                if (jv.TryGetValue<double>(out var db)) return db;
                if (jv.TryGetValue<string>(out var ss)) return ss;
                return jv.ToString();
            }
            return node.ToJsonString();
        }
        public static string Serialize(object obj) {
            return JsonSerializer.Serialize(ToPlain(obj));
        }
        public static object ToPlain(object obj) {
            if (obj == null) return null;
            if (obj is Dictionary<string, object> d) {
                var nd = new Dictionary<string, object>();
                foreach (var kv in d) nd[kv.Key] = ToPlain(kv.Value);
                return nd;
            }
            if (obj is object[] arr) {
                var list = new List<object>();
                foreach (var it in arr) list.Add(ToPlain(it));
                return list;
            }
            if (obj is System.Collections.IEnumerable ie && !(obj is string)) {
                var list = new List<object>();
                foreach (var it in ie) list.Add(ToPlain(it));
                return list;
            }
            return obj;
        }
    }
#endif
    internal enum BackendMode { LmStudio, OpenCode }

    internal class OpenCodeClient : IDisposable
    {
        public static string LastExecutedCode = "";
        public static string LastUserPrompt = "";
        private readonly HttpClient _http;
        private readonly JavaScriptSerializer _ser;
        private string _baseUrl;
        private string _modelId = "";
        private readonly object _lock = new object();
        private readonly Dictionary<string, List<Dictionary<string, object>>> _messages = new Dictionary<string, List<Dictionary<string, object>>>();
        private readonly List<SessionItem> _sessions = new List<SessionItem>();
        private CancellationTokenSource _cts;
        private string _ocAuth = "";
        private BackendMode _backend = BackendMode.OpenCode;

        public string Version { get; private set; }
        public int Port { get; private set; }
        public BackendMode Backend { get { return _backend; } }

        public OpenCodeClient()
        {
            HttpClientHandler handler = new HttpClientHandler();
            handler.UseProxy = false;
            handler.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            _http = new HttpClient(handler);
            _http.Timeout = TimeSpan.FromSeconds(300);
            _ser = new JavaScriptSerializer();
            _ser.MaxJsonLength = int.MaxValue;
        }

        public void Dispose()
        {
            try { _http.Dispose(); } catch { }
        }

        public async Task DiscoverAsync(BackendMode backend) { _backend = backend; await Task.Run(new Action(DiscoverSync)); }
        public async Task DiscoverAsync() { await DiscoverAsync(_backend); }

        private void DiscoverSync()
        {
            if (_backend == BackendMode.OpenCode) { DiscoverOpenCodeSync(); return; }
            int[] ports = new int[] { 1234, 11434 };
            Exception last = null;
            foreach (int port in ports)
            {
                try
                {
                    string url = "http://127.0.0.1:" + port + "/v1/models";
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                    req.Proxy = null; req.Timeout = 1500; req.ReadWriteTimeout = 1500;
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    {
                        string json = sr.ReadToEnd();
                        Dictionary<string, object> d = _ser.DeserializeObject(json) as Dictionary<string, object>;
                        _baseUrl = "http://127.0.0.1:" + port;
                        Port = port;
                        Version = port == 11434 ? "Ollama(local)" : "LM Studio(local)";
                        // pick first model
                        object[] data = AsArr(d != null && d.ContainsKey("data") ? d["data"] : null);
                        if (data != null && data.Length > 0)
                        {
                            Dictionary<string, object> m = AsDict(data[0]);
                            _modelId = S(m, "id");
                        }
                        return;
                    }
                }
                catch (Exception ex) { last = ex; }
            }
            throw new Exception("找不到本地模型服务(请确认LM Studio或Ollama已开启): " + (last != null ? last.Message : ""));
        }

        private static string ReadOcPassword()
        {
            try
            {
                string pth = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "opencode", "service.json");
                if (!File.Exists(pth)) return "";
                string t = File.ReadAllText(pth, Encoding.UTF8);
                System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(t, "\"password\"\\s*:\\s*\"(?<v>[^\"]+)\"");
                return m.Success ? m.Groups["v"].Value : "";
            }
            catch { return ""; }
        }

        private void DiscoverOpenCodeSync()
        {
            List<int> ports = new List<int>();
            ports.Add(28894); // preferred
            try
            {
                foreach (int p in GetOpenCodeListeningPorts())
                    if (!ports.Contains(p)) ports.Add(p);
            }
            catch { }
            string pw = ReadOcPassword();
            _ocAuth = string.IsNullOrEmpty(pw) ? "" : "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("opencode:" + pw));
            Exception last = null;
            foreach (int port in ports)
            {
                try
                {
                    string baseUrl = "http://127.0.0.1:" + port;
                    string url = baseUrl + "/api/session";
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                    req.Proxy = null; req.Timeout = 2000; req.ReadWriteTimeout = 2000;
                    if (!string.IsNullOrEmpty(_ocAuth)) req.Headers["Authorization"] = _ocAuth;
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    {
                        sr.ReadToEnd();
                        _baseUrl = baseUrl;
                        Port = port;
                        Version = "OpenCode(local)";
                        _modelId = _modelId ?? "";
                        return;
                    }
                }
                catch (Exception ex) { last = ex; }
            }
            throw new Exception("找不到本地 OpenCode 服务(已尝试自动发现端口): " + (last != null ? last.Message : ""));
        }

        private static List<int> GetOpenCodeListeningPorts()
        {
            List<int> result = new List<int>();
            try
            {
                // find opencode/opencode-cli PIDs
                HashSet<int> pids = new HashSet<int>();
                foreach (Process proc in Process.GetProcesses())
                {
                    try
                    {
                        string n = (proc.ProcessName ?? "").ToLowerInvariant();
                        if (n.Contains("opencode")) pids.Add(proc.Id);
                    }
                    catch { }
                }
                if (pids.Count == 0) return result;

                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c netstat -ano -p tcp");
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.CreateNoWindow = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                using (Process p = Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(3000);
                    foreach (string raw in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string line = raw.Trim();
                        if (line.IndexOf("LISTENING", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        // TCP    127.0.0.1:28894   0.0.0.0:0   LISTENING   12345
                        string[] parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length < 5) continue;
                        string local = parts[1];
                        string pidStr = parts[parts.Length - 1];
                        int pid;
                        if (!int.TryParse(pidStr, out pid)) continue;
                        if (!pids.Contains(pid)) continue;
                        int colon = local.LastIndexOf(':');
                        if (colon < 0) continue;
                        int port;
                        if (int.TryParse(local.Substring(colon + 1), out port) && port > 0 && port < 65536)
                            if (!result.Contains(port)) result.Add(port);
                    }
                }
            }
            catch { }
            return result;
        }

        private async Task<string> SendAsync(string method, string path, string body)
        {
            if (string.IsNullOrEmpty(_baseUrl)) throw new Exception("服务未连接");
            HttpRequestMessage req = new HttpRequestMessage(new HttpMethod(method), _baseUrl + path);
            if (!string.IsNullOrEmpty(_ocAuth) && _backend == BackendMode.OpenCode)
                req.Headers.TryAddWithoutValidation("Authorization", _ocAuth);
            if (body != null)
                req.Content = new StringContent(body, Encoding.UTF8, "application/json");
            HttpResponseMessage resp = await _http.SendAsync(req);
            string text = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode)
                throw new Exception("API " + (int)resp.StatusCode + ": " + (text != null && text.Length > 500 ? text.Substring(0, 500) : text));
            return text;
        }

        public async Task SendPromptAsync(string id, string text)
        {
            if (_backend == BackendMode.OpenCode)
            {
                await SendPromptOpenCodeAsync(id, text);
                return;
            }
            lock (_lock)
            {
                if (!_messages.ContainsKey(id)) _messages[id] = new List<Dictionary<string, object>>();
                _messages[id].Add(MakeUser(text));
            }
            _cts = new CancellationTokenSource();
            // build chat history
            List<object> hist = new List<object>();
            string sys = "你是 AutoCAD 内的 AI 助手。用户要求画图或执行命令时，再返回可执行的 ```cad``` 或 ```lisp``` 代码块；普通对话正常回复。";
            // rules auto-attach disabled by user request
            // (rules file kept; open/edit manually if needed)
            hist.Add(new Dictionary<string, object> { { "role", "system" }, { "content", sys } });
            List<Dictionary<string, object>> snap;
            lock (_lock) { snap = new List<Dictionary<string, object>>(_messages[id]); }
            foreach (Dictionary<string, object> m in snap)
            {
                string type = S(m, "type");
                if (type == "user") hist.Add(new Dictionary<string, object> { { "role", "user" }, { "content", S(m, "text") } });
                else if (type == "assistant")
                {
                    // extract text
                    StringBuilder sb = new StringBuilder();
                    object[] content = AsArr(m.ContainsKey("content") ? m["content"] : null);
                    if (content != null)
                    {
                        foreach (object o in content)
                        {
                            Dictionary<string, object> c = AsDict(o);
                            if (c != null && S(c, "type") == "text") sb.Append(S(c, "text"));
                        }
                    }
                    hist.Add(new Dictionary<string, object> { { "role", "assistant" }, { "content", sb.ToString() } });
                }
            }
            Dictionary<string, object> body = new Dictionary<string, object>();
            body["model"] = _modelId;
            body["messages"] = hist.ToArray();
            body["temperature"] = 0.2;
            string json = await SendAsync("POST", "/v1/chat/completions", _ser.Serialize(body));
            Dictionary<string, object> root = _ser.DeserializeObject(json) as Dictionary<string, object>;
            string reply = "";
            object[] choices = AsArr(root != null && root.ContainsKey("choices") ? root["choices"] : null);
            if (choices != null && choices.Length > 0)
            {
                Dictionary<string, object> ch = AsDict(choices[0]);
                Dictionary<string, object> msg = D(ch, "message");
                reply = S(msg, "content");
            }
            if (string.IsNullOrEmpty(reply)) reply = "(模型未返回内容)";
            string execResult = TryExecuteCadActions(reply);
            if (!string.IsNullOrEmpty(execResult)) reply = reply + "\n\n[CAD执行结果]\n" + execResult;
            lock (_lock) { _messages[id].Add(MakeAssistant(reply)); }
        }

        private async Task SendPromptOpenCodeAsync(string id, string text)
        {
            // real OpenCode server: POST /api/session/{id}/prompt, then poll /api/session/{id}/message
            // 直接发送用户原文，不附加隐藏包装
            long baselineTime = 0;
            string baselineId = "";
            string baselineText = "";
            try
            {
                string beforeJson = await SendAsync("GET", "/api/session/" + id + "/message", null);
                object[] beforeArr = _ser.DeserializeObject(beforeJson) as object[];
                if (beforeArr == null) { Dictionary<string, object> root = _ser.DeserializeObject(beforeJson) as Dictionary<string, object>; beforeArr = AsArr(root != null && root.ContainsKey("data") ? root["data"] : null); }
                GetLatestAssistantMark(beforeArr, out baselineTime, out baselineId);
                baselineText = ExtractLastAssistantText(beforeArr) ?? "";
            }
            catch { }

            Dictionary<string, object> body = new Dictionary<string, object>();
            body["text"] = text;
            bool sent = false;
            if (!string.IsNullOrEmpty(_modelId))
            {
                try
                {
                    Dictionary<string, object> body2 = new Dictionary<string, object>();
                    body2["text"] = text;
                    string provider = "lmstudio";
                    string model = _modelId;
                    int slash = _modelId.IndexOf('/');
                    if (slash > 0) { provider = _modelId.Substring(0, slash); model = _modelId.Substring(slash + 1); }
                    body2["model"] = new Dictionary<string, object> { { "providerID", provider }, { "modelID", model } };
                    await SendAsync("POST", "/api/session/" + id + "/prompt", _ser.Serialize(body2));
                    sent = true;
                }
                catch { sent = false; }
            }
            if (!sent)
            {
                await SendAsync("POST", "/api/session/" + id + "/prompt", _ser.Serialize(body));
            }

            // poll for assistant reply (only accept newer than baseline, and wait until text stabilizes)
            string lastText = "";
            string stableText = "";
            int stableCount = 0;
            for (int i = 0; i < 180; i++)
            {
                await Task.Delay(1000);
                try
                {
                    string json = await SendAsync("GET", "/api/session/" + id + "/message", null);
                    object[] arr = _ser.DeserializeObject(json) as object[];
                    if (arr == null) { Dictionary<string, object> root = _ser.DeserializeObject(json) as Dictionary<string, object>; arr = AsArr(root != null && root.ContainsKey("data") ? root["data"] : null); }
                    string candidate = ExtractLastAssistantTextAfter(arr, baselineTime, baselineId);
                    if (!string.IsNullOrEmpty(candidate) && candidate != baselineText)
                    {
                        if (candidate == stableText) stableCount++;
                        else { stableText = candidate; stableCount = 0; }
                        // 文本连续两次不变再返回，避免抓到流式半截回复
                        if (stableCount >= 1)
                        {
                            lastText = candidate;
                            break;
                        }
                    }
                }
                catch { }
            }
            if (string.IsNullOrEmpty(lastText) && !string.IsNullOrEmpty(stableText) && stableText != baselineText)
                lastText = stableText;
            if (string.IsNullOrEmpty(lastText)) lastText = "(OpenCode 无回复/超时)";
            string execResult = TryExecuteCadActions(lastText);
            if (!string.IsNullOrEmpty(execResult)) lastText = lastText + "\n\n[CAD执行结果]\n" + execResult;
            // store locally for display consistency
            lock (_lock)
            {
                if (!_messages.ContainsKey(id)) _messages[id] = new List<Dictionary<string, object>>();
                _messages[id].Add(MakeUser(text));
                _messages[id].Add(MakeAssistant(lastText));
            }
        }

        private static long MsgTime(Dictionary<string, object> m)
        {
            if (m == null) return 0;
            try
            {
                object t = null;
                if (m.ContainsKey("time")) t = m["time"];
                Dictionary<string, object> info = D(m, "info");
                if (t == null && info != null && info.ContainsKey("time")) t = info["time"];
                if (t == null && m.ContainsKey("created")) return ToLongObj(m["created"]);

                Dictionary<string, object> td = t as Dictionary<string, object>;
                if (td != null)
                {
                    if (td.ContainsKey("created")) return ToLongObj(td["created"]);
                    if (td.ContainsKey("start")) return ToLongObj(td["start"]);
                    if (td.ContainsKey("end")) return ToLongObj(td["end"]);
                    if (td.ContainsKey("completed")) return ToLongObj(td["completed"]);
                }
                long v = ToLongObj(t);
                if (v > 0) return v;
            }
            catch { }
            return 0;
        }

        private static long ToLongObj(object o)
        {
            try
            {
                if (o == null) return 0;
                if (o is long) return (long)o;
                if (o is int) return (int)o;
                if (o is double) return (long)(double)o;
                if (o is float) return (long)(float)o;
                if (o is decimal) return (long)(decimal)o;
                long r;
                if (long.TryParse(Convert.ToString(o, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out r)) return r;
                double d;
                if (double.TryParse(Convert.ToString(o, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out d)) return (long)d;
            }
            catch { }
            return 0;
        }

        private static void GetLatestAssistantMark(object[] arr, out long time, out string id)
        {
            time = 0; id = "";
            if (arr == null) return;
            foreach (object o in arr)
            {
                Dictionary<string, object> m = AsDict(o);
                if (m == null) continue;
                Dictionary<string, object> info = D(m, "info");
                string role = S(info, "role"); if (role == "") role = S(m, "role");
                string mtype = S(m, "type");
                bool isAssistant = role == "assistant" || mtype == "assistant";
                if (!isAssistant) continue;
                long t = MsgTime(m);
                string mid = S(m, "id"); if (string.IsNullOrEmpty(mid) && info != null) mid = S(info, "id");
                if (t > 0) { if (t >= time) { time = t; id = mid; } }
                else if (time <= 0 && !string.IsNullOrEmpty(mid)) { if (string.IsNullOrEmpty(id) || string.CompareOrdinal(mid, id) >= 0) id = mid; }
            }
        }

        private static bool IsAfterBaseline(Dictionary<string, object> m, long baselineTime, string baselineId)
        {
            long t = MsgTime(m);
            string id = S(m, "id");
            Dictionary<string, object> info = D(m, "info");
            if (string.IsNullOrEmpty(id) && info != null) id = S(info, "id");
            if (baselineTime > 0 && t > 0) return t > baselineTime;
            if (!string.IsNullOrEmpty(baselineId) && !string.IsNullOrEmpty(id)) return string.CompareOrdinal(id, baselineId) > 0;
            if (baselineTime <= 0 && string.IsNullOrEmpty(baselineId)) return true; // 无基线时才允许
            return false;
        }

        private static string ExtractLastAssistantTextAfter(object[] arr, long baselineTime, string baselineId)
        {
            if (arr == null) return "";
            string best = "";
            long bestTime = -1;
            string bestId = "";
            foreach (object o in arr)
            {
                Dictionary<string, object> m = AsDict(o);
                if (m == null) continue;
                Dictionary<string, object> info = D(m, "info");
                string role = S(info, "role"); if (role == "") role = S(m, "role");
                string mtype = S(m, "type");
                bool isAssistant = role == "assistant" || mtype == "assistant";
                if (!isAssistant) continue;
                if (!IsAfterBaseline(m, baselineTime, baselineId)) continue;

                object[] parts = AsArr(m.ContainsKey("parts") ? m["parts"] : (info != null && info.ContainsKey("parts") ? info["parts"] : null));
                StringBuilder sb = new StringBuilder();
                if (parts != null)
                {
                    foreach (object p in parts)
                    {
                        Dictionary<string, object> pd = AsDict(p);
                        if (pd == null) continue;
                        string typ = S(pd, "type");
                        if (typ == "text" || typ == "output_text") sb.Append(S(pd, "text"));
                    }
                }
                if (sb.Length == 0)
                {
                    object[] content = AsArr(m.ContainsKey("content") ? m["content"] : null);
                    if (content != null)
                    {
                        foreach (object c in content)
                        {
                            Dictionary<string, object> cd = AsDict(c);
                            if (cd != null && (S(cd, "type") == "text" || S(cd, "type") == "output_text")) sb.Append(S(cd, "text"));
                        }
                    }
                }
                if (sb.Length == 0)
                {
                    string topText = S(m, "text");
                    if (!string.IsNullOrEmpty(topText)) sb.Append(topText);
                }
                if (sb.Length > 0)
                {
                    string textOut = sb.ToString();
                    long t = MsgTime(m);
                    string id = S(m, "id"); if (string.IsNullOrEmpty(id) && info != null) id = S(info, "id");
                    if (t > 0)
                    {
                        if (t >= bestTime) { bestTime = t; bestId = id; best = textOut; }
                    }
                    else if (bestTime <= 0)
                    {
                        if (!string.IsNullOrEmpty(id))
                        {
                            if (string.IsNullOrEmpty(bestId) || string.CompareOrdinal(id, bestId) >= 0) { bestId = id; best = textOut; }
                        }
                        else if (string.IsNullOrEmpty(best)) { best = textOut; }
                    }
                }
            }
            return best;
        }

        private static string ExtractLastAssistantText(object[] arr)
        {
            if (arr == null) return "";
            string best = "";
            long bestTime = -1;
            string bestId = "";
            int idx = -1;
            foreach (object o in arr)
            {
                idx++;
                Dictionary<string, object> m = AsDict(o);
                if (m == null) continue;
                // OpenCode message shapes vary:
                // 1) {info:{role:"assistant"}, parts:[{type:"text",text:"..."}]}
                // 2) {role:"assistant", content:[{type:"text",text:"..."}]}
                // 3) {type:"assistant"/"text", role? , text:"..."}
                Dictionary<string, object> info = D(m, "info");
                string role = S(info, "role");
                if (role == "") role = S(m, "role");
                string mtype = S(m, "type");
                bool isAssistant = role == "assistant" || (role == "" && mtype == "assistant");
                if (!isAssistant)
                {
                    if (!(mtype == "assistant")) continue;
                }
                object[] parts = AsArr(m.ContainsKey("parts") ? m["parts"] : (info != null && info.ContainsKey("parts") ? info["parts"] : null));
                StringBuilder sb = new StringBuilder();
                if (parts != null)
                {
                    foreach (object p in parts)
                    {
                        Dictionary<string, object> pd = AsDict(p);
                        if (pd == null) continue;
                        string typ = S(pd, "type");
                        if (typ == "text" || typ == "output_text") sb.Append(S(pd, "text"));
                    }
                }
                if (sb.Length == 0)
                {
                    object[] content = AsArr(m.ContainsKey("content") ? m["content"] : null);
                    if (content != null)
                    {
                        foreach (object c in content)
                        {
                            Dictionary<string, object> cd = AsDict(c);
                            if (cd != null && (S(cd, "type") == "text" || S(cd, "type") == "output_text")) sb.Append(S(cd, "text"));
                        }
                    }
                }
                if (sb.Length == 0)
                {
                    string topText = S(m, "text");
                    if (!string.IsNullOrEmpty(topText)) sb.Append(topText);
                }
                if (sb.Length > 0)
                {
                    string textOut = sb.ToString();
                    long t = MsgTime(m);
                    string id = S(m, "id");
                    if (string.IsNullOrEmpty(id) && info != null) id = S(info, "id");

                    if (t > 0)
                    {
                        if (t >= bestTime) { bestTime = t; bestId = id; best = textOut; }
                    }
                    else if (bestTime <= 0)
                    {
                        // 无时间戳时按消息ID确定性选择（不按遍历顺序猜）
                        if (!string.IsNullOrEmpty(id))
                        {
                            if (string.IsNullOrEmpty(bestId) || string.CompareOrdinal(id, bestId) >= 0)
                            { bestId = id; best = textOut; }
                        }
                        else if (string.IsNullOrEmpty(best))
                        {
                            best = textOut; // 仅在完全无ID无时间时保留首个
                        }
                    }
                }
            }
            return best;
        }

        public async Task InterruptAsync(string id)
        {
            try { if (_cts != null) _cts.Cancel(); } catch { }
        }

        public async Task<List<ModelItem>> ListModelsAsync()
        {
            if (_backend == BackendMode.OpenCode)
            {
                return await ListOpenCodeModelsAsync();
            }
            string json = await SendAsync("GET", "/v1/models", null);
            Dictionary<string, object> root = _ser.DeserializeObject(json) as Dictionary<string, object>;
            object[] arr = AsArr(root != null && root.ContainsKey("data") ? root["data"] : null);
            List<ModelItem> list = new List<ModelItem>();
            if (arr != null)
            {
                foreach (object o in arr)
                {
                    Dictionary<string, object> d = AsDict(o);
                    if (d == null) continue;
                    ModelItem m = new ModelItem();
                    m.ProviderID = "local";
                    m.ModelID = S(d, "id");
                    m.Name = S(d, "id");
                    if (!string.IsNullOrEmpty(m.ModelID)) list.Add(m);
                }
            }
            return list;
        }

        private async Task<List<ModelItem>> ListOpenCodeModelsAsync()
        {
            List<ModelItem> list = new List<ModelItem>();
            try
            {
                string json = await SendAsync("GET", "/api/model", null);
                Dictionary<string, object> root = _ser.DeserializeObject(json) as Dictionary<string, object>;
                object[] data = AsArr(root != null && root.ContainsKey("data") ? root["data"] : null);
                // /api/model shape: {data:[{id, modelID, providerID, name, ...}, ...]}
                if (data != null)
                {
                    foreach (object o in data)
                    {
                        Dictionary<string, object> d = AsDict(o);
                        if (d == null) continue;
                        string providerID = S(d, "providerID"); if (string.IsNullOrEmpty(providerID)) providerID = S(d, "providerId");
                        string modelID = S(d, "modelID"); if (string.IsNullOrEmpty(modelID)) modelID = S(d, "id");
                        string name = S(d, "name"); if (string.IsNullOrEmpty(name)) name = modelID;
                        if (string.IsNullOrEmpty(modelID)) continue;
                        string full = string.IsNullOrEmpty(providerID) ? modelID : (providerID + "/" + modelID);
                        string hay = (full + " " + name).ToLowerInvariant();
                        if (hay.IndexOf("free", StringComparison.Ordinal) < 0) continue; // OpenCode模式只显示带free的模型
                        ModelItem mi = new ModelItem();
                        mi.ProviderID = providerID;
                        mi.ModelID = modelID;
                        mi.Name = full;
                        list.Add(mi);
                    }
                }
                // fallback: providers shape
                object[] providers = AsArr(root != null && root.ContainsKey("providers") ? root["providers"] : null);
                if (providers == null) providers = AsArr(root != null && root.ContainsKey("all") ? root["all"] : null);
                if (list.Count == 0 && providers != null)
                {
                    foreach (object po in providers)
                    {
                        Dictionary<string, object> pd = AsDict(po);
                        if (pd == null) continue;
                        string pid = S(pd, "id"); if (string.IsNullOrEmpty(pid)) pid = S(pd, "providerID");
                        Dictionary<string, object> models = D(pd, "models");
                        if (models != null)
                        {
                            foreach (var kv in models)
                            {
                                Dictionary<string, object> md = AsDict(kv.Value);
                                string mname = pid + "/" + kv.Key;
                                if (mname.ToLowerInvariant().IndexOf("free") < 0) continue;
                                ModelItem mi = new ModelItem();
                                mi.ProviderID = pid; mi.ModelID = kv.Key;
                                mi.Name = mname;
                                list.Add(mi);
                            }
                        }
                    }
                }
            }
            catch { }
            if (list.Count == 0)
            {
                // 保底：显示一个free默认项（仍可手输）
                ModelItem d = new ModelItem(); d.ProviderID = "opencode"; d.ModelID = "big-pickle"; d.Name = "opencode/big-pickle (free默认/可手输)";
                list.Add(d);
            }
            return list;
        }

        public async Task<SessionItem> CreateSessionAsync(string directory, string title, ModelItem model)
        {
            if (model != null && !string.IsNullOrEmpty(model.ModelID)) _modelId = model.ModelID;
            if (_backend == BackendMode.OpenCode)
            {
                Dictionary<string, object> body = new Dictionary<string, object>();
                body["title"] = string.IsNullOrEmpty(title) ? "AICAD 会话" : title;
                string json = await SendAsync("POST", "/api/session", _ser.Serialize(body));
                Dictionary<string, object> d = _ser.DeserializeObject(json) as Dictionary<string, object>;
                Dictionary<string, object> data = D(d, "data"); if (data != null) d = data;
                SessionItem so = new SessionItem();
                so.Id = S(d, "id");
                so.Title = S(d, "title");
                if (string.IsNullOrEmpty(so.Id)) throw new Exception("OpenCode 创建会话失败：未返回session id");
                if (string.IsNullOrEmpty(so.Title)) so.Title = string.IsNullOrEmpty(title) ? "AICAD 会话" : title;
                so.Dir = directory;
                so.Updated = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                lock (_lock) { _sessions.Insert(0, so); _messages[so.Id] = new List<Dictionary<string, object>>(); }
                return so;
            }
            SessionItem sItem = new SessionItem();
            sItem.Id = "local-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            sItem.Title = string.IsNullOrEmpty(title) ? "本地会话" : title;
            sItem.Dir = directory;
            sItem.Updated = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            lock (_lock)
            {
                _sessions.Insert(0, sItem);
                _messages[sItem.Id] = new List<Dictionary<string, object>>();
            }
            return sItem;
        }

        public async Task SwitchModelAsync(string sessionId, ModelItem model)
        {
            if (model == null || string.IsNullOrEmpty(model.ModelID)) return;
            if (!string.IsNullOrEmpty(model.ProviderID) && model.ProviderID != "local")
                _modelId = model.ProviderID + "/" + model.ModelID;
            else
                _modelId = model.ModelID;
        }

        public async Task<SessionInfo> GetSessionAsync(string id)
        {
            SessionInfo info = new SessionInfo();
            info.Id = id;
            info.Title = "本地会话";
            info.Outcome = _backend == BackendMode.OpenCode ? "OpenCode" : "本地模型";
            info.ModelText = _modelId;
            info.Updated = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            lock (_lock)
            {
                foreach (var s in _sessions) { if (s.Id == id) { info.Title = s.Title; info.Updated = s.Updated; break; } }
            }
            if (_backend == BackendMode.OpenCode)
            {
                try
                {
                    string json = await SendAsync("GET", "/api/session/" + id, null);
                    Dictionary<string, object> d = _ser.DeserializeObject(json) as Dictionary<string, object>;
                    Dictionary<string, object> data = D(d, "data"); if (data != null) d = data;
                    if (d != null)
                    {
                        string realId = S(d, "id");
                        if (!string.IsNullOrEmpty(realId)) info.Id = realId;
                        info.Title = S(d, "title");
                        if (string.IsNullOrEmpty(info.Title)) info.Title = "OpenCode 会话";
                    }
                }
                catch { info.Id = ""; }
            }
            return info;
        }

        public async Task<List<SessionItem>> ListSessionsAsync()
        {
            if (_backend == BackendMode.OpenCode)
            {
                try
                {
                    string json = await SendAsync("GET", "/api/session", null);
                    object[] arr = _ser.DeserializeObject(json) as object[];
                    if (arr == null) { Dictionary<string, object> root = _ser.DeserializeObject(json) as Dictionary<string, object>; arr = AsArr(root != null && root.ContainsKey("data") ? root["data"] : null); }
                    List<SessionItem> list = new List<SessionItem>();
                    if (arr != null)
                    {
                        foreach (object o in arr)
                        {
                            Dictionary<string, object> d = AsDict(o);
                            if (d == null) continue;
                            SessionItem s = new SessionItem();
                            s.Id = S(d, "id");
                            s.Title = S(d, "title");
                            if (string.IsNullOrEmpty(s.Title)) s.Title = s.Id;
                            list.Add(s);
                        }
                    }
                    lock (_lock) { _sessions.Clear(); _sessions.AddRange(list); }
                    return list;
                }
                catch { return new List<SessionItem>(); }
            }
            lock (_lock) { return new List<SessionItem>(_sessions); }
        }

        public async Task<List<Dictionary<string, object>>> ListMessagesAsync(string id, int limit)
        {
            if (_backend == BackendMode.OpenCode)
            {
                try
                {
                    string json = await SendAsync("GET", "/api/session/" + id + "/message", null);
                    object[] arr = _ser.DeserializeObject(json) as object[];
                    if (arr == null) { Dictionary<string, object> root = _ser.DeserializeObject(json) as Dictionary<string, object>; arr = AsArr(root != null && root.ContainsKey("data") ? root["data"] : null); }
                    List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
                    if (arr != null)
                    {
                        foreach (object o in arr)
                        {
                            Dictionary<string, object> d = AsDict(o);
                            if (d != null) list.Add(d);
                        }
                    }
                    if (limit > 0 && list.Count > limit) list = list.GetRange(list.Count - limit, limit);
                    return list;
                }
                catch { return new List<Dictionary<string, object>>(); }
            }
            lock (_lock)
            {
                if (!_messages.ContainsKey(id)) return new List<Dictionary<string, object>>();
                List<Dictionary<string, object>> src = _messages[id];
                if (limit > 0 && src.Count > limit) return src.GetRange(src.Count - limit, limit);
                return new List<Dictionary<string, object>>(src);
            }
        }

        private static string GetRulesPath()
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DaiMaAICAD");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return Path.Combine(dir, "rules.txt");
            }
            catch { return Path.Combine(Path.GetTempPath(), "DaiMaAICAD_rules.txt"); }
        }

        internal static string LoadRulesText()
        {
            try
            {
                string path = GetRulesPath();
                if (!File.Exists(path)) return "";
                string txt = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(txt)) return "";
                if (txt.Length > 8000) txt = txt.Substring(0, 8000) + "\n...(rules truncated)";
                return txt.Trim();
            }
            catch { return ""; }
        }

        internal static string EnsureRulesFile()
        {
            string path = GetRulesPath();
            try
            {
                if (!File.Exists(path))
                {
                    File.WriteAllText(path,
                        "# AICAD 规则/记忆（每次对话会自动附加）\r\n" +
                        "# 一行一条或分段都可以。例：\r\n" +
                        "# - 画图默认单位毫米，文字高度3.5\r\n" +
                        "# - 遇到XX情况，先检查图层0是否锁定\r\n", Encoding.UTF8);
                }
            }
            catch { }
            return path;
        }

        private static Dictionary<string, object> MakeUser(string text)
        {
            Dictionary<string, object> m = new Dictionary<string, object>();
            m["type"] = "user";
            m["text"] = text;
            return m;
        }
        private static Dictionary<string, object> MakeAssistant(string text)
        {
            Dictionary<string, object> m = new Dictionary<string, object>();
            m["type"] = "assistant";
            m["content"] = new object[] { new Dictionary<string, object> { { "type", "text" }, { "text", text } } };
            return m;
        }


        public static object[] AsArr(object o)
        {
            if (o == null) return null;
            object[] a = o as object[];
            if (a != null) return a;
            System.Collections.ArrayList al = o as System.Collections.ArrayList;
            if (al != null) return al.Cast<object>().ToArray();
            return null;
        }
        public static Dictionary<string, object> AsDict(object o) { return o as Dictionary<string, object>; }
        public static string S(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return "";
            return Convert.ToString(d[key]) ?? "";
        }
        public static Dictionary<string, object> D(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key)) return null;
            return AsDict(d[key]);
        }
        public static long L(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return 0;
            try { return Convert.ToInt64(d[key]); } catch { return 0; }
        }
        private static string TryExecuteCadActions(string reply)
        {
            if (string.IsNullOrEmpty(reply)) return "";
            List<string> blocks = new List<string>();
            ExtractBlocks(reply, "cad", blocks);
            ExtractBlocks(reply, "lisp", blocks);
            ExtractBlocks(reply, "autocad", blocks);
            if (blocks.Count == 0)
            {
                // fallback: extract plain CAD command lines
                string[] lines = reply.Replace("\r","").Split('\n');
                List<string> cmds = new List<string>();
                foreach (string raw in lines)
                {
                    string line = raw.Trim();
                    if (line.Length == 0) continue;
                    string u = line.ToUpperInvariant();
                    if (u.StartsWith("CIRCLE ") || u.StartsWith("LINE ") || u.StartsWith("PLINE") || u.StartsWith("RECTANG") ||
                        u.StartsWith("ARC ") || u.StartsWith("POLYGON ") || u.StartsWith("ELLIPSE ") || u.StartsWith("POINT ") ||
                        u.StartsWith("TEXT ") || u.StartsWith("MTEXT ") || u.StartsWith("DIM") || u.StartsWith("OFFSET ") ||
                        u.StartsWith("TRIM") || u.StartsWith("EXTEND") || u.StartsWith("MOVE ") || u.StartsWith("COPY ") ||
                        u.StartsWith("ROTATE ") || u.StartsWith("SCALE ") || u.StartsWith("MIRROR") || u.StartsWith("ERASE") ||
                        u.StartsWith("LAYER ") || u.StartsWith("-LAYER") || u.StartsWith("ZOOM") || u.StartsWith("._") ||
                        u.StartsWith("(COMMAND") || u.StartsWith("(ENTMAKE") || u.StartsWith("(SETQ") || u.StartsWith("(DEFUN"))
                    {
                        cmds.Add(line);
                    }
                }
                if (cmds.Count > 0) blocks.Add(string.Join("\n", cmds.ToArray()));
            }
            if (blocks.Count == 0) return "";
            LastExecutedCode = string.Join("\n\n", blocks.ToArray());
            StringBuilder sb = new StringBuilder();
            foreach (string b in blocks)
            {
                try
                {
                    string result = ExecuteOnCad(b);
                    sb.AppendLine(result);
                }
                catch (Exception ex)
                {
                    sb.AppendLine("ERROR: " + ex.Message);
                }
            }
            return sb.ToString().Trim();
        }

        private static void ExtractBlocks(string text, string tag, List<string> blocks)
        {
            string fence = "`" + tag;
            int pos = 0;
            while (true)
            {
                int start = text.IndexOf(fence, pos, StringComparison.OrdinalIgnoreCase);
                if (start < 0) break;
                int lineEnd = text.IndexOf('\n', start);
                if (lineEnd < 0) break;
                int end = text.IndexOf("`", lineEnd + 1, StringComparison.Ordinal);
                if (end < 0) break;
                string inner = text.Substring(lineEnd + 1, end - (lineEnd + 1)).Trim();
                if (!string.IsNullOrEmpty(inner)) blocks.Add(inner);
                pos = end + 3;
            }
        }

        private static bool LooksLikeLisp(string code)
        {
            if (string.IsNullOrEmpty(code)) return false;
            string t = code.TrimStart();
            return t.StartsWith("(") || t.StartsWith("!)");
        }

        private static bool ParensBalanced(string code)
        {
            int bal = 0; bool inStr = false; bool esc = false;
            for (int i = 0; i < code.Length; i++)
            {
                char c = code[i];
                if (esc) { esc = false; continue; }
                if (c == '\\') { esc = true; continue; }
                if (c == '"') { inStr = !inStr; continue; }
                if (inStr) continue;
                if (c == ';') { while (i < code.Length && code[i] != '\n') i++; continue; }
                if (c == '(') bal++;
                else if (c == ')') bal--;
                if (bal < 0) return false;
            }
            return bal == 0 && !inStr;
        }

        private static string PreflightCheck(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return "empty";
            string t = code.Trim();
            if (t.Contains("<") && t.Contains(">")) return "contains placeholder <...>";
            if (t.Contains("...")) return "contains ellipsis ...";
            if (LooksLikeLisp(t) && !ParensBalanced(t)) return "LISP parentheses not balanced";
            // block obviously interactive/incomplete CAD command endings
            string upper = t.ToUpperInvariant();
            if (upper.EndsWith("\\") ) return "incomplete trailing \\";
            return null;
        }

        private static string ExecuteOnCad(string code)
        {
            string result = "";
            Exception err = null;
            Document doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return "\u65e0\u6d3b\u52a8\u6587\u6863";
            code = (code ?? "").Trim();
            if (string.IsNullOrEmpty(code)) return "";
            string bad = PreflightCheck(code);
            if (bad != null)
            {
                return "ERROR: \u81ea\u68c0\u672a\u901a\u8fc7(" + bad + ")\uff0c\u5df2\u53d6\u6d88\u6267\u884c\u3002";
            }
            ManualResetEventSlim done = new ManualResetEventSlim(false);
            try
            {
                doc.SendStringToExecute(code + "\n", true, false, false);
                result = "\u5df2\u53d1\u9001\u5230CAD\u6267\u884c: " + (code.Length > 120 ? code.Substring(0,120) + "..." : code);
                done.Set();
            }
            catch (Exception ex)
            {
                err = ex; done.Set();
            }
            done.Wait(2000);
            if (err != null) return "ERROR: " + err.Message;
            return result;
        }
    }

    // =====================================================================
    //  聊天面板
    // =====================================================================
    public class ChatPane : UserControl
    {
        [DllImport("user32.dll")]
        private static extern int SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);
        private const int WM_SETREDRAW = 0x000B;

        private OpenCodeClient _client;
        private JavaScriptSerializer _ser;

        private Label _status;
        private Label _portLabel;
        private Button _reconnect;
        private ComboBox _backend;
        private ComboBox _sessions;
        private Button _newSession;
        private RichTextBox _chat;
        private TextBox _input;
        private Button _send;
        private System.Windows.Forms.Timer _pollTimer;
        private ToolTip _tip;

        private bool _connected;
        private bool _busy;
        private bool _polling;
        private bool _suppressSessions;
        private int _pollErrors;
        private long _promptAt;
        private string _sessionId;
        private string _docKey;
        private string _lastSig;
        private string _lastEcho;

        private TextBox _codeBox;
        private TextBox _topicBox;
        private string _lastExecCode = "";
        private int _retryCount = 0;
        private const int MaxRetryCount = 2;
        private string _lastPrefix;
        private List<Dictionary<string, object>> _lastMessages;
        private List<ChatItem> _notes;
        private Dictionary<string, string> _sessionMap;
        private Font _boldFont;
        private Font _normalFont;
        private Font _headerFont;

        private Panel _infoPanel;
        private Button _infoHeader;
        private Button _infoCopy;
        private Label _infoBody;
        private RowStyle _infoRow;
        private System.Windows.Forms.Timer _infoTimer;
        private bool _infoOpen;
        private string _infoText = "";

        public ChatPane()
        {
            Dock = DockStyle.Fill;
            MinimumSize = new Size(360, 300);
            BackColor = Color.FromArgb(246, 247, 249);
            Font = new Font("Microsoft YaHei UI", 9F);
            _ser = new JavaScriptSerializer();
            _ser.MaxJsonLength = int.MaxValue;
            _lastMessages = new List<Dictionary<string, object>>();
            _notes = new List<ChatItem>();
            _sessionMap = new Dictionary<string, string>();
            _boldFont = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold);
            _normalFont = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Regular);
            _headerFont = new Font("Microsoft YaHei UI", 8F, FontStyle.Regular);
            _pollTimer = new System.Windows.Forms.Timer();
            _pollTimer.Interval = 900;
            _pollTimer.Tick += PollTimer_Tick;
            BuildUi();
            Load += ChatPane_Load;
            _docKey = GetDocKey();
            LoadSessionMap();
        }

        // ---------------------------------------------------------- UI
        private void BuildUi()
        {
            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 1;
            layout.RowCount = 6;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 130F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 4F));
            _infoOpen = true;
            _infoRow = new RowStyle(SizeType.Absolute, 110F);
            layout.RowStyles.Add(_infoRow);
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 62F));   // 对话框：聊天记录
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 110F));  // 发送框：我的问题
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 38F));   // 命令框：代码回复
            Controls.Add(layout);

            // ---- top
            Panel top = new Panel();
            top.Dock = DockStyle.Fill;
            top.Padding = new Padding(8, 5, 8, 4);
            layout.Controls.Add(top, 0, 0);

            _status = new Label();
            _status.AutoSize = false;
            _status.Location = new Point(8, 4);
            _status.Size = new Size(320, 18);
            _status.Font = new Font("Microsoft YaHei UI", 8.5F);
            _status.ForeColor = Color.DimGray;
            _status.Text = "● 未连接";
            top.Controls.Add(_status);

            _backend = new ComboBox();
            _backend.DropDownStyle = ComboBoxStyle.DropDownList;
            _backend.Location = new Point(8, 27);
            _backend.Size = new Size(120, 24);
            _backend.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            _backend.Items.AddRange(new object[] { "OpenCode" });
            _backend.SelectedIndex = 0;
            _backend.SelectedIndexChanged += Backend_Changed;
            top.Controls.Add(_backend);

            _sessions = new ComboBox();
            _sessions.DropDownStyle = ComboBoxStyle.DropDownList;
            _sessions.Location = new Point(132, 27);
            _sessions.Size = new Size(top.Width - 220, 24);
            _sessions.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _sessions.SelectedIndexChanged += Sessions_Changed;
            top.Controls.Add(_sessions);

            _portLabel = new Label();
            _portLabel.AutoSize = false;
            _portLabel.Location = new Point(8, 56);
            _portLabel.Size = new Size(320, 20);
            _portLabel.Font = new Font("Microsoft YaHei UI", 8.5F);
            _portLabel.ForeColor = Color.FromArgb(60, 60, 60);
            _portLabel.Text = "端口: 未连接";
            top.Controls.Add(_portLabel);

            _reconnect = new Button();
            _reconnect.Text = "重连";
            _reconnect.Size = new Size(64, 26);
            _reconnect.Location = new Point(8, 82);
            _reconnect.Click += Reconnect_Click;
            top.Controls.Add(_reconnect);

            _newSession = new Button();
            _newSession.Text = "新会话";
            _newSession.Size = new Size(72, 26);
            _newSession.Location = new Point(78, 82);
            _newSession.Click += NewSession_Click;
            top.Controls.Add(_newSession);




            // ---- quick buttons (reserved)
            FlowLayoutPanel quick = new FlowLayoutPanel();
            quick.Dock = DockStyle.Fill;
            quick.Padding = new Padding(5, 4, 5, 2);
            quick.WrapContents = true;
            quick.AutoScroll = true;
            layout.Controls.Add(quick, 0, 1);

            // ---- 图纸 / 图元信息（可折叠）
            _infoPanel = new Panel();
            _infoPanel.Dock = DockStyle.Fill;
            _infoPanel.BackColor = Color.FromArgb(236, 240, 245);
            layout.Controls.Add(_infoPanel, 0, 2);

            TableLayoutPanel infoLayout = new TableLayoutPanel();
            infoLayout.Dock = DockStyle.Fill;
            infoLayout.ColumnCount = 1;
            infoLayout.RowCount = 2;
            infoLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));
            infoLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            _infoPanel.Controls.Add(infoLayout);

            TableLayoutPanel infoHeader = new TableLayoutPanel();
            infoHeader.Dock = DockStyle.Fill;
            infoHeader.ColumnCount = 2;
            infoHeader.RowCount = 1;
            infoHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            infoHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 52F));
            infoHeader.Margin = new Padding(0);
            infoLayout.Controls.Add(infoHeader, 0, 0);

            _infoHeader = new Button();
            _infoHeader.Text = "图纸 / 图元信息";
            _infoHeader.TextAlign = ContentAlignment.MiddleLeft;
            _infoHeader.Dock = DockStyle.Fill;
            _infoHeader.FlatStyle = FlatStyle.Flat;
            _infoHeader.FlatAppearance.BorderSize = 0;
            _infoHeader.BackColor = Color.FromArgb(226, 232, 240);
            _infoHeader.Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold);
            _infoHeader.ForeColor = Color.FromArgb(50, 60, 75);
            _infoHeader.Padding = new Padding(6, 0, 0, 0);
            _infoHeader.Click += InfoHeader_Click;
            infoHeader.Controls.Add(_infoHeader, 0, 0);

            _infoCopy = new Button();
            _infoCopy.Text = "复制";
            _infoCopy.Dock = DockStyle.Fill;
            _infoCopy.FlatStyle = FlatStyle.Flat;
            _infoCopy.FlatAppearance.BorderSize = 0;
            _infoCopy.BackColor = Color.FromArgb(226, 232, 240);
            _infoCopy.Font = new Font("Microsoft YaHei UI", 8F);
            _infoCopy.Click += InfoCopy_Click;
            infoHeader.Controls.Add(_infoCopy, 1, 0);

            _infoBody = new Label();
            _infoBody.Dock = DockStyle.Fill;
            _infoBody.AutoSize = false;
            _infoBody.BackColor = Color.White;
            _infoBody.ForeColor = Color.FromArgb(45, 45, 45);
            _infoBody.Font = new Font("Consolas", 8.5F);
            _infoBody.Padding = new Padding(8, 4, 8, 4);
            _infoBody.Text = "图纸: -";
            _infoBody.Visible = true;
            infoLayout.Controls.Add(_infoBody, 0, 1);

            _infoTimer = new System.Windows.Forms.Timer();
            _infoTimer.Interval = 700;
            _infoTimer.Tick += InfoTimer_Tick;
            _infoTimer.Start();

            // ---- 对话框（聊天记录，只显示）
            // ---- ???? ----
            Panel chatPanel = new Panel();
            chatPanel.Dock = DockStyle.Fill;
            chatPanel.Padding = new Padding(8, 2, 8, 2);
            layout.Controls.Add(chatPanel, 0, 3);

            Button hintToggle = new Button();
            hintToggle.Text = "提示 ▲（点击折叠）";
            hintToggle.Dock = DockStyle.Top;
            hintToggle.Height = 24;
            hintToggle.FlatStyle = FlatStyle.Flat;
            hintToggle.FlatAppearance.BorderSize = 0;
            hintToggle.TextAlign = ContentAlignment.MiddleLeft;
            hintToggle.BackColor = Color.FromArgb(232, 236, 241);
            hintToggle.Font = new Font("Microsoft YaHei UI", 8F);

            TextBox chatHint = new TextBox();
            chatHint.Multiline = true;
            chatHint.ReadOnly = true;
            chatHint.ScrollBars = ScrollBars.Vertical;
            chatHint.BorderStyle = BorderStyle.FixedSingle;
            chatHint.WordWrap = true;
            chatHint.Text = "注意：本插件现将所有后端改为opencode，之前设计的Lm studio，ollama端口不再单独展示，所有本地模型以及云端模型可在opencode里面自行加载，运行本插件时请保持 OpenCode正常运行，可在opencode放大镜里找到本次cad对话，也可在本插件对话框选项（opencode右边）选择opencode已有对话，请在相应对话里面选择合适模型。";
            chatHint.Dock = DockStyle.Top;
            chatHint.Height = 72;
            chatHint.ForeColor = Color.DimGray;
            chatHint.Font = new Font("Microsoft YaHei UI", 8F);
            chatHint.BackColor = Color.FromArgb(245, 247, 250);

            hintToggle.Click += (s2, e2) => {
                chatHint.Visible = !chatHint.Visible;
                hintToggle.Text = chatHint.Visible ? "提示 ▲（点击折叠）" : "提示 ▼（点击展开）";
            };

            Label chatLabel = new Label();
            chatLabel.Text = "聊天记录";
            chatLabel.Dock = DockStyle.Top;
            chatLabel.Height = 20;
            chatLabel.Font = new Font("Microsoft YaHei UI", 8F, FontStyle.Bold);
            chatLabel.ForeColor = Color.FromArgb(60, 60, 60);

            _chat = new RichTextBox();
            _chat.Dock = DockStyle.Fill;
            _chat.ReadOnly = true;
            _chat.BorderStyle = BorderStyle.FixedSingle;
            _chat.BackColor = Color.White;
            _chat.ForeColor = Color.FromArgb(40, 40, 40);
            _chat.Font = _normalFont;
            _chat.HideSelection = false;
            _chat.DetectUrls = false;
            _chat.WordWrap = true;
            _chat.ScrollBars = RichTextBoxScrollBars.Vertical;

            chatPanel.Controls.Add(_chat);
            chatPanel.Controls.Add(chatLabel);
            chatPanel.Controls.Add(chatHint);
            chatPanel.Controls.Add(hintToggle);
            // Dock.Top: z-order 越靠后越先 dock（越靠上）
            chatPanel.Controls.SetChildIndex(_chat, 0);      // Fill
            chatPanel.Controls.SetChildIndex(chatLabel, 1);  // Top (below hint)
            chatPanel.Controls.SetChildIndex(chatHint, 2);   // Top
            chatPanel.Controls.SetChildIndex(hintToggle, 3); // Top (topmost)

            Panel topicPanel = new Panel();
            topicPanel.Dock = DockStyle.Fill;
            topicPanel.Padding = new Padding(8, 2, 8, 2);
            layout.Controls.Add(topicPanel, 0, 4);

            Label topicLabel = new Label();
            topicLabel.Text = "我的提问";
            topicLabel.Dock = DockStyle.Top;
            topicLabel.Height = 18;
            topicLabel.Font = new Font("Microsoft YaHei UI", 8F, FontStyle.Bold);
            topicLabel.ForeColor = Color.FromArgb(60, 60, 60);
            topicPanel.Controls.Add(topicLabel);

            _topicBox = new TextBox();
            _topicBox.Dock = DockStyle.Fill;
            _topicBox.Multiline = true;
            _topicBox.ReadOnly = true;
            _topicBox.ScrollBars = ScrollBars.Vertical;
            _topicBox.WordWrap = true;
            _topicBox.Font = new Font("Microsoft YaHei UI", 9F);
            _topicBox.BackColor = Color.FromArgb(250, 250, 245);
            topicPanel.Controls.Add(_topicBox);
            _topicBox.BringToFront();

            // ---- 命令框（代码回复，只显示）
            Panel codePanel = new Panel();
            codePanel.Dock = DockStyle.Fill;
            codePanel.Padding = new Padding(8, 2, 8, 2);
            layout.Controls.Add(codePanel, 0, 5);

            Label codeLabel = new Label();
            codeLabel.Text = "回复代码";
            codeLabel.Dock = DockStyle.Top;
            codeLabel.Height = 18;
            codeLabel.Font = new Font("Microsoft YaHei UI", 8F, FontStyle.Bold);
            codeLabel.ForeColor = Color.FromArgb(60, 60, 60);
            codePanel.Controls.Add(codeLabel);

            _codeBox = new TextBox();
            _codeBox.Dock = DockStyle.Fill;
            _codeBox.Multiline = true;
            _codeBox.ReadOnly = true;
            _codeBox.ScrollBars = ScrollBars.Both;
            _codeBox.WordWrap = false;
            _codeBox.Font = new Font("Consolas", 9F);
            _codeBox.BackColor = Color.FromArgb(250, 250, 250);
            codePanel.Controls.Add(_codeBox);
            _codeBox.BringToFront();

            // 保留隐藏输入控件（兼容内部逻辑，不显示）
            _input = new TextBox(); _input.Visible = false;
            _send = new Button(); _send.Visible = false; _send.Click += Send_Click;
            Controls.Add(_input);
            Controls.Add(_send);

            _tip = new ToolTip();
            _tip.SetToolTip(_sessions, "选择要接续的 OpenCode 会话");
        }



        private void AddCmdButton(FlowLayoutPanel panel, string text, string cmd)
        {
            Button b = new Button();
            b.Text = text;
            b.Size = new Size(72, 28);
            b.Margin = new Padding(3);
            b.Font = new Font("Microsoft YaHei UI", 8.5F);
            if (string.IsNullOrEmpty(cmd))
            {
                b.Enabled = false;
            }
            else
            {
                string c = cmd;
                b.Click += (s, e) => RunCadCommand(c);
            }
            panel.Controls.Add(b);
        }

        private void RunCadCommand(string cmd)
        {
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) return;
                doc.SendStringToExecute(cmd, true, false, true);
            }
            catch (Exception ex) { AddNote("???????" + ex.Message); }
        }


        // ---------------------------------------------------------- 图纸/图元信息
        private void InfoHeader_Click(object sender, EventArgs e)
        {
            _infoOpen = true;
            _infoBody.Visible = true;
            _infoHeader.Text = "图纸 / 图元信息";
            try { _infoRow.Height = 110F; } catch { }
            UpdateInfoBar();
        }

        private void InfoTimer_Tick(object sender, EventArgs e)
        {
            UpdateInfoBar();
        }

        private void InfoCopy_Click(object sender, EventArgs e)
        {
            try
            {
                if (!string.IsNullOrEmpty(_infoText)) Clipboard.SetText(_infoText);
            }
            catch { }
        }

        private static string ChineseType(string dxf)
        {
            switch ((dxf ?? "").ToUpperInvariant())
            {
                case "LINE": return "直线";
                case "LWPOLYLINE": return "多段线";
                case "POLYLINE": return "多段线";
                case "CIRCLE": return "圆";
                case "ARC": return "圆弧";
                case "TEXT": return "单行文字";
                case "MTEXT": return "多行文字";
                case "INSERT": return "块参照";
                case "DIMENSION": return "标注";
                case "HATCH": return "填充";
                case "ELLIPSE": return "椭圆";
                case "SPLINE": return "样条曲线";
                case "POINT": return "点";
                case "SOLID": return "实体";
                case "LEADER": return "引线";
                case "MULTILEADER": return "多重引线";
                case "MLINE": return "多线";
                case "3DFACE": return "三维面";
                case "REGION": return "面域";
                case "IMAGE": return "图像";
                case "WIPEOUT": return "遮罩";
                case "TABLE": return "表格";
                case "VIEWPORT": return "视口";
                default: return "";
            }
        }

        private void UpdateInfoBar()
        {
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null)
                {
                    _infoText = "图纸: (没有打开的图纸)";
                    _infoBody.Text = _infoText;
                    return;
                }
                string path = "";
                try { path = doc.Name ?? ""; } catch { }
                string name = path;
                try { name = Path.GetFileName(path); } catch { }
                if (string.IsNullOrEmpty(name)) name = "未命名";

                StringBuilder sb = new StringBuilder();
                sb.Append("图纸: ").Append(name);
                sb.Append("    路径: ").Append(string.IsNullOrEmpty(path) ? "-" : path);

                PromptSelectionResult psr = null;
                try { psr = doc.Editor.SelectImplied(); } catch { }
                int n = 0;
                if (psr != null && psr.Status == PromptStatus.OK && psr.Value != null)
                    n = psr.Value.Count;

                if (n == 0)
                {
                    sb.AppendLine();
                    sb.Append("选择: 无（在图中选中对象后，这里会显示图元名称）");
                }
                else
                {
                    sb.Append("    选择: ").Append(n).Append(" 个");
                    int shown = 0;
                    using (Transaction tr = doc.TransactionManager.StartTransaction())
                    {
                        foreach (SelectedObject so in psr.Value)
                        {
                            if (shown >= 3)
                            {
                                sb.AppendLine();
                                sb.Append("  …");
                                break;
                            }
                            Entity ent = null;
                            try { ent = tr.GetObject(so.ObjectId, OpenMode.ForRead) as Entity; } catch { }
                            if (ent == null) continue;
                            string dxf = "";
                            try { dxf = ent.GetRXClass().DxfName; } catch { }
                            string cn = ChineseType(dxf);
                            sb.AppendLine();
                            sb.Append("  · ").Append(string.IsNullOrEmpty(cn) ? dxf : cn + " (" + dxf + ")");
                            try { sb.Append("   句柄 ").Append(ent.Handle.ToString()); } catch { }
                            try { sb.Append("   图层 ").Append(ent.Layer); } catch { }
                            BlockReference br = ent as BlockReference;
                            if (br != null) { try { sb.Append("   块 ").Append(br.Name); } catch { } }
                            DBText dt = ent as DBText;
                            if (dt != null)
                            {
                                try
                                {
                                    string s = dt.TextString;
                                    if (!string.IsNullOrEmpty(s))
                                        sb.Append("   \"").Append(s.Length > 20 ? s.Substring(0, 20) + "…" : s).Append("\"");
                                }
                                catch { }
                            }
                            MText mt = ent as MText;
                            if (mt != null)
                            {
                                try
                                {
                                    string s = mt.Contents;
                                    if (!string.IsNullOrEmpty(s))
                                        sb.Append("   \"").Append(s.Length > 20 ? s.Substring(0, 20) + "…" : s).Append("\"");
                                }
                                catch { }
                            }
                            shown++;
                        }
                        tr.Commit();
                    }
                }
                _infoText = sb.ToString();
                _infoBody.Text = _infoText;
            }
            catch { }
        }

        // ---------------------------------------------------------- lifecycle
        private async void ChatPane_Load(object sender, EventArgs e)
        {
            await ConnectAsync();
        }

        public void OnDocumentActivated()
        {
            try
            {
                string key = GetDocKey();
                if (key == _docKey) return;
                _docKey = key;
                Task ignored = SwitchDocumentAsync();
            }
            catch (Exception ex) { AddNote("切换图纸失败：" + ex.Message); }
        }

        private async Task SwitchDocumentAsync()
        {
            if (!_connected) return;
            StopPolling();
            _sessionId = null;
            _lastSig = null;
            _lastEcho = null;
            _notes.Clear();
            _lastMessages.Clear();
            _chat.Clear();
            await LoadSessionsAsync();
            await EnsureSessionAsync();
        }

        private async void Reconnect_Click(object sender, EventArgs e)
        {
            await ConnectAsync();
        }

        private async void NewSession_Click(object sender, EventArgs e)
        {
            try
            {
                await CreateNewSessionAsync();
            }
            catch (Exception ex) { AddNote("新建会话失败：" + ex.Message); }
        }

        private async void Send_Click(object sender, EventArgs e)
        {
            await SendCurrentAsync();
        }


        private void Input_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter && !e.Shift)
            {
                e.SuppressKeyPress = true;
                SendCurrentAsync();
            }
        }



        // ---------------------------------------------------------- connect
        private async Task ConnectAsync()
        {
            if (_busy) return;
            BackendMode backend = BackendMode.OpenCode;
            SetStatus(backend == BackendMode.OpenCode ? "连接中... (OpenCode)" : "连接中... (LM Studio)", Color.DarkOrange);
            try
            {
                StopPolling();
                if (_client != null) _client.Dispose();
                _client = new OpenCodeClient();
                await _client.DiscoverAsync(backend);
                _connected = true;
                try { if (_portLabel != null) _portLabel.Text = "端口: " + (_client.Backend == BackendMode.OpenCode ? "http://127.0.0.1:" : "http://127.0.0.1:") + _client.Port.ToString(); } catch { }
                SetStatus("✓ 已连接 " + _client.Version + "  :" + _client.Port, Color.SeaGreen);
                await LoadModelsAsync();
                await LoadSessionsAsync();
                await EnsureSessionAsync();
            }
            catch (Exception ex)
            {
                _connected = false;
                try { if (_portLabel != null) _portLabel.Text = "端口: 未连接"; } catch { }
                SetStatus("✗ 未连接", Color.Firebrick);
                AddNote("连接失败：" + ex.Message + "\n请先确认所选后端已启动，再点“连接”。");
            }
        }

        private void SetStatus(string text, Color color)
        {
            try
            {
                if (InvokeRequired) { BeginInvoke(new Action<string, Color>(SetStatus), text, color); return; }
                _status.Text = text;
                _status.ForeColor = color;
            }
            catch { }
        }

        // ---------------------------------------------------------- models / sessions
        private async Task LoadModelsAsync()
        {
            try { await _client.ListModelsAsync(); } catch { }
        }

        private async Task LoadSessionsAsync()
        {
            List<SessionItem> sessions = await _client.ListSessionsAsync();
            _suppressSessions = true;
            try
            {
                _sessions.Items.Clear();
                foreach (SessionItem s in sessions) _sessions.Items.Add(s);
            }
            finally { _suppressSessions = false; }
        }

        private SessionItem FindSessionInCombo(string id)
        {
            foreach (object o in _sessions.Items)
            {
                SessionItem s = o as SessionItem;
                if (s != null && s.Id == id) return s;
            }
            return null;
        }

        private async void Sessions_Changed(object sender, EventArgs e)
        {
            if (_suppressSessions) return;
            SessionItem s = _sessions.SelectedItem as SessionItem;
            if (s == null || s.Id == _sessionId) return;
            await UseSessionAsync(s, true);
        }

        private async void Backend_Changed(object sender, EventArgs e)
        {
            // 切换后端时自动重连并刷新模型列表
            try
            {
                if (_busy) return;
                _connected = false;
                _sessionId = null;
                // 切后端时清掉当前文档的会话映射，避免 LM 本地会话ID被带到 OpenCode
                try { if (!string.IsNullOrEmpty(_docKey) && _sessionMap != null) { _sessionMap.Remove(_docKey); SaveSessionMap(); } } catch { }
                _sessions.Items.Clear();
                await ConnectAsync();
            }
            catch (Exception ex) { AddNote("切换后端失败：" + ex.Message); }
        }

        private async Task EnsureSessionAsync()
        {
            if (!_connected) return;
            _docKey = GetDocKey();
            if (string.IsNullOrEmpty(GetDocPath()))
            {
                SetStatus("● 请先打开图纸", Color.DarkOrange);
                AddNote("当前没有打开的图纸。请先新建或打开一张 DWG，再开始对话。");
                return;
            }
            string saved = null;
            if (_sessionMap.TryGetValue(_docKey, out saved) && !string.IsNullOrEmpty(saved))
            {
                // OpenCode模式下不要复用本地LM假会话ID
                bool badForBackend = (_client != null && _client.Backend == BackendMode.OpenCode && saved.StartsWith("local-", StringComparison.OrdinalIgnoreCase));
                SessionItem s = badForBackend ? null : FindSessionInCombo(saved);
                if (s == null && !badForBackend)
                {
                    try
                    {
                        SessionInfo info = await _client.GetSessionAsync(saved);
                        if (!string.IsNullOrEmpty(info.Id) && !( _client.Backend == BackendMode.OpenCode && info.Id.StartsWith("local-", StringComparison.OrdinalIgnoreCase)))
                        {
                            s = new SessionItem();
                            s.Id = info.Id;
                            s.Title = info.Title;
                            s.Dir = "";
                            _suppressSessions = true;
                            _sessions.Items.Insert(0, s);
                            _suppressSessions = false;
                        }
                    }
                    catch { s = null; }
                }
                if (s != null)
                {
                    await UseSessionAsync(s, false);
                    return;
                }
            }
            await CreateNewSessionAsync();
        }

        private async Task CreateNewSessionAsync()
        {
            if (!_connected) return;
            if (string.IsNullOrEmpty(GetDocPath()))
            {
                SetStatus("● 请先打开图纸", Color.DarkOrange);
                AddNote("当前没有打开的图纸，无法创建 CAD 会话。请先新建或打开一张 DWG。");
                return;
            }
            StopPolling();
            string dir = GetWorkDir();
            string title = "CAD · " + GetDocDisplayName();
            ModelItem m = null;
            SessionItem s = await _client.CreateSessionAsync(dir, title, m);
            _suppressSessions = true;
            _sessions.Items.Insert(0, s);
            _sessions.SelectedItem = s;
            _suppressSessions = false;
            _sessionMap[_docKey] = s.Id;
            SaveSessionMap();
            _sessionId = s.Id;
            _lastSig = null;
            _notes.Clear();
            _lastMessages.Clear();
            _chat.Clear();
            _busy = false;
            _send.Enabled = true;
            SetStatus("● 就绪 · " + s.Title, Color.SeaGreen);
            AddNote("已新建会话：" + s.Title + "\n模型：" + (m != null ? m.Name : "默认") + "\n图纸：" + GetDocPath());
        }

        private async Task UseSessionAsync(SessionItem s, bool saveMapping)
        {
            StopPolling();
            _sessionId = s.Id;
            if (saveMapping)
            {
                _sessionMap[_docKey] = s.Id;
                SaveSessionMap();
            }
            _notes.Clear();
            _lastMessages.Clear();
            _lastSig = null;
            _chat.Clear();
            _suppressSessions = true;
            _sessions.SelectedItem = s;
            _suppressSessions = false;
            SetStatus("● 已连接 · " + s.Title, Color.SeaGreen);
            try
            {
                SessionInfo info = await _client.GetSessionAsync(s.Id);
                List<Dictionary<string, object>> msgs = await _client.ListMessagesAsync(s.Id, 60);
                _lastMessages = msgs;
                RenderMessages(msgs, true);
                if (info.Busy > 0 && info.Busy >= info.Idle)
                {
                    _busy = true;
                    _send.Enabled = false;
                    _promptAt = NowMs();
                    _pollTimer.Start();
                    SetStatus("● 会话运行中…", Color.DarkOrange);
                }
            }
            catch (Exception ex) { AddNote("读取会话失败：" + ex.Message); }
        }

        // ---------------------------------------------------------- send / poll
        internal async Task SubmitPromptAsync(string text)
        {
            if (text == null) return;
            text = text.Trim();
            if (text.Length == 0) return;
            bool isRetryFeedback = text.StartsWith("上一次你返回的代码没有生成正确结果");
            if (!isRetryFeedback)
            {
                OpenCodeClient.LastUserPrompt = text;
                _retryCount = 0;
                try { if (_topicBox != null) _topicBox.Text = text; } catch { }
            }
            _input.Text = text;
            await SendCurrentAsync();
        }

        private async Task SendCurrentAsync()
        {
            if (_busy) return;
            string text = _input.Text.Trim();
            if (text.Length == 0) return;
            if (!_connected || _client == null)
            {
                AddNote("未连接 OpenCode。请先打开 OpenCode 桌面端，再点“重连”。");
                return;
            }
            if (string.IsNullOrEmpty(_sessionId))
            {
                try { await EnsureSessionAsync(); }
                catch (Exception ex) { AddNote("创建会话失败：" + ex.Message); return; }
                if (string.IsNullOrEmpty(_sessionId)) return;
            }
            _busy = true;
            _send.Enabled = false;
            _input.Clear();
            SetStatus("● 运行中…", Color.DarkOrange);
            try
            {
                _promptAt = NowMs();
                _lastPrefix = BuildPrefix();
                await _client.SendPromptAsync(_sessionId, _lastPrefix + text);
                _notes.Clear();
                _pollErrors = 0;
                _pollTimer.Start();
            }
            catch (Exception ex)
            {
                _busy = false;
                _send.Enabled = true;
                SetStatus("● 发送失败", Color.Firebrick);
                AddNote("发送失败：" + ex.Message);
            }
        }

        private string BuildPrefix()
        {
            string path = GetDocPath();
            if (string.IsNullOrEmpty(path)) path = "\u672a\u547d\u540d\u56fe\u7eb8";
            return "[CAD\u4e0a\u4e0b\u6587]\u5f53\u524d\u56fe\u7eb8: " + path + "\n"
                 + "\u4f60\u662f AICAD\uff0c\u8fd0\u884c\u5728 AutoCAD \u5185\u90e8\u3002\u7528\u6237\u8f93\u5165\u81ea\u7136\u8bed\u8a00\u540e\uff0c\u4f60\u5fc5\u987b\u76f4\u63a5\u8fd4\u56de\u53ef\u6267\u884c\u7ed3\u679c\u3002\n"
                 + "\u89c4\u5219\uff1a\n"
                 + "1. \u53ea\u8f93\u51fa ```cad ... ``` \u6216 ```lisp ... ``` \u4ee3\u7801\u5757\uff0c\u4e0d\u8981\u624b\u5de5\u6b65\u9aa4\u3001\u4e0d\u8981\u89e3\u91ca\u3002\n"
                 + "2. \u547d\u4ee4\u5fc5\u987b\u5b8c\u6574\u53ef\u76f4\u63a5\u6267\u884c\uff0c\u7981\u6b62\u4ea4\u4e92\u5f0f\u7559\u7a7a\uff08\u5982\u7b49\u5f85\u7528\u6237\u9009\u70b9/\u8f93\u5165\uff09\u3002\n"
                 + "3. \u7f3a\u7701\u53c2\u6570\u81ea\u884c\u5408\u7406\u5047\u8bbe\uff1a\u5355\u4f4dmm\uff0c\u57fa\u70b9 0,0\uff0c\u76f4\u5f84/\u534a\u5f84\u6309\u7528\u6237\u8bf4\u660e\u3002\n"
                 + "4. \u80fd\u7528\u4e00\u6761\u6216\u51e0\u6761 CAD \u547d\u4ee4\u5b8c\u6210\u5c31\u7528 cad \u5757\uff1b\u9700\u8981\u8ba1\u7b97/\u6279\u91cf\u65f6\u7528 lisp \u5757\u3002\n"
                 + "\u7528\u6237:\n";
        }

        private string StripPrefix(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string t = text;

            // 去掉历史包装的上下文前缀
            if (t.StartsWith("[CAD\u4e0a\u4e0b\u6587]") || t.StartsWith("\u3010CAD \u4e0a\u4e0b\u6587\u3011"))
            {
                int i = t.IndexOf("\u7528\u6237:\n", StringComparison.Ordinal);
                if (i >= 0) t = t.Substring(i + ("\u7528\u6237:\n").Length);
                else
                {
                    i = t.IndexOf("\u7528\u6237:", StringComparison.Ordinal);
                    if (i >= 0) t = t.Substring(i + "\u7528\u6237:".Length);
                }
            }

            // 去掉旧版自动追加的 AICAD 规则尾巴
            int rule = t.IndexOf("\n\n(AICAD:", StringComparison.Ordinal);
            if (rule >= 0) t = t.Substring(0, rule);
            rule = t.IndexOf("\n\n（AICAD：", StringComparison.Ordinal);
            if (rule >= 0) t = t.Substring(0, rule);

            // 去掉单独残留的规则行
            string[] lines = t.Replace("\r", "").Split('\n');
            List<string> kept = new List<string>();
            foreach (string line in lines)
            {
                string s = (line ?? "").Trim();
                if (s.StartsWith("(AICAD:", StringComparison.Ordinal) && s.EndsWith(")", StringComparison.Ordinal)) continue;
                if (s.StartsWith("（AICAD：", StringComparison.Ordinal) && s.EndsWith("）", StringComparison.Ordinal)) continue;
                kept.Add(line);
            }
            t = string.Join("\n", kept.ToArray()).Trim();
            return t;
        }

        private async void PollTimer_Tick(object sender, EventArgs e)
        {
            if (_polling) return;
            if (!_connected || _client == null || string.IsNullOrEmpty(_sessionId)) { _pollTimer.Stop(); return; }
            _polling = true;
            try
            {
                List<Dictionary<string, object>> msgs = await _client.ListMessagesAsync(_sessionId, 80);
                _lastMessages = msgs;
                RenderMessages(msgs, false);
                SessionInfo info = await _client.GetSessionAsync(_sessionId);
                bool done = info.Idle > 0 && info.Idle >= _promptAt;
                if (!done) done = HasIdleAfter(msgs, _promptAt);
                if (done)
                {
                    StopPolling();
                    _busy = false;
                    _send.Enabled = true;
                    if (info.Outcome == "failed")
                    {
                        SetStatus("● 运行失败", Color.Firebrick);
                        AddNote("本轮运行失败，可以看上面的输出或重试。");
                    }
                    else
                    {
                        SetStatus("● 就绪", Color.SeaGreen);
                    }
                }
                else if (NowMs() - _promptAt > 15L * 60L * 1000L)
                {
                    StopPolling();
                    _busy = false;
                    _send.Enabled = true;
                    SetStatus("● 超时", Color.Firebrick);
                    AddNote("等待超过 15 分钟，已停止刷新。可以点“停止”中断。");
                }
                _pollErrors = 0;
            }
            catch (Exception ex)
            {
                _pollErrors++;
                if (_pollErrors >= 3)
                {
                    StopPolling();
                    _busy = false;
                    _send.Enabled = true;
                    SetStatus("● 刷新失败", Color.Firebrick);
                    AddNote("读取消息失败：" + ex.Message);
                }
            }
            finally { _polling = false; }
        }

        private void StopPolling()
        {
            try { _pollTimer.Stop(); } catch { }
        }

        private static bool HasIdleAfter(List<Dictionary<string, object>> msgs, long t)
        {
            foreach (Dictionary<string, object> m in msgs)
            {
                if (OpenCodeClient.S(m, "type") == "idle")
                {
                    if (OpenCodeClient.L(OpenCodeClient.D(m, "time"), "created") >= t) return true;
                }
            }
            return false;
        }

        // ---------------------------------------------------------- render
        private void EchoToCommandLine(string text)
        {
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) return;
                string msg = "\n[AICAD] " + (text ?? "").Replace("\r", "").Trim() + "\n";
                doc.Editor.WriteMessage(msg);
            }
            catch { }
        }

        private static long GetMsgTime(Dictionary<string, object> m)
        {
            if (m == null) return 0;
            try
            {
                object t = null;
                if (m.ContainsKey("time")) t = m["time"];
                if (t == null && m.ContainsKey("info"))
                {
                    Dictionary<string, object> info = m["info"] as Dictionary<string, object>;
                    if (info != null && info.ContainsKey("time")) t = info["time"];
                }
                if (t == null && m.ContainsKey("created")) return ToLong(m["created"]);

                Dictionary<string, object> td = t as Dictionary<string, object>;
                if (td != null)
                {
                    if (td.ContainsKey("created")) return ToLong(td["created"]);
                    if (td.ContainsKey("start")) return ToLong(td["start"]);
                    if (td.ContainsKey("end")) return ToLong(td["end"]);
                    if (td.ContainsKey("completed")) return ToLong(td["completed"]);
                }

                long v = ToLong(t);
                if (v > 0) return v;
            }
            catch { }
            return 0;
        }

        private static long ToLong(object o)
        {
            try
            {
                if (o == null) return 0;
                if (o is long) return (long)o;
                if (o is int) return (int)o;
                if (o is double) return (long)(double)o;
                if (o is float) return (long)(float)o;
                if (o is decimal) return (long)(decimal)o;
                long r;
                if (long.TryParse(Convert.ToString(o, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out r)) return r;
                double d;
                if (double.TryParse(Convert.ToString(o, CultureInfo.InvariantCulture), NumberStyles.Any, CultureInfo.InvariantCulture, out d)) return (long)d;
            }
            catch { }
            return 0;
        }

        private void RenderMessages(List<Dictionary<string, object>> msgs, bool force)
        {
            try
            {
                string lc = OpenCodeClient.LastExecutedCode ?? "";
                if (lc != _lastExecCode)
                {
                    _lastExecCode = lc;
                    if (_codeBox != null) _codeBox.Text = lc;
                }
            }
            catch { }
            List<Dictionary<string, object>> ordered = msgs != null ? new List<Dictionary<string, object>>(msgs) : new List<Dictionary<string, object>>();
            try
            {
                // 稳定排序：按消息时间升序（旧在上、新在下）；时间缺失时保持原始顺序，避免显示倒序
                ordered = ordered
                    .Select((m, idx) => new { M = m, Idx = idx, T = GetMsgTime(m) })
                    .OrderBy(x => x.T).ThenBy(x => x.Idx)
                    .Select(x => x.M).ToList();
            }
            catch { }
            List<ChatItem> items = new List<ChatItem>();
            foreach (Dictionary<string, object> m in ordered)
            {
                string type = OpenCodeClient.S(m, "type");
                if (type == "user")
                {
                    string t = StripPrefix(OpenCodeClient.S(m, "text"));
                    if (!string.IsNullOrEmpty(t)) items.Add(new ChatItem("你", t, Color.FromArgb(30, 90, 170), true));
                }
                else if (type == "assistant")
                {
                    object[] content = OpenCodeClient.AsArr(m.ContainsKey("content") ? m["content"] : null);
                    StringBuilder acc = new StringBuilder();
                    if (content != null)
                    {
                        foreach (object o in content)
                        {
                            Dictionary<string, object> c = OpenCodeClient.AsDict(o);
                            if (c == null) continue;
                            string ct = OpenCodeClient.S(c, "type");
                            if (ct == "text")
                            {
                                acc.Append(OpenCodeClient.S(c, "text"));
                            }
                            else if (ct == "tool")
                            {
                                string name = OpenCodeClient.S(c, "name");
                                Dictionary<string, object> st = OpenCodeClient.D(c, "state");
                                string status = st != null ? OpenCodeClient.S(st, "status") : "";
                                items.Add(new ChatItem("工具", name + (status.Length > 0 ? " · " + status : ""),
                                    Color.FromArgb(120, 80, 190), false));
                            }
                            else if (false && ct == "reasoning")
                            {
                                string rt = OpenCodeClient.S(c, "text");
                                if (rt.Length > 0) items.Add(new ChatItem("思考", rt, Color.Gray, false));
                            }
                        }
                    }
                    if (acc.ToString().Trim().Length > 0)
                        items.Add(new ChatItem("AI", acc.ToString(), Color.FromArgb(25, 25, 25), true));
                }
                else if (type == "shell" || type == "system")
                {
                    string t = OpenCodeClient.S(m, "text");
                    if (!string.IsNullOrEmpty(t)) items.Add(new ChatItem("系统", t, Color.DimGray, false));
                }
            }
            foreach (ChatItem n in _notes) items.Add(n);

            StringBuilder sig = new StringBuilder();
            foreach (ChatItem it in items)
            {
                sig.Append(it.Role).Append('|').Append(it.Text.Length).Append('|');
                if (it.Text.Length > 0) sig.Append(it.Text.Substring(0, Math.Min(24, it.Text.Length)));
                sig.Append(';');
            }
            string s = sig.ToString();
            if (!force && s == _lastSig) return;
            _lastSig = s;


            bool atBottom = IsAtBottom();
            IntPtr h = _chat.Handle;
            SendMessage(h, WM_SETREDRAW, 0, 0);
            _chat.SuspendLayout();
            try
            {
                _chat.Clear();
                foreach (ChatItem it in items)
                {
                    _chat.SelectionStart = _chat.TextLength;
                    _chat.SelectionColor = it.Color;
                    _chat.SelectionFont = _boldFont;
                    _chat.AppendText(it.Role + "\n");
                    _chat.SelectionFont = _normalFont;
                    _chat.SelectionColor = it.Color == Color.Gray ? Color.Gray : Color.FromArgb(40, 40, 40);
                    _chat.AppendText(Trim(it.Text, 12000) + "\n\n");
                }
                if (atBottom)
                {
                    _chat.SelectionStart = _chat.TextLength;
                    _chat.ScrollToCaret();
                }
            }
            finally
            {
                _chat.ResumeLayout();
                SendMessage(h, WM_SETREDRAW, 1, 0);
                _chat.Invalidate();
            }
        }

        private bool IsAtBottom()
        {
            try
            {
                return _chat.TextLength == 0 || _chat.SelectionStart >= _chat.TextLength - 2;
            }
            catch { return true; }
        }

        private void AddNote(string text)
        {
            if (_notes.Count > 0 && _notes[_notes.Count - 1].Text == text) return;
            _notes.Add(new ChatItem("\u63d0\u793a", text, Color.Firebrick, false));
            try { RenderMessages(_lastMessages, true); }
            catch { }
        }

        private static string Trim(string s, int n)
        {
            if (s == null) return "";
            return s.Length <= n ? s : s.Substring(0, n) + "…";
        }

        // ---------------------------------------------------------- helpers
        private static long NowMs()
        {
            return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        }

        private static string GetDocKey()
        {
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) return "未命名";
                string n = doc.Name;
                return string.IsNullOrEmpty(n) ? "未命名" : n;
            }
            catch { return "未命名"; }
        }

        private static string GetDocPath()
        {
            try
            {
                Document doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null) return "";
                return doc.Name ?? "";
            }
            catch { return ""; }
        }

        private static string GetDocDisplayName()
        {
            string p = GetDocPath();
            if (string.IsNullOrEmpty(p)) return "未命名图纸";
            try { return Path.GetFileName(p); } catch { return p; }
        }

        private static string GetWorkDir()
        {
            string p = GetDocPath();
            try
            {
                if (!string.IsNullOrEmpty(p) && File.Exists(p))
                {
                    string d = Path.GetDirectoryName(p);
                    if (!string.IsNullOrEmpty(d) && Directory.Exists(d)) return d;
                }
            }
            catch { }
            return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }

        private static string MapPath()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AICAD");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            return Path.Combine(dir, "panel_sessions.json");
        }

        private void LoadSessionMap()
        {
            try
            {
                string p = MapPath();
                if (!File.Exists(p)) return;
                Dictionary<string, object> d = _ser.DeserializeObject(File.ReadAllText(p, Encoding.UTF8)) as Dictionary<string, object>;
                if (d == null) return;
                foreach (KeyValuePair<string, object> kv in d)
                {
                    string v = Convert.ToString(kv.Value);
                    if (!string.IsNullOrEmpty(v)) _sessionMap[kv.Key] = v;
                }
            }
            catch { }
        }

        private void SaveSessionMap()
        {
            try
            {
                Dictionary<string, object> d = new Dictionary<string, object>();
                foreach (KeyValuePair<string, string> kv in _sessionMap) d[kv.Key] = kv.Value;
                File.WriteAllText(MapPath(), _ser.Serialize(d), Encoding.UTF8);
            }
            catch { }
        }
    }

    // =====================================================================
    //  图纸列表对话框（查看 / 切换 / 复制图纸名称）
    // =====================================================================
    internal class DocListDialog : Form
    {
        private ListView _list;
        private Label _info;
        private Button _activate;
        private Button _copy;
        private Button _refresh;

        public DocListDialog()
        {
            Text = "图纸列表";
            Size = new Size(720, 440);
            MinimumSize = new Size(540, 320);
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            Font = new Font("Microsoft YaHei UI", 9F);
            BackColor = Color.FromArgb(246, 247, 249);

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.ColumnCount = 1;
            layout.RowCount = 3;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50F));
            Controls.Add(layout);

            _info = new Label();
            _info.Dock = DockStyle.Fill;
            _info.Padding = new Padding(10, 8, 10, 0);
            _info.ForeColor = Color.DimGray;
            _info.Text = "正在读取…";
            layout.Controls.Add(_info, 0, 0);

            _list = new ListView();
            _list.Dock = DockStyle.Fill;
            _list.View = View.Details;
            _list.FullRowSelect = true;
            _list.MultiSelect = false;
            _list.GridLines = true;
            _list.HideSelection = false;
            _list.Columns.Add("图纸名称", 220);
            _list.Columns.Add("完整路径", 400);
            _list.Columns.Add("状态", 70);
            _list.DoubleClick += Activate_Click;
            _list.SelectedIndexChanged += Selection_Changed;
            layout.Controls.Add(_list, 0, 1);

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.Dock = DockStyle.Fill;
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.Padding = new Padding(8, 8, 8, 8);
            layout.Controls.Add(buttons, 0, 2);

            Button close = MakeButton("关闭", 80);
            close.Click += delegate { Close(); };
            buttons.Controls.Add(close);

            _activate = MakeButton("切换过去", 100);
            _activate.Click += Activate_Click;
            buttons.Controls.Add(_activate);

            _copy = MakeButton("复制名称", 100);
            _copy.Click += Copy_Click;
            buttons.Controls.Add(_copy);

            _refresh = MakeButton("刷新", 80);
            _refresh.Click += delegate { Fill(); };
            buttons.Controls.Add(_refresh);

            Fill();
        }

        private Button MakeButton(string text, int width)
        {
            Button b = new Button();
            b.Text = text;
            b.Size = new Size(width, 28);
            b.Margin = new Padding(4, 0, 4, 0);
            return b;
        }

        private void Fill()
        {
            _list.BeginUpdate();
            try
            {
                _list.Items.Clear();
                DocumentCollection dm = AcadApp.DocumentManager;
                Document active = null;
                try { active = dm.MdiActiveDocument; } catch { }
                ListViewItem sel = null;
                foreach (Document d in dm)
                {
                    string full = "";
                    try { full = d.Database.Filename; } catch { }
                    if (string.IsNullOrEmpty(full)) { try { full = d.Name; } catch { } }
                    string name = full;
                    try { name = Path.GetFileName(full); } catch { }
                    if (string.IsNullOrEmpty(name)) name = "未命名";
                    ListViewItem it = new ListViewItem(name);
                    it.SubItems.Add(full);
                    bool isActive = (active != null && object.ReferenceEquals(d, active));
                    it.SubItems.Add(isActive ? "当前" : "");
                    it.Tag = d;
                    _list.Items.Add(it);
                    if (isActive) sel = it;
                }
                if (sel != null)
                {
                    sel.Selected = true;
                    sel.EnsureVisible();
                }
                _info.Text = "共 " + _list.Items.Count + " 张图纸。双击行或点“切换过去”；点“复制名称”可把完整路径复制到聊天框。";
            }
            finally
            {
                _list.EndUpdate();
                UpdateButtons();
            }
        }

        private void UpdateButtons()
        {
            bool has = _list.SelectedItems.Count > 0;
            _activate.Enabled = has;
            _copy.Enabled = has;
        }

        private void Selection_Changed(object sender, EventArgs e)
        {
            UpdateButtons();
        }

        private Document SelectedDoc()
        {
            if (_list.SelectedItems.Count == 0) return null;
            return _list.SelectedItems[0].Tag as Document;
        }

        private void Activate_Click(object sender, EventArgs e)
        {
            Document d = SelectedDoc();
            if (d == null) return;
            try
            {
                AcadApp.DocumentManager.MdiActiveDocument = d;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "切换图纸失败：" + ex.Message + "\n请先结束当前命令再试。", "AICAD");
            }
        }

        private void Copy_Click(object sender, EventArgs e)
        {
            Document d = SelectedDoc();
            if (d == null) return;
            string full = "";
            try { full = d.Database.Filename; } catch { }
            if (string.IsNullOrEmpty(full)) { try { full = d.Name; } catch { } }
            try
            {
                Clipboard.SetText(full);
                _info.Text = "已复制：" + full;
            }
            catch (Exception ex)
            {
                _info.Text = "复制失败：" + ex.Message;
            }
        }
    }
}
