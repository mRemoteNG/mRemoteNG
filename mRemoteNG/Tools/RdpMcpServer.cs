using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.ComponentModel;
using System.Text.Json;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using mRemoteNG.App;
using mRemoteNG.Connection;
using mRemoteNG.Connection.Protocol;
using mRemoteNG.Connection.Protocol.RDP;
using mRemoteNG.Container;
using mRemoteNG.Messages;
using mRemoteNG.Tree.Root;
using mRemoteNG.PluginContracts;
using mRemoteNG.Properties;
using mRemoteNG.UI.Forms;

namespace mRemoteNG.Tools
{
    /// <summary>
    /// A Model Context Protocol server that lets an AI agent (Claude Code, ...) see and drive the RDP
    /// sessions open in mRemoteNG: screenshots, mouse and keyboard, with nothing installed on the remote machine.
    /// </summary>
    /// <remarks>
    /// Off unless turned on in Options > AI agents (MCP). Listens on localhost only, every request must carry
    /// "Authorization: Bearer &lt;token&gt;", and the agent only sees connections whose "AI access" property is Yes
    /// (<see cref="IsAllowed"/>): whoever holds the token can type into those sessions.
    /// Transport: MCP "Streamable HTTP", answering each POST with plain JSON (no SSE stream, no sessions).
    /// Passwords never reach the agent: connections open with the credentials stored in mRemoteNG.
    /// </remarks>
    [SupportedOSPlatform("windows")]
    internal static class RdpMcpServer
    {
        private static HttpListener _listener;
        private static byte[] _token;

        /// <summary>The connection property that lets the agent use a connection (see <see cref="IsAllowed"/>).</summary>
        internal static readonly ConnectionPropertyDefinition AccessProperty = new()
        {
            Key = "McpAiAccess",
            Category = "AI agents (MCP)",
            DisplayName = "AI access",
            Description = "Yes: AI agents connected to mRemoteNG's MCP server (Options > AI agents (MCP)) can see and control this RDP session. " +
                          "Not set: same as the folder above it. No folder set: No.",
            PropertyType = PluginPropertyType.Boolean,
            SupportedProtocols = [PluginProtocolIds.Rdp],
        };

        /// <summary>Set on the connection, else on the nearest folder above it that has it; nowhere means no.</summary>
        internal static bool IsAllowed(ConnectionInfo info)
        {
            for (ConnectionInfo node = info; node != null; node = node.Parent)
                if (node.TryGetPluginProperty(AccessProperty.Key, out string value))
                    return bool.TryParse(value, out bool allowed) && allowed;
            return false;
        }

        internal static string Status { get; private set; } = "Stopped.";

        internal static string NewToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        /// <summary>Stops the server, then starts it again if Options > AI agents (MCP) has it enabled.</summary>
        internal static void Restart()
        {
            _listener?.Close();
            _listener = null;
            Status = "Stopped.";

            OptionsMcpPage settings = OptionsMcpPage.Default;
            if (!settings.Enabled) return;
            if (string.IsNullOrEmpty(settings.Token) || settings.Token.Length < 16)
            {
                Status = "Not started: the token must be at least 16 characters.";
                return;
            }

            HttpListener listener = new();
            try
            {
                _token = Encoding.UTF8.GetBytes("Bearer " + settings.Token);
                // ponytail: "localhost" needs no admin URL reservation, and http.sys only accepts loopback for it.
                listener.Prefixes.Add($"http://localhost:{settings.Port}/");
                listener.Start();
            }
            catch (Exception ex)
            {
                Status = $"Not started: {ex.Message}";
                Runtime.MessageCollector.AddExceptionStackTrace("MCP server failed to start", ex);
                return;
            }

            _listener = listener;
            Status = $"Listening on http://localhost:{settings.Port}/mcp";
            Runtime.MessageCollector.AddMessage(MessageClass.InformationMsg, "MCP server: " + Status, true);
            _ = Task.Run(() => AcceptLoopAsync(listener));
        }

        private static async Task AcceptLoopAsync(HttpListener listener)
        {
            while (listener.IsListening)
            {
                HttpListenerContext context;
                try { context = await listener.GetContextAsync(); }
                catch { return; }
                _ = Task.Run(() => HandleAsync(context));
            }
        }

        #region HTTP / JSON-RPC

