using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using AmlutoConnector.Core;

namespace AmlutoConnector.UI;

/// <summary>One profile as the windows show it.</summary>
public sealed class ProfileVm(Profile profile, AppModel app) : INotifyPropertyChanged
{
    public const int Keep = 120;
    public Profile Profile { get; private set; } = profile;
    public Queue<(double Down, double Up)> Samples { get; } = new();
    public event Action? Ticked;
    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? SignInWanted;

    VpnConnection? _c;
    (string User, string Password, string Code)? _early;   // typed before OpenVPN asked
    bool _answered; string? _toSave;
    long _in, _out;

    ProfileSettings Mine => app.Settings.For(Profile.Id);
    public string Name { get => Mine.Name ?? Profile.FileName; set { Mine.Name = string.IsNullOrWhiteSpace(value) || value.Trim() == Profile.FileName ? null : value.Trim(); app.Settings.Save(); All(); } }
    public VpnState State => _c?.State ?? VpnState.Off;
    public bool IsOn => State is not (VpnState.Off or VpnState.Failed or VpnState.Disconnecting);
    public bool IsActive => State is not (VpnState.Off or VpnState.Failed);
    public bool IsConnected => State == VpnState.Connected;
    public bool IsFailed => State == VpnState.Failed;
    /// <summary>The logo is red: the connection failed, or the server refused the last sign-in.</summary>
    public bool IsBad => IsFailed || Refused;
    public bool IsWaiting => IsActive && !IsConnected;
    public bool KeyPassword => _c?.Request?.KeyPassword ?? false;
    CodeMode Code => _c?.Request?.Code ?? Profile.Text.Code;
    public bool ShowCode => Code != CodeMode.None && !KeyPassword;
    /// <summary>With only the code field, the status line above it says the same.</summary>
    public bool ShowCodeLabel => ShowPassword;
    public List<InfoRow> Info { get; private set; } = [];
    public async void LoadInfo()
    {
        if (_c is not { State: VpnState.Connected } c) return;
        var p = Profile; var rows = await Task.Run(() => ConnectionInfo.Read(c, p));
        if (c == _c) { Info = rows; Changed(nameof(Info)); }
    }
    public bool SixDigits => ShowCode && !(CodeText.Any(char.IsDigit) && !CodeText.Contains('6'));
    public bool OtherCode => ShowCode && !SixDigits;
    public string CodeText => _c?.Request?.CodeText ?? Profile.Text.CodeText ?? L.T("6-digit code");
    public bool HasSaved => app.Vault.Has(Profile.Id);
    bool Refused => _c?.Request?.Refused ?? false;
    /// <summary>User name and password show until they are saved, and again when the server refuses a sign-in without a code.</summary>
    public bool ShowPassword => KeyPassword || !HasSaved || EditSignIn || Refused && !ShowCode;
    public bool ShowUser => ShowPassword && !KeyPassword;
    public bool HidesPassword => !ShowPassword;
    public bool EditSignIn { get; set; }
    public bool MaySave => Profile.Text.MaySavePassword && !KeyPassword;
    public string UserName => Mine.UserName ?? "";
    public bool HasUser => UserName.Length > 0;
    /// <summary>The name of the last sign-in, also when it is not saved. The log export hides it.</summary>
    public string LastUser { get; private set; } = "";
    /// <summary>A saved password is of no use without its user name, so it forces this switch on.</summary>
    public bool SaveUser { get => Mine.SaveUser || SavePassword; set { Mine.SaveUser = value; if (!SaveUser) Mine.UserName = null; app.Settings.Save(); All(); } }
    public bool CanChangeSaveUser => !SavePassword;
    public bool SavePassword
    {
        get => Profile.Text.MaySavePassword && (Mine.SavePassword ?? HasSaved);
        set { Mine.SavePassword = value; if (value) Mine.SaveUser = true; else { app.Vault.Forget(Profile.Id); _toSave = null; } app.Settings.Save(); All(); }
    }
    public bool CanSavePassword => Profile.Text.MaySavePassword;
    public bool ForbidsPassword => !CanSavePassword;
    public string ForgetUserText => HasSaved ? L.T("Forget user name and password") : L.T("Forget user name");

