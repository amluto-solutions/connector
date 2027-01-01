using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Net.Http;
using System.Text.Json;
using AmlutoConnector.Core;
using Microsoft.Win32;

namespace AmlutoConnector.UI;

/// <summary>The state that all windows share.</summary>
public sealed class AppModel : INotifyPropertyChanged
{
    public Settings Settings { get; } = Settings.Load();
    public PasswordVault Vault { get; } = new();
    public History History { get; } = History.Load();
    public ObservableCollection<ProfileVm> Profiles { get; } = [];
    public OpenVpnInstall Install { get; private set; } = OpenVpnInstall.Check();
    public ProfileStore Store { get; }
    public string? ProblemTitle => Install.Title;
    public string? Problem => Install.Problem;
    public string Remedy => Install.Remedy;
    public bool HasProblem => Problem is not null;
    public bool IsEmpty => Profiles.Count == 0;
    public bool NeedsSetup => !Settings.SetupDone;
    public string? NewVersion { get; private set; }
    public bool HasUpdate => NewVersion is not null;
    /// <summary>True while the windows stay above other windows: the setting is on and there is no connection.</summary>
    public bool KeepOnTop => Settings.OnTop && Active is not { State: VpnState.Connected };
    public ProfileVm? Active => Profiles.FirstOrDefault(p => p.IsActive);
    /// <summary>The profile in the small tray window: the active one, or else the first.</summary>
    public ProfileVm? Main => Active ?? Profiles.FirstOrDefault(p => p.Profile.Id == _last) ?? Profiles.FirstOrDefault();
    string? _last;

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action<ProfileVm>? VpnChanged;

    public AppModel()
    {
        Store = new(Install.ConfigFolder, Environment.GetEnvironmentVariable("AMLUTO_CONNECTOR_PROFILES"));
        _watch.Tick += (_, _) => CheckInstall(); _watch.IsEnabled = HasProblem;
        FindProfiles();
    }