        private static async Task HandleAsync(HttpListenerContext context)
        {
            HttpListenerResponse response = context.Response;
            try
            {
                HttpListenerRequest request = context.Request;
                // A web page can't reach us with the token, but refuse browsers outright (DNS rebinding).
                string origin = request.Headers["Origin"];
                if (origin != null && !(Uri.TryCreate(origin, UriKind.Absolute, out Uri o) && o.IsLoopback))
                {
                    response.StatusCode = 403;
                    return;
                }

                byte[] auth = Encoding.UTF8.GetBytes(request.Headers["Authorization"] ?? "");
                if (!CryptographicOperations.FixedTimeEquals(auth, _token))
                {
                    response.StatusCode = 401;
                    return;
                }

                if (request.HttpMethod != "POST")
                {
                    response.StatusCode = 405; // no server-initiated SSE stream
                    return;
                }

                JsonNode message;
                using (StreamReader reader = new(request.InputStream, Encoding.UTF8))
                    message = JsonNode.Parse(await reader.ReadToEndAsync());

                JsonNode id = message?["id"];
                if (id == null)
                {
                    response.StatusCode = 202; // notification or response: nothing to answer
                    return;
                }

                JsonObject reply = new() { ["jsonrpc"] = "2.0", ["id"] = id.DeepClone() };
                string method = message["method"]?.GetValue<string>();
                try
                {
                    reply["result"] = await DispatchAsync(method, message["params"]);
                }
                catch (Exception ex)
                {
                    reply["error"] = new JsonObject { ["code"] = ex is MissingMethodException ? -32601 : -32603, ["message"] = ex.Message };
                }

                byte[] body = Encoding.UTF8.GetBytes(reply.ToJsonString());
                response.ContentType = "application/json";
                response.ContentLength64 = body.Length;
                await response.OutputStream.WriteAsync(body);
            }
            catch
            {
                try { response.StatusCode = 400; } catch { /* headers already sent */ }
            }
            finally
            {
                try { response.Close(); } catch { /* client gone */ }
            }
        }

        private static async Task<JsonNode> DispatchAsync(string method, JsonNode parameters)
        {
            switch (method)
            {
                case "initialize":
                    return new JsonObject
                    {
                        ["protocolVersion"] = parameters?["protocolVersion"]?.GetValue<string>() ?? "2025-06-18",
                        ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
                        ["serverInfo"] = new JsonObject { ["name"] = "mremoteng", ["version"] = Application.ProductVersion },
                        ["instructions"] = "Drives the Windows RDP sessions open in mRemoteNG. Typical loop: list_connections, connect, " +
                                           "then screenshot -> click/type_text/press_keys -> screenshot to check the result. " +
                                           "Prefer run_command for anything a PowerShell command can do, and read_clipboard to read text instead of reading it off a screenshot. " +
                                           "Coordinates are pixels of the latest screenshot.",
                    };
                case "ping":
                    return new JsonObject();
                case "tools/list":
                    return new JsonObject { ["tools"] = JsonNode.Parse(ToolDefinitions) };
                case "tools/call":
                    string name = parameters?["name"]?.GetValue<string>();
                    JsonNode args = parameters?["arguments"] ?? new JsonObject();
                    try
                    {
                        return await CallToolAsync(name, args);
                    }
                    catch (Exception ex)
                    {
                        // Tool errors go back to the agent as a result, so it can read them and try something else.
                        return new JsonObject
                        {
                            ["content"] = new JsonArray(Text(ex.Message)),
                            ["isError"] = true,
                        };
                    }
                default:
                    throw new MissingMethodException($"Unknown method '{method}'.");
            }
        }

        #endregion

        #region Tools

        private const string ConnectionArg = """{ "type": "string", "description": "Connection name or id, as given by list_connections." }""";

