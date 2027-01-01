using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;

namespace AmlutoConnector.Core;

/// <summary>
/// Gets a profile from a web link, for example "openvpn://import-profile/https://vpn.example.com/profile". Only https.
/// The link can be a secret, so it never goes to a file, a log or an error message.
/// </summary>
public static class WebImport
{
    const string Prefix = "openvpn://import-profile/"; const int Largest = 4 << 20;
    /// <summary>The tests put their own answers here.</summary>
    public static Func<HttpMessageHandler> Connection { get; set; } = () => new SocketsHttpHandler { MaxAutomaticRedirections = 5, UseCookies = false };   // .NET never follows from https to http

    /// <summary>The web address in the link, or nothing if the app cannot use it.</summary>
    public static Uri? Parse(string text)
    {
        text = text.Trim(); if (text.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) text = text[Prefix.Length..];
        if (text.StartsWith("https%3A", StringComparison.OrdinalIgnoreCase)) text = Uri.UnescapeDataString(text);
        return Uri.TryCreate(text, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && u.Host.Length > 0 && u.UserInfo.Length == 0 ? u : null;
    }

    /// <summary>Puts the profile into the folder and gives its path. An InvalidDataException has a text for the user.</summary>
    public static async Task<string> GetAsync(Uri link, string folder, CancellationToken stop = default)
    {
        using var http = new HttpClient(Connection()) { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = Largest };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("AmlutoConnector"); http.DefaultRequestHeaders.Accept.ParseAdd("application/x-openvpn-profile, */*;q=0.5");
        byte[] bytes; string? name;
        try
        {
            using var answer = await http.GetAsync(link, stop);
            if (!answer.IsSuccessStatusCode) throw new InvalidDataException(L.T("The server refused the link ({0}). The link can be too old, or used already. Ask your VPN administrator for a new one.", (int)answer.StatusCode));
            bytes = await answer.Content.ReadAsByteArrayAsync(stop); var d = answer.Content.Headers.ContentDisposition; name = d?.FileNameStar ?? d?.FileName?.Trim('"');
        }
        catch (HttpRequestException e) when (e.HttpRequestError == HttpRequestError.SecureConnectionError) { throw new InvalidDataException(L.T("The app cannot trust this server: its certificate is not valid.")); }
        catch (HttpRequestException e) when (e.HttpRequestError == HttpRequestError.ConfigurationLimitExceeded) { throw new InvalidDataException(L.T("This link does not give a VPN profile.")); }
        catch (Exception e) when (e is HttpRequestException or IOException || e is TaskCanceledException && !stop.IsCancellationRequested) { throw new InvalidDataException(L.T("The server did not answer. Check the link and your internet connection.")); }
        // A sign-in page or an error page is not a profile, also when the server says that all is well.
        if (!ProfileText.Parse(Encoding.UTF8.GetString(bytes)).HasRemote) throw new InvalidDataException(L.T("This link does not give a VPN profile."));
        string file = Path.Combine(folder, Name(name, link) + ".ovpn"); await File.WriteAllBytesAsync(file, bytes, stop); return file;
    }

    /// <summary>A short file name from the server's answer, or else the name of the server. The address itself can hold a secret.</summary>
    static string Name(string? given, Uri link)
    {
        given = (given ?? "").Split('/', '\\')[^1]; if (given.EndsWith(".ovpn", StringComparison.OrdinalIgnoreCase)) given = given[..^5];
        given = new string(given.Where(c => !char.IsControl(c) && !Path.GetInvalidFileNameChars().Contains(c)).Take(80).ToArray()).Trim(' ', '.');
        string first = given.Split('.')[0].TrimEnd(); bool device = first.Length is 3 or 4 && (first.ToUpperInvariant() is "CON" or "PRN" or "AUX" or "NUL" || first.Length == 4 && char.IsDigit(first[3]) && first[..3].ToUpperInvariant() is "COM" or "LPT");
        return given.Length == 0 || device ? link.Host.Replace(':', '-').Trim('[', ']') : given;
    }
}