    public bool NeedsUser => Profile.Text.NeedsUser;
    public string PasswordHint => HasSaved ? L.T("A password is saved. Type a new one to change it.") : L.T("No password is saved.");
    /// <summary>Saves a sign-in from the options, without a connection. An empty password keeps the saved one.</summary>
    public void SetSignIn(string user, string password)
    {
        Mine.SaveUser = true; Mine.UserName = user;
        if (password.Length > 0 && CanSavePassword) { Mine.SavePassword = true; app.Vault.Save(Profile.Id, password); }
        app.Settings.Save(); All();
    }

    ProfileChange Change => Mine.Change ?? new();
    void SetChange(ProfileChange c)
    {
        if (c == Change) return;
        Mine.Change = c.IsEmpty ? null : c; ChangeWaits = IsActive; app.Settings.Save(); All();
    }
    /// <summary>The user changed something that the connection of now does not use yet.</summary>
    public bool ChangeWaits { get; private set; }
    public bool TrafficAsProfile { get => Change.Traffic == Traffic.AsProfile; set { if (value) SetChange(Change with { Traffic = Traffic.AsProfile }); } }
    public bool TrafficAll { get => Change.Traffic == Traffic.All; set { if (value) SetChange(Change with { Traffic = Traffic.All }); } }
    public bool TrafficVpnOnly { get => Change.Traffic == Traffic.VpnOnly; set { if (value) SetChange(Change with { Traffic = Traffic.VpnOnly }); } }
    public string ServerText => Change.Host ?? Profile.Text.Server ?? "";
    public string PortText => (Change.Port ?? Profile.Text.Port).ToString();
    public bool HasOwnServer => Change.Host is not null || Change.Port is not null;
    public string OwnServerText => L.T("The profile says {0}, port {1}.", Profile.Text.Server, Profile.Text.Port);
    /// <summary>Gives what is wrong, or nothing when it is saved. Empty fields mean: as the profile says.</summary>
    public string? SetServer(string host, string port)
    {
        host = host.Trim(); port = port.Trim();
        if (host.Count(c => c == ':') == 1 && host.Split(':') is [var h, var n] && int.TryParse(n, out _)) { host = h; port = n; }   // "name:1194"
        if (host.Length > 0 && !ProfileChange.IsHost(host)) return L.T("Type only a server name or an address, for example vpn.example.com.");
        int number = 0; if (port.Length > 0 && (!int.TryParse(port, out number) || !ProfileChange.IsPort(number))) return L.T("The port is a number from 1 to 65535.");
        SetChange(Change with { Host = host.Length == 0 || host == Profile.Text.Server ? null : host, Port = port.Length == 0 || number == Profile.Text.Port ? null : number });
        All(); return null;
    }