        private const string ToolDefinitions = $$"""
        [
          { "name": "list_connections", "description": "Lists the RDP connections saved in mRemoteNG and whether each is connected.",
            "inputSchema": { "type": "object", "properties": {} } },
          { "name": "connect", "description": "Opens an RDP connection (with the credentials saved in mRemoteNG) and waits up to 60 s for it to connect.",
            "inputSchema": { "type": "object", "properties": { "connection": {{ConnectionArg}} }, "required": ["connection"] } },
          { "name": "screenshot", "description": "Shows what the remote screen looks like now. click and scroll take coordinates in this image's pixels.",
            "inputSchema": { "type": "object", "properties": { "connection": {{ConnectionArg}} }, "required": ["connection"] } },
          { "name": "click", "description": "Clicks at x,y (pixels of the latest screenshot).",
            "inputSchema": { "type": "object", "properties": { "connection": {{ConnectionArg}},
              "x": { "type": "integer" }, "y": { "type": "integer" },
              "button": { "type": "string", "enum": ["left", "right", "middle"], "default": "left" },
              "double": { "type": "boolean", "default": false } }, "required": ["connection", "x", "y"] } },
          { "name": "scroll", "description": "Turns the mouse wheel at x,y. Positive notches scroll up, negative down.",
            "inputSchema": { "type": "object", "properties": { "connection": {{ConnectionArg}},
              "x": { "type": "integer" }, "y": { "type": "integer" }, "notches": { "type": "integer" } }, "required": ["connection", "x", "y", "notches"] } },
          { "name": "type_text", "description": "Types text into the focused field of the remote session. \n presses Enter. Characters missing from the local keyboard layout can't be typed.",
            "inputSchema": { "type": "object", "properties": { "connection": {{ConnectionArg}}, "text": { "type": "string" } }, "required": ["connection", "text"] } },
          { "name": "press_keys", "description": "Presses keys or shortcuts, separated by spaces, e.g. \"enter\", \"ctrl+c\", \"win+r\", \"alt+f4\", \"tab tab enter\". Names: ctrl shift alt win enter esc tab backspace space delete insert home end pageup pagedown up down left right f1..f12, or one character. Use ctrl+alt+end for the Ctrl+Alt+Del screen.",
            "inputSchema": { "type": "object", "properties": { "connection": {{ConnectionArg}}, "keys": { "type": "string" } }, "required": ["connection", "keys"] } },
          { "name": "read_clipboard", "description": "Copies the selection in the remote session (Ctrl+C, after Ctrl+A if select_all) and returns it as text. Needs clipboard redirection on the connection. Replaces the local clipboard.",
            "inputSchema": { "type": "object", "properties": { "connection": {{ConnectionArg}}, "select_all": { "type": "boolean", "default": false } }, "required": ["connection"] } },
          { "name": "paste_text", "description": "Pastes text into the focused field of the remote session through the clipboard: fast, any characters, multi-line. Needs clipboard redirection on the connection. Replaces the local clipboard.",
            "inputSchema": { "type": "object", "properties": { "connection": {{ConnectionArg}}, "text": { "type": "string" } }, "required": ["connection", "text"] } },
          { "name": "run_command", "description": "Runs one line of PowerShell in a new window of the remote session (opened with Win+R, as the logged-on user) and returns its output and errors. Chain commands with ';'. Needs the local drive redirected on the connection (the output comes back through \\tsclient). The session must be unlocked and idle.",
            "inputSchema": { "type": "object", "properties": { "connection": {{ConnectionArg}}, "command": { "type": "string" },
              "timeout_seconds": { "type": "integer", "default": 60 } }, "required": ["connection", "command"] } },
          { "name": "get_connection", "description": "Shows a connection's settings, and which of them update_connection may change.",
            "inputSchema": { "type": "object", "properties": { "connection": {{ConnectionArg}} }, "required": ["connection"] } },
          { "name": "update_connection", "description": "Changes settings of a connection, e.g. {\"RedirectClipboard\": true, \"Resolution\": \"FitToWindow\"}. Takes effect at the next connect. Address and credentials can only be changed on connections created with create_connection. Needs 'Allow agents to create and edit connections' in mRemoteNG.",
            "inputSchema": { "type": "object", "properties": { "connection": {{ConnectionArg}}, "properties": { "type": "object" } }, "required": ["connection", "properties"] } },
          { "name": "create_connection", "description": "Creates an RDP connection in the 'AI agents' folder of mRemoteNG. It must carry its own username and password: it never falls back to the user's default or Windows credentials. Needs 'Allow agents to create and edit connections' in mRemoteNG.",
            "inputSchema": { "type": "object", "properties": {
              "name": { "type": "string" }, "hostname": { "type": "string" }, "port": { "type": "integer", "default": 3389 },
              "username": { "type": "string" }, "password": { "type": "string" }, "domain": { "type": "string" },
              "properties": { "type": "object", "description": "Other settings, as in update_connection." } },
              "required": ["name", "hostname", "username", "password"] } }
        ]
        """;

        private static async Task<JsonNode> CallToolAsync(string name, JsonNode args)
        {
            string key = args["connection"]?.GetValue<string>();
            switch (name)
            {
                case "list_connections":
                    return Result(Text(Ui(ListConnections)));

                case "connect":
                    return Result(Text(await ConnectAsync(key)));

                case "screenshot":
                    return await ScreenshotAsync(key);

                case "click":
                    RdpProtocol clicked = await FrontSessionAsync(key);
                    Ui(() => Click(clicked, Int(args, "x"), Int(args, "y"), args["button"]?.GetValue<string>() ?? "left", args["double"]?.GetValue<bool>() == true));
                    return Result(Text("Clicked."));

                case "scroll":
                    RdpProtocol scrolled = await FrontSessionAsync(key);
                    Ui(() => Scroll(scrolled, Int(args, "x"), Int(args, "y"), Int(args, "notches")));
                    return Result(Text("Scrolled."));

                case "type_text":
                    string text = args["text"]?.GetValue<string>() ?? "";
                    IntPtr layout = Ui(() => InputLanguage.CurrentInputLanguage.Handle);
                    // Build every key first: a character the layout can't type must fail before anything is typed.
                    List<RdpLogOffKeys.Key> typed = text.Replace("\r\n", "\r").Replace('\n', '\r')
                        .SelectMany(c => RdpLogOffKeys.Type(c, layout)).ToList();
                    RdpProtocol typing = await FrontSessionAsync(key);
                    Ui(() => typing.SendKeyStrokes(typed));
                    return Result(Text($"Typed {text.Length} characters."));

                case "press_keys":
                    IntPtr keyboardLayout = Ui(() => InputLanguage.CurrentInputLanguage.Handle);
                    List<RdpLogOffKeys.Key> pressed = ParseShortcuts(args["keys"]?.GetValue<string>() ?? "", keyboardLayout);
                    RdpProtocol pressing = await FrontSessionAsync(key);
                    Ui(() => pressing.SendKeyStrokes(pressed));
                    return Result(Text("Pressed."));

                case "read_clipboard":
                    return Result(Text(await ReadClipboardAsync(key, args["select_all"]?.GetValue<bool>() ?? false)));

                case "paste_text":
                    return Result(Text(await PasteTextAsync(key, args["text"]?.GetValue<string>())));

                case "run_command":
                    return Result(Text(await RunCommandAsync(key, args)));

                case "get_connection":
                    return Result(Text(Ui(() => DescribeConnection(Resolve(key)))));

                case "update_connection":
                    RequireEditing();
                    return Result(Text(Ui(() =>
                    {
                        ConnectionInfo edited = Resolve(key);
                        Apply(edited, ParseSettings(args["properties"]));
                        return $"Updated {edited.Name}. Reconnect for the changes to apply.";
                    })));

                case "create_connection":
                    RequireEditing();
                    return Result(Text(Ui(() => CreateConnection(args))));

                default:
                    throw new ArgumentException($"Unknown tool '{name}'.");
            }
        }