    public void All() => PropertyChanged?.Invoke(this, new(null));
    public void StateChanged(ProfileVm p) { if (Profiles.Contains(p)) VpnChanged?.Invoke(p); All(); }   // the trial profile of Warm is not news
    public void CheckInstall() => Use(OpenVpnInstall.Check());
    readonly System.Windows.Threading.DispatcherTimer _watch = new() { Interval = TimeSpan.FromSeconds(3) };
    /// <summary>While there is a problem, the app looks again each 3 seconds, so the message goes away by itself.</summary>
    public void Use(OpenVpnInstall now)
    {
        bool same = now == Install; Install = now; _watch.IsEnabled = HasProblem;
        if (!same) FindProfiles();
        if (!same && !HasProblem) Ready?.Invoke();
    }
    public event Action? Ready;
    public void Repair() { if (Install.State == InstallState.Stopped) OpenVpnInstall.StartService(); else System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(OpenVpnInstall.DownloadPage) { UseShellExecute = true })?.Dispose(); }

    public void FindProfiles()
    {
        var found = Store.Find().ToDictionary(p => p.Id);
        foreach (var gone in Profiles.Where(p => !found.ContainsKey(p.Profile.Id) && !p.IsActive).ToList()) Profiles.Remove(gone);
        foreach (var vm in Profiles) if (found.Remove(vm.Profile.Id, out var p)) vm.Refresh(p);
        foreach (var p in found.Values) Profiles.Add(new(p, this));
        int Place(ProfileVm v) => Settings.Order.IndexOf(v.Profile.Id) is var i and >= 0 ? i : int.MaxValue;
        var sorted = Profiles.OrderBy(Place).ThenBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        for (int i = 0; i < sorted.Count; i++) if (Profiles.IndexOf(sorted[i]) is var at && at != i) Profiles.Move(at, i);
        foreach (var vm in Profiles) vm.PlaceChanged();
        All();
    }

    public void Move(ProfileVm p, int by) => MoveTo(p, Profiles.IndexOf(p) + by);
    public void MoveTo(ProfileVm p, int to)
    {
        int from = Profiles.IndexOf(p); if (from == to || to < 0 || to >= Profiles.Count) return;
        Profiles.Move(from, to); Settings.Order = Profiles.Select(v => v.Profile.Id).ToList(); Settings.Save();
        foreach (var vm in Profiles) vm.PlaceChanged();
        All();
    }

    public void Delete(ProfileVm p)
    {
        Store.Delete(p.Profile); Vault.Forget(p.Profile.Id); Settings.Profiles.Remove(p.Profile.Id);
        if (Settings.AutoConnectId == p.Profile.Id) Settings.AutoConnectId = null;
        Settings.Save(); FindProfiles();
    }

    /// <summary>Switches a profile on or off. Asks first when that has a consequence that the user cannot see.</summary>
    public async void Toggle(ProfileVm p, System.Windows.Window? owner)
    {
        if (p.IsActive) { p.Disconnect(); return; }
        if (HasProblem) CheckInstall();
        if (HasProblem) { if (Ask.Show(owner, ProblemTitle!, Problem!, Remedy, L.T("Not now"))) Repair(); All(); return; }
        p.Reload();
        if (p.Profile.Text.Warnings.Count > 0 && Settings.For(p.Profile.Id).AcceptedCommandsHash != p.Profile.Hash)
        {
            if (!Ask.Show(owner, L.T("This profile can run programs"), L.T("These lines can start a program or write files on your PC. Continue only if you trust the person who made the profile.") + "\n\n" + string.Join("\n", p.Profile.Text.Warnings), L.T("I trust it"), L.T("Do not connect"))) return;
            Settings.For(p.Profile.Id).AcceptedCommandsHash = p.Profile.Hash; Settings.Save();
        }
        if (Active is { } other)
        {
            if (!Ask.Show(owner, L.T("Disconnect {0}?", other.Name), L.T("Only one VPN can be on. {0} will disconnect, and then {1} will connect.", other.Name, p.Name), L.T("Change to {0}", p.Name), L.T("Keep {0}", other.Name))) return;
            other.Disconnect(); while (other.IsActive) await Task.Delay(50);
        }
        // The click shows at once. The check of the installation comes after a failure, because it takes longer.
        _last = p.Profile.Id; var run = p.ConnectAsync();
        _ = System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, All);
        await run;
        if (p.IsFailed) CheckInstall(); All();
    }

    /// <summary>OpenVPN refused this Windows user: explains it, lets Windows ask for an administrator, and connects.</summary>
    public async void Allow(ProfileVm p, System.Windows.Window? owner)
    {
        if (!Ask.Show(owner, L.T("Allow this user?"), L.T("This adds {0} to the group \u201c{1}\u201d on this PC. Windows asks for an administrator.", Environment.UserName, UserApproval.Group) + "\n\n"
            + L.T("A user in this group can start any VPN profile. A VPN profile can change the network settings and send the internet traffic of this PC through another server. Allow only a user that you trust."), L.T("Allow this user"), L.T("Not now"))) return;
        switch (await UserApproval.Ask())
        {
            case ApprovalResult.Allowed: if (!p.IsActive) Toggle(p, owner); break;
            case ApprovalResult.Failed: Ask.Show(owner, L.T("Not allowed"), L.T("Windows could not add the user to the group. Ask the administrator of this PC to add you to \u201c{0}\u201d.", UserApproval.Group), "OK", null); break;
        }
    }

    public void SetStartWithWindows(bool on)
    {
        Settings.StartWithWindows = on; Settings.Save(); Host.StartWithWindows(on);
    }

    public enum UpdateAnswer { New, Newest, NoRelease, NoAnswer }
    /// <summary>The daily check asks nothing of the user. The button in L.T("About") always asks GitHub.</summary>
    public async Task CheckForUpdateAsync()
    {
        if (!Host.IsStore && Settings.CheckForUpdates && DateTime.UtcNow - Settings.LastUpdateCheck >= TimeSpan.FromDays(1)) await AskGitHubAsync();
    }
    public async Task<UpdateAnswer> AskGitHubAsync()
    {
        var answer = UpdateAnswer.Newest;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("AmlutoConnector");
            using var json = JsonDocument.Parse(await http.GetStringAsync(Links.LatestRelease));
            string tag = json.RootElement.GetProperty("tag_name").GetString() ?? "";
            if (Version.TryParse(tag.TrimStart('v'), out var v) && v > typeof(AppModel).Assembly.GetName().Version) { NewVersion = v.ToString(); answer = UpdateAnswer.New; }
        }
        catch (HttpRequestException e) when (e.StatusCode == System.Net.HttpStatusCode.NotFound) { answer = UpdateAnswer.NoRelease; }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException) { answer = UpdateAnswer.NoAnswer; }
        Settings.LastUpdateCheck = DateTime.UtcNow; Settings.Save(); All();
        return answer;
    }
}

/// <summary>Every web address that the app opens or asks.</summary>
public static class Links
{
    public const string Source = "https://github.com/amluto-solutions/connector";
    public const string Releases = Source + "/releases";
    public const string LatestRelease = "https://api.github.com/repos/amluto-solutions/connector/releases/latest";
    public const string Amluto = "https://amluto.com";
    /// <summary>Opens a new report with the versions filled in. The user reads it before it goes.</summary>
    public static string Report(string app, string openVpn) => Source + "/issues/new?body=" + Uri.EscapeDataString(
        $"What happened:\n\n\nWhat I expected:\n\n\nAmluto Connector {app}, OpenVPN {openVpn}, Windows {Environment.OSVersion.Version}\n\nPlease do not add passwords, keys, addresses or your .ovpn file. This page is public.");
}
