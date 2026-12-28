<p align="center"><img src="assets/icon/app-256.png" width="96" height="96" alt="" /></p>

<h1 align="center">Amluto Connector</h1>

<p align="center"><strong>A simple, modern window for OpenVPN® connections on Windows.</strong><br />
One switch to connect. One-time codes that work.</p>

<p align="center">
  <a href="https://connector.amluto.com/">Website</a> ·
  <a href="https://github.com/amluto-solutions/connector/releases/latest">Download</a> ·
  <a href="https://github.com/amluto-solutions/connector/issues">Report a problem</a> ·
  <a href="https://buymeacoffee.com/amluto">Support the project</a>
</p>

![The main window with a connected profile](docs/pictures/main.png)

## Why it exists

OpenVPN GUI works well but looks its age. Many servers also ask for a one-time code: some want it joined to the password, some want it on its own, and sign-in fails when it arrives the wrong way. Amluto Connector gives you a clear window and a separate box for the code, and sends the code the way your profile asks for it.

It replaces only the window. The free [OpenVPN community program](https://openvpn.net/community-downloads/) still makes the connection.

## What it does

- **Connect with one switch**, from the main window or the icon in the task tray.
- **One-time codes:** joined to the password, sent separately, or asked for by the server.
- **See what happens:** the logo shows the state; time, speed, addresses and a 30-day history are one click away.
- **Profiles:** drop an `.ovpn` file on the window, rename, reorder, export, or back everything up.
- **Change the server address**, or which internet traffic uses the VPN, without editing the file.
- **Passwords** are saved only if you choose it, encrypted for your Windows account. One-time codes are never saved.
- **Warns you** before it uses a profile that can run programs on your PC.
- **38 languages**, the same as Windows or your own choice.
- Light and dark, starts with Windows if you want, and one connection at a time.

There is no account and no tracking. The app asks GitHub once a day if there is a new version; you can turn that off.

## Get it

You need Windows 11, 64-bit, and OpenVPN 2.7 or later. .NET is included.

| File | For |
|---|---|
| `…-setup.exe` | You have OpenVPN already. No administrator needed. |
| `…-full-setup.exe` | You do not have OpenVPN yet. It also contains the unchanged installer from OpenVPN Inc.; Windows asks for an administrator for that part. |
| `…-portable.exe` | One file, nothing to install. OpenVPN must be installed. |

**Windows may say "Windows protected your PC".** The files have no paid signing certificate, so Windows does not know them until enough people have used them. To be sure that a file is ours, compare its SHA-256 with `SHA256SUMS.txt` on the release page:

```powershell
Get-FileHash .\AmlutoConnector-1.0.0-setup.exe
```

For a silent installation use `/S`. Add `/STOPGUI` to stop OpenVPN GUI from starting automatically.

## Build it

You need Windows 11, the .NET 10 SDK and, for the installers, [NSIS 3](https://nsis.sourceforge.io/).

```powershell
dotnet build src/AmlutoConnector -c Release
dotnet run --project tests/CoreTests -c Release
pwsh packaging/build.ps1 -SkipStore
```

`tests/WindowTests` tests the windows without a server. The connection tests use a small OpenVPN server in Docker with a made-up user: see [tests/README.md](tests/README.md).

## Contributing

Bug reports and ideas are welcome as [issues](https://github.com/amluto-solutions/connector/issues). Never put passwords, keys, addresses or your `.ovpn` file in one: they are public. Security problems go to security@amluto.com ([SECURITY.md](SECURITY.md)).

No code from OpenVPN GUI is copied here, and pull requests must keep it that way: that project has another licence.

## Licence

[MIT](LICENSE). The Amluto name and logo are not part of the licence ([TRADEMARKS.md](TRADEMARKS.md)).

OpenVPN® is a registered trademark of OpenVPN Inc. This project is not connected to, or approved by, OpenVPN Inc. The full setup contains the unchanged OpenVPN installer under the GPL version 2; its source code is attached to the same release.

Made by [Amluto Solutions Ltd](https://amluto.com/), UK.