        private static async Task<string> ConnectAsync(string key)
        {
            ConnectionInfo info = Ui(() => Resolve(key));
            Ui(() => RequireOwnCredentials(info));
            Ui(() => Runtime.ConnectionInitiator.OpenConnection(info));
            for (int i = 0; i < 120; i++)
            {
                if (Ui(() => ShowAiControl(RdpProtocol.FindLiveSession(info))))
                    return $"Connected to {info.Name}. Take a screenshot to see the screen.";
                await Task.Delay(500);
            }
            return $"{info.Name} is still connecting (or waiting on a prompt in mRemoteNG). Try screenshot in a moment.";
        }

        private static async Task<JsonNode> ScreenshotAsync(string key)
        {
            RdpProtocol session = await FrontSessionAsync(key);
            using Bitmap bitmap = Ui(() => Capture(session.RdpControl));
            using MemoryStream png = new();
            bitmap.Save(png, ImageFormat.Png);
            return Result(
                new JsonObject { ["type"] = "image", ["mimeType"] = "image/png", ["data"] = Convert.ToBase64String(png.ToArray()) },
                Text($"{bitmap.Width}x{bitmap.Height} px"));
        }

        private static async Task<string> ReadClipboardAsync(string key, bool selectAll)
        {
            Ui(() => RequireClipboard(Resolve(key)));
            RdpProtocol session = await FrontSessionAsync(key);
            List<RdpLogOffKeys.Key> copy = ParseShortcuts(selectAll ? "ctrl+a ctrl+c" : "ctrl+c",
                                                          Ui(() => InputLanguage.CurrentInputLanguage.Handle));
            // Empty the clipboard first, so the old content can't be mistaken for the copy.
            Sta(() => { System.Windows.Forms.Clipboard.Clear(); return 0; });
            await Task.Delay(300);
            Ui(() => session.SendKeyStrokes(copy));
            for (int i = 0; i < 20; i++)
            {
                await Task.Delay(250);
                // The session sends the text only when it is read: on our own thread, so the RDP
                // control (on the UI thread) is free to fetch it.
                string copied = Sta(ReadClipboardText);
                if (copied != null) return Truncate(copied);
            }
            throw new InvalidOperationException("Nothing was copied: select something first (or pass select_all), " +
                                                "and check that the server allows clipboard redirection.");
        }

        private static string ReadClipboardText()
        {
            try { return System.Windows.Forms.Clipboard.ContainsText() ? System.Windows.Forms.Clipboard.GetText() : null; }
            catch (ExternalException) { return null; } // clipboard busy: try again
        }

        private static async Task<string> PasteTextAsync(string key, string text)
        {
            if (string.IsNullOrEmpty(text)) throw new ArgumentException("'text' is required.");
            Ui(() => RequireClipboard(Resolve(key)));
            RdpProtocol session = await FrontSessionAsync(key);
            List<RdpLogOffKeys.Key> ctrlV = ParseShortcuts("ctrl+v", Ui(() => InputLanguage.CurrentInputLanguage.Handle));
            Sta(() => { System.Windows.Forms.Clipboard.SetDataObject(text, true, 10, 100); return 0; });
            await Task.Delay(300); // the session learns of the new clipboard asynchronously
            Ui(() => session.SendKeyStrokes(ctrlV));
            return $"Pasted {text.Length} characters.";
        }

        /// <summary>
        /// Win+R, "powershell", then the command with its output sent to a file in a local folder that the
        /// session reaches through drive redirection (\\tsclient\C\...). The file is renamed once complete.
        /// </summary>
        private static async Task<string> RunCommandAsync(string key, JsonNode args)
        {
            string command = args["command"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(command)) throw new ArgumentException("'command' is required.");
            if (command.Contains('\n') || command.Contains('\r'))
                throw new ArgumentException("'command' must be one line: chain commands with ';'.");
            int timeout = Math.Clamp(args["timeout_seconds"]?.GetValue<int>() ?? 60, 5, 600);

            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "mRemoteNG", "mcp");
            Directory.CreateDirectory(folder);
            Ui(() => RequireDrive(Resolve(key), folder[0]));

            string id = Guid.NewGuid().ToString("N");
            string output = Path.Combine(folder, id + ".txt");
            string remote = RemotePath(output).Replace("'", "''");
            string line = $"& {{ {command} }} *>&1 | Out-File -Encoding utf8 -Width 4096 '{remote}.tmp'; " +
                          $"Rename-Item '{remote}.tmp' '{id}.txt'; exit\r";

            IntPtr layout = Ui(() => InputLanguage.CurrentInputLanguage.Handle);
            List<RdpLogOffKeys.Key> openShell = RdpLogOffKeys.OpenRunBox(layout).ToList();
            List<RdpLogOffKeys.Key> shell = "powershell -NoProfile\r".SelectMany(c => RdpLogOffKeys.Type(c, layout)).ToList();
            List<RdpLogOffKeys.Key> typed = line.SelectMany(c => RdpLogOffKeys.Type(c, layout)).ToList();

