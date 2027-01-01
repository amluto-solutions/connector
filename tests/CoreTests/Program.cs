// Tests without extra packages. "CoreTests" runs the quick tests.
// "CoreTests <folder>" also runs connection tests against the Docker server that wrote profiles to that folder.
// "CoreTests <folder> network" runs the tests for a change of network. They pause the server, so run them alone.
using System.IO;
using System.Net.Http;
using AmlutoConnector.Core;

string data = Directory.CreateTempSubdirectory("amluto-test-").FullName;
Environment.SetEnvironmentVariable("AMLUTO_CONNECTOR_DATA", data);
int bad = 0;
// Other VPN connections on this PC are not part of the test.
int[] others = System.Diagnostics.Process.GetProcessesByName("openvpn").Select(p => p.Id).ToArray();
System.Diagnostics.Process[] Vpn() => System.Diagnostics.Process.GetProcessesByName("openvpn").Where(p => !others.Contains(p.Id)).ToArray();
void Is(string what, bool ok) { if (!ok) bad++; Console.WriteLine($"{(ok ? "pass" : "FAIL")}  {what}"); }

var t = ProfileText.Parse("client\nremote a 1\nauth-user-pass\nstatic-challenge \"6-digit code\" 1 concat\n<ca>\nup evil\n</ca>\n#up no\n;down no\n");
Is("joined code is found", t.Code == CodeMode.Joined && t.CodeText == "6-digit code" && t.NeedsUser);
Is("key blocks and comments give no warning", t.Warnings.Count == 0);
Is("separate code is the default", ProfileText.Parse("static-challenge \"Code\" 1").Code == CodeMode.Separate);
Is("commands are found", ProfileText.Parse("up \"x.exe\"\nplugin a.dll\nscript-security 2\n--down y\nsetenv opt route-up z\n<connection>\nup q\n</connection>").Warnings.Count == 6);
// A profile must not hide a command from the warning. OpenVPN closes a block at each line that starts with the closing tag.
Is("commands after an unusual closing tag are found", new[] { "<ca>\nx\n</ca> x\npkcs11-providers a.dll", "<ca>\nx\n</ca>x\nup a", "<ca> # note\n<cert>\n</ca>\nup a\n</cert>", "\"<ca>\"\n<cert>\n</ca>\nup a\n</cert>", "<ca>\nx\n \t</ca>\nup a", "</ca>\n<//ca>\nup a" }.All(x => ProfileText.Parse(x).Warnings.Count > 0));
Is("a line that is too long to check gives a warning", ProfileText.Parse("<ca>\n" + new string('a', 255) + "</ca>\nx\n</ca>").Warnings.Count == 1 && ProfileText.Parse("<ca>\n" + new string('a', 76) + "\n</ca>").Warnings.Count == 0);
Is("options that write files or choose programs are found", new[] { "status ../x", "writepid x", "win-sys C:\\\\x", "replay-persist x", "log x", "log-append x", "cd x" }.All(x => ProfileText.Parse(x).Warnings.Count == 1));
Is("a network path is found", new[] { "//h/s/x", "\\\\h\\s", "/\\h" }.All(ProfileText.IsNetworkPath) && !new[] { "a/b", "C:/x", "/x", "x" }.Any(ProfileText.IsNetworkPath) && ProfileText.Parse("ca \\\\\\\\h\\\\s").Files.All(ProfileText.IsNetworkPath));
string dirty = "a VERIFY OK: depth=0, C=GB, CN=box.example.org\nb [box.example.org] Peer Connection Initiated with [AF_INET]203.0.113.7:1194\nc RESOLVE: Cannot resolve host address: typed.example.net:1194\nd 'PUSH_REPLY,dhcp-option DOMAIN corp.example,dhcp-option DNS 10.0.0.1'\ne old.example.com anna";
string cleaned = LogCleaner.Clean(dirty, "client\n--remote old.example.com 1194", "anna", "typed.example.net"); Is("the log to share has no names or addresses", !cleaned.Contains("example") && !cleaned.Contains("203.0") && !cleaned.Contains("10.0.0") && !cleaned.Contains("anna") && cleaned.Split('\n').Length == 5);
Is("script-security 1 is quiet", ProfileText.Parse("script-security 1").Warnings.Count == 0);
Is("password save can be forbidden", !ProfileText.Parse("setenv ALLOW_PASSWORD_SAVE 0").MaySavePassword);
Is("quotes and comments split correctly", string.Join("|", ProfileText.Words("a \"b c\" d\\ e 'f\\' # g")) == "a|b c|d e|f\\");