    int Place => app.Profiles.IndexOf(this);
    public bool CanMove => app.Profiles.Count > 1;
    public bool CanMoveUp => Place > 0;
    public bool CanMoveDown => Place >= 0 && Place < app.Profiles.Count - 1;
    public string Position => L.T("Position {0} of {1}", Place + 1, app.Profiles.Count);
    public void PlaceChanged() { foreach (string n in new[] { nameof(CanMove), nameof(CanMoveUp), nameof(CanMoveDown), nameof(Position) }) Changed(n); }
    /// <summary>What the list shows while the user drags a card.</summary>
    public bool Dragged { get; private set; }
    public bool LineAbove { get; private set; }
    public bool LineBelow { get; private set; }
    public void ShowDrag(bool dragged, bool above, bool below)
    {
        if (dragged != Dragged) { Dragged = dragged; Changed(nameof(Dragged)); }
        if (above != LineAbove) { LineAbove = above; Changed(nameof(LineAbove)); }
        if (below != LineBelow) { LineBelow = below; Changed(nameof(LineBelow)); }
    }
    /// <summary>The fields show at once, while OpenVPN still starts.</summary>
    public bool ShowSignIn => State == VpnState.NeedsSignIn || State == VpnState.Connecting && !_answered && Profile.Text.NeedsUser && !(HasSaved && Profile.Text.Code == CodeMode.None);
    public bool ShowTraffic => State is VpnState.Connected or VpnState.Reconnecting;
    public string? Message => Refused
        ? ShowCode ? L.T("Not accepted. Try the next code, or check your password.") : L.T("The server did not accept the user name or password.")
        : _c?.Error;
    /// <summary>The app is busy and the user has nothing to do.</summary>
    public bool IsWorking => IsWaiting && !ShowSignIn && State != VpnState.Disconnecting;
    public Look Look => IsBad ? Look.Bad : IsConnected ? Look.On : IsWorking ? Look.Working : IsWaiting && State != VpnState.Disconnecting ? Look.Waiting : Look.Off;
    public string StatusTip => !ShowTraffic ? HasMessage ? Status + "\n" + Message : Status
        : string.Join("\n", new[] { Status, Address, L.T("{0} down, {1} up", Down, Up), L.T("Total: {0}", Totals) }.Where(x => x.Length > 0));
    public bool HasMessage => Message is not null;
    public bool NeedsApproval => IsFailed && _c!.NeedsApproval;
    public void Allow(System.Windows.Window? owner) => app.Allow(this, owner);
    public string Status => State switch
    {
        VpnState.Off => L.T("Not connected"),
        VpnState.Failed => L.T("Could not connect"),
        VpnState.Connected => L.T("Connected {0}", Time),
        VpnState.Reconnecting => L.T("Connection lost. Connecting again\u2026"),
        VpnState.Disconnecting => L.T("Disconnecting\u2026"),
        _ when ShowSignIn => ShowCode && !ShowPassword ? (_c?.Request?.CodeText ?? Profile.Text.CodeText) is { } own ? L.T("Type your {0}", own) : L.T("Type your 6-digit code") : L.T("Sign in"),
        _ => L.T("Connecting\u2026"),
    };
    public string Short => State switch { VpnState.Connected => L.T("Connected"), VpnState.Failed => L.T("Could not connect"), VpnState.Reconnecting => L.T("Connecting again\u2026"), _ => Status };
    public string Time => _c?.ConnectedSince is { } t ? $"{(int)(DateTime.UtcNow - t).TotalHours:00}:{DateTime.UtcNow - t:mm\\:ss}" : "";
    public string Down => Speed(Samples.LastOrDefault().Down);
    public string Up => Speed(Samples.LastOrDefault().Up);
    public string Totals => L.T("{0} down, {1} up", Size(_c?.BytesIn ?? 0), Size(_c?.BytesOut ?? 0));
    public string Address => _c?.TunnelAddress is { } a ? L.T("VPN address {0}", a) : "";
    public string ButtonText => ShowTraffic ? L.T("Disconnect") : IsActive ? L.T("Cancel") : L.T("Connect");
    public bool CanDelete => Profile.CanDelete && !IsActive;
    public bool AutoConnect { get => app.Settings.AutoConnectId == Profile.Id; set { app.Settings.AutoConnectId = value ? Profile.Id : null; app.Settings.Save(); foreach (var p in app.Profiles) p.All(); } }
    public List<HistoryEntry> History => Export.Entries(app.History, Profile.Id, app.Settings.HistoryOldestFirst);
    public string HistoryHint => History.Count switch { 0 => L.T("No connections yet"), 1 => L.T("1 connection"), var n => L.T("Connections: {0}", n) };
    public bool HasHistory => app.History.Entries.Exists(e => e.ProfileId == Profile.Id);