            RdpProtocol session = await FrontSessionAsync(key);
            Ui(() => session.SendKeyStrokes(openShell));
            await Task.Delay(RdpLogOffKeys.RunBoxOpenDelay);
            Ui(() => session.SendKeyStrokes(shell));
            // ponytail: fixed wait for the console window; keys typed before it opens land elsewhere. Raise it for slow servers.
            await Task.Delay(2000);
            Ui(() => session.SendKeyStrokes(typed));

            Stopwatch waited = Stopwatch.StartNew();
            while (waited.Elapsed.TotalSeconds < timeout)
            {
                await Task.Delay(500);
                Ui(() => ShowAiControl(session)); // the command is still the agent at work
                if (!File.Exists(output)) continue;
                string result = await File.ReadAllTextAsync(output);
                File.Delete(output);
                return result.Length == 0 ? "(no output)" : Truncate(result);
            }

            return $"No result after {timeout} s. The command may still be running or waiting for input (take a screenshot), " +
                   $"or the session can't reach {RemotePath(folder)} (drive redirection blocked on the server).";
        }

        /// <summary>How the session sees a local path through drive redirection: C:\x → \\tsclient\C\x.</summary>
        internal static string RemotePath(string localPath) => $@"\\tsclient\{localPath[0]}{localPath[2..]}";

        private static void RequireClipboard(ConnectionInfo info)
        {
            if (!info.RedirectClipboard)
                throw new InvalidOperationException($"Clipboard redirection is off for {info.Name}: turn on Clipboard in its properties in mRemoteNG, then reconnect.");
        }

        private static void RequireDrive(ConnectionInfo info, char drive)
        {
            bool redirected = info.RedirectDiskDrives switch
            {
                RDPDiskDrives.None => false,
                RDPDiskDrives.Custom => info.RedirectDiskDrivesCustom is { } drives && drives.Contains(drive, StringComparison.OrdinalIgnoreCase),
                _ => true,
            };
            if (!redirected)
                throw new InvalidOperationException($"Drive {drive}: is not redirected for {info.Name}: set Disk Drives in its properties in mRemoteNG, then reconnect.");
        }

        /// <summary>Frames <paramref name="session"/> as driven by the agent, if it is connected.</summary>
        private static bool ShowAiControl(RdpProtocol session)
        {
            if (session?.IsConnected != true) return false;
            AiControlOverlay.Touch(session.RdpControl);
            return true;
        }

        #region Creating and editing connections

        /// <summary>What an agent may change on any connection it can use.</summary>
        private static readonly string[] EditableProperties =
        [
            "Name", "Description", "Panel", "Icon", "Resolution", "AutomaticResize", "Colors", "CacheBitmaps",
            "DisplayWallpaper", "DisplayThemes", "EnableFontSmoothing", "EnableDesktopComposition",
            "RedirectClipboard", "RedirectDiskDrives", "RedirectDiskDrivesCustom", "RedirectPrinters", "RedirectSound",
            "RedirectKeys", "UseConsoleSession", "RdpVersion",
        ];

        /// <summary>
        /// Only on connections the agent created: pointing a connection the user set up at another machine
        /// would hand that connection's saved credentials to a machine the user never allowed.
        /// </summary>
        private static readonly string[] AddressProperties = ["Hostname", "Port", "Username", nameof(ConnectionInfo.Password), "Domain"];

        private const string CreatedByAgentKey = "McpCreatedByAgent";

        private static bool CreatedByAgent(ConnectionInfo info) => info.TryGetPluginProperty(CreatedByAgentKey, out _);

        private static void RequireEditing()
        {
            if (!OptionsMcpPage.Default.AllowConnectionEditing)
                throw new InvalidOperationException("Creating and editing connections is off: the user can allow it in mRemoteNG, Options > AI agents (MCP).");
        }

        /// <summary>
        /// A connection the agent created must not log on with anything the user didn't give it: with no
        /// username or password of its own, mRemoteNG would use the Windows or default credentials.
        /// </summary>
        private static void RequireOwnCredentials(ConnectionInfo info)
        {
            if (CreatedByAgent(info) &&
                (string.IsNullOrEmpty(info.Username) || string.IsNullOrEmpty(info.Password) || info.ExternalCredentialProvider != ExternalCredentialProvider.None))
                throw new InvalidOperationException($"{info.Name} was created by an agent and has no username and password of its own: set them with update_connection first.");
        }

        private static string DescribeConnection(ConnectionInfo info)
        {
            bool created = CreatedByAgent(info);
            StringBuilder text = new();
            text.AppendLine(created ? "Created by an agent: every setting below can be changed." : "Settings marked [read-only] can't be changed by an agent.");
            foreach (string name in EditableProperties.Concat(AddressProperties))
            {
                if (name == nameof(ConnectionInfo.Password))
                {
                    text.AppendLine($"Password = {(string.IsNullOrEmpty(info.Password) ? "(empty)" : "(set)")}{(created ? "" : " [read-only]")}");
                    continue;
                }
                PropertyInfo property = Property(name);
                string values = property.PropertyType.IsEnum ? $" (one of: {string.Join(", ", Enum.GetNames(property.PropertyType))})" : "";
                bool editable = created || EditableProperties.Contains(name);
                text.AppendLine($"{name} = {property.GetValue(info)}{values}{(editable ? "" : " [read-only]")}");
            }
            return text.ToString();
        }