var vault = new PasswordVault(); const string secret = "p\u00e4ss \"w\\ord";
vault.Save("x", secret);
Is("password returns after a restart", new PasswordVault().Get("x") == secret);
Is("password file has no plain text", !File.ReadAllText(Path.Combine(data, "passwords.json")).Contains("ord"));
vault.Forget("x"); Is("password can be removed", new PasswordVault().Get("x") is null);

string src = Directory.CreateDirectory(Path.Combine(data, "src")).FullName, user = Path.Combine(data, "user");
File.WriteAllText(Path.Combine(src, "Home.ovpn"), "client\nremote a 1\nca ca.crt\n"); File.WriteAllText(Path.Combine(src, "ca.crt"), "x");
var store = new ProfileStore(Path.Combine(data, "none"), user);
var one = store.Import(Path.Combine(src, "Home.ovpn")); var two = store.Import(Path.Combine(src, "Home.ovpn"));
Is("import copies the key file", File.Exists(Path.Combine(Path.GetDirectoryName(one.Path)!, "ca.crt")));
Is("a second import keeps the first", two.FileName == "Home (2)" && store.Find().Count == 2);
Is("the same file is found", store.FindSame(Path.Combine(src, "Home.ovpn"))?.Path == store.Find()[0].Path);
File.WriteAllText(Path.Combine(src, "ca.crt"), "y"); Is("another key file makes another profile", store.FindSame(Path.Combine(src, "Home.ovpn")) is null);
File.AppendAllText(Path.Combine(src, "Home.ovpn"), "\n"); File.WriteAllText(Path.Combine(src, "ca.crt"), "x"); Is("another text makes another profile", store.FindSame(Path.Combine(src, "Home.ovpn")) is null);
var h = new History(); var day = DateTime.UtcNow.Date.AddDays(-2); h.Entries.AddRange([new("a", day, 3725, 10, 20), new("a", day.AddDays(1), 90061, 1, 2), new("b", day, 1, 1, 1), new("a", day.AddDays(-40), 1, 1, 1)]);
Is("history: newest first, one profile, 30 days", Export.Entries(h, "a", false).Select(e => e.Seconds).SequenceEqual([90061L, 3725]) && Export.Entries(h, "a", true)[0].Seconds == 3725);
Is("history table", Export.Table(Export.Entries(h, "a", true), ',').Split("\r\n") is ["Start,Duration,Bytes down,Bytes up", var l1, var l2, ""] && l1.EndsWith(",01:02:05,10,20") && l2.EndsWith(",25:01:01,1,2"));
Is("log: newest first keeps joined lines", Export.NewestFirst("2026-01-01 00:00:01 a\r\n more\r\n2026-01-01 00:00:02 b\r\n") == "2026-01-01 00:00:02 b\r\n2026-01-01 00:00:01 a\r\n more\r\n");
Is("file name is legal", Export.FileName("a/b:c", "log", ".txt").IndexOfAny(Path.GetInvalidFileNameChars()) < 0);
var acl = new DirectoryInfo(Path.GetDirectoryName(one.Path)!).GetAccessControl();
Is("only user, SYSTEM and Administrators have access", acl.AreAccessRulesProtected && acl.GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier)).Count == 3);
File.WriteAllText(Path.Combine(src, "bad.ovpn"), "client\nremote a 1\nkey ../../secret.key\n");
string full = "client\r\nremote old.example.com 1194 udp\r\nremote second.example.com\r\nredirect-gateway def1\r\nroute 10.1.0.0 255.255.0.0\r\nroute 0.0.0.0 0.0.0.0\r\n<ca>\r\nremote stays 1\r\nredirect-gateway\r\n</ca>\r\n<connection>\r\nremote third.example.com 443 tcp\r\n</connection>\r\n# caf\u00e9";
string Changed(ProfileChange c, string? text = null) => System.Text.Encoding.Latin1.GetString(c.Apply(System.Text.Encoding.Latin1.GetBytes(text ?? full)));
string only = Changed(new(Traffic.VpnOnly)), moved = Changed(new(Host: "new.example.com", Port: 8443)); string[] Lines(string t) => t.Split('\n').Select(x => x.Trim()).ToArray();
Is("only the VPN network: no redirect is left, keys and other routes stay", Lines(only).Count(x => x.StartsWith("redirect-gateway")) == 1 && only.Contains("remote stays 1") && only.Contains("route 10.1.0.0") && !Lines(only).Contains("route 0.0.0.0 0.0.0.0") && only.Contains("pull-filter ignore \"redirect-gateway\"") && only.Contains("caf\u00e9"));
Is("all traffic: one redirect is added only when it is missing", !Changed(new(Traffic.All)).Contains("def1\nredirect") && Changed(new(Traffic.All), "client\nremote a 1").EndsWith("redirect-gateway def1\n"));
Is("a new server replaces every server and keeps the protocol", moved.Contains("remote \"new.example.com\" \"8443\" \"udp\"") && moved.Contains("remote \"new.example.com\" \"8443\"\n") && moved.Contains("\"8443\" \"tcp\"") && !moved.Contains("old.example") && !moved.Contains("third.example") && moved.Contains("remote stays 1"));
Is("only a name or an address is a server", new[] { "vpn.example.com", "nas", "203.0.113.7", "2001:db8::1", "my-vpn.example.co.uk" }.All(ProfileChange.IsHost) && !new[] { "", "a b", "a\"b", "a\nup x", "-a", "1.2.3", "300.1.1.1", "a;b", "a#b", "https://a.b", "a..b", "[::1]" }.Any(ProfileChange.IsHost));
Is("a bad server from a file is not used", new ProfileChange((Traffic)9, "a\nup evil", 99999).Safe().IsEmpty && !Changed(new(Host: "a\nup evil")).Contains("evil"));
Is("the port of a profile is read", ProfileText.Parse("port 5000\nremote a").Port == 5000 && ProfileText.Parse("remote a 443 tcp").Port == 443 && ProfileText.Parse("remote a").Port == 1194);
string pushLog = "x PUSH: Received control message: 'PUSH_REPLY,route-gateway 10.8.0.1,dhcp-option DNS 10.8.0.1,ifconfig 10.8.0.2 255.255.255.0,auth-token'\r\nx UDPv4 link remote: [AF_INET]203.0.113.7:1194\r\nx Control Channel: TLSv1.3, cipher\r\nx Data Channel: cipher 'AES-128-GCM', peer\r\nx Data Channel: cipher 'AES-256-GCM', peer\r\n";
var rows = ConnectionInfo.Make("10.8.0.2", null, "203.0.113.7", "1194", "198.51.100.4", "vpn.example.com", DateTime.UtcNow, pushLog, ["10.8.0.1", "9.9.9.9"], true).ToDictionary(r => r.Label, r => r.Value);
Is("connection info is complete", rows["VPN address"] == "10.8.0.2" && rows["VPN gateway"] == "10.8.0.1" && rows["DNS"] == "10.8.0.1\n9.9.9.9" && rows["Server"] == "vpn.example.com" && rows["Server address"] == "203.0.113.7, port 1194" && rows["Own network address"] == "198.51.100.4" && rows["Protocol"] == "UDP" && rows["Encryption"] == "AES-256-GCM, TLS 1.3" && rows["All internet traffic"].StartsWith("Goes"));
Is("connection info shows no empty rows", ConnectionInfo.Make("10.8.0.2", null, null, null, null, null, null, "", [], null) is [{ Label: "VPN address" }]);
string zipFile = Path.Combine(data, "all.zip"), un = Path.Combine(data, "un"); var prefs = new Settings { Theme = "dark", OnTop = true, AutoConnectId = one.Id }; prefs.For(one.Id).Name = "My home"; prefs.For(one.Id).UserName = "anna";
Backup.ExportAll([one, two], prefs, zipFile); Directory.CreateDirectory(un); var (outFiles, info) = Backup.Unpack(zipFile, un);
Is("backup: both profiles with key files, names and settings", outFiles.Count == 2 && outFiles.All(f => File.Exists(Path.Combine(Path.GetDirectoryName(f)!, "ca.crt"))) && info is { Settings: { Theme: "dark", OnTop: true }, Profiles: [{ Name: "My home", UserName: "anna", AutoConnect: true }, { AutoConnect: false }] });
Is("backup: the profiles come back exactly the same", store.FindSame(outFiles[0]) is not null && Path.GetRelativePath(un, outFiles[0]).Replace('\\', '/') == info!.Profiles[0].File);
Backup.ExportOne(one, Path.Combine(data, "one.ovpn")); Is("one profile as a file is the same", File.ReadAllBytes(Path.Combine(data, "one.ovpn")).SequenceEqual(File.ReadAllBytes(one.Path)));
Backup.ExportOne(one, Path.Combine(data, "one.zip")); Directory.CreateDirectory(un + "1"); Is("one profile as a zip has its key file", Backup.Unpack(Path.Combine(data, "one.zip"), un + "1").Files.Count == 1 && File.Exists(Path.Combine(un + "1", "ca.crt")));
bool Refused(string name, int bytes = 5)
{
    string z = Path.Combine(data, Guid.NewGuid() + ".zip"), to = Directory.CreateDirectory(Path.Combine(data, "deep", Guid.NewGuid().ToString())).FullName;
    using (var a = System.IO.Compression.ZipFile.Open(z, System.IO.Compression.ZipArchiveMode.Create)) using (var w = a.CreateEntry(name).Open()) w.Write(new byte[bytes]);
    try { Backup.Unpack(z, to); return false; } catch (Exception e) when (e is InvalidDataException or IOException) { return Directory.GetFiles(Path.Combine(data, "deep"), "*", SearchOption.TopDirectoryOnly).Length == 0; }
}
Is("a zip with an unsafe path is refused", Refused("../x.ovpn") && Refused("a/../../x.ovpn") && Refused("C:/x.ovpn") && Refused("/x.ovpn") && Refused("..\\x.ovpn") && Refused("a.ovpn:b") && Refused("a\0b.ovpn"));
Is("a zip that is too large, or has no profile, is refused", Refused("a.ovpn", 5 << 20) && Refused("a.txt"));
File.WriteAllText(Path.Combine(data, "no.zip"), "text"); bool notZip = false; try { Backup.Unpack(Path.Combine(data, "no.zip"), un + "2"); } catch (InvalidDataException) { notZip = true; } Is("a file that is not a zip is refused", notZip);
bool threw = false; try { store.Import(Path.Combine(src, "bad.ovpn")); } catch (InvalidDataException) { threw = true; }
File.WriteAllText(Path.Combine(src, "net.ovpn"), "client\nremote a 1\nca //192.0.2.1/share/ca.crt\n"); var netClock = System.Diagnostics.Stopwatch.StartNew(); bool netThrew = false; try { store.Import(Path.Combine(src, "net.ovpn")); } catch (InvalidDataException) { netThrew = true; }
Is("a file on another computer is refused before Windows looks for it", netThrew && netClock.ElapsedMilliseconds < 500);
string leftover = Backup.NewFolder(); File.WriteAllText(Path.Combine(leftover, "x.key"), "x"); Backup.DeleteLeftover(); Is("an import folder that a crash left goes away", !Directory.Exists(leftover) && File.Exists(Path.Combine(data, "passwords.json")));
Is("a path outside the folder is refused", threw && store.Find().Count == 2);