    /// <summary>Reads the file again, because it may have changed since the start.</summary>
    public void Reload() { try { Profile = ProfileStore.Read(Profile.Path, Profile.CanDelete); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    public void Refresh(Profile p) { if (!IsActive) Profile = p; All(); }
    public void All() => PropertyChanged?.Invoke(this, new(null));
    void Changed([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new(n));

    public async Task ConnectAsync()
    {
        _c = new VpnConnection(); _early = null; _answered = false; _toSave = null; EditSignIn = false; Samples.Clear(); _in = _out = 0;
        var ui = System.Windows.Threading.Dispatcher.CurrentDispatcher; var c = _c;
        c.Changed += () => ui.BeginInvoke(() => { if (c == _c) OnState(); });
        c.Traffic += () => ui.BeginInvoke(() => { if (c == _c) OnTraffic(); });
        var change = Mine.Change; ChangeWaits = false;
        bool accepted = Mine.AcceptedCommandsHash == Profile.Hash;
        var run = Task.Run(() => c.RunAsync(Profile, accepted, change));
        // First the switch and the text move. The sign-in fields follow in the next picture.
        Changed(nameof(IsOn)); Changed(nameof(Status)); Changed(nameof(Short)); Changed(nameof(ButtonText)); Changed(nameof(IsWaiting)); Changed(nameof(IsWorking)); Changed(nameof(Look));
        _ = ui.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => { All(); if (ShowSignIn) SignInWanted?.Invoke(); });
        await run;
        _early = null; _toSave = null;
        if (c.ConnectedSince is { } since)
            app.History.Add(new(Profile.Id, since, (long)(DateTime.UtcNow - since).TotalSeconds, c.BytesIn, c.BytesOut));
        All();
    }

    public void Disconnect() { _c?.Stop(); All(); }
    public void Reconnect() => _c?.Reconnect();

    void OnState()
    {
        if (_c!.Request is { } r)
        {
            if (_early is { } e && !r.Refused) { _early = null; Send(e.User, e.Password, e.Code); return; }
            if (!r.Refused && !r.KeyPassword && r.Code == CodeMode.None && app.Vault.Get(Profile.Id) is { } saved) { Send(UserName, saved, ""); return; }
            _answered = false; if (r.Refused) _toSave = null;
            All(); SignInWanted?.Invoke(); app.StateChanged(this); return;
        }
        if (IsConnected && _toSave is not null) { app.Vault.Save(Profile.Id, _toSave); _toSave = null; EditSignIn = false; }   // only a password that works is saved
        All(); app.StateChanged(this); if (IsConnected) LoadInfo();
    }

    /// <summary>The user pressed Connect in the sign-in fields.</summary>
    public void SignIn(string user, string password, string code)
    {
        if (!ShowPassword) { user = UserName; password = app.Vault.Get(Profile.Id) ?? ""; }
        else if (!KeyPassword)
        {
            LastUser = user;
            if (SaveUser && user != UserName) { Mine.UserName = user; app.Settings.Save(); }
            if (SavePassword) _toSave = password; else if (HasSaved) app.Vault.Forget(Profile.Id);
        }
        if (_c?.Request is null) { _early = (user, password, code); _answered = true; All(); } else Send(user, password, code);
    }

    void Send(string user, string password, string code) { _answered = true; _c!.SignIn(user, password, code); All(); }
    public void Forget() { app.Vault.Forget(Profile.Id); All(); }
    /// <summary>The saved password goes too, because the app cannot use it alone.</summary>
    public void ForgetUser() { app.Vault.Forget(Profile.Id); Mine.UserName = null; app.Settings.Save(); All(); }

    void OnTraffic()
    {
        long i = _c!.BytesIn, o = _c.BytesOut;
        Samples.Enqueue((Math.Max(0, i - _in) * 8, Math.Max(0, o - _out) * 8)); _in = i; _out = o;
        while (Samples.Count > Keep) Samples.Dequeue();
        Changed(nameof(Down)); Changed(nameof(Up)); Changed(nameof(Totals)); Changed(nameof(Status)); Changed(nameof(Time)); Changed(nameof(StatusTip)); Ticked?.Invoke();
    }

    static string Speed(double bits) => bits >= 1e6 ? $"{bits / 1e6:0.0} Mb/s" : $"{bits / 1e3:0} kb/s";
    public static string Size(long b) => b >= 1L << 30 ? $"{b / 1073741824.0:0.0} GB" : b >= 1 << 20 ? $"{b / 1048576.0:0.0} MB" : $"{b / 1024.0:0} kB";
}