        private static string CreateConnection(JsonNode args)
        {
            Dictionary<string, string> settings = ParseSettings(args["properties"]);
            foreach ((string name, string argument) in new[] { ("Name", "name"), ("Hostname", "hostname"), ("Port", "port"), ("Username", "username"), (nameof(ConnectionInfo.Password), "password"), ("Domain", "domain") })
                if (args[argument] is JsonNode value)
                    settings[name] = Plain(value);
            if (string.IsNullOrWhiteSpace(settings.GetValueOrDefault("Hostname")) ||
                string.IsNullOrEmpty(settings.GetValueOrDefault("Username")) || string.IsNullOrEmpty(settings.GetValueOrDefault(nameof(ConnectionInfo.Password))))
                throw new ArgumentException("'hostname', 'username' and 'password' are required.");

            ConnectionInfo connection = new();
            DefaultConnectionInfo.Instance.SaveTo(connection);
            // Its own values only: nothing inherited from the folder, no credential vault.
            connection.Inheritance.TurnOffInheritanceCompletely();
            connection.Protocol = ProtocolType.RDP;
            connection.Port = 3389;
            connection.ExternalCredentialProvider = ExternalCredentialProvider.None;
            connection.SetPluginProperty(CreatedByAgentKey, "True");
            Apply(connection, settings);
            connection.SetParent(AgentFolder());
            return $"Created {connection.Name} (id {connection.ConstantID}) in the 'AI agents' folder.";
        }

        /// <summary>The "AI agents" folder at the top of the tree, open to agents, created on first use.</summary>
        private static ContainerInfo AgentFolder()
        {
            RootNodeInfo root = Runtime.ConnectionsService.ConnectionTreeModel.RootNodes.OfType<RootNodeInfo>().First();
            ContainerInfo folder = root.Children.OfType<ContainerInfo>().FirstOrDefault(CreatedByAgent);
            if (folder != null) return folder;

            folder = new ContainerInfo();
            DefaultConnectionInfo.Instance.SaveTo(folder);
            folder.Name = "AI agents";
            folder.SetPluginProperty(CreatedByAgentKey, "True");
            folder.SetPluginProperty(AccessProperty.Key, "True");
            folder.SetParent(root);
            return folder;
        }

        /// <summary>Checks every setting before changing any, so a bad one leaves the connection as it was.</summary>
        private static void Apply(ConnectionInfo connection, Dictionary<string, string> settings)
        {
            bool created = CreatedByAgent(connection);
            List<(PropertyInfo property, object value)> changes = new();
            foreach ((string name, string text) in settings)
            {
                bool allowed = EditableProperties.Contains(name) || (created && AddressProperties.Contains(name));
                if (!allowed)
                    throw new ArgumentException(AddressProperties.Contains(name)
                        ? $"'{name}' can only be changed on connections created with create_connection."
                        : $"'{name}' can't be changed by an agent. It may change: {string.Join(", ", EditableProperties)}.");

                PropertyInfo property = Property(name);
                object value;
                try { value = TypeDescriptor.GetConverter(property.PropertyType).ConvertFromInvariantString(text); }
                catch (Exception ex) { throw new ArgumentException($"'{text}' is not a valid {name}: {ex.Message}"); }
                changes.Add((property, value));
            }

            foreach ((PropertyInfo property, object value) in changes)
            {
                // A setting the connection inherits would keep showing the folder's value.
                PropertyInfo inherits = typeof(ConnectionInfoInheritance).GetProperty(property.Name);
                if (inherits?.PropertyType == typeof(bool)) inherits.SetValue(connection.Inheritance, false);
                property.SetValue(connection, value);
            }
        }

        private static PropertyInfo Property(string name) =>
            typeof(ConnectionInfo).GetProperties().First(p => p.Name == name);

        private static Dictionary<string, string> ParseSettings(JsonNode properties)
        {
            if (properties is null) return new();
            if (properties is not JsonObject settings) throw new ArgumentException("'properties' must be an object of setting names and values.");
            return settings.ToDictionary(p => p.Key, p => p.Value is null ? "" : Plain(p.Value));
        }

        private static string Plain(JsonNode value) =>
            value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : value.ToJsonString();

        #endregion

        private static string ListConnections()
        {
            StringBuilder list = new();
            foreach (ConnectionInfo info in RdpConnections())
            {
                string state = RdpProtocol.FindLiveSession(info) is { IsConnected: true } ? "connected" : "not connected";
                list.AppendLine($"{info.Name} | {info.Hostname} | id {info.ConstantID} | {state}");
            }
            return list.Length == 0 ? "No RDP connection allows AI access. In mRemoteNG, set \"AI access\" to Yes on the connections or folders the agent may use." : list.ToString();
        }