Is("web links: only https, in both forms", new[] { "https://h.example/p", " openvpn://import-profile/https://h.example/p?t=1 ", "OPENVPN://import-profile/https%3A%2F%2Fh.example%2Fp" }.All(x => WebImport.Parse(x)?.Host == "h.example") && !new[] { "", "h.example", "http://h.example/p", "openvpn://import-profile/http://h.example/p", "openvpn://h.example", "file:///c:/x.ovpn", "https://a:b@h.example/p", "\\\\h\\x.ovpn" }.Any(x => WebImport.Parse(x) is not null));
string webDir = Path.Combine(data, "web"); Directory.CreateDirectory(webDir);
async Task<string> Web(int code, string body, string? name = null, Exception? fault = null)
{
    WebImport.Connection = () => new FakeWeb(() => { if (fault is not null) throw fault; var m = new HttpResponseMessage((System.Net.HttpStatusCode)code) { Content = new StringContent(body) }; if (name is not null) m.Content.Headers.TryAddWithoutValidation("Content-Disposition", $"attachment; filename=\"{name}\""); return m; });
    try { return Path.GetRelativePath(webDir, await WebImport.GetAsync(new("https://h.example/secret-token"), webDir)); } catch (InvalidDataException e) { return "! " + e.Message; }
}
const string webProfile = "client\nremote vpn.example 1194\n";
Is("web link: the profile gets the name from the server", await Web(200, webProfile, "Work.ovpn") == "Work.ovpn" && File.ReadAllText(Path.Combine(webDir, "Work.ovpn")) == webProfile);
Is("web link: a name cannot leave the folder, and the token is not in the name", await Web(200, webProfile, "../../up.ovpn") == "up.ovpn" && await Web(200, webProfile) == "h.example.ovpn" && await Web(200, webProfile, "NUL.ovpn") == "h.example.ovpn" && await Web(200, webProfile, "...") == "h.example.ovpn");
string[] webBad = [await Web(200, "<html>Sign in</html>"), await Web(200, webProfile + new string('#', 5 << 20)), await Web(404, ""), await Web(302, ""), await Web(0, "", null, new HttpRequestException(HttpRequestError.SecureConnectionError)), await Web(0, "", null, new HttpRequestException(HttpRequestError.NameResolutionError)), await Web(0, "", null, new TaskCanceledException())];
Is("web link: each fault gives a text without the link", webBad.All(x => x.StartsWith("! ") && !x.Contains("secret")) && webBad[2].Contains("404") && webBad[4].Contains("certificate") && webBad[5] == webBad[6] && webBad[0] == webBad[1]);
string? route = new VpnConnection().PathTo("1.1.1.1"); Is("the path to the internet is found, and is the same a second time", route == new VpnConnection().PathTo("1.1.1.1") && (route is not null || !System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable()));
if (args.Contains("network"))   // alone, because it stops the test server for some seconds
{
    string F(string n) => Path.Combine(Path.GetFullPath(args[0]), n); string runFolder = Path.Combine(AppData.Folder, "run"); Directory.CreateDirectory(runFolder);
    // A change of network. "persist-tun" keeps the old routes at a normal new try, and the server is silent, as from a wrong network.
    string stay = F("test-stay.ovpn"); File.WriteAllText(stay, File.ReadAllText(F("test-concat.ovpn")) + "\npersist-tun\npersist-key\nconnect-timeout 3\n");
    bool Tunnel() => System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().Any(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up && n.GetIPProperties().UnicastAddresses.Any(u => u.Address.ToString().StartsWith("10.99.99.")));
    bool Until(Func<bool> f, int ms) { var w = System.Diagnostics.Stopwatch.StartNew(); while (w.ElapsedMilliseconds < ms) { if (f()) return true; Thread.Sleep(50); } return f(); }
    void Docker(string what) { using var d = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("docker", what.Contains(' ') ? what : what + " amluto-vpn-test") { RedirectStandardOutput = true })!; d.WaitForExit(); }
    foreach (var with in new ProfileChange?[] { null, new(Traffic.VpnOnly, "127.0.0.1", 11940) })
    {
        string name = with is null ? "network change" : "network change, changed profile", path = "wifi 192.0.2.1"; var c = new VpnConnection { PathTo = _ => path }; var steps = new List<string>(); int asked = 0; bool refused = false;
        c.Trace += m => { lock (steps) steps.Add(m); }; c.Changed += () => { if (c.State == VpnState.NeedsSignIn) { asked++; refused |= c.Request!.Refused; c.SignIn("once", "test-pass", Random.Shared.Next(100000, 999999).ToString()); } };
        var run = c.RunAsync(ProfileStore.Read(stay), false, with);
        bool on = Until(() => c.State == VpnState.Connected && Tunnel(), 9000); bool paused = false;
        try
        {
            Thread.Sleep(1000); await c.NetworkChangedAsync(); Is($"{name}: the same network changes nothing", on && c.State == VpnState.Connected && !steps.Contains("network changed"));
            Docker("pause"); paused = true; path = "phone 198.51.100.1"; var clock = System.Diagnostics.Stopwatch.StartNew(); _ = c.NetworkChangedAsync();
            Until(() => c.State == VpnState.Reconnecting, 6000); var seen = c.State; long after = clock.ElapsedMilliseconds; bool gone = Until(() => !Tunnel(), 8000); Is($"{name}: the app sees it ({seen}, {after} ms) and removes the old tunnel ({clock.ElapsedMilliseconds} ms)", seen == VpnState.Reconnecting && gone); if (!gone || seen != VpnState.Reconnecting) Console.WriteLine("      " + string.Join("\n      ", steps));
            Thread.Sleep(4000); Docker("unpause"); paused = false;
            bool again = Until(() => c.State == VpnState.Connected && Tunnel(), 25000);
            Is($"{name}: it asks for a new code, does not say that the user made a mistake, and connects ({again}, {asked}, {refused})", again && asked == 2 && !refused); Is($"{name}: no copy with keys stays", Directory.GetFiles(runFolder).Length == 0);
            if (!again) Console.WriteLine("      " + string.Join("\n      ", steps) + "\n" + File.ReadAllText(VpnConnection.LogFile(ProfileStore.Read(stay))));
        }
        finally { if (paused) Docker("unpause"); c.Stop(); await run; }
        Is($"{name}: it stops", c.State == VpnState.Off && !Tunnel());
    }
    {   // One-time codes: after each kind of drop, no used code goes to the server, and nothing starts again just after a sign-in.
        string path = "wifi 192.0.2.1", now = path; var c = new VpnConnection { PathTo = _ => now == "" ? null : now }; var steps = new List<string>(); int asked = 0;
        c.Trace += m => { lock (steps) steps.Add($"{DateTime.Now:ss.fff} {m}"); }; c.Changed += () => { if (c.State == VpnState.NeedsSignIn) { asked++; c.SignIn("once", "test-pass", Random.Shared.Next(100000, 999999).ToString()); } };
        int Bad() { lock (steps) return steps.Count(x => x.Contains("Verification Failed") || x.Contains("process-push-msg-failed")); } bool Back(int n) => Until(() => asked == n && c.State == VpnState.Connected && Tunnel(), 15000);
        void Show(bool ok) { if (!ok) lock (steps) Console.WriteLine("      " + string.Join("\n      ", steps.TakeLast(60))); }
        var run = c.RunAsync(ProfileStore.Read(stay), false); bool on = Back(1);
        try
        {
            Docker("exec amluto-vpn-test pkill -USR1 -f [p]ort.1194"); bool back = Back(2); Is($"codes: after a drop, no used code is sent ({on}, {back}, asked {asked}, refused {Bad()})", on && back && Bad() == 0); Show(back && Bad() == 0);
            Thread.Sleep(11000); int had = Bad(), ask = asked; c.Reconnect(); back = Back(ask + 1); Is($"codes: after sleep, no used code is sent ({back}, asked {asked - ask}, refused {Bad() - had})", back && Bad() == had); Show(back && Bad() == had);
            had = Bad(); ask = asked; c.Reconnect(); Thread.Sleep(3000); Is("codes: a second wake event just after the sign-in changes nothing", c.State == VpnState.Connected && asked == ask && Bad() == had);
            had = Bad(); ask = asked; now = ""; var t2 = c.NetworkChangedAsync(); Thread.Sleep(2500); now = path; await t2; Thread.Sleep(1500); Is("codes: a network that is away for a moment changes nothing", c.State == VpnState.Connected && asked == ask && Bad() == had);
        }
        finally { c.Stop(); await run; }
    }
    {   // Nobody tells the app about a change: the connection drops, and the second try must be without the old routes.
        var c = new VpnConnection(); var steps = new List<string>(); c.Trace += m => { lock (steps) steps.Add(m); }; c.Changed += () => { if (c.State == VpnState.NeedsSignIn) c.SignIn("test", "test-pass", "123456"); };
        var run = c.RunAsync(ProfileStore.Read(stay), false); bool on = Until(() => c.State == VpnState.Connected && Tunnel(), 9000), paused = false;
        try
        {
            Docker("pause"); paused = true; bool lostIt = Until(() => c.State == VpnState.Reconnecting, 30000), gone = Until(() => !Tunnel(), 30000); Docker("unpause"); paused = false;
            bool back = Until(() => c.State == VpnState.Connected && Tunnel(), 30000);
            Is($"a drop without a network change: the old tunnel goes away, and the VPN comes back ({on}, {lostIt}, {gone}, {back})", on && lostIt && gone && back); if (!gone || !back) Console.WriteLine("      " + string.Join("\n      ", steps));
        }
        finally { if (paused) Docker("unpause"); c.Stop(); await run; }
    }
    File.Delete(stay);
}
else if (args.Length > 0)
{
    Is("OpenVPN is found and new enough", OpenVpnInstall.Check().Problem is null);
    async Task<(VpnConnection c, int prompts, int connected)> Go(string file, string[] codes, bool accept = false, bool stopAtPrompt = false, int hold = 1500, Func<Profile, Profile>? change = null, Action? whenOn = null, ProfileChange? with = null, string user = "test", Func<string, bool>? lose = null)
    {
        var c = new VpnConnection { Lose = lose }; int prompts = 0, connected = 0; var left = new Queue<string>(codes); var trace = new List<string>(); var clock = System.Diagnostics.Stopwatch.StartNew();
        c.Trace += m => { lock (trace) trace.Add($"        {clock.ElapsedMilliseconds,6} {m}"); };
        c.Changed += () =>
        {
            if (c.State == VpnState.NeedsSignIn)
            {
                prompts++;
                if (stopAtPrompt || left.Count == 0) Task.Run(c.Stop); else c.SignIn(user, "test-pass", left.Dequeue());
            }
            if (c.State == VpnState.Connected && ++connected == 1) Task.Run(async () => { whenOn?.Invoke(); await Task.Delay(hold); c.Stop(); });
        };
        var run = c.RunAsync(change is null ? ProfileStore.Read(file) : change(ProfileStore.Read(file)), accept, with);
        if (await Task.WhenAny(run, Task.Delay(9000)) != run) { Console.WriteLine("      no end after 9 s:\n" + string.Join("\n", trace)); c.Stop(); await run; }
        return (c, prompts, connected);
    }
    string F(string n) => Path.Combine(Path.GetFullPath(args[0]), n);
    foreach (string m in new[] { "concat", "scrv1" })
    {
        var ok = await Go(F($"test-{m}.ovpn"), ["123456"]);
        Is($"{m}: connects and stops", ok.connected == 1 && ok.c.State == VpnState.Off && ok.c.TunnelAddress == "10.99.99.2" && ok.c.BytesIn > 0);
        var wrong = await Go(F($"test-{m}.ovpn"), ["000000", "123456"]);
        Is($"{m}: wrong code asks again, then connects", wrong.prompts == 2 && wrong.connected == 1);
        string log = File.ReadAllText(VpnConnection.LogFile(ProfileStore.Read(F($"test-{m}.ovpn"))));
        Is($"{m}: log has no password or code", log.Length > 200 && !log.Contains("test-pass") && !log.Contains("123456"));
    }
    if (args.Contains("stress"))
    {
        int good = 0; for (int i = 0; i < 20; i++) { var r = await Go(F("test-concat.ovpn"), ["123456"], hold: 50); if (r.connected == 1 && r.c.State == VpnState.Off) good++; }
        Is($"{good} of 20 repeated connections work", good == 20);
    }
    var lost = await Go(F("test-concat.ovpn"), ["123456"], lose: l => l.StartsWith(">HOLD")); Is("it connects also when the first line of OpenVPN gets lost", lost.connected == 1 && lost.prompts == 1 && lost.c.State == VpnState.Off);
    var plain = await Go(F("test-plain.ovpn"), [""], user: "plain"); Is("a profile without a code connects with user name and password", plain.connected == 1 && plain.prompts == 1 && plain.c.State == VpnState.Off);
    var plainWrong = await Go(F("test-plain.ovpn"), ["", ""], user: "nobody"); Is("without a code, a wrong sign-in asks again", plainWrong.connected == 0 && plainWrong.prompts == 3);
    var cert = await Go(F("test-cert.ovpn"), []); Is("a profile with only a certificate connects and asks nothing", cert.connected == 1 && cert.prompts == 0 && cert.c.TunnelAddress == "10.99.98.2");
    var cancel = await Go(F("test-concat.ovpn"), [], stopAtPrompt: true);
    Is("cancel at the code field works", cancel.c.State == VpnState.Off && cancel.connected == 0);

    string mark = Path.Combine(data, "ran.txt"), cmd = F("test-up.ovpn");
    File.WriteAllText(Path.Combine(data, "mark.bat"), $"@echo x> \"{mark}\"\r\n@exit /b 0\r\n");
    File.WriteAllText(cmd, File.ReadAllText(F("test-concat.ovpn")) + $"\nscript-security 2\nup \"{Path.Combine(data, "mark.bat").Replace("\\", "\\\\")}\"\n");
    var no = await Go(cmd, ["123456"]); Is("a profile with commands does not start without consent", no.c.State == VpnState.Failed && no.prompts == 0);
    // A command that the app does not see: OpenVPN itself must stop it.
    var hidden = await Go(cmd, ["123456"], change: p => p with { Text = ProfileText.Parse("auth-user-pass") });
    string why = File.ReadAllText(VpnConnection.LogFile(ProfileStore.Read(cmd)));
    Is("script-security 1 stops a command that the app did not see", hidden.prompts == 1 && !File.Exists(mark) && why.Contains("script-security"));
    var yes = await Go(cmd, ["123456"], accept: true); Is("with consent the command runs", yes.connected == 1 && File.Exists(mark));
    if (!File.Exists(mark)) Console.WriteLine($"      connected={yes.connected} prompts={yes.prompts} error={yes.c.Error}\n" + File.ReadAllText(VpnConnection.LogFile(ProfileStore.Read(cmd))));
    File.Delete(cmd);

    // The profile points to a wrong server and takes all traffic. The changes must correct both. Nothing here takes the traffic of this PC.
    string away = F("test-away.ovpn"); File.WriteAllText(away, File.ReadAllText(F("test-concat.ovpn")).Replace("remote 127.0.0.1 11940", "remote 127.0.0.9 9") + "\nredirect-gateway def1\n"); string runFolder = Path.Combine(AppData.Folder, "run"); int copies = -1;
    var there = await Go(away, ["123456"], with: new(Traffic.VpnOnly, "127.0.0.1", 11940), whenOn: () => { copies = Directory.GetFiles(runFolder).Length; });
    string awayLog = File.ReadAllText(VpnConnection.LogFile(ProfileStore.Read(away))); Is("a changed server and only the VPN network work together", there.connected == 1 && there.c.RemoteAddress == "127.0.0.1" && !awayLog.Contains("0.0.0.0/1") && !awayLog.Contains("128.0.0.0"));
    Is("the copy with the keys is gone while the VPN is on", copies == 0 && Directory.GetFiles(runFolder).Length == 0); Is("the profile file did not change", File.ReadAllText(away).Contains("127.0.0.9")); File.Delete(away);

    // The server gives a DNS server that only the VPN reaches. Windows itself must use it, not only see it.
    foreach (var way in new[] { Traffic.AsProfile, Traffic.VpnOnly })
    {
        string servers = "", seen = ""; int first = -1; var wait = System.Diagnostics.Stopwatch.StartNew();
        string Ask() { try { return string.Join(",", System.Net.Dns.GetHostAddresses("n" + Guid.NewGuid().ToString("N")[..8] + ".inside.test").Select(x => x.ToString())); } catch (System.Net.Sockets.SocketException e) { return e.SocketErrorCode.ToString(); } }
        var dns = await Go(F("test-concat.ovpn"), ["123456"], hold: 100, with: new(way), whenOn: () =>
        {
            wait.Restart();
            while (wait.ElapsedMilliseconds < 5000 && first < 0) { seen = Ask(); if (seen == "10.99.99.77") first = (int)wait.ElapsedMilliseconds; else Thread.Sleep(200); }
            servers = string.Join(",", System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().Where(n => n.GetIPProperties().UnicastAddresses.Any(u => u.Address.ToString() == "10.99.99.2")).SelectMany(n => n.GetIPProperties().DnsAddresses));
        });
        Is($"{way}: Windows uses the DNS server of the VPN (adapter has \"{servers}\", answer \"{seen}\", after {first} ms)", dns.connected == 1 && servers.Contains("10.99.99.1") && first >= 0);
        Is($"{way}: after the VPN, names use the normal DNS again", Ask() != "10.99.99.77" && System.Net.Dns.GetHostAddresses("example.com").Length > 0);
    }

    string heard = "not run";
    var guest = await Go(F("test-concat.ovpn"), ["123456"], whenOn: () =>
    {
        using var tcp = new System.Net.Sockets.TcpClient("127.0.0.1", AppData.Load<VpnConnection.RunningProcess>("running.json").Port) { ReceiveTimeout = 1500 };
        var s = tcp.GetStream(); s.Write("wrong\nstatus\nsignal SIGTERM\n"u8); var buffer = new byte[4096]; heard = "";
        try { while (s.Read(buffer) is > 0 and var n) heard += System.Text.Encoding.UTF8.GetString(buffer, 0, n); } catch (IOException) { }
    });
    Is($"a second program without the password gets nothing (it got \"{heard.Trim()}\")", heard != "not run" && !heard.Contains("SUCCESS") && !heard.Contains("CLIENT") && guest.connected == 1 && guest.c.State == VpnState.Off);

    foreach (string m in new[] { "concat", "scrv1" })
    {
        string v = F($"test-verb-{m}.ovpn"); File.WriteAllText(v, File.ReadAllText(F($"test-{m}.ovpn")) + "\nverb 4\n");
        var r = await Go(v, ["123456"]); string log = File.ReadAllText(VpnConnection.LogFile(ProfileStore.Read(v))); File.Delete(v);
        string[] secrets = ["test-pass", "123456", Convert.ToBase64String("test-pass"u8), Convert.ToBase64String("123456"u8)];
        // Each fact alone, so that a failure says what is wrong. The line of the log has no secret in it when "found" is empty.
        string found = string.Join(", ", secrets.Select((x, i) => log.Contains(x) ? $"secret {i + 1}" : "").Where(x => x != ""));
        Is($"{m}: with a detailed log (verb 4) it connects ({r.connected}, {r.c.State}, {r.c.Error})", r.connected == 1);
        Is($"{m}: the log is detailed ({log.Length} characters)", log.Contains("Current Parameter Settings"));
        Is($"{m}: a detailed log has no password or code ({found})", found == "");
    }
    string broken = F("test-broken.ovpn"); File.WriteAllText(broken, "client\nremote 127.0.0.1 1\nnot-an-option 1\n");
    var b = await Go(broken, []); Is("a broken profile gives its error: " + b.c.Error, b.c.State == VpnState.Failed && b.c.Error!.Contains("not-an-option")); File.Delete(broken);
    var end = System.Diagnostics.Stopwatch.StartNew(); while (Vpn().Length > 0 && end.ElapsedMilliseconds < 2000) Thread.Sleep(20); Is($"no openvpn.exe is left (after {end.ElapsedMilliseconds} ms)", Vpn().Length == 0);
}
Directory.Delete(data, true);
Console.WriteLine(bad == 0 ? "ALL PASSED" : $"{bad} FAILED"); return bad;

sealed class FakeWeb(Func<HttpResponseMessage> answer) : HttpMessageHandler { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken t) => Task.FromResult(answer()); }