        private static IEnumerable<ConnectionInfo> RdpConnections() =>
            Runtime.ConnectionsService.ConnectionTreeModel?.GetRecursiveChildList()
                .Where(c => c is not ContainerInfo && c.Protocol == ProtocolType.RDP && IsAllowed(c)) ?? [];

        private static ConnectionInfo Resolve(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                throw new ArgumentException("'connection' is required.");

            List<ConnectionInfo> all = RdpConnections().ToList();
            ConnectionInfo byId = all.FirstOrDefault(c => c.ConstantID == key);
            if (byId != null) return byId;

            List<ConnectionInfo> byName = all.Where(c => string.Equals(c.Name, key, StringComparison.OrdinalIgnoreCase)).ToList();
            return byName.Count switch
            {
                1 => byName[0],
                0 => throw new ArgumentException($"No RDP connection named '{key}' that AI agents may use. Call list_connections."),
                _ => throw new ArgumentException($"Several connections are named '{key}': pass the id from list_connections."),
            };
        }

        /// <summary>
        /// The connected session for <paramref name="key"/>, with its tab brought to the front: a hidden tab
        /// doesn't render, so it can't be captured, and the session only takes keys while it has focus.
        /// </summary>
        private static async Task<RdpProtocol> FrontSessionAsync(string key)
        {
            (RdpProtocol session, bool wasHidden) = Ui(() =>
            {
                ConnectionInfo info = Resolve(key);
                RdpProtocol live = RdpProtocol.FindLiveSession(info);
                if (live?.IsConnected != true)
                    throw new InvalidOperationException($"{info.Name} is not connected. Call connect first.");
                AiControlOverlay.Touch(live.RdpControl);
                if (FrmMain.Default.WindowState == FormWindowState.Minimized)
                    FrmMain.Default.WindowState = FormWindowState.Normal;
                bool hidden = !live.RdpControl.Visible;
                if (hidden) Runtime.ConnectionInitiator.SwitchToOpenConnection(info);
                return (live, hidden);
            });

            if (wasHidden)
                await Task.Delay(500); // let the tab paint
            return session;
        }

        #endregion

        #region Screen, mouse and keys

        private static Bitmap Capture(Control control)
        {
            Size size = control.ClientSize;
            Bitmap bitmap = new(size.Width, size.Height);
            using Graphics graphics = Graphics.FromImage(bitmap);
            IntPtr hdc = graphics.GetHdc();
            bool printed = PrintWindow(control.Handle, hdc, PW_CLIENTONLY | PW_RENDERFULLCONTENT);
            graphics.ReleaseHdc(hdc);

            // ponytail: PrintWindow can come back blank for the RDP surface; then read the screen, which needs the window uncovered.
            if (!printed || LooksBlank(bitmap))
                graphics.CopyFromScreen(control.PointToScreen(Point.Empty), Point.Empty, size);
            return bitmap;
        }

        private static bool LooksBlank(Bitmap bitmap)
        {
            Color first = bitmap.GetPixel(0, 0);
            for (int i = 1; i < 10; i++)
            {
                for (int j = 1; j < 10; j++)
                {
                    if (bitmap.GetPixel(bitmap.Width * i / 10, bitmap.Height * j / 10) != first)
                        return false;
                }
            }
            return true;
        }

        /// <summary>
        /// The RDP control's input window ("IHWindowClass"): mouse messages posted to it go to the remote
        /// session, already scaled by the control when smart sizing is on.
        /// </summary>
        private static IntPtr InputWindow(Control control)
        {
            StringBuilder className = new(64);
            foreach (IntPtr child in new EnumWindows().EnumChildWindows(control.Handle))
            {
                className.Clear();
                NativeMethods.GetClassName(child, className, className.Capacity);
                if (className.ToString() == "IHWindowClass") return child;
            }
            throw new InvalidOperationException("The RDP control's input window was not found.");
        }

        /// <summary>Screenshot pixel (x, y) as screen coordinates and as client coordinates of the input window.</summary>
        private static (IntPtr window, Point screen, IntPtr lParam) Target(RdpProtocol session, int x, int y)
        {
            Control control = session.RdpControl;
            if (x < 0 || y < 0 || x >= control.ClientSize.Width || y >= control.ClientSize.Height)
                throw new ArgumentException($"({x}, {y}) is outside the {control.ClientSize.Width}x{control.ClientSize.Height} screen.");

            IntPtr window = InputWindow(control);
            Point screen = control.PointToScreen(new Point(x, y));
            Point client = screen;
            ScreenToClient(window, ref client);
            return (window, screen, (IntPtr)((client.Y << 16) | (client.X & 0xFFFF)));
        }

        private static void Click(RdpProtocol session, int x, int y, string button, bool doubleClick)
        {
            (uint down, uint up, uint dbl, int flag) = button switch
            {
                "left" => (0x201u, 0x202u, 0x203u, 0x1),
                "right" => (0x204u, 0x205u, 0x206u, 0x2),
                "middle" => (0x207u, 0x208u, 0x209u, 0x10),
                _ => throw new ArgumentException("button must be left, right or middle."),
            };

            session.Focus();
            (IntPtr window, _, IntPtr at) = Target(session, x, y);
            Post(window, WM_MOUSEMOVE, 0, at);
            Post(window, down, flag, at);
            Post(window, up, 0, at);
            if (!doubleClick) return;
            Post(window, dbl, flag, at);
            Post(window, up, 0, at);
        }

        private static void Scroll(RdpProtocol session, int x, int y, int notches)
        {
            session.Focus();
            (IntPtr window, Point screen, IntPtr at) = Target(session, x, y);
            Post(window, WM_MOUSEMOVE, 0, at);
            // WM_MOUSEWHEEL: wheel delta in the high word, and the point in screen coordinates.
            Post(window, WM_MOUSEWHEEL, (notches * 120) << 16, (IntPtr)((screen.Y << 16) | (screen.X & 0xFFFF)));
        }

        private static void Post(IntPtr window, uint message, int wParam, IntPtr lParam) =>
            NativeMethods.PostMessage(window, message, (IntPtr)wParam, lParam);

        // Scan codes; 0x100 marks an extended (E0) key, as RdpLogOffKeys does for the Windows key.
        private static readonly Dictionary<string, int> NamedKeys = new(StringComparer.OrdinalIgnoreCase)
        {
            ["ctrl"] = 0x1D, ["shift"] = 0x2A, ["alt"] = 0x38, ["win"] = 0x15B,
            ["enter"] = 0x1C, ["esc"] = 0x01, ["tab"] = 0x0F, ["backspace"] = 0x0E, ["space"] = 0x39,
            ["delete"] = 0x153, ["insert"] = 0x152, ["home"] = 0x147, ["end"] = 0x14F,
            ["pageup"] = 0x149, ["pagedown"] = 0x151,
            ["up"] = 0x148, ["down"] = 0x150, ["left"] = 0x14B, ["right"] = 0x14D,
            ["f1"] = 0x3B, ["f2"] = 0x3C, ["f3"] = 0x3D, ["f4"] = 0x3E, ["f5"] = 0x3F, ["f6"] = 0x40,
            ["f7"] = 0x41, ["f8"] = 0x42, ["f9"] = 0x43, ["f10"] = 0x44, ["f11"] = 0x57, ["f12"] = 0x58,
        };

        /// <summary>"ctrl+shift+esc tab enter": each shortcut's keys go down in order and come up in reverse.</summary>
        internal static List<RdpLogOffKeys.Key> ParseShortcuts(string shortcuts, IntPtr keyboardLayout)
        {
            List<RdpLogOffKeys.Key> keys = new();
            foreach (string shortcut in shortcuts.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                List<int> scanCodes = shortcut.Split('+').Select(k => ScanCode(k, keyboardLayout)).ToList();
                keys.AddRange(scanCodes.Select(s => new RdpLogOffKeys.Key(s, false)));
                keys.AddRange(Enumerable.Reverse(scanCodes).Select(s => new RdpLogOffKeys.Key(s, true)));
            }
            if (keys.Count == 0) throw new ArgumentException("'keys' is empty.");
            return keys;
        }

        private static int ScanCode(string name, IntPtr keyboardLayout)
        {
            if (NamedKeys.TryGetValue(name, out int scanCode)) return scanCode;
            if (name.Length == 1)
            {
                // The key itself, without the Shift a capital would need: "ctrl+C" is "ctrl+c".
                short keyScan = NativeMethods.VkKeyScanEx(char.ToLowerInvariant(name[0]), keyboardLayout);
                if (keyScan != -1)
                    return (int)NativeMethods.MapVirtualKeyEx((uint)(keyScan & 0xFF), NativeMethods.MAPVK_VK_TO_VSC, keyboardLayout);
            }
            throw new ArgumentException($"Unknown key '{name}'.");
        }

        private const uint WM_MOUSEMOVE = 0x200;
        private const uint WM_MOUSEWHEEL = 0x20A;
        private const uint PW_CLIENTONLY = 0x1;
        private const uint PW_RENDERFULLCONTENT = 0x2;

        [DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);

        [DllImport("user32.dll")]
        private static extern bool ScreenToClient(IntPtr hwnd, ref Point point);

        #endregion

        #region Helpers

        private static T Ui<T>(Func<T> work) => (T)FrmMain.Default.Invoke(work);

        private static void Ui(Action work) => FrmMain.Default.Invoke(work);

        /// <summary>Runs <paramref name="work"/> on a thread of its own: the clipboard needs STA, and must not block the UI thread.</summary>
        private static T Sta<T>(Func<T> work)
        {
            TaskCompletionSource<T> outcome = new();
            Thread thread = new(() =>
            {
                try { outcome.SetResult(work()); }
                catch (Exception ex) { outcome.SetException(ex); }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return outcome.Task.GetAwaiter().GetResult(); // rethrows the original exception
        }

        private static string Truncate(string text) =>
            text.Length <= 50_000 ? text : text[..50_000] + $"\n[... {text.Length - 50_000} more characters cut]";

        private static int Int(JsonNode args, string name) =>
            args[name]?.GetValue<int>() ?? throw new ArgumentException($"'{name}' is required.");

        private static JsonObject Text(string text) => new() { ["type"] = "text", ["text"] = text };

        private static JsonObject Result(params JsonNode[] content) => new() { ["content"] = new JsonArray(content) };

        #endregion
    }
}
